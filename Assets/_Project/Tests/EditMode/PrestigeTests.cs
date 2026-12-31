using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Combat.Honours;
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
using Retaguardia.Progression.Prestige;
using Retaguardia.Progression.Research;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>
    /// Repliegue estratégico y prestigio (0.0.60): catálogo y validador; valoración por méritos con curva, peso y
    /// tope; solicitud con jornadas y valoración mínimas, plazo, retirada y caducidad; aviso de autorización y
    /// parte diario; repliegue con el servicio de composición (campaña nueva, semilla derivada, hoja de
    /// servicios, expedientes conservados y bonificación); bonificación con tope; guardado, partidas anteriores
    /// y panel de la pestaña ARCHIVO.
    /// </summary>
    public sealed class PrestigeTests
    {
        private GameManager _game;
        private PrestigeState _prestige;
        private EconomyState _eco;
        private GameCatalog _catalog;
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
            _prestige = game.Context.Services.Get<PrestigeState>();
            _eco = game.Context.Services.Get<EconomyState>();
            _catalog = game.Context.Services.Get<GameCatalog>();
            _tps = game.Config.TicksPerSecond;
            TestGames.NoUpkeep(game);
        }

        // ---------------------------------------------------------------- Utilidades

        private void Minutes(long minutes) => _game.Step(minutes * _tps);

        private void ToHour()
        {
            for (int i = 0; i < 62; i++)
            {
                Minutes(1);
                if (_prestige.Now % 60 == 0) return;
            }

            Assert.Fail("Sin hora en punto.");
        }

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private void Started()
        {
            Minutes(1);
            Assert.IsTrue(_prestige.Started);
        }

        private void Count(string key, double amount) => _game.Context.Counters.Add(key, amount);

        /// <summary>Campaña que cumple los mínimos: 6 jornadas (3) y 45 000 cartuchos (3): 6 expedientes.</summary>
        private void Merits()
        {
            Count(PrestigeState.DaysCounter, 6);
            Count("prod.rounds", 45000);
        }

        private ItemId Dossiers => _eco.Catalog.Require("res.dossiers");

        private int CountLog(GameManager game, string fragment)
        {
            int n = 0;
            for (int i = 0; i < game.Log.Count; i++)
            {
                string m = game.Log[i].Message;
                if (m != null && m.Contains(fragment)) n++;
            }

            return n;
        }

        private static string Rejects(Action<JsonArray> change)
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Prestige));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.Prestige, JsonWriter.Write(doc));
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
        public void TheCatalogDefinesTheRegroupAndItsMerits()
        {
            Assert.IsTrue(_catalog.HasPrestige);
            PrestigeDefinition r = _catalog.Regroup;
            Assert.AreEqual("res.dossiers", r.Item);
            Assert.IsTrue(_eco.Catalog[Dossiers].PersistsOnRegroup);
            Assert.AreEqual(5, r.MinDays);
            Assert.AreEqual(1, r.MinDossiers);
            Assert.AreEqual(120, r.Window);
            Assert.AreEqual(430, r.ReportMinute);
            Assert.AreEqual(50, r.BonusCap);
            Assert.AreEqual(12, r.Records);
            Assert.AreEqual(3, r.Effects.Count);
            Assert.AreEqual(10, _catalog.Merits.Count);
            Assert.AreEqual("prs.merit.days", _catalog.Merits[0].Id, "En orden.");
            Assert.AreEqual(3, _catalog.Merits.Count(m => m.Weight < 0), "Tres deméritos: sectores caídos, bajas y contratos incumplidos.");
            Assert.AreEqual(MeritCurve.Root, _catalog.Merits.First(m => m.Counter == "cmb.infected").Curve);
            Assert.IsTrue(_catalog.Merits.Any(m => m.Counter == ResearchSystem.ClosedCounter), "La investigación cerrada cuenta.");
        }

        [Test]
        public void TheValidatorRejectsBrokenPrestigeDocuments()
        {
            StringAssert.Contains("repliegue estratégico repetido", Rejects(e =>
            {
                JsonObject copy = JsonReader.ParseObject(JsonWriter.Write(Entry(e, "prs.regroup")));
                copy.Set("id", "prs.regroup.b");
                e.Add(copy);
            }));
            StringAssert.Contains("falta el repliegue", Rejects(e => Entry(e, "prs.regroup").Set("kind", "Merit").Set("counter", "x.unused").Set("cap", 1).Set("label", "X")));
            StringAssert.Contains("no se conserva en el repliegue", Rejects(e => Entry(e, "prs.regroup").Set("item", "res.scrap")));
            StringAssert.Contains("ítem desconocido", Rejects(e => Entry(e, "prs.regroup").Set("item", "res.nada")));
            StringAssert.Contains("plazo de confirmación", Rejects(e => Entry(e, "prs.regroup").Set("window", 5)));
            StringAssert.Contains("al menos una jornada", Rejects(e => Entry(e, "prs.regroup").Set("minDays", 0)));
            StringAssert.Contains("la unidad del mérito", Rejects(e => Entry(e, "prs.merit.rounds").Set("per", 0)));
            StringAssert.Contains("peso del mérito", Rejects(e => Entry(e, "prs.merit.rounds").Set("weight", 0)));
            StringAssert.Contains("contador repetido", Rejects(e => Entry(e, "prs.merit.infected").Set("counter", "prod.rounds")));
            StringAssert.Contains("ningún mérito suma", Rejects(e =>
            {
                for (int i = 0; i < e.Count; i++)
                {
                    JsonObject o = e[i].AsObject();
                    if (o.GetString("kind", string.Empty) == "Merit" && o.GetDouble("weight", 1) > 0) o.Set("weight", -1);
                }
            }));
        }

        // ---------------------------------------------------------------- Valoración

        [Test]
        public void TheValuationAppliesCurvesWeightsAndCaps()
        {
            Started();
            Assert.AreEqual(0, _prestige.Valuation, 1e-12, "Sin méritos todavía.");
            Count(PrestigeState.DaysCounter, 6);        // 6/2 = 3
            Count("prod.rounds", 45000);                // √(45000/5000) = 3
            Count("cmb.infected", 400000);              // √400 = 20 → tope 10
            Count("cmb.sector.falls", 1);               // −2
            Count("cmb.kia", 25);                       // −2.5
            Assert.AreEqual(11.5, _prestige.Valuation, 1e-9);
            Assert.AreEqual(11, _prestige.Earned, "Se redondea a la baja.");
            MeritScore infected = _prestige.Scores.First(s => s.Definition.Counter == "cmb.infected");
            Assert.AreEqual(10, infected.Score, 1e-12);
            Assert.IsTrue(infected.Capped);
            MeritScore kia = _prestige.Scores.First(s => s.Definition.Counter == "cmb.kia");
            Assert.AreEqual(-2.5, kia.Score, 1e-12);
            Assert.IsTrue(kia.Demerit);
            Assert.AreEqual("prs.merit.infected", _prestige.Ranked()[0].Id, "Ordenados por peso.");
            Count("cmb.kia", 500);
            Assert.AreEqual(-6, _prestige.Scores.First(s => s.Definition.Counter == "cmb.kia").Score, 1e-12, "Los deméritos también tienen tope.");
            Count("cmb.sector.falls", 20);
            Assert.AreEqual(2, _prestige.Valuation, 1e-9, "3 + 3 + 10 − 8 − 6: los deméritos con su tope.");
            Count("cmb.infected", -400000);
            Assert.AreEqual(-8, _prestige.Valuation, 1e-9);
            Assert.AreEqual(0, _prestige.Earned, "La valoración nunca es negativa.");
            bool capped;
            Assert.AreEqual(2, PrestigeState.ScoreOf(_catalog.Merits.First(m => m.Counter == "log.convoys.completed"), 40, out capped), 1e-12);
            Assert.IsFalse(capped);
        }

        // ---------------------------------------------------------------- Solicitud

        [Test]
        public void TheRequestNeedsTheDaysAndTheValuationAndOpensAWindow()
        {
            Started();
            RequestRegroupCommand early = Run(new RequestRegroupCommand());
            Assert.AreEqual(RegroupResult.TooEarly, early.Result);
            StringAssert.Contains("5 JORNADAS", early.Detail);
            Assert.AreEqual(1, CountLog(_game, "SOLICITUD DE REPLIEGUE DENEGADA"));
            Count(PrestigeState.DaysCounter, 5);
            Count("cmb.kia", 50);
            Assert.AreEqual(RegroupResult.LowValuation, Run(new RequestRegroupCommand()).Result);
            Count("prod.rounds", 80000);
            RequestRegroupCommand ok = Run(new RequestRegroupCommand());
            Assert.AreEqual(RegroupResult.Ok, ok.Result, ok.Detail);
            Assert.IsTrue(_prestige.Requested);
            Assert.AreEqual(_prestige.RequestedAt + 120, _prestige.Deadline);
            Assert.AreEqual(1, CountLog(_game, "SOLICITUD DE REPLIEGUE ESTRATÉGICO CURSADA"));
            Assert.AreEqual(RegroupResult.AlreadyRequested, Run(new RequestRegroupCommand()).Result);
            Assert.AreEqual(RegroupResult.Ok, Run(new WithdrawRegroupCommand()).Result);
            Assert.IsFalse(_prestige.Requested);
            Assert.AreEqual(1, _prestige.Withdrawn);
            Assert.AreEqual(RegroupResult.NotRequested, Run(new WithdrawRegroupCommand()).Result);
        }

        [Test]
        public void AnUnconfirmedRequestLapsesAtTheEndOfItsWindow()
        {
            Started();
            Merits();
            Assert.AreEqual(RegroupResult.Ok, Run(new RequestRegroupCommand()).Result);
            long deadline = _prestige.Deadline;
            Minutes(deadline - _prestige.Now);
            Assert.IsTrue(_prestige.Requested, "Se puede confirmar hasta el último minuto del plazo.");
            Assert.AreEqual(RegroupResult.Ok, RegroupService.Check(_game, out _));
            Minutes(2);
            Assert.IsFalse(_prestige.Requested);
            Assert.AreEqual(1, _prestige.Lapsed);
            Assert.AreEqual(1, CountLog(_game, "SOLICITUD DE REPLIEGUE ESTRATÉGICO CADUCADA"));
            string detail;
            Assert.AreEqual(RegroupResult.NotRequested, RegroupService.Check(_game, out detail));
        }

        [Test]
        public void TheHighCommandAnnouncesTheAuthorizationOnceAndReportsDaily()
        {
            Started();
            ToHour();
            Assert.IsFalse(_prestige.Announced);
            Merits();
            while (_prestige.Now % 1440 != 430) Minutes(1);
            LogEntry daily = _game.Log.FindLatestContaining("VALORACIÓN DEL ALTO MANDO");
            Assert.IsTrue(daily.IsValid);
            Assert.AreEqual(Precedence.Routine, daily.Precedence);
            StringAssert.Contains("D+0 07:10: 6 EXPEDIENTES DE DOCTRINA (+6 EN 24 H)", daily.Message);
            StringAssert.Contains("REPLIEGUE AUTORIZADO", daily.Message);
            Assert.IsFalse(_prestige.Announced, "El aviso sale a la hora en punto.");
            ToHour();
            Assert.IsTrue(_prestige.Announced);
            Assert.AreEqual(1, CountLog(_game, "EL ALTO MANDO AUTORIZA EL REPLIEGUE ESTRATÉGICO"));
            LogEntry notice = _game.Log.FindLatestContaining("EL ALTO MANDO AUTORIZA");
            Assert.AreEqual(Precedence.Priority, notice.Precedence);
            StringAssert.Contains("6 EXPEDIENTES DE DOCTRINA", notice.Message);
            for (int i = 0; i < 3; i++) ToHour();
            Assert.AreEqual(1, CountLog(_game, "EL ALTO MANDO AUTORIZA EL REPLIEGUE ESTRATÉGICO"), "Una sola vez.");
            while (_prestige.Now % 1440 != 430) Minutes(1);
            StringAssert.Contains("(+0.5 EN 24 H)", _game.Log.FindLatestContaining("VALORACIÓN DEL ALTO MANDO").Message, "Variación sobre el parte anterior: una jornada más.");
        }

        [Test]
        public void TheCampaignCulminatesWhenTheValuationFallsUnderItsPeakAndANewPeakRearmsTheAdvice()
        {
            Started();
            ToHour();
            Assert.GreaterOrEqual(_prestige.PeakAt, 0, "El Alto Mando mide la valoración a la hora en punto.");
            Count("cmb.sector.falls", 1);
            ToHour();
            Assert.IsFalse(_prestige.Culminated, "Sin repliegue autorizado no hay punto culminante.");
            Merits();
            ToHour();
            Assert.IsTrue(_prestige.Authorized);
            Assert.AreEqual(4, _prestige.Peak, 1e-9, "Seis de méritos menos dos del sector perdido.");
            long peakAt = _prestige.PeakAt;
            Count("cmb.kia", 5);
            ToHour();
            Assert.IsFalse(_prestige.Culminated, "Medio expediente bajo el máximo no basta.");
            Assert.AreEqual(peakAt, _prestige.PeakAt);
            Count("cmb.sector.falls", 1);
            ToHour();
            Assert.IsTrue(_prestige.Culminated);
            Assert.AreEqual(1, _prestige.Culminations);
            Assert.AreEqual(_prestige.Now, _prestige.CulminatedAt);
            LogEntry e = _game.Log.FindLatestContaining("PUNTO CULMINANTE DE LA CAMPAÑA 1 REBASADO");
            Assert.IsTrue(e.IsValid);
            Assert.AreEqual(Precedence.Priority, e.Precedence);
            StringAssert.Contains("LA VALORACIÓN CAE A 1 EXPEDIENTES DESDE EL MÁXIMO DE 4 (" + PrestigeState.Clock(peakAt) + ")", e.Message);
            StringAssert.Contains("DEMÉRITOS: SECTORES PERDIDOS -4, BAJAS PROPIAS -0.5", e.Message);
            StringAssert.Contains("EL ALTO MANDO RECOMIENDA EL REPLIEGUE ESTRATÉGICO. TRAS EL REPLIEGUE: 2 EXPEDIENTES EN ARCHIVO (1 DE LA VALORACIÓN, 1 DE HITOS DEL MANDO), EN VIGOR CADENCIA DE LAS LÍNEAS +2 %", e.Message);
            for (int i = 0; i < 3; i++) ToHour();
            Assert.AreEqual(1, CountLog(_game, "PUNTO CULMINANTE DE LA CAMPAÑA 1 REBASADO"), "Una sola vez mientras siga bajo el máximo.");
            while (_prestige.Now % 1440 != 430) Minutes(1);
            string daily = _game.Log.FindLatestContaining("VALORACIÓN DEL ALTO MANDO").Message;
            StringAssert.Contains("MÁXIMO DE LA CAMPAÑA: 4 (" + PrestigeState.Clock(peakAt) + ")", daily);
            StringAssert.Contains("PUNTO CULMINANTE REBASADO: REPLIEGUE RECOMENDADO", daily);

            Count("prod.rounds", 200000);
            ToHour();
            Assert.IsFalse(_prestige.Culminated, "La campaña recupera su máximo: el aviso queda rearmado.");
            Assert.AreEqual(_prestige.Valuation, _prestige.Peak, 1e-9);
            Assert.Greater(_prestige.Peak, 4);
            Count("cmb.sector.falls", 1);
            ToHour();
            Assert.IsTrue(_prestige.Culminated);
            Assert.AreEqual(2, _prestige.Culminations);
            Assert.AreEqual(2, CountLog(_game, "PUNTO CULMINANTE DE LA CAMPAÑA 1 REBASADO"));
        }

        [Test]
        public void ThePeakAndTheCulminatingPointSurviveASaveAndStartAgainInTheNextCampaign()
        {
            Started();
            Merits();
            ToHour();
            Count("cmb.sector.falls", 1);
            ToHour();
            Assert.IsTrue(_prestige.Culminated);
            JsonObject saved = _prestige.CaptureState();
            double peak = _prestige.Peak;
            long peakAt = _prestige.PeakAt, culminatedAt = _prestige.CulminatedAt;
            _prestige.RestoreState(saved, null);
            Assert.AreEqual(peak, _prestige.Peak, 1e-12);
            Assert.AreEqual(peakAt, _prestige.PeakAt);
            Assert.AreEqual(culminatedAt, _prestige.CulminatedAt);
            Assert.AreEqual(1, _prestige.Culminations);
            _prestige.RestoreState(new JsonObject(), null);
            Assert.AreEqual(-1, _prestige.PeakAt, "Una partida anterior a 0.0.88 mide desde la hora siguiente.");
            Assert.IsFalse(_prestige.Culminated);
            _prestige.RestoreState(saved, null);

            Assert.AreEqual(RegroupResult.Ok, Run(new RequestRegroupCommand()).Result);
            RegroupOutcome outcome = RegroupService.Execute(_game, cfg => GameComposition.CreateGame(cfg));
            Assert.IsTrue(outcome.Executed, outcome.Detail);
            try
            {
                PrestigeState fresh = outcome.Game.Context.Services.Get<PrestigeState>();
                Assert.AreEqual(-1, fresh.PeakAt, "Cada campaña mide su propio máximo.");
                Assert.IsFalse(fresh.Culminated);
                Assert.AreEqual(0, fresh.Culminations);
            }
            finally
            {
                outcome.Game.Dispose();
            }
        }

        // ---------------------------------------------------------------- Repliegue

        [Test]
        public void TheRegroupOpensANewCampaignWithTheServiceRecordAndTheDossiers()
        {
            Started();
            _eco.Base.Add(Dossiers, 3);
            Minutes(1);
            Assert.AreEqual(3, _prestige.Applied);
            Assert.AreEqual(1.03, _game.Context.Modifiers.Factor(StatKeys.IndustrySpeed), 1e-12);
            Merits();
            Count("cmb.infected", 9000);  // √9 = 3 → 9 expedientes
            _eco.Base.Add(_eco.Catalog.Require("res.scrap"), 50);
            double scrap = _eco.Base.Get(_eco.Catalog.Require("res.scrap"));

            RegroupOutcome refused = RegroupService.Execute(_game, cfg => GameComposition.CreateGame(cfg));
            Assert.IsFalse(refused.Executed);
            Assert.AreEqual(RegroupResult.NotRequested, refused.Result);
            Assert.AreEqual(1, CountLog(_game, "REPLIEGUE NO EJECUTADO"));

            Assert.AreEqual(RegroupResult.Ok, Run(new RequestRegroupCommand()).Result);
            ulong oldSeed = _game.Config.Seed;
            RegroupOutcome outcome = RegroupService.Execute(_game, cfg => GameComposition.CreateGame(cfg));
            Assert.IsTrue(outcome.Executed, outcome.Detail);
            GameManager next = outcome.Game;
            try
            {
                Assert.AreEqual(1, CountLog(_game, "REPLIEGUE ESTRATÉGICO EJECUTADO"));
                Assert.AreEqual(Precedence.Flash, _game.Log.FindLatestContaining("REPLIEGUE ESTRATÉGICO EJECUTADO").Precedence);
                Assert.AreEqual(1, _prestige.Campaign, "La campaña cerrada no cambia.");
                Assert.AreEqual(GameState.Running, next.State);
                Assert.AreEqual(RegroupService.SeedFor(oldSeed, 2), next.Config.Seed);
                Assert.AreNotEqual(oldSeed, next.Config.Seed);

                PrestigeState fresh = next.Context.Services.Get<PrestigeState>();
                EconomyState eco = next.Context.Services.Get<EconomyState>();
                Assert.AreEqual(2, fresh.Campaign);
                Assert.AreEqual(1, fresh.Regroups);
                Assert.AreEqual(9, fresh.TotalEarned);
                Assert.AreEqual(9, fresh.Best);
                Assert.AreEqual(6, fresh.TotalDays);
                Assert.AreEqual(1, fresh.Records.Count);
                Assert.AreEqual(1, fresh.Records[0].Campaign);
                Assert.AreEqual(9, fresh.Records[0].Earned);
                Assert.AreEqual(10, fresh.Records[0].Merits.Count);
                Assert.AreEqual(12, fresh.Held, 1e-12, "Los 3 archivados más los 9 ganados.");
                Assert.AreEqual(12, fresh.Inherited, 1e-12);
                Assert.AreEqual(1.12, next.Context.Modifiers.Factor(StatKeys.IndustrySpeed), 1e-12, "La bonificación ya rige al abrir.");
                Assert.AreEqual(1.24, next.Context.Modifiers.Factor(StatKeys.ResearchSpeed), 1e-12);
                Assert.AreEqual(0, next.Context.Counters.Get("prod.rounds"), "La campaña nueva empieza de cero.");
                Assert.AreNotEqual(scrap, eco.Base.Get(eco.Catalog.Require("res.scrap")), "Lo demás no se conserva.");
                Assert.AreEqual(0, fresh.Earned);

                next.Step(_tps);
                Assert.IsTrue(fresh.Started);
                LogEntry open = next.Log.FindLatestContaining("CAMPAÑA 2 ABIERTA");
                Assert.IsTrue(open.IsValid);
                StringAssert.Contains("1 REPLIEGUE, 9 EXPEDIENTES GANADOS EN 6 JORNADAS. RECIBIDOS 12 EXPEDIENTES", open.Message);
                StringAssert.Contains("CADENCIA DE LAS LÍNEAS +12 %", open.Message);
            }
            finally
            {
                next.Dispose();
            }
        }

        [Test]
        public void ChainedRegroupsKeepTheServiceRecordNewestFirst()
        {
            GameManager game = _game;
            var opened = new System.Collections.Generic.List<GameManager>();
            try
            {
                for (int campaign = 1; campaign <= 3; campaign++)
                {
                    game.Step(_tps);
                    game.Context.Counters.Add(PrestigeState.DaysCounter, 4 + campaign * 2);  // 3, 4, 5
                    game.Enqueue(new RequestRegroupCommand());
                    game.Step(1);
                    RegroupOutcome outcome = RegroupService.Execute(game, cfg => GameComposition.CreateGame(cfg));
                    Assert.IsTrue(outcome.Executed, outcome.Detail);
                    game = outcome.Game;
                    opened.Add(game);
                }

                PrestigeState s = game.Context.Services.Get<PrestigeState>();
                Assert.AreEqual(4, s.Campaign);
                Assert.AreEqual(new[] { 3, 2, 1 }, s.Records.Select(r => r.Campaign).ToArray());
                Assert.AreEqual(new[] { 5, 4, 3 }, s.Records.Select(r => r.Earned).ToArray());
                Assert.AreEqual(12, s.TotalEarned);
                Assert.AreEqual(5, s.Best);
                double milestones = game.Context.Services.Get<HonoursState>().TotalReward;
                Assert.AreEqual(12 + milestones, s.Held, 1e-12, "El archivo guarda lo valorado y lo que ingresaron los hitos del mando.");
                Assert.AreEqual(3, opened.Select(g => g.Config.Seed).Distinct().Count(), "Cada campaña con su semilla.");
            }
            finally
            {
                foreach (GameManager g in opened) g.Dispose();
            }
        }

        // ---------------------------------------------------------------- Bonificación

        [Test]
        public void TheArchiveBonusFollowsTheDossiersUpToItsCap()
        {
            Started();
            _eco.Base.Add(Dossiers, 80);
            Minutes(1);
            Assert.AreEqual(50, _prestige.Counted);
            Assert.AreEqual(1.5, _game.Context.Modifiers.Factor(StatKeys.IndustrySpeed), 1e-12);
            Assert.AreEqual(1.5, _game.Context.Modifiers.Factor(StatKeys.ManualSpeed), 1e-12);
            Assert.AreEqual(2.0, _game.Context.Modifiers.Factor(StatKeys.ResearchSpeed), 1e-12);
            StringAssert.Contains("ARCHIVO DE DOCTRINA: 50 EXPEDIENTES EN VIGOR", _game.Log.FindLatestContaining("ARCHIVO DE DOCTRINA").Message);
            _eco.Base.SetAmount(Dossiers, 0);
            Minutes(1);
            Assert.IsFalse(_game.Context.Modifiers.HasSource(PrestigeState.BonusSource));
            Assert.AreEqual(1, _game.Context.Modifiers.Factor(StatKeys.IndustrySpeed), 1e-12);
            Assert.AreEqual(1, CountLog(_game, "ARCHIVO DE DOCTRINA VACÍO"));
        }

        // ---------------------------------------------------------------- Guardado

        [Test]
        public void SaveAndLoadKeepTheServiceRecordTheRequestAndTheBonus()
        {
            Started();
            Merits();
            Assert.AreEqual(RegroupResult.Ok, Run(new RequestRegroupCommand()).Result);
            RegroupOutcome outcome = RegroupService.Execute(_game, cfg => GameComposition.CreateGame(cfg));
            Assert.IsTrue(outcome.Executed);
            _game.Dispose();
            _game = outcome.Game;
            Bind(_game);
            Minutes(1);
            Merits();
            Assert.AreEqual(RegroupResult.Ok, Run(new RequestRegroupCommand()).Result);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Regroup));
            Assert.AreEqual(1, CountLog(_game, "CAMPAÑA NUEVA ARCHIVADA TRAS EL REPLIEGUE"));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                Assert.AreEqual(_game.Config.Seed, load.Game.Config.Seed, "La semilla de la campaña sale del archivo.");
                TestGames.NoUpkeep(load.Game);
                PrestigeState copy = load.Game.Context.Services.Get<PrestigeState>();
                Assert.AreEqual(2, copy.Campaign);
                Assert.AreEqual(_prestige.TotalEarned, copy.TotalEarned);
                Assert.AreEqual(1, copy.Records.Count);
                Assert.AreEqual(_prestige.Records[0].Merits.Count, copy.Records[0].Merits.Count);
                Assert.AreEqual(_prestige.RequestedAt, copy.RequestedAt);
                Assert.AreEqual(_prestige.Deadline, copy.Deadline);
                Assert.AreEqual(_prestige.Applied, copy.Applied);
                Assert.IsTrue(load.Game.Context.Modifiers.HasSource(PrestigeState.BonusSource));
                Assert.AreEqual(_game.Context.Modifiers.Factor(StatKeys.IndustrySpeed), load.Game.Context.Modifiers.Factor(StatKeys.IndustrySpeed), 1e-12,
                    "La bonificación se rehace al cargar tal como regía al guardar.");
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(200);
                load.Game.Step(200L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                Assert.AreEqual(1, copy.Lapsed);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void ASaveFromBeforeThePrestigeStartsTheFirstCampaign()
        {
            Started();
            _eco.Base.Add(Dossiers, 4);
            Minutes(1);
            _prestige.RestoreState(new JsonObject(), null);
            Assert.IsFalse(_prestige.Started);
            Assert.AreEqual(1, _prestige.Campaign);
            Assert.AreEqual(0, _prestige.Records.Count);
            Assert.IsFalse(_prestige.Requested);
            Minutes(1);
            Assert.IsTrue(_prestige.Started);
            Assert.AreEqual(4, _prestige.Applied, "Los expedientes en archivo rigen igual.");
            var records = new JsonArray();
            for (int i = 0; i < 15; i++) records.Add(new JsonObject().Set("c", 15 - i).Set("d", 5).Set("e", 2));
            _prestige.RestoreState(new JsonObject().Set("regroups", 15).Set("records", records), null);
            Assert.AreEqual(12, _prestige.Records.Count, "La hoja de servicios guarda doce campañas.");
            Assert.AreEqual(16, _prestige.Campaign);
        }

        // ---------------------------------------------------------------- Presentación

        [Test]
        public void TheArchiveTabShowsTheRegroupPanelAndQueuesOrders()
        {
            Started();
            var cc = new CommandCenterModel();
            cc.Tabs.Refresh(null);
            Assert.IsTrue(cc.Tabs.Select(CommandTab.Archive));
            ulong hash = _game.ComputeStateHash();
            cc.RefreshSlow(_game, null, null);
            Assert.AreEqual(hash, _game.ComputeStateHash(), "La pestaña solo lee.");
            PrestigeModel m = cc.Prestige;
            Assert.IsTrue(m.Available);
            StringAssert.Contains("CAMPAÑA 1", m.CampaignText);
            Assert.AreEqual(10, m.Merits.Count);
            Assert.IsFalse(m.Authorized);
            StringAssert.Contains("REPLIEGUE NO AUTORIZADO", m.GateText);
            Assert.IsFalse(m.CanRequest);
            Assert.IsFalse(m.CanConfirm);
            StringAssert.Contains("PRIMERA CAMPAÑA", m.ServiceText);

            Assert.AreEqual(string.Empty, m.PeakText, "Sin medición horaria aún.");
            Merits();
            cc.RefreshSlow(_game, null, null);
            Assert.IsTrue(m.Authorized);
            Assert.IsTrue(m.CanRequest);
            StringAssert.Contains("VALORACIÓN: 6 EXPEDIENTES", m.ValuationText);
            StringAssert.Contains("+3", m.Merits.First(r => r.Id == "prs.merit.rounds").ScoreText);
            StringAssert.Contains("TRAS EL REPLIEGUE: 7 EXPEDIENTES EN ARCHIVO (6 DE LA VALORACIÓN, 1 DE HITOS DEL MANDO)", m.NextText);
            ToHour();
            cc.RefreshSlow(_game, null, null);
            StringAssert.StartsWith("MÁXIMO DE LA CAMPAÑA: 6 EXPEDIENTES A LAS D+0 ", m.PeakText);
            StringAssert.EndsWith("VALORACIÓN EN ASCENSO", m.PeakText);
            Assert.AreEqual(1f, m.Fill, 1e-6, "En su máximo la barra está llena.");
            Assert.IsFalse(m.Culminated);
            Count("cmb.sector.falls", 1);
            ToHour();
            cc.RefreshSlow(_game, null, null);
            Assert.IsTrue(m.Culminated);
            StringAssert.StartsWith("PUNTO CULMINANTE REBASADO D+0 ", m.PeakText);
            StringAssert.Contains("MÁXIMO DE 6 EXPEDIENTES", m.PeakText);
            Assert.AreEqual(4 / 6.0, m.Fill, 1e-6, "La barra mide la valoración contra el máximo de la campaña.");
            Assert.IsNotNull(PrestigeModel.Request(_game));
            _game.Step(1);
            cc.RefreshSlow(_game, null, null);
            Assert.IsTrue(m.Requested);
            Assert.IsTrue(m.CanConfirm);
            Assert.IsTrue(m.CanWithdraw);
            StringAssert.Contains("CONFIRME ANTES DE", m.RequestText);
            Assert.IsTrue(m.Journal.Count > 0);
            Assert.IsNotNull(PrestigeModel.Withdraw(_game));
            _game.Step(1);
            cc.RefreshSlow(_game, null, null);
            Assert.IsFalse(m.Requested);
            Assert.IsFalse(m.CanConfirm);
        }

        [Test]
        public void TheRegroupPanelKeepsWhatItComposedUntilTheArchiveChanges()
        {
            Started();
            var model = new PrestigeModel();
            model.Refresh(_game);
            string archive = model.ArchiveText, campaign = model.CampaignText;
            model.Refresh(_game);
            Assert.AreSame(archive, model.ArchiveText, "Sin ciclo ni orden de por medio, el panel conserva lo que compuso.");
            Assert.AreSame(campaign, model.CampaignText);

            // Los expedientes en archivo cambian fuera del minuto: el panel los cuenta.
            _eco.Base.SetAmount(Dossiers, 3);
            model.Refresh(_game);
            StringAssert.StartsWith("EN ARCHIVO: 3 EXPEDIENTES DE DOCTRINA", model.ArchiveText);

            // El máximo y el punto culminante cambian fuera de un ciclo (una partida restaurada encima): el panel los sigue.
            Merits();
            ToHour();
            Count("cmb.sector.falls", 1);
            ToHour();
            Assert.IsTrue(_prestige.Culminated);
            model.Refresh(_game);
            Assert.IsTrue(model.Culminated);
            StringAssert.StartsWith("PUNTO CULMINANTE REBASADO ", model.PeakText);
            JsonObject saved = _prestige.CaptureState();
            saved.Set("cul", -1L);
            _prestige.RestoreState(JsonReader.ParseObject(JsonWriter.Write(saved)), null);
            Assert.IsFalse(_prestige.Culminated);
            model.Refresh(_game);
            Assert.IsFalse(model.Culminated);
            StringAssert.StartsWith("MÁXIMO DE LA CAMPAÑA: " + _prestige.PeakEarned + " EXPEDIENTES A LAS ", model.PeakText);
            Assert.Less(_prestige.PeakEarned, 7);
            saved.Set("pk", 7.0);
            _prestige.RestoreState(JsonReader.ParseObject(JsonWriter.Write(saved)), null);
            model.Refresh(_game);
            StringAssert.StartsWith("MÁXIMO DE LA CAMPAÑA: 7 EXPEDIENTES A LAS ", model.PeakText);
            saved.Set("pka", 3L);
            _prestige.RestoreState(JsonReader.ParseObject(JsonWriter.Write(saved)), null);
            model.Refresh(_game);
            Assert.AreEqual("MÁXIMO DE LA CAMPAÑA: 7 EXPEDIENTES A LAS " + PrestigeState.Clock(3) + " · VALORACIÓN EN RETROCESO", model.PeakText, "Solo cambia la hora del máximo.");

            // Lo que la junta de recompensas ingresará al repliegue cambia fuera de un ciclo: el panel lo cuenta.
            var honours = _game.Context.Services.Get<HonoursState>();
            double dividend = _prestige.Dividend(_game.Context.Services.All);
            string next = model.NextText;
            JsonObject h = JsonReader.ParseObject(JsonWriter.Write(honours.CaptureState()));
            JsonArray ms = h.GetArray("milestones", true);
            for (int i = 0; i < ms.Count; i++) ms[i].AsObject().Set("past", 1e9);
            honours.RestoreState(h, new Core.Persistence.RestoreContext(_game.Context));
            Assert.Greater(_prestige.Dividend(_game.Context.Services.All), dividend);
            model.Refresh(_game);
            Assert.AreNotEqual(next, model.NextText);
            StringAssert.Contains(" DE HITOS DEL MANDO", model.NextText);
        }
    }
}
