using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Combat;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Recovery;
using Retaguardia.Combat.Strategic;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>Bonificaciones estratégicas de los sectores sostenidos (0.0.51).</summary>
    public sealed class StrategicTests
    {
        private const string Pn = "sec.north_bridge";
        private const string Df = "sec.rail_depot";
        private const string Hc = "sec.central_hospital";
        private const string Zi = "sec.industrial_zone";
        private const string Ce = "sec.east_containment";

        private GameManager _game;
        private PerimeterState _perimeter;
        private SectorIntegrityState _integrity;
        private GarrisonState _garrison;
        private StrategicState _strategic;
        private EconomyState _eco;
        private GameCatalog _catalog;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _perimeter = _game.Context.Services.Get<PerimeterState>();
            _integrity = _game.Context.Services.Get<SectorIntegrityState>();
            _garrison = _game.Context.Services.Get<GarrisonState>();
            _strategic = _game.Context.Services.Get<StrategicState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        /// <summary>Frente aislado con el enlace del perímetro y la amenaza indicada.</summary>
        private void Link(double threat = 0)
        {
            TestGames.NoUpkeep(_game);
            Threat(threat);
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            unlocks.GrantSilently(RouteNetworkState.Unlock);
            unlocks.GrantSilently(PerimeterState.Unlock);
            Until(() => _strategic.Active, 5, "Sectores sostenidos en servicio con el enlace.");
        }

        private void Minutes(int minutes) => _game.Step((long)minutes * _tps);

        private void Until(Func<bool> condition, int maxMinutes, string what)
        {
            for (int i = 0; i < maxMinutes; i++)
            {
                if (condition()) return;
                Minutes(1);
            }

            Assert.IsTrue(condition(), what);
        }

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private void Threat(double factor) => _game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, factor) });

        private double Factor(string stat) => _game.Context.Modifiers.Factor(stat);

        private FrontSector Sector(string id) => _perimeter.Find(id);

        private SectorHold Hold(string id) => _strategic.Find(id);

        private ItemId Scrap => _catalog.Items.Require(ItemKeys.Scrap);

        private bool Logged(string text) => _game.Log.FindLatestContaining(text).IsValid;

        /// <summary>Retira escuadras del sector, una a una, hasta dejarlo en el estado indicado sin hacerlo caer.</summary>
        private void DegradeTo(string id, SectorStatus status)
        {
            FrontSector f = Sector(id);
            foreach (Squad q in f.Squads.OrderBy(x => x.Id).ToArray())
            {
                if (f.Status >= status) break;
                Assert.AreEqual(GarrisonResult.Done, Run(new WithdrawSquadCommand(q.Id)).Result);
                for (int k = 0; k < 3 && f.Status < status; k++) Minutes(1);
            }

            Assert.AreEqual(status, f.Status, "Sector en " + status + ".");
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
                JsonObject o = entries[i].AsObject();
                if (o.GetString("id", string.Empty) == id) return o;
            }

            throw new InvalidOperationException(id);
        }

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void CatalogCarriesTheGradesTheExploitationAndTheSectorBonuses()
        {
            CollectionAssert.AreEqual(new[] { "INICIAL", "ESTABLECIDO", "CONSOLIDADO" }, _catalog.HoldGrades.Select(g => g.Name).ToArray());
            CollectionAssert.AreEqual(new[] { 0.0, 12, 48 }, _catalog.HoldGrades.Select(g => g.Hours).ToArray());
            CollectionAssert.AreEqual(new[] { 0.4, 0.75, 1.0 }, _catalog.HoldGrades.Select(g => g.Factor).ToArray());
            Assert.AreSame(_catalog.HoldGrades[1], _catalog.GradeOf(HoldGrade.Established));
            CollectionAssert.AreEqual(new[] { "RESTRINGIDA", "ORDINARIA", "INTENSIVA" }, _catalog.Exploitations.Select(e => e.Name).ToArray());
            ExploitationDefinition intensive = _catalog.ExploitationOf(ExploitationLevel.Intensive);
            Assert.AreEqual(1.5, intensive.Bonus, 1e-12);
            Assert.AreEqual(1.25, intensive.Attraction, 1e-12);
            Assert.AreEqual(SectorStatus.Amber, intensive.WorstStatus, "La intensiva se suspende en ROJO.");
            Assert.AreEqual(0.85, _catalog.ExploitationOf(ExploitationLevel.Restricted).Attraction, 1e-12);
            CollectionAssert.AreEqual(new[] { 1.0, 0.7, 0.3, 0.0 }, new[] { SectorStatus.Green, SectorStatus.Amber, SectorStatus.Red, SectorStatus.Fallen }.Select(s => _catalog.StatusOf(s).Hold).ToArray());

            SectorDefinition hc = _catalog.Sectors.Require(Hc), zi = _catalog.Sectors.Require(Zi), df = _catalog.Sectors.Require(Df);
            Assert.IsTrue(hc.HeldBonus.Any(m => m.Stat == StatKeys.CombatLethality && Math.Abs(m.Value + 0.35) < 1e-12), "El hospital rebaja los muertos en combate.");
            Assert.IsTrue(hc.HeldBonus.Any(m => m.Stat == StatKeys.CasualtyRecovery));
            Assert.AreEqual(1, zi.HeldOutput.Count);
            Assert.AreEqual(Scrap, zi.HeldOutput[0].Item, "La zona industrial da chatarra.");
            Assert.AreEqual(12, zi.HeldOutput[0].Amount, 1e-12);
            Assert.IsTrue(df.HeldBonus.Any(m => m.Stat == StatKeys.LogisticsSpeed) && df.HeldBonus.Any(m => m.Stat == StatKeys.DockSpeed), "El depósito ferroviario acelera convoyes y muelle.");
            Assert.AreEqual(0, df.HeldOutput.Count);
        }

        [Test]
        public void ValidatorRejectsGradesExploitationAndHoldsOutOfOrder()
        {
            StringAssert.Contains("las horas tienen que quedar por encima",
                Rejects(CatalogDocuments.HoldGrades, e => Entry(e, "hld.consolidated").Set("hours", 6)));
            StringAssert.Contains("el último grado da la bonificación entera",
                Rejects(CatalogDocuments.HoldGrades, e => Entry(e, "hld.consolidated").Set("factor", 0.9)));
            StringAssert.Contains("el grado inicial rige desde 0 horas",
                Rejects(CatalogDocuments.HoldGrades, e => Entry(e, "hld.initial").Set("hours", 2)));
            StringAssert.Contains("la explotación ordinaria no cambia",
                Rejects(CatalogDocuments.Exploitation, e => Entry(e, "exp.normal").Set("attraction", 1.1)));
            StringAssert.Contains("la explotación intensiva da más bonificación",
                Rejects(CatalogDocuments.Exploitation, e => Entry(e, "exp.intensive").Set("bonus", 1.0)));
            StringAssert.Contains("un sector caído no se explota",
                Rejects(CatalogDocuments.Exploitation, e => Entry(e, "exp.intensive").Set("worstStatus", "Fallen")));
            StringAssert.Contains("el sector caído no da bonificación",
                Rejects(CatalogDocuments.SectorStatus, e => Entry(e, "sts.fallen").Set("hold", 0.2)));
            StringAssert.Contains("un estado peor no da más bonificación",
                Rejects(CatalogDocuments.SectorStatus, e => Entry(e, "sts.red").Set("hold", 0.9)));
        }

        // ---------------------------------------------------------------- Enlace y grados

        [Test]
        public void LinkCreditsTheHeldHoursAndAppliesTheScaledBonuses()
        {
            Assert.AreEqual(1, Factor(StatKeys.LogisticsSpeed), 1e-12, "Sin enlace no hay bonificación.");
            Link(1);
            Assert.IsTrue(Logged("SECTORES SOSTENIDOS EN SERVICIO"));
            foreach (SectorHold h in _strategic.Sectors)
            {
                Assert.IsTrue(h.Held);
                Assert.AreEqual(HoldGrade.Established, h.Grade, h.Callsign + ": 24 H de crédito al enlace.");
                Assert.AreEqual(0.75, h.Factor, 1e-12);
                Assert.AreEqual(1, h.Attraction, 1e-12);
            }

            Assert.AreEqual(1 + 0.12 * 0.75, Factor(StatKeys.LogisticsSpeed), 1e-12, "DF: velocidad de convoy.");
            Assert.AreEqual(1 + 0.15 * 0.75, Factor(StatKeys.DockSpeed), 1e-12, "DF: cadencia del muelle.");
            Assert.AreEqual(1 - 0.1 * 0.75, Factor(StatKeys.LogisticsRisk), 1e-12, "PN: riesgo en rutas.");
            Assert.AreEqual(1 - 0.35 * 0.75, Factor(StatKeys.CombatLethality), 1e-12, "HC: muertos en combate.");
            Assert.AreEqual(1 - 0.35 * 0.75, _garrison.Lethality, 1e-12);
            Assert.AreEqual(1 - 0.1 * 0.75, Factor(StatKeys.CombatThreat), 1e-12, "CE: presión enemiga.");
            Assert.AreEqual(72 * 60 / (1 + 0.25 * 0.75), _garrison.RecoveryMinutes, 1e-9, "HC: recuperación de heridos.");
            Assert.AreEqual(0.75, _strategic.MeanFactor(), 1e-12);
            Assert.AreEqual(24, _strategic.HoursToNext(Hold(Hc)), 0.1, "CONSOLIDADO a las 48 h: faltan 24.");
            StringAssert.StartsWith("PN ESTABLECIDO 75 % · DF ESTABLECIDO 75 %", _strategic.FrontText());
        }

        [Test]
        public void SectorsConsolidateAtFortyEightHoursAndTheBonusReachesFullStrength()
        {
            Link();
            double toNext = _strategic.HoursToNext(Hold(Pn));
            Assert.AreEqual(24, toNext, 0.1);
            Until(() => Hold(Pn).Grade == HoldGrade.Consolidated, (int)(toNext * 60) + 2, "PN consolidado.");
            Minutes(1);
            Assert.IsTrue(_strategic.Sectors.All(h => h.Grade == HoldGrade.Consolidated), "Todos llevaban las mismas horas.");
            Assert.AreEqual(6, _strategic.TotalGrades);
            Assert.AreEqual(1.0, Hold(Pn).Factor, 1e-12);
            Assert.AreEqual(0.9, Factor(StatKeys.LogisticsRisk), 1e-12);
            Assert.AreEqual(0.65, _garrison.Lethality, 1e-12);
            Assert.IsTrue(Logged("PN CONSOLIDADO: 48 H SOSTENIDO; BONIFICACIÓN DEL SECTOR AL 100 %"));
            Assert.IsTrue(Logged("ZI CONSOLIDADO") && Logged("12 KG/H DE CHATARRA A BASE CENTRAL"));
            Assert.AreEqual(HoldRecordKind.Grade, _strategic.History[0].Kind);
            Assert.IsTrue(double.IsNaN(_strategic.HoursToNext(Hold(Pn))));
            Assert.AreEqual(24, Hold(Pn).RingHours);
            Assert.IsTrue(Logged("PARTE DIARIO DE SECTORES SOSTENIDOS"), "Parte diario a las 0600.");
        }

        [Test]
        public void TheStatusScalesTheBonusAndRedStopsTheClock()
        {
            Link();
            DegradeTo(Hc, SectorStatus.Amber);
            Assert.AreEqual(0.75 * 0.7, Hold(Hc).Factor, 1e-12);
            Assert.AreEqual(1 - 0.35 * 0.75 * 0.7, _garrison.Lethality, 1e-12);
            DegradeTo(Hc, SectorStatus.Red);
            SectorHold h = Hold(Hc);
            Assert.AreEqual(0.75 * 0.3, h.Factor, 1e-12);
            Assert.AreEqual(1 + 0.25 * 0.75 * 0.3, Factor(StatKeys.CasualtyRecovery), 1e-12);
            double minutes = h.HeldMinutes;
            Minutes(20);
            if (Sector(Hc).Status == SectorStatus.Red) Assert.AreEqual(minutes, h.HeldMinutes, 1e-9, "En ROJO las horas sostenido no cuentan.");
            Assert.IsTrue(h.Held);
        }

        // ---------------------------------------------------------------- Caída y recuperación

        [Test]
        public void TheFallLosesTheBonusAndTheRecaptureBringsItBackAtTheInitialGrade()
        {
            // Con el sostenimiento de los puestos: la caída abandona el puesto y su depósito.
            Threat(0);
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            unlocks.GrantSilently(RouteNetworkState.Unlock);
            unlocks.GrantSilently(PerimeterState.Unlock);
            OutpostState outposts = _game.Context.Services.Get<OutpostState>();
            Until(() => _strategic.Active && _integrity.Active && outposts.Initialized && outposts.CombatSeeded, 5, "Enlace y puestos dotados.");
            _eco.Base.SetAmount(_eco.Catalog.Require("res.fuel"), 2000);
            _eco.Base.SetAmount(_eco.Catalog.Require("res.explosive"), 500);
            _eco.Base.SetAmount(_eco.Catalog.Require("res.parts"), 600);
            _eco.Base.SetAmount(_eco.Catalog.Require("res.scrap"), 2000);
            FrontSector pn = Sector(Pn);
            for (int i = 0; i < 20 && _integrity.Of(pn).Control > 1e-9; i++) _integrity.Breach(pn, 200);
            Until(() => pn.Fallen && !Hold(Pn).Held, 3, "PN cae.");
            SectorHold h = Hold(Pn);
            Assert.AreEqual(0, h.Factor, 1e-12);
            Assert.AreEqual(0, h.HeldMinutes, 1e-12);
            Assert.AreEqual(1, h.Losses);
            Assert.AreEqual(1, _strategic.TotalLosses);
            Assert.AreEqual(1, Factor(StatKeys.LogisticsRisk), 1e-12, "Sin PN no hay rebaja del riesgo.");
            Assert.IsTrue(Logged("PN CAÍDO: SE PIERDE LA BONIFICACIÓN DEL SECTOR (RIESGO EN RUTAS −10 %) TRAS"));
            Assert.AreEqual(HoldRecordKind.Lost, _strategic.History[0].Kind);
            Assert.AreEqual(ExploitationResult.Fallen, Run(new SetExploitationCommand(Pn, ExploitationLevel.Intensive)).Result);
            StringAssert.Contains("PN CAÍDO", _strategic.FrontText());

            Until(() => _garrison.Squads.All(q => q.Sector != pn || q.Status != SquadStatus.Withdrawing), 120, "Guarnición replegada.");
            RecaptureOperation op = Run(new OrderRecaptureCommand(Pn, "rcv.hasty", new[] { "sqd.rifle", "sqd.rifle", "sqd.rifle", "sqd.mg" })).Operation;
            Assert.IsNotNull(op);
            Until(() => op.Phase == RecapturePhase.Assault, 61 + (int)GarrisonState.TransitMinutes(pn) + 1, "Asalto.");
            Until(() => !pn.Fallen, (int)(op.Plan.AssaultHours * 60) + 2, "PN recuperado.");
            Minutes(1);
            Assert.IsTrue(h.Held);
            Assert.AreEqual(1, h.Regains);
            Assert.AreEqual(HoldGrade.Initial, h.Grade);
            Assert.AreEqual(0.4 * _strategic.StatusHold(pn.Status), h.Factor, 1e-12);
            Assert.Less(Factor(StatKeys.LogisticsRisk), 1, "La bonificación vuelve, en grado inicial.");
            Assert.IsTrue(Logged("PN DE NUEVO EN NUESTRAS MANOS: SE RECUPERA LA BONIFICACIÓN DEL SECTOR EN GRADO INICIAL"));
        }

        // ---------------------------------------------------------------- Explotación

        [Test]
        public void ExploitationTradesBonusForAttractionAndIntensiveIsSuspendedInRed()
        {
            Link(1);
            FrontSector zi = Sector(Zi);
            double chance = PerimeterSystem.ContactChance(zi, Core.Timing.DayPhase.Day, 1);
            var cmd = Run(new SetExploitationCommand(Zi, ExploitationLevel.Intensive));
            Assert.AreEqual(ExploitationResult.Done, cmd.Result);
            SectorHold h = Hold(Zi);
            Assert.AreEqual(0.75 * 1.5, h.Factor, 1e-12);
            Assert.AreEqual(1.25, zi.Attraction, 1e-12);
            Assert.AreEqual(chance * 1.25, PerimeterSystem.ContactChance(zi, Core.Timing.DayPhase.Day, 1), 1e-12, "Más contactos sobre el sector.");
            Assert.AreEqual(ThreatSystemWeight(zi), Retaguardia.Combat.Threat.ThreatSystem.SectorWeight(zi, false), 1e-12);
            Assert.AreEqual(12 * 0.75 * 1.5, _strategic.OutputPerHour(h, 0), 1e-12);
            Assert.AreEqual(1 + 0.25 * 0.75 * 1.5, Factor(StatKeys.SalvageYield), 1e-12);
            Assert.IsTrue(Logged("ZI: EXPLOTACIÓN INTENSIVA ORDENADA; BONIFICACIÓN DEL SECTOR AL 113 %, ATRACCIÓN DE INFECTADOS ×1.25"));
            Assert.AreEqual(ExploitationResult.NoChange, Run(new SetExploitationCommand(Zi, ExploitationLevel.Intensive)).Result);

            Assert.AreEqual(ExploitationResult.Done, Run(new SetExploitationCommand(Zi, ExploitationLevel.Restricted)).Result);
            Assert.AreEqual(0.75 * 0.5, h.Factor, 1e-12);
            Assert.AreEqual(0.85, zi.Attraction, 1e-12);

            Assert.AreEqual(ExploitationResult.Done, Run(new SetExploitationCommand(Zi, ExploitationLevel.Intensive)).Result);
            DegradeTo(Zi, SectorStatus.Red);
            Assert.AreEqual(ExploitationLevel.Intensive, h.Exploitation);
            Assert.AreEqual(ExploitationLevel.Normal, h.Effective, "Suspendida en ROJO.");
            Assert.AreEqual(0.75 * 0.3, h.Factor, 1e-12);
            Assert.AreEqual(1, zi.Attraction, 1e-12);
            Assert.IsTrue(Logged("ZI EN ROJO: EXPLOTACIÓN INTENSIVA SUSPENDIDA"));
            StringAssert.Contains("ZI ESTABLECIDO 23 % (INTENSIVA SUSPENDIDA)", _strategic.FrontText());
            Assert.AreEqual(ExploitationResult.Invalid, Run(new SetExploitationCommand("sec.nowhere", ExploitationLevel.Normal)).Result);
        }

        private static double ThreatSystemWeight(FrontSector s) => s.Sector.ThreatLevel * s.Pressure * s.Attraction;

        // ---------------------------------------------------------------- Producción y hospital

        [Test]
        public void TheIndustrialZoneDeliversScrapEveryHourToBaseCentral()
        {
            Link();
            ItemId scrap = Scrap;
            _eco.Base.SetAmount(scrap, 0);
            Until(() => _strategic.Now % 60 == 1, 61, "Hora en punto pasada.");
            double delivered = _strategic.DeliveredOf(scrap), stock = _eco.Base.Get(scrap);
            Minutes(180);
            double got = _strategic.DeliveredOf(scrap) - delivered;
            Assert.AreEqual(3 * 12 * 0.75, got, 1.0001, "9 kg por hora en grado establecido.");
            Assert.AreEqual(stock + got, _eco.Base.Get(scrap), 1e-9, "Lo entregado entra en Base Central.");
            StringAssert.Contains("KG DE CHATARRA DE ZI", _strategic.DeliveredText());

            _eco.Base.SetCapacity(scrap, _eco.Base.Get(scrap));
            double wasted = Hold(Zi).Wasted[0];
            Minutes(60);
            Assert.Greater(Hold(Zi).Wasted[0], wasted, "Sin sitio en Base Central, la entrega se pierde.");
        }

        [Test]
        public void TheHospitalSavesLivesAndTheSplitKeepsTheSameRolls()
        {
            Link();
            double l = _garrison.Lethality;
            Assert.AreEqual(1 - 0.35 * 0.75, l, 1e-12);
            bool saved;
            Assert.AreEqual(CasualtyKind.Killed, _garrison.Split(0.25 * l - 1e-6, 0.25, out saved));
            Assert.IsFalse(saved);
            Assert.AreEqual(CasualtyKind.Evacuated, _garrison.Split(0.25 * l + 1e-6, 0.25, out saved));
            Assert.IsTrue(saved, "Los que habrían muerto y salva el hospital quedan evacuados.");
            Assert.AreEqual(CasualtyKind.Evacuated, _garrison.Split(0.3, 0.25, out saved));
            Assert.IsFalse(saved);
            Assert.AreEqual(CasualtyKind.Wounded, _garrison.Split(0.25 + GarrisonState.EvacuatedShare + 1e-6, 0.25, out saved));

            Threat(12);
            Until(() => _garrison.TotalSaved > 0, 3 * 1440, "Alguna vida salvada.");
            Assert.AreEqual(_garrison.TotalSaved, _strategic.Saved);
            Assert.LessOrEqual(_garrison.TotalSaved, _garrison.TotalEvacuated);
        }

        // ---------------------------------------------------------------- Presentación y guardado

        [Test]
        public void FrontTabShowsTheGradeTheBonusTheExploitationAndTheFront()
        {
            Link();
            Run(new SetExploitationCommand(Zi, ExploitationLevel.Intensive));
            Minutes(70);
            var model = new PerimeterModel();
            model.Select(Zi);
            model.Refresh(_game);
            StrategicPanel p = model.Strategic;
            Assert.IsTrue(p.Visible);
            Assert.AreEqual(HoldGrade.Established, p.Grade);
            StringAssert.StartsWith("ESTABLECIDO · 25 H SOSTENIDO SIN CAER · CONSOLIDADO EN 22 H", p.GradeText);
            Assert.AreEqual(25.0 / 48, p.GradeProgress, 0.02);
            Assert.AreEqual(12.0 / 48, p.Marks[0], 1e-12);
            Assert.AreEqual("BONIFICACIÓN EN VIGOR 113 % = GRADO 75 % × VERDE 100 % × INTENSIVA 150 %", p.FactorText);
            Assert.AreEqual(2, p.Bonus.Count, "Rendimiento de salvamento y chatarra.");
            Assert.AreEqual("RENDIMIENTO DE SALVAMENTO +25 %", p.Bonus[0].Full);
            Assert.AreEqual("+28.1 %", p.Bonus[0].Now);
            Assert.IsTrue(p.Bonus[1].Output);
            Assert.AreEqual("CHATARRA 12 KG/H A BASE CENTRAL", p.Bonus[1].Full);
            Assert.AreEqual("13.5 KG/H", p.Bonus[1].Now);
            StringAssert.StartsWith("PRODUCCIÓN 14 KG/H DE CHATARRA A BASE CENTRAL · ", p.OutputText);
            Assert.AreEqual(3, p.Levels.Count);
            Assert.IsTrue(p.Levels[2].Selected);
            Assert.IsFalse(p.Levels[2].CanSelect);
            Assert.IsTrue(p.Levels[0].CanSelect);
            StringAssert.StartsWith("ATRACCIÓN DE INFECTADOS ×1.25", p.ExploitationText);
            Assert.AreEqual(6, p.Front.Count);
            Assert.IsTrue(p.Front.Single(r => r.Callsign == "ZI").Selected);
            StringAssert.StartsWith("FRENTE: 6 DE 6 SECTORES SOSTENIDOS · 6 ESTABLECIDOS · BONIFICACIÓN MEDIA 81 %", p.FrontText);
            Assert.AreEqual("ZI · EXPLOTACIÓN · ", p.History[0].Substring(p.History[0].IndexOf("ZI", StringComparison.Ordinal), "ZI · EXPLOTACIÓN · ".Length));
            Assert.GreaterOrEqual(p.HourCount, 1);
            Assert.AreEqual(1.125, p.HourFactors[23], 1e-9, "Última hora cerrada con la intensiva.");
            PerimeterSectorRow row = model.Sectors.Single(r => r.Callsign == "ZI");
            Assert.AreEqual("ESTABLECIDO 113 % · INTENSIVA", row.HoldText);
            StringAssert.StartsWith("SECTORES SOSTENIDOS: 6 DE 6 · BONIFICACIÓN MEDIA 81 %", model.StrategicSummary);

            model.Select(Hc);
            model.Refresh(_game);
            StringAssert.StartsWith("VIDAS SALVADAS POR LA ATENCIÓN SANITARIA DESDE EL ENLACE: ", model.Strategic.MeasuredText);
            Assert.IsNotNull(StrategicPanel.SetExploitation(_game, model.Strategic, model.Strategic.Levels[0]));
            Minutes(1);
            Assert.AreEqual(ExploitationLevel.Restricted, Hold(Hc).Exploitation);
        }

        [Test]
        public void SaveAndLoadKeepTheHoldsAndEvolveIdentically()
        {
            Link(1);
            Run(new SetExploitationCommand(Zi, ExploitationLevel.Intensive));
            DegradeTo(Ce, SectorStatus.Amber);
            Minutes(95);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                TestGames.NoUpkeep(load.Game);
                load.Game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, 1) });
                StrategicState twin = load.Game.Context.Services.Get<StrategicState>();
                Assert.IsTrue(twin.Active);
                SectorHold a = Hold(Zi), b = twin.Find(Zi);
                Assert.AreEqual(a.HeldMinutes, b.HeldMinutes, 1e-12);
                Assert.AreEqual(a.Exploitation, b.Exploitation);
                Assert.AreEqual(a.Factor, b.Factor, 1e-12);
                Assert.AreEqual(a.Pending[0], b.Pending[0], 1e-12);
                Assert.AreEqual(a.Delivered[0], b.Delivered[0], 1e-12);
                Assert.AreEqual(1.25, twin.Find(Zi).Front.Attraction, 1e-12, "La atracción se repone al cargar.");
                Assert.AreEqual(Factor(StatKeys.SalvageYield), load.Game.Context.Modifiers.Factor(StatKeys.SalvageYield), 1e-12, "Las bonificaciones se reponen al cargar.");
                Assert.AreEqual(Factor(StatKeys.CombatThreat), load.Game.Context.Modifiers.Factor(StatKeys.CombatThreat), 1e-12);
                Assert.AreEqual(_strategic.History.Count, twin.History.Count);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(120);
                load.Game.Step(120L * _tps);
                Assert.AreEqual(_strategic.DeliveredOf(Scrap), twin.DeliveredOf(Scrap), 1e-9);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
            }
            finally
            {
                load.Game?.Dispose();
            }
        }
    }
}
