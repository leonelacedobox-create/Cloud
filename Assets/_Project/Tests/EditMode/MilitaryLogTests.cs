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

        /// <summary>La línea de teletipo como la escribía el formato hasta la 0.0.95: la hora con <c>string.Format</c>.</summary>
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
        /// La radio (0.0.95) escribe la hora y las repeticiones sin crear cadenas: la línea es la de siempre a cualquier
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

        /// <summary>
        /// La normalización (0.0.95) usa tal cual el texto ya redactado en estilo de radio: el parte y el origen son los de
        /// siempre para cualquier texto (blancos, controles, '!' y '¡', minúsculas con y sin tilde, pares sustitutos,
        /// vacíos), el ya normalizado es la misma cadena (o esa cadena con el punto final) y emitirlo no asigna memoria.
        /// </summary>
        [Test]
        public void ARadioStyleReportIsKeptAsWrittenAndEveryOtherIsNormalizedAsBefore()
        {
            string[] pieces =
            {
                "A", "B", "Z", "0", "9", "a", "z", "é", "É", "ñ", "Ñ", "ı", "ß", "ü", "·", "›", "→", "-", ".", "?", ":", ",", " ", " ", " ", "  ",
                "\t", "\n", "\r", "\u00A0", "\u2003", "\u200B", "\u0001", "!", "¡", "\U00010428", "\U0001D400", "\uD800",
            };
            var rng = new Random(920);
            var log = new MilitaryLog(64, coalesceWindowTicks: 0);
            var sb = new System.Text.StringBuilder();
            System.Globalization.CultureInfo before = System.Globalization.CultureInfo.CurrentCulture;
            int compared = 0, kept = 0, closed = 0, rejected = 0, keptOrigins = 0;
            try
            {
                System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");
                for (int n = 0; n < 40000; n++)
                {
                    string origin = Random(rng, sb, pieces, n % 7 == 0 ? 0 : 1 + rng.Next(4), n % 3 == 0);
                    string message = Random(rng, sb, pieces, 1 + rng.Next(n % 5 == 0 ? 3 : 9), n % 2 == 0);
                    string expectedOrigin = OriginBefore(origin);
                    string expectedMessage = MessageBefore(message);
                    if (expectedMessage == null)
                    {
                        Assert.Throws<ArgumentException>(() => log.Routine(LogChannel.Command, origin, message), "Vacío: " + message);
                        rejected++;
                        continue;
                    }

                    LogEntry e = log.Routine(LogChannel.Command, origin, message);
                    Assert.AreEqual(expectedMessage, e.Message, "Parte: " + message);
                    Assert.AreEqual(expectedOrigin, e.Origin, "Origen: " + origin);
                    // Los que llevan sustitutos siguen el camino completo: dicen lo mismo, en otra cadena.
                    if (expectedMessage == message && !HasSurrogate(message))
                    {
                        Assert.AreSame(message, e.Message, "El parte ya redactado no se copia: " + message);
                        kept++;
                    }
                    else if (expectedMessage == message + "." && !HasSurrogate(message))
                    {
                        closed++;
                    }

                    if (origin != null && expectedOrigin == origin && !HasSurrogate(origin))
                    {
                        Assert.AreSame(origin, e.Origin, "El origen ya redactado no se copia: " + origin);
                        keptOrigins++;
                    }

                    compared++;
                }
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentCulture = before;
            }

            // Sin asignar: partes redactados, con punto final o con su signo, y repetidos (que se consolidan).
            string[] ready = { "CONVOY 3 SALE DE BC HACIA PN · ETA D+1 06:05.", "¿ESTADO DEL SECTOR 3?", "INVENTARIO:", "PASO POR DIN › PN → BC.", "ÑANDÚ ÍÓÚ É."};
            var quiet = new MilitaryLog(64, coalesceWindowTicks: 50);
            quiet.AttachClock(_clock);
            for (int i = 0; i < ready.Length; i++) quiet.Routine(LogChannel.Logistics, "LOG-CONV", ready[i]);
            quiet.Routine(LogChannel.Logistics, "LOG-CONV", ready[ready.Length - 1]);
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            for (int r = 0; r < 3; r++)
            {
                for (int i = 0; i < ready.Length; i++)
                {
                    quiet.Routine(LogChannel.Logistics, "LOG-CONV", ready[i]);
                    quiet.Routine(LogChannel.Logistics, "LOG-CONV", ready[i]);
                }
            }

            long spent = GC.GetAllocatedBytesForCurrentThread() - b0;
            Assert.AreEqual(ready.Length * 4, quiet.Count);
            for (int i = 0; i < quiet.Count; i++)
            {
                Assert.AreSame(ready[i % ready.Length], quiet[i].Message);
                Assert.AreEqual("LOG-CONV", quiet[i].Origin);
                Assert.AreEqual(i < ready.Length - 1 ? 1 : 2, quiet[i].Repeat);
            }

            long copy0 = GC.GetAllocatedBytesForCurrentThread();
            quiet.Routine(LogChannel.Logistics, "log-conv", "paso por din");
            long copied = GC.GetAllocatedBytesForCurrentThread() - copy0;

            Assert.AreEqual("PASO POR DIN.", quiet.Latest.Message);
            Assert.AreEqual("LOG-CONV", quiet.Latest.Origin);
            TestContext.WriteLine("NORMALIZACIÓN: " + compared + " partes comparados · " + rejected + " vacíos · " + kept + " sin copiar · " + closed
                + " con el punto final · " + keptOrigins + " orígenes sin copiar · REDACTADOS " + spent + " B · POR REDACTAR " + copied + " B");
            Assert.Greater(kept, 1000);
            Assert.Greater(closed, 1000);
            Assert.Greater(keptOrigins, 1000);
            Assert.Greater(rejected, 100);
            Assert.Greater(compared - kept - closed, 10000);
            Assert.AreEqual(0, spent, "Emitir un parte ya redactado no asigna.");
            Assert.Greater(copied, 0);
        }

        /// <summary>
        /// Un parte redactado en un búfer (0.0.95) es el mismo parte que con su texto como cadena, para cualquier texto, y se
        /// publica con una sola cadena: la del parte con su punto final, sin la copia que lo añadía.
        /// </summary>
        [Test]
        public void AReportComposedInABufferIsTheSameReportWithItsOnlyString()
        {
            string[] pieces =
            {
                "A", "B", "Z", "0", "9", "a", "z", "é", "É", "ñ", "Ñ", "ı", "ß", "ü", "·", "›", "→", "-", ".", "?", ":", ",", " ", " ", " ", "  ",
                "\t", "\n", "\r", "\u00A0", "\u2003", "\u200B", "\u0001", "!", "¡", "\U00010428", "\U0001D400", "\uD800",
            };
            var rng = new Random(950);
            var plain = new MilitaryLog(64, coalesceWindowTicks: 0);
            var composed = new MilitaryLog(64, coalesceWindowTicks: 0);
            var sb = new System.Text.StringBuilder();
            var t = new Core.Text.TextComposer(16);
            int compared = 0, closed = 0, rejected = 0;
            for (int n = 0; n < 20000; n++)
            {
                string origin = Random(rng, sb, pieces, n % 7 == 0 ? 0 : 1 + rng.Next(4), n % 3 == 0);
                string message = Random(rng, sb, pieces, 1 + rng.Next(n % 5 == 0 ? 3 : 9), n % 2 == 0);
                Precedence p = (Precedence)(n % 4);
                t.Begin().Add(message);
                if (MessageBefore(message) == null)
                {
                    Assert.Throws<ArgumentException>(() => composed.Post(LogChannel.Command, p, origin, t), "Vacío: " + message);
                    rejected++;
                    continue;
                }

                LogEntry a = plain.Post(LogChannel.Command, p, origin, message);
                LogEntry b = composed.Post(LogChannel.Command, p, origin, t);
                Assert.AreEqual(a.Message, b.Message, "Parte: " + message);
                Assert.AreEqual(a.Origin, b.Origin, "Origen: " + origin);
                Assert.AreEqual(a.Precedence, b.Precedence);
                if (a.Message == message + "." && !HasSurrogate(message)) closed++;
                compared++;
            }

            Assert.Greater(compared, 10000);
            Assert.Greater(closed, 1000);
            Assert.Greater(rejected, 100);

            // Lo que asigna: el parte como cadena ya terminada asigna la entrada; redactado sin su punto, la entrada y una cadena.
            string ready = "CONVOY 3 SALE DE BC HACIA DIN › PN POR LA N-IV: 42 KM, LLEGADA ESTIMADA EN 1 H 5 MIN.";
            var one = new MilitaryLog(64, coalesceWindowTicks: 0);
            var other = new MilitaryLog(64, coalesceWindowTicks: 0);
            for (int i = 0; i < 80; i++)
            {
                one.Routine(LogChannel.Logistics, "LOG-CONV", "CALENTAMIENTO " + i + ".");
                other.Routine(LogChannel.Logistics, "LOG-CONV", "CALENTAMIENTO " + i + ".");
            }

            var draft = new Core.Text.TextComposer(128);
            draft.Begin().Add(ready.AsSpan(0, ready.Length - 1));
            long s0 = GC.GetAllocatedBytesForCurrentThread();
            one.Post(LogChannel.Logistics, Precedence.Routine, "LOG-CONV", ready);
            long s1 = GC.GetAllocatedBytesForCurrentThread();
            LogEntry made = other.Post(LogChannel.Logistics, Precedence.Routine, "LOG-CONV", draft);
            long s2 = GC.GetAllocatedBytesForCurrentThread();
            string copy = new string('X', ready.Length);
            long s3 = GC.GetAllocatedBytesForCurrentThread();
            Assert.AreEqual(ready, made.Message);
            Assert.AreEqual(ready, draft.ToString(), "El búfer se queda con el punto final.");
            Assert.AreEqual(s3 - s2, (s2 - s1) - (s1 - s0), "Redactado en el búfer, el parte crea una sola cadena: la suya.");
            Assert.AreEqual(ready.Length, copy.Length);

            // Con su signo final ('?' o ':') no se le añade nada; uno que no está en estilo de radio se normaliza como siempre.
            draft.Begin().Add("¿ESTADO DEL SECTOR 3?");
            Assert.AreEqual("¿ESTADO DEL SECTOR 3?", other.Post(LogChannel.Command, Precedence.Routine, "MANDO", draft).Message);
            draft.Begin().Add("INVENTARIO:");
            Assert.AreEqual("INVENTARIO:", other.Post(LogChannel.Command, Precedence.Routine, "MANDO", draft).Message);
            draft.Begin().Add("  paso   por din ! ");
            Assert.AreEqual("PASO POR DIN.", other.Post(LogChannel.Command, Precedence.Routine, "mando", draft).Message);
            Assert.AreEqual("MANDO", other.Latest.Origin);
            Assert.Throws<ArgumentNullException>(() => other.Post(LogChannel.Command, Precedence.Routine, "MANDO", (Core.Text.TextComposer)null));
            TestContext.WriteLine("BÚFER: " + compared + " partes comparados · " + closed + " con el punto final · " + rejected + " vacíos");
        }

        private static bool HasSurrogate(string text)
        {
            foreach (char c in text)
            {
                if (char.IsSurrogate(c)) return true;
            }

            return false;
        }

        private static string Random(Random rng, System.Text.StringBuilder sb, string[] pieces, int count, bool plain)
        {
            sb.Clear();
            for (int i = 0; i < count; i++)
            {
                // La mitad, de letras, cifras, signos y espacios sueltos: así abundan los textos ya redactados.
                string p = pieces[rng.Next(plain ? 24 : pieces.Length)];
                if (plain && p == " " && (sb.Length == 0 || sb[sb.Length - 1] == ' ')) continue;
                sb.Append(p);
            }

            return sb.ToString();
        }

        /// <summary>La normalización de siempre: <c>Collapse</c> sin '!' ni '¡', mayúsculas invariantes y punto final.</summary>
        private static string MessageBefore(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return null;
            string text = CollapseBefore(message).ToUpperInvariant();
            if (text.Length == 0) return null;
            char last = text[text.Length - 1];
            return last != '.' && last != '?' && last != ':' ? text + "." : text;
        }

        private static string OriginBefore(string origin)
        {
            if (string.IsNullOrWhiteSpace(origin)) return Callsigns.Command;
            string text = CollapseBefore(origin).ToUpperInvariant();
            return text.Length == 0 ? Callsigns.Command : text;
        }

        private static string CollapseBefore(string text)
        {
            var sb = new System.Text.StringBuilder();
            bool pendingSpace = false;
            foreach (char c in text)
            {
                if (c == '!' || c == '¡') continue;
                if (char.IsWhiteSpace(c) || char.IsControl(c))
                {
                    pendingSpace = sb.Length > 0;
                    continue;
                }

                if (pendingSpace)
                {
                    sb.Append(' ');
                    pendingSpace = false;
                }

                sb.Append(c);
            }

            return sb.ToString();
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
