using System;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Combat;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.42: guarniciones del perímetro: escuadras, plantillas, bajas, heridos, reemplazos, formación, cambios de puesto y repliegues.</summary>
    public sealed class GarrisonTests
    {
        private const string Hc = "sec.central_hospital";
        private const string Pn = "sec.north_bridge";
        private const string Ce = "sec.east_containment";
        private const string Park = "app.hc.park";
        private const string Sewer = "app.hc.sewer";

        private GameManager _game;
        private PerimeterState _perimeter;
        private GarrisonState _garrison;
        private EconomyState _eco;
        private GameCatalog _catalog;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _perimeter = _game.Context.Services.Get<PerimeterState>();
            _garrison = _game.Context.Services.Get<GarrisonState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private void Link()
        {
            // Frente aislado: sin sostenimiento de los puestos, el Alto Mando repone la munición de las escuadras (0.0.45).
            TestGames.NoUpkeep(_game);
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            unlocks.GrantSilently(RouteNetworkState.Unlock);
            unlocks.GrantSilently(PerimeterState.Unlock);
            Until(() => _perimeter.Active && _perimeter.Minute >= 1, 3, "Enlace con las guarniciones.");
        }

        private void Minutes(int minutes) => _game.Step((long)minutes * _tps);

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private void Until(Func<bool> condition, int maxMinutes, string what)
        {
            for (int i = 0; i < maxMinutes; i++)
            {
                if (condition()) return;
                Minutes(1);
            }

            Assert.IsTrue(condition(), what);
        }

        private void SetAmount(string key, double amount) => _eco.Base.SetAmount(_eco.Catalog.Require(key), amount);

        private double Amount(string key) => _eco.Base.Get(_eco.Catalog.Require(key));

        private LogEntry Latest(string text) => _game.Log.FindLatestContaining(text);

        private void Threat(double factor) => _game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, factor) });

        private FrontSector Sector(string id) => _perimeter.Find(id);

        private static FrontApproach Approach(FrontSector s, string id) => s.Approaches.First(a => a.Definition.Id == id);

        private void Stock()
        {
            SetAmount(ItemKeys.Scrap, 2000);
            SetAmount(ItemKeys.SpareParts, 400);
        }

        /// <summary>Eficacia esperada por los hombres en posición, recalculada con la API pública.</summary>
        private static double ExpectedManning(Squad q)
        {
            if (q.Status != SquadStatus.Posted || q.Present == 0) return 0;
            SquadDefinition d = q.Definition;
            bool leaderSlot = d.CountOf(CrewRole.Leader) > 0;
            Soldier chief = null;
            for (int k = 0; k < d.Men; k++)
            {
                Soldier m = q.MemberAt(k);
                if (d.Slots[k].Role == CrewRole.Leader && m != null && m.Status == SoldierStatus.Fit) chief = m;
            }

            bool chiefCommands = chief != null && chief.Rank.Command;
            bool acting = q.Commander != null && q.Commander.Rank.Command;
            double lead = !leaderSlot || chiefCommands ? 1 : acting || chief != null ? Squad.ActingLead : Squad.NoLead;
            if (!d.WeaponTeam) return lead * q.Present / d.Men;
            int others = 0, othersPresent = 0;
            for (int k = 0; k < d.Men; k++)
            {
                CrewRole role = d.Slots[k].Role;
                if (role == CrewRole.Leader || role == CrewRole.Gunner || role == CrewRole.Loader) continue;
                others++;
                Soldier m = q.MemberAt(k);
                if (m != null && m.Status == SoldierStatus.Fit) othersPresent++;
            }

            double weapon = q.HasGunner && q.HasLoader ? 1 : q.HasGunner || q.HasLoader ? d.CrewPenalty : d.CrewPenalty * 0.5;
            double support = others > 0 ? 0.8 + 0.2 * othersPresent / others : 1;
            return lead * weapon * support;
        }

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void CatalogDefinesFiveSquadTypesAndAGarrisonPerSector()
        {
            Assert.AreEqual(5, _catalog.Squads.Count);
            SquadDefinition hmg = _catalog.Squads.Require("sqd.hmg");
            Assert.AreEqual(2, hmg.Men, "Ametralladora pesada servida por dos hombres.");
            Assert.AreEqual(1, hmg.CountOf(CrewRole.Gunner));
            Assert.AreEqual(1, hmg.CountOf(CrewRole.Loader));
            Assert.AreEqual(WeaponClass.HeavyMachineGun, hmg.Caliber.WeaponClass);
            SquadDefinition rifle = _catalog.Squads.Require("sqd.rifle");
            Assert.AreEqual(8, rifle.Men);
            Assert.IsFalse(rifle.WeaponTeam);
            Assert.AreEqual("cal.556", rifle.Caliber.Id);
            Assert.IsTrue(_catalog.Squads.Require("sqd.mortar").Indirect);
            Assert.AreEqual(WeaponClass.AntiTank, _catalog.Squads.Require("sqd.at").Caliber.WeaponClass);
            Assert.Greater(_catalog.Squads.Require("sqd.at").MassFire, _catalog.Squads.Require("sqd.at").Firepower, "El anticarro castiga las masas.");
            foreach (SquadDefinition d in _catalog.Squads)
            {
                Assert.AreEqual(d.Men, d.Slots.Count, d.Id);
                Assert.AreEqual(d.Men, d.Crew.Sum(c => c.Count), d.Id);
                Assert.IsFalse(d.FormCost.IsEmpty, d.Id);
            }

            int squads = 0;
            foreach (PerimeterDefinition p in _catalog.Perimeters)
            {
                Assert.LessOrEqual(p.Garrison.Count, p.GarrisonSlots, p.Id);
                Assert.IsTrue(p.Garrison.Any(g => !g.Squad.Indirect && g.Approach != null), p.Id);
                foreach (GarrisonPostDefinition g in p.Garrison) Assert.AreEqual(g.Squad.Indirect, g.Approach == null, p.Id);
                squads += p.Garrison.Count;
            }

            Assert.AreEqual(26, squads);
            StringAssert.EndsWith("5 ESCUADRAS TIPO, 6 EMPLEOS, 4 CLASES DE INFECTADOS, 5 FASES DE LA AMENAZA", _catalog.Summary());
        }

        [Test]
        public void ValidatorRejectsBrokenCrewsAndGarrisons()
        {
            StringAssert.Contains("un tirador y un cargador", Rejects(CatalogDocuments.Squads, e =>
            {
                JsonObject hmg = Entry(e, "sqd.hmg");
                hmg.Set("crew", new JsonArray().Add(new JsonObject().Set("role", "Gunner").Set("name", "TIRADOR").Set("rank", "rnk.corporal")));
            }));
            StringAssert.Contains("no corresponde a una escuadra", Rejects(CatalogDocuments.Squads, e => Entry(e, "sqd.hmg").Set("caliber", "cal.556")));
            StringAssert.Contains("solo los morteros", Rejects(CatalogDocuments.Squads, e => Entry(e, "sqd.mg").Set("indirect", true)));
            StringAssert.Contains("supera las plazas", Rejects(CatalogDocuments.Perimeter, e => Entry(e, "per.north_bridge").Set("garrisonSlots", 2)));
            StringAssert.Contains("no guarnece un acceso", Rejects(CatalogDocuments.Perimeter, e =>
            {
                JsonArray g = Entry(e, "per.east_containment").GetArray("garrison");
                ((JsonObject)g[g.Count - 1]).Set("approach", "app.ce.wall");
            }));
            StringAssert.Contains("escuadra desconocida", Rejects(CatalogDocuments.Perimeter, e =>
            {
                ((JsonObject)Entry(e, "per.north_bridge").GetArray("garrison")[0]).Set("squad", "sqd.tank");
            }));
        }

        private static string Rejects(string document, Action<JsonArray> change)
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(document));
            change(doc.GetArray("entries"));
            src.Set(document, JsonWriter.Write(doc));
            var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            return ex.Message;
        }

        private static JsonObject Entry(JsonArray entries, string id)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                var o = (JsonObject)entries[i];
                if (o.GetString("id") == id) return o;
            }

            Assert.Fail("Sin entrada " + id);
            return null;
        }

        // ---------------------------------------------------------------- Guarnición inicial

        [Test]
        public void InitialGarrisonMansTheApproachesAndGivesThemTheirFire()
        {
            Link();
            Assert.AreEqual(26, _garrison.Squads.Count);
            Assert.AreEqual(GarrisonState.InitialReserve, _garrison.ReserveCount);
            int men = _catalog.Perimeters.Sum(p => p.Garrison.Sum(g => g.Squad.Men));
            Assert.AreEqual(men, _garrison.FitCount);
            Assert.AreEqual(men + GarrisonState.InitialReserve, _garrison.Soldiers.Count);
            Assert.AreEqual(_garrison.Soldiers.Count + 1, _garrison.NextSerial);
            LogEntry muster = Latest("ESTADILLO DE LA GUARNICIÓN DEL PERÍMETRO");
            Assert.IsTrue(muster.IsValid);
            StringAssert.Contains("26 ESCUADRAS, " + men + " HOMBRES EN POSICIÓN", muster.Message);

            foreach (FrontSector s in _perimeter.Sectors)
            {
                Assert.AreEqual(s.Definition.Garrison.Count, s.Squads.Count);
                Assert.AreEqual(s.Establishment, s.Manned, s.Callsign);
                foreach (Squad q in s.Squads)
                {
                    Assert.AreEqual(SquadStatus.Posted, q.Status);
                    Assert.IsTrue(q.IsComplete, q.Callsign);
                    Assert.AreEqual(1.0, q.Manning, 1e-12, q.Callsign);
                    Assert.AreEqual(q.Definition.Firepower * q.VeteranFactor * q.LightFactor * q.FatigueFire, q.Effective, 1e-12);
                    Assert.IsNotNull(q.Commander, q.Callsign);
                    StringAssert.EndsWith("/" + s.Callsign, q.Callsign);
                }

                foreach (FrontApproach a in s.Approaches)
                {
                    double gap = 1 - s.IndirectFire;
                    foreach (Squad q in a.Squads) gap *= 1 - q.Effective;
                    Assert.AreEqual(1 - gap, a.SquadFire, 1e-9, a.Name);
                    Assert.AreEqual(a.SquadFire * (1 - PerimeterState.PositionShare + PerimeterState.PositionShare * a.Defense), a.Fire, 1e-9, a.Name);
                    Assert.AreEqual(a.Squads.Sum(q => q.InPosition), a.Manned);
                }
            }

            FrontSector hc = Sector(Hc);
            FrontApproach park = Approach(hc, Park);
            Assert.AreEqual(0, park.Squads.Count, "El parque empieza sin guarnecer.");
            Assert.AreEqual(0, park.Fire, 1e-12);
            Assert.AreEqual(0, park.Strength, 1e-12);
            FrontSector ce = Sector(Ce);
            Assert.Greater(ce.IndirectFire, 0, "Los morteros de CE apoyan todos sus accesos.");
            Assert.IsTrue(ce.Squads.Any(q => q.IsIndirect && q.Post == null));
            Assert.AreEqual(0, Sector(Pn).IndirectFire, 1e-12);
            Assert.AreEqual("AMP-1/PN", Sector(Pn).Squads[0].Callsign);
        }

        // ---------------------------------------------------------------- Bajas

        [Test]
        public void ContactsCauseCasualtiesThatDegradeTheSquadsAndTheirFire()
        {
            Link();
            Run(new SetAutoReplaceCommand(false));
            Threat(12);
            Until(() => _garrison.TotalKilled > 0 && _garrison.TotalWounded > 0, 4 * 1440, "Bajas en combate.");
            int lost = _garrison.TotalKilled + _garrison.TotalEvacuated;
            int men = _catalog.Perimeters.Sum(p => p.Garrison.Sum(g => g.Squad.Men));
            Assert.AreEqual(men + GarrisonState.InitialReserve + _garrison.TotalReceived - lost, _garrison.Soldiers.Count);
            Assert.AreEqual(_garrison.TotalKilled, _game.Context.Counters.Get(CombatCounters.Killed), 1e-9);
            Assert.AreEqual(_garrison.TotalWounded, _game.Context.Counters.Get(CombatCounters.Wounded), 1e-9);
            Assert.AreEqual(_garrison.TotalEvacuated, _game.Context.Counters.Get(CombatCounters.Evacuated), 1e-9);
            Assert.AreEqual(_garrison.TotalKilled, _garrison.Squads.Sum(q => q.Killed));
            Assert.AreEqual(_garrison.TotalWounded + _garrison.TotalEvacuated, _garrison.Squads.Sum(q => q.Wounded));
            int vacancies = _perimeter.Sectors.Sum(s => GarrisonState.Vacancies(s));
            Assert.Greater(vacancies, 0);
            Assert.AreEqual(0, _garrison.InTransitCount, "Sin cobertura automática no sale nadie de la reserva.");

            foreach (Soldier w in _garrison.Soldiers.Where(x => x.Status == SoldierStatus.Wounded)) Assert.Greater(w.Due, _perimeter.Minute - 1);
            foreach (Squad q in _garrison.Squads)
            {
                Assert.AreEqual(ExpectedManning(q), q.Manning, 1e-9, q.Callsign);
                Assert.AreEqual(q.Definition.Firepower * q.Manning * q.VeteranFactor * q.LightFactor * q.FatigueFire, q.Effective, 1e-12);
                Assert.AreEqual(q.Definition.Men, q.Present + q.Absent + q.Inbound);
            }

            Squad hit = _garrison.Squads.First(q => q.Absent > 0);
            Assert.Less(hit.Manning, 1.0);
            PerimeterContact withLosses = _perimeter.RecentContacts.FirstOrDefault(c => c.Losses.Length > 0);
            LogEntry kia = Latest(" MUERTO");
            Assert.IsTrue(kia.IsValid);
            Assert.AreEqual(Precedence.Priority, kia.Precedence, "Un muerto se comunica con prioridad.");
            StringAssert.Contains("BAJAS: ", kia.Message);
            if (withLosses != null) StringAssert.Contains(" DE ", withLosses.Losses);
        }

        [Test]
        public void UnmannedApproachLetsGroupsInAndHitsTheWholeSector()
        {
            Link();
            Run(new SetAutoReplaceCommand(false));
            Threat(12);
            Until(() => Latest("INFILTRACIÓN POR PARQUE DEL PABELLÓN ESTE, ACCESO SIN GUARNECER").IsValid, 4 * 1440, "Infiltración por el parque sin guarnecer.");
            LogEntry breach = Latest("INFILTRACIÓN POR PARQUE DEL PABELLÓN ESTE, ACCESO SIN GUARNECER");
            Assert.AreEqual(Precedence.Priority, breach.Precedence);
            StringAssert.Contains("ABATIDO EN EL INTERIOR DEL SECTOR", breach.Message);
        }

        // ---------------------------------------------------------------- Reemplazos

        [Test]
        public void ReserveCoversVacanciesByCriticalityAndHighCommandSendsReplacementsAtDawn()
        {
            Link();
            Run(new SetAutoReplaceCommand(false));
            Threat(12);
            Until(() => _perimeter.Sectors.Sum(s => GarrisonState.Vacancies(s)) >= 3, 4 * 1440, "Plazas vacantes.");
            Threat(0);
            int reserve = _garrison.ReserveCount;
            FrontSector target = _perimeter.Sectors.First(s => GarrisonState.Vacancies(s) > 0);
            int vacancies = GarrisonState.Vacancies(target);
            ReplaceCasualtiesCommand cover = Run(new ReplaceCasualtiesCommand(target.Sector.Id));
            Assert.AreEqual(GarrisonResult.Done, cover.Result);
            Assert.AreEqual(Math.Min(reserve, vacancies), cover.Sent);
            Assert.AreEqual(reserve - cover.Sent, _garrison.ReserveCount);
            Assert.AreEqual(cover.Sent, _garrison.InTransitCount);
            Assert.AreEqual("REEMPLAZOS EN MARCHA: 1 A DF (LLEGADA EN 52 MIN). RESERVA: 11 HOMBRES.", Latest("REEMPLAZOS EN MARCHA").Message);
            foreach (Soldier m in _garrison.Soldiers.Where(x => x.Status == SoldierStatus.InTransit)) Assert.AreSame(target, m.Squad.Sector, "Solo a ese sector.");

            Until(() => _garrison.InTransitCount == 0, (int)GarrisonState.TransitMinutes(target) + 2, "Reemplazos incorporados.");
            Assert.IsTrue(Latest(target.Callsign + ": INCORPORADOS A ").IsValid);
            Assert.AreEqual(cover.Sent, _game.Context.Counters.Get(CombatCounters.Dispatched), 1e-9);

            // Con la cobertura automática, la reserva sale cada 15 min y cubre antes a los tiradores y cargadores.
            Run(new SetAutoReplaceCommand(true));
            int before = _garrison.TotalDispatched;
            Minutes(GarrisonState.AllocateEvery + 1);
            if (_garrison.ReserveCount > 0) Assert.AreEqual(0, _perimeter.Sectors.Sum(s => s.Squads.Sum(q => q.Absent)), "Toda plaza vacante con reserva disponible queda cubierta.");
            Assert.GreaterOrEqual(_garrison.TotalDispatched, before);

            // Amanecer: llegan los reemplazos del Alto Mando hasta el tope de la reserva.
            Until(() => _game.CurrentTime.Hour == GarrisonState.ReplacementHour && _game.CurrentTime.Minute == 1, 1500, "Amanecer.");
            LogEntry dawn = Latest("DEL ALTO MANDO A BASE CENTRAL");
            Assert.IsTrue(dawn.IsValid);
            StringAssert.StartsWith("LLEGAN " + _garrison.DailyReplacements + " REEMPLAZOS", dawn.Message);
            Assert.AreEqual(_garrison.TotalReceived, _game.Context.Counters.Get(CombatCounters.Replacements), 1e-9);
        }

        [Test]
        public void ReserveIsCappedAndUpgradesRaiseReplacementsAndCare()
        {
            Link();
            Threat(0);
            Run(new SetAutoReplaceCommand(false));
            Assert.AreEqual(4, _garrison.DailyReplacements);
            Assert.AreEqual(40, _garrison.ReserveCap);
            // Con el Hospital de Campaña sostenido (0.0.51) la recuperación ya va más deprisa que la base de 72 h.
            double held = _game.Context.Modifiers.Factor(StatKeys.CasualtyRecovery);
            Assert.Greater(held, 1.1);
            Assert.AreEqual(72 * 60 / held, _garrison.RecoveryMinutes, 1e-9);
            _game.Context.Modifiers.SetSource("test.cap", new[] { new StatModifier(StatKeys.ReplacementPool, ModifierKind.Add, -26) });
            Assert.AreEqual(14, _garrison.ReserveCap);
            Until(() => _garrison.TotalReceived + _garrison.TotalTurnedAway > 0, 1500, "Llegada de reemplazos.");
            Assert.AreEqual(14, _garrison.ReserveCount, "Reserva al tope.");
            Assert.AreEqual(2, _garrison.TotalTurnedAway);
            Assert.AreEqual("LLEGAN 2 REEMPLAZOS DEL ALTO MANDO A BASE CENTRAL (1 CABO); 2 DESVIADOS A OTRAS UNIDADES POR TENER LA RESERVA COMPLETA. RESERVA: 14 DE 14 HOMBRES. "
                + "PLAZAS SIN CUBRIR EN EL PERÍMETRO: 0.", Latest("DEL ALTO MANDO A BASE CENTRAL").Message);
            _game.Context.Modifiers.ClearSource("test.cap");

            SetAmount(ItemKeys.Fuel, 1000);
            SetAmount(ItemKeys.SpareParts, 400);
            SetAmount("res.chemicals", 400);
            SetAmount(ItemKeys.Scrap, 1000);
            SetAmount("cmp.pallet", 50);
            Assert.IsTrue(Run(new PurchaseUpgradeCommand("upg.front.replacements")).Succeeded);
            Assert.IsTrue(Run(new PurchaseUpgradeCommand("upg.front.aidpost")).Succeeded);
            Assert.IsTrue(Run(new PurchaseUpgradeCommand("upg.front.barracks")).Succeeded);
            Assert.AreEqual(6, _garrison.DailyReplacements);
            Assert.AreEqual(60, _garrison.ReserveCap);
            Assert.AreEqual(72 * 60 / (held + 0.3), _garrison.RecoveryMinutes, 1e-6, "El puesto de socorro suma un 30 % a la del hospital.");
            Assert.AreEqual(0.9, _garrison.CasualtyFactor, 1e-12);
        }

        [Test]
        public void LightlyWoundedReturnToTheirSquadOrToTheReserveIfTheirPlaceWasCovered()
        {
            Link();
            Run(new SetAutoReplaceCommand(false));
            Threat(12);
            Until(() => _garrison.WoundedCount >= 2, 4 * 1440, "Heridos leves en el puesto de socorro.");
            Threat(0);
            Soldier[] wounded = _garrison.Soldiers.Where(x => x.Status == SoldierStatus.Wounded && x.Squad != null).Take(2).ToArray();
            Soldier back = wounded[0];
            Soldier covered = wounded[1];
            Squad home = back.Squad;
            int slot = back.Slot;
            int serial = covered.Serial;

            // Se cubre la plaza del segundo herido: al recibir el alta pasa a la reserva.
            Run(new ReplaceCasualtiesCommand(covered.Squad.Sector.Sector.Id));
            Assert.IsNull(covered.Squad, "La plaza del herido ya está cubierta.");
            if (back.Squad == null) Assert.Inconclusive("Ambos heridos eran del mismo sector y la reserva cubrió las dos plazas.");

            long due = Math.Max(back.Due, covered.Due);
            Until(() => _perimeter.Minute > due + (long)GarrisonState.TransitMinutes(home.Sector) + 1, (int)(due - _perimeter.Minute) + 200, "Alta y regreso.");
            Assert.AreEqual(SoldierStatus.Fit, back.Status);
            Assert.AreSame(back, home.MemberAt(slot), "El herido recupera su plaza.");
            Assert.IsTrue(Latest("ALTA EN EL PUESTO DE SOCORRO").IsValid);
            // 0.0.96: el alta, el regreso y la incorporación dicen palabra por palabra lo que decía su concatenación.
            Assert.AreEqual("ALTA EN EL PUESTO DE SOCORRO: SDO. AGUILAR CALVO, J. (FUSILERO DE FUS-2/AD) VUELVE A SU ESCUADRA, LLEGADA EN 110 MIN.",
                Latest(" VUELVE A SU ESCUADRA, LLEGADA EN ").Message);
            Assert.AreEqual("AD: INCORPORADOS A FUS-2/AD 1 HERIDO RECUPERADO (SDO. AGUILAR CALVO, J., FUSILERO). 8 DE 8 HOMBRES, PLANTILLA COMPLETA.",
                Latest(" HERIDO RECUPERADO (").Message);
            Assert.AreEqual("ALTA EN EL PUESTO DE SOCORRO: 1 HERIDO RECUPERADO PASA A LA RESERVA; SU PLAZA YA ESTABA CUBIERTA. RESERVA: 20 HOMBRES.",
                Latest(" PASA A LA RESERVA; SU PLAZA YA ESTABA CUBIERTA").Message);
            Soldier again = _garrison.Soldiers.First(x => x.Serial == serial);
            Assert.AreEqual(SoldierStatus.Reserve, again.Status);
            Assert.GreaterOrEqual(_garrison.TotalRecovered, 2);
        }

        /// <summary>Los partes propios de la jefatura de personal (no los de fatiga, descanso o puestos, que firma también).</summary>
        private static bool Own(string m) =>
            m.StartsWith("ESTADILLO DE LA GUARNICIÓN", StringComparison.Ordinal) || m.StartsWith("REEMPLAZOS EN MARCHA: ", StringComparison.Ordinal)
            || m.Contains(": INCORPORADOS A ") || m.Contains(") FORMADA E INSTRUIDA EN BASE CENTRAL") || m.Contains(" REPLEGADA EN BASE CENTRAL Y DISUELTA: ")
            || m.StartsWith("ALTA EN EL PUESTO DE SOCORRO: ", StringComparison.Ordinal) || m.StartsWith("RELACIÓN DE BAJAS DE LAS ÚLTIMAS 24 H: ", StringComparison.Ordinal)
            || m.StartsWith("ASCENSOS EN CAMPAÑA (", StringComparison.Ordinal) || m.StartsWith("LLEGAN ", StringComparison.Ordinal)
            || (m.Contains(" EN POSICIÓN EN ") && m.EndsWith(" HOMBRES.", StringComparison.Ordinal) && !m.Contains("("));

        /// <summary>
        /// 0.0.96: los partes de la jefatura de personal se componen en el búfer del sistema y dicen palabra por palabra lo
        /// que decía su concatenación: el estadillo, una escuadra formada y en posición, la cobertura por orden y la
        /// automática con uno o varios sectores, las incorporaciones de uno o dos reemplazos con y sin plantilla completa,
        /// las juntas de ascensos con más de doce, las relaciones de bajas (con muertos, evacuados y leves, solo con leves y
        /// sin bajas), los reemplazos del Alto Mando con sus cabos, un repliegue y las altas que pasan a la reserva.
        /// </summary>
        [Test]
        public void TheGarrisonsPartsSayWordForWordWhatTheirConcatenationSaid()
        {
            var sink = new ListLogSink();
            _game.Log.AddSink(sink);
            Link();
            Stock();
            Assert.AreEqual(GarrisonResult.Done, Run(new FormSquadCommand(Hc, "sqd.mg")).Result);
            Run(new SetAutoReplaceCommand(false));
            Threat(12);
            Until(() => _perimeter.Sectors.Sum(s => GarrisonState.Vacancies(s)) >= 3 && _garrison.WoundedCount >= 2, 4 * 1440, "Plazas vacantes y heridos leves.");
            FrontSector target = _perimeter.Sectors.First(s => GarrisonState.Vacancies(s) > 0);
            Assert.AreEqual(GarrisonResult.Done, Run(new ReplaceCasualtiesCommand(target.Sector.Id)).Result);
            Threat(3);
            Run(new SetAutoReplaceCommand(true));
            Minutes(2 * 1440);
            Squad mg = _garrison.Squads.First(q => q.Status == SquadStatus.Posted && q.Definition.Id == "sqd.mg");
            Assert.AreEqual(GarrisonResult.Done, Run(new WithdrawSquadCommand(mg.Id)).Result);
            Threat(0);
            Minutes(2 * 1440);

            string[] expected =
            {
                "Routine · ESTADILLO DE LA GUARNICIÓN DEL PERÍMETRO: 26 ESCUADRAS, 152 HOMBRES EN POSICIÓN, 56 DE ELLOS CABOS Y SUBOFICIALES; 79 VETERANOS Y 18 NOVATOS. RESERVA DE REEMPLAZOS EN BASE CENTRAL: 12 HOMBRES. EL ALTO MANDO ENVÍA 4 REEMPLAZOS DIARIOS A LAS 06:00.",
                "Routine · REEMPLAZOS EN MARCHA: 1 A DF (LLEGADA EN 52 MIN). RESERVA: 7 HOMBRES.",
                "Routine · REEMPLAZOS EN MARCHA: 1 A AD (LLEGADA EN 110 MIN), 1 A CE (LLEGADA EN 2.3 H). RESERVA: 5 HOMBRES.",
                "Routine · DF: INCORPORADOS A FUS-3/DF 1 REEMPLAZO (SDO. SEGURA CANO, L., FUSILERO). 8 DE 8 HOMBRES, PLANTILLA COMPLETA.",
                "Routine · AD: INCORPORADOS A FUS-2/AD 1 REEMPLAZO (SDO. LUQUE GIMÉNEZ, Ó., FUSILERO). 8 DE 8 HOMBRES, PLANTILLA COMPLETA.",
                "Routine · CE: INCORPORADOS A FUS-4/CE 1 REEMPLAZO (SDO. PASTOR ARIAS, S., TIRADOR SELECTO). 8 DE 8 HOMBRES, PLANTILLA COMPLETA.",
                "Routine · REEMPLAZOS EN MARCHA: 1 A DF (LLEGADA EN 52 MIN). RESERVA: 4 HOMBRES.",
                "Routine · AMT-4/HC (EQUIPO DE AMETRALLADORA MEDIA) FORMADA E INSTRUIDA EN BASE CENTRAL. EN MARCHA HACIA HC, LLEGADA EN 64 MIN.",
                "Routine · DF: INCORPORADOS A FUS-4/DF 1 REEMPLAZO (SDO. CRUZ ÁLVAREZ, J., JEFE DE EQUIPO). 8 DE 8 HOMBRES, PLANTILLA COMPLETA.",
                "Routine · HC: AMT-4/HC EN POSICIÓN EN PARQUE DEL PABELLÓN ESTE. 4 DE 4 HOMBRES.",
                "Routine · ASCENSOS EN CAMPAÑA (20): SDO. 1.º RIVAS VIDAL, R. (FUS-3/PN) A CABO; SDO. CABRERA MARÍN, J. (FUS-3/PN) A SOLDADO DE PRIMERA; SDO. ARIAS CORTÉS, M. (FUS-3/PN) A SOLDADO DE PRIMERA; SDO. VÁZQUEZ PARRA, A. (AMT-1/DF) A SOLDADO DE PRIMERA; SDO. NAVARRO ESPINOSA, E. (FUS-2/DF) A SOLDADO DE PRIMERA; SDO. PASCUAL HERRERO, R. (FUS-2/DF) A SOLDADO DE PRIMERA; SDO. CAMPOS IGLESIAS, R. (FUS-4/DF) A SOLDADO DE PRIMERA; SDO. MOYA BRAVO, C. (FUS-1/HC) A SOLDADO DE PRIMERA; SDO. VIDAL HERNÁNDEZ, J. (FUS-2/ZI) A SOLDADO DE PRIMERA; SDO. MÁRQUEZ MONTES, S. (FUS-2/ZI) A SOLDADO DE PRIMERA; SDO. SORIANO RAMOS, E. (FUS-2/ZI) A SOLDADO DE PRIMERA; SDO. MARTÍNEZ CASTILLO, M. (FUS-3/ZI) A SOLDADO DE PRIMERA; Y 8 MÁS.",
                "Routine · REEMPLAZOS EN MARCHA: 2 A CE (LLEGADA EN 2.3 H). RESERVA: 2 HOMBRES.",
                "Routine · REEMPLAZOS EN MARCHA: 1 A HC (LLEGADA EN 64 MIN), 1 A AD (LLEGADA EN 110 MIN). RESERVA: 0 HOMBRES.",
                "Routine · CE: INCORPORADOS A FUS-4/CE 1 REEMPLAZO (SDO. FRANCO LEÓN, E., FUSILERO). 8 DE 8 HOMBRES, PLANTILLA COMPLETA.",
                "Routine · CE: INCORPORADOS A FUS-5/CE 1 REEMPLAZO (SDO. ORTEGA RODRÍGUEZ, H., TIRADOR SELECTO). 8 DE 8 HOMBRES, PLANTILLA COMPLETA.",
                "Routine · HC: INCORPORADOS A FUS-3/HC 1 REEMPLAZO (SDO. NAVARRO GALLEGO, M., JEFE DE ESCUADRA). 8 DE 8 HOMBRES, PLANTILLA COMPLETA.",
                "Routine · AD: INCORPORADOS A FUS-2/AD 1 REEMPLAZO (SDO. RAMOS VERA, J., FUSILERO). 8 DE 8 HOMBRES, PLANTILLA COMPLETA.",
                "Priority · RELACIÓN DE BAJAS DE LAS ÚLTIMAS 24 H: 3 MUERTOS: CBO. MONTERO BENÍTEZ, J., FUS-4/DF; SDO. 1.º CALVO PRIETO, M., FUS-5/ZI; CBO. DOMÍNGUEZ MENDOZA, T., ACC-3/CE. 4 HERIDOS GRAVES EVACUADOS: SDO. 1.º CANO CASTILLO, M., FUS-3/DF; SDO. 1.º IBÁÑEZ ARROYO, M., FUS-4/CE; CBO. GARCÍA VELASCO, I., AMT-2/HC; SDO. 1.º FLORES GALLARDO, E., FUS-5/CE. 9 HERIDOS LEVES EN EL PUESTO DE SOCORRO.",
                "Routine · LLEGAN 4 REEMPLAZOS DEL ALTO MANDO A BASE CENTRAL (1 CABO). RESERVA: 4 DE 40 HOMBRES. PLAZAS SIN CUBRIR EN EL PERÍMETRO: 8.",
                "Routine · REEMPLAZOS EN MARCHA: 1 A PN (LLEGADA EN 36 MIN), 1 A HC (LLEGADA EN 64 MIN), 2 A CE (LLEGADA EN 2.3 H). RESERVA: 0 HOMBRES.",
                "Routine · PN: INCORPORADOS A FUS-3/PN 1 REEMPLAZO (SDO. VEGA MOYA, J., JEFE DE ESCUADRA). 8 DE 8 HOMBRES, PLANTILLA COMPLETA.",
                "Routine · HC: INCORPORADOS A AMT-2/HC 1 REEMPLAZO (CBO. FERNÁNDEZ MARTÍN, A., TIRADOR). 4 DE 4 HOMBRES, PLANTILLA COMPLETA.",
                "Routine · CE: INCORPORADOS A ACC-3/CE 1 REEMPLAZO (SDO. AGUILAR MORALES, L., TIRADOR). 3 DE 3 HOMBRES, PLANTILLA COMPLETA.",
                "Routine · CE: INCORPORADOS A FUS-5/CE 1 REEMPLAZO (SDO. GÓMEZ NAVARRO, B., TIRADOR SELECTO). 7 DE 8 HOMBRES.",
                "Routine · ASCENSOS EN CAMPAÑA (23): SDO. 1.º ROMERO TORRES, I. (AMP-1/PN) A CABO; SDO. ESTEBAN ALONSO, E. (AMT-2/PN) A SOLDADO DE PRIMERA; CBO. MARTÍ MENDOZA, E. (FUS-4/PN) A CABO PRIMERO; SDO. CRUZ GARRIDO, M. (AMT-1/DF) A SOLDADO DE PRIMERA; SDO. MÉNDEZ SUÁREZ, R. (FUS-4/DF) A SOLDADO DE PRIMERA; SDO. GUTIÉRREZ SILVA, S. (FUS-1/HC) A SOLDADO DE PRIMERA; SDO. 1.º MOYA BRAVO, C. (FUS-1/HC) A CABO; CBO. SANTANA PEÑA, R. (AMT-2/HC) A CABO PRIMERO; CBO. 1.º MORENO SÁEZ, P. (FUS-3/ZI) A SARGENTO; SDO. 1.º MARTÍNEZ CASTILLO, M. (FUS-3/ZI) A CABO; CBO. CANO NÚÑEZ, S. (FUS-2/AD) A CABO PRIMERO; SDO. VICENTE SOTO, A. (FUS-2/AD) A SOLDADO DE PRIMERA; Y 11 MÁS.",
                "Priority · RELACIÓN DE BAJAS DE LAS ÚLTIMAS 24 H: 5 MUERTOS: SDO. 1.º CABRERA VELASCO, C., FUS-4/CE; SDO. 1.º SOTO PRIETO, R., ACC-3/CE; CBO. 1.º CRUZ GUTIÉRREZ, R., FUS-4/AD; CBO. 1.º LÓPEZ MARTÍN, A., FUS-5/ZI; CBO. ROJAS HIDALGO, J., FUS-2/AD. 2 HERIDOS GRAVES EVACUADOS: SDO. 1.º RÍOS VELASCO, G., FUS-3/ZI; CBO. PRIETO CRESPO, E., AMT-1/ZI. 9 HERIDOS LEVES EN EL PUESTO DE SOCORRO.",
                "Routine · LLEGAN 4 REEMPLAZOS DEL ALTO MANDO A BASE CENTRAL (1 CABO). RESERVA: 4 DE 40 HOMBRES. PLAZAS SIN CUBRIR EN EL PERÍMETRO: 20.",
                "Routine · REEMPLAZOS EN MARCHA: 1 A ZI (LLEGADA EN 82 MIN), 1 A AD (LLEGADA EN 110 MIN), 2 A CE (LLEGADA EN 2.3 H). RESERVA: 0 HOMBRES.",
                "Routine · ZI: INCORPORADOS A AMT-1/ZI 1 REEMPLAZO (CBO. GUTIÉRREZ NAVARRO, G., TIRADOR). 4 DE 4 HOMBRES, PLANTILLA COMPLETA.",
                "Routine · AD: INCORPORADOS A AMP-1/AD 1 REEMPLAZO (SDO. MOYA VEGA, M., TIRADOR). 2 DE 2 HOMBRES, PLANTILLA COMPLETA.",
                "Routine · CE: INCORPORADOS A ACC-3/CE 2 REEMPLAZOS (SDO. PRIETO MÁRQUEZ, A., TIRADOR; SDO. CARMONA ROJAS, B., CARGADOR). 3 DE 3 HOMBRES, PLANTILLA COMPLETA.",
                "Routine · AMT-2/PN REPLEGADA EN BASE CENTRAL Y DISUELTA: 4 HOMBRES PASAN A LA RESERVA; AMETRALLADORA MEDIA 7.62 SOBRE TRÍPODE DE VUELTA AL PARQUE.",
                "Routine · REEMPLAZOS EN MARCHA: 1 A HC (LLEGADA EN 64 MIN), 2 A AD (LLEGADA EN 110 MIN), 1 A CE (LLEGADA EN 2.3 H). RESERVA: 0 HOMBRES.",
                "Routine · HC: INCORPORADOS A FUS-1/HC 1 REEMPLAZO (SDO. 1.º PASTOR PEÑA, J., TIRADOR SELECTO). 8 DE 8 HOMBRES, PLANTILLA COMPLETA.",
                "Routine · AD: INCORPORADOS A FUS-2/AD 1 REEMPLAZO (SDO. 1.º ESTEBAN ALONSO, E., TIRADOR SELECTO). 8 DE 8 HOMBRES, PLANTILLA COMPLETA.",
                "Routine · AD: INCORPORADOS A AMT-3/AD 1 REEMPLAZO (CBO. 1.º PASTOR RUBIO, N., JEFE DE EQUIPO). 3 DE 4 HOMBRES.",
                "Routine · CE: INCORPORADOS A FUS-5/CE 1 REEMPLAZO (CBO. MORENO MARTÍN, L., JEFE DE ESCUADRA). 7 DE 8 HOMBRES.",
                "Routine · ASCENSOS EN CAMPAÑA (8): CBO. MORENO MARTÍN, L. (FUS-5/CE) A CABO PRIMERO; SDO. 1.º PASTOR PEÑA, J. (FUS-1/HC) A CABO; SDO. 1.º BLANCO JIMÉNEZ, A. (FUS-4/PN) A CABO; SDO. 1.º NAVARRO ESPINOSA, E. (FUS-2/DF) A CABO; SDO. 1.º GUTIÉRREZ SILVA, S. (FUS-1/HC) A CABO; CBO. 1.º MORA VICENTE, R. (FUS-4/AD) A SARGENTO; CBO. MOLINA SUÁREZ, M. (AMT-4/HC) A CABO PRIMERO; SDO. RAMOS VERA, J. (FUS-2/AD) A SOLDADO DE PRIMERA.",
                "Routine · ALTA EN EL PUESTO DE SOCORRO: 1 HERIDO RECUPERADO PASA A LA RESERVA; SU PLAZA YA ESTABA CUBIERTA. RESERVA: 1 HOMBRES.",
                "Routine · REEMPLAZOS EN MARCHA: 1 A PN (LLEGADA EN 36 MIN). RESERVA: 0 HOMBRES.",
                "Routine · PN: INCORPORADOS A FUS-3/PN 1 REEMPLAZO (SDO. AGUILAR CALVO, J., FUSILERO). 8 DE 8 HOMBRES, PLANTILLA COMPLETA.",
                "Routine · ALTA EN EL PUESTO DE SOCORRO: 1 HERIDO RECUPERADO PASA A LA RESERVA; SU PLAZA YA ESTABA CUBIERTA. RESERVA: 1 HOMBRES.",
                "Routine · REEMPLAZOS EN MARCHA: 1 A DF (LLEGADA EN 52 MIN). RESERVA: 0 HOMBRES.",
                "Routine · DF: INCORPORADOS A FUS-2/DF 1 REEMPLAZO (CBO. GUERRERO AGUILAR, S., FUSILERO). 7 DE 8 HOMBRES.",
                "Routine · RELACIÓN DE BAJAS DE LAS ÚLTIMAS 24 H: 2 HERIDOS LEVES EN EL PUESTO DE SOCORRO.",
                "Routine · LLEGAN 4 REEMPLAZOS DEL ALTO MANDO A BASE CENTRAL (1 CABO). RESERVA: 4 DE 40 HOMBRES. PLAZAS SIN CUBRIR EN EL PERÍMETRO: 12.",
                "Routine · REEMPLAZOS EN MARCHA: 2 A DF (LLEGADA EN 52 MIN), 2 A ZI (LLEGADA EN 82 MIN). RESERVA: 0 HOMBRES.",
                "Routine · DF: INCORPORADOS A FUS-2/DF 1 REEMPLAZO (SDO. RUIZ MEDINA, C., FUSILERO). 8 DE 8 HOMBRES, PLANTILLA COMPLETA.",
                "Routine · DF: INCORPORADOS A FUS-4/DF 1 REEMPLAZO (SDO. ÁLVAREZ DIEZ, J., FUSILERO). 8 DE 8 HOMBRES, PLANTILLA COMPLETA.",
                "Routine · ZI: INCORPORADOS A FUS-3/ZI 2 REEMPLAZOS (CBO. LORENZO SERRANO, P., JEFE DE EQUIPO; SDO. CARRASCO RAMÍREZ, I., FUSILERO). 8 DE 8 HOMBRES, PLANTILLA COMPLETA.",
                "Routine · ALTA EN EL PUESTO DE SOCORRO: 1 HERIDO RECUPERADO PASA A LA RESERVA; SU PLAZA YA ESTABA CUBIERTA. RESERVA: 1 HOMBRES.",
                "Routine · REEMPLAZOS EN MARCHA: 1 A ZI (LLEGADA EN 82 MIN). RESERVA: 0 HOMBRES.",
                "Routine · ALTA EN EL PUESTO DE SOCORRO: 1 HERIDO RECUPERADO PASA A LA RESERVA; SU PLAZA YA ESTABA CUBIERTA. RESERVA: 1 HOMBRES.",
                "Routine · ZI: INCORPORADOS A FUS-5/ZI 1 REEMPLAZO (CBO. RUBIO MARTÍ, P., JEFE DE EQUIPO). 6 DE 8 HOMBRES.",
                "Routine · ALTA EN EL PUESTO DE SOCORRO: 1 HERIDO RECUPERADO PASA A LA RESERVA; SU PLAZA YA ESTABA CUBIERTA. RESERVA: 2 HOMBRES.",
                "Routine · REEMPLAZOS EN MARCHA: 2 A ZI (LLEGADA EN 82 MIN). RESERVA: 0 HOMBRES.",
                "Routine · ALTA EN EL PUESTO DE SOCORRO: 1 HERIDO RECUPERADO PASA A LA RESERVA; SU PLAZA YA ESTABA CUBIERTA. RESERVA: 1 HOMBRES.",
                "Routine · REEMPLAZOS EN MARCHA: 1 A AD (LLEGADA EN 110 MIN). RESERVA: 0 HOMBRES.",
                "Routine · ZI: INCORPORADOS A FUS-5/ZI 2 REEMPLAZOS (SDO. 1.º SERRANO VICENTE, F., FUSILERO; SGTO. HERRERO NÚÑEZ, M., FUSILERO). 8 DE 8 HOMBRES, PLANTILLA COMPLETA.",
                "Routine · AD: INCORPORADOS A FUS-4/AD 1 REEMPLAZO (SDO. 1.º GALLEGO GALÁN, G., JEFE DE EQUIPO). 7 DE 8 HOMBRES.",
                "Routine · ALTA EN EL PUESTO DE SOCORRO: 1 HERIDO RECUPERADO PASA A LA RESERVA; SU PLAZA YA ESTABA CUBIERTA. RESERVA: 1 HOMBRES.",
                "Routine · REEMPLAZOS EN MARCHA: 1 A AD (LLEGADA EN 110 MIN). RESERVA: 0 HOMBRES.",
                "Routine · ALTA EN EL PUESTO DE SOCORRO: 1 HERIDO RECUPERADO PASA A LA RESERVA; SU PLAZA YA ESTABA CUBIERTA. RESERVA: 1 HOMBRES.",
                "Routine · REEMPLAZOS EN MARCHA: 1 A CE (LLEGADA EN 2.3 H). RESERVA: 0 HOMBRES.",
                "Routine · ALTA EN EL PUESTO DE SOCORRO: 1 HERIDO RECUPERADO PASA A LA RESERVA; SU PLAZA YA ESTABA CUBIERTA. RESERVA: 1 HOMBRES.",
                "Routine · REEMPLAZOS EN MARCHA: 1 A CE (LLEGADA EN 2.3 H). RESERVA: 0 HOMBRES.",
                "Routine · AD: INCORPORADOS A FUS-4/AD 1 REEMPLAZO (SGTO. LUQUE MÉNDEZ, J., FUSILERO). 8 DE 8 HOMBRES, PLANTILLA COMPLETA.",
                "Routine · CE: INCORPORADOS A FUS-4/CE 1 REEMPLAZO (SDO. ORTEGA RODRÍGUEZ, H., FUSILERO). 8 DE 8 HOMBRES, PLANTILLA COMPLETA.",
                "Routine · CE: INCORPORADOS A FUS-5/CE 1 REEMPLAZO (SDO. 1.º AGUILAR CABRERA, S., FUSILERO). 8 DE 8 HOMBRES, PLANTILLA COMPLETA.",
                "Routine · ASCENSOS EN CAMPAÑA (4): CBO. 1.º MORENO MARTÍN, L. (FUS-5/CE) A SARGENTO; SDO. 1.º GALLEGO GALÁN, G. (FUS-4/AD) A CABO; CBO. GUTIÉRREZ SILVA, S. (FUS-1/HC) A CABO PRIMERO; CBO. RUBIO MARTÍ, P. (FUS-5/ZI) A CABO PRIMERO.",
                "Routine · ALTA EN EL PUESTO DE SOCORRO: 1 HERIDO RECUPERADO PASA A LA RESERVA; SU PLAZA YA ESTABA CUBIERTA. RESERVA: 1 HOMBRES.",
                "Routine · REEMPLAZOS EN MARCHA: 1 A AD (LLEGADA EN 110 MIN). RESERVA: 0 HOMBRES.",
                "Routine · ALTA EN EL PUESTO DE SOCORRO: 1 HERIDO RECUPERADO PASA A LA RESERVA; SU PLAZA YA ESTABA CUBIERTA. RESERVA: 1 HOMBRES.",
                "Routine · AD: INCORPORADOS A AMT-3/AD 1 REEMPLAZO (SDO. 1.º MARTÍN TORRES, A., PROVEEDOR). 4 DE 4 HOMBRES, PLANTILLA COMPLETA.",
                "Routine · ALTA EN EL PUESTO DE SOCORRO: 1 HERIDO RECUPERADO PASA A LA RESERVA; SU PLAZA YA ESTABA CUBIERTA. RESERVA: 2 HOMBRES.",
                "Routine · RELACIÓN DE BAJAS DE LAS ÚLTIMAS 24 H: SIN BAJAS.",
                "Routine · LLEGAN 4 REEMPLAZOS DEL ALTO MANDO A BASE CENTRAL (1 CABO). RESERVA: 6 DE 40 HOMBRES. PLAZAS SIN CUBRIR EN EL PERÍMETRO: 0.",
                "Routine · ALTA EN EL PUESTO DE SOCORRO: 1 HERIDO RECUPERADO PASA A LA RESERVA; SU PLAZA YA ESTABA CUBIERTA. RESERVA: 7 HOMBRES.",
                "Routine · ALTA EN EL PUESTO DE SOCORRO: 1 HERIDO RECUPERADO PASA A LA RESERVA; SU PLAZA YA ESTABA CUBIERTA. RESERVA: 8 HOMBRES.",
                "Routine · ALTA EN EL PUESTO DE SOCORRO: 1 HERIDO RECUPERADO PASA A LA RESERVA; SU PLAZA YA ESTABA CUBIERTA. RESERVA: 9 HOMBRES.",
                "Routine · ALTA EN EL PUESTO DE SOCORRO: 1 HERIDO RECUPERADO PASA A LA RESERVA; SU PLAZA YA ESTABA CUBIERTA. RESERVA: 10 HOMBRES.",
            };
            string[] said = sink.Entries.Where(e => e.Origin == GarrisonState.Callsign && Own(e.Message)).Select(e => e.Precedence + " · " + e.Message).ToArray();
            CollectionAssert.AreEqual(expected, said);
        }

        /// <summary>
        /// 0.0.96: una escuadra a la que llegan en el mismo minuto reemplazos y heridos recuperados lo dice palabra por
        /// palabra como su concatenación, con cada parte en singular o en plural, y también la que solo recibe heridos
        /// recuperados; dos hombres de la reserva heridos con la misma alta vuelven a ella en plural (la partida se guarda
        /// y se carga con esos hombres en camino o heridos y la misma hora).
        /// </summary>
        [Test]
        public void ReplacementsAndRecoveredWoundedArrivingTogetherSayWordForWordWhatTheirConcatenationSaid()
        {
            Link();
            Squad[] full = _garrison.Squads.Where(q => q.Status == SquadStatus.Posted && q.IsComplete && q.Definition.Men >= 3).Take(3).ToArray();
            Assert.AreEqual(3, full.Length);
            long due = _perimeter.Minute + 3;

            // Por escuadra y plaza: herido recuperado (true) o reemplazo (false).
            bool[][] arriving = { new[] { false, true, true }, new[] { false, false, true }, new[] { true, true } };
            var storage = new MemorySaveStorage();
            var saves = new SaveGameService(storage, new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            string text;
            Assert.IsTrue(storage.TryRead("save", out text));
            JsonObject doc = JsonReader.ParseObject(text);
            JsonObject g = doc.GetObject("game");
            JsonArray soldiers = g.GetObject("participants").GetObject("cmb.garrison").GetArray("soldiers");
            int changed = 0;
            for (int i = 0; i < soldiers.Count; i++)
            {
                JsonObject o = soldiers[i].AsObject();
                int q = Array.FindIndex(full, x => x.Id == o.GetInt("q", 0));
                int k = o.GetInt("k", -1);
                if (q < 0 || k < 0 || k >= arriving[q].Length) continue;
                o.Set("s", (int)SoldierStatus.InTransit).Set("d", due).Set("r", arriving[q][k]);
                changed++;
            }

            Assert.AreEqual(8, changed);

            // Dos hombres de la reserva, heridos con la misma alta: su plaza ya está cubierta y vuelven a la reserva.
            int wounded = 0;
            for (int i = 0; i < soldiers.Count && wounded < 2; i++)
            {
                JsonObject o = soldiers[i].AsObject();
                if (o.GetInt("s", -1) != (int)SoldierStatus.Reserve) continue;
                o.Set("s", (int)SoldierStatus.Wounded).Set("d", due);
                wounded++;
            }

            Assert.AreEqual(2, wounded);
            doc.Set("checksum", SaveDocument.Checksum(g));
            storage.Overwrite("save", JsonWriter.Write(doc));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                var sink = new ListLogSink();
                load.Game.Log.AddSink(sink);
                load.Game.Step(5L * _tps);
                string[] expected =
                {
                    "Routine · PN: INCORPORADOS A AMT-2/PN 1 REEMPLAZO Y 2 HERIDOS RECUPERADOS (CBO. 1.º PASTOR RUBIO, N., JEFE DE EQUIPO; CBO. MORENO MARTÍN, L., TIRADOR; SDO. ESTEBAN ALONSO, E., CARGADOR). 4 DE 4 HOMBRES, PLANTILLA COMPLETA.",
                    "Routine · PN: INCORPORADOS A FUS-3/PN 2 REEMPLAZOS Y 1 HERIDO RECUPERADO (SGTO. LUQUE MÉNDEZ, J., JEFE DE ESCUADRA; SDO. 1.º RIVAS VIDAL, R., JEFE DE EQUIPO; SDO. 1.º CANO GUTIÉRREZ, R., FUSILERO). 8 DE 8 HOMBRES, PLANTILLA COMPLETA.",
                    "Routine · PN: INCORPORADOS A FUS-4/PN 2 HERIDOS RECUPERADOS (CBO. MARTÍ MENDOZA, E., JEFE DE ESCUADRA; SDO. 1.º BLANCO JIMÉNEZ, A., JEFE DE EQUIPO). 8 DE 8 HOMBRES, PLANTILLA COMPLETA.",
                };
                string[] said = sink.Entries.Where(e => e.Origin == GarrisonState.Callsign && e.Message.Contains(": INCORPORADOS A ")).Select(e => e.Precedence + " · " + e.Message).ToArray();
                CollectionAssert.AreEqual(expected, said);
                said = sink.Entries.Where(e => e.Origin == GarrisonState.Callsign && e.Message.StartsWith("ALTA EN EL PUESTO DE SOCORRO: ", StringComparison.Ordinal)).Select(e => e.Precedence + " · " + e.Message).ToArray();
                CollectionAssert.AreEqual(new[] { "Routine · ALTA EN EL PUESTO DE SOCORRO: 2 HERIDOS RECUPERADOS PASAN A LA RESERVA; SU PLAZA YA ESTABA CUBIERTA. RESERVA: 12 HOMBRES." }, said);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        /// <summary>
        /// 0.0.96: una escuadra que se repliega con un solo hombre lo dice en singular, palabra por palabra como su
        /// concatenación (la partida se guarda y se carga con los demás fuera de la escuadra).
        /// </summary>
        [Test]
        public void ASquadWithdrawnWithASingleManSaysItWordForWord()
        {
            Link();
            Run(new SetAutoReplaceCommand(false));
            Squad alone = _garrison.Squads.First(q => q.Status == SquadStatus.Posted && q.Post != null && q.IsComplete && q.Definition.Men >= 3 && _garrison.Squads.Count(x => x.Sector == q.Sector) > 1);
            var storage = new MemorySaveStorage();
            var saves = new SaveGameService(storage, new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            string text;
            Assert.IsTrue(storage.TryRead("save", out text));
            JsonObject doc = JsonReader.ParseObject(text);
            JsonObject g = doc.GetObject("game");
            JsonObject garrison = g.GetObject("participants").GetObject("cmb.garrison");
            JsonArray soldiers = garrison.GetArray("soldiers");
            var kept = new JsonArray();
            for (int i = 0; i < soldiers.Count; i++)
            {
                JsonObject o = soldiers[i].AsObject();
                if (o.GetInt("q", 0) != alone.Id || o.GetInt("k", -1) == 0) kept.Add(soldiers[i]);
            }

            Assert.AreEqual(soldiers.Count - (alone.Definition.Men - 1), kept.Count);
            garrison.Set("soldiers", kept);
            doc.Set("checksum", SaveDocument.Checksum(g));
            storage.Overwrite("save", JsonWriter.Write(doc));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                var sink = new ListLogSink();
                load.Game.Log.AddSink(sink);
                var withdraw = new WithdrawSquadCommand(alone.Id);
                load.Game.Enqueue(withdraw);
                load.Game.Step(1);
                Assert.AreEqual(GarrisonResult.Done, withdraw.Result);
                for (int i = 0; i < 600 && !sink.Entries.Any(e => e.Message.Contains(" REPLEGADA EN BASE CENTRAL")); i++) load.Game.Step(_tps);
                string[] said = sink.Entries.Where(e => e.Origin == GarrisonState.Callsign && e.Message.Contains(" REPLEGADA EN BASE CENTRAL")).Select(e => e.Precedence + " · " + e.Message).ToArray();
                CollectionAssert.AreEqual(new[] { "Routine · AMT-2/PN REPLEGADA EN BASE CENTRAL Y DISUELTA: 1 HOMBRE PASA A LA RESERVA; AMETRALLADORA MEDIA 7.62 SOBRE TRÍPODE DE VUELTA AL PARQUE." }, said);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        /// <summary>
        /// 0.0.96: la relación de bajas dice palabra por palabra lo que decía su concatenación con un solo muerto, dos
        /// evacuados y un herido leve, y sin muertos, con un evacuado y dos heridos leves: cada clase en singular o en
        /// plural, y el punto entre clases aunque no haya muertos (la partida se guarda y se carga con esas bajas en la
        /// relación de las últimas 24 h).
        /// </summary>
        [Test]
        public void ACasualtyListWithEachKindInTheSingularOrThePluralSaysItWordForWord()
        {
            Link();
            CollectionAssert.AreEqual(new[]
            {
                "Priority · RELACIÓN DE BAJAS DE LAS ÚLTIMAS 24 H: 1 MUERTO: SDO. ROMERO GIL, A., FUS-1/HC. 2 HERIDOS GRAVES EVACUADOS: CBO. VIDAL SANZ, B., FUS-1/HC; "
                + "SDO. 1.º MORA PAZ, C., FUS-1/HC. 1 HERIDO LEVE EN EL PUESTO DE SOCORRO.",
            }, CasualtyList(CasualtyKind.Killed, CasualtyKind.Evacuated, CasualtyKind.Evacuated, CasualtyKind.Wounded));
            CollectionAssert.AreEqual(new[]
            {
                "Routine · RELACIÓN DE BAJAS DE LAS ÚLTIMAS 24 H: 1 HERIDO GRAVE EVACUADO: SDO. ROMERO GIL, A., FUS-1/HC. 2 HERIDOS LEVES EN EL PUESTO DE SOCORRO.",
            }, CasualtyList(CasualtyKind.Evacuated, CasualtyKind.Wounded, CasualtyKind.Wounded));
        }

        /// <summary>
        /// Guarda la partida, ya enlazada, pone en la relación de la copia una baja de cada clase dada y devuelve la relación
        /// que da la copia al día siguiente, sin amenaza; la partida no cambia.
        /// </summary>
        private string[] CasualtyList(params CasualtyKind[] kinds)
        {
            long now = _game.CurrentTime.TotalSeconds;
            var storage = new MemorySaveStorage();
            var saves = new SaveGameService(storage, new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            string text;
            Assert.IsTrue(storage.TryRead("save", out text));
            JsonObject doc = JsonReader.ParseObject(text);
            JsonObject g = doc.GetObject("game");
            JsonArray register = g.GetObject("participants").GetObject("cmb.garrison").GetArray("register");
            Assert.AreEqual(0, register.Count);
            string[] names = { "SDO. ROMERO GIL, A.", "CBO. VIDAL SANZ, B.", "SDO. 1.º MORA PAZ, C.", "SDO. LARA RÍOS, D." };
            for (int i = 0; i < kinds.Length; i++)
                register.Add(new JsonObject().Set("n", 90001 + i).Set("w", names[i]).Set("f", "FUSILERO").Set("q", "FUS-1/HC").Set("s", "HC").Set("p", "COLECTOR DEL SÓTANO")
                    .Set("t", now).Set("k", (int)kinds[i]).Set("v", (int)Veterancy.Veteran));
            doc.Set("checksum", SaveDocument.Checksum(g));
            storage.Overwrite("save", JsonWriter.Write(doc));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                load.Game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, 0) });
                var sink = new ListLogSink();
                load.Game.Log.AddSink(sink);
                for (int i = 0; i < 1440 && !sink.Entries.Any(e => e.Message.StartsWith("RELACIÓN DE BAJAS", StringComparison.Ordinal)); i++) load.Game.Step(_tps);
                return sink.Entries.Where(e => e.Origin == GarrisonState.Callsign && e.Message.StartsWith("RELACIÓN DE BAJAS", StringComparison.Ordinal)).Select(e => e.Precedence + " · " + e.Message).ToArray();
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        /// <summary>0.0.96: los reemplazos del Alto Mando con más de un cabo lo dicen en plural, palabra por palabra como su concatenación.</summary>
        [Test]
        public void TheHighCommandsReplacementsWithSeveralCorporalsSayItWordForWord()
        {
            var sink = new ListLogSink();
            _game.Log.AddSink(sink);
            Link();
            _game.Context.Modifiers.SetSource("test.ncos", new[] { new StatModifier(StatKeys.ReplacementNcos, ModifierKind.Add, 1) });
            Assert.AreEqual(2, _garrison.DailyNcos);
            Until(() => sink.Entries.Any(e => e.Message.Contains(" DEL ALTO MANDO A BASE CENTRAL")), 1440, "Los reemplazos del Alto Mando.");
            string[] said = sink.Entries.Where(e => e.Origin == GarrisonState.Callsign && e.Message.StartsWith("LLEGAN ", StringComparison.Ordinal)).Select(e => e.Precedence + " · " + e.Message).ToArray();
            CollectionAssert.AreEqual(new[] { "Routine · LLEGAN 4 REEMPLAZOS DEL ALTO MANDO A BASE CENTRAL (2 CABOS). RESERVA: 12 DE 40 HOMBRES. PLAZAS SIN CUBRIR EN EL PERÍMETRO: 0." }, said);
        }

        /// <summary>0.0.96: una pieza de mortero formada dice palabra por palabra su marcha y su asentamiento.</summary>
        [Test]
        public void AFormedMortarPieceSaysWordForWordItsMarchAndItsEmplacement()
        {
            var sink = new ListLogSink();
            _game.Log.AddSink(sink);
            Link();
            Stock();
            Run(new SetAutoReplaceCommand(false));
            Assert.AreEqual(GarrisonResult.Done, Run(new FormSquadCommand(Hc, "sqd.mortar")).Result);
            Until(() => _garrison.Squads.Any(q => q.Definition.Id == "sqd.mortar" && q.Sector.Sector.Id == Hc && q.Status == SquadStatus.Posted), 2 * 1440, "La pieza en posición.");
            Minutes(1);
            string[] expected =
            {
                "Routine · ESTADILLO DE LA GUARNICIÓN DEL PERÍMETRO: 26 ESCUADRAS, 152 HOMBRES EN POSICIÓN, 56 DE ELLOS CABOS Y SUBOFICIALES; 79 VETERANOS Y 18 NOVATOS. RESERVA DE REEMPLAZOS EN BASE CENTRAL: 12 HOMBRES. EL ALTO MANDO ENVÍA 4 REEMPLAZOS DIARIOS A LAS 06:00.",
                "Routine · ASCENSOS EN CAMPAÑA (2): SDO. SORIANO RAMOS, E. (FUS-2/ZI) A SOLDADO DE PRIMERA; SDO. DELGADO HIDALGO, C. (FUS-3/ZI) A SOLDADO DE PRIMERA.",
                "Routine · MRT-4/HC (PIEZA DE MORTERO DE 81MM) FORMADA E INSTRUIDA EN BASE CENTRAL. EN MARCHA HACIA HC, LLEGADA EN 64 MIN.",
                "Routine · HC: MRT-4/HC EN POSICIÓN EN EL ASENTAMIENTO DE MORTEROS DEL SECTOR. 4 DE 4 HOMBRES.",
            };
            string[] said = sink.Entries.Where(e => e.Origin == GarrisonState.Callsign && Own(e.Message)).Select(e => e.Precedence + " · " + e.Message).ToArray();
            CollectionAssert.AreEqual(expected, said);
        }

        /// <summary>
        /// 0.0.96: la hora de llegada y el puesto compuestos en el búfer dicen lo mismo que las cadenas que sustituyen: en
        /// minutos, en horas con decimal y en horas redondeadas, y en un puesto del sector o en el asentamiento de morteros.
        /// </summary>
        [Test]
        public void TheComposedArrivalTimeAndPostSayTheSameAsTheirStrings()
        {
            var t = new TextComposer();
            double[] minutes = { -5, 0, 0.2, 1, 59.5, 119, 119.2, 120, 137, 150, 599, 599.5, 600, 601, 629, 630, 631, 750, 1440, 10000 };
            foreach (double m in minutes) Assert.AreEqual(GarrisonState.Minutes(m), GarrisonState.AddMinutes(t.Begin(), m).ToString(), m.ToString(CultureInfo.InvariantCulture));

            Link();
            Assert.IsTrue(_garrison.Squads.Any(q => q.Post == null), "Hay una pieza de mortero.");
            Assert.IsTrue(_garrison.Squads.Any(q => q.Post != null));
            foreach (Squad q in _garrison.Squads) Assert.AreEqual(GarrisonSystem.PostText(q), GarrisonSystem.AddPostText(t.Begin(), q).ToString(), q.Callsign);
        }

        // ---------------------------------------------------------------- Formación, puesto y repliegue

        [Test]
        public void FormingASquadSpendsMenAndMaterialAndMansTheWeakestApproach()
        {
            Link();
            FrontSector hc = Sector(Hc);
            FrontApproach park = Approach(hc, Park);
            Assert.AreSame(park, GarrisonState.DefaultPost(hc));
            SetAmount(ItemKeys.SpareParts, 5);
            Assert.AreEqual(GarrisonResult.NoMaterial, Run(new FormSquadCommand(Hc, "sqd.mg")).Result);
            Stock();
            double parts = Amount(ItemKeys.SpareParts);
            int reserve = _garrison.ReserveCount;
            FormSquadCommand form = Run(new FormSquadCommand(Hc, "sqd.mg"));
            Assert.AreEqual(GarrisonResult.Done, form.Result);
            Squad q = form.Squad;
            Assert.AreEqual(SquadStatus.Forming, q.Status);
            Assert.AreSame(park, q.Post);
            Assert.AreEqual(reserve - 4, _garrison.ReserveCount);
            Assert.AreEqual(parts - 24, Amount(ItemKeys.SpareParts), 1e-9);
            Assert.AreEqual(4, hc.Squads.Count);
            Assert.AreEqual(0, park.Fire, 1e-12, "En formación aún no tira.");
            StringAssert.Contains("ORDEN DE FORMACIÓN: AMT-4/HC", Latest("ORDEN DE FORMACIÓN").Message);
            Assert.AreEqual(GarrisonResult.NoSlot, Run(new FormSquadCommand(Hc, "sqd.rifle")).Result, "HC sin plazas libres.");
            Assert.AreEqual(1, _game.Context.Counters.Get(CombatCounters.SquadsFormed), 1e-9);

            Until(() => q.Status == SquadStatus.Moving, 10 * 60 + 2, "Formada en Base Central.");
            StringAssert.Contains("EN MARCHA HACIA HC", Latest("FORMADA E INSTRUIDA EN BASE CENTRAL").Message);
            Until(() => q.Status == SquadStatus.Posted, (int)GarrisonState.TransitMinutes(hc) + 2, "En posición.");
            Assert.IsTrue(Latest("HC: AMT-4/HC EN POSICIÓN EN PARQUE DEL PABELLÓN ESTE").IsValid);
            Assert.Greater(park.Fire, 0.25);
            Assert.Greater(park.Strength, 0.15);
            Assert.AreEqual(1, _garrison.TotalFormed);
        }

        [Test]
        public void FormingNeedsMenInTheReserve()
        {
            Link();
            Stock();
            Run(new SetAutoReplaceCommand(false));
            Assert.AreEqual(GarrisonResult.Done, Run(new FormSquadCommand("sec.rail_depot", "sqd.rifle")).Result);
            Assert.AreEqual(4, _garrison.ReserveCount);
            Assert.AreEqual(GarrisonResult.NoMen, Run(new FormSquadCommand("sec.airfield", "sqd.rifle")).Result);
            Assert.AreEqual(GarrisonResult.Done, Run(new FormSquadCommand("sec.airfield", "sqd.hmg")).Result);
            Assert.AreEqual(GarrisonResult.Invalid, Run(new FormSquadCommand("sec.airfield", "sqd.tank")).Result);
        }

        [Test]
        public void RedeployLeavesTheOldPostAndTakesTheNewAfterTwentyMinutes()
        {
            Link();
            FrontSector hc = Sector(Hc);
            FrontApproach sewer = Approach(hc, Sewer), park = Approach(hc, Park);
            Squad rifles = sewer.Squads.Single();
            Assert.Greater(sewer.Fire, 0);
            RedeploySquadCommand move = Run(new RedeploySquadCommand(rifles.Id, Park));
            Assert.AreEqual(GarrisonResult.Done, move.Result);
            Assert.AreEqual(SquadStatus.Moving, rifles.Status);
            Assert.AreEqual(0, sewer.Squads.Count);
            Assert.AreEqual(0, sewer.Fire, 1e-12, "El colector pierde su fuego de inmediato.");
            Assert.AreEqual(Precedence.Priority, Latest("CAMBIA DE PUESTO").Precedence, "Deja un acceso sin guarnecer.");
            Assert.AreEqual(GarrisonResult.NoChange, Run(new RedeploySquadCommand(rifles.Id, Park)).Result);
            Until(() => rifles.Status == SquadStatus.Posted, (int)GarrisonState.RedeployMinutes + 2, "En el parque.");
            Assert.Greater(park.Fire, 0);
            Squad mortar = Sector(Ce).Squads.First(q => q.IsIndirect);
            Assert.AreEqual(GarrisonResult.Invalid, Run(new RedeploySquadCommand(mortar.Id, "app.ce.wall")).Result, "El mortero no guarnece accesos.");
        }

        [Test]
        public void WithdrawalFreesTheSlotAndReturnsMenAndWeapons()
        {
            Link();
            Stock();
            SetAmount(ItemKeys.SpareParts, 50);
            FrontSector pn = Sector(Pn);
            Squad hmg = pn.Squads.First(q => q.Definition.Id == "sqd.hmg");
            int reserve = _garrison.ReserveCount;
            double parts = Amount(ItemKeys.SpareParts);
            Assert.AreEqual(GarrisonResult.Done, Run(new WithdrawSquadCommand(hmg.Id)).Result);
            Assert.AreEqual(SquadStatus.Withdrawing, hmg.Status);
            Assert.AreEqual(3, pn.Squads.Count, "Su plaza queda libre en el acto.");
            Assert.IsFalse(hmg.Post.Squads.Contains(hmg));
            Assert.AreEqual(GarrisonResult.NoChange, Run(new WithdrawSquadCommand(hmg.Id)).Result);
            Until(() => _garrison.Find(hmg.Id) == null, (int)GarrisonState.TransitMinutes(pn) + 2, "Replegada en Base Central.");
            Assert.AreEqual(reserve + 2, _garrison.ReserveCount);
            Assert.AreEqual(parts + 40, Amount(ItemKeys.SpareParts), 1e-9, "Armamento de vuelta al parque.");
            Assert.AreEqual(1, _garrison.TotalWithdrawn);
            StringAssert.Contains("AMP-1/PN REPLEGADA EN BASE CENTRAL Y DISUELTA", Latest("REPLEGADA EN BASE CENTRAL").Message);

            // Una escuadra en formación se disuelve en el acto y recupera su número.
            double scrap = Amount(ItemKeys.Scrap);
            FormSquadCommand form = Run(new FormSquadCommand(Pn, "sqd.at"));
            Assert.AreEqual(GarrisonResult.Done, form.Result);
            Assert.AreEqual("ACC-1/PN", form.Squad.Callsign, "Ocupa el número libre.");
            Assert.AreEqual(GarrisonResult.Done, Run(new WithdrawSquadCommand(form.Squad.Id)).Result);
            Assert.IsNull(_garrison.Find(form.Squad.Id));
            Assert.AreEqual(scrap, Amount(ItemKeys.Scrap), 1e-9);
            Assert.AreEqual(reserve + 2, _garrison.ReserveCount);
        }

        [Test]
        public void PriorityAndAutoPolicyAreOrders()
        {
            Assert.AreEqual(GarrisonResult.Locked, Run(new FormSquadCommand(Hc, "sqd.mg")).Result, "Sin enlace.");
            Link();
            Assert.IsTrue(_garrison.AutoReplace);
            Assert.AreEqual(GarrisonResult.NoChange, Run(new SetAutoReplaceCommand(true)).Result);
            Assert.AreEqual(GarrisonResult.Done, Run(new SetReplacementPriorityCommand(Ce)).Result);
            Assert.AreSame(Sector(Ce), _garrison.Priority);
            StringAssert.Contains("CE (CONTENCIÓN ESTE) RECIBE PRIMERO LA RESERVA", Latest("PRIORIDAD DE REEMPLAZOS").Message);
            Assert.AreEqual(GarrisonResult.Invalid, Run(new SetReplacementPriorityCommand("sec.inexistente")).Result);
            Assert.AreEqual(GarrisonResult.Done, Run(new SetReplacementPriorityCommand(string.Empty)).Result);
            Assert.IsNull(_garrison.Priority);
            Assert.AreEqual(GarrisonResult.NoChange, Run(new ReplaceCasualtiesCommand(Hc)).Result, "Sin plazas vacantes.");
        }

        // ---------------------------------------------------------------- Guardado

        [Test]
        public void SaveAndLoadKeepTheGarrisonWithIdenticalEvolution()
        {
            Link();
            Stock();
            Threat(6);
            Run(new SetReplacementPriorityCommand(Hc));
            Run(new FormSquadCommand(Hc, "sqd.hmg"));
            Squad rifles = Approach(Sector(Pn), "app.pn.west").Squads.Single();
            Run(new RedeploySquadCommand(rifles.Id, "app.pn.east"));
            Minutes(1200);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                TestGames.NoUpkeep(load.Game);
                load.Game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, 6) });
                GarrisonState g = load.Game.Context.Services.Get<GarrisonState>();
                Assert.AreEqual(_garrison.Squads.Count, g.Squads.Count);
                Assert.AreEqual(_garrison.Soldiers.Count, g.Soldiers.Count);
                Assert.AreEqual(_garrison.ReserveCount, g.ReserveCount);
                Assert.AreEqual(_garrison.WoundedCount, g.WoundedCount);
                Assert.AreEqual(_garrison.TotalKilled, g.TotalKilled);
                Assert.AreEqual("sec.central_hospital", g.Priority.Sector.Id);
                PerimeterState p = load.Game.Context.Services.Get<PerimeterState>();
                for (int i = 0; i < p.Sectors.Count; i++)
                {
                    Assert.AreEqual(_perimeter.Sectors[i].Manned, p.Sectors[i].Manned);
                    Assert.AreEqual(_perimeter.Sectors[i].Solidity, p.Sectors[i].Solidity, 1e-12);
                    for (int k = 0; k < p.Sectors[i].Approaches.Count; k++) Assert.AreEqual(_perimeter.Sectors[i].Approaches[k].Fire, p.Sectors[i].Approaches[k].Fire, 1e-12);
                }

                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(1800);
                load.Game.Step(1800L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                Assert.AreEqual(_garrison.TotalKilled, g.TotalKilled);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        // ---------------------------------------------------------------- Presentación

        [Test]
        public void FrontTabShowsTheGarrisonAndQueuesItsOrders()
        {
            Link();
            Stock();
            var model = new PerimeterModel();
            model.Select(Hc);
            model.Refresh(_game);
            GarrisonPanel g = model.Garrison;
            Assert.IsTrue(g.Visible);
            Assert.AreEqual(Hc, g.SectorId);
            StringAssert.StartsWith("RESERVA DE REEMPLAZOS: 12 DE 40 HOMBRES", g.ReserveText);
            StringAssert.StartsWith("ESCUADRAS 3 DE 4 PLAZAS", g.SectorText);
            Assert.AreEqual(3, g.Squads.Count);
            Assert.AreEqual(5, g.Forms.Count);
            GarrisonSquadRow first = g.Squads[0];
            Assert.AreEqual(first.SlotNames.Count, first.SlotStates.Count);
            Assert.IsTrue(first.SlotStates.All(st => st == CrewSlotState.Fit));
            StringAssert.Contains("EFICACIA", first.StrengthText);
            GarrisonFormRow mg = g.Forms.First(f => f.Id == "sqd.mg");
            Assert.IsTrue(mg.CanForm, mg.Block);
            StringAssert.Contains("PARQUE DEL PABELLÓN ESTE", mg.PostText);
            PerimeterApproachRow park = model.Approaches.First(a => a.Id == Park);
            Assert.IsTrue(park.Unmanned);
            Assert.IsTrue(park.Breached);
            StringAssert.Contains("SIN GUARNECER", park.GarrisonText);
            StringAssert.Contains("ACCESO SIN GUARNECER", park.StrengthText);
            PerimeterSectorRow hc = model.Selected;
            Assert.IsTrue(hc.Undermanned);
            StringAssert.Contains("1 ACCESO SIN GUARNECER", hc.GarrisonText);

            int revision = model.StructureRevision;
            Assert.IsNotNull(GarrisonPanel.Form(_game, g, mg));
            _game.Step(1);
            model.Refresh(_game);
            Assert.AreNotEqual(revision, model.StructureRevision, "Nueva escuadra, nueva estructura.");
            Assert.AreEqual(4, g.Squads.Count);
            Assert.IsFalse(g.Forms.First(f => f.Id == "sqd.rifle").CanForm);
            StringAssert.Contains("SIN PLAZA DE ESCUADRA", g.Forms.First(f => f.Id == "sqd.rifle").Block);
            GarrisonSquadRow forming = g.Squads.First(r => r.Status == SquadStatus.Forming);
            StringAssert.StartsWith("EN FORMACIÓN EN BASE CENTRAL", forming.StatusText);
            Assert.IsNotNull(GarrisonPanel.Redeploy(_game, g.Squads[0], Park));
            Assert.IsNull(GarrisonPanel.Redeploy(_game, g.Squads[0], g.Squads[0].PostId), "Mismo puesto.");
            Assert.IsNotNull(GarrisonPanel.TogglePriority(_game, g));
            Assert.IsNotNull(GarrisonPanel.ToggleAuto(_game, g));
            _game.Step(1);
            model.Refresh(_game);
            Assert.IsTrue(g.IsPriority);
            Assert.IsFalse(g.AutoReplace);
            Assert.IsNull(GarrisonPanel.Replace(_game, g), "Sin plazas vacantes.");

            _game.Shutdown();
            Assert.IsNull(GarrisonPanel.Withdraw(_game, g.Squads[0]));
            Assert.IsNull(GarrisonPanel.Form(_game, g, g.Forms[0]));
        }
    }
}
