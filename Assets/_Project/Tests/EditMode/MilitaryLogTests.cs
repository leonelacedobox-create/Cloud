using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Timing;

namespace Retaguardia.Tests
{
    public sealed class MilitaryLogTests
    {
        private ManualClock _clock;
        private MilitaryLog _log;

        [SetUp]
        public void SetUp()
        {
            _clock = new ManualClock { CurrentTick = 0, CurrentTime = CampaignTime.FromComponents(0, 6, 0) };
            _log = new MilitaryLog(16, coalesceWindowTicks: 50);
            _log.AttachClock(_clock);
        }

        [Test]
        public void MessagesAreNormalizedToRadioStyle()
        {
            LogEntry entry = _log.Routine(LogChannel.Logistics, "  convoy  3 ", "salida de base\ncentral ¡confirmada!");
            Assert.AreEqual("CONVOY 3", entry.Origin);
            Assert.AreEqual("SALIDA DE BASE CENTRAL CONFIRMADA.", entry.Message);
            Assert.AreEqual(1, entry.Sequence);
            Assert.AreEqual(1, entry.Repeat);
        }

        [Test]
        public void ExistingTerminalPunctuationIsKept()
        {
            Assert.AreEqual("ESTADO DEL SECTOR 3?", _log.Routine(LogChannel.Combat, "MANDO", "estado del sector 3?").Message);
            Assert.AreEqual("INVENTARIO:", _log.Routine(LogChannel.Industry, "MANDO", "inventario:").Message);
        }

        [Test]
        public void EmptyOriginDefaultsToCommand()
        {
            Assert.AreEqual(Callsigns.Command, _log.Routine(LogChannel.Command, "  ", "recibido").Origin);
        }

        [Test]
        public void EmptyMessageIsRejected()
        {
            Assert.Throws<ArgumentException>(() => _log.Routine(LogChannel.Command, "MANDO", "   "));
            Assert.Throws<ArgumentException>(() => _log.Routine(LogChannel.Command, "MANDO", "!!!"));
            Assert.Throws<ArgumentOutOfRangeException>(() => _log.Post((LogChannel)99, Precedence.Routine, "X", "Y"));
        }

        [Test]
        public void EntriesAreStampedWithClock()
        {
            _clock.CurrentTick = 1234;
            _clock.CurrentTime = CampaignTime.FromComponents(2, 21, 40);
            LogEntry entry = _log.Priority(LogChannel.Combat, "PUENTE NORTE", "contacto");
            Assert.AreEqual(1234, entry.Tick);
            Assert.AreEqual("D+2 21:40", entry.Time.ToString());
        }

        [Test]
        public void RingBufferKeepsNewestAndCountsEvictions()
        {
            for (int i = 0; i < 20; i++)
            {
                _clock.CurrentTick = i * 100; // fuera de la ventana de consolidación
                _log.Routine(LogChannel.System, "NÚCLEO", "parte " + i);
            }

            Assert.AreEqual(16, _log.Count);
            Assert.AreEqual(4, _log.TotalEvicted);
            Assert.AreEqual(20, _log.TotalPosted);
            Assert.AreEqual("PARTE 4.", _log[0].Message);
            Assert.AreEqual("PARTE 19.", _log[15].Message);
            Assert.AreEqual("PARTE 19.", _log.Latest.Message);
            Assert.Throws<ArgumentOutOfRangeException>(() => { LogEntry unused = _log[16]; });
        }

        [Test]
        public void ConsecutiveDuplicatesCoalesceWithinWindow()
        {
            _log.Priority(LogChannel.Industry, "PRENSA 1", "sin latón");
            _clock.CurrentTick = 30;
            LogEntry second = _log.Priority(LogChannel.Industry, "PRENSA 1", "SIN LATÓN.");

            Assert.AreEqual(1, _log.Count);
            Assert.AreEqual(2, second.Repeat);
            Assert.AreEqual(30, second.Tick);
            Assert.AreEqual(1, second.Sequence);
            Assert.AreEqual(1, _log.TotalCoalesced);
            Assert.AreEqual(2, _log.PostedWith(Precedence.Priority));
        }

        [Test]
        public void DuplicatesOutsideWindowOrWithDifferentPrecedenceDoNotCoalesce()
        {
            _log.Priority(LogChannel.Industry, "PRENSA 1", "sin latón");
            _clock.CurrentTick = 51;
            _log.Priority(LogChannel.Industry, "PRENSA 1", "sin latón");
            _log.Immediate(LogChannel.Industry, "PRENSA 1", "sin latón");
            _log.Immediate(LogChannel.Industry, "PRENSA 2", "sin latón");
            Assert.AreEqual(4, _log.Count);
            Assert.AreEqual(0, _log.TotalCoalesced);
        }

        [Test]
        public void CoalescingCanBeDisabled()
        {
            var log = new MilitaryLog(16, 0);
            log.Routine(LogChannel.System, "A", "x");
            log.Routine(LogChannel.System, "A", "x");
            Assert.AreEqual(2, log.Count);
        }

        [Test]
        public void QueryFiltersByChannelAndPrecedenceNewestFirst()
        {
            _clock.CurrentTick = 0;
            _log.Routine(LogChannel.Combat, "S1", "a");
            _log.Immediate(LogChannel.Combat, "S1", "b");
            _log.Flash(LogChannel.Logistics, "C1", "c");
            _log.Routine(LogChannel.Industry, "P1", "d");

            var results = new List<LogEntry>();
            Assert.AreEqual(2, _log.Query(LogFilter.Critical, results));
            Assert.AreEqual("C.", results[0].Message);
            Assert.AreEqual("B.", results[1].Message);

            results.Clear();
            _log.Query(LogFilter.ForChannel(LogChannel.Combat), results);
            Assert.AreEqual(2, results.Count);

            results.Clear();
            Assert.AreEqual(1, _log.Query(LogFilter.All, results, maxResults: 1));
            Assert.AreEqual("D.", results[0].Message);

            Assert.AreEqual(3, _log.CountMatching(new LogFilter(LogChannelMask.Combat | LogChannelMask.Logistics, Precedence.Routine)));
            Assert.AreEqual(2, _log.PostedOn(LogChannel.Combat));
        }

        [Test]
        public void SinksReceiveEveryEmissionIncludingRepeats()
        {
            var sink = new ListLogSink();
            _log.AddSink(sink);
            _log.AddSink(sink); // duplicado ignorado
            _log.Routine(LogChannel.System, "A", "x");
            _log.Routine(LogChannel.System, "A", "x");
            Assert.AreEqual(2, sink.Entries.Count);
            Assert.AreEqual(2, sink.Entries[1].Repeat);
            Assert.IsTrue(_log.RemoveSink(sink));
            _log.Routine(LogChannel.System, "A", "y");
            Assert.AreEqual(2, sink.Entries.Count);
        }

        [Test]
        public void FailingSinkDoesNotStopOthers()
        {
            var good = new ListLogSink();
            _log.AddSink(new ThrowingLogSink());
            _log.AddSink(good);
            Assert.DoesNotThrow(() => _log.Routine(LogChannel.System, "A", "x"));
            Assert.AreEqual(1, good.Entries.Count);
            Assert.AreEqual(1, _log.SinkFailures);
            Assert.IsInstanceOf<InvalidOperationException>(_log.LastSinkException);
        }

        [Test]
        public void ReentrantPostFromSinkIsDeliveredAfterCurrentDispatch()
        {
            var sink = new ListLogSink();
            bool echoed = false;
            sink.OnWrite = entry =>
            {
                if (!echoed)
                {
                    echoed = true;
                    _log.Routine(LogChannel.System, "ECO", "acuse");
                }
            };

            _log.AddSink(sink);
            _log.Routine(LogChannel.System, "A", "origen");
            Assert.AreEqual(2, sink.Entries.Count);
            Assert.AreEqual("ORIGEN.", sink.Entries[0].Message);
            Assert.AreEqual("ACUSE.", sink.Entries[1].Message);
        }

        [Test]
        public void ClearEmptiesBufferButKeepsStatistics()
        {
            _log.Routine(LogChannel.System, "A", "x");
            _log.Clear();
            Assert.AreEqual(0, _log.Count);
            Assert.IsFalse(_log.Latest.IsValid);
            Assert.AreEqual(1, _log.TotalPosted);
            LogEntry next = _log.Routine(LogChannel.System, "A", "x");
            Assert.AreEqual(2, next.Sequence);
        }

        [Test]
        public void RadioFormatUsesFixedColumns()
        {
            _clock.CurrentTime = CampaignTime.FromComponents(0, 6, 0);
            LogEntry entry = _log.Routine(LogChannel.Command, "MANDO RETAGUARDIA", "inicio de operaciones");
            Assert.AreEqual("D+0 06:00 R RUTINA      MANDO        MANDO RETAGUARDIA: INICIO DE OPERACIONES.",
                RadioFormatter.Format(entry));

            _log.Flash(LogChannel.Intel, "S2", "horda en aproximación");
            LogEntry repeated = _log.Flash(LogChannel.Intel, "S2", "horda en aproximación");
            Assert.AreEqual("D+0 06:00 Z FLASH       INTELIGENCIA S2: HORDA EN APROXIMACIÓN. [x2]",
                RadioFormatter.Format(repeated));
        }

        /// <summary>La línea de teletipo como la escribía el formato hasta la 0.0.92: la hora con <c>string.Format</c>.</summary>
        private static string FormatBefore(in LogEntry e)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(e.Time.ToString()).Append(' ').Append(e.Precedence.ToProsign()).Append(' ');
            sb.Append(e.Precedence.ToLabel()).Append(' ', Math.Max(0, LogLabels.PrecedenceLabelWidth - e.Precedence.ToLabel().Length)).Append(' ');
            sb.Append(e.Channel.ToLabel()).Append(' ', Math.Max(0, LogLabels.ChannelLabelWidth - e.Channel.ToLabel().Length)).Append(' ');
            sb.Append(e.Origin).Append(": ").Append(e.Message);
            if (e.Repeat > 1) sb.Append(" [x").Append(e.Repeat.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(']');
            return sb.ToString();
        }

        /// <summary>
        /// La radio (0.0.92) escribe la hora y las repeticiones sin crear cadenas: la línea es la de siempre a cualquier
        /// hora, día y número de repeticiones, en cualquier cultura, y escribirla en un constructor con sitio no asigna;
        /// <see cref="RadioFormatter.Format"/> solo asigna la línea.
        /// </summary>
        [Test]
        public void TheRadioLineWritesItsTimeAsAlwaysWithoutAllocatingIt()
        {
            var days = new[] { 0, 1, 9, 10, 99, 100, 365, 999, 1000, 24855 };
            var repeats = new[] { 1, 2, 9, 10, 99, 100, 299, 300, 1000, 65535 };
            var sb = new System.Text.StringBuilder(512);
            System.Globalization.CultureInfo before = System.Globalization.CultureInfo.CurrentCulture;
            int compared = 0;
            long spent = 0, lines = 0;
            try
            {
                foreach (string culture in new[] { "", "de-CH", "ar-SA", "fa-IR" })
                {
                    System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo(culture);
                    for (int d = 0; d < days.Length; d++)
                    {
                        for (int h = 0; h < 24; h += 5)
                        {
                            for (int m = 0; m < 60; m += 7)
                            {
                                CampaignTime time = CampaignTime.FromComponents(days[d], h, m, (d + m) % 60);
                                int k = d * 31 + h * 7 + m;
                                var e = new LogEntry(k, k, time, (LogChannel)(k % LogLabels.ChannelCount), (Precedence)(k % LogLabels.PrecedenceCount), "S" + (k % 3),
                                    "PARTE " + k + ".", repeats[(k / 3) % repeats.Length]);
                                string expected = FormatBefore(e);
                                Assert.AreEqual(time.ToString(), time.AppendTo(sb.Clear()).ToString(), "La hora de siempre.");
                                sb.Clear();
                                long b0 = GC.GetAllocatedBytesForCurrentThread();
                                RadioFormatter.Append(e, sb);
                                long b1 = GC.GetAllocatedBytesForCurrentThread();
                                string line = RadioFormatter.Format(e);
                                long b2 = GC.GetAllocatedBytesForCurrentThread();
                                Assert.AreEqual(expected, sb.ToString(), culture + ": " + expected);
                                Assert.AreEqual(expected, line);
                                Assert.AreEqual(0, b1 - b0, culture + ": escribir la línea no asigna: " + expected);
                                spent += b2 - b1;
                                lines += (22 + 2 * line.Length + 7) / 8 * 8;
                                compared++;
                            }
                        }
                    }
                }
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentCulture = before;
            }

            Assert.Greater(compared, 1500);
            Assert.AreEqual(lines, spent, "Format asigna solo la línea.");
        }

        [Test]
        public void TextWriterSinkWritesFormattedLinesAboveThreshold()
        {
            var writer = new StringWriter();
            using (var sink = new TextWriterLogSink(writer, ownsWriter: false, minimumPrecedence: Precedence.Priority))
            {
                _log.AddSink(sink);
                _log.Routine(LogChannel.System, "A", "ignorado");
                _log.Priority(LogChannel.System, "A", "registrado");
                Assert.AreEqual(1, sink.LinesWritten);
            }

            StringAssert.Contains("A: REGISTRADO.", writer.ToString());
            StringAssert.DoesNotContain("IGNORADO", writer.ToString());
        }

        [Test]
        public void TranscriptFileHasHeaderAndLines()
        {
            string path = Path.Combine(Path.GetTempPath(), "retaguardia_test_" + Guid.NewGuid().ToString("N") + ".log");
            try
            {
                using (TextWriterLogSink sink = TextWriterLogSink.OpenTranscript(path, "PRUEBA"))
                {
                    _log.AddSink(sink);
                    _log.Flash(LogChannel.Combat, "SECTOR 3", "línea rota");
                }

                string[] lines = File.ReadAllLines(path);
                Assert.AreEqual(2, lines.Length);
                StringAssert.Contains("TRANSCRIPCIÓN DE RADIO // PRUEBA", lines[0]);
                StringAssert.EndsWith("SECTOR 3: LÍNEA ROTA.", lines[1]);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
