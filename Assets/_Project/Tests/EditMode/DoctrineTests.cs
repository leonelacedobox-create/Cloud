using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Presentation;
using Retaguardia.Progression.Doctrine;
using Retaguardia.Progression.Prestige;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>
    /// Expedientes de doctrina (0.0.61): catálogo y validador; constitución de la oficina tras dos jornadas; pruebas de
    /// la campaña, requisitos y redacción de un expediente a la vez; codificación a la hora en punto con normas en vigor
    /// y expedientes de doctrina al archivo; suspensión y reanudación con avance; legado del repliegue (lo codificado
    /// pasa a la campaña nueva, el avance se pierde); parte diario; guardado y partidas anteriores; pestaña DOCTRINA.
    /// </summary>
    public sealed class DoctrineTests
    {
        private GameManager _game;
        private DoctrineState _doctrine;
        private EconomyState _eco;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            Bind(_game);
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private void Bind(GameManager game)
        {
            _doctrine = game.Context.Services.Get<DoctrineState>();
            _eco = game.Context.Services.Get<EconomyState>();
            _tps = game.Config.TicksPerSecond;
            TestGames.NoUpkeep(game);
        }

        // ---------------------------------------------------------------- Utilidades

        private void Minutes(long minutes) => _game.Step(minutes * _tps);

        private void Hours(int hours)
        {
            ToHour();
            for (int i = 1; i < hours; i++) Minutes(60);
        }

        private void ToHour()
        {
            for (int i = 0; i < 62; i++)
            {
                Minutes(1);
                if (_doctrine.Now % 60 == 0) return;
            }

            Assert.Fail("Sin hora en punto.");
        }

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private void Count(string key, double amount) => _game.Context.Counters.Add(key, amount);

        /// <summary>Dos jornadas cerradas: la oficina se constituye.</summary>
        private void OpenOffice()
        {
            Count("cal.days", 2);
            Minutes(2);
            Assert.IsTrue(_doctrine.Open, "La autorización abre la oficina.");
            Assert.IsTrue(_doctrine.Constituted);
        }

        /// <summary>Pruebas de DOC-FRE-1: tres noches resistidas.</summary>
        private void Nights() => Count("cal.nights", 3);

        private DoctrineDocument Doc(string id) => _doctrine.Find(id);

        private double Dossiers(GameManager game)
        {
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            return eco.Base.Get(eco.Catalog.Require("res.dossiers"));
        }

        private static int CountLog(GameManager game, string fragment)
        {
            int n = 0;
            for (int i = 0; i < game.Log.Count; i++)
            {
                string m = game.Log[i].Message;
                if (m != null && m.Contains(fragment)) n++;
            }

            return n;
        }

        /// <summary>Codifica DOC-FRE-1 en 12 h de campaña (24 h de redacción a 2 h/h).</summary>
        private void CodifyNight()
        {
            Nights();
            Assert.AreEqual(DoctrineResult.Ok, Run(new DraftDoctrineCommand("doc.fre.night")).Result);
            Hours(12);
            Assert.IsTrue(Doc("doc.fre.night").Codified);
        }

        /// <summary>Solicitud y repliegue: 6 jornadas y 45 000 cartuchos dan 6 expedientes de valoración.</summary>
        private GameManager Regroup() => Regroup(out _);

        private GameManager Regroup(out int earned)
        {
            Count(PrestigeState.DaysCounter, 6);
            Count("prod.rounds", 45000);
            earned = _game.Context.Services.Get<PrestigeState>().Earned;
            Assert.AreEqual(RegroupResult.Ok, Run(new RequestRegroupCommand()).Result);
            RegroupOutcome outcome = RegroupService.Execute(_game, cfg => GameComposition.CreateGame(cfg));
            Assert.IsTrue(outcome.Executed, outcome.Detail);
            return outcome.Game;
        }

        private static string Rejects(Action<JsonArray> change)
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Doctrine));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.Doctrine, JsonWriter.Write(doc));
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
        public void TheCatalogDefinesTheOfficeTheBranchesAndTheDocuments()
        {
            GameCatalog catalog = _game.Context.Services.Get<GameCatalog>();
            Assert.IsTrue(catalog.HasDoctrine);
            DoctrineDefinition office = catalog.DoctrineOffice;
            Assert.AreEqual("OFICINA DE DOCTRINA", office.Name);
            Assert.AreEqual(2, office.Officers);
            Assert.AreEqual(6, office.MaxOfficers);
            Assert.AreEqual("res.dossiers", office.Item);
            Assert.AreEqual(4, catalog.DoctrineBranches.Count);
            Assert.AreEqual(12, catalog.DoctrineDocuments.Count);
            Assert.AreEqual(new[] { "IND", "LOG", "FRE", "RET" }, catalog.DoctrineBranches.Select(b => b.Abbr).ToArray());
            foreach (DoctrineDefinition b in catalog.DoctrineBranches)
            {
                DoctrineDefinition[] docs = catalog.DoctrineDocuments.Where(d => d.Branch == b.Id).OrderBy(d => d.Tier).ToArray();
                Assert.AreEqual(new[] { 1, 2, 3 }, docs.Select(d => d.Tier).ToArray(), b.Abbr);
                Assert.AreEqual(new[] { 24.0, 48.0, 96.0 }, docs.Select(d => d.Hours).ToArray(), b.Abbr);
                Assert.AreEqual(10, docs.Sum(d => d.Reward), 1e-12, b.Abbr);
                Assert.IsNotNull(docs[0].Evidence);
            }

            Assert.IsTrue(_game.Context.Services.Get<UnlockState>().Definitions.Contains(DoctrineState.UnlockId));
            Assert.AreEqual(12, _doctrine.Documents.Count);
            Assert.AreEqual(2, _doctrine.Rate, 1e-12);
            Assert.IsFalse(_doctrine.Open, "Sin jornadas cerradas la oficina no está constituida.");
        }

        [Test]
        public void TheValidatorRejectsBrokenDoctrineDocuments()
        {
            StringAssert.Contains("oficina de doctrina repetida", Rejects(e =>
            {
                JsonObject copy = JsonReader.ParseObject(JsonWriter.Write(Entry(e, "doc.office")));
                copy.Set("id", "doc.office.b");
                e.Add(copy);
            }));
            StringAssert.Contains("no se conserva en el repliegue", Rejects(e => Entry(e, "doc.office").Set("item", "res.scrap")));
            StringAssert.Contains("artículo desconocido", Rejects(e => Entry(e, "doc.office").Set("item", "res.nada")));
            StringAssert.Contains("al menos un oficial", Rejects(e => Entry(e, "doc.office").Set("officers", 0)));
            StringAssert.Contains("rama desconocida", Rejects(e => Entry(e, "doc.ind.press").Set("branch", "doc.branch.nada")));
            StringAssert.Contains("el primer escalón no tiene requisitos", Rejects(e => Entry(e, "doc.ind.press").Set("requires", new JsonArray().Add("doc.log.march"))));
            StringAssert.Contains("necesita requisitos", Rejects(e => Entry(e, "doc.ind.lines").Set("requires", new JsonArray())));
            StringAssert.Contains("es de otra rama", Rejects(e => Entry(e, "doc.ind.lines").Set("requires", new JsonArray().Add("doc.log.march"))));
            StringAssert.Contains("signatura repetida", Rejects(e => Entry(e, "doc.ind.lines").Set("code", "DOC-IND-1")));
            StringAssert.Contains("horas de redacción", Rejects(e => Entry(e, "doc.fre.night").Set("hours", 0)));
            StringAssert.Contains("pruebas de la campaña", Rejects(e => Entry(e, "doc.fre.night").Remove("evidence")));
        }

        // ---------------------------------------------------------------- Oficina

        [Test]
        public void TheOfficeOpensAfterTwoDaysAndAnnouncesTheEvidence()
        {
            Nights();
            Minutes(2);
            Assert.IsTrue(_doctrine.Started);
            Assert.IsFalse(_doctrine.Open);
            DraftDoctrineCommand denied = Run(new DraftDoctrineCommand("doc.fre.night"));
            Assert.AreEqual(DoctrineResult.OfficeClosed, denied.Result);
            StringAssert.Contains("SIN CONSTITUIR", denied.Detail);

            OpenOffice();
            LogEntry granted = _game.Log.FindLatestContaining("AUTORIZACIÓN CONCEDIDA: OFICINA DE DOCTRINA");
            Assert.IsTrue(granted.IsValid);
            LogEntry constituted = _game.Log.FindLatestContaining("OFICINA DE DOCTRINA CONSTITUIDA");
            Assert.IsTrue(constituted.IsValid);
            StringAssert.Contains("2 OFICIALES, 2 H DE REDACCIÓN POR HORA. 0 DE 12 EXPEDIENTES CODIFICADOS. CON PRUEBAS REUNIDAS: DOC-FRE-1.", constituted.Message);
            Assert.IsTrue(Doc("doc.fre.night").Announced, "Lo que ya tiene pruebas al constituirse no se vuelve a anunciar.");

            Count("prog.research.closed", 3);
            ToHour();
            LogEntry ready = _game.Log.FindLatestContaining("PRUEBAS REUNIDAS PARA EL EXPEDIENTE DOC-RET-1");
            Assert.IsTrue(ready.IsValid);
            StringAssert.Contains("3 EXPEDIENTES DE INVESTIGACIÓN CERRADOS EN LA CAMPAÑA. 24 H DE REDACCIÓN (12 H CON LA OFICINA). NORMAS: ESTUDIO +5 %.", ready.Message);
            Minutes(60);
            Assert.AreEqual(1, CountLog(_game, "PRUEBAS REUNIDAS PARA EL EXPEDIENTE DOC-RET-1"), "Un solo aviso por campaña.");
            Assert.AreEqual(1, CountLog(_game, "OFICINA DE DOCTRINA CONSTITUIDA"));
        }

        [Test]
        public void DraftingNeedsRequirementsAndEvidenceAndCodifiesOnTheHour()
        {
            OpenOffice();
            Assert.AreEqual(DoctrineResult.RequirementMissing, Run(new DraftDoctrineCommand("doc.fre.contain")).Result);
            DraftDoctrineCommand missing = Run(new DraftDoctrineCommand("doc.fre.night"));
            Assert.AreEqual(DoctrineResult.EvidenceMissing, missing.Result);
            StringAssert.Contains("FALTAN PRUEBAS: 0 DE 3 NOCHES RESISTIDAS EN LA CAMPAÑA", missing.Detail);
            Assert.AreEqual(DoctrineResult.Unknown, Run(new DraftDoctrineCommand("doc.nada")).Result);
            Assert.AreEqual(DoctrineResult.NotDrafting, Run(new SuspendDoctrineCommand()).Result);

            Nights();
            double before = Dossiers(_game);
            DraftDoctrineCommand ok = Run(new DraftDoctrineCommand("doc.fre.night"));
            Assert.AreEqual(DoctrineResult.Ok, ok.Result);
            Assert.AreSame(Doc("doc.fre.night"), _doctrine.Drafting);
            StringAssert.Contains("REDACCIÓN DEL EXPEDIENTE DOC-FRE-1 INSTRUCCIÓN DE DEFENSA NOCTURNA INICIADA: CODIFICACIÓN EN 12 H", _game.Log.FindLatestContaining("REDACCIÓN DEL EXPEDIENTE").Message);
            Assert.AreEqual(DoctrineResult.Unchanged, Run(new DraftDoctrineCommand("doc.fre.night")).Result);

            Hours(11);
            Assert.IsFalse(Doc("doc.fre.night").Codified);
            Assert.AreEqual(22, Doc("doc.fre.night").Progress, 1e-9);
            Assert.AreEqual(1, _game.Context.Modifiers.Factor(StatKeys.CombatWatch), 1e-12);
            Minutes(60);
            DoctrineDocument d = Doc("doc.fre.night");
            Assert.IsTrue(d.Codified);
            Assert.AreEqual(1, d.CodifiedCampaign);
            Assert.IsFalse(d.Inherited);
            Assert.IsNull(_doctrine.Drafting);
            Assert.AreEqual(DoctrineStatus.Codified, _doctrine.StatusOf(d));
            Assert.AreEqual(1.04, _game.Context.Modifiers.Factor(StatKeys.CombatWatch), 1e-12, "Las normas rigen al codificar.");
            Assert.AreEqual(before + 2, Dossiers(_game), 1e-12, "La redacción ingresa sus expedientes en el archivo.");
            Assert.AreEqual(2, _doctrine.CampaignReward, 1e-12);
            Assert.AreEqual(24, _doctrine.CampaignHours, 1e-9);
            Assert.AreEqual(1, _game.Context.Counters.Get(DoctrineSystem.CodifiedCounter));
            Assert.AreEqual(24, _game.Context.Counters.Get(DoctrineSystem.HoursCounter), 1e-9);
            LogEntry done = _game.Log.FindLatestContaining("EXPEDIENTE DE DOCTRINA DOC-FRE-1");
            Assert.AreEqual(Precedence.Priority, done.Precedence);
            StringAssert.Contains("CODIFICADO. CENTINELAS DOBLES DESDE EL OCASO", done.Message);
            StringAssert.Contains("EN VIGOR EN TODAS LAS CAMPAÑAS: VIGILANCIA +4 %. INGRESAN 2 EXPEDIENTES DE DOCTRINA EN EL ARCHIVO. 1 DE 12 CODIFICADOS", done.Message);
            Assert.AreEqual(DoctrineResult.Codified, Run(new DraftDoctrineCommand("doc.fre.night")).Result);
            Assert.AreEqual(DoctrineStatus.Gathering, _doctrine.StatusOf(Doc("doc.fre.contain")), "El segundo escalón ya solo espera sus pruebas.");
            Minutes(1);
            Assert.AreEqual(2, _game.Context.Services.Get<PrestigeState>().Applied, "El Alto Mando cuenta los expedientes nuevos del archivo.");
        }

        [Test]
        public void SwitchingSuspendsWithProgressAndASuspendedDocumentResumesWithoutEvidence()
        {
            OpenOffice();
            Nights();
            Count("prog.research.closed", 3);
            Assert.AreEqual(DoctrineResult.Ok, Run(new DraftDoctrineCommand("doc.fre.night")).Result);
            Hours(3);
            Assert.AreEqual(6, Doc("doc.fre.night").Progress, 1e-9);
            DraftDoctrineCommand swap = Run(new DraftDoctrineCommand("doc.ret.method"));
            Assert.AreEqual(DoctrineResult.Ok, swap.Result);
            StringAssert.Contains("SUSPENDIDA LA REDACCIÓN DE DOC-FRE-1 AL 25 %", _game.Log.FindLatestContaining("REDACCIÓN DEL EXPEDIENTE DOC-RET-1").Message);
            Assert.AreEqual(DoctrineStatus.Suspended, _doctrine.StatusOf(Doc("doc.fre.night")));
            Hours(2);
            Assert.AreEqual(6, Doc("doc.fre.night").Progress, 1e-9, "El suspendido no avanza.");
            Assert.AreEqual(4, Doc("doc.ret.method").Progress, 1e-9);

            Assert.AreEqual(DoctrineResult.Ok, Run(new SuspendDoctrineCommand()).Result);
            StringAssert.Contains("SUSPENDIDA AL 16 %", _game.Log.FindLatestContaining("SUSPENDIDA AL").Message);
            Assert.IsNull(_doctrine.Drafting);
            double idle = _doctrine.IdleHours;
            Hours(1);
            Assert.AreEqual(idle + 2, _doctrine.IdleHours, 1e-9, "Con la mesa libre la oficina pierde sus horas.");

            Count("cal.nights", -3);
            Assert.IsFalse(_doctrine.EvidenceMet(Doc("doc.fre.night")));
            DraftDoctrineCommand resume = Run(new DraftDoctrineCommand("doc.fre.night"));
            Assert.AreEqual(DoctrineResult.Ok, resume.Result, "Un expediente empezado no vuelve a pedir pruebas.");
            StringAssert.Contains("REANUDADA AL 25 %: CODIFICACIÓN EN 9 H", _game.Log.FindLatestContaining("REDACCIÓN DEL EXPEDIENTE DOC-FRE-1").Message);
        }

        [Test]
        public void TheDailyReportGoesOutAtTheOfficeHour()
        {
            OpenOffice();
            Nights();
            long minute = _doctrine.Office.ReportMinute;
            Minutes(minute - _doctrine.Now + 1);
            LogEntry idle = _game.Log.FindLatestContaining("PARTE DE LA OFICINA DE DOCTRINA");
            Assert.IsTrue(idle.IsValid);
            Assert.AreEqual(Precedence.Priority, idle.Precedence, "Con pruebas reunidas y la mesa libre el parte sube de precedencia.");
            StringAssert.Contains("D+0 07:20: 2 OFICIALES, 2 H DE REDACCIÓN POR HORA. 0 H EN 24 H. MESA DE REDACCIÓN LIBRE. CODIFICADOS 0 DE 12 (0 EN ESTA CAMPAÑA) · CON PRUEBAS 1", idle.Message);
            Assert.AreEqual(1, _doctrine.Reports.Count);

            Assert.AreEqual(DoctrineResult.Ok, Run(new DraftDoctrineCommand("doc.fre.night")).Result);
            Minutes(1440);
            LogEntry busy = _game.Log.FindLatestContaining("PARTE DE LA OFICINA DE DOCTRINA D+1");
            Assert.IsTrue(busy.IsValid);
            Assert.AreEqual(Precedence.Routine, busy.Precedence);
            StringAssert.Contains("24 H EN 24 H, 1 EXPEDIENTE CODIFICADO. MESA DE REDACCIÓN LIBRE. CODIFICADOS 1 DE 12 (1 EN ESTA CAMPAÑA)", busy.Message);
            Assert.AreEqual(2, _doctrine.Reports.Count);
        }

        // ---------------------------------------------------------------- Legado

        [Test]
        public void CodifiedDoctrinePassesTheRegroupAndTheDraftingIsLost()
        {
            OpenOffice();
            CodifyNight();
            Count("prog.research.closed", 3);
            Assert.AreEqual(DoctrineResult.Ok, Run(new DraftDoctrineCommand("doc.ret.method")).Result);
            Hours(2);
            Assert.AreEqual(4, Doc("doc.ret.method").Progress, 1e-9);
            int earned;
            GameManager next = Regroup(out earned);
            try
            {
                DoctrineState fresh = next.Context.Services.Get<DoctrineState>();
                Assert.IsTrue(fresh.Find("doc.fre.night").Codified);
                Assert.IsTrue(fresh.Find("doc.fre.night").Inherited);
                Assert.AreEqual(1, fresh.Find("doc.fre.night").CodifiedCampaign);
                Assert.AreEqual(1, fresh.InheritedCount);
                Assert.AreEqual(0, fresh.Find("doc.ret.method").Progress, "El avance de redacción es de la campaña.");
                Assert.IsNull(fresh.Drafting);
                Assert.AreEqual(28, fresh.PastHours, 1e-9);
                Assert.AreEqual(2, fresh.PastReward, 1e-9);
                Assert.AreEqual(0, fresh.CampaignHours);
                Assert.AreEqual(1.04, next.Context.Modifiers.Factor(StatKeys.CombatWatch), 1e-12, "Las normas rigen desde el primer minuto.");
                Assert.AreEqual(2 + earned, Dossiers(next), 1e-9, "Los 2 de la redacción más los de la valoración.");
                Assert.AreEqual(0, next.Context.Counters.Get("cal.nights"), "Las pruebas se vuelven a reunir.");

                next.Step(next.Config.TicksPerSecond);
                Assert.IsTrue(fresh.Started);
                Assert.IsTrue(fresh.Open, "Con doctrina codificada la oficina se constituye desde el primer minuto.");
                LogEntry start = next.Log.FindLatestContaining("DOCTRINA CODIFICADA EN VIGOR DESDE EL PRIMER MINUTO DE LA CAMPAÑA 2");
                Assert.IsTrue(start.IsValid);
                StringAssert.Contains("1 DE 12 EXPEDIENTES. VIGILANCIA +4 %.", start.Message);
                next.Step(next.Config.TicksPerSecond);
                Assert.IsTrue(fresh.Constituted);
                var tabs = new TabsModel();
                tabs.Refresh(next.Context.Services.Get<UnlockState>());
                Assert.IsTrue(tabs.Get(CommandTab.Doctrine).Available);
            }
            finally
            {
                next.Dispose();
            }
        }

        [Test]
        public void ChainedRegroupsKeepEachDocumentWithItsCampaign()
        {
            OpenOffice();
            CodifyNight();
            GameManager second = Regroup();
            _game.Dispose();
            _game = second;
            Bind(_game);
            Minutes(2);
            Assert.IsTrue(_doctrine.Open);
            Count("prog.research.closed", 3);
            Assert.AreEqual(DoctrineResult.Ok, Run(new DraftDoctrineCommand("doc.ret.method")).Result);
            Hours(12);
            Assert.IsTrue(Doc("doc.ret.method").Codified);
            Assert.AreEqual(2, Doc("doc.ret.method").CodifiedCampaign);
            GameManager third = Regroup();
            try
            {
                DoctrineState s = third.Context.Services.Get<DoctrineState>();
                Assert.AreEqual(2, s.InheritedCount);
                Assert.AreEqual(1, s.Find("doc.fre.night").CodifiedCampaign);
                Assert.AreEqual(2, s.Find("doc.ret.method").CodifiedCampaign);
                Assert.AreEqual(48, s.PastHours, 1e-9);
                Assert.AreEqual(4, s.TotalReward, 1e-9);
                Assert.AreEqual(1 + 0.02 * third.Context.Services.Get<PrestigeState>().Counted + 0.05, third.Context.Modifiers.Factor(StatKeys.ResearchSpeed), 1e-9,
                    "ESTUDIO +5 % de la doctrina se suma a la bonificación del archivo.");
                Assert.AreEqual(DoctrineStatus.Gathering, s.StatusOf(s.Find("doc.ret.rest")), "El segundo escalón se abre con lo heredado.");
            }
            finally
            {
                third.Dispose();
            }
        }

        [Test]
        public void TheLegacyIgnoresUnknownDocumentsAndCarriesTheTotals()
        {
            OpenOffice();
            CodifyNight();
            JsonObject legacy = _doctrine.CaptureLegacy();
            Assert.AreEqual(1, legacy.GetArray("codified").Count);
            Assert.AreEqual(24, legacy.GetDouble("hours", 0), 1e-9);
            Assert.AreEqual(2, legacy.GetDouble("reward", 0), 1e-9);

            using (GameManager other = GameComposition.CreateGame(TestGames.Config()))
            {
                other.Start();
                DoctrineState s = other.Context.Services.Get<DoctrineState>();
                legacy.GetArray("codified").Add(new JsonObject().Set("id", "doc.retirado").Set("cc", 1).Set("ca", 10));
                s.ApplyLegacy(legacy);
                Assert.AreEqual(1, s.InheritedCount, "Lo retirado del catálogo se omite.");
                Assert.AreEqual(1.04, other.Context.Modifiers.Factor(StatKeys.CombatWatch), 1e-12);
                s.ApplyLegacy(null);
                Assert.AreEqual(1, s.CodifiedCount());
            }
        }

        // ---------------------------------------------------------------- Guardado

        [Test]
        public void SaveAndLoadKeepTheDraftingAndTheCodifiedDoctrine()
        {
            OpenOffice();
            CodifyNight();
            Count("prog.research.closed", 3);
            Assert.AreEqual(DoctrineResult.Ok, Run(new DraftDoctrineCommand("doc.ret.method")).Result);
            Hours(3);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                TestGames.NoUpkeep(load.Game);
                DoctrineState copy = load.Game.Context.Services.Get<DoctrineState>();
                Assert.IsTrue(copy.Find("doc.fre.night").Codified);
                Assert.AreEqual("doc.ret.method", copy.Drafting.Id);
                Assert.AreEqual(6, copy.Drafting.Progress, 1e-9);
                Assert.AreEqual(_doctrine.CampaignReward, copy.CampaignReward, 1e-12);
                Assert.AreEqual(1.04, load.Game.Context.Modifiers.Factor(StatKeys.CombatWatch), 1e-12, "Las normas se rehacen al cargar.");
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(600);
                load.Game.Step(600L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                Assert.IsTrue(copy.Find("doc.ret.method").Codified);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void ASaveFromBeforeTheDoctrineStartsWithoutCodifiedDoctrine()
        {
            OpenOffice();
            CodifyNight();
            _doctrine.RestoreState(new JsonObject(), null);
            Assert.IsFalse(_doctrine.Started);
            Assert.AreEqual(0, _doctrine.CodifiedCount());
            Assert.IsNull(_doctrine.Drafting);
            Assert.AreEqual(1, _game.Context.Modifiers.Factor(StatKeys.CombatWatch), 1e-12);
            Minutes(2);
            Assert.IsTrue(_doctrine.Started);
            Assert.IsTrue(_doctrine.Open, "La autorización ya concedida sigue en vigor.");
        }

        // ---------------------------------------------------------------- Presentación

        [Test]
        public void TheDoctrineTabShowsTheOfficeAndQueuesOrders()
        {
            Minutes(1);
            var cc = new CommandCenterModel();
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            cc.Tabs.Refresh(unlocks);
            Assert.IsFalse(cc.Tabs.Get(CommandTab.Doctrine).Available);
            StringAssert.Contains("TRAS DOS JORNADAS", cc.Tabs.Get(CommandTab.Doctrine).LockedReason);
            OpenOffice();
            Nights();
            cc.Tabs.Refresh(unlocks);
            Assert.IsTrue(cc.Tabs.Select(CommandTab.Doctrine));
            ulong hash = _game.ComputeStateHash();
            cc.RefreshSlow(_game, null, null);
            Assert.AreEqual(hash, _game.ComputeStateHash(), "La pestaña solo lee.");
            DoctrineModel m = cc.Doctrine;
            Assert.IsTrue(m.Visible);
            Assert.IsTrue(m.Open);
            Assert.AreEqual("OFICINA DE DOCTRINA: 2 OFICIALES · 2 H DE REDACCIÓN POR HORA", m.OfficeText);
            Assert.AreEqual(4, m.Branches.Count);
            Assert.AreEqual(12, m.Branches.Sum(b => b.Documents.Count));
            Assert.IsTrue(m.Idle);
            Assert.AreEqual("MESA DE REDACCIÓN LIBRE", m.DraftTitle);
            StringAssert.Contains("CAMPAÑA 1 · SIN DOCTRINA HEREDADA", m.CampaignText);
            DoctrineDocumentRow night = m.Find("doc.fre.night");
            Assert.IsTrue(night.CanDraft);
            Assert.AreEqual("PRUEBAS REUNIDAS", night.StatusText);
            Assert.AreEqual("24 H DE REDACCIÓN · +2 EXD AL ARCHIVO", night.CostText);
            StringAssert.Contains("PRUEBAS: 3 DE 3 NOCHES RESISTIDAS", night.EvidenceText);
            DoctrineDocumentRow contain = m.Find("doc.fre.contain");
            Assert.IsFalse(contain.CanDraft);
            Assert.AreEqual("REQUIERE DOC-FRE-1", contain.StatusText);
            Assert.AreEqual("FRE · DOCTRINA DE FRENTE · 0 DE 3 CODIFICADOS", m.Branches[2].Text);

            Assert.IsNotNull(DoctrineModel.Draft(_game, night));
            _game.Step(1);
            cc.RefreshSlow(_game, null, null);
            Assert.AreEqual("EN REDACCIÓN: DOC-FRE-1 INSTRUCCIÓN DE DEFENSA NOCTURNA", m.DraftTitle);
            Assert.IsTrue(m.CanSuspend);
            StringAssert.StartsWith("EN REDACCIÓN 0 %", night.StatusText);
            Hours(12);
            cc.RefreshSlow(_game, null, null);
            Assert.AreEqual(1, m.InForce.Count);
            Assert.AreEqual("DOC-FRE-1 · VIGILANCIA +4 % · CAMPAÑA 1", m.InForce[0]);
            StringAssert.StartsWith("CODIFICADO EN LA CAMPAÑA 1", night.StatusText);
            StringAssert.Contains("EN ESTA CAMPAÑA: 1 CODIFICADOS · 24 H · +2 EXD", m.Totals);
            Assert.IsTrue(m.Journal.Count >= 2);
            Assert.IsNotNull(DoctrineModel.Suspend(_game));
        }

        [Test]
        public void ThePanelKeepsWhatItComposedUntilTheEvidenceChanges()
        {
            var model = new DoctrineModel();
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            Assert.IsFalse(model.Open);

            // La autorización se concede fuera del minuto: el panel abre la oficina.
            _game.Context.Services.Get<UnlockState>().GrantSilently(DoctrineState.UnlockId);
            model.Refresh(_game);
            Assert.IsTrue(model.Open);
            OpenOffice();
            model.Refresh(_game);
            string shape = model.Shape(), office = model.OfficeText, status = model.Find("doc.fre.night").StatusText;
            Assert.AreNotEqual("PRUEBAS REUNIDAS", status);
            model.Refresh(_game);
            Assert.AreSame(shape, model.Shape(), "Sin ciclo ni orden de por medio, el panel conserva lo que compuso.");
            Assert.AreSame(office, model.OfficeText);
            Assert.AreSame(status, model.Find("doc.fre.night").StatusText);

            // Las noches resistidas cambian fuera del minuto: el expediente reúne sus pruebas.
            Nights();
            model.Refresh(_game);
            Assert.AreEqual("PRUEBAS REUNIDAS", model.Find("doc.fre.night").StatusText);

            // Codificar rehace la forma del panel: entra en vigor.
            CodifyNight();
            model.Refresh(_game);
            Assert.AreNotEqual(shape, model.Shape());

            // Sin partida, el panel se oculta y su forma lo dice.
            model.Refresh(null);
            StringAssert.StartsWith("False:", model.Shape());
        }

        [Test]
        public void ThePanelDoesNotRecomposeForEvidenceBeyondWhatADocumentAsks()
        {
            var model = new DoctrineModel();
            _game.Context.Services.Get<UnlockState>().GrantSilently(DoctrineState.UnlockId);
            OpenOffice();
            ResearchEvidence e = Doc("doc.fre.night").Definition.Evidence;
            Assert.AreEqual(1, _doctrine.Documents.Count(d => d.Definition.Evidence != null && d.Definition.Evidence.Counter == e.Counter), "Solo un expediente pide noches.");
            Count(e.Counter, e.Amount - 1);
            model.Refresh(_game);
            string text = model.Find("doc.fre.night").EvidenceText;
            Count(e.Counter, 0.5);
            model.Refresh(_game);
            Assert.AreNotSame(text, model.Find("doc.fre.night").EvidenceText, "Mientras faltan, cuenta cada cambio.");

            // Reunidas, las noches siguen sumando: el panel conserva lo que compuso.
            Count(e.Counter, 0.5);
            model.Refresh(_game);
            DoctrineDocumentRow row = model.Find("doc.fre.night");
            string shape = model.Shape(), status = row.StatusText;
            text = row.EvidenceText;
            Assert.AreEqual("PRUEBAS REUNIDAS", status);
            Assert.AreEqual(1, row.EvidenceFill);
            Count(e.Counter, 4);
            model.Refresh(_game);
            Assert.AreSame(shape, model.Shape(), "Por encima de lo que pide, el contador no cambia lo que muestra.");
            Assert.AreSame(status, model.Find("doc.fre.night").StatusText);
            Assert.AreSame(text, model.Find("doc.fre.night").EvidenceText);
            Assert.AreEqual(e.Amount + 4, _doctrine.Evidence(Doc("doc.fre.night")), 1e-9, "El parte de pruebas reunidas sigue con la cifra entera.");
        }

        [Test]
        public void TheEvidenceUpToWhatADocumentAsksShowsWhatTheWholeCounterShowed()
        {
            var model = new DoctrineModel();
            _game.Context.Services.Get<UnlockState>().GrantSilently(DoctrineState.UnlockId);
            OpenOffice();
            DoctrineDocument[] docs = _doctrine.Documents.Where(d => d.Definition.Evidence != null).ToArray();
            Assert.Greater(docs.Length, 10);
            int compared = 0;
            foreach (DoctrineDocument d in docs)
            {
                ResearchEvidence e = d.Definition.Evidence;
                double a = e.Amount;
                foreach (double v in new[] { 0, 0.04, 0.05, a * 0.5, a - 0.05, a - 0.04, a - 2e-9, a - 1e-9, a - 5e-10, a, a + 1e-12, a + 0.3, a * 3.7 })
                {
                    _game.Context.Counters.Set(e.Counter, v);
                    model.Refresh(_game);
                    foreach (DoctrineDocument g in docs)
                    {
                        ResearchEvidence ge = g.Definition.Evidence;
                        if (ge.Counter != e.Counter) continue;
                        double have = _game.Context.Counters.Get(ge.Counter);
                        DoctrineDocumentRow row = model.Find(g.Id);
                        string where = g.Id + " con " + have.ToString("R");
                        double fraction = Math.Max(0, Math.Min(1, have / ge.Amount));
                        Assert.AreEqual("PRUEBAS: " + DoctrineState.Number(Math.Min(have, ge.Amount)) + " DE " + DoctrineState.Number(ge.Amount) + " " + ge.Label, row.EvidenceText, where);
                        Assert.AreEqual(BitConverter.DoubleToInt64Bits(fraction), BitConverter.DoubleToInt64Bits(row.EvidenceFill), where);
                        Assert.AreEqual(BitConverter.DoubleToInt64Bits(fraction), BitConverter.DoubleToInt64Bits(_doctrine.EvidenceFraction(g)), where);
                        Assert.AreEqual(have + 1e-9 >= ge.Amount, _doctrine.EvidenceMet(g), where);
                        Assert.AreEqual(BitConverter.DoubleToInt64Bits(Math.Min(have, ge.Amount)), BitConverter.DoubleToInt64Bits(_doctrine.EvidenceUpTo(g)), where);
                        compared++;
                    }
                }

                _game.Context.Counters.Set(e.Counter, 0);
            }

            Assert.Greater(compared, 150);
        }
    }
}
