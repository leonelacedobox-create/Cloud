using System;
using System.Text;
using NUnit.Framework;
using Retaguardia.Combat.Alerts;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Text;
using Retaguardia.Presentation;

namespace Retaguardia.Tests.EditMode
{
    /// <summary>
    /// Vigilancia de la memoria retenida y composición de texto sin asignaciones (0.0.90): tramos y veredicto de la
    /// vigilancia, lectura solo tras recolección completa en el monitor, parte de rendimiento y textos de consola.
    /// </summary>
    public sealed class MemoryWatchTests
    {
        private const long Mb = 1024 * 1024;

        private static HeapWatch Feed(params long[] floors)
        {
            var w = new HeapWatch();
            for (int i = 0; i < floors.Length; i++)
            {
                if (i > 0) w.Advance(60);
                w.Observe(floors[i]);
            }

            return w;
        }

        [Test]
        public void TheWatchGivesAVerdictOnlyAfterFiveBucketsWithSamples()
        {
            HeapWatch w = Feed(50 * Mb, 50 * Mb, 50 * Mb, 50 * Mb);
            Assert.AreEqual(4, w.Count);
            Assert.AreEqual(HeapTrend.Measuring, w.Trend);
            w.Advance(60);
            w.Observe(50 * Mb);
            Assert.AreEqual(HeapTrend.Stable, w.Trend);
            Assert.AreEqual(4.0, w.SpanMinutes, 1e-9);
            Assert.AreEqual(0.0, w.SlopePerMinute, 1e-6);
            Assert.AreEqual(50 * Mb, w.Floor);
        }

        [Test]
        public void EachBucketKeepsItsLowestReadingAndTheRingKeepsThirty()
        {
            var w = new HeapWatch();
            w.Observe(60 * Mb);
            w.Advance(20);
            w.Observe(52 * Mb);
            w.Advance(20);
            w.Observe(55 * Mb);
            Assert.AreEqual(1, w.Count, "tres lecturas en el mismo minuto son un tramo");
            Assert.AreEqual(52 * Mb, w.Floor, "el suelo del tramo es la menor lectura");
            Assert.AreEqual(3, w.Samples);
            Assert.AreEqual(55 * Mb, w.Last);

            w.Observe(-1);
            w.Advance(double.NaN);
            w.Advance(-5);
            Assert.AreEqual(3, w.Samples, "lecturas negativas y tiempos no válidos se ignoran");
            Assert.AreEqual(40.0, w.Clock, 1e-9);

            for (int i = 0; i < 40; i++)
            {
                w.Advance(60);
                w.Observe(52 * Mb);
            }

            Assert.AreEqual(HeapWatch.Buckets, w.Count);
            Assert.AreEqual(29.0, w.SpanMinutes, 1e-9, "la ventana abarca los últimos 30 tramos");
            Assert.AreEqual(HeapTrend.Stable, w.Trend);
        }

        [Test]
        public void SteadyGrowthIsRisingButACampaignSawtoothIsNot()
        {
            var rising = new long[10];
            for (int i = 0; i < rising.Length; i++) rising[i] = (40 + i) * Mb;
            HeapWatch r = Feed(rising);
            Assert.AreEqual(HeapTrend.Rising, r.Trend);
            Assert.AreEqual(Mb, r.SlopePerMinute, 1, "un mebibyte por minuto");
            Assert.AreEqual(9 * Mb, r.Change, 1);
            Assert.AreEqual(40 * Mb, r.LowFloor);
            Assert.AreEqual(49 * Mb, r.HighFloor);

            var falling = new long[10];
            for (int i = 0; i < falling.Length; i++) falling[i] = (60 - i) * Mb;
            Assert.AreEqual(HeapTrend.Falling, Feed(falling).Trend);

            // Seis campañas que crecen y se liberan con el repliegue: memoria que vuelve, no una deriva.
            var saw = new long[30];
            for (int i = 0; i < saw.Length; i++) saw[i] = (40 + 2 * (i % 5)) * Mb;
            Assert.AreEqual(HeapTrend.Stable, Feed(saw).Trend);
        }

        [Test]
        public void ChangingTheBucketLengthStartsAFreshWindow()
        {
            HeapWatch w = Feed(40 * Mb, 41 * Mb, 42 * Mb);
            w.BucketSeconds = 36;
            Assert.AreEqual(0, w.Count);
            Assert.AreEqual(HeapTrend.Measuring, w.Trend);
            w.BucketSeconds = 0;
            Assert.AreEqual(1.0, w.BucketSeconds, 1e-9, "un tramo dura al menos un segundo");
        }

        [Test]
        public void TheMonitorReadsTheHeapOnlyAfterAFullCollection()
        {
            var m = new PerformanceMonitor();
            int partial = 0, full = 0, heapReads = 0;
            long heap = 48 * Mb;
            m.CollectionProbe = () => partial;
            m.FullCollectionProbe = () => full;
            m.HeapProbe = () =>
            {
                heapReads++;
                return heap;
            };

            Frame(m, 0.5);
            Assert.AreEqual(0, heapReads, "el primer cierre solo toma la cuenta de recolecciones completas");
            partial++;
            Frame(m, 0.5);
            Assert.AreEqual(0, heapReads, "tras una recolección parcial no se lee");
            full++;
            Frame(m, 0.5);
            Assert.AreEqual(1, heapReads);
            Assert.AreEqual(48 * Mb, m.Heap.Floor);
            Assert.AreEqual(1.5, m.Heap.Clock, 1e-9);

            // Sin sonda de completas, cualquier recolección del cuadro vale.
            m.FullCollectionProbe = null;
            Frame(m, 0.5);
            Assert.AreEqual(1, heapReads);
            Frame(m, 0.5, () => partial++);
            Assert.AreEqual(2, heapReads);

            // La misma vigilancia pasa a otro núcleo (repliegue) y su reloj sigue.
            var next = new PerformanceMonitor { Heap = m.Heap, CollectionProbe = () => partial, HeapProbe = () => heap };
            Frame(next, 0.5, () => partial++);
            Assert.AreSame(m.Heap, next.Heap);
            Assert.AreEqual(3.0, next.Heap.Clock, 1e-9);
            Assert.AreEqual(3, next.Heap.Samples);
            next.Heap = null;
            Assert.IsNotNull(next.Heap, "sin vigilancia dada, el monitor tiene la suya");
        }

        [Test]
        public void AFailingHeapProbeIsDropped()
        {
            var m = new PerformanceMonitor();
            int partial = 0;
            m.CollectionProbe = () => partial;
            m.HeapProbe = () => throw new InvalidOperationException("sonda");
            Frame(m, 0.1, () => partial++);
            Assert.IsNull(m.HeapProbe);
            Assert.AreEqual(0, m.Heap.Samples);
        }

        [Test]
        public void ThePerformanceReportGivesTheRetainedMemoryAndItsTrend()
        {
            GameManager game = GameComposition.CreateGame(new GameConfig { Seed = 90 });
            game.Start();
            try
            {
                var model = new PerformanceModel();
                model.Refresh(game, null, 0);
                StringAssert.DoesNotContain("RETENIDA", model.MemoryText, "sin sonda de memoria ocupada no hay línea de retenida");

                int full = 0;
                long heap = 48 * Mb;
                game.Performance.CollectionProbe = () => full;
                game.Performance.FullCollectionProbe = () => full;
                game.Performance.HeapProbe = () => heap;
                Frame(game.Performance, 1);
                model.Invalidate();
                model.Refresh(game, null, 1);
                StringAssert.EndsWith(" · RETENIDA SIN LECTURA TRAS RECOLECCIÓN", model.MemoryText);

                full++;
                Frame(game.Performance, 1);
                model.Invalidate();
                model.Refresh(game, null, 2);
                StringAssert.EndsWith(" · RETENIDA 48.0 MB TRAS RECOLECCIÓN · TENDENCIA EN MEDICIÓN (1/5 TRAMOS)", model.MemoryText);

                for (int i = 0; i < 4; i++)
                {
                    full++;
                    Frame(game.Performance, 60);
                }

                model.Invalidate();
                model.Refresh(game, null, 3);
                StringAssert.EndsWith(" · RETENIDA 48.0 MB TRAS RECOLECCIÓN · ESTABLE EN 4 MIN", model.MemoryText);

                for (int i = 0; i < 6; i++)
                {
                    heap += 2 * Mb;
                    full++;
                    Frame(game.Performance, 60);
                }

                model.Invalidate();
                model.Refresh(game, null, 4);
                StringAssert.Contains(" · RETENIDA 60.0 MB TRAS RECOLECCIÓN · CRECE ", model.MemoryText);
                StringAssert.EndsWith(" KB/MIN EN 10 MIN", model.MemoryText);
                StringAssert.StartsWith("MEMORIA: SIN SONDA DE ASIGNACIONES", model.MemoryText, "la línea conserva su principio");
            }
            finally
            {
                game.Dispose();
            }
        }

        [Test]
        public void ConsoleNumbersAndMinutesMatchTheReportsWithoutAllocating()
        {
            var sb = new StringBuilder(64);
            foreach (long v in new[] { 0L, 7L, 10L, 99L, 100L, 123456789L, -42L, long.MaxValue, long.MinValue })
            {
                TextCompose.AppendInt(sb, v);
                Assert.AreEqual(v.ToString(System.Globalization.CultureInfo.InvariantCulture), sb.ToString());
                sb.Clear();
            }

            for (long m = -3; m <= 1500; m++)
            {
                TextCompose.AppendMinutes(sb, m);
                Assert.AreEqual(FrontAlertState.Minutes(m), sb.ToString(), "minutos " + m);
                sb.Clear();
            }

            TextCompose.AppendPadded(sb, 5, 2).Append('/');
            TextCompose.AppendPadded(sb, 123, 2);
            Assert.AreEqual("05/123", sb.ToString());
            sb.Clear();

            string text = "HACE 12 MIN";
            string held = text;
            sb.Append("HACE 12 MIN");
            Assert.IsFalse(TextCompose.Commit(sb, ref held));
            Assert.AreSame(text, held, "texto igual: la misma cadena");
            Assert.AreEqual(0, sb.Length);
            sb.Append("HACE 13 MIN");
            Assert.IsTrue(TextCompose.Commit(sb, ref held));
            Assert.AreEqual("HACE 13 MIN", held);
            string none = null;
            Assert.IsTrue(TextCompose.Commit(sb, ref none));
            Assert.AreEqual(string.Empty, none);

            // Recomponer un texto que no cambia no asigna memoria (el primer paso calienta el compilador).
            Recompose(sb, ref held, 500);
            long before = GC.GetAllocatedBytesForCurrentThread();
            Recompose(sb, ref held, 500);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0, bytes);
            Assert.AreEqual("HACE 13 MIN", held);
        }

        private static void Recompose(StringBuilder sb, ref string held, int times)
        {
            for (int i = 0; i < times; i++)
            {
                TextCompose.AppendMinutes(sb.Append("HACE "), 13);
                TextCompose.AppendInt(sb, i);
                sb.Clear();
                TextCompose.AppendMinutes(sb.Append("HACE 1 H 0"), 5);
                sb.Clear();
                TextCompose.AppendMinutes(sb.Append("HACE "), 13);
                TextCompose.Commit(sb, ref held);
            }
        }

        private static void Frame(PerformanceMonitor m, double seconds, Action during = null)
        {
            m.BeginFrame(seconds);
            during?.Invoke();
            m.EndFrame();
        }
    }
}
