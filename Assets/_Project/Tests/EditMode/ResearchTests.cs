using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using NUnit.Framework;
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

        // ---------------------------------------------------------------- Textos compuestos (0.0.94)

        private readonly HashSet<string> _seen = new HashSet<string>();

        /// <summary>Avances que, por cien, quedan un pelo por debajo o por encima del entero en coma flotante.</summary>
        private static readonly double[] Shy = { 0.29, 0.57, 0.58, 0.07, 0.14, 0.28, 0.56 };

        private static string OldPct(double fraction) => Math.Floor(fraction * 100 + 1e-9).ToString("0", CultureInfo.InvariantCulture) + " %";

        private static string OldPercent(double factor) => Math.Round(factor * 100).ToString("0", CultureInfo.InvariantCulture) + " %";

        /// <summary>
        /// Compara lo que dice el panel con lo que decían las concatenaciones de la 0.0.94 (el mismo cálculo, con
        /// cadenas) y devuelve cuántos textos comparó; anota en <see cref="_seen"/> los casos por los que pasa.
        /// </summary>
        private int OldAndNow(ResearchModel m, string where)
        {
            ResearchState s = _research;
            int n = 0;
            void Eq(string old, string now, string what)
            {
                Assert.AreEqual(old, now, where + " · " + what);
                n++;
            }

            double rate = s.Rate;
            Assert.IsTrue(m.Visible, where);
            Eq(s.Office.Name + ": " + s.Analysts + (s.Analysts == 1 ? " ANALISTA" : " ANALISTAS") + " · " + ResearchState.Number(rate) + " H DE ESTUDIO POR HORA", m.OfficeText, "oficina");
            _seen.Add(s.Analysts == 1 ? "un analista" : "analistas");
            var sb = new StringBuilder(160);
            sb.Append("POR ANALISTA ").Append(ResearchState.Number(s.Office.HoursPerAnalyst)).Append(" H/H · VELOCIDAD DE ESTUDIO ").Append(OldPercent(s.Speed))
                .Append(" · MORAL DE LA RETAGUARDIA ×").Append(s.Learning.ToString("0.##", CultureInfo.InvariantCulture));
            UpgradeState upgrades = _game.Context.Services.Get<UpgradeState>();
            UpgradeDefinition room;
            Assert.IsTrue(upgrades.Definitions.TryGet(ResearchModel.RoomUpgrade, out room));
            sb.Append(" · ").Append(room.Name).Append(' ').Append(upgrades.GetLevel(ResearchModel.RoomUpgrade)).Append('/').Append(room.MaxLevel);
            sb.Append(" · TOPE ").Append(s.Office.MaxAnalysts).Append(" ANALISTAS");
            Eq(sb.ToString(), m.RateText, "ritmo");
            Eq("CERRADOS " + s.ClosedCount() + " DE " + s.Files.Count + " · EN ESTUDIO " + s.CountOf(ResearchStatus.Studying) + " · EN COLA " + s.CountOf(ResearchStatus.Queued)
                + " · DISPONIBLES " + s.CountOf(ResearchStatus.Available) + " · FALTAN PRUEBAS " + s.CountOf(ResearchStatus.Gathering) + " · BLOQUEADOS " + s.CountOf(ResearchStatus.Locked),
                m.SummaryText, "resumen");
            Assert.AreEqual((double)s.ClosedCount() / s.Files.Count, m.Fill, where);

            ResearchFile study = s.Studying;
            int available = s.CountOf(ResearchStatus.Available);
            Assert.AreEqual(study == null && available > 0, m.Idle, where);
            if (study != null)
            {
                Eq("EN ESTUDIO: " + study.Definition.Code + " " + study.Definition.Name, m.StudyTitle, "estudio");
                Eq(OldPct(study.Fraction) + " · " + ResearchState.Number(study.Progress) + " DE " + ResearchState.Number(study.Definition.Hours) + " H · CIERRE EN "
                    + ResearchState.Hours(s.HoursToClose(study)) + " · " + study.Definition.Measures, m.StudyText, "avance del estudio");
                Assert.AreEqual(study.Fraction, m.StudyFill, where);
                _seen.Add("en estudio");
            }
            else
            {
                Eq("SIN EXPEDIENTE EN ESTUDIO", m.StudyTitle, "estudio");
                Eq(available > 0
                    ? available + (available == 1 ? " EXPEDIENTE DISPONIBLE" : " EXPEDIENTES DISPONIBLES") + ": LA SECCIÓN PIERDE " + ResearchState.Number(rate) + " H DE ESTUDIO CADA HORA."
                    : "NINGÚN EXPEDIENTE DISPONIBLE: SE REÚNEN PRUEBAS EN LA CAMPAÑA.", m.StudyText, "sin estudio");
                Assert.AreEqual(0, m.StudyFill, where);
                _seen.Add(available == 0 ? "ninguno disponible" : available == 1 ? "uno disponible" : "varios disponibles");
            }

            Eq("COLA DE ESTUDIO " + s.Queue.Count + " DE " + s.QueueCapacity, m.QueueText, "cola");
            if (s.Queue.Count > s.QueueCapacity) _seen.Add("cola de más");
            Assert.AreEqual(s.Queue.Count, m.Queue.Count, where);
            for (int i = 0; i < s.Queue.Count; i++)
            {
                ResearchFile f = s.Queue[i];
                ResearchQueueRow r = m.Queue[i];
                string at = "cola " + i;
                Assert.AreEqual(f.Id, r.Id, where);
                Eq(f.Definition.Code + " " + f.Definition.Name, r.Title, at);
                Assert.AreEqual(i == 0, r.Studying, where);
                Assert.AreEqual(i > 0, r.CanPrioritize, where);
                Assert.AreEqual(f.Fraction, r.Fill, where);
                string hours = ResearchState.Hours(s.HoursToClose(f));
                Eq((i == 0 ? "EN ESTUDIO" : "PUESTO " + (i + 1)) + " · " + ResearchState.Number(f.Progress) + " DE " + ResearchState.Number(f.Definition.Hours) + " H · CIERRE EN " + hours, r.Text, at);
                Eq("ANULAR (DEVUELVE " + OldPct(f.Progress > 1e-9 ? s.Office.Refund : 1) + ")", r.CancelLabel, at);
                _seen.Add(hours == "—" ? "sin ritmo" : hours.EndsWith(" DÍAS") ? "días" : "horas");
                _seen.Add(f.Progress > 1e-9 ? "reembolso parcial" : "reembolso entero");
                if (Math.Floor(f.Fraction * 100) != Math.Floor(f.Fraction * 100 + 1e-9)) _seen.Add("porcentaje un pelo por debajo");
                if (i > 0) _seen.Add("puesto");
            }

            Assert.AreEqual(s.Branches.Count, m.Branches.Count, where);
            int files = 0;
            for (int k = 0; k < s.Branches.Count; k++)
            {
                ResearchDefinition d = s.Branches[k];
                ResearchBranchRow b = m.Branches[k];
                int done = s.ClosedCount(d);
                Assert.AreEqual(d.Id, b.Id, where);
                Eq(d.Abbr + " · " + d.Name + " · " + done + " DE " + b.Files.Count + " CERRADOS", b.Text, "rama " + d.Id);
                Assert.AreEqual(b.Files.Count > 0 ? (double)done / b.Files.Count : 0, b.Fill, where);
                files += b.Files.Count;
                foreach (ResearchFileRow row in b.Files) n += OldFile(s, s.Find(row.Id), row, where);
            }

            var measures = new List<string>();
            foreach (ResearchFile f in s.Files)
            {
                if (f.Closed) measures.Add(f.Code + " · " + f.Definition.Measures);
            }

            CollectionAssert.AreEqual(measures, m.Measures, where);
            n += measures.Count;
            if (s.Reports.Count > 0)
            {
                Eq("ÚLTIMO PARTE · " + RearPersonnelState.When(s.Reports[0].Minute), m.ReportTitle, "parte");
                Assert.AreSame(s.Reports[0].Text, m.ReportText, where);
                _seen.Add("parte");
            }
            else
            {
                Eq("ÚLTIMO PARTE", m.ReportTitle, "parte");
                Eq("SIN PARTES TODAVÍA: EL PRIMERO A LAS " + RearPersonnelState.Clock(s.Office.ReportMinute) + ".", m.ReportText, "sin parte");
                _seen.Add("sin parte");
            }

            var journal = new List<string>();
            for (int i = 0; i < s.Journal.Count; i++) journal.Add(RearPersonnelState.When(s.Journal[i].Minute) + " · " + s.Journal[i].Text);
            CollectionAssert.AreEqual(journal, m.Journal, where);
            n += journal.Count;
            Eq("ABIERTOS " + s.TotalOpened + " · CERRADOS " + s.TotalClosed + " · ANULADOS " + s.TotalCancelled + " · " + ResearchState.Number(s.TotalStudied) + " H DE ESTUDIO · "
                + ResearchState.Number(s.IdleHours) + " H SIN EXPEDIENTE", m.Totals, "totales");
            Eq(m.Visible + ":" + m.Branches.Count + ":" + files + ":" + m.Queue.Count + ":" + m.Measures.Count + ":" + m.Journal.Count, m.Shape(), "forma");
            return n;
        }

        private int OldFile(ResearchState s, ResearchFile f, ResearchFileRow row, string where)
        {
            int n = 0;
            string at = where + " · " + f.Code;
            void Eq(string old, string now, string what)
            {
                Assert.AreEqual(old, now, at + " · " + what);
                n++;
            }

            ResearchDefinition d = f.Definition;
            Assert.AreEqual(f.Id, row.Id, at);
            Eq(d.Code, row.Code, "signatura");
            Eq(d.Code + " " + d.Name, row.Title, "título");
            Assert.AreEqual(d.Tier, row.Tier, at);
            Assert.AreEqual(s.StatusOf(f), row.Status, at);
            Assert.AreEqual(f.Fraction, row.Fill, at);
            Eq(d.Measures, row.Measures, "medidas");
            Eq(d.Description, row.Description, "descripción");
            var effects = new StringBuilder();
            for (int i = 0; i < d.Effects.Count; i++) effects.Append(i == 0 ? string.Empty : " · ").Append(StatLabels.DescribeEffect(d.Effects[i]));
            Eq(effects.ToString(), row.Effects, "efectos");
            if (d.Effects.Count > 1) _seen.Add("varios efectos");
            Eq(f.Closed ? d.Findings : string.Empty, row.Findings, "conclusiones");
            Eq(ResearchState.Number(d.Hours) + " H DE ESTUDIO · " + (d.Cost.IsEmpty ? "SIN MATERIAL" : "MATERIAL " + d.Cost.Describe(s.Economy.Catalog)), row.CostText, "coste");
            if (d.Evidence != null)
            {
                double have = s.EvidenceUpTo(f);
                Eq("PRUEBAS: " + ResearchState.Number(Math.Min(have, d.Evidence.Amount)) + " DE " + ResearchState.Number(d.Evidence.Amount) + " " + d.Evidence.Label, row.EvidenceText, "pruebas");
                Assert.AreEqual(Math.Max(0, Math.Min(1, have / Math.Max(1e-9, d.Evidence.Amount))), row.EvidenceFill, at);
            }
            else
            {
                Eq(string.Empty, row.EvidenceText, "pruebas");
                Assert.AreEqual(1, row.EvidenceFill, at);
            }

            string detail;
            ResearchResult can = s.CanOpen(f, out detail);
            Assert.AreEqual(can == ResearchResult.Ok, row.CanOpen, at);
            Eq(row.CanOpen ? string.Empty : detail, row.OpenDetail, "motivo");
            _seen.Add("motivo " + can);
            if (can == ResearchResult.AlreadyOpen) _seen.Add("motivo " + detail);
            string status;
            switch (s.StatusOf(f))
            {
                case ResearchStatus.Closed:
                    status = "CERRADO " + RearPersonnelState.When(f.ClosedAt);
                    break;
                case ResearchStatus.Studying:
                    status = "EN ESTUDIO " + OldPct(f.Fraction) + " · CIERRE EN " + ResearchState.Hours(s.HoursToClose(f));
                    break;
                case ResearchStatus.Queued:
                    status = "EN COLA " + OldPct(f.Fraction) + " · CIERRE EN " + ResearchState.Hours(s.HoursToClose(f));
                    break;
                case ResearchStatus.Available:
                    status = can == ResearchResult.Ok ? "DISPONIBLE" : "DISPONIBLE · " + detail;
                    break;
                case ResearchStatus.Gathering:
                    status = "FALTAN PRUEBAS";
                    break;
                default:
                    status = "REQUIERE " + s.MissingRequirements(f);
                    if (status.Contains(", ")) _seen.Add("varios requisitos");
                    break;
            }

            Eq(status, row.StatusText, "situación");
            _seen.Add("situación " + s.StatusOf(f) + (s.StatusOf(f) == ResearchStatus.Available ? " " + can : string.Empty));
            return n;
        }

        /// <summary>Los textos del panel por secciones (la cabecera, la cola, las ramas, los expedientes, las medidas y el diario).</summary>
        private static List<List<string>> TextsOf(ResearchModel m)
        {
            var head = new List<string> { m.OfficeText, m.RateText, m.SummaryText, m.StudyTitle, m.StudyText, m.QueueText, m.ReportTitle, m.Totals, m.Shape() };
            var queue = new List<string>();
            foreach (ResearchQueueRow q in m.Queue)
            {
                queue.Add(q.Title);
                queue.Add(q.Text);
                queue.Add(q.CancelLabel);
            }

            var branches = new List<string>();
            var files = new List<string>();
            foreach (ResearchBranchRow b in m.Branches)
            {
                branches.Add(b.Text);
                foreach (ResearchFileRow r in b.Files)
                {
                    files.Add(r.Code);
                    files.Add(r.Title);
                    files.Add(r.StatusText);
                    files.Add(r.CostText);
                    files.Add(r.EvidenceText);
                    files.Add(r.Measures);
                    files.Add(r.Effects);
                    files.Add(r.Findings);
                    files.Add(r.Description);
                    files.Add(r.OpenDetail);
                }
            }

            return new List<List<string>> { head, queue, branches, files, m.Measures.ToList(), m.Journal.ToList() };
        }

        /// <summary>
        /// El panel de investigación (0.0.94) dice lo mismo que las concatenaciones de siempre y que un panel recién creado,
        /// conserva la cadena de lo que no cambia, cuenta lo que recompone y no recompone sin ciclo de por medio: antes de
        /// constituirse la sección, con uno y con varios expedientes disponibles, en estudio, en cola, priorizados, sin
        /// ritmo, a días de cerrar, cerrados con sus medidas, anulados, con la cola llena, sin material, con un solo
        /// analista, con el parte diario y en 20 estados restaurados.
        /// </summary>
        [Test]
        public void ThePanelComposesWhatTheOldConcatenationsSaidAndKeepsWhatItSays()
        {
            var model = new ResearchModel();
            int checks = 0, kept = 0, renewed = 0, steps = 0;
            void Step(string where)
            {
                List<List<string>> before = TextsOf(model);
                model.Refresh(_game);
                checks += OldAndNow(model, where);
                List<List<string>> after = TextsOf(model);
                for (int k = 0; k < after.Count; k++)
                {
                    int common = Math.Min(before[k].Count, after[k].Count);
                    for (int i = 0; i < common; i++)
                    {
                        if (before[k][i] != after[k][i])
                        {
                            renewed++;
                            continue;
                        }

                        Assert.AreSame(before[k][i], after[k][i], where + ": lo que dice lo mismo es la misma cadena (sección " + k + ", " + i + ").");
                        kept++;
                    }
                }

                var fresh = new ResearchModel();
                fresh.Refresh(_game);
                List<List<string>> other = TextsOf(fresh);
                for (int k = 0; k < after.Count; k++) CollectionAssert.AreEqual(other[k], after[k], where + ": como un panel recién creado (sección " + k + ").");
                Assert.AreEqual(fresh.ReportText, model.ReportText, where);

                // Sin ciclo de por medio no recompone, y todo sigue siendo lo mismo.
                int composed = model.Compositions;
                model.Refresh(_game);
                Assert.AreEqual(composed, model.Compositions, where + ": sin ciclo no recompone.");
                List<List<string>> again = TextsOf(model);
                for (int k = 0; k < after.Count; k++)
                {
                    for (int i = 0; i < after[k].Count; i++) Assert.AreSame(after[k][i], again[k][i], where);
                }

                steps++;
            }

            Step("antes de constituirse");
            Started();
            Step("constituida");
            Material();
            Evidence(Night);
            Step("un expediente disponible");
            Evidence(Fuel, Triage, Reload);
            Step("varios disponibles");

            // Las pruebas de otro expediente suben sin cambiar su cifra: recompone y lo de la sección parada sigue igual.
            int idle = model.Compositions;
            string idleText = model.StudyText;
            _game.Context.Counters.Add(File(Hordes).Definition.Evidence.Counter, 0.001);
            Step("pruebas que no cambian lo disponible");
            Assert.Greater(model.Compositions, idle);
            Assert.AreSame(idleText, model.StudyText);
            Run(new OpenResearchCommand(Night));
            Step("en estudio");
            Hours(2);
            Step("dos horas de estudio");
            Run(new OpenResearchCommand(Fuel));
            Run(new PrioritizeResearchCommand(Fuel));
            Step("priorizado, el otro en cola con su avance");
            Speed(0);
            Step("sin ritmo");
            Speed(0.05);
            Step("a días de cerrar");
            _game.Context.Modifiers.SetSource("test.rooms", new[] { new StatModifier(StatKeys.ResearchAnalysts, ModifierKind.Add, -1) });
            Step("un analista");
            _game.Context.Modifiers.ClearSource("test.rooms");
            Speed(100);
            ToHour();
            Step("cerrados");
            Speed(1);
            Evidence(Impact, Hordes, Wear, Power);
            Run(new OpenResearchCommand(Triage));
            Run(new OpenResearchCommand(Reload));
            Step("abiertos tras los cierres");
            Hours(1);
            Run(new CancelResearchCommand(Reload));
            Step("anulado");
            foreach (string item in new[] { "res.parts", "res.chemicals", "res.scrap" }) _eco.Base.SetAmount(_eco.Catalog.Require(item), 0);
            Step("sin material");
            Material();
            foreach (ResearchFile f in _research.Files.Where(f => _research.StatusOf(f) == ResearchStatus.Available).ToArray())
            {
                if (_research.Queue.Count < _research.QueueCapacity) Run(new OpenResearchCommand(f.Id));
            }

            Step("cola llena");
            for (int i = 0; i < 30 && _research.Reports.Count < 2; i++) Hours(1);
            Step("parte diario");

            // Estados restaurados: expedientes cerrados, abiertos con y sin avance (también avances que por cien quedan un
            // pelo por debajo del entero: 0,29 × 100 = 28,999…) y anunciados, colas en otro orden,
            // partes y diarios sintéticos, totales con decimales, pruebas a medias, exactas y de sobra, y material o no.
            JsonObject baseline = _research.CaptureState();
            ResearchFile[] all = _research.Files.ToArray();
            for (int k = 0; k < 20; k++)
            {
                JsonObject o = JsonReader.ParseObject(JsonWriter.Write(baseline));
                o.Set("opened", 3 + k).Set("closed", k % 5).Set("cancelled", k % 3).Set("studied", 100 + k * 7.349).Set("idle", k * 0.951);
                var files = new JsonArray();
                var open = new List<string>();
                for (int i = 0; i < all.Length; i++)
                {
                    ResearchFile f = all[i];
                    int pick = (i * 7 + k * 3) % 6;
                    if (pick == 0 || pick == 5)
                    {
                        // Con la cola de más, también quedan abiertos sin avance.
                        if (k % 4 != 1) continue;
                        pick = 3;
                    }

                    double hours = f.Definition.Hours;
                    var e = new JsonObject().Set("id", f.Id).Set("an", pick == 4 || k % 2 == 0);
                    if (pick == 1) e.Set("c", true).Set("p", hours).Set("ca", 60L * (k * 11 + i) + k);
                    else if (pick == 2) e.Set("o", true).Set("p", k % 3 == 2 ? hours * Shy[(k + i) % Shy.Length] : hours * ((k + i) % 9) / 9.37);
                    else if (pick == 3) e.Set("o", true).Set("p", 0.0);
                    files.Add(e);
                    if (pick == 2 || pick == 3) open.Add(f.Id);
                }

                if (k % 2 == 1) open.Reverse();

                // Una partida puede traer más expedientes abiertos que plazas en la cola (un catálogo con menos): se quedan.
                while (k % 4 != 1 && open.Count > _research.QueueCapacity) open.RemoveAt(open.Count - 1);
                var queue = new JsonArray();
                foreach (string id in open) queue.Add(id);
                var keep = new HashSet<string>(open);
                var trimmed = new JsonArray();
                for (int i = 0; i < files.Count; i++)
                {
                    JsonObject e = files[i].AsObject();
                    if (e.GetBool("o", false) && !keep.Contains(e.GetString("id", string.Empty))) continue;
                    trimmed.Add(e);
                }

                o.Set("files", trimmed).Set("queue", queue);
                var reports = new JsonArray();
                for (int i = 0; i < k % 4; i++) reports.Add(new JsonObject().Set("d", k + i).Set("m", 1440L * (k + 1 - i) + 420 + k).Set("r", 2.0).Set("s", 1.5 * i).Set("c", i).Set("x", "PARTE " + k + "." + i));
                o.Set("reports", reports);
                var log = new JsonArray();
                for (int i = 0; i < k % 7; i++) log.Add(new JsonObject().Set("m", 1440L * k + 37 * i).Set("x", "ANOTACIÓN " + i + " DEL ESTADO " + k));
                o.Set("log", log);
                _research.RestoreState(o, null);
                for (int i = 0; i < all.Length; i++)
                {
                    ResearchEvidence ev = all[i].Definition.Evidence;
                    if (ev == null) continue;
                    int q = (i + k) % 5;
                    _game.Context.Counters.Set(ev.Counter, q == 0 ? 0 : q == 1 ? ev.Amount * 0.43 : q == 2 ? ev.Amount - 0.04 : q == 3 ? ev.Amount : ev.Amount * 2.5);
                }

                foreach (string item in new[] { "res.parts", "res.chemicals", "res.scrap" }) _eco.Base.SetAmount(_eco.Catalog.Require(item), k % 3 == 0 ? 0 : 500);
                Speed(k % 5 == 0 ? 0.03 : k % 7 == 3 ? 0 : 1 + k * 0.01);
                Step("estado " + k);
            }

            foreach (string c in new[]
            {
                "un analista", "analistas", "en estudio", "ninguno disponible", "uno disponible", "varios disponibles", "sin ritmo", "días", "horas", "reembolso parcial",
                "reembolso entero", "puesto", "parte", "sin parte", "varios requisitos", "varios efectos", "cola de más", "porcentaje un pelo por debajo",
                "motivo Ok", "motivo Closed", "motivo EN ESTUDIO", "motivo EN COLA", "motivo RequirementMissing", "motivo EvidenceMissing", "motivo QueueFull",
                "motivo InsufficientResources", "situación Closed", "situación Studying", "situación Queued", "situación Available Ok", "situación Available QueueFull",
                "situación Available InsufficientResources", "situación Gathering", "situación Locked",
            })
            {
                Assert.IsTrue(_seen.Contains(c), "Sin pasar por «" + c + "»: " + string.Join(", ", _seen.OrderBy(x => x)));
            }

            Assert.Greater(checks, 5000);
            Assert.Greater(kept, renewed);
            Assert.Greater(renewed, 200);
            Assert.AreEqual(37, steps);
            Assert.GreaterOrEqual(model.Compositions, steps - 2, "Cada paso recompone, salvo los que no cambian nada de lo que lee.");
        }

        /// <summary>
        /// El ritmo del panel de investigación (0.0.94) dice lo mismo que siempre con una moral de la retaguardia que enseña
        /// con dos decimales (catálogo de prueba), con salas de análisis y con una velocidad de estudio con decimales, que
        /// el texto redondea al entero; y un expediente sin material lo dice en su coste.
        /// </summary>
        [Test]
        public void TheRateAndAFileWithoutMaterialSayWhatTheyAlwaysSaid()
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Morale));
            Entry(doc.GetArray("entries"), "mor.high").Set("learning", 1.15);
            src.Set(CatalogDocuments.Morale, JsonWriter.Write(doc));
            JsonObject research = JsonReader.ParseObject(src.Get(CatalogDocuments.Research));
            Entry(research.GetArray("entries"), Night).Remove("cost");
            src.Set(CatalogDocuments.Research, JsonWriter.Write(research));
            _game.Dispose();
            _game = GameComposition.CreateGame(TestGames.Config(), null, GameCatalog.Load(src));
            _game.Start();
            _research = _game.Context.Services.Get<ResearchState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _tps = _game.Config.TicksPerSecond;
            TestGames.NoUpkeep(_game);
            Started();
            var model = new ResearchModel();
            model.Refresh(_game);
            OldAndNow(model, "de partida");
            Assert.AreEqual("30 H DE ESTUDIO · SIN MATERIAL", model.Find(Night).CostText);
            ((IRearMorale)_game.Context.Services.Get<RearPersonnelState>()).SetMorale(MoraleLevel.High);
            Assert.AreEqual(1.15, _research.Learning, 1e-12);
            model.Refresh(_game);
            OldAndNow(model, "moral alta");
            StringAssert.Contains("MORAL DE LA RETAGUARDIA ×1.15", model.RateText);
            _game.Context.Services.Get<UpgradeState>().SetLevel(ResearchModel.RoomUpgrade, 2, _game.Context.Modifiers);
            model.Refresh(_game);
            OldAndNow(model, "dos salas");
            StringAssert.Contains("SALA DE ANÁLISIS 2/", model.RateText);
            Speed(1.237);
            model.Refresh(_game);
            OldAndNow(model, "velocidad con decimales");
            StringAssert.Contains("VELOCIDAD DE ESTUDIO 124 %", model.RateText);
            Speed(0.996);
            model.Refresh(_game);
            OldAndNow(model, "velocidad un pelo por debajo del entero");
            StringAssert.Contains("VELOCIDAD DE ESTUDIO 100 %", model.RateText);

            // En el medio justo, el texto redondea al par (12,5 → 12), no lejos del cero.
            Speed(0.125);
            model.Refresh(_game);
            OldAndNow(model, "velocidad en el medio justo");
            StringAssert.Contains("VELOCIDAD DE ESTUDIO 12 %", model.RateText);
        }

        /// <summary>
        /// Las versiones compuestas de <see cref="ResearchState.Number"/>, <see cref="ResearchState.Hours"/>, los
        /// requisitos sin cerrar y el motivo por el que no se abre un expediente dicen lo mismo que con cadena, también
        /// detrás de otro texto (0.0.94). El título del expediente es siempre la misma cadena.
        /// </summary>
        [Test]
        public void TheComposedResearchTextsSayWhatTheStringsSay()
        {
            var into = new TextComposer(16);
            foreach (double v in new[] { 0, -0.04, 0.04, 0.05, 0.06, 0.95, 0.96, 1, 1.04, 1.05, 1.15, 2.25, 9.95, 9.96, 47.94, 47.95, 48, 112.349, 1e6 + 0.5, -3.5, -12.96 })
            {
                Assert.AreEqual(">" + ResearchState.Number(v), ResearchState.AddNumber(into.Begin().Add('>'), v).ToString(), v.ToString("R"));
                Assert.AreEqual(">" + ResearchState.Hours(v), ResearchState.AddHours(into.Begin().Add('>'), v).ToString(), v.ToString("R"));
                Assert.AreEqual(">" + ResearchState.Hours(v * 24), ResearchState.AddHours(into.Begin().Add('>'), v * 24).ToString(), v.ToString("R"));
            }

            Started();
            foreach (ResearchFile f in _research.Files) Assert.AreSame(f.Title, f.Title, f.Code);
            Assert.AreEqual("INF-04 " + File("rsc.inf.containment").Definition.Name, File("rsc.inf.containment").Title);
            var results = new HashSet<ResearchResult>();
            int compared = 0;
            void All(string where)
            {
                foreach (ResearchFile f in _research.Files)
                {
                    string detail;
                    ResearchResult r = _research.CanOpen(f, out detail);
                    Assert.AreEqual(r, _research.CanOpen(f, into.Begin().Add('>')), where + " · " + f.Code);
                    Assert.AreEqual(">" + detail, into.ToString(), where + " · " + f.Code);
                    Assert.AreEqual(">" + _research.MissingRequirements(f), _research.AddMissingRequirements(into.Begin().Add('>'), f).ToString(), where + " · " + f.Code);
                    results.Add(r);
                    compared++;
                }
            }

            All("sin pruebas");
            Material();
            Evidence(Night, Fuel, Triage, Reload, Impact, Hordes);
            All("con pruebas");
            Run(new OpenResearchCommand(Night));
            Run(new OpenResearchCommand(Fuel));
            All("abiertos");
            Speed(100);
            ToHour();
            Speed(1);
            Run(new OpenResearchCommand(Triage));
            Run(new OpenResearchCommand(Reload));
            All("cerrados");
            foreach (string item in new[] { "res.parts", "res.chemicals", "res.scrap" }) _eco.Base.SetAmount(_eco.Catalog.Require(item), 0);
            All("sin material");
            Material();
            Evidence(_research.Files.Select(f => f.Id).ToArray());
            foreach (ResearchFile f in _research.Files.Where(f => _research.StatusOf(f) == ResearchStatus.Available).ToArray()) Run(new OpenResearchCommand(f.Id));
            Assert.AreEqual(_research.QueueCapacity, _research.Queue.Count);
            All("cola llena");

            // Una partida con más expedientes abiertos que plazas en la cola (de un catálogo con más): la negativa dice
            // cuántos hay abiertos, no cuántas plazas tiene.
            ResearchFile spare = _research.Files.First(f => f.Definition.Requires.Count == 0);
            JsonObject state = _research.CaptureState();
            var files = new JsonArray();
            var queue = new JsonArray();
            foreach (ResearchFile f in _research.Files.Where(f => f != spare).Take(_research.QueueCapacity + 2))
            {
                files.Add(new JsonObject().Set("id", f.Id).Set("o", true).Set("p", 0.0));
                queue.Add(f.Id);
            }

            _research.RestoreState(state.Set("files", files).Set("queue", queue), null);
            Assert.AreEqual(_research.QueueCapacity + 2, _research.Queue.Count);
            string full;
            Assert.AreEqual(ResearchResult.QueueFull, _research.CanOpen(spare, out full));
            Assert.AreEqual("COLA COMPLETA (" + (_research.QueueCapacity + 2) + " EXPEDIENTES)", full);
            All("cola de más");
            CollectionAssert.IsSubsetOf(
                new[] { ResearchResult.Ok, ResearchResult.Closed, ResearchResult.AlreadyOpen, ResearchResult.RequirementMissing, ResearchResult.EvidenceMissing, ResearchResult.QueueFull, ResearchResult.InsufficientResources },
                results.ToArray());
            Assert.AreEqual(ResearchResult.Unknown, _research.CanOpen(null, into.Begin().Add('>')));
            Assert.AreEqual(">", into.ToString(), "Sin expediente no escribe nada.");
            Assert.Throws<ArgumentNullException>(() => _research.CanOpen(File(Night), (TextComposer)null));
            Assert.Greater(compared, 90);
        }

        /// <summary>
        /// El panel de investigación (0.0.94) no asigna memoria al recomponer si no cambia nada de lo que dice: con pruebas
        /// que suben sin cambiar su cifra y minuto a minuto, con expedientes en estudio y en cola.
        /// </summary>
        [Test]
        public void TheResearchPanelAllocatesOnlyWhenWhatItSaysChanges()
        {
            Started();
            Material();
            Evidence(Night, Fuel);
            Run(new OpenResearchCommand(Night));
            Run(new OpenResearchCommand(Fuel));
            ResearchEvidence e = File(Impact).Definition.Evidence;
            _game.Context.Counters.Set(e.Counter, e.Amount * 0.5);
            var model = new ResearchModel();
            for (int i = 0; i < 5; i++)
            {
                Minutes(1);
                model.Refresh(_game);
            }

            int quiet = 0, changed = 0;
            for (int i = 0; i < 300; i++)
            {
                List<List<string>> before = TextsOf(model);
                string report = model.ReportText;
                int composed = model.Compositions;
                if (i % 3 == 0) Minutes(1);
                else _game.Context.Counters.Add(e.Counter, 0.001);
                long start = GC.GetAllocatedBytesForCurrentThread();
                model.Refresh(_game);
                long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
                if (model.Compositions == composed) continue;
                List<List<string>> after = TextsOf(model);
                bool same = ReferenceEquals(report, model.ReportText);
                for (int k = 0; k < after.Count && same; k++)
                {
                    same = before[k].Count == after[k].Count;
                    for (int j = 0; same && j < after[k].Count; j++) same = ReferenceEquals(before[k][j], after[k][j]);
                }

                if (!same)
                {
                    changed++;
                    continue;
                }

                Assert.AreEqual(0, bytes, "Paso " + i + ": recompone sin que cambie lo que dice y no asigna.");
                quiet++;
            }

            Assert.Greater(quiet, 150);
            Assert.Greater(changed, 0);
        }
    }
}
