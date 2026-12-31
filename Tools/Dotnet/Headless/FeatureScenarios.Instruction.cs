using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Manual;
using Retaguardia.Industry.Planning;
using Retaguardia.Presentation;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;
using Retaguardia.SaveSystem.Instruction;
using Retaguardia.SaveSystem.Settings;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int InsMaxMinutes = 16 * 60;

        /// <summary>Lo que el escenario sabe de un paso: cuándo empezó, cuándo actuó el alumno y cuándo se cumplió.</summary>
        private sealed class InsTrace
        {
            public InstructionDefinition Step;
            public long Started = -1;
            public long Acted = -1;
            public long Done = -1;
            public double[] Baselines;
            public bool Verified;
            public string Fault;
        }

        /// <summary>
        /// 0.0.76: un alumno sigue la instrucción inicial en una campaña real, paso a paso y con las mismas órdenes que
        /// pide el panel; una gemela recibe las mismas órdenes sin instrucción. Se comprueba que cada paso se cumple en su
        /// orden, nunca antes de lo que pide (objetivos leídos a mano en el minuto en que se anota), que las cifras del
        /// panel son las del registro, que el avance sobrevive al archivo (también ilegible) y que la instrucción no toca
        /// la simulación.
        /// </summary>
        private static void Instruction(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            GameManager twin = Program.CreateGame(seed);
            game.Start();
            twin.Start();
            game.Context.Services.TryGet(out GameCatalog catalog);
            InstructionCatalog steps = catalog != null ? catalog.InitialInstruction : InstructionCatalog.Empty;

            // Catálogo: todo objetivo resuelve su indicador o su autorización; toda pestaña y término existen.
            int unresolved = 0;
            game.Context.Services.TryGet(out IUnlockQuery unlockQuery);
            foreach (InstructionDefinition s in steps.Steps)
            {
                if (s.Tab.Length > 0 && InstructionModel.TabOf(s.Tab) == null) unresolved++;
                foreach (string t in s.Terms)
                {
                    if (catalog.Glossary.Get(t) == null) unresolved++;
                }

                foreach (InstructionGoal g in s.Goals)
                {
                    if (g.Kind == InstructionGoalKind.Gauge && !game.Context.Gauges.Has(g.Gauge)) unresolved++;
                    if (g.Kind == InstructionGoalKind.Unlock && !catalog.Unlocks.Contains(g.Unlock)) unresolved++;
                }
            }

            Line(string.Format(CultureInfo.InvariantCulture, "INSTRUCCIÓN: {0} PASOS · {1} OBJETIVOS ({2} DE INDICADOR, {3} DE AUTORIZACIÓN, {4} DE CONSOLA) · {5} SIN RESOLVER",
                steps.Count, steps.GoalCount, Kinds(steps, InstructionGoalKind.Gauge), Kinds(steps, InstructionGoalKind.Unlock),
                Kinds(steps, InstructionGoalKind.Console), unresolved));
            report.Check("INSTRUCCIÓN: los pasos están en orden y cada objetivo resuelve su indicador, su autorización, su pestaña y sus términos en la partida compuesta",
                steps.Count >= 10 && unresolved == 0);

            var storage = new MemorySaveStorage();
            var record = new InstructionRecord();
            var service = new InstructionService(storage, record, steps);
            service.Load();
            var model = new InstructionModel();
            model.UseRecord(record);
            var help = new HelpModel();
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            var traces = steps.Steps.Select(s => new InsTrace { Step = s }).ToList();
            bool keepScrap = false, keepChain = false, reloaded = false, reloadOk = false, backupOk = false;
            int readingFaults = 0, readingsChecked = 0, saved = 0;
            string reloadLine = string.Empty;
            InstructionDefinition seen = null;
            long minute = 0;
            int tps = game.Config.TicksPerSecond;
            for (; minute < InsMaxMinutes && !model.Finished; minute++)
            {
                model.Refresh(game);
                InstructionDefinition current = model.Current;
                if (!ReferenceEquals(current, seen) && current != null)
                {
                    // El escenario toma sus propias lecturas de partida en el minuto en que el paso entra en curso.
                    InsTrace t = traces[current.Index];
                    t.Started = minute;
                    t.Baselines = current.Goals.Select(g => g.Kind == InstructionGoalKind.Gauge ? game.Context.Gauges.Read(g.Gauge) : 0).ToArray();
                    seen = current;
                }

                // Cifras del panel frente a la lectura directa.
                if (current != null && minute % 7 == 0)
                {
                    InsTrace t = traces[current.Index];
                    for (int i = 0; i < model.Goals.Count; i++)
                    {
                        InstructionGoalRow row = model.Goals[i];
                        if (row.Goal.Kind != InstructionGoalKind.Gauge || row.Met) continue;
                        double v = game.Context.Gauges.Read(row.Goal.Gauge);
                        if (row.Goal.Mode == InstructionGoalMode.Rise) v = Math.Max(0, v - t.Baselines[i]);
                        readingsChecked++;
                        if (row.Progress != InstructionModel.FormatGauge(row.Goal, Math.Round(v, row.Goal.Decimals))) readingFaults++;
                    }
                }

                // El alumno actúa un minuto después de leer el paso, como pide su texto.
                if (current != null && traces[current.Index].Acted < 0 && minute > traces[current.Index].Started)
                {
                    InsTrace t = traces[current.Index];
                    t.Acted = minute;
                    switch (current.Id)
                    {
                        case "ins.radio":
                            model.Note(InstructionFact.RadioSelect);
                            break;
                        case "ins.cadence":
                            game.TogglePause();
                            twin.TogglePause();
                            model.Refresh(game);
                            game.SetSpeed(SimSpeed.X2);
                            twin.SetSpeed(SimSpeed.X2);
                            break;
                        case "ins.scrap":
                            keepScrap = true;
                            break;
                        case "ins.works":
                            game.Enqueue(new PurchaseUpgradeCommand("upg.yard.bulk"));
                            twin.Enqueue(new PurchaseUpgradeCommand("upg.yard.bulk"));
                            break;
                        case "ins.depots":
                            model.Note(InstructionFact.Tab, HelpModel.TabKey(CommandTab.Logistics));
                            break;
                        case "ins.chain":
                            game.Enqueue(new PlanOrderCommand(ItemKeys.Box9, 1));
                            twin.Enqueue(new PlanOrderCommand(ItemKeys.Box9, 1));
                            keepChain = true;
                            break;
                        case "ins.help":
                        {
                            LogEntry last = game.Log[game.Log.Count - 1];
                            help.Refresh(game);
                            help.OpenFor(CommandTab.Command, last.Message, "EN EL PARTE:");
                            model.Note(InstructionFact.HelpOpen);
                            if (help.Selected == null) help.Select("glo.convoy");
                            if (help.Links.Count > 0)
                            {
                                help.Follow(help.Links[0]);
                                model.Note(InstructionFact.HelpFollow);
                            }

                            help.Hide();
                            break;
                        }

                        case "ins.trends":
                            model.Note(InstructionFact.Tab, HelpModel.TabKey(CommandTab.Trends));
                            model.Note(InstructionFact.TrendSelect);
                            break;
                        case "ins.book":
                        {
                            long seq = game.Log[game.Log.Count - 1].Sequence;
                            game.Enqueue(new NoteLogEntryCommand(seq));
                            twin.Enqueue(new NoteLogEntryCommand(seq));
                            model.Note(InstructionFact.BookNote);
                            break;
                        }

                        case "ins.save":
                            saves.Save(game, SaveReason.Manual);
                            saved++;
                            model.Note(InstructionFact.Save);
                            break;
                    }
                }

                if (keepScrap)
                {
                    StudentScrap(game);
                    StudentScrap(twin);
                }

                if (keepChain)
                {
                    StudentChain(game);
                    StudentChain(twin);
                }

                game.Step(tps);
                twin.Step(tps);
                long before = model.DoneCount + model.SkippedCount;
                model.Refresh(game);
                VerifyCompletions(game, model, traces, minute + 1);

                // A mitad: el avance se archiva, se lee en un modelo nuevo (como al reabrir la consola) y sigue con él.
                if (!reloaded && model.DoneCount >= steps.Count / 2)
                {
                    reloaded = true;
                    service.Save();
                    var record2 = new InstructionRecord();
                    var service2 = new InstructionService(storage, record2, steps);
                    SettingsLoadStatus st = service2.Load();
                    var model2 = new InstructionModel();
                    model2.UseRecord(record2);
                    model2.Refresh(game);
                    reloadOk = st == SettingsLoadStatus.Loaded && model2.Current != null && model.Current != null
                               && model2.Current.Id == model.Current.Id && model2.DoneCount == model.DoneCount && model2.Header == model.Header;
                    reloadLine = string.Format(CultureInfo.InvariantCulture, "ARCHIVO: {0} PASOS CUMPLIDOS GUARDADOS · RELEÍDO ({1}) EN EL PASO {2} · CABECERA «{3}»",
                        record2.Count(InstructionStepState.Done), st, model2.Current != null ? model2.Current.Id : "—", model2.Header);

                    // Archivo ilegible: se lee el respaldo, que es la escritura anterior.
                    service2.Save(true);
                    storage.Overwrite(InstructionService.Slot, "{ ROTO");
                    var record3 = new InstructionRecord();
                    var service3 = new InstructionService(storage, record3, steps);
                    backupOk = service3.Load() == SettingsLoadStatus.FromBackup && record3.Count(InstructionStepState.Done) == model.DoneCount;
                    model = model2;
                    service = service2;
                }
            }

            int done = traces.Count(t => t.Done >= 0);
            int verified = traces.Count(t => t.Verified);
            var faults = traces.Where(t => t.Fault != null).ToList();
            foreach (InsTrace t in traces)
            {
                Line(string.Format(CultureInfo.InvariantCulture, "     PASO {0,2} {1,-26} EN CURSO {2,4} · ACTÚA {3,4} · CUMPLIDO {4,4} ({5}){6}",
                    t.Step.Index + 1, t.Step.Name, Minute(t.Started), Minute(t.Acted), Minute(t.Done), new CampaignTime(t.Done < 0 ? 0 : t.Done * 60),
                    t.Fault != null ? " · " + t.Fault : string.Empty));
            }

            Line(string.Format(CultureInfo.InvariantCulture, "PASOS: {0} DE {1} CUMPLIDOS EN ORDEN EN {2} MIN DE CAMPAÑA ({3}) · {4} COMPROBADOS A MANO · {5} FALLOS · {6} CIFRAS DEL PANEL COMPARADAS ({7} FALLOS)",
                done, steps.Count, minute, new CampaignTime(minute * 60), verified, faults.Count, readingsChecked, readingFaults));
            Line(reloadLine);
            Line("RESUMEN: " + model.Summary);
            report.Check("PASOS: cada paso se cumple en su orden y no antes de actuar el alumno; sus objetivos se confirman con la lectura directa del minuto en que se anota",
                done == steps.Count && verified == steps.Count && faults.Count == 0 && model.Finished && model.DoneCount == steps.Count);
            report.Check("PANEL: las cifras de cada objetivo son las del registro de indicadores, desde el principio del paso en los de subida",
                readingsChecked > 20 && readingFaults == 0);
            report.Check("ARCHIVO: el avance archivado a mitad se relee en un modelo nuevo en el mismo paso y, con el archivo ilegible, del respaldo",
                reloaded && reloadOk && backupOk && service.Save(true));
            report.Check("SIMULACIÓN: la partida instruida termina con la misma huella que la gemela, que recibió las mismas órdenes sin instrucción",
                game.ComputeStateHash() == twin.ComputeStateHash() && saved == 1);

            // Omitir, terminar y repetir sobre la misma partida, con un registro aparte.
            var side = new InstructionModel();
            side.Refresh(game);
            int skips = 0;
            while (side.Current != null && skips <= steps.Count) { side.Skip(); skips++; }
            bool skipOk = side.Finished && side.SkippedCount == steps.Count && side.DoneCount == 0;
            side.Restart();
            side.Refresh(game);
            bool restartOk = side.Current == steps.Steps[0] && side.Visible;
            bool firstAsks = !side.RequestClose() && side.ConfirmingClose;
            bool closeOk = firstAsks && side.RequestClose() && side.Closed && !side.Visible && side.Current == null;
            Line(string.Format(CultureInfo.InvariantCulture, "OMISIÓN: {0} PASOS OMITIDOS · «{1}» · REPETIR VUELVE AL PASO 1: {2} · TERMINAR PIDE CONFIRMACIÓN: {3}",
                skips, side.Header, restartOk ? "SÍ" : "NO", firstAsks ? "SÍ" : "NO"));
            report.Check("OMISIÓN: omitir cada paso da la instrucción por cumplida sin objetivos; REPETIR vuelve al primero y TERMINAR pide confirmación y oculta el panel",
                skipOk && restartOk && closeOk);

            // Coste: evaluación del paso en curso sin cambios, en un paso de indicadores.
            var bench = new InstructionModel();
            bench.Refresh(game);
            bench.Restart();
            bench.Refresh(game);
            while (bench.Current != null && bench.Current.Goals.All(g => g.Kind == InstructionGoalKind.Console)) bench.Skip();
            bench.Refresh(game);
            const int Rounds = 20000;
            long now = game.CurrentTime.TotalSeconds;
            for (int i = 0; i < 200; i++) bench.Update(now);
            var sw = new Stopwatch();
            long alloc0 = GC.GetAllocatedBytesForCurrentThread();
            sw.Start();
            for (int i = 0; i < Rounds; i++) bench.Update(now);
            sw.Stop();
            long alloc = GC.GetAllocatedBytesForCurrentThread() - alloc0;
            double us = sw.Elapsed.TotalMilliseconds * 1000.0 / Rounds;
            Line(string.Format(CultureInfo.InvariantCulture, "COSTE: EVALUACIÓN DEL PASO {0} EN {1:0.00} µs Y {2} B EN {3} RONDAS SIN CAMBIOS",
                bench.Current != null ? bench.Current.Id : "—", us, alloc, Rounds));
            report.Check("COSTE: evaluar el paso en curso cuesta < 5 µs y no asigna memoria sin cambios", us < 5 && alloc == 0);

            twin.Dispose();
            game.Dispose();
        }

        private static string Minute(long m) => m < 0 ? "   —" : m.ToString(CultureInfo.InvariantCulture);

        private static int Kinds(InstructionCatalog steps, InstructionGoalKind kind) => steps.Steps.Sum(s => s.Goals.Count(g => g.Kind == kind));

        /// <summary>Al anotarse un paso, sus objetivos se comprueban a mano y el orden y la causa con lo que hizo el alumno.</summary>
        private static void VerifyCompletions(GameManager game, InstructionModel model, List<InsTrace> traces, long minute)
        {
            game.Context.Services.TryGet(out IUnlockQuery unlocks);
            foreach (InsTrace t in traces)
            {
                if (t.Done >= 0 || model.Record.StateOf(t.Step.Id) != InstructionStepState.Done) continue;
                t.Done = minute;
                if (t.Started < 0) t.Started = minute;
                int earlier = traces.Count(o => o.Step.Index < t.Step.Index && o.Done < 0);
                if (earlier > 0) t.Fault = "CUMPLIDO ANTES QUE " + earlier + " PASOS PREVIOS";
                bool needsAction = t.Step.Goals.Any(g => g.Kind == InstructionGoalKind.Console || g.Mode == InstructionGoalMode.Rise && g.Kind == InstructionGoalKind.Gauge);
                if (needsAction && (t.Acted < 0 || t.Acted >= minute)) t.Fault = "CUMPLIDO SIN ACTUAR EL ALUMNO";
                bool ok = true;
                for (int i = 0; i < t.Step.Goals.Length; i++)
                {
                    InstructionGoal g = t.Step.Goals[i];
                    if (g.Kind == InstructionGoalKind.Gauge)
                    {
                        double v = game.Context.Gauges.Read(g.Gauge);
                        if (g.Mode == InstructionGoalMode.Rise) v -= t.Baselines != null ? t.Baselines[i] : 0;
                        ok &= v >= g.Target - 1e-9;
                    }
                    else if (g.Kind == InstructionGoalKind.Unlock)
                    {
                        ok &= unlocks != null && unlocks.IsUnlocked(g.Unlock);
                    }
                }

                if (!ok && t.Fault == null) t.Fault = "OBJETIVO NO CONFIRMADO A MANO";
                t.Verified = ok;
            }
        }

        private static void StudentScrap(GameManager game)
        {
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            ManualProductionState manual = game.Context.Services.Get<ManualProductionState>();
            Keep(game, manual, "rec.manual.scrap", eco.Base.FillRatio(eco.Catalog.Require(ItemKeys.Scrap)) < 0.5 ? 4 : 0);
        }

        private static void StudentChain(GameManager game)
        {
            ManualProductionState manual = game.Context.Services.Get<ManualProductionState>();
            Chain(game, manual, ItemKeys.Box9, "rec.manual.casing.light", "rec.manual.bullet.light", "rec.manual.primer");
        }
    }
}
