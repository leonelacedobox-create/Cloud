using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using Retaguardia.Progression.Prestige;
using Retaguardia.SaveSystem;
using Retaguardia.Simulation.Records;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int CrDays = 7;

        private const int CrSwapMinute = 3 * 1440 + 8 * 60 + 17;

        private const int CrNextDays = 2;

        /// <summary>
        /// 0.0.80: registro de campaña sobre una campaña real de siete jornadas con Base Central en producción, el frente en
        /// explotación intensiva y el operador de alertas. Aparte se lleva una referencia con lecturas directas de los
        /// contadores en cada medianoche y de los niveles cada 10 minutos: el diario de jornadas, las medias, las mejores
        /// jornadas, las rachas, los máximos, los mínimos y el tiempo sostenido deben cuadrar con ella. Un parte de campaña
        /// por jornada a las 00:00. La gemela se guarda y se carga a mitad de campaña; una partida sin registro (anterior a
        /// la 0.0.80) lo abre en su primer ciclo midiendo la jornada en parte. Al final, repliegue estratégico: la campaña
        /// pasa a la hoja histórica con sus totales y la siguiente lleva el número y las marcas de todas las campañas.
        /// </summary>
        private static void CampaignRecord(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            GameManager twin = Program.CreateGame(seed);
            game.Start();
            twin.Start();
            int tps = game.Config.TicksPerSecond;
            RecordState st = game.Context.Services.Get<RecordState>();
            IReadOnlyList<RecordLine> lines = st.Lines;
            var lg = new AlertLedger(true);
            var lt = new AlertLedger(true);
            var og = new IndustryOperator(IndustryOperator.PlanUpTo(15)) { MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true };
            var ot = new IndustryOperator(IndustryOperator.PlanUpTo(15)) { MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true };

            // Referencia: suma directa de los contadores de cada acumulado y lectura directa de cada nivel.
            double Raw(RecordLine line)
            {
                double sum = 0;
                bool any = false;
                foreach (string key in line.Definition.Gauges)
                {
                    double v = game.Context.Gauges.Read(key);
                    if (double.IsNaN(v)) continue;
                    sum += v;
                    any = true;
                }

                return any ? sum * line.Definition.Scale : double.NaN;
            }

            int n = lines.Count;
            double[] opening = null;
            var midnights = new List<double[]>();
            var extremes = new double[n];
            var extremeAt = new long[n];
            var dayExtremes = new List<double[]>();
            var dayExtreme = Enumerable.Repeat(double.NaN, n).ToArray();
            for (int i = 0; i < n; i++) extremes[i] = double.NaN;
            int totalFaults = 0, totalChecks = 0, swapWarnings = -1, modelFaults = 0, modelChecks = 0, stableRefreshes = 0;
            bool swapHash = false;
            long origin = game.CurrentTime.TotalSeconds / 60;
            var model = new CampaignRecordModel { Active = true };
            long composeBytes = 0;
            int composes = 0;

            for (int minute = 1; minute <= CrDays * 1440; minute++)
            {
                Drive(game, twin, minute, lg, lt, og, ot, tps);
                long now = origin + minute;
                if (minute == 1) opening = lines.Select(l => l.DayStart).ToArray();
                if (now % 10 == 0)
                {
                    for (int i = 0; i < n; i++)
                    {
                        RecordMode mode = lines[i].Definition.Mode;
                        if (mode != RecordMode.Peak && mode != RecordMode.Low) continue;
                        double v = Raw(lines[i]);
                        if (double.IsNaN(v)) continue;
                        bool low = mode == RecordMode.Low;
                        if (double.IsNaN(extremes[i]) || (low ? v < extremes[i] : v > extremes[i]))
                        {
                            extremes[i] = v;
                            extremeAt[i] = now;
                        }

                        if (double.IsNaN(dayExtreme[i]) || (low ? v < dayExtreme[i] : v > dayExtreme[i])) dayExtreme[i] = v;
                    }
                }

                if (now % 1440 == 0)
                {
                    midnights.Add(lines.Select(Raw).ToArray());
                    dayExtremes.Add(dayExtreme);
                    dayExtreme = Enumerable.Repeat(double.NaN, n).ToArray();
                    // La medianoche abre la jornada siguiente con su propia lectura de niveles.
                    for (int i = 0; i < n; i++)
                    {
                        RecordMode mode = lines[i].Definition.Mode;
                        if (mode == RecordMode.Peak || mode == RecordMode.Low) dayExtreme[i] = Raw(lines[i]);
                    }
                }

                if (minute % 60 == 0)
                {
                    for (int i = 0; i < n; i++)
                    {
                        if (lines[i].Definition.Mode != RecordMode.Total) continue;
                        totalChecks++;
                        if (Math.Abs(lines[i].Value - Raw(lines[i])) > 1e-6 * Math.Max(1, Math.Abs(lines[i].Value))) totalFaults++;
                    }
                }

                if (minute == CrSwapMinute)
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

                if (minute % 240 == 0)
                {
                    int version = model.Version;
                    long b0 = GC.GetAllocatedBytesForCurrentThread();
                    model.Refresh(game);
                    composeBytes += GC.GetAllocatedBytesForCurrentThread() - b0;
                    composes++;
                    modelFaults += CheckRecordModel(model, st, version);
                    model.Refresh(game);
                    if (model.Version == version + 1) stableRefreshes++;
                    modelChecks++;
                }
            }

            // Diario contra la referencia de medianoches.
            int ledgerFaults = 0, ledgerChecks = 0;
            for (int d = 0; d < st.Ledger.Count; d++)
            {
                RecordDay day = st.Ledger[d];
                double[] before = d == 0 ? opening : midnights[d - 1];
                double[] after = midnights[d];
                for (int i = 0; i < n; i++)
                {
                    RecordDefinition def = lines[i].Definition;
                    double expect;
                    switch (def.Mode)
                    {
                        case RecordMode.Total:
                        case RecordMode.Streak:
                            expect = after[i] - before[i];
                            break;
                        case RecordMode.Peak:
                        case RecordMode.Low:
                            expect = dayExtremes[d][i];
                            break;
                        default:
                            expect = d == 0 ? (1440 - origin % 1440) / 60.0 : 24;
                            break;
                    }

                    ledgerChecks++;
                    double got = day.Value(i);
                    if (double.IsNaN(expect) != double.IsNaN(got) || (!double.IsNaN(expect) && Math.Abs(expect - got) > 1e-6 * Math.Max(1, Math.Abs(expect)))) ledgerFaults++;
                }
            }

            // Medias, mejores jornadas, rachas, extremos y tiempo sostenido.
            int markFaults = 0, streakFaults = 0, extremeFaults = 0;
            for (int i = 0; i < n; i++)
            {
                RecordLine line = lines[i];
                RecordDefinition def = line.Definition;
                var values = st.Ledger.Select(dd => dd.Value(i)).ToList();
                if (def.Mode == RecordMode.Total)
                {
                    double sum = values.Sum();
                    if (Math.Abs(st.Average(line) * st.ClosedDays - sum) > 1e-6 * Math.Max(1, sum)) markFaults++;
                    double best = values.Count > 0 ? values.Max() : 0;
                    if (best > 0)
                    {
                        int bestDay = st.Ledger[values.IndexOf(best)].Day;
                        if (!line.HasBest || Math.Abs(line.Best - best) > 1e-9 || line.BestDay != bestDay) markFaults++;
                    }
                    else if (line.HasBest)
                    {
                        markFaults++;
                    }
                }
                else if (def.Mode == RecordMode.Streak)
                {
                    int run = 0, longest = 0;
                    foreach (double v in values)
                    {
                        run = v <= 1e-9 ? run + 1 : 0;
                        longest = Math.Max(longest, run);
                    }

                    if (run != line.Streak || longest != line.LongestStreak) streakFaults++;
                }
                else if (def.Mode == RecordMode.Peak || def.Mode == RecordMode.Low)
                {
                    if (!line.HasExtreme || Math.Abs(line.Extreme - extremes[i]) > 1e-9 || line.ExtremeMinute != extremeAt[i]) extremeFaults++;
                }
            }

            long end = origin + CrDays * 1440;
            bool elapsedOk = Math.Abs(st.LineOf("rec.rear.time").Value - (end - origin) / 60.0) < 1e-9;

            // Partes de campaña: uno por medianoche, a las 00:00.
            int reports = 0, reportsAtMidnight = 0, newMarks = 0;
            for (int i = 0; i < game.Log.Count; i++)
            {
                string m = game.Log[i].Message;
                if (m == null || !m.StartsWith("PARTE DE CAMPAÑA DE LA JORNADA D+", StringComparison.Ordinal)) continue;
                reports++;
                if (game.Log[i].Time.TotalSeconds % 86400 == 0) reportsAtMidnight++;
                if (m.Contains("NUEVA MARCA DE UNA JORNADA")) newMarks++;
            }

            RecordState copy = twin.Context.Services.Get<RecordState>();
            bool twinHash = game.ComputeStateHash() == twin.ComputeStateHash();
            bool twinLedger = copy.Ledger.Count == st.Ledger.Count && Enumerable.Range(0, st.Ledger.Count).All(d =>
                Enumerable.Range(0, n).All(i => st.Ledger[d].Value(i).Equals(copy.Ledger[d].Value(i)))) && copy.LastReport == st.LastReport;

            Line(string.Format(CultureInfo.InvariantCulture, "REGISTRO: {0} CIFRAS · {1} JORNADAS CERRADAS · {2} PARTES ({3} EN EL LIBRO, {4} A LAS 00:00, {5} CON NUEVA MARCA) · {6} SOSTENIDAS",
                n, st.ClosedDays, st.Reports, reports, reportsAtMidnight, newMarks, RecordState.Hours(st.LineOf("rec.rear.time").Value)));
            model.Refresh(game);
            foreach (RecordCard card in model.Cards) Line("  " + card.Name + ": " + card.ValueText + " · " + card.TodayText + " · " + card.NoteText);
            foreach (RecordBlock block in model.Blocks)
                Line("  " + block.Label + ": " + string.Join(" · ", block.Rows.Select(r => r.Definition.Abbreviation + " " + r.TotalText)));
            Line("  DIARIO " + string.Join(" ", model.LedgerColumns) + ": " + string.Join(" | ", model.Ledger.Take(4).Select(r => r.Label + " " + string.Join(" ", r.Cells))));
            Line("  RACHAS: " + string.Join(" · ", model.Blocks.SelectMany(b => b.Rows).Where(r => r.Definition.Mode == RecordMode.Streak).Select(r => r.Name + " " + r.TotalText + " " + r.BestText)));
            Line("  EXTREMOS: " + string.Join(" · ", model.Blocks.SelectMany(b => b.Rows).Where(r => r.Definition.Mode == RecordMode.Peak || r.Definition.Mode == RecordMode.Low)
                .Select(r => r.Definition.Abbreviation + " " + r.TotalText + " " + r.BestText)));
            Line("  ÚLTIMO PARTE: " + st.LastReport);
            Line(string.Format(CultureInfo.InvariantCulture, "REFERENCIA: {0} LECTURAS DE ACUMULADOS ({1} FALLOS) · {2} CELDAS DEL DIARIO ({3} FALLOS) · MARCAS {4} · RACHAS {5} · EXTREMOS {6} FALLOS",
                totalChecks, totalFaults, ledgerChecks, ledgerFaults, markFaults, streakFaults, extremeFaults));

            report.Check("CIFRAS: cada acumulado es en todo momento la suma escalada de sus contadores de campaña, sin cifras en blanco",
                totalChecks > 0 && totalFaults == 0 && st.Unresolved.Count == 0);
            report.Check("DIARIO: cada jornada cerrada coincide con la referencia de medianoches (acumulados, rachas, máximos, mínimos y horas)",
                st.Ledger.Count == CrDays && st.ClosedDays == CrDays && ledgerChecks == CrDays * n && ledgerFaults == 0 && !st.Ledger[0].Partial);
            report.Check("MARCAS Y MEDIAS: la mejor jornada de cada acumulado es el máximo del diario y la media es su suma entre jornadas",
                markFaults == 0 && newMarks > 0);
            report.Check("RACHAS, EXTREMOS Y TIEMPO: rachas recontadas sobre el diario, extremos de las lecturas cada 10 minutos con su hora, tiempo sostenido exacto",
                streakFaults == 0 && extremeFaults == 0 && elapsedOk);
            report.Check("PARTES: uno por jornada, todos a las 00:00, con las cifras de cabecera y lo acumulado en campaña",
                st.Reports == CrDays && reports > 0 && reportsAtMidnight == reports && st.LastReport.Contains("EN CAMPAÑA: ") && st.LastReport.Contains("SOSTENIDAS"));
            report.Check("PESTAÑA: el modo REGISTRO DE CAMPAÑA cuadra con el registro en cada comprobación y no recompone sin cambio de revisión",
                modelChecks == CrDays * 6 && modelFaults == 0 && stableRefreshes == modelChecks);

            Line(string.Format(CultureInfo.InvariantCulture, "GUARDADO: LA GEMELA SE GUARDA Y SE CARGA EN {0} ({1} AVISOS, HUELLA {2}) · AL FINAL HUELLA {3}, DIARIO Y PARTE {4}",
                new CampaignTimeText(origin + CrSwapMinute), swapWarnings, swapHash ? "IGUAL" : "DISTINTA", twinHash ? "IGUAL" : "DISTINTA", twinLedger ? "IDÉNTICOS" : "DISTINTOS"));
            report.Check("GUARDADO: la gemela cargada a mitad de campaña termina con la misma huella, el mismo diario y el mismo parte",
                swapWarnings == 0 && swapHash && twinHash && twinLedger);

            // Partida anterior a la 0.0.80: sin registro guardado.
            string oldDetail;
            bool oldOk = OldSaveOpensTheRecord(game, out oldDetail);
            Line("PARTIDA SIN REGISTRO: " + oldDetail);
            report.Check("PARTIDA ANTERIOR: sin registro guardado, carga con el único aviso de estado inicial del registro, lo abre en su primer ciclo y mide esa jornada en parte",
                oldOk);

            // Coste de recomponer el modo.
            Line(string.Format(CultureInfo.InvariantCulture, "COSTE: {0} RECOMPOSICIONES DEL MODO, {1:0.0} KB DE MEDIA", composes, composeBytes / 1024.0 / Math.Max(1, composes)));

            // Repliegue estratégico: la campaña pasa a la hoja histórica.
            var totals = lines.Where(l => l.Definition.Mode == RecordMode.Total || l.Definition.Mode == RecordMode.Elapsed).ToDictionary(l => l.Definition.Id, l => l.Value);
            var bests = lines.Where(l => l.HasBest).ToDictionary(l => l.Definition.Id, l => l.Best);
            twin.Dispose();
            game.Enqueue(new RequestRegroupCommand());
            game.Step(1);
            foreach (RecordLine l in lines)
                if (totals.ContainsKey(l.Definition.Id)) totals[l.Definition.Id] = l.Value;
            RegroupOutcome outcome = RegroupService.Execute(game, cfg => Program.CreateGameUnstarted(cfg));
            game.Dispose();
            if (!outcome.Executed)
            {
                Line("REPLIEGUE NO EJECUTADO: " + outcome.Detail);
                report.Check("REPLIEGUE: la campaña pasa a la hoja histórica con sus totales", false);
                outcome.Game?.Dispose();
                return;
            }

            GameManager next = outcome.Game;
            RecordState fresh = next.Context.Services.Get<RecordState>();
            RecordCampaign first = fresh.History.Count > 0 ? fresh.History[0] : null;
            int carryFaults = 0;
            foreach (var pair in totals)
            {
                if (first == null) break;
                double carried = RecCatalog(next).Records.Get(pair.Key).Mode == RecordMode.Elapsed ? first.Hours : first.Total(pair.Key);
                if (Math.Abs(carried - pair.Value) > 1e-6 * Math.Max(1, pair.Value)) carryFaults++;
                if (Math.Abs(fresh.PastTotal(pair.Key) - pair.Value) > 1e-6 * Math.Max(1, pair.Value)) carryFaults++;
            }

            int markCarry = 0;
            foreach (var pair in bests)
                if (!fresh.PastMark(pair.Key, out RecordMark mark) || Math.Abs(mark.Value - pair.Value) > 1e-9 || mark.Campaign != 1) markCarry++;
            for (int m2 = 1; m2 <= CrNextDays * 1440; m2++) next.Step(tps);
            var nextModel = new CampaignRecordModel { Active = true };
            nextModel.Refresh(next);
            RecordDefinition rounds = RecCatalog(next).Records.Get("rec.ind.rounds");
            string allRounds = nextModel.History.Count == 3 ? nextModel.History[2].Cells[2 + nextModel.HistoryColumns.Skip(2).ToList().IndexOf(rounds.Abbreviation)] : "—";
            string expectAll = RecordState.Number(fresh.PastTotal(rounds.Id) + fresh.LineOf(rounds.Id).Value, rounds.Decimals);
            Line(string.Format(CultureInfo.InvariantCulture, "REPLIEGUE: CAMPAÑA {0} EN CURSO · HOJA {1} · CAMPAÑA 1: {2} JORNADAS, {3} · {4} TOTALES Y {5} MARCAS HEREDADAS ({6}/{7} FALLOS) · MUNICIÓN DE TODAS LAS CAMPAÑAS {8}",
                fresh.Campaign, fresh.History.Count, first?.Days ?? -1, first != null ? RecordState.Hours(first.Hours) : "—", totals.Count, bests.Count, carryFaults, markCarry, allRounds));
            foreach (RecordTableRow row in nextModel.History) Line("  " + row.Label + ": " + string.Join(" ", row.Cells));
            report.Check("REPLIEGUE: la campaña pasa a la hoja histórica con sus totales y sus mejores jornadas; la siguiente lleva el número 2 y suma todas las campañas",
                first != null && first.Campaign == 1 && first.Days == CrDays && carryFaults == 0 && markCarry == 0 && fresh.Campaign == 2 && fresh.PastDays == CrDays
                && fresh.ClosedDays == CrNextDays && nextModel.History.Count == 3 && allRounds == expectAll);
            next.Dispose();
        }

        private static GameCatalog RecCatalog(GameManager game) => game.Context.Services.Get<GameCatalog>();

        /// <summary>Comprueba el modo contra el registro; devuelve los fallos.</summary>
        private static int CheckRecordModel(CampaignRecordModel model, RecordState st, int previousVersion)
        {
            int faults = 0;
            if (!model.Available || model.Version != previousVersion + 1) faults++;
            if (model.Cards.Count != st.Catalog.Headlines.Count || model.Blocks.Count != 5) faults++;
            if (model.Blocks.Sum(b => b.Rows.Count) != st.Lines.Count) faults++;
            if (model.Ledger.Count != Math.Min(CampaignRecordModel.LedgerRows, st.Ledger.Count) + 2) faults++;
            if (!model.HeaderText.StartsWith("CAMPAÑA " + st.Campaign + " · JORNADA D+" + st.Day + " · ", StringComparison.Ordinal)) faults++;
            foreach (RecordCard card in model.Cards)
            {
                RecordLine line = st.Lines[card.Definition.Index];
                if (card.ValueText != RecordState.Text(card.Definition, line.Value)) faults++;
            }

            for (int c = 0; c < st.Catalog.LedgerColumns.Count; c++)
            {
                RecordDefinition d = st.Catalog.LedgerColumns[c];
                if (model.Ledger[0].Cells[c] != RecordState.Number(st.Today(st.Lines[d.Index]), d.Decimals)) faults++;
                if (st.Ledger.Count > 0 && model.Ledger[1].Cells[c] != RecordState.Number(st.Ledger[st.Ledger.Count - 1].Value(d.Index), d.Decimals)) faults++;
            }

            return faults;
        }

        /// <summary>Quita el registro de una partida guardada (como una anterior a la 0.0.80) y la carga.</summary>
        private static bool OldSaveOpensTheRecord(GameManager game, out string detail)
        {
            var storage = new MemorySaveStorage();
            var saves = new SaveGameService(storage, new SaveOptions { ApplyOfflineProgress = false });
            saves.Save(game, SaveReason.Manual);
            storage.TryRead("save", out string text);
            JsonObject doc = JsonReader.ParseObject(text);
            JsonObject g = doc.GetObject("game");
            g.GetObject("participants").Remove(RecordState.Key);
            doc.Set("checksum", SaveDocument.Checksum(g));
            storage.Overwrite("save", JsonWriter.Write(doc));
            LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), game.Config);
            if (load.Status != LoadStatus.Loaded || load.Game == null)
            {
                detail = "NO CARGA: " + load.Error;
                load.Game?.Dispose();
                return false;
            }

            using (GameManager old = load.Game)
            {
                RecordState r = old.Context.Services.Get<RecordState>();
                bool unarmed = !r.Armed;
                RecordLine rounds = r.LineOf("rec.ind.rounds");
                old.Step(old.Config.TicksPerSecond * 30L);
                double today = r.Today(rounds);
                long toMidnight = 1440 - old.CurrentTime.TotalSeconds / 60 % 1440;
                old.Step(old.Config.TicksPerSecond * toMidnight);
                bool partial = r.Ledger.Count == 1 && r.Ledger[0].Partial && r.LastReport.Contains("(MEDIDA EN PARTE)");
                bool onlyToday = r.Ledger.Count == 1 && r.Ledger[0].Value(rounds.Definition.Index) < rounds.Value;
                detail = string.Format(CultureInfo.InvariantCulture, "{0} AVISO ({6}) · SIN ABRIR AL CARGAR {1} · ABIERTO {2} · JORNADA EN PARTE {3} · MUNICIÓN DE LA JORNADA {4} DE {5} EN CAMPAÑA",
                    load.Warnings.Count, unarmed ? "SÍ" : "NO", r.Armed ? "SÍ" : "NO", partial ? "SÍ" : "NO",
                    RecordState.Number(r.Ledger.Count == 1 ? r.Ledger[0].Value(rounds.Definition.Index) : double.NaN, 0), RecordState.Number(rounds.Value, 0), load.Warnings.Count > 0 ? load.Warnings[0] : "—");
                bool onlyNotice = load.Warnings.Count == 1 && load.Warnings[0].Contains("SIN DATOS GUARDADOS PARA " + RecordState.Key);
                return onlyNotice && unarmed && r.Armed && partial && onlyToday && today >= 0;
            }
        }
    }
}
