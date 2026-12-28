using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Combat;
using Retaguardia.Combat.Fatigue;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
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
    /// <summary>Fatiga de las escuadras, descanso, relevo en el puesto y rotación automática (0.0.50).</summary>
    public sealed class FatigueTests
    {
        private const string Pn = "sec.north_bridge";
        private const string Hc = "sec.central_hospital";

        private GameManager _game;
        private PerimeterState _perimeter;
        private GarrisonState _garrison;
        private FatigueState _fatigue;
        private GameCatalog _catalog;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _perimeter = _game.Context.Services.Get<PerimeterState>();
            _garrison = _game.Context.Services.Get<GarrisonState>();
            _fatigue = _game.Context.Services.Get<FatigueState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        /// <summary>Frente aislado (el Alto Mando repone la munición) con el enlace del perímetro y sin amenaza.</summary>
        private void Link(double threat = 0)
        {
            TestGames.NoUpkeep(_game);
            Threat(threat);
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            unlocks.GrantSilently(RouteNetworkState.Unlock);
            unlocks.GrantSilently(PerimeterState.Unlock);
            Until(() => _fatigue.Active, 5, "Control de fatiga en servicio con el enlace.");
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

        private Squad SquadOf(string sectorId, string callsignPrefix) => Sector(sectorId).Squads.Single(q => q.Callsign.StartsWith(callsignPrefix, StringComparison.Ordinal));

        private LogEntry Latest(string text) => _game.Log.FindLatestContaining(text);

        /// <summary>Carga la fatiga y deja pasar el minuto en que la jefatura revisa el nivel.</summary>
        private void StrainTo(Squad q, double fatigue)
        {
            _fatigue.Strain(q, fatigue - q.Fatigue);
            Minutes(1);
        }

        private static string Rejects(Action<JsonArray> change)
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Fatigue));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.Fatigue, JsonWriter.Write(doc));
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
        public void CatalogDefinesFiveFatigueLevelsWithGrowingEffects()
        {
            Assert.AreEqual(5, _catalog.FatigueLevels.Count);
            CollectionAssert.AreEqual(new[] { "fat.rested", "fat.fit", "fat.tired", "fat.exhausted", "fat.spent" }, _catalog.FatigueLevels.Select(l => l.Id).ToArray());
            CollectionAssert.AreEqual(new[] { "DESCANSADA", "OPERATIVA", "CANSADA", "AGOTADA", "EXTENUADA" }, _catalog.FatigueLevels.Select(l => l.Name).ToArray());
            FatigueLevelDefinition tired = _catalog.FatigueOf(FatigueLevel.Tired), exhausted = _catalog.FatigueOf(FatigueLevel.Exhausted), spent = _catalog.FatigueOf(FatigueLevel.Spent);
            Assert.AreEqual(50, tired.Floor, 1e-12);
            Assert.AreEqual(70, exhausted.Floor, 1e-12);
            Assert.AreEqual(85, spent.Floor, 1e-12);
            Assert.AreEqual(0.9, tired.Fire, 1e-12);
            Assert.AreEqual(1.3, exhausted.Ammo, 1e-12);
            Assert.AreEqual(1.5, spent.Risk, 1e-12);
            Assert.AreEqual(0.03, spent.Collapse, 1e-12);
            Assert.AreEqual(0, exhausted.Collapse, 1e-12, "Solo la extenuada pierde hombres por agotamiento.");
            Assert.AreEqual("SIN EFECTO EN EL COMBATE", FatigueSystem.Effects(_catalog.FatigueOf(FatigueLevel.Fit)));
            Assert.AreEqual("FUEGO −22 %, CONSUMO DE MUNICIÓN +30 %, BAJAS EN CONTACTO +25 %", FatigueSystem.Effects(exhausted));
            Assert.IsTrue(_catalog.FatigueLevels.All(l => l.Description.Length > 30), "Cada nivel lleva su descripción.");
        }

        [Test]
        public void ValidatorRejectsBrokenFatigueLevels()
        {
            StringAssert.Contains("nivel repetido", Rejects(e => Entry(e, "fat.spent").Set("level", "Exhausted")));
            StringAssert.Contains("el mejor nivel no tiene efectos", Rejects(e => Entry(e, "fat.rested").Set("fire", 0.9)));
            StringAssert.Contains("[fat.exhausted]", Rejects(e => Entry(e, "fat.exhausted").Set("floor", 45.0)));
            StringAssert.Contains("[fat.tired]", Rejects(e => Entry(e, "fat.tired").Set("margin", 30.0)));
            StringAssert.Contains("[fat.exhausted]", Rejects(e => Entry(e, "fat.exhausted").Set("fire", 0.95)));
            StringAssert.Contains("[fat.spent]", Rejects(e => Entry(e, "fat.spent").Set("ammo", 1.2)));
            StringAssert.Contains("[fat.spent]", Rejects(e => Entry(e, "fat.spent").Set("precedence", 0)));
        }

        // ---------------------------------------------------------------- Enlace y dinámica

        [Test]
        public void LinkPutsThePostedSquadsAtTheEquilibriumOfTheirPosture()
        {
            Assert.IsFalse(_fatigue.Active);
            Assert.AreEqual(RotationResult.Locked, Run(new RestSquadCommand(1)).Result, "Sin enlace no hay control de fatiga.");
            Link();
            Assert.IsTrue(_fatigue.Configured);
            LogEntry service = Latest("CONTROL DE FATIGA Y ROTACIÓN EN SERVICIO");
            Assert.IsTrue(service.IsValid);
            Assert.AreEqual(FatigueState.Callsign, service.Origin);
            StringAssert.Contains("FATIGA 30 EN POSTURA NORMAL, 48 EN REFORZADA Y 66 EN MÁXIMA (+8 DE NOCHE)", service.Message);
            foreach (Squad q in _garrison.Squads.Where(x => x.Status == SquadStatus.Posted))
            {
                Assert.AreEqual(FatigueState.Equilibrium(q.Sector, _fatigue.Night), q.Fatigue, 1e-9, q.Callsign);
                Assert.AreEqual(FatigueLevel.Fit, q.FatigueLevel, q.Callsign);
                Assert.AreEqual(1, q.FatigueFire, 1e-12, "Operativa: sin efecto.");
                Assert.GreaterOrEqual(q.LineSince, 0);
            }

            Assert.IsTrue(_fatigue.Sectors.All(r => !r.Auto), "La rotación sale a orden del mando.");
            Assert.AreEqual(1, GarrisonState.FatigueRisk(Sector(Pn), null, true), 1e-12, "Operativas: el riesgo en contacto no cambia.");
        }

        [Test]
        public void MaximumPostureTiresTheSquadsUntilTheyReachCansada()
        {
            Link();
            Squad rifles = SquadOf(Pn, "FUS-3");
            double start = rifles.Fatigue;
            Run(new SetSectorPostureCommand(Pn, SectorPosture.Maximum));
            Assert.AreEqual(FatigueState.RisePerHour, _fatigue.RatePerHour(rifles, _fatigue.Night), 1e-12);
            Assert.Less(_fatigue.HoursToNext(rifles, _fatigue.Night), 9, "CANSADA en unas 8 h al ritmo de la postura máxima.");
            Minutes(60);
            Assert.AreEqual(start + FatigueState.RisePerHour, rifles.Fatigue, 0.1);
            Until(() => rifles.FatigueLevel == FatigueLevel.Tired, 9 * 60, "La postura máxima la lleva a CANSADA.");
            LogEntry tired = Latest("PN: FUS-3/PN (ESCUADRA DE FUSILEROS) CANSADA: FATIGA 50");
            Assert.IsTrue(tired.IsValid);
            StringAssert.Contains("FUEGO −10 %, CONSUMO DE MUNICIÓN +12 %, BAJAS EN CONTACTO +10 %", tired.Message);
            Assert.AreEqual(Precedence.Routine, tired.Precedence);
            Assert.AreEqual(0.9, rifles.FatigueFire, 1e-12);
            Assert.AreEqual(1.12, rifles.FatigueAmmo, 1e-12);
            Assert.AreEqual(1.1, rifles.FatigueRisk, 1e-12);
            Assert.AreEqual(rifles.Definition.Firepower * rifles.Manning * rifles.VeteranFactor * rifles.LightFactor * 0.9, rifles.Effective, 1e-12);

            Run(new SetSectorPostureCommand(Pn, SectorPosture.Normal));
            Assert.AreEqual(-FatigueState.LineRecoveryPerHour, _fatigue.RatePerHour(rifles, _fatigue.Night), 1e-12, "Por encima del equilibrio baja despacio en el puesto.");
            double before = rifles.Fatigue;
            Minutes(60);
            Assert.AreEqual(before - FatigueState.LineRecoveryPerHour, rifles.Fatigue, 0.05);
            Assert.AreEqual(FatigueLevel.Tired, rifles.FatigueLevel, "Histéresis: sigue CANSADA hasta bajar de 45.");
            Assert.GreaterOrEqual(_fatigue.TiredMinutes, 60, "Minutos-escuadra cansadas en posición.");
        }

        [Test]
        public void ContactsLoadTheSquadsThatReceiveThem()
        {
            Assert.AreEqual(1.4, FatigueState.ContactLoad(10, false, false, false), 1e-12);
            Assert.AreEqual(4.7, FatigueState.ContactLoad(10, true, false, false), 1e-12);
            Assert.AreEqual(7, FatigueState.ContactLoad(10, true, true, false), 1e-12);
            Assert.AreEqual(4.7 * 1.25, FatigueState.ContactLoad(10, true, false, true), 1e-12);
            Assert.AreEqual(FatigueState.MaxLoad, FatigueState.ContactLoad(200, true, true, true), 1e-12);
            Link(20);
            Squad hit = null;
            double before = 0;
            for (int i = 0; i < 24 * 60 && hit == null; i++)
            {
                double[] fatigue = _garrison.Squads.Select(q => q.Fatigue).ToArray();
                int[] contacts = _garrison.Squads.Select(q => q.LineContacts).ToArray();
                Minutes(1);
                for (int k = 0; k < contacts.Length && hit == null; k++)
                {
                    Squad q = _garrison.Squads[k];
                    if (q.Status != SquadStatus.Posted || q.LineContacts <= contacts[k]) continue;
                    hit = q;
                    before = fatigue[k];
                }
            }

            Assert.IsNotNull(hit, "Contacto con la amenaza alta.");
            Assert.GreaterOrEqual(hit.Fatigue - before, FatigueState.SupportLoad - 0.05, "El contacto carga la fatiga de quien lo recibe: " + hit.Callsign);
        }

        [Test]
        public void ExhaustedSquadAsksForReliefAndFightsWorse()
        {
            Link();
            Squad rifles = SquadOf(Pn, "FUS-3");
            StrainTo(rifles, 74);
            Assert.AreEqual(FatigueLevel.Exhausted, rifles.FatigueLevel);
            LogEntry log = Latest("FUS-3/PN (ESCUADRA DE FUSILEROS) AGOTADA");
            Assert.IsTrue(log.IsValid);
            Assert.AreEqual(Precedence.Priority, log.Precedence);
            StringAssert.Contains("SOLICITA RELEVO: SIN ESCUADRA EN DESCANSO EN EL SECTOR", log.Message);
            Assert.AreEqual(0.78, rifles.FatigueFire, 1e-12);
            Assert.AreEqual(1.25, GarrisonState.FatigueRisk(Sector(Pn), rifles.Post, false), 1e-12, "Sola en su acceso: todo el riesgo es suyo.");
            Assert.Less(GarrisonState.FatigueRisk(Sector(Pn), null, true), 1.25, "En una infiltración se reparte entre todo el sector.");
            Assert.AreEqual(1, GarrisonState.FatigueRisk(Sector(Pn), SquadOf(Pn, "AMP-1").Post, false), 1e-12);
        }

        // ---------------------------------------------------------------- Descanso y relevo

        [Test]
        public void RestWithTheSpanStillMannedAndReturnWhenRested()
        {
            Link();
            Squad mg = SquadOf(Pn, "AMT-2"), hmg = SquadOf(Pn, "AMP-1");
            FrontApproach span = mg.Post;
            Assert.AreSame(span, hmg.Post);
            Assert.IsTrue(FatigueState.PostKept(mg));
            StrainTo(mg, 60);
            double fire = span.Fire;
            RestSquadCommand rest = Run(new RestSquadCommand(mg.Id));
            Assert.AreEqual(RotationResult.Done, rest.Result);
            Assert.AreEqual(SquadStatus.Resting, mg.Status);
            Assert.IsTrue(mg.InSector);
            Assert.Less(span.Fire, fire, "Pierde el fuego de la ametralladora media.");
            Assert.Greater(span.Fire, 0, "La pesada sigue guarneciendo el vano.");
            StringAssert.Contains("PN: AMT-2/PN (CANSADA, FATIGA 60) PASA A DESCANSO EN LA RETAGUARDIA DEL SECTOR", Latest("PASA A DESCANSO").Message);
            Assert.AreEqual(RotationResult.NoChange, Run(new RestSquadCommand(mg.Id)).Result);
            Assert.AreEqual(RotationResult.NoChange, Run(new ReturnSquadCommand(hmg.Id)).Result);
            Assert.AreEqual(RotationResult.Invalid, Run(new RestSquadCommand(9999)).Result);
            Assert.AreEqual(1, _fatigue.TotalRests);
            Assert.AreEqual(RotationKind.Rest, _fatigue.History[0].Kind);
            Assert.IsFalse(_fatigue.History[0].Auto);

            double rate = _fatigue.RatePerHour(mg, _fatigue.Night);
            Assert.AreEqual(-(_fatigue.Night ? FatigueState.NightRestPerHour : FatigueState.RestPerHour), rate, 1e-12);
            Until(() => mg.FatigueLevel == FatigueLevel.Rested, 8 * 60, "Descansada tras unas horas.");
            Assert.Less(mg.Fatigue, _fatigue.RestedBelow);
            StringAssert.Contains("DISPONIBLE PARA RELEVO O PARA VOLVER A SU PUESTO", Latest("AMT-2/PN DESCANSADA").Message);
            Assert.AreEqual(SquadStatus.Resting, mg.Status, "Sin rotación automática se queda hasta nueva orden.");

            Assert.AreEqual(RotationResult.Done, Run(new ReturnSquadCommand(mg.Id)).Result);
            Assert.AreEqual(SquadStatus.Moving, mg.Status);
            Until(() => mg.Status == SquadStatus.Posted, (int)FatigueState.ReturnMinutes + 2, "De vuelta en el vano.");
            Assert.AreSame(span, mg.Post);
            Assert.GreaterOrEqual(span.Fire, fire - 1e-9, "El vano recupera su fuego.");
            Assert.AreEqual(1, _fatigue.TotalReturns);
        }

        [Test]
        public void ReliefTakesThePostAfterFifteenMinutesAndSendsTheRelievedToRest()
        {
            Link();
            Squad hmg = SquadOf(Pn, "AMP-1"), rifles = SquadOf(Pn, "FUS-3");
            FrontApproach west = rifles.Post;
            StrainTo(rifles, 64);
            Assert.AreEqual(RotationResult.NoReliever, Run(new RelieveSquadCommand(rifles.Id)).Result, "Nadie en descanso en el sector.");
            Assert.AreEqual(RotationResult.Done, Run(new RestSquadCommand(hmg.Id)).Result);
            RelieveSquadCommand relieve = Run(new RelieveSquadCommand(rifles.Id));
            Assert.AreEqual(RotationResult.Done, relieve.Result);
            ReliefOperation op = relieve.Relief;
            Assert.AreSame(hmg, op.Reliever);
            Assert.AreSame(rifles, op.Relieved);
            Assert.AreSame(west, op.Post);
            Assert.AreSame(west, hmg.Post);
            Assert.AreEqual(SquadStatus.Moving, hmg.Status);
            Assert.AreEqual(SquadStatus.Posted, rifles.Status, "La relevada sigue tirando hasta que llega el relevo.");
            StringAssert.Contains("PN: RELEVO EN " + west.Name + ". AMP-1/PN", Latest("RELEVA A FUS-3/PN").Message);
            Assert.AreEqual(RotationResult.Busy, Run(new RelieveSquadCommand(rifles.Id)).Result);
            Assert.AreEqual(RotationResult.Busy, Run(new RestSquadCommand(rifles.Id)).Result);

            Until(() => _fatigue.Reliefs.Count == 0, (int)FatigueState.ReliefMinutes + 2, "Relevo completado.");
            Assert.AreEqual(SquadStatus.Posted, hmg.Status);
            Assert.AreEqual(SquadStatus.Resting, rifles.Status);
            Assert.AreSame(west, rifles.Post, "La relevada conserva su puesto para volver.");
            Assert.AreEqual(0, hmg.Relieving);
            StringAssert.Contains("RELEVO COMPLETADO EN " + west.Name + ". AMP-1/PN EN POSICIÓN", Latest("RELEVO COMPLETADO").Message);
            Assert.AreEqual(1, _fatigue.TotalReliefs);
            Assert.AreEqual(1, _game.Context.Counters.Get(CombatCounters.Reliefs), 1e-9);
            Assert.AreEqual(RotationKind.Relief, _fatigue.History[0].Kind);
            Assert.Greater(west.Fire, 0);
        }

        [Test]
        public void AutomaticRotationRestsRelievesAndReturnsTheSquadsOfTheSector()
        {
            Link();
            Assert.AreEqual(RotationResult.Invalid, Run(new SetRotationCommand("sec.none", true)).Result);
            Assert.AreEqual(RotationResult.Done, Run(new SetRotationCommand(Pn, true)).Result);
            Assert.AreEqual(RotationResult.NoChange, Run(new SetRotationCommand(Pn, true)).Result);
            Assert.IsTrue(_fatigue.Find(Pn).Auto);
            Assert.IsFalse(_fatigue.Find(Hc).Auto);
            StringAssert.Contains("ROTACIÓN AUTOMÁTICA EN PN", Latest("ROTACIÓN AUTOMÁTICA EN").Message);

            Squad mg = SquadOf(Pn, "AMT-2"), rifles = SquadOf(Pn, "FUS-3");
            StrainTo(mg, 56);
            Until(() => mg.Status == SquadStatus.Resting, FatigueState.AutoEvery + 1, "Cansada con el vano guarnecido: descanso automático.");
            StringAssert.Contains("POR LA ROTACIÓN AUTOMÁTICA", Latest("AMT-2/PN (CANSADA").Message);
            Assert.IsTrue(_fatigue.History[0].Auto);

            StrainTo(rifles, 66);
            Until(() => _fatigue.ReliefOf(rifles) != null, 5 * 60, "La ametralladora descansada releva a los fusileros cansados.");
            Assert.AreSame(mg, _fatigue.ReliefOf(rifles).Reliever);
            Assert.IsTrue(_fatigue.ReliefOf(rifles).Auto);
            Assert.LessOrEqual(mg.Fatigue, rifles.Fatigue - FatigueState.FreshGap + 1e-9);
            Until(() => rifles.Status == SquadStatus.Resting, (int)FatigueState.ReliefMinutes + 2, "Relevo completado.");
            Until(() => rifles.Status == SquadStatus.Moving || rifles.Status == SquadStatus.Posted, 10 * 60, "Descansada, la rotación la devuelve a su puesto.");
            StringAssert.Contains("VUELVE A SU PUESTO", Latest("FUS-3/PN (DESCANSADA").Message);
            Assert.GreaterOrEqual(_fatigue.TotalAuto, 3);
            Assert.AreEqual(1, _fatigue.TotalReliefs);
            Assert.IsTrue(_fatigue.Find(Pn).Rests >= 1 && _fatigue.Find(Pn).Reliefs == 1 && _fatigue.Find(Pn).Returns >= 1);

            Assert.AreEqual(RotationResult.Done, Run(new SetRotationCommand(string.Empty, false)).Result);
            Assert.IsTrue(_fatigue.Sectors.All(r => !r.Auto));
        }

        [Test]
        public void SpentSquadsLoseMenToExhaustion()
        {
            Link();
            Squad rifles = SquadOf(Pn, "FUS-3");
            int killed = _garrison.TotalKilled, wounded = _garrison.TotalWounded;
            for (int h = 0; h < 48 && _garrison.TotalCollapsed == 0; h++)
            {
                StrainTo(rifles, 95);
                Assert.AreEqual(FatigueLevel.Spent, rifles.FatigueLevel);
                Minutes(59);
            }

            Assert.Greater(_garrison.TotalCollapsed, 0, "Extenuada: caídas por agotamiento.");
            Assert.AreEqual(_garrison.TotalCollapsed, rifles.Collapsed);
            Assert.AreEqual(_garrison.TotalCollapsed, _fatigue.TotalCollapses);
            Assert.AreEqual(_garrison.TotalCollapsed, _game.Context.Counters.Get(CombatCounters.Collapses), 1e-9);
            Assert.AreEqual(killed, _garrison.TotalKilled);
            Assert.AreEqual(wounded, _garrison.TotalWounded, "Las caídas por agotamiento no van a la relación de bajas.");
            LogEntry log = Latest("POR AGOTAMIENTO");
            StringAssert.Contains("PN: FUS-3/PN EXTENUADA. CA", log.Message);
            StringAssert.Contains("AL PUESTO DE SOCORRO, ALTA EN 8 H", log.Message);
            Assert.AreEqual(Precedence.Priority, log.Precedence);
            Assert.AreEqual(RotationKind.Collapse, _fatigue.History[0].Kind);
            Assert.AreEqual(_garrison.TotalCollapsed, _fatigue.Find(Pn).Collapses);
        }

        // ---------------------------------------------------------------- Persistencia

        [Test]
        public void SaveAndLoadMidReliefKeepTheFatigueAndEvolveIdentically()
        {
            Link(1);
            Squad hmg = SquadOf(Pn, "AMP-1"), rifles = SquadOf(Pn, "FUS-3");
            Run(new RestSquadCommand(hmg.Id));
            Minutes(90);
            StrainTo(rifles, 72);
            Assert.AreEqual(RotationResult.Done, Run(new RelieveSquadCommand(rifles.Id, hmg.Id)).Result);
            Run(new SetRotationCommand(Pn, true));
            Minutes(5);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                TestGames.NoUpkeep(load.Game);
                load.Game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, 1) });
                FatigueState twin = load.Game.Context.Services.Get<FatigueState>();
                GarrisonState garrison = load.Game.Context.Services.Get<GarrisonState>();
                Assert.IsTrue(twin.Active);
                Assert.IsTrue(twin.Find(Pn).Auto);
                Assert.AreEqual(1, twin.Reliefs.Count);
                Assert.AreEqual(_fatigue.Reliefs[0].Number, twin.Reliefs[0].Number);
                Assert.AreEqual(hmg.Id, twin.Reliefs[0].Reliever.Id);
                Assert.AreEqual(rifles.Id, twin.Reliefs[0].Relieved.Id);
                Assert.AreEqual(_fatigue.TotalRests, twin.TotalRests);
                Assert.AreEqual(_fatigue.TotalAuto, twin.TotalAuto);
                Assert.AreEqual(_fatigue.History.Count, twin.History.Count);
                Assert.AreEqual(_fatigue.History[0].Text, twin.History[0].Text);
                Squad r2 = garrison.Find(rifles.Id);
                Assert.AreEqual(rifles.Fatigue, r2.Fatigue, 1e-12);
                Assert.AreEqual(rifles.FatigueLevel, r2.FatigueLevel);
                Assert.AreEqual(rifles.FatigueFire, r2.FatigueFire, 1e-12);
                Assert.AreEqual(rifles.Effective, r2.Effective, 1e-12);
                Assert.AreEqual(rifles.LineSince, r2.LineSince);
                Assert.AreEqual(hmg.Relieving, garrison.Find(hmg.Id).Relieving);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(300);
                load.Game.Step(300L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                Assert.AreEqual(_fatigue.TotalReliefs, twin.TotalReliefs);
                Assert.AreEqual(1, twin.TotalReliefs);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        // ---------------------------------------------------------------- Presentación

        [Test]
        public void FrontModelShowsTheFatiguePanelAndOrdersFromIt()
        {
            Link();
            var model = new PerimeterModel();
            model.Select(Hc);
            model.Refresh(_game);
            StringAssert.StartsWith("FATIGA: ", model.FatigueSummary);
            StringAssert.EndsWith("ROTACIÓN EN 0 SECTORES", model.FatigueSummary);
            FatiguePanel p = model.Fatigue;
            Assert.IsTrue(p.Visible);
            Assert.IsTrue(p.NoReserve, "HC: cada escuadra sola en su acceso.");
            StringAssert.StartsWith("SIN RESERVA DE ROTACIÓN", p.ReserveText);
            StringAssert.EndsWith("FORMAR OTRA ESCUADRA DA RESERVA DE ROTACIÓN", p.ReserveText);
            Assert.AreEqual(3, p.Squads.Count);
            Assert.AreEqual(3, p.Marks.Count);
            Assert.AreEqual(0.5, p.Marks[0], 1e-12);
            Assert.AreEqual(0.85, p.Marks[2], 1e-12);
            Assert.AreEqual(6, p.Front.Count);
            StringAssert.StartsWith("VIGILANCIA NORMAL: EN SU PUESTO LAS ESCUADRAS TIENDEN A FATIGA 30 (38 DE NOCHE)", p.EquilibriumText);
            FatigueSquadRow row = p.Squads[0];
            Assert.AreEqual("FATIGA " + FatigueState.Points(_garrison.Find(row.Id).Fatigue) + " · OPERATIVA", row.LevelText);
            Assert.AreEqual("EL ACCESO QUEDA SIN GUARNECER", row.RestWarning);
            Assert.IsTrue(row.CanRest);
            Assert.IsFalse(row.CanRelieve);
            Assert.AreEqual("SIN RELEVO EN EL SECTOR", row.RelieveText);
            Assert.AreEqual(string.Empty, model.Sectors.Single(s => s.Id == Hc).FatigueText, "Operativas: sin marca en la tarjeta.");

            model.Select(Pn);
            model.Refresh(_game);
            p = model.Fatigue;
            Assert.IsFalse(p.NoReserve);
            StringAssert.StartsWith("RESERVA DE ROTACIÓN: 0 ESCUADRAS EN DESCANSO · 2 ESCUADRAS EN PUESTOS DOBLADOS", p.ReserveText);
            Squad rifles = SquadOf(Pn, "FUS-3");
            StrainTo(rifles, 58);
            model.Refresh(_game);
            Assert.AreEqual("CANSADA 58", model.Sectors.Single(s => s.Id == Pn).FatigueText);
            Assert.AreEqual(FatigueLevel.Tired, model.Sectors.Single(s => s.Id == Pn).FatigueLevel);
            FatigueSquadRow hmgRow = p.Squads.Single(r => r.Callsign == "AMP-1/PN");
            Assert.AreEqual(string.Empty, hmgRow.RestWarning, "El vano queda con la otra ametralladora.");
            Assert.IsNotNull(FatiguePanel.Rest(_game, hmgRow));
            _game.Step(1);
            model.Refresh(_game);
            hmgRow = p.Squads.Single(r => r.Callsign == "AMP-1/PN");
            Assert.IsTrue(hmgRow.Resting);
            Assert.IsTrue(hmgRow.CanReturn);
            StringAssert.StartsWith("EN DESCANSO", hmgRow.StatusText);
            StringAssert.Contains("DESCANSADA EN", hmgRow.TrendText);
            FatigueSquadRow rifleRow = p.Squads.Single(r => r.Callsign == "FUS-3/PN");
            Assert.IsTrue(rifleRow.CanRelieve);
            StringAssert.StartsWith("RELEVAR CON AMP-1/PN (FATIGA ", rifleRow.RelieveText);
            GarrisonSquadRow g = model.Garrison.Squads.Single(r => r.Callsign == "AMP-1/PN");
            StringAssert.StartsWith("EN DESCANSO EN LA RETAGUARDIA DEL SECTOR", g.StatusText);
            StringAssert.StartsWith("FATIGA ", g.FatigueText);
            Assert.IsTrue(g.Resting);
            StringAssert.Contains("CANSADA · FUEGO −10 %", model.Garrison.Squads.Single(r => r.Callsign == "FUS-3/PN").FatigueText);

            Assert.IsNotNull(FatiguePanel.Relieve(_game, rifleRow));
            _game.Step(1);
            model.Refresh(_game);
            Assert.AreEqual(1, p.Reliefs.Count);
            StringAssert.StartsWith("RELEVO 1 · PN · ", p.Reliefs[0].Title);
            StringAssert.EndsWith("· MANDO", p.Reliefs[0].Title);
            Assert.IsNotNull(FatiguePanel.ToggleRotation(_game, p));
            _game.Step(1);
            model.Refresh(_game);
            Assert.IsTrue(p.Auto);
            StringAssert.StartsWith("ROTACIÓN AUTOMÁTICA EN PN", p.AutoText);
            Assert.AreEqual("PN", p.Front.Single(f => f.Id == Pn).Callsign);
            StringAssert.EndsWith("ROTACIÓN", p.Front.Single(f => f.Id == Pn).Text);
            Assert.AreEqual(RotationKind.Rest, _fatigue.History.Last().Kind);
            StringAssert.Contains("DESCANSO (MANDO)", p.History.Last());
            StringAssert.StartsWith("DESDE EL ENLACE: 0 RELEVOS · 1 DESCANSO · 0 VUELTAS AL PUESTO · 0 BAJAS POR AGOTAMIENTO", p.TotalsText);
            StringAssert.StartsWith("FATIGA DE LA GUARNICIÓN: ", _fatigue.SitrepClause());
            StringAssert.Contains("0 EN DESCANSO, 1 RELEVO EN CURSO", _fatigue.SitrepClause());
        }
    }
}
