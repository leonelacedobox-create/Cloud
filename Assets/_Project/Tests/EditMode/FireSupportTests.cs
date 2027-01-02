using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Combat;
using Retaguardia.Combat.FireSupport;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.49: apoyo de fuegos de las secciones de morteros: presión por sector, misiones de fuego, plan automático y su efecto en los contactos.</summary>
    public sealed class FireSupportTests
    {
        private const string Ce = "sec.east_containment";
        private const string Hc = "sec.central_hospital";
        private const string Zi = "sec.industrial_zone";
        private const string Pn = "sec.north_bridge";

        private GameManager _game;
        private PerimeterState _perimeter;
        private ThreatState _threat;
        private FireSupportState _fires;
        private GameCatalog _catalog;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _perimeter = _game.Context.Services.Get<PerimeterState>();
            _threat = _game.Context.Services.Get<ThreatState>();
            _fires = _game.Context.Services.Get<FireSupportState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        /// <summary>Frente aislado (el Alto Mando repone la munición) con el enlace del perímetro.</summary>
        private void Link()
        {
            TestGames.NoUpkeep(_game);
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            unlocks.GrantSilently(RouteNetworkState.Unlock);
            unlocks.GrantSilently(PerimeterState.Unlock);
            Until(() => _fires.Active, 5, "Central de fuegos en servicio con el enlace.");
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

        private FrontSector Sector(string id) => _perimeter.Find(id);

        private SectorFires Of(string id) => _fires.Of(Sector(id));

        private LogEntry Latest(string text) => _game.Log.FindLatestContaining(text);

        private static string Rejects(Action<JsonArray> change)
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.FireSupport));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.FireSupport, JsonWriter.Write(doc));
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

            throw new AssertionException("Sin entrada " + id);
        }

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void CatalogDefinesOneFireMissionPerKind()
        {
            Assert.AreEqual(3, _catalog.FireMissions.Count);
            CollectionAssert.AreEqual(new[] { "fms.harass", "fms.barrage", "fms.fpf" }, _catalog.FireMissions.Select(m => m.Id).ToArray());
            FireMissionDefinition harass = _catalog.MissionOf(FireMissionKind.Harass);
            FireMissionDefinition barrage = _catalog.MissionOf(FireMissionKind.Barrage);
            FireMissionDefinition fpf = _catalog.MissionOf(FireMissionKind.FinalProtective);
            Assert.AreEqual("HOSTIGAMIENTO", harass.Short);
            Assert.AreEqual(120, harass.Minutes);
            Assert.AreEqual(6, harass.Rate, 1e-12);
            Assert.AreEqual(0.35, harass.Suppression, 1e-12);
            Assert.AreEqual(0.25, harass.Attrition, 1e-12);
            Assert.AreEqual(2, harass.Tubes);
            Assert.AreEqual("BARRERA", barrage.Short);
            Assert.AreEqual(4, barrage.Salvo);
            Assert.AreEqual(0.9, barrage.Kill, 1e-12);
            Assert.AreEqual(4, barrage.Reserve);
            Assert.AreEqual("PROTECCIÓN FINAL", fpf.Short);
            Assert.AreEqual(60, fpf.Minutes);
            Assert.AreEqual(1.2, fpf.Kill, 1e-12);
            Assert.AreEqual(0.35, fpf.WearCut, 1e-12);
            Assert.AreEqual(1, fpf.Tubes);
            Assert.IsTrue(_catalog.FireMissions.All(m => m.Description.Length > 40), "Cada misión lleva su descripción.");
        }

        [Test]
        public void ValidatorRejectsBrokenFireMissions()
        {
            StringAssert.Contains("misión repetida", Rejects(e => Entry(e, "fms.fpf").Set("kind", "Harass")));
            StringAssert.Contains("falta la misión", Rejects(e => Entry(e, "fms.fpf").Set("kind", "Barrage")));
            StringAssert.Contains("[fms.harass]", Rejects(e => Entry(e, "fms.harass").Set("suppression", 1.0)));
            StringAssert.Contains("[fms.fpf]", Rejects(e => Entry(e, "fms.fpf").Set("wearCut", 1.0)));
            StringAssert.Contains("[fms.barrage]", Rejects(e => Entry(e, "fms.barrage").Set("tubes", 0)));
            StringAssert.Contains("[fms.barrage]", Rejects(e => Entry(e, "fms.barrage").Set("salvo", 0)));
            StringAssert.Contains("[fms.harass]", Rejects(e => Entry(e, "fms.harass").Set("minutes", 10)));
            StringAssert.Contains("[fms.harass]", Rejects(e => Entry(e, "fms.harass").Set("reserve", 40)));
        }

        // ---------------------------------------------------------------- Enlace, secciones y presión

        [Test]
        public void LinkBringsTheFireCentreIntoServiceWithTheMortarSectionOfCe()
        {
            Assert.IsFalse(_fires.Active);
            Assert.AreEqual(FireResult.Locked, Run(new OrderFireMissionCommand("fms.harass", Ce, Ce)).Result, "Sin enlace no hay central de fuegos.");
            Link();
            Assert.IsTrue(_fires.Configured);
            StringAssert.Contains("CENTRAL DE FUEGOS EN SERVICIO: 1 PIEZA DE MORTERO (CE 1 PIEZA)", Latest("CENTRAL DE FUEGOS EN SERVICIO").Message);
            Assert.AreEqual(FireSupportState.Callsign, Latest("CENTRAL DE FUEGOS EN SERVICIO").Origin);
            FireUnit ce = Of(Ce).Unit;
            Assert.AreEqual(1, ce.Tubes, "La guarnición inicial de CE lleva la pieza de 81 mm.");
            Assert.AreEqual(16, ce.Load);
            Assert.Greater(ce.Rounds, 0);
            Assert.IsTrue(ce.Free);
            Assert.AreEqual(1, ce.Crew, 1e-9);
            Assert.IsTrue(_fires.Sectors.Where(f => f.Front.Sector.Id != Ce).All(f => f.Unit.Tubes == 0));
            Assert.IsFalse(_fires.Automatic, "El plan de fuegos sale a orden del mando.");
            Assert.IsTrue(_fires.Sectors.All(f => f.Pressure > 0), "Todo sector tiene presión con contactos posibles.");
            Assert.IsTrue(_fires.Sectors.All(f => Math.Abs(f.Pressure - f.Mitigated) < 1e-9), "Sin fuego en curso no hay mitigación.");
            Assert.IsTrue(FireSupportState.InRange(Sector(Ce), Sector(Hc)));
            Assert.IsTrue(FireSupportState.InRange(Sector(Ce), Sector(Zi)));
            Assert.IsFalse(FireSupportState.InRange(Sector(Ce), Sector(Pn)), "La sección no alcanza más allá de los vecinos.");
            Assert.AreEqual(0.7, FireSupportState.Efficiency(Sector(Ce), Sector(Hc)), 1e-12);
        }

        [Test]
        public void KindFactorFavoursCompactMassesAndPenalisesArmour()
        {
            InfectedDefinition walker = _catalog.InfectedOf(InfectedKind.Walker), mass = _catalog.InfectedOf(InfectedKind.Mass);
            InfectedDefinition runner = _catalog.InfectedOf(InfectedKind.Runner), armored = _catalog.InfectedOf(InfectedKind.Armored);
            Assert.AreEqual(1, FireSupportState.KindFactor(walker), 1e-12);
            Assert.AreEqual(FireSupportState.CompactShell * mass.Evasion, FireSupportState.KindFactor(mass), 1e-12);
            Assert.Less(FireSupportState.KindFactor(runner), 1, "Los corredores se dispersan.");
            Assert.Less(FireSupportState.KindFactor(armored), 0.6, "Los acorazados resisten la metralla.");
        }

        [Test]
        public void OrdersAreCheckedForRangeTubesHordeAndBusySection()
        {
            Link();
            Assert.AreEqual(FireResult.OutOfRange, Run(new OrderFireMissionCommand("fms.harass", Pn, Ce)).Result);
            Assert.AreEqual(FireResult.NoTubes, Run(new OrderFireMissionCommand("fms.harass", Hc, Hc)).Result);
            Assert.AreEqual(FireResult.NoHorde, Run(new OrderFireMissionCommand("fms.barrage", Ce, Ce)).Result);
            Assert.AreEqual(FireResult.Invalid, Run(new OrderFireMissionCommand("fms.none", Ce, Ce)).Result);
            Assert.AreEqual(FireResult.Invalid, Run(new OrderFireMissionCommand("fms.harass", "sec.none", Ce)).Result);
            var order = Run(new OrderFireMissionCommand("fms.harass", Hc, Ce));
            Assert.AreEqual(FireResult.Done, order.Result);
            FireMission m = order.Mission;
            Assert.AreEqual(1, m.Number);
            Assert.IsTrue(m.Flank);
            Assert.IsFalse(m.Auto);
            Assert.AreEqual(m.StartAt + 120, m.EndAt);
            Assert.AreSame(m, Of(Ce).Unit.Mission);
            string text = Latest("MISIÓN DE FUEGO 1, HOSTIGAMIENTO SOBRE HC DESDE LA SECCIÓN DE MORTEROS DE CE (1 PIEZA, ").Message;
            StringAssert.Contains("6 GRANADAS POR PIEZA Y HORA HASTA LAS ", text);
            StringAssert.EndsWith(". FUEGO SOBRE EL VECINO: EFICACIA 70 %.", text);
            Assert.AreEqual(FireResult.Busy, Run(new OrderFireMissionCommand("fms.fpf", Ce, Ce)).Result, "Una sección tira una sola misión.");
            Assert.AreEqual(FireResult.NoMission, Run(new CancelFireMissionCommand(7)).Result);

            var cancel = Run(new CancelFireMissionCommand(1));
            Assert.AreEqual(FireResult.Done, cancel.Result);
            Assert.AreEqual(0, _fires.Missions.Count);
            Assert.IsTrue(Of(Ce).Unit.Free);
            FireMissionRecord r = _fires.History.Single();
            Assert.AreEqual("SUSPENDIDA POR EL MANDO", r.Reason);
            Assert.AreEqual("HC", r.Target);
            Assert.AreEqual("CE", r.Source);
            StringAssert.StartsWith("MISIÓN DE FUEGO 1 (HOSTIGAMIENTO SOBRE HC) TERMINADA: SUSPENDIDA POR EL MANDO. ", Latest("TERMINADA: SUSPENDIDA").Message);
            Assert.AreEqual(1, _fires.TotalMissions);
            Minutes(1);
            Assert.AreEqual(1, _game.Context.Counters.Get(CombatCounters.FireMissions));
        }

        [Test]
        public void HarassFiresAtItsRateSuppressesContactsAndEndsWhenFulfilled()
        {
            Link();
            Threat(1);
            var order = Run(new OrderFireMissionCommand("fms.harass", Ce, Ce));
            Assert.AreEqual(FireResult.Done, order.Result);
            FireMission m = order.Mission;
            Minutes(1);
            // Una sola pieza de las dos que pide la misión: la mitad de la cobertura.
            Assert.AreEqual(0.5, m.Cover, 1e-9);
            Assert.AreEqual(0.35 * 0.5, Of(Ce).Suppression, 1e-9);
            Assert.AreEqual(0.25 * 0.5, Of(Ce).Attrition, 1e-9);
            Assert.AreEqual(1 - 0.35 * 0.5, _fires.ContactFactor(Sector(Ce)), 1e-9);
            Assert.AreEqual(1, _fires.ContactFactor(Sector(Hc)), 1e-12, "El hostigamiento solo afecta a su sector.");
            Assert.Less(Of(Ce).Mitigated, Of(Ce).Pressure, "La presión con el fuego en curso baja.");

            Assert.AreEqual(2, m.Fired, "La misión rompe el fuego con una salva.");
            Minutes(60);
            Assert.AreEqual(8, m.Fired, "Salva inicial y 6 granadas por pieza y hora.");
            Assert.Greater(m.Avoided, 0, "Contactos evitados (estimación) a la probabilidad del sector.");
            Assert.AreEqual(m.Fired, _fires.TotalRounds);
            Assert.AreEqual(m.Fired, Of(Ce).Rounds);

            Until(() => _fires.Missions.Count == 0, 70, "La misión termina a su hora.");
            FireMissionRecord r = _fires.History.Single();
            Assert.AreEqual("CUMPLIDA", r.Reason);
            Assert.AreEqual(12, r.Fired, "12 granadas en las 2 h de la misión con una pieza.");
            Assert.AreEqual(0, Of(Ce).Suppression, 1e-12);
            Assert.AreEqual(1, _fires.ContactFactor(Sector(Ce)), 1e-12);
            Assert.AreEqual(_fires.TotalRounds, _game.Context.Counters.Get(CombatCounters.FireRounds));
            StringAssert.Contains("CONTACTOS EVITADOS (ESTIMACIÓN)", Latest("TERMINADA: CUMPLIDA").Message);
        }

        [Test]
        public void HarassOnANeighbourActsAtSeventyPercent()
        {
            Link();
            Run(new OrderFireMissionCommand("fms.harass", Zi, Ce));
            Minutes(1);
            Assert.AreEqual(0.35 * 0.5 * 0.7, Of(Zi).Suppression, 1e-9);
            Assert.AreEqual(0, Of(Ce).Suppression, 1e-12);
        }

        [Test]
        public void HarassUnderHeavyThreatBatsGroupsAndFinalProtectiveFireCutsWear()
        {
            Link();
            // Amenaza alta: ×5 sobre la presión de CE, que ya lleva la rebaja de su propia bonificación sostenida (0.0.51).
            Threat(5);
            FireMission harass = Run(new OrderFireMissionCommand("fms.harass", Ce, Ce)).Mission;
            int before = Sector(Ce).Contacts;
            Until(() => Sector(Ce).Contacts > before + 2, 240, "Contactos sobre CE con la amenaza alta.");
            Assert.Greater(harass.Killed, 0, "El hostigamiento bate parte de los grupos que llegan.");
            Assert.AreEqual(harass.Killed, _fires.TotalShelled);
            Assert.AreEqual(_fires.TotalShelled, _threat.TotalShelled, "Los batidos cuentan como abatidos en la amenaza.");
            Run(new CancelFireMissionCommand(harass.Number));

            FireMission fpf = Run(new OrderFireMissionCommand("fms.fpf", Ce, Ce)).Mission;
            Assert.IsNotNull(fpf);
            int close = Sector(Ce).CloseContacts;
            Until(() => Sector(Ce).CloseContacts > close, 59, "Contacto a corta distancia en CE con la protección final.");
            Assert.AreEqual(2, fpf.Fired, "Una salva de 2 granadas por pieza en cada contacto cercano.");
            Assert.Greater(fpf.Killed, 0);
            Assert.AreEqual(1, fpf.Groups);
            Assert.AreEqual(1, fpf.Cover, 1e-9, "La protección final pide una sola pieza.");
        }

        /// <summary>
        /// 0.0.96: la protección final que deja sus morteros cortos de munición lo dice palabra por palabra como su
        /// concatenación: con una salva de 13 granadas de las 16 de la pieza, renovada al terminar cada misión y con la
        /// amenaza multiplicada por 5, la pieza de CE queda escasa, silenciada y de nuevo escasa tras la reposición.
        /// </summary>
        [Test]
        public void TheFinalProtectiveFireSaysWhenItsMortarsRunShortWordForWord()
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.FireSupport));
            Entry(doc.GetArray("entries"), "fms.fpf").Set("salvo", 13);
            src.Set(CatalogDocuments.FireSupport, JsonWriter.Write(doc));
            _game.Dispose();
            _game = GameComposition.CreateGame(TestGames.Config(), null, GameCatalog.Load(src));
            _game.Start();
            _perimeter = _game.Context.Services.Get<PerimeterState>();
            _threat = _game.Context.Services.Get<ThreatState>();
            _fires = _game.Context.Services.Get<FireSupportState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            Link();
            Threat(5);
            var sink = new ListLogSink();
            _game.Log.AddSink(sink);
            Assert.IsNotNull(Run(new OrderFireMissionCommand("fms.fpf", Ce, Ce)).Mission);
            var said = new System.Collections.Generic.List<string>();
            for (int i = 0; i < 12 * 60 && said.Count < 3; i++)
            {
                if (!_fires.Missions.Any(x => x.Kind == FireMissionKind.FinalProtective)) Assert.IsNotNull(Run(new OrderFireMissionCommand("fms.fpf", Ce, Ce)).Mission);
                int before = sink.Entries.Count;
                Minutes(1);
                foreach (LogEntry e in sink.Entries.Skip(before))
                    if (e.Origin == PerimeterState.Callsign && e.Message.StartsWith("MRT-", StringComparison.Ordinal)) said.Add(e.Precedence + " · " + e.Message);
            }

            CollectionAssert.AreEqual(new[]
            {
                "Priority · MRT-6/CE CON 1 DISPAROS DE MRT: MUNICIÓN ESCASA, FUEGO RACIONADO.",
                "Priority · MRT-6/CE SIN MUNICIÓN DE MRT: PIEZA SILENCIADA.",
                "Priority · MRT-6/CE CON 2 DISPAROS DE MRT: MUNICIÓN ESCASA, FUEGO RACIONADO.",
            }, said);
        }

        // ---------------------------------------------------------------- Horda y plan automático

        [Test]
        public void AutomaticPlanBarragesTheHordeAndCreditsItsApproach()
        {
            Link();
            Assert.AreEqual(FireResult.Done, Run(new SetFirePlanCommand(true)).Result);
            Assert.IsTrue(_fires.Automatic);
            StringAssert.StartsWith("PLAN DE FUEGOS AUTOMÁTICO: ", Latest("PLAN DE FUEGOS AUTOMÁTICO").Message);
            Until(() => _threat.Horde != null && _threat.Horde.Warned, 5 * 1440, "Horda anunciada en la fase de grupos.");
            Horde h = _threat.Horde;
            Minutes(1);
            Assert.IsTrue(FireSupportState.InRange(Sector(Ce), h.Sector), "Con la semilla de las pruebas la primera horda cae al alcance de la sección de CE.");
            SectorFires target = _fires.Of(h.Sector);
            Assert.AreEqual(PressureLevel.Emergency, target.Level);
            StringAssert.StartsWith("HORDA ANUNCIADA: PRIMER CONTACTO A LAS ", target.Reason);
            Assert.Greater(target.Horde, 0);
            Assert.IsTrue(_fires.Sectors.Where(f => f.Front == h.Sector.Left || f.Front == h.Sector.Right).All(f => f.Level == PressureLevel.Elevated));
            FireMission m = _fires.MissionOn(h.Sector, FireMissionKind.Barrage);
            Assert.IsNotNull(m, "El plan abre la barrera ante la horda anunciada.");
            Assert.IsTrue(m.Auto);
            StringAssert.Contains("SIN GASTAR LA RESERVA DE 4 GRANADAS POR PIEZA", Latest("PLAN DE FUEGOS: MISIÓN DE FUEGO").Message);

            Until(() => _threat.Horde == null, 12 * 60, "La horda termina.");
            HordeRecord rec = _threat.Hordes[0];
            Assert.Greater(rec.Shelled, 0, "Parte de la horda cae por el fuego indirecto en la aproximación.");
            StringAssert.Contains("DE ELLOS POR EL FUEGO INDIRECTO EN LA APROXIMACIÓN", Latest("HORDA RECHAZADA TRAS").Message);
            FireMissionRecord r = _fires.History.First(x => x.Number == m.Number);
            Assert.AreEqual("HORDA RECHAZADA", r.Reason);
            Assert.AreEqual(rec.Shelled, r.Killed);
            Assert.Greater(r.Fired, 0);
            Assert.GreaterOrEqual(r.Fired, 4, "Al menos una salva de 4 granadas con una pieza (0.0.91: granada a granada, la última salva puede quedar corta en la reserva).");
            Assert.IsNotNull(Latest(": BARRERA SOBRE LA OLEADA 1: "));
            Assert.AreEqual(_fires.TotalShelled, _game.Context.Counters.Get(CombatCounters.FireShelled));
        }

        // ---------------------------------------------------------------- Guardado

        [Test]
        public void SaveAndLoadKeepMissionsHistoryAndEvolveIdentically()
        {
            Link();
            Run(new SetFirePlanCommand(true));
            Run(new OrderFireMissionCommand("fms.harass", Ce, Ce));
            Minutes(150);
            FireMission open = Run(new OrderFireMissionCommand("fms.harass", Hc, Ce)).Mission;
            Assert.IsNotNull(open);
            Minutes(37);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                TestGames.NoUpkeep(load.Game);
                FireSupportState twin = load.Game.Context.Services.Get<FireSupportState>();
                Assert.IsTrue(twin.Active);
                Assert.IsTrue(twin.Automatic);
                Assert.AreEqual(_fires.NextNumber, twin.NextNumber);
                Assert.AreEqual(_fires.TotalRounds, twin.TotalRounds);
                Assert.AreEqual(_fires.TotalShelled, twin.TotalShelled);
                Assert.AreEqual(_fires.TotalAvoided, twin.TotalAvoided, 1e-9);
                Assert.AreEqual(1, twin.Missions.Count);
                FireMission b = twin.Missions[0];
                Assert.AreEqual(open.Number, b.Number);
                Assert.AreEqual(open.Fired, b.Fired);
                Assert.AreEqual(open.Avoided, b.Avoided, 1e-9);
                Assert.AreEqual(open.EndAt, b.EndAt);
                Assert.AreSame(b, twin.Of(twin.Perimeter.Find(Ce)).Unit.Mission, "La sección vuelve con su misión.");
                Assert.AreEqual(Of(Hc).Suppression, twin.Of(twin.Perimeter.Find(Hc)).Suppression, 1e-12);
                Assert.AreEqual(_fires.History.Count, twin.History.Count);
                Assert.AreEqual(_fires.History[0].Reason, twin.History[0].Reason);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(240);
                load.Game.Step(240L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                Assert.AreEqual(_fires.TotalRounds, twin.TotalRounds);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        // ---------------------------------------------------------------- Presentación

        [Test]
        public void FrontModelShowsTheFireSupportPanelAndOrdersFromIt()
        {
            Link();
            var model = new PerimeterModel();
            model.Select(Hc);
            model.Refresh(_game);
            StringAssert.StartsWith("APOYO DE FUEGOS: 1 PIEZA EN 1 SECCIÓN, ", model.FireSummary);
            StringAssert.EndsWith("0 MISIONES EN CURSO · A ORDEN DEL MANDO", model.FireSummary);
            FireSupportPanel p = model.FireSupport;
            Assert.IsTrue(p.Visible);
            Assert.AreEqual("PRESIÓN NORMAL", p.LevelText);
            Assert.AreEqual("SIN AMENAZA PARTICULAR SOBRE EL SECTOR", p.ReasonText);
            StringAssert.StartsWith("PREVISTOS ", p.PressureText);
            Assert.AreEqual(2, p.Sources.Count, "La propia (sin piezas) y la de CE: el otro vecino, DF, no tiene piezas.");
            FireSourceRow own = p.Sources[0], ce = p.Sources[1];
            Assert.IsTrue(own.Own);
            Assert.AreEqual("SIN PIEZAS EN POSICIÓN", own.Status);
            Assert.AreEqual("CE", ce.Callsign);
            Assert.IsTrue(ce.Selected, "Se propone la sección libre con granadas.");
            StringAssert.StartsWith("CE · 1 PIEZA · ", ce.Title);
            StringAssert.EndsWith("· EFICACIA 70 %", ce.Title);
            Assert.AreEqual("LIBRE", ce.Status);
            Assert.AreEqual(3, p.Choices.Count);
            Assert.AreEqual("fms.harass", p.MissionId, "Sin horda se propone el hostigamiento.");
            Assert.IsTrue(p.Choices.Single(c => c.Id == "fms.barrage").Locked);
            StringAssert.StartsWith("2 H · 6 GRANADAS POR PIEZA Y HORA · CONTACTOS −35 % · GRUPOS −25 %", p.Choices[0].Text);
            StringAssert.StartsWith("CONSUMO ", p.PreviewText);
            StringAssert.Contains("CONTACTOS −12 % · GRUPOS −9 %", p.PreviewText, "Media cobertura al 70 %.");
            StringAssert.EndsWith("DESDE EL VECINO CE: EFICACIA 70 %", p.PreviewText);
            Assert.IsTrue(p.CanOrder);
            Assert.AreEqual(string.Empty, p.OrderBlock);

            p.SelectMission("fms.barrage");
            model.Refresh(_game);
            Assert.IsFalse(p.CanOrder);
            Assert.AreEqual(FireSupportCommands.Label(FireResult.NoHorde), p.OrderBlock);
            p.SelectMission("fms.harass");
            model.Refresh(_game);
            Assert.IsNotNull(FireSupportPanel.Order(_game, p));
            Minutes(1);
            model.Refresh(_game);
            Assert.AreEqual(1, p.Missions.Count);
            FireMissionRow row = p.Missions[0];
            StringAssert.StartsWith("MISIÓN 1 · HOSTIGAMIENTO SOBRE HC DESDE CE · MANDO", row.Title);
            Assert.IsTrue(row.OnSelected);
            StringAssert.StartsWith("HOSTIGAMIENTO EN CURSO: CONTACTOS −12 %, GRUPOS −9 %", p.EffectText);
            Assert.AreEqual("NORMAL · HOSTIGAMIENTO", model.Sectors.Single(r => r.Id == Hc).FireText);
            Assert.AreEqual(string.Empty, model.Sectors.Single(r => r.Id == Pn).FireText);
            Assert.IsFalse(p.CanOrder);
            Assert.AreEqual(FireSupportCommands.Label(FireResult.Busy), p.OrderBlock);
            StringAssert.StartsWith("MISIÓN 1: HOSTIGAMIENTO SOBRE HC", p.Sources[1].Status);
            Assert.AreEqual(6, p.Front.Count);
            Assert.IsTrue(p.Front.Single(f => f.Callsign == "HC").Selected);
            StringAssert.Contains("NORMAL · ", p.Front.Single(f => f.Callsign == "HC").Text);
            StringAssert.StartsWith("FRENTE: 6 NORMAL · 1 PIEZA EN 1 SECCIÓN, ", p.FrontText);

            Assert.IsNotNull(FireSupportPanel.Cancel(_game, row));
            Assert.IsNotNull(FireSupportPanel.TogglePlan(_game, p));
            Minutes(1);
            model.Refresh(_game);
            Assert.AreEqual(0, p.Missions.Count);
            Assert.IsTrue(p.Automatic);
            StringAssert.StartsWith("PLAN DE FUEGOS AUTOMÁTICO: ", p.PlanText);
            Assert.AreEqual(1, p.History.Count);
            StringAssert.Contains(" · MISIÓN 1 · HOSTIGAMIENTO SOBRE HC DESDE CE (MANDO) · ", p.History[0]);
            StringAssert.EndsWith(" · SUSPENDIDA POR EL MANDO", p.History[0]);
            StringAssert.StartsWith("DESDE EL ENLACE: 1 MISIÓN (0 DEL PLAN) · ", p.TotalsText);
            StringAssert.EndsWith(" · PLAN AUTOMÁTICO", model.FireSummary);
        }
    }
}
