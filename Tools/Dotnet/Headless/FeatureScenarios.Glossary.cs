using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using Retaguardia.Simulation.Trends;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int GlDays = 4;

        /// <summary>Todo el tráfico de radio de la campaña, también el que el registro circular ya no retiene.</summary>
        private sealed class TrafficSink : ILogSink
        {
            public readonly List<LogEntry> Entries = new List<LogEntry>();

            public void Write(in LogEntry e) => Entries.Add(e);
        }

        /// <summary>Lector de referencia: cada forma contra cada palabra, por fuerza bruta sobre el texto plegado.</summary>
        private sealed class NaiveGlossary
        {
            private readonly List<(string[] Words, GlossaryEntry Entry)> _forms;

            public NaiveGlossary(GlossaryCatalog g)
            {
                _forms = g.Entries.SelectMany(e => e.Forms.Select(f => (TextFold.Words(f).ToArray(), e)))
                    .OrderByDescending(f => f.Item1.Length).ThenBy(f => f.e.Index).Select(f => (f.Item1, f.e)).ToList();
            }

            public List<string> Scan(string text)
            {
                var words = new List<(int Start, int Length, string Folded)>();
                int i = 0;
                while (i < text.Length)
                {
                    if (!char.IsLetterOrDigit(text[i]))
                    {
                        i++;
                        continue;
                    }

                    int s = i;
                    while (i < text.Length && char.IsLetterOrDigit(text[i])) i++;
                    words.Add((s, i - s, TextFold.FoldText(text.Substring(s, i - s))));
                }

                var result = new List<string>();
                int w = 0;
                while (w < words.Count)
                {
                    int used = 0;
                    foreach ((string[] fw, GlossaryEntry entry) in _forms)
                    {
                        if (w + fw.Length > words.Count) continue;
                        bool ok = true;
                        for (int k = 0; k < fw.Length && ok; k++) ok = words[w + k].Folded == fw[k];
                        if (!ok) continue;
                        int end = words[w + fw.Length - 1].Start + words[w + fw.Length - 1].Length;
                        result.Add(words[w].Start + ":" + (end - words[w].Start) + ":" + entry.Id);
                        used = fw.Length;
                        break;
                    }

                    w += used > 0 ? used : 1;
                }

                return result;
            }
        }

        /// <summary>
        /// 0.0.75: ayuda contextual y glosario sobre una campaña real de cuatro jornadas con Base Central en producción, el
        /// frente en explotación intensiva y el operador de alertas. Todo el tráfico de radio pasa por el lector de términos
        /// y por un lector de referencia de fuerza bruta: los dos tienen que dar los mismos tramos. Cada seis horas el oficial
        /// abre la ayuda sobre una pestaña distinta y el último parte PRIORITARIO o superior: sección de la pestaña, términos
        /// del parte, lecturas en vivo contra el indicador leído a mano, serie de TENDENCIAS contra el registrador y menciones
        /// en la radio contra un recuento directo del registro. Al final: el grafo de remisiones, la búsqueda de cada voz,
        /// la cobertura del tráfico, que la ayuda no toca la simulación (huella igual a la de la gemela) y el coste.
        /// </summary>
        private static void Glossary(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            GameManager twin = Program.CreateGame(seed);
            var sink = new TrafficSink();
            game.Log.AddSink(sink);
            game.Start();
            twin.Start();
            int tps = game.Config.TicksPerSecond;
            GameCatalog catalog = game.Context.Services.Get<GameCatalog>();
            GlossaryCatalog g = catalog.Glossary;
            var matcher = new GlossaryMatcher(g);
            var naive = new NaiveGlossary(g);

            // ---------------------------------------------------------------- Catálogo
            string[] tabs = catalog.Settings.Where(d => d.Id.StartsWith("set.key.tab.", StringComparison.Ordinal)).Select(d => d.Id.Substring("set.key.tab.".Length)).ToArray();
            bool everyTab = tabs.Length == Enum.GetValues(typeof(CommandTab)).Length && tabs.All(t => g.SectionForTab(t) != null);
            var unresolved = new List<string>();
            int readings = 0;
            foreach (GlossaryEntry e in g.Entries)
                foreach (GlossaryReading r in e.Readings)
                {
                    readings++;
                    if (!game.Context.Gauges.TryResolve(r.Gauge, out _)) unresolved.Add(e.Id + " " + r.Gauge);
                }

            int trendLinks = g.Entries.Count(e => e.Trend != null);
            Line(string.Format(CultureInfo.InvariantCulture, "GLOSARIO: {0} SECCIONES · {1} TÉRMINOS Y {2} FICHAS DEL CATÁLOGO · {3} FORMAS RECONOCIBLES · {4} CEDIDAS · {5} LECTURAS · {6} ENLACES A TENDENCIAS",
                g.Sections.Count, g.Terms, g.Cards, g.Forms, g.Ceded.Count, readings, trendLinks));
            foreach (GlossarySection s in g.Sections)
                Line("  " + s.Name + " (" + string.Join(", ", s.Tabs.Select(t => t.ToUpperInvariant())) + "): " + s.Terms + " TÉRMINOS, " + s.Cards + " FICHAS");
            foreach (string c in g.Ceded) Line("  " + c);
            report.Check("GLOSARIO: cada pestaña de la consola tiene su sección y toda lectura resuelve su indicador en la partida compuesta",
                everyTab && unresolved.Count == 0 && readings > 0);
            if (unresolved.Count > 0) Line("  SIN INDICADOR: " + string.Join(", ", unresolved));

            // ---------------------------------------------------------------- Campaña
            var lg = new AlertLedger(true);
            var lt = new AlertLedger(true);
            var og = new IndustryOperator(IndustryOperator.PlanUpTo(15)) { MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true };
            var ot = new IndustryOperator(IndustryOperator.PlanUpTo(15)) { MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true };
            var help = new HelpModel();
            var tabCycle = (CommandTab[])Enum.GetValues(typeof(CommandTab));
            TrendState trends = game.Context.Services.Get<TrendState>();
            int checks = 0, sectionFaults = 0, contextFaults = 0, readingFaults = 0, trendFaults = 0, mentionFaults = 0, readingChecks = 0;
            var opened = new List<string>();
            for (int minute = 1; minute <= GlDays * 1440; minute++)
            {
                Drive(game, twin, minute, lg, lt, og, ot, tps);
                if (minute % 360 != 0) continue;

                // El oficial abre la ayuda sobre la pestaña del turno y el último parte PRIORITARIO o superior.
                checks++;
                CommandTab tab = tabCycle[(checks - 1) % tabCycle.Length];
                LogEntry part = default;
                for (int i = game.Log.Count - 1; i >= 0; i--)
                {
                    if (game.Log[i].Precedence < Precedence.Priority) continue;
                    part = game.Log[i];
                    break;
                }

                help.Refresh(game);
                help.OpenFor(tab, part.IsValid ? part.Message : string.Empty, "EN EL PARTE #" + part.Sequence + ":");
                help.RefreshLive();
                if (help.TabSection < 0 || help.Sections[help.TabSection] != g.SectionForTab(HelpModel.TabKey(tab))) sectionFaults++;
                var expect = new List<GlossaryEntry>();
                if (part.IsValid) matcher.Terms(part.Message, expect, HelpModel.MaxContext);
                if (!expect.SequenceEqual(help.Context) || (expect.Count > 0 && help.Selected != expect[0])) contextFaults++;
                opened.Add(HelpModel.TabLabel(tab) + " #" + part.Sequence + " → " + (help.Selected != null ? help.Selected.Headword : "SECCIÓN " + help.Section.Name)
                           + " (" + help.Context.Count + " TÉRMINOS)");

                // Lecturas en vivo, serie y menciones de cada término del parte y de una ficha con lectura por turno.
                var probe = new List<GlossaryEntry>(help.Context);
                GlossaryEntry[] withReadings = g.Entries.Where(e => e.Readings.Count > 0).ToArray();
                probe.Add(withReadings[checks % withReadings.Length]);
                GlossaryEntry[] withTrend = g.Entries.Where(e => e.Trend != null).ToArray();
                probe.Add(withTrend[checks % withTrend.Length]);
                foreach (GlossaryEntry e in probe)
                {
                    help.Select(e);
                    help.RefreshLive();
                    for (int r = 0; r < help.Readings.Count; r++)
                    {
                        readingChecks++;
                        HelpReading hr = help.Readings[r];
                        string direct = HelpModel.FormatReading(hr.Definition, game.Context.Gauges.Read(hr.Definition.Gauge));
                        if (!hr.Resolved || hr.Value != direct) readingFaults++;
                    }

                    if (e.Trend != null)
                    {
                        int s = trends.IndexOf(e.Trend.Id);
                        TrendTrack track = trends.Tracks[0];
                        string tail = track.Count > 0 ? "ÚLTIMA MUESTRA " + TrendFormat.Value(e.Trend, track.Latest(s), true) : "SIN MUESTRAS";
                        if (s < 0 || !help.TrendLine.Contains(tail)) trendFaults++;
                    }

                    int count = 0;
                    long last = 0;
                    for (int i = 0; i < game.Log.Count; i++)
                    {
                        if (!matcher.Mentions(game.Log[i].Message, e)) continue;
                        count++;
                        last = game.Log[i].Sequence;
                    }

                    if (count != help.RadioCount || last != help.RadioLast) mentionFaults++;
                }

                help.Hide();
            }

            game.Step(tps);
            twin.Step(tps);
            foreach (string o in opened.Take(8)) Line("  AYUDA " + o);
            report.Check("AYUDA: en cada apertura la sección es la de la pestaña y los términos son los del parte, el primero elegido",
                checks == GlDays * 4 && sectionFaults == 0 && contextFaults == 0);
            Line(string.Format(CultureInfo.InvariantCulture, "AYUDA: {0} APERTURAS · {1} LECTURAS COMPROBADAS ({2} FALLOS) · SERIES {3} FALLOS · MENCIONES {4} FALLOS",
                checks, readingChecks, readingFaults, trendFaults, mentionFaults));
            report.Check("AYUDA: lecturas en vivo iguales al indicador leído a mano, serie igual al registrador y menciones iguales al recuento del registro",
                readingChecks > checks && readingFaults == 0 && trendFaults == 0 && mentionFaults == 0);

            // ---------------------------------------------------------------- Lector contra referencia
            var hits = new List<GlossaryHit>();
            int scanFaults = 0, named = 0;
            var seen = new Dictionary<GlossaryEntry, int>();
            string firstFault = null;
            foreach (LogEntry e in sink.Entries)
            {
                hits.Clear();
                matcher.Scan(e.Message, hits);
                List<string> want = naive.Scan(e.Message);
                if (!want.SequenceEqual(hits.Select(h => h.Start + ":" + h.Length + ":" + h.Entry.Id)))
                {
                    scanFaults++;
                    firstFault = firstFault ?? e.Message;
                }

                if (hits.Count > 0) named++;
                foreach (GlossaryHit h in hits) seen[h.Entry] = seen.TryGetValue(h.Entry, out int n) ? n + 1 : 1;
            }

            int sectionsSeen = g.Sections.Count(s => s.Entries.Any(seen.ContainsKey));
            int sectorCards = g.Entries.Count(e => e.Derived && e.Table == GlossaryTable.Sectors);
            int sectorsSeen = g.Entries.Count(e => e.Derived && e.Table == GlossaryTable.Sectors && seen.ContainsKey(e));
            double share = sink.Entries.Count > 0 ? (double)named / sink.Entries.Count : 0;
            Line(string.Format(CultureInfo.InvariantCulture, "TRÁFICO: {0} PARTES ({1} RETENIDOS AL FINAL) · {2:0.0} % NOMBRAN ALGÚN TÉRMINO · {3} DE {4} FICHAS NOMBRADAS EN {5} DE {6} SECCIONES · {7} DE {8} SECTORES",
                sink.Entries.Count, game.Log.Count, share * 100, seen.Count, g.Entries.Count, sectionsSeen, g.Sections.Count, sectorsSeen, sectorCards));
            Line("  MÁS NOMBRADOS: " + string.Join(" · ", seen.OrderByDescending(p => p.Value).Take(12).Select(p => p.Key.Headword + " " + p.Value)));
            Line("  TÉRMINOS SIN MENCIÓN EN CUATRO JORNADAS: " + string.Join(" ", g.Entries.Where(e => !e.Derived && !seen.ContainsKey(e)).Select(e => e.Headword)));
            if (firstFault != null) Line("  PRIMER DESACUERDO: " + firstFault);
            report.Check("LECTOR: los tramos reconocidos en todo el tráfico coinciden con el lector de referencia de fuerza bruta",
                scanFaults == 0 && sink.Entries.Count > 1000);
            report.Check("LECTOR: más del 85 % de los partes nombra algún término, los seis sectores aparecen y casi todas las secciones",
                share > 0.85 && sectorCards == 6 && sectorsSeen == sectorCards && sectionsSeen >= g.Sections.Count - 2);

            // ---------------------------------------------------------------- Remisiones y búsqueda
            var nav = new HelpModel();
            nav.Bind(g, game.Context.Gauges, trends, game.Log);
            nav.Show();
            int linkCount = 0, linkFaults = 0;
            foreach (GlossaryEntry e in g.Entries)
            {
                nav.Select(e);
                GlossaryEntry[] links = nav.Links.ToArray();
                foreach (GlossaryEntry l in links)
                {
                    linkCount++;
                    nav.Follow(l);
                    bool there = nav.Selected == l;
                    bool back = nav.Back() && nav.Selected == e;
                    if (!there || !back || l == e || g.Get(l.Id) != l) linkFaults++;
                }

                if (e.Derived && (e.Parent == null || !e.Parent.Children.Contains(e))) linkFaults++;
            }

            // Grafo de remisiones sin sentido: cuántos grupos de fichas quedan unidos entre sí.
            var neighbours = g.Entries.ToDictionary(e => e, e => new HashSet<GlossaryEntry>());
            foreach (GlossaryEntry e in g.Entries)
            {
                IEnumerable<GlossaryEntry> next = e.SeeAlso.Concat(e.Children);
                if (e.Parent != null) next = next.Append(e.Parent);
                foreach (GlossaryEntry n in next)
                {
                    neighbours[e].Add(n);
                    neighbours[n].Add(e);
                }
            }

            var group = new Dictionary<GlossaryEntry, int>();
            var sizes = new List<int>();
            foreach (GlossaryEntry start in g.Entries)
            {
                if (group.ContainsKey(start)) continue;
                int id = sizes.Count;
                int size = 0;
                var queue = new Queue<GlossaryEntry>();
                queue.Enqueue(start);
                group[start] = id;
                while (queue.Count > 0)
                {
                    GlossaryEntry e = queue.Dequeue();
                    size++;
                    foreach (GlossaryEntry n in neighbours[e])
                    {
                        if (group.ContainsKey(n)) continue;
                        group[n] = id;
                        queue.Enqueue(n);
                    }
                }

                sizes.Add(size);
            }

            int largest = sizes.Max();

            int isolated = g.Entries.Count(e => !e.Derived && e.SeeAlso.Count == 0 && e.Children.Count == 0);
            int searchFaults = 0;
            foreach (GlossaryEntry e in g.Entries)
            {
                nav.SetQuery(e.Headword);
                if (nav.Rows.Count == 0 || nav.Score(nav.Rows[0].Entry, TextFold.Key(e.Headword), TextFold.Key(e.Headword).Split(' ')) != 0 ||
                    !nav.Rows.Any(r => r.Entry == e)) searchFaults++;
            }

            nav.SetQuery(string.Empty);
            Line(string.Format(CultureInfo.InvariantCulture, "REMISIONES: {0} SEGUIDAS Y DESHECHAS CON ATRÁS ({1} FALLOS) · {2} GRUPOS UNIDOS, EL MAYOR DE {3} DE {4} FICHAS · {5} TÉRMINOS SIN REMISIÓN · BÚSQUEDA DE CADA VOZ: {6} FALLOS",
                linkCount, linkFaults, sizes.Count, largest, g.Entries.Count, isolated, searchFaults));
            report.Check("REMISIONES: toda remisión lleva a su ficha y ATRÁS devuelve a la de partida, el glosario forma un solo grupo y toda voz se encuentra con prioridad exacta",
                linkFaults == 0 && linkCount > g.Entries.Count && isolated == 0 && searchFaults == 0 && sizes.Count == 1);

            // ---------------------------------------------------------------- La ayuda no toca la simulación
            bool sameHash = game.ComputeStateHash() == twin.ComputeStateHash();
            report.Check("SIMULACIÓN: la partida consultada termina con la misma huella que la gemela sin ayuda", sameHash);

            // ---------------------------------------------------------------- Coste
            string[] texts = sink.Entries.Select(e => e.Message).ToArray();
            foreach (string t in texts.Take(200))
            {
                hits.Clear();
                matcher.Scan(t, hits);
            }

            long chars = texts.Sum(t => (long)t.Length);
            var sw = Stopwatch.StartNew();
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < texts.Length; i++)
            {
                hits.Clear();
                matcher.Scan(texts[i], hits);
            }

            sw.Stop();
            double scanUs = sw.Elapsed.TotalMilliseconds * 1000 / Math.Max(1, texts.Length);
            long scanBytes = GC.GetAllocatedBytesForCurrentThread() - b0;
            var bench = new HelpModel();
            bench.Bind(g, game.Context.Gauges, trends, game.Log);
            sw.Restart();
            long b1 = GC.GetAllocatedBytesForCurrentThread();
            const int opens = 200;
            for (int i = 0; i < opens; i++) bench.OpenFor(tabCycle[i % tabCycle.Length], texts[texts.Length - 1 - i % 50], "EN EL PARTE:");
            sw.Stop();
            double openMs = sw.Elapsed.TotalMilliseconds / opens;
            double openKb = (GC.GetAllocatedBytesForCurrentThread() - b1) / 1024.0 / opens;
            bench.Select("glo.trc");
            bench.RefreshLive();
            long b2 = GC.GetAllocatedBytesForCurrentThread();
            sw.Restart();
            for (int i = 0; i < 20000; i++) bench.RefreshLive();
            sw.Stop();
            double liveUs = sw.Elapsed.TotalMilliseconds * 1000 / 20000;
            long steady = GC.GetAllocatedBytesForCurrentThread() - b2;
            sw.Restart();
            const int queries = 400;
            string[] words = { "trc", "convoy", "integridad", "linea", "racion", "posicion", "alerta", "sector norte" };
            for (int i = 0; i < queries; i++) bench.SetQuery(words[i % words.Length] + (i % 2 == 0 ? string.Empty : " "));
            sw.Stop();
            double queryMs = sw.Elapsed.TotalMilliseconds / queries;
            Line(string.Format(CultureInfo.InvariantCulture,
                "COSTE: LECTOR {0:0.0} µs POR PARTE ({1:0} CARACTERES DE MEDIA) Y {2} B EN {3} PARTES · APERTURA {4:0.000} ms Y {5:0.0} KB · BÚSQUEDA {6:0.000} ms · REFRESCO EN VIVO {7:0.00} µs Y {8} B EN 20 000",
                scanUs, (double)chars / Math.Max(1, texts.Length), scanBytes, texts.Length, openMs, openKb, queryMs, liveUs, steady));
            report.Check("COSTE: lector < 20 µs por parte sin asignar memoria, apertura < 2 ms, búsqueda < 2 ms y refresco en vivo sin asignar",
                scanUs < 20 && scanBytes < 64 && openMs < 2 && queryMs < 2 && steady < 64);
            game.Dispose();
            twin.Dispose();
        }
    }
}
