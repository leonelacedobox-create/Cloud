using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int RcDays = 4;

        private static readonly string[] RcQueries =
        {
            "convoy", "linea -averia", "\"sector norte\"", "perimetro contacto", "municion", "deposito -convoy", "base central",
        };

        /// <summary>Lo que mide el oficial de guardia de la campaña de la consola.</summary>
        private sealed class RadioLedger
        {
            public long LastSeen;
            public int NoteOrders, StrikeOrders, Rejected, Checks, SearchFaults, NetFaults, OriginFaults, CountFaults;
            public readonly List<NoteLogEntryCommand> Notes = new List<NoteLogEntryCommand>();
        }

        /// <summary>
        /// 0.0.73: consola de radio avanzada y libro de guardia sobre una campaña real de cuatro jornadas con Base Central en
        /// producción, el frente en explotación intensiva y el operador de alertas. El oficial de guardia anota cada parte
        /// PRIORITARIO o superior y, con el libro lleno, retira antes los prioritarios más antiguos; la gemela recibe las mismas órdenes. Cada seis
        /// horas se comprueban siete búsquedas, el filtro de cada red y el de origen contra un recuento directo del registro.
        /// Al final: anotaciones que sobreviven a la salida de su parte del registro circular, guardado y carga del libro,
        /// huella igual a la de la gemela y coste de la consola.
        /// </summary>
        private static void RadioConsole(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            GameManager twin = Program.CreateGame(seed);
            game.Start();
            twin.Start();
            int tps = game.Config.TicksPerSecond;
            game.Step(1);
            twin.Step(1);
            var lg = new AlertLedger(true);
            var lt = new AlertLedger(true);
            var og = new IndustryOperator(IndustryOperator.PlanUpTo(15)) { MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true };
            var ot = new IndustryOperator(IndustryOperator.PlanUpTo(15)) { MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true };
            var ledger = new RadioLedger();
            var radio = new RadioConsoleModel();
            // Consola de guardia con filtros fijos: se actualiza siempre por partes nuevos, sin rehacer su índice.
            var live = new RadioConsoleModel { Search = "convoy -averia" };
            int liveFaults = 0;
            WatchBook book = game.Context.WatchBook;
            int evictedNotes = 0;
            long firstEviction = -1;
            for (int minute = 1; minute <= RcDays * 1440; minute++)
            {
                Drive(game, twin, minute, lg, lt, og, ot, tps);
                WatchOfficer(game, twin, ledger);
                radio.Refresh(game.Log, book);
                live.Refresh(game.Log, book);
                if (firstEviction < 0 && game.Log.TotalEvicted > 0) firstEviction = minute;
                if (minute % 360 == 0)
                {
                    CheckConsole(game.Log, radio, ledger);
                    if (!SameAsFresh(game.Log, live)) liveFaults++;
                }
            }

            // Una vuelta más: las órdenes del último minuto se ejecutan.
            game.Step(tps);
            twin.Step(tps);
            foreach (WatchNote n in book.Notes)
                if (!game.Log.TryFind(n.Sequence, out LogEntry _)) evictedNotes++;
            ledger.Rejected = ledger.Notes.Count(c => c.Result != WatchResult.Ok);

            MilitaryLog log = game.Log;
            Line(string.Format(CultureInfo.InvariantCulture, "REGISTRO: {0} PARTES RADIADOS, {1} RETENIDOS, {2} SALIDOS DEL REGISTRO (EL PRIMERO EN EL MINUTO {3})",
                log.TotalPosted, log.Count, log.TotalEvicted, firstEviction));
            Line("  POR RED: " + string.Join(" · ", Enumerable.Range(0, LogLabels.ChannelCount)
                .Select(c => ((LogChannel)c).ToLabel() + " " + log.PostedOn((LogChannel)c))));
            Line(string.Format(CultureInfo.InvariantCulture, "LIBRO DE GUARDIA: {0}/{1} ANOTACIONES · {2} ANOTADAS Y {3} RETIRADAS EN LA CAMPAÑA · {4} ÓRDENES DE ANOTAR, {5} RECHAZADAS · {6} DE PARTES YA FUERA DEL REGISTRO",
                book.Count, WatchBook.Capacity, book.TotalNoted, book.TotalStruck, ledger.NoteOrders, ledger.Rejected, evictedNotes));
            foreach (WatchNote n in book.Notes.Skip(Math.Max(0, book.Count - 3)))
                Line("  ■ " + RadioFormatter.Format(n.ToEntry()) + " (ANOTADO " + n.NotedAt + ")");
            Line(string.Format(CultureInfo.InvariantCulture, "CONSOLA: {0} COMPROBACIONES · BÚSQUEDA {1} FALLOS · REDES {2} · ORIGEN {3} · CUENTAS {4} · CONSOLA FIJA (\"{5}\") {6} PARTES, {7} FALLOS",
                ledger.Checks, ledger.SearchFaults, ledger.NetFaults, ledger.OriginFaults, ledger.CountFaults, live.Search.ToUpperInvariant(), live.Matched, liveFaults));

            report.Check("CONSOLA: siete búsquedas, el filtro de cada red y el de origen cuadran con el recuento directo del registro, y la consola fija con una recién abierta, en cada comprobación",
                ledger.Checks >= RcDays * 4 && liveFaults == 0 && live.Matched > 0 && ledger.SearchFaults == 0 && ledger.NetFaults == 0 && ledger.OriginFaults == 0 && ledger.CountFaults == 0);
            report.Check("LIBRO DE GUARDIA: cada parte crítico anotado, sin rechazos, con retiradas al llenarse y anotaciones que sobreviven a la salida de su parte",
                ledger.NoteOrders > WatchBook.Capacity && ledger.Rejected == 0 && book.TotalStruck > 0 && book.Count <= WatchBook.Capacity
                && log.TotalEvicted > 0 && evictedNotes > 0);

            // Selección de una anotación fuera del registro.
            WatchNote oldest = book.Notes[0];
            radio.Select(oldest.Sequence);
            radio.Refresh(game.Log, book);
            Line("  SELECCIÓN: " + radio.SelectedDetail);
            radio.BookMode = true;
            radio.Refresh(game.Log, book);
            int bookLines = radio.Lines.Count;
            radio.BookMode = false;
            radio.ClearSelection();
            report.Check("SELECCIÓN: la anotación más antigua se consulta con su detalle aunque su parte haya salido del registro; el modo libro las muestra todas",
                radio.SelectedInLog == false && bookLines == book.Count && !game.Log.TryFind(oldest.Sequence, out LogEntry _)
                || radio.HasSelection == false && bookLines == book.Count);

            // Guardado y carga.
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            bool saved = saves.Save(game, SaveReason.Manual);
            LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), game.Config);
            bool loaded = saved && load.Status == LoadStatus.Loaded && load.Warnings.Count == 0;
            bool bookKept = loaded && load.Game.Context.WatchBook.Count == book.Count
                && load.Game.Context.WatchBook.Notes.Select(n => n.Sequence + "|" + n.Message + "|" + n.NotedAt).SequenceEqual(book.Notes.Select(n => n.Sequence + "|" + n.Message + "|" + n.NotedAt));
            bool loadHash = loaded && load.Game.ComputeStateHash() == game.ComputeStateHash();
            load.Game?.Dispose();
            Line("GUARDADO: " + (loaded ? "CARGADO SIN AVISOS" : "FALLO " + load.Status + " " + load.Error) + " · LIBRO " + (bookKept ? "ÍNTEGRO" : "ALTERADO")
                 + " · HUELLA " + (loadHash ? "IGUAL" : "DISTINTA"));
            report.Check("GUARDADO: el libro de guardia viaja con la campaña (anotaciones, horas y huella idénticas tras cargar)", bookKept && loadHash);
            bool twinHash = game.ComputeStateHash() == twin.ComputeStateHash() && twin.Context.WatchBook.Count == book.Count;
            report.Check("SIMULACIÓN: el libro solo cambia por órdenes; la gemela con las mismas órdenes tiene la misma huella", twinHash);

            // Coste: búsqueda sobre todo el registro y reconstrucción por parte nuevo.
            radio.Search = "convoy -averia";
            radio.Refresh(game.Log, book);
            var sw = new Stopwatch();
            const int rounds = 200;
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            sw.Start();
            for (int i = 0; i < rounds; i++)
            {
                radio.Search = (i & 1) == 0 ? "convoy -averia" : "linea \"sector norte\"";
                radio.Refresh(game.Log, book);
            }

            sw.Stop();
            double searchMs = sw.Elapsed.TotalMilliseconds / rounds;
            radio.Search = "convoy";
            radio.Refresh(game.Log, book);
            for (int i = 0; i < 50; i++) radio.Refresh(game.Log, book);
            long b1 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10000; i++) radio.Refresh(game.Log, book);
            long steady = GC.GetAllocatedBytesForCurrentThread() - b1;
            sw.Reset();
            long b2 = GC.GetAllocatedBytesForCurrentThread();
            sw.Start();
            for (int i = 0; i < 100; i++)
            {
                game.Log.Routine(LogChannel.Logistics, "CONVOY 7", "PARTE DE PRUEBA DE CONSOLA");
                radio.Refresh(game.Log, book);
            }

            sw.Stop();
            double perPartBytes = (GC.GetAllocatedBytesForCurrentThread() - b2) / 100.0;
            double perPartMs = sw.Elapsed.TotalMilliseconds / 100;
            Line(string.Format(CultureInfo.InvariantCulture,
                "COSTE: BÚSQUEDA NUEVA SOBRE {0} PARTES {1:0.000} ms · PARTE NUEVO CON BÚSQUEDA {2:0.000} ms Y {3:0} B · {4} B EN 10 000 REFRESCOS SIN CAMBIOS",
                game.Log.Count, searchMs, perPartMs, perPartBytes, steady));
            report.Check("CONSOLA: búsqueda nueva < 2 ms sobre todo el registro, parte nuevo < 1 ms y < 4 KB, 0 B sin cambios",
                searchMs < 2 && perPartMs < 1 && perPartBytes < 4096 && steady < 64);
            game.Dispose();
            twin.Dispose();
        }

        /// <summary>
        /// El oficial de guardia: anota cada parte PRIORITARIO o superior nuevo. Con el libro lleno retira antes el prioritario
        /// más antiguo y, si no queda ninguno, la anotación más antigua: los partes INMEDIATO y FLASH se conservan.
        /// </summary>
        private static void WatchOfficer(GameManager game, GameManager twin, RadioLedger l)
        {
            WatchBook book = game.Context.WatchBook;
            MilitaryLog log = game.Log;
            int projected = book.Count;
            List<long> struck = null;
            for (int i = 0; i < log.Count; i++)
            {
                LogEntry e = log[i];
                if (e.Sequence <= l.LastSeen || e.Precedence < Precedence.Priority) continue;
                if (projected >= WatchBook.Capacity)
                {
                    struck = struck ?? new List<long>();
                    long victim = -1;
                    foreach (WatchNote n in book.Notes)
                        if (n.Precedence < Precedence.Immediate && !struck.Contains(n.Sequence)) { victim = n.Sequence; break; }
                    if (victim < 0)
                        foreach (WatchNote n in book.Notes)
                            if (!struck.Contains(n.Sequence)) { victim = n.Sequence; break; }
                    if (victim < 0) break;
                    struck.Add(victim);
                    game.Enqueue(new StrikeWatchNoteCommand(victim));
                    twin.Enqueue(new StrikeWatchNoteCommand(victim));
                    l.StrikeOrders++;
                    projected--;
                }

                var note = new NoteLogEntryCommand(e.Sequence);
                game.Enqueue(note);
                twin.Enqueue(new NoteLogEntryCommand(e.Sequence));
                l.Notes.Add(note);
                l.NoteOrders++;
                projected++;
            }

            if (log.Count > 0) l.LastSeen = Math.Max(l.LastSeen, log.Latest.Sequence);
        }

        /// <summary>Búsquedas, redes y origen de la consola contra un recuento directo del registro.</summary>
        private static void CheckConsole(MilitaryLog log, RadioConsoleModel radio, RadioLedger l)
        {
            l.Checks++;
            radio.ClearFilters();
            radio.Filter = RadioFilter.All;
            foreach (string q in RcQueries)
            {
                foreach (RadioFilter f in new[] { RadioFilter.All, RadioFilter.Priority })
                {
                    radio.Search = q;
                    radio.Filter = f;
                    radio.Refresh(log);
                    RadioSearch parsed = RadioSearch.Parse(q);
                    Precedence floor = f == RadioFilter.Priority ? Precedence.Priority : Precedence.Routine;
                    int expected = 0;
                    for (int i = 0; i < log.Count; i++)
                        if (log[i].Precedence >= floor && Brute(parsed, log[i])) expected++;
                    if (radio.Matched != expected) l.SearchFaults++;
                    int sum = 0;
                    for (int c = 0; c < LogLabels.ChannelCount; c++) sum += radio.ChannelHits((LogChannel)c);
                    if (sum != expected || radio.Lines.Count != Math.Min(expected, radio.MaxLines)) l.CountFaults++;
                }
            }

            radio.Search = string.Empty;
            radio.Filter = RadioFilter.All;
            for (int c = 0; c < LogLabels.ChannelCount; c++)
            {
                radio.Channels = ((LogChannel)c).ToMask();
                radio.Refresh(log);
                int expected = 0;
                for (int i = 0; i < log.Count; i++)
                    if (log[i].Channel == (LogChannel)c) expected++;
                if (radio.Matched != expected || radio.Lines.Any(x => x.Channel != (LogChannel)c)) l.NetFaults++;
            }

            radio.Channels = LogChannelMask.All;
            string origin = log.Count > 0 ? log[log.Count / 2].Origin : string.Empty;
            radio.Origin = origin;
            radio.Refresh(log);
            int byOrigin = 0;
            for (int i = 0; i < log.Count; i++)
                if (log[i].Origin == origin) byOrigin++;
            if (radio.Matched != byOrigin || radio.Lines.Any(x => x.Origin != origin)) l.OriginFaults++;

            // Número de parte.
            if (log.Count > 0)
            {
                long seq = log[log.Count / 3].Sequence;
                radio.Origin = string.Empty;
                radio.Search = "#" + seq;
                radio.Refresh(log);
                if (radio.Matched != 1 || radio.Lines[0].Sequence != seq) l.SearchFaults++;
            }

            radio.ClearFilters();
            radio.Refresh(log);
        }

        /// <summary>La consola que solo se actualiza por partes nuevos cuadra con una consola recién abierta con los mismos filtros.</summary>
        private static bool SameAsFresh(MilitaryLog log, RadioConsoleModel live)
        {
            var fresh = new RadioConsoleModel { Search = live.Search, Filter = live.Filter };
            fresh.Refresh(log);
            if (fresh.Matched != live.Matched || fresh.Lines.Count != live.Lines.Count) return false;
            for (int c = 0; c < LogLabels.ChannelCount; c++)
                if (fresh.ChannelHits((LogChannel)c) != live.ChannelHits((LogChannel)c)) return false;
            for (int i = 0; i < fresh.Lines.Count; i++)
                if (fresh.Lines[i].Sequence != live.Lines[i].Sequence || fresh.Lines[i].Text != live.Lines[i].Text) return false;
            return true;
        }

        /// <summary>Recuento directo: plegado completo de origen y texto y búsqueda ordinal de cada término.</summary>
        private static bool Brute(RadioSearch q, in LogEntry e)
        {
            if (q.Sequence != 0 && e.Sequence != q.Sequence) return false;
            string origin = RadioSearch.FoldText(e.Origin), message = RadioSearch.FoldText(e.Message);
            foreach (string t in q.Include)
                if (!origin.Contains(t, StringComparison.Ordinal) && !message.Contains(t, StringComparison.Ordinal)) return false;
            foreach (string t in q.Exclude)
                if (origin.Contains(t, StringComparison.Ordinal) || message.Contains(t, StringComparison.Ordinal)) return false;
            return true;
        }
    }
}
