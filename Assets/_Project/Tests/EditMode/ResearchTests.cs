using System;
using System.Linq;
using NUnit.Framework;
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
using Retaguardia.Economy.Personnel;
using Retaguardia.Presentation;
using Retaguardia.Progression.Research;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>
    /// Sección Técnica de Investigación (0.0.59): catálogo y validador; apertura con requisitos, pruebas, cola y
    /// material; estudio por horas con cierre, medidas en vigor y horas sobrantes; prioridad y anulación con
    /// reembolso; ritmo con analistas, salas de análisis, velocidad de estudio y moral de la retaguardia; avisos de
    /// pruebas reunidas; parte diario; guardado, partidas anteriores y pestaña INVESTIGACIÓN.
    /// </summary>
    public sealed class ResearchTests
    {
        private const string Night = "rsc.inf.night";
        private const string Impact = "rsc.inf.impact";
        private const string Hordes = "rsc.inf.hordes";
        private const string Reload = "rsc.bal.reload";
        private const string Wear = "rsc.bal.wear";
        private const string Power = "rsc.bal.power";
        private const string Fuel = "rsc.tra.fuel";
        private const string Triage = "rsc.san.triage";

        private GameManager _game;
        private ResearchState _research;
        private EconomyState _eco;
        private GameCatalog _catalog;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _research = _game.Context.Services.Get<ResearchState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _tps = _game.Config.TicksPerSecond;
            TestGames.NoUpkeep(_game);
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        // ---------------------------------------------------------------- Utilidades

        private void Minutes(long minutes) => _game.Step(minutes * _tps);

        /// <summary>Avanza hasta la siguiente hora en punto ya procesada por la sección.</summary>
        private void ToHour()
        {
            for (int i = 0; i < 62; i++)
            {
                Minutes(1);
                if (_research.Now % 60 == 0) return;
            }

            Assert.Fail("Sin hora en punto.");
        }

        private void Hours(int hours)
        {
            for (int i = 0; i < hours; i++) ToHour();
        }

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private ResearchFile File(string id) => _research.Find(id);

        private void Material(double amount = 500)
        {
            foreach (string item in new[] { "res.parts", "res.chemicals", "res.scrap" }) _eco.Base.SetAmount(_eco.Catalog.Require(item), amount);
        }

        /// <summary>Reúne las pruebas de un expediente en los contadores de la campaña.</summary>
        private void Evidence(params string[] ids)
        {
            foreach (string id in ids)
            {
                ResearchEvidence e = File(id).Definition.Evidence;
                double have = _game.Context.Counters.Get(e.Counter);
                if (have < e.Amount) _game.Context.Counters.Add(e.Counter, e.Amount - have);
            }
        }

        private void Speed(double factor) => _game.Context.Modifiers.SetSource("test.research", new[] { new StatModifier(StatKeys.ResearchSpeed, ModifierKind.Multiply, factor) });

        private LogEntry Latest(string text) => _game.Log.FindLatestContaining(text);

        private int Count(string fragment)
        {
            int n = 0;
            for (int i = 0; i < _game.Log.Count; i++)
            {
                string m = _game.Log[i].Message;
                if (m != null && m.Contains(fragment)) n++;
            }

            return n;
        }

        private void Started()
        {
            Minutes(1);
            Assert.IsTrue(_research.Started);
        }

        private static string Rejects(Action<JsonArray> change)
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Research));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.Research, JsonWriter.Write(doc));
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
        public void CatalogHasOneOfficeFourBranchesAndSixteenFilesInTiers()
        {
            Assert.IsTrue(_catalog.HasResearch);
            Assert.IsTrue(_research.Configured);
            ResearchDefinition office = _catalog.ResearchOffice;
            Assert.AreEqual("rsc.office", office.Id);
            Assert.AreEqual(2, office.Analysts);
            Assert.AreEqual(8, office.MaxAnalysts);
            Assert.AreEqual(4, office.Queue);
            Assert.AreEqual(5, _research.QueueCapacity, "Cola más el expediente en estudio.");
            Assert.AreEqual(4, _catalog.ResearchBranches.Count);
            Assert.AreEqual(16, _catalog.ResearchFiles.Count);
            Assert.AreEqual(16, _catalog.ResearchFiles.Select(f => f.Code).Distinct().Count(), "Signaturas únicas.");
            foreach (ResearchDefinition b in _catalog.ResearchBranches)
            {
                var files = _catalog.ResearchFiles.Where(f => f.Branch == b.Id).ToList();
                Assert.AreEqual(4, files.Count, b.Name);
                Assert.AreEqual(1, files.Count(f => f.Tier == 1), b.Name);
                Assert.IsFalse(string.IsNullOrEmpty(b.Abbr));
            }

            foreach (ResearchDefinition f in _catalog.ResearchFiles)
            {
                Assert.Greater(f.Hours, 0, f.Code);
                Assert.Greater(f.Effects.Count, 0, f.Code);
                Assert.IsFalse(f.Cost.IsEmpty, f.Code);
                Assert.IsNotNull(f.Evidence, f.Code);
                Assert.IsFalse(string.IsNullOrEmpty(f.Measures), f.Code);
                Assert.IsFalse(string.IsNullOrEmpty(f.Findings), f.Code);
                Assert.AreEqual(f.Tier == 1, f.Requires.Count == 0, f.Code);
                Assert.IsTrue(f.Code.StartsWith(_catalog.Research.Require(f.Branch).Abbr + "-", StringComparison.Ordinal), f.Code);
            }

            UpgradeState upgrades = _game.Context.Services.Get<UpgradeState>();
            UpgradeDefinition room = upgrades.Definitions.Require(ResearchModel.RoomUpgrade);
            Assert.AreEqual(4, room.MaxLevel);
            Assert.AreEqual(StatKeys.ResearchAnalysts, room.EffectsPerLevel[0].Stat);
            Assert.AreEqual("ANALISTAS DE LA SECCIÓN TÉCNICA", StatLabels.NameOf(StatKeys.ResearchAnalysts));
        }

        [Test]
        public void TheValidatorRejectsBrokenFiles()
        {
            StringAssert.Contains("otra rama", Rejects(e => Entry(e, Impact).GetArray("requires").Add(Reload)).ToLowerInvariant());
            StringAssert.Contains("primer escalón", Rejects(e => Entry(e, Night).Set("requires", new JsonArray().Add(Reload))).ToLowerInvariant());
            StringAssert.Contains("signatura", Rejects(e => Entry(e, Hordes).Set("code", "INF-01")).ToLowerInvariant());
            StringAssert.Contains("pruebas", Rejects(e => Entry(e, Night).GetObject("evidence").Set("amount", 0)).ToLowerInvariant());
            StringAssert.Contains("rama", Rejects(e => Entry(e, Fuel).Set("branch", "rsc.branch.none")).ToLowerInvariant());
        }

        // ---------------------------------------------------------------- Apertura

        [Test]
        public void TheSectionStartsWithAReportAndTheFirstTierWaitsForEvidence()
        {
            Started();
            LogEntry start = Latest("SECCIÓN TÉCNICA DE INVESTIGACIÓN CONSTITUIDA");
            Assert.IsNotNull(start.Message);
            StringAssert.Contains("2 ANALISTAS", start.Message);
            StringAssert.Contains("16 EXPEDIENTES EN 4 RAMAS", start.Message);
            StringAssert.Contains("INF-01", start.Message);
            Assert.AreEqual(2, _research.Analysts);
            Assert.AreEqual(ResearchStatus.Gathering, _research.StatusOf(File(Night)));
            Assert.AreEqual(ResearchStatus.Locked, _research.StatusOf(File(Impact)));
            Assert.AreEqual(4, _research.CountOf(ResearchStatus.Gathering));
            Assert.AreEqual(12, _research.CountOf(ResearchStatus.Locked));
        }

        [Test]
        public void OpeningChecksRequirementsEvidenceMaterialAndThenPaysAndQueues()
        {
            Started();
            Material(0);
            Assert.AreEqual(ResearchResult.RequirementMissing, Run(new OpenResearchCommand(Impact)).Result);
            StringAssert.Contains("INF-01", Latest("APERTURA DENEGADA").Message);
            Assert.AreEqual(ResearchResult.EvidenceMissing, Run(new OpenResearchCommand(Night)).Result);
            StringAssert.Contains("FALTAN PRUEBAS", Latest("APERTURA DENEGADA").Message);
            Evidence(Night);
            Assert.AreEqual(ResearchStatus.Available, _research.StatusOf(File(Night)));
            Assert.AreEqual(ResearchResult.InsufficientResources, Run(new OpenResearchCommand(Night)).Result);
            Assert.AreEqual(ResearchResult.Unknown, Run(new OpenResearchCommand("rsc.none")).Result);
            Material(10);
            var open = Run(new OpenResearchCommand(Night));
            Assert.AreEqual(ResearchResult.Ok, open.Result);
            Assert.AreEqual(8, _eco.Base.Get(_eco.Catalog.Require("res.parts")), 1e-9, "Paga 2 RPU al abrir.");
            Assert.AreEqual(ResearchStatus.Studying, _research.StatusOf(File(Night)));
            Assert.AreSame(File(Night), _research.Studying);
            StringAssert.Contains("EXPEDIENTE INF-01", Latest("ABIERTO").Message);
            StringAssert.Contains("EN ESTUDIO", Latest("ABIERTO").Message);
            Assert.AreEqual(ResearchResult.AlreadyOpen, Run(new OpenResearchCommand(Night)).Result);
            Assert.AreEqual(1, _research.TotalOpened);
        }

        [Test]
        public void TheQueueAdmitsTheOfficeQueuePlusTheFileInStudy()
        {
            Started();
            Material();
            Evidence(Night, Reload);
            Speed(100);
            Run(new OpenResearchCommand(Night));
            Run(new OpenResearchCommand(Reload));
            ToHour();
            Assert.IsTrue(File(Night).Closed && File(Reload).Closed, "A ritmo ×100 se cierran en una hora.");
            Speed(1);
            Evidence(Fuel, Triage, Impact, Hordes, Wear, Power);
            foreach (string id in new[] { Fuel, Triage, Impact, Hordes, Wear }) Assert.AreEqual(ResearchResult.Ok, Run(new OpenResearchCommand(id)).Result, id);
            Assert.AreEqual(5, _research.Queue.Count);
            Assert.AreEqual(ResearchResult.QueueFull, Run(new OpenResearchCommand(Power)).Result);
            StringAssert.Contains("COLA COMPLETA", Latest("APERTURA DENEGADA").Message);
        }

        // ---------------------------------------------------------------- Estudio

        [Test]
        public void StudyAdvancesEachHourClosesAppliesTheMeasuresAndCarriesTheSpareHours()
        {
            Started();
            Material();
            Evidence(Night, Reload);
            Speed(1.3);
            Assert.AreEqual(1, _research.Learning, 1e-12, "Retaguardia FIRME al empezar.");
            Assert.AreEqual(2.6, _research.Rate, 1e-9);
            Run(new OpenResearchCommand(Night));
            Run(new OpenResearchCommand(Reload));
            Assert.AreEqual(1, _game.Context.Modifiers.Factor(StatKeys.CombatWatch), 1e-12);
            Hours(11);
            Assert.AreEqual(28.6, File(Night).Progress, 1e-9);
            Assert.IsFalse(File(Night).Closed);
            Assert.AreEqual(0, File(Reload).Progress, 1e-12);
            Hours(1);
            Assert.IsTrue(File(Night).Closed);
            Assert.AreEqual(ResearchStatus.Closed, _research.StatusOf(File(Night)));
            Assert.AreEqual(1.2, File(Reload).Progress, 1e-9, "Las horas sobrantes pasan al siguiente.");
            Assert.AreSame(File(Reload), _research.Studying);
            Assert.AreEqual(1.06, _game.Context.Modifiers.Factor(StatKeys.CombatWatch), 1e-12, "VIGILANCIA +6 % en vigor.");
            LogEntry closed = Latest("CERRADO. CONCLUSIONES");
            Assert.IsNotNull(closed.Message);
            StringAssert.Contains("INF-01", closed.Message);
            StringAssert.Contains("MEDIDAS EN VIGOR: VIGILANCIA +6 %", closed.Message);
            StringAssert.Contains("PASA A ESTUDIO BAL-01", closed.Message);
            Assert.AreEqual(1, _game.Context.Counters.Get(ResearchSystem.ClosedCounter), 1e-12);
            Assert.AreEqual(31.2, _research.TotalStudied, 1e-9);
            Assert.AreEqual(ResearchStatus.Gathering, _research.StatusOf(File(Impact)), "Requisito cerrado; faltan pruebas.");
            Hours(9);
            Assert.IsTrue(File(Reload).Closed);
            Assert.AreEqual(1.04, _game.Context.Modifiers.Factor(StatKeys.ManualPressYield), 1e-12);
            Assert.IsNull(_research.Studying);
            Hours(1);
            Assert.Greater(_research.IdleHours, 2.5, "Sin cola se pierden horas de estudio.");
        }

        [Test]
        public void PriorityPutsAFileInStudyAndTheOtherKeepsItsHours()
        {
            Started();
            Material();
            Evidence(Night, Fuel);
            Run(new OpenResearchCommand(Night));
            Run(new OpenResearchCommand(Fuel));
            Hours(5);
            Assert.AreEqual(10, File(Night).Progress, 1e-9);
            Assert.AreEqual(ResearchResult.Unchanged, Run(new PrioritizeResearchCommand(Night)).Result);
            Assert.AreEqual(ResearchResult.Ok, Run(new PrioritizeResearchCommand(Fuel)).Result);
            Assert.AreSame(File(Fuel), _research.Studying);
            Assert.AreEqual(ResearchStatus.Queued, _research.StatusOf(File(Night)));
            StringAssert.Contains("INF-01 PATRONES", Latest("PRIORIDAD AL EXPEDIENTE").Message);
            StringAssert.Contains("10 H DE ESTUDIO", Latest("PRIORIDAD AL EXPEDIENTE").Message);
            Hours(3);
            Assert.AreEqual(6, File(Fuel).Progress, 1e-9);
            Assert.AreEqual(10, File(Night).Progress, 1e-9, "El que espera conserva sus horas.");
            Assert.AreEqual(ResearchResult.NotOpen, Run(new PrioritizeResearchCommand(Triage)).Result);
        }

        [Test]
        public void CancellingRefundsAllBeforeStudyAndHalfAfterAndLosesTheHours()
        {
            Started();
            Material(100);
            Evidence(Impact, Night, Triage);
            Run(new OpenResearchCommand(Triage));
            Assert.AreEqual(85, _eco.Base.Get(_eco.Catalog.Require("res.chemicals")), 1e-9);
            Run(new OpenResearchCommand(Night));
            var first = Run(new CancelResearchCommand(Night));
            Assert.AreEqual(ResearchResult.Ok, first.Result);
            Assert.AreEqual(1, first.Refunded, 1e-12, "Sin empezar devuelve todo.");
            Assert.AreEqual(100, _eco.Base.Get(_eco.Catalog.Require("res.parts")), 1e-9);
            Hours(4);
            Assert.AreEqual(8, File(Triage).Progress, 1e-9);
            var second = Run(new CancelResearchCommand(Triage));
            Assert.AreEqual(0.5, second.Refunded, 1e-12);
            Assert.AreEqual(92.5, _eco.Base.Get(_eco.Catalog.Require("res.chemicals")), 1e-9, "Devuelve la mitad de 15.");
            Assert.AreEqual(0, File(Triage).Progress, 1e-12);
            Assert.AreEqual(ResearchStatus.Available, _research.StatusOf(File(Triage)));
            StringAssert.Contains("8 H DE ESTUDIO PERDIDAS", Latest("ANULADO").Message);
            StringAssert.Contains("50 %", Latest("ANULADO").Message);
            Assert.AreEqual(2, _research.TotalCancelled);
            Assert.AreEqual(ResearchResult.NotOpen, Run(new CancelResearchCommand(Triage)).Result);
            Assert.AreEqual(0, _research.Queue.Count);

            // Lo que no cabe en Base Central se pierde y se informa.
            Run(new OpenResearchCommand(Night));
            var parts = _eco.Catalog.Require("res.parts");
            _eco.Base.SetAmount(parts, _eco.Base.Capacity(parts) - 0.5);
            var third = Run(new CancelResearchCommand(Night));
            Assert.AreEqual(1.5, third.Lost, 1e-9);
            Assert.AreEqual(_eco.Base.Capacity(parts), _eco.Base.Get(parts), 1e-9);
            StringAssert.Contains("1.5 SIN CABIDA EN BASE CENTRAL", Latest("ANULADO").Message);
        }

        [Test]
        public void TheRateFollowsAnalystsRoomsSpeedAndRearMorale()
        {
            Started();
            RearPersonnelState rear = _game.Context.Services.Get<RearPersonnelState>();
            Assert.AreSame(rear, _research.Rear);
            Assert.AreEqual(2, _research.Rate, 1e-12);
            _game.Context.Modifiers.SetSource("test.rooms", new[] { new StatModifier(StatKeys.ResearchAnalysts, ModifierKind.Add, 3) });
            Assert.AreEqual(5, _research.Analysts);
            _game.Context.Modifiers.SetSource("test.rooms", new[] { new StatModifier(StatKeys.ResearchAnalysts, ModifierKind.Add, 30) });
            Assert.AreEqual(8, _research.Analysts, "Tope de la sección.");
            _game.Context.Modifiers.ClearSource("test.rooms");
            Speed(1.5);
            Assert.AreEqual(3, _research.Rate, 1e-12);
            Assert.AreEqual(_research.Analysts * _research.Office.HoursPerAnalyst * _research.Speed * rear.MoraleLearning, _research.Rate, 1e-12);

            UpgradeState upgrades = _game.Context.Services.Get<UpgradeState>();
            UpgradeDefinition room = upgrades.Definitions.Require(ResearchModel.RoomUpgrade);
            _game.Context.Modifiers.SetSource(UpgradeState.SourcePrefix + room.Id, room.EffectsPerLevel);
            Assert.AreEqual(3, _research.Analysts, "Cada sala de análisis añade un analista.");
        }

        [Test]
        public void ReadyFilesAreAnnouncedOnceAndTheDailyReportComesAtSeven()
        {
            Started();
            Material();
            Evidence(Night);
            ToHour();
            LogEntry ready = Latest("DISPONIBLE: PRUEBAS REUNIDAS");
            Assert.IsNotNull(ready.Message);
            StringAssert.Contains("INF-01", ready.Message);
            Assert.IsTrue(File(Night).Announced);
            int count = Count("INF-01 PATRONES DE ACTIVIDAD NOCTURNA DISPONIBLE");
            Hours(2);
            Assert.AreEqual(count, Count("INF-01 PATRONES DE ACTIVIDAD NOCTURNA DISPONIBLE"), "Un aviso por expediente.");
            Assert.AreEqual(1, _research.Reports.Count, "Primer parte a las 0700 del primer día.");
            StringAssert.Contains("SIN EXPEDIENTE EN ESTUDIO", _research.Reports[0].Text);
            Assert.AreEqual(Precedence.Priority, Latest("PARTE DE LA SECCIÓN TÉCNICA").Precedence, "Sección parada con expedientes disponibles.");
            Speed(0.5);
            Run(new OpenResearchCommand(Night));
            for (int i = 0; i < 1442 && _research.Reports.Count == 1; i++) Minutes(1);
            Assert.AreEqual(2, _research.Reports.Count);
            ResearchReport r = _research.Reports[0];
            Assert.AreEqual(Precedence.Routine, Latest("PARTE DE LA SECCIÓN TÉCNICA").Precedence);
            Assert.AreEqual(420, r.Minute % 1440);
            StringAssert.StartsWith("PARTE DE LA SECCIÓN TÉCNICA", r.Text);
            StringAssert.Contains("EN ESTUDIO: INF-01", r.Text);
            StringAssert.Contains("CERRADOS 0 DE 16", r.Text);
            StringAssert.Contains("1 H DE ESTUDIO POR HORA", r.Text);
            Assert.AreEqual(22, r.Studied, 1e-9, "Abierto a las 0900: 22 H hasta el parte.");
            Assert.Greater(r.Studied, 0);
            Assert.AreEqual(0, _research.DayStudied, 1e-12, "El parte reinicia la cuenta del día.");
        }

        // ---------------------------------------------------------------- Guardado

        [Test]
        public void SaveAndLoadKeepTheFilesTheQueueAndTheMeasuresAndEvolveIdentically()
        {
            Started();
            Material();
            Evidence(Night, Fuel, Triage);
            Speed(1.3);
            Run(new OpenResearchCommand(Night));
            Run(new OpenResearchCommand(Fuel));
            Run(new OpenResearchCommand(Triage));
            Run(new PrioritizeResearchCommand(Fuel));
            Hours(14);
            Assert.IsTrue(File(Fuel).Closed);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                TestGames.NoUpkeep(load.Game);
                load.Game.Context.Modifiers.SetSource("test.research", new[] { new StatModifier(StatKeys.ResearchSpeed, ModifierKind.Multiply, 1.3) });
                ResearchState copy = load.Game.Context.Services.Get<ResearchState>();
                Assert.IsTrue(copy.Started);
                Assert.AreEqual(_research.Queue.Select(f => f.Id).ToArray(), copy.Queue.Select(f => f.Id).ToArray());
                foreach (ResearchFile f in _research.Files)
                {
                    ResearchFile c = copy.Find(f.Id);
                    Assert.AreEqual(f.Progress, c.Progress, 1e-12, f.Code);
                    Assert.AreEqual(f.Open, c.Open, f.Code);
                    Assert.AreEqual(f.Closed, c.Closed, f.Code);
                    Assert.AreEqual(f.ClosedAt, c.ClosedAt, f.Code);
                    Assert.AreEqual(f.Announced, c.Announced, f.Code);
                }

                Assert.AreEqual(0.95, load.Game.Context.Modifiers.Factor(StatKeys.LogisticsFuelUse), 1e-12, "Las medidas se rehacen al cargar.");
                Assert.AreEqual(_research.Journal.Count, copy.Journal.Count);
                Assert.AreEqual(_research.TotalStudied, copy.TotalStudied, 1e-12);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(30 * 60);
                load.Game.Step(30L * 60 * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                Assert.AreEqual(_research.TotalClosed, copy.TotalClosed);
                Assert.AreEqual(_research.Reports.Count, copy.Reports.Count);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void ASaveFromBeforeTheSectionStartsItWithNothingOpenAndNoMeasures()
        {
            Started();
            Material();
            Evidence(Night);
            Speed(100);
            Run(new OpenResearchCommand(Night));
            ToHour();
            Assert.IsTrue(File(Night).Closed);
            _research.RestoreState(new JsonObject(), null);
            Assert.IsFalse(_research.Started);
            Assert.AreEqual(0, _research.Queue.Count);
            Assert.IsFalse(File(Night).Closed);
            Assert.AreEqual(1, _game.Context.Modifiers.Factor(StatKeys.CombatWatch), 1e-12, "Sin expedientes cerrados no hay medidas.");
            Minutes(1);
            Assert.IsTrue(_research.Started);
            Assert.IsTrue(File(Night).Announced, "Las pruebas ya reunidas no dan aviso: el parte de constitución lo dice.");
        }

        // ---------------------------------------------------------------- Presentación

        [Test]
        public void TheResearchTabReadsTheStateAndQueuesOrders()
        {
            Started();
            Material();
            Evidence(Night, Fuel);
            var cc = new CommandCenterModel();
            cc.Tabs.Refresh(null);
            Assert.IsTrue(cc.Tabs.Select(CommandTab.Research));
            Assert.AreEqual("F7", cc.Tabs.Get(CommandTab.Research).Hotkey);
            ulong hash = _game.ComputeStateHash();
            cc.RefreshSlow(_game, null, null);
            Assert.AreEqual(hash, _game.ComputeStateHash(), "La pestaña solo lee.");
            ResearchModel m = cc.Research;
            Assert.IsTrue(m.Visible);
            StringAssert.Contains("2 ANALISTAS", m.OfficeText);
            StringAssert.Contains("SALA DE ANÁLISIS 0/4", m.RateText);
            Assert.AreEqual(4, m.Branches.Count);
            Assert.AreEqual(16, m.Branches.Sum(b => b.Files.Count));
            Assert.AreEqual("SIN EXPEDIENTE EN ESTUDIO", m.StudyTitle);
            Assert.IsTrue(m.Idle);
            ResearchFileRow night = m.Find(Night);
            Assert.IsTrue(night.CanOpen);
            Assert.AreEqual("DISPONIBLE", night.StatusText);
            StringAssert.Contains("PRUEBAS: 60 DE 60", night.EvidenceText);
            StringAssert.Contains("30 H DE ESTUDIO · MATERIAL", night.CostText);
            Assert.AreEqual("VIGILANCIA +6 %", night.Measures);
            ResearchFileRow impact = m.Find(Impact);
            Assert.IsFalse(impact.CanOpen);
            Assert.AreEqual("REQUIERE INF-01", impact.StatusText);
            Assert.AreEqual(1, m.Find(Night).Tier);
            Assert.AreEqual(Night, m.Branches[0].Files[0].Id, "Primer escalón arriba.");

            ResearchModel.Open(_game, night);
            ResearchModel.Open(_game, m.Find(Fuel));
            _game.Step(1);
            cc.RefreshSlow(_game, null, null);
            Assert.AreEqual(2, m.Queue.Count);
            StringAssert.StartsWith("EN ESTUDIO: INF-01", m.StudyTitle);
            Assert.IsFalse(m.Queue[0].CanPrioritize);
            Assert.IsTrue(m.Queue[1].CanPrioritize);
            StringAssert.Contains("100 %", m.Queue[0].CancelLabel);
            StringAssert.StartsWith("EN COLA", m.Find(Fuel).StatusText);
            ResearchModel.Prioritize(_game, m.Queue[1]);
            _game.Step(1);
            cc.RefreshSlow(_game, null, null);
            StringAssert.StartsWith("EN ESTUDIO: TRA-01", m.StudyTitle);
            ResearchModel.Cancel(_game, m.Queue[1]);
            _game.Step(1);
            cc.RefreshSlow(_game, null, null);
            Assert.AreEqual(1, m.Queue.Count);
            Assert.AreEqual(2, m.Journal.Count(j => j.Contains("ABIERTO")));
            StringAssert.Contains("ANULADOS 1", m.Totals);
            Assert.AreEqual(0, m.Measures.Count);
        }

        [Test]
        public void ThePanelKeepsWhatItComposedUntilTheEvidenceChanges()
        {
            Started();
            var model = new ResearchModel();
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            string shape = model.Shape(), office = model.OfficeText, summary = model.SummaryText;
            model.Refresh(_game);
            Assert.AreSame(shape, model.Shape(), "Sin ciclo ni orden de por medio, el panel conserva lo que compuso.");
            Assert.AreSame(office, model.OfficeText);

            // Un contador y un artículo que la sección no lee no la recomponen (el gasóleo quemado sí lo lee: es una
            // prueba de expediente).
            _game.Context.Counters.Add("test.unread", 3);
            EconomyState economy = _game.Context.Services.Get<EconomyState>();
            economy.Base.Add(economy.Catalog.Require(ItemKeys.Brass), 5);
            model.Refresh(_game);
            Assert.AreSame(office, model.OfficeText, "Lo que no se leyó al componer no cuenta.");
            Assert.AreSame(summary, model.SummaryText);

            // Las pruebas de la campaña cambian fuera del minuto: el panel las cuenta.
            string id = _research.Files.First(f => _research.StatusOf(f) == ResearchStatus.Gathering).Id;
            Evidence(id);
            model.Refresh(_game);
            Assert.AreNotEqual(summary, model.SummaryText);

            // El material de Base Central cambia fuera del minuto; abrir el expediente rehace la forma: la cola crece.
            Material();
            model.Refresh(_game);
            Assert.IsTrue(model.Find(id).CanOpen, model.Find(id).OpenDetail);
            Assert.IsNotNull(ResearchModel.Open(_game, model.Find(id)));
            _game.Step(1);
            model.Refresh(_game);
            Assert.AreNotEqual(shape, model.Shape());

            // Sin partida, el panel se oculta y su forma lo dice.
            model.Refresh(null);
            StringAssert.StartsWith("False:", model.Shape());
        }

        [Test]
        public void ThePanelDoesNotRecomposeForEvidenceBeyondWhatAFileAsks()
        {
            Started();
            var model = new ResearchModel();

            // INF-01 no tiene requisitos (su estado mira si alcanzan las pruebas); BAL-03, el del gasóleo quemado, sí.
            foreach (string id in new[] { Night, Power })
            {
                ResearchEvidence e = File(id).Definition.Evidence;
                Assert.AreEqual(1, _research.Files.Count(f => f.Definition.Evidence != null && f.Definition.Evidence.Counter == e.Counter), "Solo " + id + " pide " + e.Counter + ".");
                _game.Context.Counters.Add(e.Counter, e.Amount - 1);
                model.Refresh(_game);
                string text = model.Find(id).EvidenceText;
                _game.Context.Counters.Add(e.Counter, 0.5);
                model.Refresh(_game);
                Assert.AreNotSame(text, model.Find(id).EvidenceText, "Mientras faltan, cuenta cada cambio.");

                // Reunidas, el contador sigue subiendo (los grupos electrógenos queman gasóleo): el panel conserva lo que compuso.
                Evidence(id);
                model.Refresh(_game);
                string shape = model.Shape(), summary = model.SummaryText, status = model.Find(id).StatusText;
                text = model.Find(id).EvidenceText;
                Assert.AreEqual("PRUEBAS: " + ResearchState.Number(e.Amount) + " DE " + ResearchState.Number(e.Amount) + " " + e.Label, text);
                Assert.AreEqual(1, model.Find(id).EvidenceFill);
                _game.Context.Counters.Add(e.Counter, 541.8);
                model.Refresh(_game);
                Assert.AreSame(shape, model.Shape(), "Por encima de lo que pide, el contador no cambia lo que muestra.");
                Assert.AreSame(summary, model.SummaryText);
                Assert.AreSame(status, model.Find(id).StatusText);
                Assert.AreSame(text, model.Find(id).EvidenceText);
                Assert.AreEqual(e.Amount + 541.8, _research.Evidence(File(id)), 1e-9, "El parte de cierre sigue con la cifra entera.");
            }

            Assert.AreEqual("DISPONIBLE", model.Find(Night).StatusText);
        }

        [Test]
        public void TheEvidenceUpToWhatAFileAsksShowsWhatTheWholeCounterShowed()
        {
            Started();
            var model = new ResearchModel();
            ResearchFile[] files = _research.Files.Where(f => f.Definition.Evidence != null).ToArray();
            Assert.Greater(files.Length, 10);
            int compared = 0;
            foreach (ResearchFile f in files)
            {
                ResearchEvidence e = f.Definition.Evidence;
                double a = e.Amount;
                foreach (double v in new[] { 0, 0.04, 0.05, a * 0.5, a - 0.05, a - 0.04, a - 2e-9, a - 1e-9, a - 5e-10, a, a + 1e-12, a + 0.3, a * 3.7 })
                {
                    _game.Context.Counters.Set(e.Counter, v);
                    model.Refresh(_game);
                    foreach (ResearchFile g in files)
                    {
                        ResearchEvidence ge = g.Definition.Evidence;
                        if (ge.Counter != e.Counter) continue;
                        double have = _game.Context.Counters.Get(ge.Counter);
                        ResearchFileRow row = model.Find(g.Id);
                        string where = g.Id + " con " + have.ToString("R");
                        Assert.AreEqual("PRUEBAS: " + ResearchState.Number(Math.Min(have, ge.Amount)) + " DE " + ResearchState.Number(ge.Amount) + " " + ge.Label, row.EvidenceText, where);
                        Assert.AreEqual(BitConverter.DoubleToInt64Bits(Math.Max(0, Math.Min(1, have / Math.Max(1e-9, ge.Amount)))), BitConverter.DoubleToInt64Bits(row.EvidenceFill), where);
                        Assert.AreEqual(have + 1e-9 >= ge.Amount, _research.EvidenceMet(g), where);
                        Assert.AreEqual(BitConverter.DoubleToInt64Bits(Math.Min(have, ge.Amount)), BitConverter.DoubleToInt64Bits(_research.EvidenceUpTo(g)), where);
                        compared++;
                    }
                }

                _game.Context.Counters.Set(e.Counter, 0);
            }

            Assert.Greater(compared, 150);
        }
    }
}
