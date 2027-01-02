using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;
using Retaguardia.Core.Trends;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Logistics;
using Retaguardia.Presentation;
using Retaguardia.Progression.Prestige;
using Retaguardia.SaveSystem;
using Retaguardia.Simulation.Records;

namespace Retaguardia.Tests.EditMode
{
    /// <summary>Registro de campaña (0.0.80): catálogo records.json, cifras, jornadas, marcas, rachas, legado y modo de ARCHIVO.</summary>
    public sealed class RecordTests
    {
        private static GameCatalog _catalog;

        private static GameCatalog Catalog => _catalog ?? (_catalog = GameCatalog.Load(new DirectoryCatalogSource(CatalogLocator.FindDirectory())));

        // ------------------------------------------------------------ Banco sintético

        private static RecordDefinition Def(string id, string abbr, RecordMode mode, TrendGroup group, params string[] gauges)
        {
            var d = new RecordDefinition { Id = id, Name = abbr, Abbreviation = abbr, Mode = mode, Group = group, Unit = "U", Description = "PRUEBA." };
            foreach (string g in gauges) d.AddGauge(g);
            return d;
        }

        private sealed class Bench
        {
            public double Rounds;
            public double Lost;
            public double Load = 0.5;
            public double Air;
            public readonly GaugeRegistry Gauges = new GaugeRegistry();
            public RecordState State;
            public long Minute = 360;

            public Bench()
            {
                Gauges.Register("t.rounds", () => Rounds);
                Gauges.Register("t.lost", () => Lost);
                Gauges.Register("t.load", () => Load);
                Gauges.Register("t.air", () => Air);
                RecordDefinition rounds = Def("rec.t.rounds", "MUN", RecordMode.Total, TrendGroup.Industry, "t.rounds", "t.air");
                rounds.Headline = true;
                RecordDefinition lost = Def("rec.t.lost", "PERD", RecordMode.Total, TrendGroup.Logistics, "t.lost");
                lost.Headline = true;
                lost.Adverse = true;
                RecordDefinition peak = Def("rec.t.peak", "RED", RecordMode.Peak, TrendGroup.Industry, "t.load");
                peak.Scale = 100;
                RecordDefinition low = Def("rec.t.low", "MIN", RecordMode.Low, TrendGroup.Industry, "t.load");
                low.Scale = 100;
                RecordDefinition clean = Def("rec.t.clean", "LIMP", RecordMode.Streak, TrendGroup.Logistics, "t.lost");
                RecordDefinition time = Def("rec.t.time", "TIEMPO", RecordMode.Elapsed, TrendGroup.Rear);
                time.Headline = true;
                State = new RecordState(new RecordCatalog(new[] { rounds, peak, low, lost, clean, time }), Gauges, 360);
                State.Resolve();
            }

            /// <summary>Avanza minuto a minuto hasta <paramref name="until"/>; devuelve los partes emitidos.</summary>
            public List<string> RunTo(long until, Action<long> each = null)
            {
                var reports = new List<string>();
                while (Minute <= until)
                {
                    each?.Invoke(Minute);
                    string r = State.Advance(Minute, (int)(Minute / 1440));
                    if (r.Length > 0) reports.Add(r);
                    Minute++;
                }

                return reports;
            }
        }

        // ------------------------------------------------------------ Catálogo

        [Test]
        public void TheCatalogCoversTheFiveSectionsWithTheRoadmapFigures()
        {
            RecordCatalog c = Catalog.Records;
            Assert.IsTrue(Catalog.HasRecords);
            Assert.AreEqual(29, c.Count);
            CollectionAssert.AreEquivalent(new[] { "rec.ind.rounds", "rec.log.tonnes", "rec.log.hit", "rec.cmb.casualties", "rec.rear.time" }, c.Headlines.Select(d => d.Id));
            foreach (TrendGroup g in Enum.GetValues(typeof(TrendGroup))) Assert.IsTrue(c.All.Any(d => d.Group == g), g.ToString());
            for (int i = 1; i < c.Count; i++)
                Assert.IsTrue(c.All[i - 1].Group < c.All[i].Group || (c.All[i - 1].Group == c.All[i].Group && c.All[i - 1].Order <= c.All[i].Order), "Orden por sección y orden.");
            RecordDefinition tonnes = c.Get("rec.log.tonnes");
            CollectionAssert.AreEqual(new[] { "counter:log.delivered.kg", "counter:log.air.kg" }, tonnes.Gauges.ToArray());
            Assert.AreEqual(0.001, tonnes.Scale, 1e-12);
            Assert.AreEqual(3, c.Get("rec.cmb.casualties").Gauges.Count, "Muertos, heridos y evacuados.");
            Assert.IsTrue(c.Get("rec.cmb.casualties").Adverse);
            Assert.AreEqual(RecordMode.Elapsed, c.Get("rec.rear.time").Mode);
            Assert.AreEqual(RecordMode.Streak, c.Get("rec.log.clean").Mode);
            Assert.LessOrEqual(c.LedgerColumns.Count, 8);
            Assert.IsTrue(c.LedgerColumns.All(d => d.Mode == RecordMode.Total));
            Assert.AreEqual(8, c.LedgerColumns.Count);
            Assert.IsTrue(c.All.All(d => d.Abbreviation.Length <= 6));
        }

        [Test]
        public void TheValidatorRejectsMalformedFigures()
        {
            void Expect(string fragment, Action<List<JsonObject>> mutate)
            {
                var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
                JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Records));
                List<JsonObject> entries = doc.GetArray("entries").Items.Select(v => v.AsObject()).ToList();
                mutate(entries);
                src.Set(CatalogDocuments.Records, JsonWriter.Write(doc));
                var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
                StringAssert.Contains(fragment, ex.Message);
            }

            JsonObject ById(List<JsonObject> e, string id) => e.First(o => o.GetString("id") == id);
            JsonArray Gauges(params string[] keys)
            {
                var a = new JsonArray();
                foreach (string k in keys) a.Add(k);
                return a;
            }

            Expect("se toman de contadores de campaña", e => ById(e, "rec.ind.rounds").Set("gauges", Gauges("ind.power.load")));
            Expect("se toma de un indicador de nivel", e => ById(e, "rec.ind.power").Set("gauges", Gauges("counter:prod.rounds")));
            Expect("un solo indicador", e => ById(e, "rec.cmb.men").Set("gauges", Gauges("cmb.men", "cmb.integrity.worst")));
            Expect("el tiempo sostenido no lleva indicador", e => ById(e, "rec.rear.time").Set("gauges", Gauges("counter:cal.days")));
            Expect("falta el indicador", e => ById(e, "rec.cmb.kia").Set("gauges", new JsonArray()));
            Expect("indicador repetido", e => ById(e, "rec.cmb.casualties").Set("gauges", Gauges("counter:cmb.kia", "counter:cmb.kia")));
            Expect("familia de indicadores desconocida", e => ById(e, "rec.cmb.kia").Set("gauges", Gauges("log:cmb.kia")));
            Expect("abreviatura repetida", e => ById(e, "rec.cmb.kia").Set("abbr", "MUN."));
            Expect("abreviatura de más de 6", e => ById(e, "rec.cmb.kia").Set("abbr", "MUERTOS"));
            Expect("falta la descripción", e => ById(e, "rec.cmb.kia").Remove("description"));
            Expect("cifras de cabecera", e => e.ForEach(o => o.Set("headline", false)));
            Expect("una racha no va en la cabecera", e => ById(e, "rec.log.clean").Set("headline", true));
            Expect("solo un acumulado va en el diario", e => ById(e, "rec.cmb.worst").Set("ledger", true));
            Expect("la sección Command no tiene cifras", e => e.Where(o => o.GetString("group") == "Command").ToList().ForEach(o => o.Set("group", "Rear")));
            Expect("columnas en el diario", e => e.Where(o => o.GetString("mode") == "Total").ToList().ForEach(o => o.Set("ledger", true)));
        }

        // ------------------------------------------------------------ Jornadas, marcas y rachas

        [Test]
        public void TheDayCloseLedgersTheDayAndReportsTheHeadlinesAndNewRecords()
        {
            var b = new Bench();
            List<string> reports = b.RunTo(1439, m => b.Rounds += 2);
            Assert.IsTrue(b.State.Armed);
            Assert.IsFalse(b.State.DayPartial, "Abierto en el inicio de operaciones: jornada completa.");
            Assert.AreEqual(0, reports.Count);
            RecordLine rounds = b.State.LineOf("rec.t.rounds");
            Assert.AreEqual(b.Rounds, rounds.Value, 1e-9);
            Assert.AreEqual(b.Rounds - 2, b.State.Today(rounds), 1e-9, "La lectura de apertura ya contaba el primer minuto.");

            reports = b.RunTo(1440, m => b.Rounds += 2);
            Assert.AreEqual(1, reports.Count);
            StringAssert.StartsWith("PARTE DE CAMPAÑA DE LA JORNADA D+0: MUN ", reports[0]);
            StringAssert.Contains("PERD 0 U", reports[0]);
            StringAssert.Contains("EN CAMPAÑA: ", reports[0]);
            StringAssert.Contains("18 H SOSTENIDAS", reports[0]);
            StringAssert.DoesNotContain("NUEVA MARCA", reports[0], "La primera jornada no bate marca: la fija.");
            Assert.AreEqual(1, b.State.Ledger.Count);
            Assert.AreEqual(0, b.State.Ledger[0].Day);
            Assert.AreEqual(1080 * 2, b.State.Ledger[0].Value(rounds.Definition.Index), 1e-9, "De 06:00 a 00:00, dos por minuto.");
            Assert.AreEqual(18, b.State.Ledger[0].Value(b.State.LineOf("rec.t.time").Definition.Index), 1e-9);
            Assert.IsTrue(rounds.HasBest);
            Assert.AreEqual(0, rounds.BestDay);
            Assert.IsFalse(b.State.LineOf("rec.t.lost").HasBest, "Una cifra adversa sin registro no tiene peor jornada.");

            reports = b.RunTo(2880, m => b.Rounds += 3);
            Assert.AreEqual(1, reports.Count);
            Assert.AreEqual(1440 * 3, b.State.Ledger[1].Value(rounds.Definition.Index), 1e-9);
            StringAssert.Contains("NUEVA MARCA DE UNA JORNADA EN MUN: 4320 U (ANTES 2160 U, D+0).", reports[0]);
            Assert.AreEqual(1, rounds.BestDay);
            Assert.AreEqual(1, b.State.LastBroken.Count);
            Assert.AreEqual((2160 + 4320) / 2.0, b.State.Average(rounds), 1e-9);
            Assert.AreEqual(2, b.State.ClosedDays);
            Assert.AreEqual(2, b.State.Day);
            b.Air = 7;
            b.RunTo(2881);
            Assert.AreEqual(b.Rounds + 7, rounds.Value, 1e-9, "Una cifra suma todos sus indicadores.");
        }

        [Test]
        public void StreaksCountCleanClosedDaysAndPeaksAndLowsKeepTheirTime()
        {
            var b = new Bench();
            b.RunTo(1440 * 3, m =>
            {
                b.Load = m == 2000 ? 0.95 : m == 3000 ? 0.12 : 0.5;
                if (m == 1440 * 2 + 600) b.Lost += 100;
            });
            RecordLine clean = b.State.LineOf("rec.t.clean");
            Assert.AreEqual(0, clean.Streak, "D+2 tuvo pérdidas: racha cortada.");
            Assert.AreEqual(2, clean.LongestStreak);
            Assert.AreEqual(1, clean.LongestEndDay);
            b.RunTo(1440 * 5);
            Assert.AreEqual(2, clean.Streak);
            Assert.AreEqual(2, clean.LongestStreak, "Igualar la racha más larga no la mueve.");
            Assert.AreEqual(1, clean.LongestEndDay);

            RecordLine peak = b.State.LineOf("rec.t.peak"), low = b.State.LineOf("rec.t.low");
            Assert.AreEqual(95, peak.Extreme, 1e-9);
            Assert.AreEqual(2000, peak.ExtremeMinute, "Medido en el minuto múltiplo de 10.");
            Assert.AreEqual(12, low.Extreme, 1e-9);
            Assert.AreEqual(3000, low.ExtremeMinute);
            Assert.AreEqual(95, b.State.Ledger[1].Value(peak.Definition.Index), 1e-9, "Máximo de D+1.");
            Assert.AreEqual(50, b.State.Ledger[0].Value(peak.Definition.Index), 1e-9);
            Assert.AreEqual(12, b.State.Ledger[2].Value(low.Definition.Index), 1e-9);

            RecordLine lost = b.State.LineOf("rec.t.lost");
            Assert.IsTrue(lost.HasBest);
            Assert.AreEqual(100, lost.Best, 1e-9, "Peor jornada de una cifra adversa.");
            Assert.AreEqual(2, lost.BestDay);
            Assert.AreEqual(5 * 24 - 6, b.State.LineOf("rec.t.time").Value, 1e-9);
        }

        [Test]
        public void ARegisterOpenedMidDayMeasuresThatDayInPartAndTheLedgerKeepsThirtyDays()
        {
            var b = new Bench { Minute = 1440 * 4 + 700 };
            b.Rounds = 5000;
            b.RunTo(1440 * 5);
            Assert.AreEqual(1, b.State.Ledger.Count);
            Assert.IsTrue(b.State.Ledger[0].Partial);
            Assert.AreEqual(0, b.State.Ledger[0].Value(0), 1e-9, "Lo acumulado antes de abrir no cuenta como jornada.");
            StringAssert.Contains("(MEDIDA EN PARTE)", b.State.LastReport);
            Assert.IsFalse(b.State.DayPartial);
            b.RunTo(1440 * 40, m => b.Rounds += 1);
            Assert.AreEqual(RecordState.LedgerDays, b.State.Ledger.Count);
            Assert.AreEqual(39, b.State.Ledger[RecordState.LedgerDays - 1].Day);
            Assert.AreEqual(10, b.State.Ledger[0].Day);
            Assert.AreEqual(36, b.State.ClosedDays);
        }

        [Test]
        public void TheStateSurvivesSaveAndRestoreWithTheSameHash()
        {
            var b = new Bench();
            b.RunTo(1440 * 3 + 77, m =>
            {
                b.Rounds += m % 7;
                b.Load = 0.3 + (m % 50) / 100.0;
                if (m % 900 == 0) b.Lost += 3;
            });
            JsonObject saved = JsonReader.ParseObject(JsonWriter.Write(b.State.CaptureState()));
            var copy = new Bench();
            RestoreContext context = Context();
            copy.State.RestoreState(saved, context);
            Assert.AreEqual(0, context.Warnings.Count, string.Join(" | ", context.Warnings));
            Assert.AreEqual(Hash(b.State), Hash(copy.State));
            copy.Rounds = b.Rounds;
            copy.Lost = b.Lost;
            copy.Load = b.Load;
            copy.Minute = b.Minute;
            b.RunTo(1440 * 6, m => b.Rounds += 4);
            copy.RunTo(1440 * 6, m => copy.Rounds += 4);
            Assert.AreEqual(Hash(b.State), Hash(copy.State), "Misma evolución tras restaurar.");
            Assert.AreEqual(b.State.LastReport, copy.State.LastReport);

            JsonObject damaged = JsonReader.ParseObject(JsonWriter.Write(b.State.CaptureState()));
            damaged.GetArray("lines").Add(new JsonObject().Set("id", "rec.t.retired"));
            JsonObject day = damaged.GetArray("ledger")[0].AsObject();
            day.Set("v", day.GetString("v").Replace(",", ",x", StringComparison.Ordinal));
            var third = new Bench();
            context = Context();
            third.State.RestoreState(damaged, context);
            Assert.AreEqual(2, context.Warnings.Count, string.Join(" | ", context.Warnings));
            StringAssert.Contains("rec.t.retired", context.Warnings[0]);
            Assert.IsTrue(double.IsNaN(third.State.Ledger[0].Value(1)), "Una cifra ilegible queda en blanco.");
        }

        [Test]
        public void TheLegacyCarriesTotalsAndBestDaysToTheNextCampaign()
        {
            var b = new Bench();
            b.RunTo(1440 * 2 + 30, m => b.Rounds += 5);
            JsonObject carry = JsonReader.ParseObject(JsonWriter.Write(b.State.CaptureLegacy()));
            var next = new Bench();
            next.State.ApplyLegacy(carry);
            Assert.AreEqual(2, next.State.Campaign);
            Assert.AreEqual(1, next.State.History.Count);
            RecordCampaign first = next.State.History[0];
            Assert.AreEqual(1, first.Campaign);
            Assert.AreEqual(2, first.Days);
            Assert.AreEqual(b.Rounds, first.Total("rec.t.rounds"), 1e-9);
            Assert.AreEqual(b.State.LineOf("rec.t.time").Value, first.Hours, 1e-9);
            Assert.AreEqual(b.Rounds, next.State.PastTotal("rec.t.rounds"), 1e-9);
            Assert.AreEqual(2, next.State.PastDays);
            Assert.IsTrue(next.State.PastMark("rec.t.rounds", out RecordMark mark));
            Assert.AreEqual(7200, mark.Value, 1e-9);
            Assert.AreEqual(1, mark.Campaign);

            List<string> reports = next.RunTo(1440, m => next.Rounds += 4);
            Assert.AreEqual(1, reports.Count);
            StringAssert.DoesNotContain("NUEVA MARCA", reports[0], "4 320 no supera la mejor jornada de la campaña 1.");
            reports = next.RunTo(2880, m => next.Rounds += 6);
            StringAssert.Contains("NUEVA MARCA DE UNA JORNADA EN MUN: 8640 U (ANTES 4320 U, D+0), LA MEJOR DE TODAS LAS CAMPAÑAS.", reports[0]);

            JsonObject again = next.State.CaptureLegacy();
            var third = new Bench();
            third.State.ApplyLegacy(again);
            Assert.AreEqual(3, third.State.Campaign);
            Assert.AreEqual(2, third.State.History.Count);
            Assert.AreEqual(2, third.State.History[0].Campaign, "La más reciente primero.");
            Assert.AreEqual(b.Rounds + next.Rounds, third.State.PastTotal("rec.t.rounds"), 1e-9);
            Assert.AreEqual(4, third.State.PastDays);
            Assert.IsTrue(third.State.PastMark("rec.t.rounds", out mark));
            Assert.AreEqual(2, mark.Campaign);
        }

        [Test]
        public void FiguresWithoutAGaugeStayBlank()
        {
            var g = new GaugeRegistry();
            var state = new RecordState(new RecordCatalog(new[] { Def("rec.t.none", "NADA", RecordMode.Total, TrendGroup.Industry, "t.none") }), g, 360);
            state.Resolve();
            CollectionAssert.AreEqual(new[] { "rec.t.none" }, state.Unresolved.ToArray());
            state.Advance(360, 0);
            Assert.IsFalse(state.Lines[0].HasValue);
            Assert.AreEqual(0, state.Lines[0].Value);
        }

        [Test]
        public void TheFormattingIsSeriousAndCompact()
        {
            RecordDefinition t = Catalog.Records.Get("rec.log.tonnes");
            Assert.AreEqual("12.5 T", RecordState.Text(t, 12.46));
            Assert.AreEqual("1.2 M CART.", RecordState.Text(Catalog.Records.Get("rec.ind.rounds"), 1234567));
            Assert.AreEqual("9999 CART.", RecordState.Text(Catalog.Records.Get("rec.ind.rounds"), 9999));
            Assert.AreEqual("95 %", RecordState.Text(Catalog.Records.Get("rec.ind.power"), 95.2));
            Assert.AreEqual("3 D 07 H", RecordState.Hours(79.5));
            Assert.AreEqual("6 H", RecordState.Hours(6));
            Assert.AreEqual("—", RecordState.Number(double.NaN, 0));
            Assert.AreEqual("06:00", CampaignRecordModel.Clock(360));
            Assert.AreEqual("23:59", CampaignRecordModel.Clock(1440 * 3 + 1439));
        }

        // ------------------------------------------------------------ Partida compuesta

        [Test]
        public void TheComposedGameMatchesTheCountersReportsAtMidnightAndKeepsTheHashAcrossALoad()
        {
            GameManager g = GameComposition.CreateGame(TestGames.Config(), null, Catalog);
            try
            {
                g.Start();
                RecordState st = g.Context.Services.Get<RecordState>();
                Assert.IsTrue(st.Resolved);
                Assert.AreEqual(0, st.Unresolved.Count, string.Join(", ", st.Unresolved));
                Assert.AreEqual(1, st.Campaign);
                int tps = g.Config.TicksPerSecond;
                g.Step(1080L * tps - 1);
                Assert.AreEqual(0, st.Reports, "A las 23:59 aún no hay parte.");
                g.Step(1);
                Assert.AreEqual(1, st.Reports);
                Assert.AreEqual(1, st.Day);
                Assert.AreEqual(1, CountLog(g, "PARTE DE CAMPAÑA DE LA JORNADA D+0"));
                for (int i = 0; i < st.Lines.Count; i++)
                {
                    RecordLine line = st.Lines[i];
                    if (line.Definition.Mode != RecordMode.Total) continue;
                    double expect = 0;
                    foreach (string key in line.Definition.Gauges) expect += g.Context.Counters.Get(key.Substring(GaugeKeys.Counter.Length));
                    Assert.AreEqual(expect * line.Definition.Scale, line.Value, 1e-6, line.Definition.Id);
                    Assert.LessOrEqual(st.Ledger[0].Value(i), line.Value + 1e-9, line.Definition.Id);
                }

                Assert.AreEqual(18, st.LineOf("rec.rear.time").Value, 1e-9);
                Assert.Greater(st.LineOf("rec.cmb.men").Extreme, 0, "Hombres en línea medidos.");

                var model = new CampaignRecordModel();
                model.Refresh(g);
                Assert.IsFalse(model.Available, "Apagado no recompone.");
                model.Active = true;
                model.Refresh(g);
                Assert.IsTrue(model.Available);
                Assert.AreEqual(Catalog.Records.Headlines.Count, model.Cards.Count);
                Assert.AreEqual(5, model.Blocks.Count);
                Assert.AreEqual(3, model.Ledger.Count, "En curso, D+0 y media.");
                Assert.AreEqual("D+0", model.Ledger[1].Label);
                Assert.AreEqual(1, model.History.Count, "Sin campañas cerradas, solo la en curso.");
                StringAssert.StartsWith("CAMPAÑA 1 · JORNADA D+1 · 18 H SOSTENIDAS · 1 JORNADAS CERRADAS", model.HeaderText);
                StringAssert.StartsWith("PARTE DE CAMPAÑA DE LA JORNADA D+0", model.ReportText);
                int version = model.Version;
                model.Refresh(g);
                Assert.AreEqual(version, model.Version, "Sin cambio de revisión no recompone.");

                g.Step(53L * tps + 7);
                var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                Assert.IsTrue(saves.Save(g, SaveReason.Manual));
                LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg, null, Catalog), TestGames.Config());
                try
                {
                    Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                    Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                    Assert.AreEqual(g.ComputeStateHash(), load.Game.ComputeStateHash());
                    g.Step(1440L * tps);
                    load.Game.Step(1440L * tps);
                    Assert.AreEqual(g.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                    RecordState copy = load.Game.Context.Services.Get<RecordState>();
                    Assert.AreEqual(2, copy.Reports);
                    Assert.AreEqual(st.LastReport, copy.LastReport);
                }
                finally
                {
                    load.Game?.Dispose();
                }
            }
            finally
            {
                g.Dispose();
            }
        }

        [Test]
        public void TheRegroupMovesTheCampaignToTheHistoricalSheet()
        {
            GameManager g = GameComposition.CreateGame(TestGames.Config(), null, Catalog);
            GameManager next = null;
            try
            {
                g.Start();
                int tps = g.Config.TicksPerSecond;
                g.Step(1081L * tps);
                RecordState st = g.Context.Services.Get<RecordState>();
                g.Context.Counters.Add(PrestigeState.DaysCounter, 6);
                g.Context.Counters.Add("prod.rounds", 45000);
                g.Step(1L * tps);
                double rounds = st.LineOf("rec.ind.rounds").Value;
                var request = new RequestRegroupCommand();
                g.Enqueue(request);
                g.Step(1);
                Assert.AreEqual(RegroupResult.Ok, request.Result);
                RegroupOutcome outcome = RegroupService.Execute(g, cfg => GameComposition.CreateGame(cfg, null, Catalog));
                Assert.IsTrue(outcome.Executed, outcome.Detail);
                next = outcome.Game;
                RecordState fresh = next.Context.Services.Get<RecordState>();
                Assert.AreEqual(2, fresh.Campaign, "El número lo da el repliegue estratégico.");
                Assert.AreEqual(1, fresh.History.Count);
                Assert.AreEqual(1, fresh.History[0].Campaign);
                Assert.AreEqual(1, fresh.History[0].Days);
                Assert.AreEqual(rounds, fresh.History[0].Total("rec.ind.rounds"), 1e-6);
                Assert.AreEqual(rounds, fresh.PastTotal("rec.ind.rounds"), 1e-6);
                Assert.AreEqual(0, fresh.ClosedDays);

                next.Step(5L * tps);
                Assert.IsTrue(fresh.Armed);
                var model = new CampaignRecordModel { Active = true };
                model.Refresh(next);
                Assert.AreEqual(3, model.History.Count, "En curso, campaña 1 y total.");
                Assert.AreEqual("CAMPAÑA 2 (EN CURSO)", model.History[0].Label);
                Assert.AreEqual("CAMPAÑA 1", model.History[1].Label);
                Assert.AreEqual("TODAS LAS CAMPAÑAS", model.History[2].Label);
                Assert.AreEqual("1", model.History[2].Cells[0]);
            }
            finally
            {
                next?.Dispose();
                g.Dispose();
            }
        }

        [Test]
        public void AConvoyCountsAsHitOnlyOnceWhateverItLoses()
        {
            Assert.AreEqual("log.convoys.hit", LogisticsCounters.ConvoysHit);
            RecordDefinition hit = Catalog.Records.Get("rec.log.hit");
            CollectionAssert.Contains(hit.Gauges.ToArray(), "counter:" + LogisticsCounters.ConvoysHit);
            CollectionAssert.Contains(hit.Gauges.ToArray(), "counter:log.air.lost");
            Assert.IsTrue(hit.Adverse && hit.Headline);
        }

        private static RestoreContext Context()
        {
            GameConfig config = new GameConfig().Freeze();
            var calendar = new CampaignCalendar(10, 60, config.CampaignStart, 6, 19);
            var scheduler = new SystemScheduler();
            return new RestoreContext(new SimulationContext(config, new MilitaryLog(64, 0), calendar, new ManualClock(), scheduler));
        }

        private static ulong Hash(RecordState s)
        {
            var h = new StateHasher();
            s.WriteStateHash(h);
            return h.Value;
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
    }
}
