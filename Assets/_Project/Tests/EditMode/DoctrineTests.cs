using System;
using System.Collections.Generic;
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

        // ---------------------------------------------------------------- Textos compuestos (0.0.91)

        /// <summary>El catálogo con un expediente que pide dos (DOC-IND-3 pide también DOC-IND-1).</summary>
        private static GameCatalog DoctrineCatalog()
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Doctrine));
            JsonArray entries = doc.GetArray("entries");
            for (int i = 0; i < entries.Count; i++)
            {
                JsonObject o = entries[i].AsObject();
                if (o.GetString("id", string.Empty) == "doc.ind.economy") o.GetArray("requires").Add("doc.ind.press");
            }

            src.Set(CatalogDocuments.Doctrine, JsonWriter.Write(doc));
            return GameCatalog.Load(src);
        }

        private void StartWith(GameCatalog catalog)
        {
            _game.Dispose();
            _game = GameComposition.CreateGame(TestGames.Config(), null, catalog);
            _game.Start();
            Bind(_game);
        }

        private void RegroupInto(GameCatalog catalog)
        {
            Count(PrestigeState.DaysCounter, 6);
            Count("prod.rounds", 45000);
            Assert.AreEqual(RegroupResult.Ok, Run(new RequestRegroupCommand()).Result);
            RegroupOutcome outcome = RegroupService.Execute(_game, cfg => GameComposition.CreateGame(cfg, null, catalog));
            Assert.IsTrue(outcome.Executed, outcome.Detail);
            _game.Dispose();
            _game = outcome.Game;
            Bind(_game);
        }

        private void CodifyNow(string id)
        {
            if (_doctrine.Drafting != Doc(id)) Assert.AreEqual(DoctrineResult.Ok, Run(new DraftDoctrineCommand(id)).Result, id);
            for (int i = 0; i < 60 && !Doc(id).Codified; i++) Minutes(60);
            Assert.IsTrue(Doc(id).Codified, id);
        }

        /// <summary>
        /// El panel de doctrina (0.0.91) dice en cada paso lo mismo que un panel recién creado y que las concatenaciones de
        /// siempre, también en su forma, y lo que no cambia sigue siendo la misma cadena: oculto; con la oficina sin
        /// constituir y constituida; con uno y con varios oficiales, y un ritmo y una velocidad con decimales; la mesa libre
        /// con uno y con varios expedientes con pruebas o sin ninguno, y un expediente en redacción con un avance con
        /// decimales y un avance guardado que no es entero; cada situación de un expediente y cada motivo para no redactarlo,
        /// con uno y con dos requisitos que faltan; pruebas con decimales; tres campañas, sin doctrina heredada, con un
        /// expediente y con dos; y una partida anterior cargada en el mismo panel, con una norma en vigor donde había dos.
        /// </summary>
        [Test]
        public void ThePanelWritesAsBeforeAndKeepsWhatItSays()
        {
            GameCatalog catalog = DoctrineCatalog();
            StartWith(catalog);
            var check = new DoctrinePanelCheck();
            check.Check(null, "sin partida");
            Minutes(1);
            check.Check(_game, "oficina sin constituir");
            Nights();
            check.Check(_game, "pruebas reunidas con la oficina sin constituir");
            OpenOffice();
            check.Check(_game, "oficina constituida");
            Count("log.convoys.km", 12.5);
            check.Check(_game, "pruebas con decimales");
            _game.Context.Modifiers.SetSource("zz.officers", new[]
            {
                new StatModifier(StatKeys.DoctrineOfficers, ModifierKind.Add, -1), new StatModifier(StatKeys.DoctrineSpeed, ModifierKind.Percent, 0.357),
            });
            Minutes(1);
            check.Check(_game, "un oficial más rápido");
            StringAssert.Contains("VELOCIDAD DE REDACCIÓN 136 %", check.Model.RateText, "Un 135,7 % se redondea.");
            Count("prog.research.closed", 3);
            check.Check(_game, "dos expedientes con pruebas");
            Assert.AreEqual(DoctrineResult.Ok, Run(new DraftDoctrineCommand("doc.fre.night")).Result);
            check.Check(_game, "en redacción");
            Minutes(90);
            check.Check(_game, "con avance");
            Minutes(60);
            check.Check(_game, "con más avance");
            StringAssert.Contains(" · 2.7 DE 24 H ", check.Model.DraftText, "Dos horas a 1,357 h/h.");

            // Un avance guardado de 13,92 de 24 h: 0,58 por 100 da 57,999…, y el panel dice el 58 %, como siempre.
            JsonObject saved = _doctrine.CaptureState();
            JsonArray documents = saved.GetArray("documents");
            for (int i = 0; i < documents.Count; i++)
            {
                JsonObject o = documents[i].AsObject();
                if (o.GetString("id", string.Empty) == "doc.fre.night") o.Set("p", 13.92);
            }

            _doctrine.RestoreState(saved, null);
            check.Check(_game, "avance guardado");
            StringAssert.StartsWith("58 % · 13.9 DE 24 H", check.Model.DraftText);
            Assert.AreEqual(DoctrineResult.Ok, Run(new SuspendDoctrineCommand()).Result);
            check.Check(_game, "suspendido");
            Assert.AreEqual("SUSPENDIDO 58 %", check.Model.Find("doc.fre.night").StatusText);
            CodifyNow("doc.fre.night");
            check.Check(_game, "codificado");
            _game.Context.Modifiers.ClearSource("zz.officers");
            Minutes(1);
            check.Check(_game, "con la plantilla");
            RegroupInto(catalog);
            Minutes(1);
            check.Check(_game, "segunda campaña");
            OpenOffice();
            check.Check(_game, "segunda campaña, oficina constituida");
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            Count("prog.research.closed", 3);
            CodifyNow("doc.ret.method");
            check.Check(_game, "segundo codificado");
            RegroupInto(catalog);
            Minutes(1);
            check.Check(_game, "tercera campaña");
            OpenOffice();
            check.Check(_game, "tercera campaña, oficina constituida");

            // El mismo panel con una partida anterior cargada: una norma en vigor donde había dos.
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg, null, catalog), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                TestGames.NoUpkeep(load.Game);
                check.Check(load.Game, "partida anterior cargada");
                Assert.AreEqual(1, check.Model.InForce.Count);
            }
            finally
            {
                load.Game?.Dispose();
            }

            check.Check(null, "sin partida otra vez");
            check.Check(_game, "de vuelta");

            var required = new[]
            {
                "oculto", "cerrada", "abierta", "un oficial", "varios oficiales", "ritmo con decimales", "ritmo entero", "mesa libre cerrada",
                "mesa libre con uno", "mesa libre con varios", "sin pruebas", "en redacción", "sin heredar", "un heredado", "varios heredados",
                "situación Codified", "situación Drafting", "situación Suspended", "situación Available", "situación Gathering", "situación Locked",
                "codificado heredado", "codificado en esta campaña", "disponible sin poder redactar", "requiere uno", "requiere dos",
                "motivo OfficeClosed", "motivo Codified", "motivo Unchanged", "motivo RequirementMissing", "motivo EvidenceMissing", "motivo Ok",
                "pruebas con decimales", "pruebas enteras", "varios efectos", "con parte", "sin partes", "parte con la oficina sin constituir", "diario",
                "normas en vigor 0", "normas en vigor 1", "normas en vigor 2",
            };
            CollectionAssert.IsSubsetOf(required, check.Seen, string.Join(", ", check.Seen.OrderBy(x => x)));
            Assert.Greater(check.Checks, 15);
            Assert.Greater(check.Kept, check.Changed, "Lo que dice lo mismo se conserva: " + check.Kept + " conservados, " + check.Changed + " cambiados.");
        }

        /// <summary>
        /// Las versiones compuestas de la doctrina (0.0.91) dicen lo mismo que las de cadena, también detrás de otro texto: el
        /// título de cada expediente, los requisitos que faltan (ninguno, uno y dos) y cada motivo para no redactar, también
        /// con un expediente suspendido cuyo contador vuelve a quedar por debajo de lo pedido; y rechazan un búfer nulo.
        /// </summary>
        [Test]
        public void TheComposedDoctrineTextsSayWhatTheStringsSay()
        {
            StartWith(DoctrineCatalog());
            var t = new TextComposer(4);
            int n = 0;
            var results = new HashSet<DoctrineResult>();
            void Documents(string where)
            {
                foreach (DoctrineDocument doc in _doctrine.Documents)
                {
                    string at = where + " · " + doc.Id;
                    Assert.AreEqual(doc.Title, doc.AddTitle(t.Begin()).ToString(), at);
                    Assert.AreEqual("› " + doc.Title, doc.AddTitle(t.Begin().Add("› ")).ToString(), at);
                    Assert.AreEqual(_doctrine.MissingRequirements(doc), _doctrine.AddMissingRequirements(t.Begin(), doc).ToString(), at);
                    Assert.AreEqual("› " + _doctrine.MissingRequirements(doc), _doctrine.AddMissingRequirements(t.Begin().Add("› "), doc).ToString(), at);
                    string detail;
                    DoctrineResult r = _doctrine.CanDraft(doc, out detail);
                    Assert.AreEqual(r, _doctrine.CanDraft(doc, t.Begin()), at);
                    Assert.AreEqual(detail, t.ToString(), at);
                    Assert.AreEqual(r, _doctrine.CanDraft(doc, t.Begin().Add("› ")), at);
                    Assert.AreEqual("› " + detail, t.ToString(), at);
                    results.Add(r);
                    n++;
                }
            }

            Documents("oficina sin constituir");
            OpenOffice();
            Documents("oficina constituida");
            Count("log.convoys.km", 12.5);
            Count("cal.nights", 2.25);
            Documents("pruebas con decimales");
            Nights();
            Count("prog.research.closed", 3);
            Assert.AreEqual(DoctrineResult.Ok, Run(new DraftDoctrineCommand("doc.fre.night")).Result);
            Documents("en redacción");
            Minutes(90);
            Assert.AreEqual(DoctrineResult.Ok, Run(new SuspendDoctrineCommand()).Result);
            _game.Context.Counters.Set("cal.nights", 1);
            Assert.IsFalse(_doctrine.EvidenceMet(Doc("doc.fre.night")));
            Documents("suspendido con avance y el contador por debajo de lo pedido");
            _game.Context.Counters.Set("cal.nights", 3);
            CodifyNow("doc.fre.night");
            Documents("uno codificado");
            string none;
            Assert.AreEqual(_doctrine.CanDraft(null, out none), _doctrine.CanDraft(null, t.Begin()));
            Assert.AreEqual(none, t.ToString());
            results.Add(_doctrine.CanDraft(null, t.Begin()));
            Assert.Greater(n, 50);
            CollectionAssert.IsSubsetOf(new[]
            {
                DoctrineResult.OfficeClosed, DoctrineResult.Codified, DoctrineResult.Unchanged, DoctrineResult.RequirementMissing, DoctrineResult.EvidenceMissing,
                DoctrineResult.Ok, DoctrineResult.Unknown,
            }, results);
            StringAssert.Contains(", ", _doctrine.MissingRequirements(Doc("doc.ind.economy")), "Faltan dos.");

            DoctrineDocument night = Doc("doc.fre.night");
            Assert.Throws<ArgumentNullException>(() => night.AddTitle(null));
            Assert.Throws<ArgumentNullException>(() => _doctrine.CanDraft(night, (TextComposer)null));
            Assert.Throws<ArgumentNullException>(() => _doctrine.AddMissingRequirements(null, night));
        }

        /// <summary>
        /// 0.0.91: con la puerta abierta y lo que dice sin cambiar (una revisión más del cuadro de mando, que la firma común
        /// también lee, en cada refresco), el
        /// panel de doctrina recompone sin asignar memoria y cada texto sigue siendo la misma cadena: con la oficina sin
        /// constituir, constituida con pruebas a medias, con un expediente en redacción, suspendido y codificado, con parte y
        /// diario.
        /// </summary>
        [Test]
        public void ThePanelRecomposesWithoutAllocatingWhenWhatItSaysHoldsStill()
        {
            var model = new DoctrineModel();
            DoctrineBoardState board = _game.Context.Services.Get<DoctrineBoardState>();
            void HoldsStill(string where)
            {
                model.Refresh(_game);
                model.Refresh(_game);
                Dictionary<string, string> before = PanelTexts.Of(model, 6);
                string shape = model.Shape();
                int compositions = model.Compositions;
                long bytes = 0;
                for (int i = 0; i < 200; i++)
                {
                    board.Touch();
                    long start = GC.GetAllocatedBytesForCurrentThread();
                    model.Refresh(_game);
                    bytes += GC.GetAllocatedBytesForCurrentThread() - start;
                }

                Assert.AreEqual(compositions + 200, model.Compositions, where + ": recompone en cada refresco.");
                Dictionary<string, string> now = PanelTexts.Of(model, 6);
                foreach (KeyValuePair<string, string> text in before) Assert.AreSame(text.Value, now[text.Key], where + " · " + text.Key);
                Assert.AreSame(shape, model.Shape(), where);
                Assert.Less(bytes, 64, where + ": sin reservas al recomponer lo que dice lo mismo: " + bytes + " B en 200 recomposiciones.");
            }

            Minutes(1);
            Nights();
            HoldsStill("oficina sin constituir");
            OpenOffice();
            Count("log.convoys.km", 12.5);
            HoldsStill("oficina constituida, con pruebas a medias");
            Assert.AreEqual(DoctrineResult.Ok, Run(new DraftDoctrineCommand("doc.fre.night")).Result);
            Minutes(90);
            HoldsStill("en redacción");
            StringAssert.StartsWith("EN REDACCIÓN ", model.Find("doc.fre.night").StatusText);
            Assert.AreEqual(DoctrineResult.Ok, Run(new SuspendDoctrineCommand()).Result);
            HoldsStill("suspendido");
            StringAssert.StartsWith("SUSPENDIDO ", model.Find("doc.fre.night").StatusText);
            CodifyNow("doc.fre.night");
            Assert.Greater(_doctrine.Reports.Count, 0);
            HoldsStill("codificado, con parte y diario");
            Assert.AreEqual(1, model.InForce.Count);
        }
    }

    /// <summary>
    /// 0.0.91: refresca un panel de doctrina y lo compara con uno recién creado y con lo que escribía antes de componer en
    /// el búfer; lo que dice lo mismo que en el refresco anterior tiene que ser la misma cadena.
    /// </summary>
    internal sealed class DoctrinePanelCheck
    {
        private Dictionary<string, string> _last;
        public int Checks;
        public int Kept;
        public int Changed;
        public readonly HashSet<string> Seen = new HashSet<string>();

        public DoctrineModel Model { get; } = new DoctrineModel();

        public void Check(GameManager game, string where)
        {
            Model.Refresh(game);
            var fresh = new DoctrineModel();
            fresh.Refresh(game);
            Assert.AreEqual(fresh.Visible, Model.Visible, where);
            Assert.AreEqual(fresh.Shape(), Model.Shape(), where);
            DoctrineModel m = Model;
            Assert.AreEqual(m.Visible + ":" + m.Branches.Count + ":" + m.Branches.Sum(b => b.Documents.Count) + ":" + m.InForce.Count + ":" + m.Journal.Count, m.Shape(), where + " · forma");
            if (!Model.Visible)
            {
                Seen.Add("oculto");
                _last = null;
                return;
            }

            Dictionary<string, string> now = PanelTexts.Of(Model, 6);
            PanelTexts.AreEqual(PanelTexts.Of(fresh, 6), now, where + " (recién creado) ");
            AsBefore(game, where);
            PanelTexts.Kept(_last, now, where + " ", ref Kept, ref Changed);
            _last = now;
            Checks++;
        }

        private static void Eq(string old, string now, string where) => Assert.AreEqual(old, now, where);

        private static string Pct(double fraction) => Math.Floor(fraction * 100 + 1e-9).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " %";

        private static string Percent(double factor) => Math.Round(factor * 100).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " %";

        /// <summary>Los textos de doctrina como los concatenaba la 0.0.91 antes de componerlos en el búfer.</summary>
        private void AsBefore(GameManager game, string where)
        {
            DoctrineState s = game.Context.Services.Get<DoctrineState>();
            DoctrineModel m = Model;
            Assert.AreEqual(s.Open, m.Open, where);
            Seen.Add(s.Open ? "abierta" : "cerrada");
            double rate = s.Rate;
            Eq(s.Office.Name + ": " + s.Officers + (s.Officers == 1 ? " OFICIAL" : " OFICIALES") + " · " + DoctrineState.Number(rate) + " H DE REDACCIÓN POR HORA", m.OfficeText, where + " · oficina");
            Seen.Add(s.Officers == 1 ? "un oficial" : "varios oficiales");
            Seen.Add(DoctrineState.Number(rate).Contains(".") ? "ritmo con decimales" : "ritmo entero");
            Eq("POR OFICIAL " + DoctrineState.Number(s.Office.HoursPerOfficer) + " H/H · VELOCIDAD DE REDACCIÓN " + Percent(s.Speed) + " · TOPE " + s.Office.MaxOfficers + " OFICIALES", m.RateText, where + " · ritmo");
            int codified = s.CodifiedCount();
            int ready = s.CountOf(DoctrineStatus.Available) + s.CountOf(DoctrineStatus.Suspended);
            Eq("CODIFICADOS " + codified + " DE " + s.Documents.Count + " · EN REDACCIÓN " + s.CountOf(DoctrineStatus.Drafting) + " · CON PRUEBAS " + ready
               + " · FALTAN PRUEBAS " + s.CountOf(DoctrineStatus.Gathering) + " · BLOQUEADOS " + s.CountOf(DoctrineStatus.Locked), m.SummaryText, where + " · resumen");

            DoctrineDocument d = s.Drafting;
            if (d != null)
            {
                Seen.Add("en redacción");
                Eq("EN REDACCIÓN: " + d.Title, m.DraftTitle, where + " · mesa");
                Eq(Pct(d.Fraction) + " · " + DoctrineState.Number(d.Progress) + " DE " + DoctrineState.Number(d.Definition.Hours) + " H · CODIFICACIÓN EN "
                   + DoctrineState.Hours(s.HoursToCodify(d)) + " · " + d.Definition.Measures, m.DraftText, where + " · redacción");
            }
            else
            {
                Seen.Add(!s.Open ? "mesa libre cerrada" : ready == 1 ? "mesa libre con uno" : ready > 1 ? "mesa libre con varios" : codified == s.Documents.Count ? "todo codificado" : "sin pruebas");
                Eq("MESA DE REDACCIÓN LIBRE", m.DraftTitle, where + " · mesa");
                Eq(!s.Open
                    ? "LA OFICINA SE CONSTITUYE TRAS DOS JORNADAS DE CAMPAÑA."
                    : ready > 0
                        ? ready + (ready == 1 ? " EXPEDIENTE CON PRUEBAS REUNIDAS" : " EXPEDIENTES CON PRUEBAS REUNIDAS") + ": LA OFICINA PIERDE " + DoctrineState.Number(rate) + " H DE REDACCIÓN CADA HORA."
                        : codified == s.Documents.Count
                            ? "TODA LA DOCTRINA DEL CATÁLOGO ESTÁ CODIFICADA."
                            : "NINGÚN EXPEDIENTE TIENE SUS PRUEBAS: SE REÚNEN EN LA CAMPAÑA.", m.DraftText, where + " · mesa libre");
            }

            Eq("CAMPAÑA " + s.Campaign + " · " + (s.InheritedCount > 0
                ? s.InheritedCount + (s.InheritedCount == 1 ? " EXPEDIENTE CODIFICADO RECIBIDO" : " EXPEDIENTES CODIFICADOS RECIBIDOS") + " DE CAMPAÑAS ANTERIORES"
                : "SIN DOCTRINA HEREDADA"), m.CampaignText, where + " · campaña");
            Seen.Add(s.InheritedCount == 0 ? "sin heredar" : s.InheritedCount == 1 ? "un heredado" : "varios heredados");

            for (int k = 0; k < m.Branches.Count; k++)
            {
                DoctrineBranchRow b = m.Branches[k];
                DoctrineDefinition bd = s.Branches[k];
                Eq(bd.Abbr + " · " + bd.Name + " · " + s.CodifiedCount(bd) + " DE " + b.Documents.Count + " CODIFICADOS", b.Text, where + " · rama " + bd.Id);
                for (int i = 0; i < b.Documents.Count; i++) Document(s, s.Find(b.Documents[i].Id), b.Documents[i], where);
            }

            var inForce = new List<string>();
            for (int i = 0; i < s.Documents.Count; i++)
            {
                DoctrineDocument doc = s.Documents[i];
                if (doc.Codified) inForce.Add(doc.Code + " · " + doc.Definition.Measures + " · CAMPAÑA " + doc.CodifiedCampaign);
            }

            CollectionAssert.AreEqual(inForce, m.InForce, where + " · en vigor");
            Seen.Add("normas en vigor " + Math.Min(inForce.Count, 2));
            if (s.Reports.Count > 0)
            {
                Seen.Add("con parte");
                Eq("ÚLTIMO PARTE · " + RearPersonnelState.When(s.Reports[0].Minute), m.ReportTitle, where + " · parte");
                Eq(s.Reports[0].Text, m.ReportText, where + " · parte");
            }
            else
            {
                Seen.Add(s.Open ? "sin partes" : "parte con la oficina sin constituir");
                Eq("ÚLTIMO PARTE", m.ReportTitle, where + " · parte");
                Eq(s.Open ? "SIN PARTES TODAVÍA: EL PRIMERO A LAS " + RearPersonnelState.Clock(s.Office.ReportMinute) + "." : "OFICINA SIN CONSTITUIR.", m.ReportText, where + " · parte");
            }

            Assert.AreEqual(s.Journal.Count, m.Journal.Count, where);
            for (int i = 0; i < s.Journal.Count; i++) Eq(RearPersonnelState.When(s.Journal[i].Minute) + " · " + s.Journal[i].Text, m.Journal[i], where + " · diario " + i);
            if (s.Journal.Count > 0) Seen.Add("diario");
            Eq("EN ESTA CAMPAÑA: " + s.CampaignCodified + " CODIFICADOS · " + DoctrineState.Number(s.CampaignHours) + " H · +" + DoctrineState.Number(s.CampaignReward) + " EXD · "
               + DoctrineState.Number(s.IdleHours) + " H CON LA MESA LIBRE · EN TOTAL: " + codified + " CODIFICADOS · " + DoctrineState.Number(s.TotalHours) + " H · +"
               + DoctrineState.Number(s.TotalReward) + " EXD", m.Totals, where + " · totales");
        }

        private void Document(DoctrineState s, DoctrineDocument doc, DoctrineDocumentRow row, string where)
        {
            DoctrineDefinition d = doc.Definition;
            where += " · " + doc.Id;
            Eq(doc.Title, row.Title, where);
            var effects = new StringBuilder();
            for (int i = 0; i < d.Effects.Count; i++) effects.Append(i == 0 ? string.Empty : " · ").Append(StatLabels.DescribeEffect(d.Effects[i]));
            Eq(effects.ToString(), row.Effects, where + " · efectos");
            if (d.Effects.Count > 1) Seen.Add("varios efectos");
            Eq(DoctrineState.Number(d.Hours) + " H DE REDACCIÓN · +" + DoctrineState.Number(d.Reward) + " EXD AL ARCHIVO", row.CostText, where + " · coste");
            if (d.Evidence != null && !doc.Codified)
            {
                double have = s.EvidenceUpTo(doc);
                Eq("PRUEBAS: " + DoctrineState.Number(Math.Min(have, d.Evidence.Amount)) + " DE " + DoctrineState.Number(d.Evidence.Amount) + " " + d.Evidence.Label, row.EvidenceText, where + " · pruebas");
                Seen.Add(DoctrineState.Number(Math.Min(have, d.Evidence.Amount)).Contains(".") ? "pruebas con decimales" : "pruebas enteras");
            }
            else
            {
                Eq(string.Empty, row.EvidenceText, where + " · pruebas");
            }

            string detail;
            DoctrineResult can = s.CanDraft(doc, out detail);
            Seen.Add("motivo " + can);
            Assert.AreEqual(can == DoctrineResult.Ok, row.CanDraft, where);
            Eq(can == DoctrineResult.Ok ? string.Empty : detail, row.DraftDetail, where + " · motivo");
            DoctrineStatus status = s.StatusOf(doc);
            Seen.Add("situación " + status);
            string text;
            switch (status)
            {
                case DoctrineStatus.Codified:
                    text = (doc.Inherited ? "HEREDADO · " : string.Empty) + "CODIFICADO EN LA CAMPAÑA " + doc.CodifiedCampaign
                        + (doc.CodifiedAt >= 0 ? " " + RearPersonnelState.When(doc.CodifiedAt) : string.Empty);
                    Seen.Add(doc.Inherited ? "codificado heredado" : "codificado en esta campaña");
                    if (doc.CodifiedAt < 0) Seen.Add("codificado sin minuto");
                    break;
                case DoctrineStatus.Drafting:
                    text = "EN REDACCIÓN " + Pct(doc.Fraction) + " · CODIFICACIÓN EN " + DoctrineState.Hours(s.HoursToCodify(doc));
                    break;
                case DoctrineStatus.Suspended:
                    text = "SUSPENDIDO " + Pct(doc.Fraction);
                    break;
                case DoctrineStatus.Available:
                    text = can == DoctrineResult.Ok ? "PRUEBAS REUNIDAS" : "PRUEBAS REUNIDAS · " + detail;
                    if (can != DoctrineResult.Ok) Seen.Add("disponible sin poder redactar");
                    break;
                case DoctrineStatus.Gathering:
                    text = "FALTAN PRUEBAS";
                    break;
                default:
                    text = "REQUIERE " + s.MissingRequirements(doc);
                    Seen.Add(s.MissingRequirements(doc).Contains(", ") ? "requiere dos" : "requiere uno");
                    break;
            }

            Eq(text, row.StatusText, where + " · situación");
        }
    }
}
