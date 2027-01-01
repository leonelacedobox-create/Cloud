using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Retaguardia.Combat;
using Retaguardia.Combat.Integrity;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Data;
using Retaguardia.Logistics;
using Retaguardia.Presentation;
using Retaguardia.Progression.Doctrine;
using Retaguardia.Progression.Prestige;
using Retaguardia.SaveSystem;
using Settings90 = Retaguardia.SaveSystem.Settings.CommandSettings;

namespace Retaguardia.Headless
{
    /// <summary>
    /// Prueba de estrés de simulación larga (0.0.90): diez horas de juego (a x1, 36 000 s de simulación y 25 jornadas de
    /// campaña) en una sola sesión acelerada x100, a 60 cuadros virtuales por segundo, con la configuración real del juego
    /// (incidentes tácticos y tiempo dinámico), un mando automático que repliega en el punto culminante e invierte el
    /// archivo en el árbol, la consola entera refrescada a su cadencia y un guardado por hora. Cada hora de juego se mide la
    /// memoria retenida tras una recolección completa, el guardado por secciones, el coste por ciclo y por cuadro, lo que
    /// asignan la simulación y la consola, y las curvas de dificultad de cada campaña.
    /// </summary>
    internal static partial class FeatureScenarios
    {
        /// <summary>Horas de juego a x1 que recorre la prueba (la opción --stress-hours las cambia).</summary>
        internal static int StressHours = 10;

        private const int StressSpeed = 100;
        private const int StressFps = 60;
        private const int StressSlowEvery = 15;
        private const int StressTabEvery = 8;
        private const int StressForcedRegroupDays = 12;
        private const int StressTabs = 11;
        private const double StressFrameBudgetMs = 1000.0 / StressFps;

        private sealed class StressHour
        {
            public int Hour;
            public int Campaign;
            public string Clock = string.Empty;
            public long RetainedBytes;
            public int SaveBytes;
            public string Largest = string.Empty;
            public double UsPerTick;
            public double P99FrameMs;
            public double WorstFrameMs;
            public double SimBytesPerTick;
            public string Allocators = string.Empty;
            public double ConsoleBytesPerFrame;
            public double FastBytesPerFrame;
            public int Gen0;
            public int Gen2;
            public int LogCount;
            public int LogCapacity;
            public int TrayRows;
            public double Infected;
            public double Killed;
            public double Wounded;
            public double Falls;
            public double Hordes;
            public double Ambushes;
            public int FallenNow;
            public double Valuation;
        }

        private sealed class StressCampaign
        {
            public int Number;
            public int StartSaveBytes;
            public long CulminatedAt = -1;
            public long RegroupAt = -1;
            public double RegroupPlayHour;
            public double RegroupFrameMs;
            public int Earned;
            public double Peak;
            public bool Forced;
            public int Adopted;
        }

        /// <summary>Mando automático de una campaña: industria y logística del mando medio, árbol de doctrina y repliegue.</summary>
        private sealed class StressCommand
        {
            private readonly IndustryOperator _ops = MidOperator(true, -1);
            private readonly Phase3Ledger _ledger = new Phase3Ledger();
            private readonly PrestigeState _prestige;
            private readonly DoctrineTreeState _tree;
            private long _requestedAt;

            public StressCommand(GameManager g)
            {
                g.Context.Services.TryGet(out _prestige);
                g.Context.Services.TryGet(out _tree);
            }

            public bool Requested { get; private set; }

            public RequestRegroupCommand Request { get; private set; }

            public int Denials { get; private set; }

            public int Adopted { get; private set; }

            public void Minute(GameManager g, long minute, bool regroup)
            {
                if (minute % 5 == 1) _ops.Decide(g);
                if (minute % 5 == 0) EarlyLogistics(g, (int)Math.Min(int.MaxValue, minute), _ledger);
                if (_tree != null && _tree.Open && minute % 10 == 2) Adopt(g);
                if (Request != null && Request.Result != RegroupResult.Ok && minute > _requestedAt + 1)
                {
                    if (Denials++ < 3) Line("SOLICITUD DE REPLIEGUE DENEGADA EN EL MINUTO " + minute + ": " + Request.Detail);
                    Request = null;
                    Requested = false;
                }

                if (regroup && !Requested && _prestige != null && _prestige.Announced)
                {
                    Request = new RequestRegroupCommand();
                    g.Enqueue(Request);
                    _requestedAt = minute;
                    Requested = true;
                }
            }

            /// <summary>El nodo disponible más barato del árbol, uno por vez: el archivo se invierte según se gana.</summary>
            private void Adopt(GameManager g)
            {
                DoctrineTreeNode best = null;
                foreach (DoctrineTreeNode n in _tree.Nodes)
                {
                    if (_tree.StatusOf(n) != DoctrineTreeStatus.Available) continue;
                    if (best == null || n.NextCost < best.NextCost) best = n;
                }

                if (best == null) return;
                g.Enqueue(new AdoptDoctrineNodeCommand(best.Id));
                Adopted++;
            }
        }

        /// <summary>Sondas del monitor de rendimiento como las pone el anfitrión, y la vigilancia de memoria de la sesión.</summary>
        private static void StressProbes(GameManager g, HeapWatch heap)
        {
            g.Performance.AllocationProbe = GC.GetAllocatedBytesForCurrentThread;
            g.Performance.CollectionProbe = () => GC.CollectionCount(0);
            g.Performance.HeapProbe = () => GC.GetTotalMemory(false);
            g.Performance.FullCollectionProbe = () => GC.CollectionCount(GC.MaxGeneration);
            g.Performance.Heap = heap;
            g.Systems.ProfilingEnabled = true;
        }

        /// <summary>Los subsistemas que más memoria asignaron desde la última lectura, en bytes por ciclo.</summary>
        private static string StressAllocators(GameManager g, Dictionary<string, long> last, long ticks)
        {
            var found = new List<KeyValuePair<string, long>>();
            long total = 0;
            for (int i = 0; i < g.Systems.Count; i++)
            {
                SystemTiming t = g.Systems.GetTiming(i);
                last.TryGetValue(t.Id, out long before);
                long delta = t.AllocatedBytes - before;
                last[t.Id] = t.AllocatedBytes;
                if (delta <= 0) continue;
                total += delta;
                found.Add(new KeyValuePair<string, long>(t.Id, delta));
            }

            double per = Math.Max(1, ticks);
            return (total / per).ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO EN SUBSISTEMAS: " + string.Join(" · ", found.OrderByDescending(p => p.Value).Take(4)
                .Select(p => p.Key + " " + (p.Value / per).ToString("0.0", CultureInfo.InvariantCulture)));
        }

        private static long StressRetained()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            return GC.GetTotalMemory(true);
        }

        private static void Stress(Report report, ulong seed)
        {
            int hours = Math.Max(1, StressHours);
            GameManager g = Program.CreateGameUnstarted(new GameConfig { Seed = seed });
            g.Start();
            int tps = g.Config.TicksPerSecond;
            long framesPerHour = 3600L * StressFps / StressSpeed;
            long totalFrames = hours * framesPerHour;

            // Vigilancia de memoria del juego: una con las recolecciones naturales (como en el anfitrión) y otra con la
            // lectura tras recolección completa de cada hora de juego; un tramo es una hora de juego (36 s reales a x100).
            var heap = new HeapWatch { BucketSeconds = framesPerHour / (double)StressFps };
            var forcedHeap = new HeapWatch { BucketSeconds = framesPerHour / (double)StressFps };
            StressProbes(g, heap);
            var model = new CommandCenterModel();
            g.Context.Services.TryGet(out GameCatalog catalog);
            SettingsBridge.Apply(new Settings90(catalog.Settings), model);
            var storage = new MemorySaveStorage();
            var saves = new SaveGameService(storage, new SaveOptions { ApplyOfflineProgress = false });
            var command = new StressCommand(g);
            var samples = new List<StressHour>();
            var campaigns = new List<StressCampaign> { new StressCampaign { Number = 1 } };
            var closed = new List<WeakReference>();
            var sim = new Stopwatch();
            var frameWatch = new Stopwatch();
            var frameMs = new double[framesPerHour];
            long dueBefore = 0, ticks = 0, gameTicks = 0;
            long hourTicks = 0, hourSimBytes = 0, hourConsoleBytes = 0, hourFastBytes = 0;
            double hourSimMs = 0, worstSteadyFrame = 0, worstFrame = 0;
            int hourFrames = 0;
            var baseline = new Dictionary<string, double>();
            var allocators = new Dictionary<string, long>();
            int tab = 0, slow = 0, regroups = 0, reloads = 0, reloadMismatches = 0, faults = 0;
            string[] keys = { CombatCounters.Infected, CombatCounters.Killed, CombatCounters.Wounded, CombatCounters.SectorFalls, CombatCounters.Hordes, LogisticsCounters.ConvoyAmbushes };
            foreach (string k in keys) baseline[k] = 0;
            model.Tabs.Select(CommandTab.Command);
            long retainedStart = StressRetained();
            int gen0Mark = GC.CollectionCount(0), gen2Mark = GC.CollectionCount(2);

            for (long frame = 1; frame <= totalFrames; frame++)
            {
                long due = frame * tps * StressSpeed / StressFps;
                long target = gameTicks + (due - dueBefore);
                dueBefore = due;
                bool regroupFrame = false;
                frameWatch.Restart();
                g.Performance.BeginFrame(1.0 / StressFps);
                while (gameTicks < target)
                {
                    long chunk = Math.Min(target, (gameTicks / tps + 1) * tps) - gameTicks;
                    long simAlloc = GC.GetAllocatedBytesForCurrentThread();
                    sim.Restart();
                    g.Step(chunk);
                    sim.Stop();
                    hourSimBytes += GC.GetAllocatedBytesForCurrentThread() - simAlloc;
                    hourSimMs += sim.Elapsed.TotalMilliseconds;
                    g.Performance.NoteSimulation((int)chunk, sim.Elapsed.TotalMilliseconds, 0);
                    gameTicks += chunk;
                    ticks += chunk;
                    hourTicks += chunk;
                    if (g.State == GameState.Faulted)
                    {
                        faults++;
                        break;
                    }

                    if (gameTicks % tps != 0) continue;
                    long minute = gameTicks / tps;
                    PrestigeState prestige = g.Context.Services.Get<PrestigeState>();
                    command.Minute(g, minute, prestige.Culminated || prestige.Days >= StressForcedRegroupDays);
                    if (!command.Requested || prestige.RequestedAt < 0) continue;

                    // Repliegue confirmado: la campaña cerrada se retira y la consola sigue sobre la nueva.
                    StressCampaign current = campaigns[campaigns.Count - 1];
                    current.CulminatedAt = prestige.CulminatedAt;
                    current.RegroupAt = (long)(g.CurrentTime.TotalSeconds / 60);
                    current.RegroupPlayHour = ticks / (3600.0 * tps);
                    current.Earned = prestige.Earned;
                    current.Peak = prestige.Peak;
                    current.Forced = !prestige.Culminated;
                    current.Adopted = command.Adopted;
                    RegroupOutcome outcome = RegroupService.Execute(g, cfg => Program.CreateGameUnstarted(cfg));
                    if (!outcome.Executed)
                    {
                        Line("REPLIEGUE NO EJECUTADO EN EL MINUTO " + minute + ": " + outcome.Detail);
                        continue;
                    }

                    long remaining = target - gameTicks;
                    GameManager old = g;
                    g = outcome.Game;
                    if (!g.IsRunning) g.Start();
                    StressProbes(g, heap);
                    g.Performance.BeginFrame(0);
                    IntegrityWatch.Release(old);
                    closed.Add(new WeakReference(old));
                    old.Dispose();
                    regroups++;
                    regroupFrame = true;
                    gameTicks = g.Engine.CompletedTicks;
                    target = gameTicks + remaining;
                    command = new StressCommand(g);
                    foreach (string k in keys) baseline[k] = 0;
                    allocators.Clear();
                    saves.Save(g, SaveReason.Regroup);
                    storage.TryRead(saves.Options.Slot, out string regroupText);
                    campaigns.Add(new StressCampaign { Number = campaigns.Count + 1, StartSaveBytes = regroupText?.Length ?? 0 });
                }

                if (faults > 0) break;
                long consoleAlloc = GC.GetAllocatedBytesForCurrentThread();
                var ui = Stopwatch.StartNew();
                model.RefreshFast(g);
                hourFastBytes += GC.GetAllocatedBytesForCurrentThread() - consoleAlloc;
                if (frame % StressSlowEvery == 0)
                {
                    slow++;
                    if (slow % StressTabEvery == 0)
                    {
                        for (int k = 0; k < StressTabs; k++)
                        {
                            tab = (tab + 1) % StressTabs;
                            if (model.Tabs.Select((CommandTab)tab)) break;
                        }
                    }

                    model.RefreshSlow(g, saves, null);
                }

                g.Performance.NoteInterface(ui.Elapsed.TotalMilliseconds);
                hourConsoleBytes += GC.GetAllocatedBytesForCurrentThread() - consoleAlloc;
                g.Performance.EndFrame();
                frameWatch.Stop();
                double ms = frameWatch.Elapsed.TotalMilliseconds;
                if (regroupFrame)
                {
                    campaigns[campaigns.Count - 2].RegroupFrameMs = ms;
                    ms = 0;
                }

                frameMs[hourFrames++] = ms;
                if (ms > worstFrame) worstFrame = ms;
                if (frame > framesPerHour && ms > worstSteadyFrame) worstSteadyFrame = ms;
                if (frame % framesPerHour != 0) continue;

                // Cierre de la hora de juego: recolecciones naturales, guardado, memoria retenida, coste y dificultad.
                int hour = (int)(frame / framesPerHour);
                var s = new StressHour { Hour = hour, Campaign = campaigns.Count, Clock = g.CurrentTime.ToString() };
                s.Gen0 = GC.CollectionCount(0) - gen0Mark;
                s.Gen2 = GC.CollectionCount(2) - gen2Mark;
                Array.Sort(frameMs, 0, hourFrames);
                s.P99FrameMs = frameMs[Math.Min(hourFrames - 1, (int)Math.Ceiling(hourFrames * 0.99) - 1)];
                s.WorstFrameMs = frameMs[hourFrames - 1];
                s.UsPerTick = hourTicks > 0 ? hourSimMs * 1000 / hourTicks : 0;
                s.SimBytesPerTick = hourTicks > 0 ? hourSimBytes / (double)hourTicks : 0;
                s.Allocators = StressAllocators(g, allocators, hourTicks);
                s.ConsoleBytesPerFrame = hourFrames > 0 ? hourConsoleBytes / (double)hourFrames : 0;
                s.FastBytesPerFrame = hourFrames > 0 ? hourFastBytes / (double)hourFrames : 0;
                saves.Save(g, SaveReason.Autosave);
                storage.TryRead(saves.Options.Slot, out string text);
                s.SaveBytes = text?.Length ?? 0;
                JsonObject parts = GameSnapshot.Capture(g).GetObject("participants");
                s.Largest = string.Join(" · ", parts.Keys.Select(k => new KeyValuePair<string, int>(k, JsonWriter.Write(parts.GetObject(k), false).Length))
                    .OrderByDescending(p => p.Value).Take(4).Select(p => p.Key + " " + (p.Value / 1024.0).ToString("0", CultureInfo.InvariantCulture)));
                if (hour % 5 == 0)
                {
                    LoadOutcome copy = saves.Load(cfg => Program.CreateGameUnstarted(cfg), g.Config);
                    if (copy.Status == LoadStatus.Loaded)
                    {
                        reloads++;
                        if (copy.Game.ComputeStateHash() != g.ComputeStateHash()) reloadMismatches++;
                        IntegrityWatch.Release(copy.Game);
                        copy.Game.Dispose();
                    }
                }

                parts = null;
                text = null;
                s.RetainedBytes = StressRetained();
                forcedHeap.Advance(framesPerHour / (double)StressFps);
                forcedHeap.Observe(s.RetainedBytes);
                s.LogCount = g.Log.Count;
                s.LogCapacity = g.Log.Capacity;
                s.TrayRows = model.Notices.All.Count;
                s.Infected = StressDelta(g, baseline, CombatCounters.Infected);
                s.Killed = StressDelta(g, baseline, CombatCounters.Killed);
                s.Wounded = StressDelta(g, baseline, CombatCounters.Wounded);
                s.Falls = StressDelta(g, baseline, CombatCounters.SectorFalls);
                s.Hordes = StressDelta(g, baseline, CombatCounters.Hordes);
                s.Ambushes = StressDelta(g, baseline, LogisticsCounters.ConvoyAmbushes);
                s.FallenNow = g.Context.Services.TryGet(out SectorIntegrityState sectors) ? sectors.CountOf(Data.Definitions.SectorStatus.Fallen) : 0;
                s.Valuation = g.Context.Services.Get<PrestigeState>().Valuation;
                samples.Add(s);
                hourTicks = 0;
                hourSimBytes = 0;
                hourConsoleBytes = 0;
                hourFastBytes = 0;
                hourSimMs = 0;
                hourFrames = 0;
                gen0Mark = GC.CollectionCount(0);
                gen2Mark = GC.CollectionCount(2);
                Line(string.Format(CultureInfo.InvariantCulture,
                    "HORA {0,2} · CAMPAÑA {1} {2} · RETENIDA {3:0} KB · GUARDADO {4:0} KB ({5}) · {6:0.0} µS/CICLO · CUADRO P99 {7:0.00} MS, MÁX {8:0.00} MS · SIMULACIÓN {9:0.0} B/CICLO · CONSOLA {10:0} B/CUADRO ({16:0} DEL REFRESCO RÁPIDO) · GC0 {11} GC2 {12} · DIARIO {13}/{14} · BANDEJA {15}",
                    s.Hour, s.Campaign, s.Clock, s.RetainedBytes / 1024.0, s.SaveBytes / 1024.0, s.Largest, s.UsPerTick, s.P99FrameMs, s.WorstFrameMs, s.SimBytesPerTick,
                    s.ConsoleBytesPerFrame, s.Gen0, s.Gen2, s.LogCount, s.LogCapacity, s.TrayRows, s.FastBytesPerFrame));
                Line(string.Format(CultureInfo.InvariantCulture,
                    "   DIFICULTAD: INFECTADOS {0:0} · CAÍDOS {1:0} · HERIDOS {2:0} · CAÍDAS DE SECTOR {3:0} · HORDAS {4:0} · EMBOSCADAS {5:0} · SECTORES CAÍDOS {6} · VALORACIÓN {7:0.00}",
                    s.Infected, s.Killed, s.Wounded, s.Falls, s.Hordes, s.Ambushes, s.FallenNow, s.Valuation));
                Line("   ASIGNACIÓN: " + s.Allocators);
            }

            campaigns[campaigns.Count - 1].Adopted = command.Adopted;
            foreach (StressCampaign c in campaigns)
            {
                Line("CAMPAÑA " + c.Number + ": " + (c.RegroupAt >= 0
                    ? "REPLIEGUE A LAS " + PrestigeState.Clock(c.RegroupAt) + " (HORA DE JUEGO " + c.RegroupPlayHour.ToString("0.0", CultureInfo.InvariantCulture) + ")"
                      + (c.Forced ? " FORZOSO" : " TRAS EL PUNTO CULMINANTE DE " + PrestigeState.Clock(c.CulminatedAt))
                      + " · " + c.Earned + " EXD · MÁXIMO " + c.Peak.ToString("0.00", CultureInfo.InvariantCulture)
                      + " · CUADRO DEL REPLIEGUE " + c.RegroupFrameMs.ToString("0.0", CultureInfo.InvariantCulture) + " MS"
                    : "EN CURSO") + " · " + c.Adopted + " ADOPCIONES DEL ÁRBOL · GUARDADO INICIAL " + (c.StartSaveBytes / 1024) + " KB");
            }

            // El parte de rendimiento del juego con la vigilancia de memoria de toda la sesión.
            model.Performance.Invalidate();
            model.Performance.Refresh(g, null, totalFrames / (double)StressFps);
            Line("PARTE DE RENDIMIENTO: " + model.Performance.MemoryText);
            Line(string.Format(CultureInfo.InvariantCulture, "VIGILANCIA TRAS RECOLECCIÓN COMPLETA: {0} · {1:0.0} KB POR HORA DE JUEGO · SUELOS {2:0} A {3:0} KB",
                forcedHeap.Trend, forcedHeap.SlopePerMinute * forcedHeap.BucketSeconds / 60.0 / 1024.0, forcedHeap.LowFloor / 1024.0, forcedHeap.HighFloor / 1024.0));

            // Las campañas cerradas no quedan retenidas por la consola, el guardado ni el núcleo.
            for (int i = 0; i < 4; i++)
            {
                model.RefreshFast(g);
                model.RefreshSlow(g, saves, null);
            }

            int alive = closed.Count(w => w.IsAlive);
            long retainedEnd = StressRetained();
            Line(string.Format(CultureInfo.InvariantCulture,
                "{0} H DE JUEGO A x{1}: {2} CUADROS · {3} CICLOS · {4} REPLIEGUES · {5} CAMPAÑAS CERRADAS AÚN RETENIDAS · CUADRO MÁS LARGO {6:0.00} MS ({7:0.00} MS TRAS LA 1.ª HORA, SIN REPLIEGUES) · MEMORIA RETENIDA {8:0} KB AL INICIO, {9:0} KB AL CIERRE · {10} RECARGAS ({11} CON HUELLA DISTINTA)",
                hours, StressSpeed, totalFrames, ticks, regroups, alive, worstFrame, worstSteadyFrame, retainedStart / 1024.0, retainedEnd / 1024.0, reloads, reloadMismatches));

            report.Check("ESTRÉS: " + hours + " h de juego a x" + StressSpeed + " sin falla (" + ticks + " ciclos)", faults == 0 && ticks >= hours * 3600L * tps);
            report.Check("ESTRÉS: las " + regroups + " campañas cerradas se liberan de la memoria", alive == 0);
            report.Check("ESTRÉS: guardado y carga cada 5 horas con la misma huella", reloads >= hours / 5 && reloadMismatches == 0);
            StressChecks(report, hours, samples, campaigns, forcedHeap, model, tps);
            g.Dispose();
        }

        /// <summary>Estabilidad de memoria, guardado y coste, y curvas de dificultad de la prueba de estrés.</summary>
        private static void StressChecks(Report report, int hours, List<StressHour> samples, List<StressCampaign> campaigns, HeapWatch forcedHeap, CommandCenterModel model, int tps)
        {
            if (samples.Count < hours) return;
            int half = samples.Count / 2;
            long firstPeak = samples.Take(half).Max(s => s.RetainedBytes);
            long lastPeak = samples.Skip(half).Max(s => s.RetainedBytes);
            report.Check("ESTRÉS: memoria retenida sin deriva (máximo de la 2.ª mitad " + (lastPeak / 1024) + " KB frente a " + (firstPeak / 1024) + " KB de la 1.ª; vigilancia " + forcedHeap.Trend + ")",
                lastPeak <= firstPeak * 1.15 && forcedHeap.Trend != HeapTrend.Rising && forcedHeap.Trend != HeapTrend.Measuring);
            report.Check("ESTRÉS: el parte de rendimiento del juego da la memoria retenida y su tendencia",
                model.Performance.MemoryText.Contains(" MB TRAS RECOLECCIÓN · ") && !model.Performance.MemoryText.Contains("EN MEDICIÓN"));

            int maxSave = samples.Max(s => s.SaveBytes);
            var starts = campaigns.Skip(1).Select(c => c.StartSaveBytes).ToList();
            report.Check("ESTRÉS: guardado acotado (máximo " + (maxSave / 1024) + " KB; al abrir cada campaña " + string.Join(", ", starts.Select(b => (b / 1024) + " KB")) + ")",
                maxSave <= 640 * 1024 && (starts.Count == 0 || starts.Max() <= starts.Min() * 1.25));

            double early = samples.Take(half).Average(s => s.UsPerTick);
            double late = samples.Skip(half).Average(s => s.UsPerTick);
            double p99 = samples.Skip(1).Max(s => s.P99FrameMs);
            report.Check(string.Format(CultureInfo.InvariantCulture, "ESTRÉS: coste estable ({0:0.0} µs/ciclo en la 1.ª mitad, {1:0.0} en la 2.ª; cuadro p99 ≤ {2:0.00} ms tras la 1.ª hora, presupuesto {3:0.0} ms a 60 Hz)",
                early, late, p99, StressFrameBudgetMs), late <= early * 2 && p99 < StressFrameBudgetMs);
            report.Check("ESTRÉS: registros acotados (diario, bandeja de avisos)",
                samples.All(s => s.LogCount <= s.LogCapacity && s.TrayRows <= NoticeTrayModel.MaxRows));

            // Curva de dificultad en diente de sierra: crece dentro de cada campaña y el repliegue la reinicia.
            bool rising = true, reset = true;
            int measured = 0;
            for (int c = 1; c <= campaigns.Count; c++)
            {
                List<StressHour> own = samples.Where(s => s.Campaign == c).ToList();
                if (own.Count >= 2)
                {
                    measured++;
                    if (own[own.Count - 1].Infected <= own[0].Infected) rising = false;
                }

                if (c == 1 || own.Count == 0) continue;
                StressHour before = samples.LastOrDefault(s => s.Campaign == c - 1);
                if (before != null && own[0].Infected >= before.Infected) reset = false;
            }

            report.Check("ESTRÉS: " + campaigns.Count + " campañas; la presión crece dentro de cada una (" + measured + " medidas) y el repliegue la reinicia",
                campaigns.Count >= 3 && measured >= 2 && rising && reset);
        }

        private static double StressDelta(GameManager g, Dictionary<string, double> baseline, string key)
        {
            double now = g.Context.Counters.Get(key);
            double d = now - baseline[key];
            baseline[key] = now;
            return d;
        }
    }
}
