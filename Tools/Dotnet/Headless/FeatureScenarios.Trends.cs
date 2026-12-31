using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;
using Retaguardia.Simulation.Trends;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int TrDays = 8;

        /// <summary>Minuto de campaña (desde el arranque) en que la gemela se guarda y se sustituye por su copia cargada.</summary>
        private const int TrSwapMinute = 3 * 1440 + 7 * 60 + 13;

        /// <summary>Registro de referencia: lo que el registrador debería haber medido, calculado aparte con lecturas directas.</summary>
        private sealed class TrendReference
        {
            public readonly List<long> Minutes = new List<long>();
            public readonly List<double[]> Values = new List<double[]>();
            public double[] PreviousRaw;
            public long LastMinute = -1;
        }

        /// <summary>
        /// 0.0.74: registrador de tendencias y pestaña TENDENCIAS sobre una campaña real de ocho jornadas con Base Central en
        /// producción, el frente en explotación intensiva y el operador de alertas. Cada minuto se lleva un registro de
        /// referencia aparte con lecturas directas de los indicadores; al final debe coincidir, muestra a muestra, con lo que
        /// retiene el registrador en sus dos ventanas (la táctica da muchas vueltas y la operacional, más de una). La gemela
        /// se guarda y se carga a mitad de campaña y termina con la misma huella e historia. Cada seis horas, la pestaña se
        /// comprueba contra el registrador (filas, gráfica, pronóstico). Al final, el coste de muestrear y de rehacer la
        /// pestaña.
        /// </summary>
        private static void Trends(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            GameManager twin = Program.CreateGame(seed);
            game.Start();
            twin.Start();
            int tps = game.Config.TicksPerSecond;
            TrendState st = game.Context.Services.Get<TrendState>();
            IReadOnlyList<TrendDefinition> series = st.Series;
            var refs = st.Tracks.Select(t => new TrendReference { PreviousRaw = Enumerable.Repeat(double.NaN, series.Count).ToArray() }).ToList();
            long origin = st.Tracks[0].LastMinute;
            // Sin ciclo suelto de arranque: cada vuelta de un minuto acaba en el ciclo que mide el registrador (múltiplo de la cadencia).
            Seed(st, refs, game);
            var lg = new AlertLedger(true);
            var lt = new AlertLedger(true);
            var og = new IndustryOperator(IndustryOperator.PlanUpTo(15)) { MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true };
            var ot = new IndustryOperator(IndustryOperator.PlanUpTo(15)) { MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true };
            var model = new TrendModel();
            int sampleFaults = 0, modelFaults = 0, modelChecks = 0, swapWarnings = -1;
            bool swapHash = false;
            var forecasts = new int[Enum.GetValues(typeof(TrendForecast)).Length];
            var alarmMinutes = new long[series.Count];
            var firstAlarm = Enumerable.Repeat(-1L, series.Count).ToArray();
            int maxAlarms = 0;
            long samples = st.TotalSamples;
            for (int minute = 1; minute <= TrDays * 1440; minute++)
            {
                Drive(game, twin, minute, lg, lt, og, ot, tps);
                if (st.TotalSamples != samples)
                {
                    samples = st.TotalSamples;
                    sampleFaults += Reference(st, refs, game);
                }

                if (minute == TrSwapMinute)
                {
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                    swapWarnings = load.Status == LoadStatus.Loaded ? load.Warnings.Count : -1;
                    if (load.Game != null)
                    {
                        swapHash = load.Game.ComputeStateHash() == twin.ComputeStateHash();
                        twin.Dispose();
                        twin = load.Game;
                    }
                }

                if (minute % 360 == 0)
                {
                    modelFaults += CheckTrendModel(model, game, st, forecasts, modelChecks);
                    for (int s = 0; s < series.Count; s++)
                    {
                        if (!model.Rows.First(r => r.SeriesIndex == s).Alarm) continue;
                        alarmMinutes[s] += 360;
                        if (firstAlarm[s] < 0) firstAlarm[s] = minute;
                    }

                    maxAlarms = Math.Max(maxAlarms, model.Alarms);
                    modelChecks++;
                }
            }

            // Comparación final de las ventanas con el registro de referencia.
            int windowFaults = 0, compared = 0, gaps = 0;
            for (int t = 0; t < st.Tracks.Count; t++)
            {
                TrendTrack track = st.Tracks[t];
                TrendReference r = refs[t];
                int skip = r.Minutes.Count - track.Count;
                if (skip < 0 || track.LastMinute != r.LastMinute) windowFaults++;
                for (int i = 0; i < track.Count && skip >= 0; i++)
                {
                    if (track.MinuteAt(i) != r.Minutes[skip + i]) windowFaults++;
                    for (int s = 0; s < series.Count; s++)
                    {
                        float expect = (float)r.Values[skip + i][s];
                        float got = track.Value(s, i);
                        compared++;
                        if (float.IsNaN(got)) gaps++;
                        if (!(float.IsNaN(expect) && float.IsNaN(got)) && expect != got) windowFaults++;
                    }
                }
            }

            TrendState copy = twin.Context.Services.Get<TrendState>();
            bool twinHash = game.ComputeStateHash() == twin.ComputeStateHash();
            bool twinHistory = st.Tracks.Count == copy.Tracks.Count && Enumerable.Range(0, st.Tracks.Count).All(t =>
                st.Tracks[t].Count == copy.Tracks[t].Count && st.Tracks[t].LastMinute == copy.Tracks[t].LastMinute
                && Enumerable.Range(0, series.Count).All(s => Enumerable.Range(0, st.Tracks[t].Count).All(i =>
                    st.Tracks[t].Value(s, i).Equals(copy.Tracks[t].Value(s, i)))));

            TrendTrack tac = st.TrackOf("trd.res.tactical"), op = st.TrackOf("trd.res.operational");
            Line(string.Format(CultureInfo.InvariantCulture, "REGISTRADOR: {0} SERIES · {1} MUESTRAS EN LA CAMPAÑA · TÁCTICA {2}/{3} (DESDE {4}) · OPERACIONAL {5}/{6} (DESDE {7})",
                series.Count, st.TotalSamples, tac.Count, tac.Capacity, new CampaignTimeText(tac.MinuteAt(0)), op.Count, op.Capacity, new CampaignTimeText(op.MinuteAt(0))));
            Line(string.Format(CultureInfo.InvariantCulture, "REFERENCIA: {0} LECTURAS COMPARADAS EN LAS VENTANAS, {1} EN BLANCO, {2} DIFERENCIAS · {3} FALLOS AL MUESTREAR",
                compared, gaps, windowFaults, sampleFaults));

            int withData = 0;
            var silent = new List<string>();
            for (int s = 0; s < series.Count; s++)
            {
                bool any = Enumerable.Range(0, op.Count).Any(i => !float.IsNaN(op.Value(s, i)));
                if (any) withData++;
                else silent.Add(series[s].Id);
            }

            model.SelectResolution(1);
            model.Refresh(game);
            foreach (TrendBlock block in model.Blocks)
            {
                Line("  " + block.Label + (block.Alarms > 0 ? " (" + block.Alarms + " EN ALARMA)" : string.Empty) + ": "
                     + string.Join(" · ", block.Rows.Select(r => r.Abbr + " " + r.ValueText + (r.DeltaText.Length > 0 ? " " + r.DeltaText : string.Empty) + " " + r.DirectionText)));
            }

            Line("ALARMAS: MÁXIMO " + maxAlarms + " A LA VEZ · " + string.Join(" · ", Enumerable.Range(0, series.Count).Where(s => alarmMinutes[s] > 0)
                .Select(s => series[s].Abbreviation + " " + (alarmMinutes[s] / 60) + " H DESDE " + new CampaignTimeText(origin + firstAlarm[s]))));
            Line(string.Format(CultureInfo.InvariantCulture, "PESTAÑA: {0} COMPROBACIONES, {1} FALLOS · PRONÓSTICOS: {2}",
                modelChecks, modelFaults, string.Join(" · ", Enum.GetValues(typeof(TrendForecast)).Cast<TrendForecast>().Select(f => f + " " + forecasts[(int)f]))));

            report.Check("REGISTRADOR: las dos ventanas coinciden muestra a muestra con el registro de referencia de lecturas directas, con las vueltas del anillo",
                windowFaults == 0 && sampleFaults == 0 && compared > 0 && tac.Count == tac.Capacity && op.Count == op.Capacity && op.MinuteAt(0) > 0);
            report.Check("REGISTRADOR: cada serie del catálogo tiene indicador y deja datos en la ventana operacional",
                st.Unresolved.Count == 0 && withData == series.Count);
            if (silent.Count > 0) Line("  SIN DATOS: " + string.Join(", ", silent));

            // Gráfica operacional de la serie con más horas en alarma (o la primera).
            int worst = Enumerable.Range(0, series.Count).OrderByDescending(s => alarmMinutes[s]).First();
            model.Select(series[worst].Id);
            model.Refresh(game);
            model.HoverAt(0.5f);
            Line("GRÁFICA " + model.Selected.Abbr + " (" + model.Resolution.Abbreviation + "): " + model.StatsText + " · " + model.SlopeText);
            Line("  " + model.ForecastText + " · CURSOR " + model.HoverText);
            Line("  ESCALA " + string.Join(" ", model.Chart.ValueTicks.Select(t => t.Label)) + " · TIEMPO " + string.Join(" ", model.Chart.TimeTicks.Select(t => t.Label)));
            report.Check("PESTAÑA: en cada comprobación las filas, la gráfica y el pronóstico cuadran con el registrador",
                modelChecks == TrDays * 4 && modelFaults == 0 && forecasts.Sum() > 0);

            Line(string.Format(CultureInfo.InvariantCulture, "GUARDADO: LA GEMELA SE GUARDA Y SE CARGA EN {0} ({1} AVISOS, HUELLA {2}) · AL FINAL HUELLA {3} E HISTORIA {4}",
                new CampaignTimeText(origin + TrSwapMinute), swapWarnings, swapHash ? "IGUAL" : "DISTINTA", twinHash ? "IGUAL" : "DISTINTA", twinHistory ? "IDÉNTICA" : "DISTINTA"));
            report.Check("GUARDADO: la gemela cargada a mitad de campaña sigue con la misma huella y la misma historia de tendencias",
                swapWarnings == 0 && swapHash && twinHash && twinHistory);

            // Coste: un registrador aparte sobre los mismos indicadores y la pestaña sobre él.
            GameCatalog catalog = game.Context.Services.Get<GameCatalog>();
            var bench = new TrendState(catalog.Trends, game.Context.Gauges);
            bench.Resolve();
            long start = (op.LastMinute / 60 + 1) * 60;
            for (int i = 0; i < 1440; i++) bench.Sample(start + i);
            var sw = Stopwatch.StartNew();
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            const int rounds = 14400;
            for (int i = 0; i < rounds; i++) bench.Sample(start + 1440 + i * 10L);
            sw.Stop();
            double sampleUs = sw.Elapsed.TotalMilliseconds * 1000 / rounds;
            long sampleBytes = GC.GetAllocatedBytesForCurrentThread() - b0;
            var bm = new TrendModel();
            bm.Refresh(bench);
            long minute0 = start + 1440 + rounds * 10L;
            sw.Restart();
            long b1 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 1; i <= 200; i++)
            {
                bench.Sample(minute0 + i * 10L);
                bm.Refresh(bench);
            }

            sw.Stop();
            double rebuildMs = sw.Elapsed.TotalMilliseconds / 200;
            double rebuildBytes = (GC.GetAllocatedBytesForCurrentThread() - b1) / 200.0;
            for (int i = 0; i < 50; i++) bm.Refresh(bench);
            long b2 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 20000; i++) bm.Refresh(bench);
            long steady = GC.GetAllocatedBytesForCurrentThread() - b2;
            int saveBytes = Retaguardia.Core.Json.JsonWriter.Write(st.CaptureState()).Length;
            Line(string.Format(CultureInfo.InvariantCulture,
                "COSTE: MUESTRA DE {0} SERIES {1:0.0} µs Y {2} B EN {3} MUESTRAS · PESTAÑA REHECHA {4:0.000} ms Y {5:0} B · {6} B EN 20 000 REFRESCOS SIN CAMBIOS · {7:0.0} KB EN LA PARTIDA",
                series.Count, sampleUs, sampleBytes, rounds, rebuildMs, rebuildBytes, steady, saveBytes / 1024.0));
            report.Check("COSTE: muestra < 50 µs sin asignar memoria, pestaña rehecha < 2 ms y < 16 KB, 0 B sin cambios, < 256 KB en la partida",
                sampleUs < 50 && sampleBytes < 64 && rebuildMs < 2 && rebuildBytes < 16384 && steady < 64 && saveBytes < 256 * 1024);
            game.Dispose();
            twin.Dispose();
        }

        /// <summary>Primera muestra (la del arranque) en el registro de referencia.</summary>
        private static void Seed(TrendState st, List<TrendReference> refs, GameManager game)
        {
            for (int t = 0; t < st.Tracks.Count; t++)
            {
                TrendTrack track = st.Tracks[t];
                if (track.Count == 0) continue;
                Record(st, refs[t], game, track.LastMinute, track.IntervalMinutes);
            }
        }

        /// <summary>Lleva al registro de referencia las resoluciones que acaban de medir y compara con la última muestra.</summary>
        private static int Reference(TrendState st, List<TrendReference> refs, GameManager game)
        {
            int faults = 0;
            for (int t = 0; t < st.Tracks.Count; t++)
            {
                TrendTrack track = st.Tracks[t];
                TrendReference r = refs[t];
                if (track.LastMinute == r.LastMinute) continue;
                if (r.LastMinute >= 0 && track.LastMinute != r.LastMinute + track.IntervalMinutes) faults++;
                double[] row = Record(st, r, game, track.LastMinute, track.IntervalMinutes);
                for (int s = 0; s < st.Series.Count; s++)
                {
                    float expect = (float)row[s], got = track.Latest(s);
                    if (!(float.IsNaN(expect) && float.IsNaN(got)) && expect != got) faults++;
                }
            }

            return faults;
        }

        /// <summary>Lectura directa de cada indicador y su valor según el catálogo (nivel o ritmo, escala y tope).</summary>
        private static double[] Record(TrendState st, TrendReference r, GameManager game, long minute, int interval)
        {
            var row = new double[st.Series.Count];
            for (int s = 0; s < st.Series.Count; s++)
            {
                TrendDefinition d = st.Series[s];
                double raw = game.Context.Gauges.Read(d.Gauge);
                double v;
                if (d.Mode == TrendMode.Rate)
                {
                    v = double.IsNaN(r.PreviousRaw[s]) || double.IsNaN(raw) ? double.NaN : (raw - r.PreviousRaw[s]) * (d.PerHours * 60.0 / interval);
                    r.PreviousRaw[s] = double.IsInfinity(raw) ? double.NaN : raw;
                }
                else
                {
                    v = raw;
                }

                if (!double.IsNaN(v))
                {
                    v *= d.Scale;
                    if (d.Cap > 0 && v > d.Cap) v = d.Cap;
                    if (double.IsInfinity(v)) v = double.NaN;
                }

                row[s] = v;
            }

            r.Minutes.Add(minute);
            r.Values.Add(row);
            r.LastMinute = minute;
            return row;
        }

        /// <summary>La pestaña frente al registrador: filas, gráfica de una serie rotatoria y su pronóstico.</summary>
        private static int CheckTrendModel(TrendModel m, GameManager game, TrendState st, int[] forecasts, int check)
        {
            int faults = 0;
            // Cada comprobación lleva otra serie a la gráfica y alterna de resolución cada tres; la primera, antes de enlazar.
            int pick = check % st.Series.Count;
            m.Select(st.Series[pick].Id);
            m.SelectResolution(check / 3 % st.Tracks.Count);
            m.Refresh(game);
            TrendTrack track = st.Tracks[m.ResolutionIndex];
            int alarms = 0;
            foreach (TrendRow row in m.Rows)
            {
                float latest = track.Latest(row.SeriesIndex);
                if (!(float.IsNaN(latest) && double.IsNaN(row.Latest)) && latest != (float)row.Latest) faults++;
                bool alarm = !float.IsNaN(latest) && row.Definition.Alarming(latest);
                if (alarm != row.Alarm) faults++;
                if (alarm) alarms++;
                if (row.ValueText != TrendFormat.Value(row.Definition, row.Latest, true)) faults++;
                if (row.Spark.Any(v => !float.IsNaN(v) && (v < -1e-4f || v > 1 + 1e-4f))) faults++;
            }

            if (alarms != m.Alarms) faults++;
            TrendChart c = m.Chart;
            if (m.Selected == null || m.Selected.SeriesIndex != pick || c.Count != track.Count) faults++;
            for (int i = 0; i < c.Count; i++)
            {
                if (c.X(i) < -1e-4f || c.X(i) > 1 + 1e-4f || (i > 0 && c.X(i) <= c.X(i - 1))) faults++;
                float y = c.Y(i);
                if (!float.IsNaN(y) && (y < -1e-4f || y > 1 + 1e-4f)) faults++;
                if (float.IsNaN(y) != float.IsNaN(track.Value(pick, i))) faults++;
            }

            if (c.ValueTicks.Count < 2 || c.AxisLow > c.Min + 1e-9 || c.AxisHigh < c.Max - 1e-9) faults++;
            forecasts[(int)m.Forecast]++;
            TrendDefinition d = m.Selected.Definition;
            switch (m.Forecast)
            {
                case TrendForecast.Breached:
                    if (!m.Selected.Alarm || m.ForecastMinute > track.LastMinute) faults++;
                    break;
                case TrendForecast.Approaching:
                    if (m.Selected.Alarm || m.ForecastMinute <= track.LastMinute || !d.HasThreshold) faults++;
                    if (d.HasWarnBelow ? c.SlopePerHour >= 0 : c.SlopePerHour <= 0) faults++;
                    break;
                case TrendForecast.NoThreshold:
                    if (d.HasThreshold) faults++;
                    break;
                case TrendForecast.Clear:
                    if (!d.HasThreshold || m.Selected.Alarm) faults++;
                    break;
            }

            return faults;
        }

        /// <summary>Rótulo D+n hh:mm de un minuto de campaña.</summary>
        private readonly struct CampaignTimeText
        {
            private readonly long _minute;

            public CampaignTimeText(long minute)
            {
                _minute = minute;
            }

            public override string ToString() => new CampaignTime(_minute * 60).ToString();
        }
    }
}
