using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Json;
using Retaguardia.Core.Trends;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;
using Retaguardia.Simulation.Trends;

namespace Retaguardia.Tests.EditMode
{
    /// <summary>Registrador de tendencias, catálogo trends.json y pestaña TENDENCIAS (0.0.74).</summary>
    public sealed class TrendTests
    {
        private static GameCatalog _catalog;

        private static GameCatalog Catalog => _catalog ?? (_catalog = GameCatalog.Load(new DirectoryCatalogSource(CatalogLocator.FindDirectory())));

        private static InMemoryCatalogSource ProjectCopy() => new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));

        // ------------------------------------------------------------ Apoyos sintéticos

        private static TrendDefinition Res(string id, string abbr, int interval, int samples, int fit) =>
            new TrendDefinition { Id = id, Kind = TrendKind.Resolution, Name = abbr, Abbreviation = abbr, IntervalMinutes = interval, Samples = samples, FitSamples = fit, Description = "PRUEBA." };

        private static TrendDefinition Ser(string id, string abbr, string gauge, TrendMode mode = TrendMode.Level, TrendGroup group = TrendGroup.Industry) =>
            new TrendDefinition { Id = id, Kind = TrendKind.Series, Name = abbr, Abbreviation = abbr, Gauge = gauge, Mode = mode, Group = group, Unit = "U", Description = "PRUEBA." };

        private sealed class Bench
        {
            public double Fuel = 1000;
            public double Rounds;
            public readonly GaugeRegistry Gauges = new GaugeRegistry();
            public TrendState State;

            public Bench(params TrendDefinition[] extra)
            {
                Gauges.Register("t.fuel", () => Fuel);
                Gauges.Register("t.rounds", () => Rounds);
                var defs = new List<TrendDefinition>
                {
                    Res("trd.res.fine", "F", 10, 12, 4),
                    Res("trd.res.coarse", "C", 60, 6, 3),
                };
                defs.AddRange(extra);
                State = new TrendState(new TrendCatalog(defs), Gauges);
                State.Resolve();
            }
        }

        private static Bench FuelBench()
        {
            TrendDefinition fuel = Ser("trd.t.fuel", "FUEL", "t.fuel");
            fuel.HasWarnBelow = true;
            fuel.WarnBelow = 300;
            TrendDefinition rate = Ser("trd.t.rounds", "RDS", "t.rounds", TrendMode.Rate, TrendGroup.Logistics);
            rate.Unit = "CART./H";
            return new Bench(fuel, rate);
        }

        // ------------------------------------------------------------ Catálogo

        [Test]
        public void TheCatalogDefinesTwoResolutionsAndSeriesInEveryArea()
        {
            TrendCatalog c = Catalog.Trends;
            Assert.IsTrue(Catalog.HasTrends);
            Assert.AreEqual(2, c.Resolutions.Count);
            Assert.AreEqual("trd.res.tactical", c.Resolutions[0].Id, "Ordenadas de la más fina a la más gruesa.");
            Assert.AreEqual(10, c.Resolutions[0].IntervalMinutes);
            Assert.AreEqual(24 * 60, c.Resolutions[0].SpanMinutes, "La táctica cubre una jornada.");
            Assert.AreEqual(60, c.Resolutions[1].IntervalMinutes);
            Assert.AreEqual(7 * 24 * 60, c.Resolutions[1].SpanMinutes, "La operacional cubre siete jornadas.");
            Assert.AreEqual(24, c.Series.Count);
            foreach (TrendGroup g in Enum.GetValues(typeof(TrendGroup))) Assert.IsTrue(c.Series.Any(s => s.Group == g), g.ToString());
            Assert.AreEqual(c.Series.Count, c.Series.Select(s => s.Abbreviation).Distinct().Count());
            for (int i = 0; i < c.Series.Count; i++)
            {
                Assert.AreEqual(i, c.Series[i].KindIndex);
                Assert.IsNotEmpty(c.Series[i].Description, c.Series[i].Id);
                Assert.IsFalse(c.Series[i].Gauge.StartsWith("log:", StringComparison.Ordinal), "El tráfico de radio no viaja con la partida: no sirve de indicador.");
            }

            TrendDefinition fuel = c.SeriesOf("trd.ind.fuel");
            Assert.AreEqual("stock:res.fuel", fuel.Gauge);
            Assert.IsTrue(fuel.HasWarnBelow);
            Assert.IsTrue(fuel.Alarming(299));
            Assert.IsFalse(fuel.Alarming(300));
            TrendDefinition lost = c.SeriesOf("trd.log.lost");
            Assert.AreEqual(TrendMode.Rate, lost.Mode);
            Assert.AreEqual(24, lost.PerHours, 1e-12);
            Assert.IsTrue(lost.Alarming(501));
        }

        [Test]
        public void TheValidatorRejectsMalformedSeriesAndResolutions()
        {
            void Expect(string fragment, Action<List<JsonObject>> mutate)
            {
                InMemoryCatalogSource src = ProjectCopy();
                JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Trends));
                List<JsonObject> entries = doc.GetArray("entries").Items.Select(v => v.AsObject()).ToList();
                mutate(entries);
                src.Set(CatalogDocuments.Trends, JsonWriter.Write(doc));
                var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
                StringAssert.Contains(fragment, ex.Message);
            }

            JsonObject ById(List<JsonObject> e, string id) => e.First(o => o.GetString("id") == id);
            Expect("artículo desconocido 'res.unobtainium'", e => ById(e, "trd.ind.fuel").Set("gauge", "stock:res.unobtainium"));
            Expect("familia de indicadores desconocida 'log:'", e => ById(e, "trd.cmd.alerts").Set("gauge", "log:combat"));
            Expect("clave de indicador mal formada 'Ind.Power'", e => ById(e, "trd.ind.power").Set("gauge", "Ind.Power"));
            Expect("un solo umbral", e => ById(e, "trd.ind.fuel").Set("warnAbove", 5000));
            Expect("el umbral supera el tope", e => ById(e, "trd.cmb.endurance").Set("warnBelow", 200));
            Expect("intervalo repetido", e => ById(e, "trd.res.operational").Set("intervalMinutes", 10));
            Expect("abreviatura de serie repetida", e => ById(e, "trd.ind.scrap").Set("abbr", ById(e, "trd.ind.fuel").GetString("abbr")));
            Expect("2 muestras como mínimo", e => ById(e, "trd.res.tactical").Set("fitSamples", 200));
            Expect("más de 30 jornadas", e => ById(e, "trd.res.operational").Set("samples", 800));
            Expect("el grupo Command no tiene series", e => e.Where(o => o.GetString("group", string.Empty) == "Command").ToList().ForEach(o => o.Set("group", "Rear")));
        }

        [Test]
        public void TheGaugeRegistryResolvesFamiliesAndRefusesAmbiguousKeys()
        {
            var g = new GaugeRegistry();
            double v = 3;
            g.Register("a.b", () => v);
            Assert.Throws<InvalidOperationException>(() => g.Register("a.b", () => 1), "Clave repetida: error de composición.");
            Assert.Throws<ArgumentException>(() => g.Register("x:y", () => 1), "Las claves fijas no llevan prefijo de familia.");
            Assert.Throws<ArgumentException>(() => g.RegisterFamily("sin.dos.puntos", k => () => 0));
            g.RegisterFamily("sq:", k => k == "dos" ? () => 2 * v : (Func<double>)null);
            Assert.Throws<InvalidOperationException>(() => g.RegisterFamily("sq:", k => null), "Familia repetida.");
            Assert.AreEqual(3, g.Read("a.b"));
            Assert.AreEqual(6, g.Read("sq:dos"));
            Assert.IsTrue(double.IsNaN(g.Read("sq:tres")), "La familia no conoce el argumento.");
            Assert.IsTrue(double.IsNaN(g.Read("zz:dos")), "Familia sin registrar.");
            Assert.IsTrue(double.IsNaN(g.Read("c.d")));
            v = 5;
            Assert.AreEqual(10, g.Read("sq:dos"), "Lee en el momento, no al registrar.");

            GameManager game = GameComposition.CreateGame(TestGames.Config(), null, Catalog);
            try
            {
                game.Context.Counters.Add("prog.unlocks", 4);
                Assert.AreEqual(game.Context.Counters.Get("prog.unlocks"), game.Context.Gauges.Read("counter:prog.unlocks"));
                CollectionAssert.IsSupersetOf(game.Context.Gauges.Families, new[] { "counter:", "stock:" });
                CollectionAssert.IsSupersetOf(game.Context.Gauges.Keys, new[] { "ind.power.load", "log.convoys.active", "cmb.integrity.mean", "cmb.men" });
            }
            finally
            {
                game.Dispose();
            }
        }

        // ------------------------------------------------------------ Registrador

        [Test]
        public void LevelsScaleAndCapAndRatesCountPerTheirOwnHour()
        {
            TrendDefinition level = Ser("trd.l", "L", "t.fuel");
            level.Scale = 100;
            level.Cap = 150;
            Assert.AreEqual(80, TrendState.Value(level, 0.8, double.NaN, 10), 1e-12);
            Assert.AreEqual(150, TrendState.Value(level, 1.7, double.NaN, 10), 1e-12, "Tope.");
            Assert.IsTrue(double.IsNaN(TrendState.Value(level, double.NaN, 0, 10)));
            Assert.IsTrue(double.IsNaN(TrendState.Value(Ser("trd.i", "I", "t.fuel"), double.PositiveInfinity, 0, 10)), "Un infinito no se registra.");

            TrendDefinition rate = Ser("trd.r", "R", "t.rounds", TrendMode.Rate);
            Assert.AreEqual(60, TrendState.Value(rate, 110, 100, 10), 1e-12, "10 en 10 min: 60 por hora.");
            rate.PerHours = 24;
            Assert.AreEqual(1440, TrendState.Value(rate, 110, 100, 10), 1e-9, "Por jornada.");
            Assert.IsTrue(double.IsNaN(TrendState.Value(rate, 110, double.NaN, 10)), "Sin lectura previa no hay ritmo.");
            Assert.IsTrue(double.IsNaN(TrendState.Value(rate, 110, 100, 0)));
        }

        [Test]
        public void EachResolutionSamplesOnItsOwnMinuteAndKeepsItsWindow()
        {
            Bench b = FuelBench();
            TrendState st = b.State;
            TrendTrack fine = st.TrackOf("trd.res.fine"), coarse = st.TrackOf("trd.res.coarse");
            int fuel = st.IndexOf("trd.t.fuel"), rds = st.IndexOf("trd.t.rounds");
            for (long m = 0; m <= 200; m++)
            {
                b.Fuel = 1000 - m;
                b.Rounds = 5 * m;
                st.Sample(m);
            }

            Assert.AreEqual(12, fine.Count, "Ventana llena: 12 muestras.");
            Assert.AreEqual(200, fine.LastMinute);
            Assert.AreEqual(90, fine.MinuteAt(0), "Se quedan las más recientes.");
            Assert.AreEqual(800, fine.Latest(fuel), 1e-6);
            Assert.AreEqual(910, fine.Value(fuel, 0), 1e-6);
            Assert.AreEqual(300, fine.Latest(rds), 1e-6, "5 por minuto: 300 por hora.");
            Assert.AreEqual(4, coarse.Count, "0, 60, 120 y 180.");
            Assert.AreEqual(180, coarse.LastMinute);
            Assert.IsTrue(float.IsNaN(coarse.Value(rds, 0)), "La primera muestra de un ritmo no tiene lectura previa.");
            Assert.AreEqual(300, coarse.Latest(rds), 1e-6);
            Assert.AreEqual(21 + 4, st.TotalSamples);
            Assert.IsFalse(st.Sample(200), "Minuto ya medido.");
            Assert.IsFalse(st.Sample(205), "Minuto fuera de intervalo.");

            int revision = st.Revision;
            b.Rounds = 5 * 260;
            Assert.IsTrue(st.Sample(260), "Salto de 60 min en la fina.");
            Assert.Greater(st.Revision, revision);
            Assert.AreEqual(260, fine.LastMinute);
            for (int i = fine.Count - 6; i < fine.Count - 1; i++) Assert.IsTrue(float.IsNaN(fine.Value(fuel, i)), "Huecos en blanco: " + i);
            Assert.IsTrue(float.IsNaN(fine.Latest(rds)), "Sin ritmo a través del hueco.");
            Assert.AreEqual(5 * 260, fine.PreviousRaw(rds), 1e-9, "La lectura queda para el siguiente ritmo.");
            Assert.AreEqual(180, coarse.LastMinute, "260 no es minuto de la gruesa.");
            b.Fuel = 700;
            Assert.IsTrue(st.Sample(300));
            Assert.AreEqual(300, coarse.LastMinute);
            Assert.AreEqual(6, coarse.Count, "0, 60, 120, 180, hueco en 240 y 300.");
            Assert.IsTrue(float.IsNaN(coarse.Value(fuel, 4)));
            Assert.AreEqual(700, coarse.Latest(fuel), 1e-6);
        }

        [Test]
        public void TheRecorderSurvivesSaveAndRestoreAndWarnsOnCatalogChanges()
        {
            Bench a = FuelBench();
            for (long m = 0; m <= 150; m++)
            {
                a.Fuel = 1000 - 2 * m;
                a.Rounds = 3 * m;
                a.State.Sample(m);
            }

            JsonObject saved = JsonReader.ParseObject(JsonWriter.Write(a.State.CaptureState()));
            Bench b = FuelBench();
            GameManager host = GameComposition.CreateGame(TestGames.Config(), null, Catalog);
            try
            {
                var ctx = new RestoreContext(host.Context);
                b.State.RestoreState(saved, ctx);
                Assert.AreEqual(0, ctx.Warnings.Count, string.Join(" | ", ctx.Warnings));
                Assert.AreEqual(Hash(a.State), Hash(b.State));
                Assert.AreEqual(a.State.TotalSamples, b.State.TotalSamples);
                for (long m = 151; m <= 300; m++)
                {
                    a.Fuel = b.Fuel = 1000 - 2 * m;
                    a.Rounds = b.Rounds = 3 * m;
                    a.State.Sample(m);
                    b.State.Sample(m);
                }

                Assert.AreEqual(Hash(a.State), Hash(b.State), "Misma evolución tras restaurar, ritmos incluidos.");

                // Catálogo nuevo: la fina pasa a 15 min, la gruesa se mantiene y se retira la serie de cartuchos.
                TrendDefinition fuel = Ser("trd.t.fuel", "FUEL", "t.fuel");
                var defs = new List<TrendDefinition> { Res("trd.res.fine", "F", 15, 12, 4), Res("trd.res.coarse", "C", 60, 4, 3), fuel };
                var c = new TrendState(new TrendCatalog(defs), a.Gauges);
                var ctx2 = new RestoreContext(host.Context);
                c.RestoreState(JsonReader.ParseObject(JsonWriter.Write(a.State.CaptureState())), ctx2);
                Assert.AreEqual(2, ctx2.Warnings.Count, string.Join(" | ", ctx2.Warnings));
                StringAssert.Contains("CAMBIÓ DE INTERVALO", ctx2.Warnings[0]);
                StringAssert.Contains("SERIE trd.t.rounds RETIRADA", ctx2.Warnings[1]);
                Assert.AreEqual(0, c.TrackOf("trd.res.fine").Count, "Historia descartada.");
                TrendTrack coarse = c.TrackOf("trd.res.coarse");
                Assert.AreEqual(4, coarse.Count, "Con menos casillas se quedan las más recientes.");
                Assert.AreEqual(300, coarse.LastMinute);
                Assert.AreEqual(a.State.TrackOf("trd.res.coarse").Latest(a.State.IndexOf("trd.t.fuel")), coarse.Latest(0));

                JsonObject broken = JsonReader.ParseObject(JsonWriter.Write(a.State.CaptureState()));
                JsonObject s0 = broken.GetArray("tracks")[1].AsObject().GetArray("series")[0].AsObject();
                s0.Set("v", s0.GetString("v").Replace("400", "x4"));
                var d = FuelBench();
                var ctx3 = new RestoreContext(host.Context);
                d.State.RestoreState(broken, ctx3);
                Assert.AreEqual(1, ctx3.Warnings.Count, string.Join(" | ", ctx3.Warnings));
                StringAssert.Contains("1 MUESTRAS ILEGIBLES", ctx3.Warnings[0]);
            }
            finally
            {
                host.Dispose();
            }
        }

        [Test]
        public void TheComposedGameRecordsEveryGaugeAndKeepsTheHashAcrossALoad()
        {
            GameManager g = GameComposition.CreateGame(TestGames.Config(), null, Catalog);
            try
            {
                g.Start();
                TrendState st = g.Context.Services.Get<TrendState>();
                Assert.IsTrue(st.Resolved);
                Assert.AreEqual(0, st.Unresolved.Count, string.Join(", ", st.Unresolved));
                int tps = g.Config.TicksPerSecond;
                g.Step(125L * tps);
                long samples = st.TotalSamples;
                while (st.TotalSamples == samples) g.Step(1);

                TrendTrack tac = st.TrackOf("trd.res.tactical");
                Assert.AreEqual(0, tac.LastMinute % 10);
                Assert.AreEqual((tac.LastMinute - tac.MinuteAt(0)) / 10 + 1, tac.Count);
                Assert.GreaterOrEqual(tac.Count, 13);
                for (int s = 0; s < st.Series.Count; s++)
                {
                    TrendDefinition d = st.Series[s];
                    double raw = g.Context.Gauges.Read(d.Gauge);
                    if (d.Mode == TrendMode.Rate)
                    {
                        Assert.AreEqual(raw, tac.PreviousRaw(s), 1e-9, d.Id + ": la lectura del minuto queda para el ritmo siguiente.");
                        continue;
                    }

                    float expect = (float)TrendState.Value(d, raw, double.NaN, tac.IntervalMinutes);
                    Assert.AreEqual(expect, tac.Latest(s), d.Id);
                }

                Assert.IsFalse(float.IsNaN(tac.Latest(st.IndexOf("trd.ind.fuel"))));
                Assert.IsFalse(float.IsNaN(tac.Latest(st.IndexOf("trd.ind.power"))));

                g.Step(17L * tps + 3);
                var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                Assert.IsTrue(saves.Save(g, SaveReason.Manual));
                LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg, null, Catalog), TestGames.Config());
                try
                {
                    Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                    Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                    Assert.AreEqual(g.ComputeStateHash(), load.Game.ComputeStateHash());
                    g.Step(190L * tps);
                    load.Game.Step(190L * tps);
                    Assert.AreEqual(g.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                    TrendState copy = load.Game.Context.Services.Get<TrendState>();
                    Assert.AreEqual(st.TotalSamples, copy.TotalSamples);
                    TrendTrack a = st.TrackOf("trd.res.operational"), b = copy.TrackOf("trd.res.operational");
                    Assert.AreEqual(a.Count, b.Count);
                    for (int s = 0; s < st.Series.Count; s++)
                    {
                        for (int i = 0; i < a.Count; i++) Assert.AreEqual(a.Value(s, i), b.Value(s, i), st.Series[s].Id + "[" + i + "]");
                    }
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

        // ------------------------------------------------------------ Modelo

        [Test]
        public void TheAxisUsesRoundStepsAndTheFitFollowsTheSamples()
        {
            TrendMath.Axis(0, 7.3, 4, out double lo, out double hi, out double step);
            Assert.AreEqual(0, lo);
            Assert.AreEqual(8, hi, 1e-12);
            Assert.AreEqual(2, step, 1e-12);
            TrendMath.Axis(312, 1987, 4, out lo, out hi, out step);
            Assert.AreEqual(500, step, 1e-9);
            Assert.AreEqual(0, lo, 1e-9);
            Assert.AreEqual(2000, hi, 1e-9);
            TrendMath.Axis(-0.04, 0.11, 4, out lo, out hi, out step);
            Assert.AreEqual(0.05, step, 1e-12);
            Assert.AreEqual(-0.05, lo, 1e-12);
            Assert.AreEqual(0.15, hi, 1e-12);
            TrendMath.Axis(42, 42, 4, out lo, out hi, out step);
            Assert.Less(lo, 42);
            Assert.Greater(hi, 42);
            TrendMath.Axis(double.NaN, 5, 4, out lo, out hi, out step);
            Assert.AreEqual(0, lo);
            Assert.AreEqual(1, hi, 1e-12);

            Bench b = FuelBench();
            for (long m = 0; m <= 60; m++)
            {
                b.Fuel = 900 - 3 * m;
                b.State.Sample(m);
            }

            TrendTrack fine = b.State.TrackOf("trd.res.fine");
            Assert.IsTrue(TrendMath.Fit(fine, 0, 0, fine.Count, out double slope, out double intercept, out int used));
            Assert.AreEqual(7, used);
            Assert.AreEqual(-3, slope, 1e-9, "Por minuto.");
            Assert.AreEqual(720, intercept, 1e-6, "Valor ajustado en el último instante.");
            Assert.IsFalse(TrendMath.Fit(fine, 0, 6, 7, out _, out _, out _), "Una sola muestra no da recta.");
            Assert.AreEqual(1, TrendMath.Direction(10, 110, 100));
            Assert.AreEqual(0, TrendMath.Direction(1, 101, 100), "Dentro de la banda muerta del 2 %.");
            Assert.AreEqual(-1, TrendMath.Direction(-10, 90, 100));
        }

        [Test]
        public void TheModelForecastsTheThresholdAndThenDatesTheBreach()
        {
            Bench b = FuelBench();
            var m = new TrendModel();
            for (long t = 0; t <= 300; t++)
            {
                b.Fuel = 1000 - t;
                b.Rounds = 2 * t;
                b.State.Sample(t);
            }

            m.Refresh(b.State);
            Assert.IsTrue(m.Available);
            Assert.AreEqual(2, m.Blocks.Count, "Solo las áreas con series.");
            Assert.AreEqual("INDUSTRIA", m.Blocks[0].Label);
            Assert.AreEqual("trd.t.fuel", m.Selected.Id, "La primera serie queda elegida.");
            TrendRow fuel = m.Rows[0], rds = m.Rows[1];
            Assert.AreEqual("700 U", fuel.ValueText);
            Assert.AreEqual(-1, fuel.Direction);
            Assert.AreEqual("-30", fuel.DeltaText, "Variación sobre la ventana de ajuste (4 muestras de 10 min).");
            Assert.IsFalse(fuel.Alarm);
            Assert.IsTrue(fuel.Worsening, "Al ritmo actual cruza los 300 dentro del horizonte.");
            Assert.AreEqual("120 CART./H", rds.ValueText);
            Assert.AreEqual(0, rds.Direction);

            Assert.AreEqual(TrendForecast.Approaching, m.Forecast);
            Assert.AreEqual(700, m.ForecastMinute, "700 - 300 = 400 min al ritmo de -1 por minuto.");
            StringAssert.StartsWith("UMBRAL DE 300 U PREVISTO EN 6.7 H (D+0 11:40)", m.ForecastText);
            StringAssert.Contains("-60", m.SlopeText, "Ritmo por hora.");
            TrendChart c = m.Chart;
            Assert.AreEqual(12, c.Count);
            Assert.AreEqual(1f, c.X(c.Count - 1), 1e-6f, "El borde derecho es el último minuto medido.");
            Assert.AreEqual(0, c.AxisLow, "La escala arranca en cero.");
            Assert.IsTrue(c.HasThreshold);
            Assert.IsTrue(c.HasFit);
            Assert.AreEqual(c.Y(c.Count - 1), c.FitY1, 1e-5f, "La recta pasa por los puntos de una serie lineal.");
            Assert.That(c.ValueTicks.Select(t => t.Label), Is.EqualTo(new[] { "0", "250", "500", "750", "1000" }));
            Assert.AreEqual(m.Chart.ValueTicks.Count, 5);
            StringAssert.StartsWith("MÍN. 700 · MÁX. 810", m.StatsText);

            m.HoverAt(1f);
            Assert.AreEqual(c.Count - 1, m.Hover);
            Assert.AreEqual("D+0 05:00 · FUEL 700 U", m.HoverText);
            Assert.IsTrue(m.SetCompare("trd.t.rounds"));
            m.Refresh(b.State);
            Assert.IsTrue(c.HasOverlay);
            StringAssert.EndsWith("RDS 120 CART./H", m.HoverText);
            Assert.IsFalse(m.SetCompare("trd.t.fuel") && m.Compare != null && m.Compare.Id == "trd.t.fuel", "La serie elegida no se compara consigo misma.");

            for (long t = 301; t <= 720; t++)
            {
                b.Fuel = 1000 - t;
                b.State.Sample(t);
            }

            m.Refresh(b.State);
            Assert.IsTrue(fuel.Alarm);
            Assert.AreEqual(1, m.Alarms);
            Assert.AreEqual("1 INDICADOR EN ALARMA", m.AlarmText);
            Assert.AreEqual(TrendForecast.Breached, m.Forecast);
            Assert.AreEqual(710, m.ForecastMinute, "Primera muestra bajo el umbral: 290 en el minuto 710.");
            Assert.AreEqual("BAJO EL UMBRAL DE 300 U DESDE D+0 11:50", m.ForecastText);

            Assert.IsTrue(m.SelectResolution(1));
            m.Refresh(b.State);
            Assert.AreEqual("C", m.Resolution.Abbreviation);
            Assert.AreEqual(6, m.Chart.Count);
            Assert.AreEqual(TrendForecast.Breached, m.Forecast);
            Assert.AreEqual(720, m.ForecastMinute, "En la gruesa el cruce se ve al medir el minuto 720.");
        }

        [Test]
        public void TheModelOnlyRebuildsOnANewSampleOrASelectionAndAllocatesNothingMeanwhile()
        {
            Bench b = FuelBench();
            var m = new TrendModel();
            for (long t = 0; t <= 100; t++)
            {
                b.Fuel = 1000 - t;
                b.State.Sample(t);
            }

            m.Refresh(b.State);
            long rebuilds = m.Rebuilds;
            int revision = m.Revision;
            for (int i = 0; i < 100; i++) m.Refresh(b.State);
            Assert.AreEqual(rebuilds, m.Rebuilds);
            Assert.AreEqual(revision, m.Revision);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 20000; i++) m.Refresh(b.State);
            Assert.Less(GC.GetAllocatedBytesForCurrentThread() - before, 64, "Sin muestra nueva no asigna memoria.");

            b.State.Sample(110);
            m.Refresh(b.State);
            Assert.AreEqual(rebuilds + 1, m.Rebuilds);
            m.Step(1);
            m.Refresh(b.State);
            Assert.AreEqual("trd.t.rounds", m.Selected.Id);
            Assert.AreEqual(rebuilds + 2, m.Rebuilds);
            m.Step(1);
            m.Refresh(b.State);
            Assert.AreEqual("trd.t.fuel", m.Selected.Id, "La selección da la vuelta.");
            m.Refresh((TrendState)null);
            Assert.IsFalse(m.Available);
            Assert.AreEqual(0, m.Rows.Count);

            // La selección hecha antes de enlazar se recuerda; la que no designa ninguna serie cae en la primera.
            var early = new TrendModel();
            Assert.IsTrue(early.Select("trd.t.rounds"));
            Assert.IsTrue(early.SelectResolution(1));
            early.Refresh(b.State);
            Assert.AreEqual("trd.t.rounds", early.Selected.Id);
            Assert.AreEqual("C", early.Resolution.Abbreviation);
            var bogus = new TrendModel();
            bogus.Select("trd.no.existe");
            bogus.SelectResolution(9);
            bogus.Refresh(b.State);
            Assert.AreEqual("trd.t.fuel", bogus.Selected.Id);
            Assert.AreEqual("F", bogus.Resolution.Abbreviation);
        }

        [Test]
        public void TheTrendsTabOpensWithTAndReadsTheComposedGame()
        {
            var cc = new CommandCenterModel();
            Assert.AreEqual("TENDENCIAS", cc.Tabs.Get(CommandTab.Trends).Label);
            Assert.AreEqual("T", cc.Tabs.Get(CommandTab.Trends).Hotkey);
            Assert.IsTrue(SettingsModelShortcut("set.key.tab.trends", out CommandTab tab));
            Assert.AreEqual(CommandTab.Trends, tab);

            GameManager g = GameComposition.CreateGame(TestGames.Config(), null, Catalog);
            try
            {
                g.Start();
                g.Step(45L * g.Config.TicksPerSecond);
                cc.Trends.Refresh(g);
                Assert.IsTrue(cc.Trends.Available);
                Assert.AreEqual("REGISTRADOR EN SERVICIO: 24 SERIES", cc.Trends.Status);
                Assert.AreEqual(5, cc.Trends.Blocks.Count);
                Assert.AreEqual("trd.ind.rounds", cc.Trends.Selected.Id);
                Assert.Greater(cc.Trends.Chart.Count, 3);
                StringAssert.StartsWith("RESOLUCIÓN TÁCTICA · 24 H · MUESTRA CADA 10 MIN", cc.Trends.HeaderText);
                Assert.IsTrue(cc.Trends.Select("trd.ind.fuel"));
                cc.Trends.Refresh(g);
                Assert.AreEqual(TrendForecast.Clear == cc.Trends.Forecast || TrendForecast.Approaching == cc.Trends.Forecast || TrendForecast.Breached == cc.Trends.Forecast, true, cc.Trends.ForecastText);
            }
            finally
            {
                g.Dispose();
            }
        }

        private static bool SettingsModelShortcut(string id, out CommandTab tab) => ShortcutMap.TryAction(id, out ShortcutAction _, out tab);

        private static ulong Hash(TrendState s)
        {
            var h = new Retaguardia.Core.Determinism.StateHasher();
            s.WriteStateHash(h);
            return h.Value;
        }
    }
}
