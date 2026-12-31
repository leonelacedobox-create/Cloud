using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Retaguardia.Combat.Fatigue;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Staff;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;
using KeySettings = Retaguardia.SaveSystem.Settings.CommandSettings;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int PfDays = 3;
        private const double PfFrame = 1.0 / 60.0;
        private const int PfHitchEvery = 1800;
        private const double PfHitch = 0.25;
        private const double PfBudgetMs = 2;
        private const double PfClockStepMs = 0.5;
        private const int PfTabEvery = 1800;
        private const int PfPauseFrames = 1800;
        private const int PfLongDays = 30;
        private const int PfLegacyHz = 10;

        /// <summary>Mando sin cabeza de la campaña de rendimiento: industria por la red de industria, frente y Jefatura delegada.</summary>
        private sealed class PfCommand
        {
            public readonly IndustryOperator Operator = new IndustryOperator(IndustryOperator.PlanUpTo(15)) { MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true };
            private bool _opened;
            private bool _ordered;

            public void Decide(GameManager g)
            {
                if (!_opened)
                {
                    _opened = true;
                    UnlockState unlocks = g.Context.Services.Get<UnlockState>();
                    unlocks.GrantSilently(RouteNetworkState.Unlock);
                    unlocks.GrantSilently(PerimeterState.Unlock);
                    unlocks.GrantSilently("unl.directorate");
                }
                else if (!_ordered)
                {
                    _ordered = true;
                    g.Enqueue(new SetRotationCommand(string.Empty, true));
                    foreach (StaffArea area in new[] { StaffArea.Research, StaffArea.Doctrine, StaffArea.Contracts, StaffArea.Regroup })
                        g.Enqueue(new SetHqDelegationCommand(area, true));
                }

                Operator.Decide(g);
            }
        }

        /// <summary>
        /// 0.0.79: rendimiento de simulación. Tres jornadas en tiempo real emulado (60 cuadros/s a x4, con un cuadro anómalo
        /// de 0.25 s cada 30 s) con el presupuesto de simulación por cuadro y un reloj de presupuesto de máquina lenta: la
        /// campaña es la misma que la de una gemela que ejecuta los mismos ciclos y órdenes sin cuadros ni presupuesto. Sobre
        /// esos cuadros, la consola completa a la cadencia de 4 refrescos/s atada a los ciclos, recorriendo las once pestañas,
        /// frente a la cadencia fija anterior de 10 por segundo, y medio minuto en pausa. Después, treinta jornadas de
        /// simulación con la medición por subsistema: memoria retenida estable, picos por subsistema y coste por ciclo.
        /// </summary>
        private static void Performance(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            game.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            long clock = 0;
            game.Engine.SetBudgetClock(() => clock += 1, PfClockStepMs);
            game.SetFrameBudget(PfBudgetMs);
            game.Performance.AllocationProbe = GC.GetAllocatedBytesForCurrentThread;
            game.Performance.CollectionProbe = () => GC.CollectionCount(0);
            game.SetSpeed(SimSpeed.X4);
            var cg = new PfCommand();
            var ct = new PfCommand();
            var model = new CommandCenterModel();
            game.Context.Services.TryGet(out GameCatalog catalog);
            var settings = new KeySettings(catalog.Settings);
            SettingsBridge.Apply(settings, model);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions());
            int tps = game.Config.TicksPerSecond;
            long targetTicks = PfDays * 1440L * tps;

            var tabBytes = new long[11];
            var tabCalls = new long[11];
            long frames = 0, fastBytes = 0, slowBytes = 0, slowCalls = 0, quietFrames = 0, quietFastBytes = 0, decisions = 0, hitches = 0;
            long lastMinute = game.CurrentTime.TotalSeconds / 60;
            double now = 0;
            var simWatch = new Stopwatch();
            var uiWatch = new Stopwatch();
            int tab = 0;
            model.Tabs.Select(CommandTab.Command);
            while (game.Engine.CompletedTicks < targetTicks && game.State == GameState.Running)
            {
                frames++;
                double delta = frames % PfHitchEvery == 0 ? PfHitch : PfFrame;
                if (delta > PfFrame) hitches++;
                now += delta;
                simWatch.Start();
                int executed = game.Update(delta);
                simWatch.Stop();
                if (executed > 0) twin.Step(executed);
                long minute = game.CurrentTime.TotalSeconds / 60;
                if (minute != lastMinute)
                {
                    lastMinute = minute;
                    cg.Decide(game);
                    ct.Decide(twin);
                    decisions++;
                }

                if (frames % PfTabEvery == 0)
                {
                    // Pestaña siguiente disponible (DOCTRINA se abre con la Oficina de Doctrina, en D+2).
                    for (int k = 0; k < 11; k++)
                    {
                        tab = (tab + 1) % 11;
                        if (model.Tabs.Select((CommandTab)tab)) break;
                    }

                    model.Cadence.Force();
                }

                uiWatch.Restart();
                long b0 = GC.GetAllocatedBytesForCurrentThread();
                long revision = model.Radio.Revision;
                long clockBuilds = model.Clock.Rebuilds;
                model.RefreshFast(game);
                long fb = GC.GetAllocatedBytesForCurrentThread() - b0;
                fastBytes += fb;
                if (executed == 0 && model.Radio.Revision == revision && model.Clock.Rebuilds == clockBuilds)
                {
                    quietFrames++;
                    quietFastBytes += fb;
                }

                if (model.Cadence.Due(now, game.Engine.CompletedTicks))
                {
                    long s0 = GC.GetAllocatedBytesForCurrentThread();
                    model.RefreshSlow(game, saves, null);
                    long sb = GC.GetAllocatedBytesForCurrentThread() - s0;
                    slowBytes += sb;
                    slowCalls++;
                    int shown = (int)model.Tabs.Selected;
                    tabBytes[shown] += sb;
                    tabCalls[shown]++;
                }

                uiWatch.Stop();
                game.Performance.NoteInterface(uiWatch.Elapsed.TotalMilliseconds);
                model.Performance.Refresh(game, model.Cadence, now);
            }

            TickEngine e = game.Engine;
            while (e.Backlog > 0)
            {
                int executed = game.Update(0);
                if (executed > 0) twin.Step(executed);
            }

            bool sameTicks = twin.Engine.CompletedTicks == e.CompletedTicks;
            bool sameHash = sameTicks && twin.ComputeStateHash() == game.ComputeStateHash();
            double realSeconds = now;
            Line(string.Format(CultureInfo.InvariantCulture,
                "TIEMPO REAL EMULADO: {0} CUADROS EN {1:0} S A X4 ({2} ANÓMALOS DE 0.25 S) · {3} CICLOS · {4} DECISIONES DEL MANDO · RELOJ {5}",
                frames, realSeconds, hitches, e.CompletedTicks, decisions, game.CurrentTime));
            Line(string.Format(CultureInfo.InvariantCulture,
                "PRESUPUESTO {0} MS CON RELOJ DE MÁQUINA LENTA ({1} MS POR CONSULTA): {2} CORTES · {3} CICLOS APLAZADOS · ESPERA MÁXIMA {4} · DESCARTADOS {5}",
                F(PfBudgetMs), F(PfClockStepMs), e.BudgetCuts, e.DeferredTicks, e.MaxBacklog, e.DroppedTicks));
            Line("GEMELA SIN CUADROS NI PRESUPUESTO: " + (sameTicks ? "MISMOS CICLOS" : "CICLOS DISTINTOS") + " · " + (sameHash ? "HUELLA IGUAL" : "HUELLA DISTINTA"));
            report.Check("PRESUPUESTO: los cuadros anómalos se reparten entre cuadros sin descartar ciclos", e.BudgetCuts >= hitches && e.DeferredTicks > 0 && e.DroppedTicks == 0
                && e.MaxBacklog <= e.MaxTicksPerAdvance);
            report.Check("PRESUPUESTO: la campaña con cuadros y presupuesto es la de la gemela (mismos ciclos y misma huella)", sameHash);
            long expected = (long)Math.Floor(realSeconds * 4 * tps + 1e-6);
            Line("CICLOS DEL TIEMPO REAL TRANSCURRIDO: " + expected + " · EJECUTADOS " + e.CompletedTicks);
            report.Check("PRESUPUESTO: se ejecutan todos los ciclos del tiempo real transcurrido", Math.Abs(e.CompletedTicks - expected) <= 1);

            // Consola: cadencia atada a los ciclos frente a la cadencia fija anterior.
            RefreshCadence cad = model.Cadence;
            double perSlow = slowCalls > 0 ? slowBytes / (double)slowCalls : 0;
            double legacyCalls = realSeconds * PfLegacyHz;
            double nowRate = (slowBytes + fastBytes) / realSeconds;
            double legacyRate = (legacyCalls * perSlow + fastBytes) / realSeconds;
            Line(string.Format(CultureInfo.InvariantCulture,
                "CONSOLA: {0} REFRESCOS LENTOS ({1:0.00}/S, {2} POR PETICIÓN, {3} PLAZOS OMITIDOS) FRENTE A {4:0} A CADENCIA FIJA DE {5}/S · {6:0.0} KB POR REFRESCO",
                slowCalls, slowCalls / realSeconds, cad.Forced, cad.Skipped, legacyCalls, PfLegacyHz, perSlow / 1024));
            Line(string.Format(CultureInfo.InvariantCulture,
                "MEMORIA DE LA CONSOLA: {0:0} KB/S FRENTE A {1:0} KB/S A CADENCIA FIJA ({2:0.0} VECES MENOS) · REFRESCO RÁPIDO {3:0} B POR CUADRO DE MEDIA, {4:0.0} B EN {5} CUADROS SIN NOVEDAD",
                nowRate / 1024, legacyRate / 1024, legacyRate / Math.Max(1, nowRate), fastBytes / (double)frames, quietFrames > 0 ? quietFastBytes / (double)quietFrames : 0, quietFrames));
            var tabLine = new List<string>();
            for (int i = 0; i < 11; i++)
                if (tabCalls[i] > 0) tabLine.Add(((CommandTab)i).ToString().ToUpperInvariant() + " " + (tabBytes[i] / tabCalls[i] / 1024.0).ToString("0", CultureInfo.InvariantCulture));
            Line("KB POR REFRESCO LENTO Y PESTAÑA: " + string.Join(" · ", tabLine));
            report.Check("CONSOLA: refresco lento a 4/s como mucho y solo con ciclos nuevos o por petición", slowCalls <= realSeconds * RefreshCadence.DefaultHz + cad.Forced + 1
                && slowCalls >= realSeconds * RefreshCadence.DefaultHz * 0.9);
            report.Check("CONSOLA: el refresco rápido no asigna memoria en los cuadros sin novedad", quietFrames > 0 && quietFastBytes == 0);
            report.Check("CONSOLA: la memoria por segundo de la consola baja a menos de la mitad frente a la cadencia fija", nowRate * 2 < legacyRate);
            report.Check("CONSOLA: las once pestañas recorridas", tabCalls.All(c => c > 0));

            // Parte de RENDIMIENTO con lo medido.
            PerformanceWindow w = game.Performance.Window();
            Line("PARTE: " + model.Performance.SimulationText);
            Line("PARTE: " + model.Performance.InterfaceText);
            Line("PARTE: " + model.Performance.MemoryText);
            Line("PARTE: " + model.Performance.SystemsText);
            report.Check("PARTE DE RENDIMIENTO: simulación con presupuesto y aplazados, interfaz con cadencia, memoria con recolecciones",
                model.Performance.SimulationText.StartsWith("SIMULACIÓN: ", StringComparison.Ordinal) && model.Performance.SimulationText.Contains("PRESUPUESTO 2 MS")
                && model.Performance.InterfaceText.Contains("PANELES") && !model.Performance.SimulationText.Contains(" 0 CICLOS/S") && model.Performance.MemoryText.Contains("KB/S ASIGNADOS")
                && (model.Performance.MemoryText.Contains(" RECOLECCIONES EN ") || model.Performance.MemoryText.Contains(" RECOLECCIÓN EN ")) && model.Performance.SystemsText.StartsWith("SUBSISTEMAS MÁS COSTOSOS: ", StringComparison.Ordinal)
                && w.Frames == PerformanceMonitor.WindowFrames);
            // Pausa: medio minuto real sin ciclos.
            game.SetSpeed(SimSpeed.Paused);
            long pausedBefore = cad.Refreshes, pausedFast = 0, pausedTicks = e.CompletedTicks;
            for (int i = 0; i < PfPauseFrames; i++)
            {
                now += PfFrame;
                game.Update(PfFrame);
                long b0 = GC.GetAllocatedBytesForCurrentThread();
                model.RefreshFast(game);
                long fb = GC.GetAllocatedBytesForCurrentThread() - b0;
                if (i > 0) pausedFast += fb;
                if (cad.Due(now, e.CompletedTicks)) model.RefreshSlow(game, saves, null);
            }

            game.Performance.EndFrame();
            long pausedRefreshes = cad.Refreshes - pausedBefore;
            double pauseSeconds = PfPauseFrames * PfFrame;
            Line(string.Format(CultureInfo.InvariantCulture, "PAUSA DE {0:0} S: {1} REFRESCOS LENTOS (LATIDO CADA {2:0} S; A CADENCIA FIJA {3:0}) · REFRESCO RÁPIDO {4} B EN {5} CUADROS",
                pauseSeconds, pausedRefreshes, RefreshCadence.IdleSeconds, pauseSeconds * PfLegacyHz, pausedFast, PfPauseFrames - 1));
            report.Check("CONSOLA: en pausa, solo el latido de los paneles y el refresco rápido sin asignar memoria",
                e.CompletedTicks == pausedTicks && pausedRefreshes <= pauseSeconds / RefreshCadence.IdleSeconds + 2 && pausedFast == 0);

            Line(string.Format(CultureInfo.InvariantCulture, "COSTE REAL: SIMULACIÓN {0:0.00} µS/CICLO · CONSOLA {1:0.0} µS POR CUADRO · {2} CUADROS EN EL MONITOR",
                simWatch.Elapsed.TotalMilliseconds * 1000 / Math.Max(1, e.CompletedTicks), game.Performance.TotalInterfaceMs * 1000 / Math.Max(1, game.Performance.TotalFrames),
                game.Performance.TotalFrames));
            game.Shutdown();
            twin.Shutdown();

            PerformanceLongRun(report, seed);
        }

        /// <summary>Treinta jornadas de simulación con medición por subsistema: memoria retenida, picos y coste.</summary>
        private static void PerformanceLongRun(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            game.Systems.ProfilingEnabled = true;
            game.Start();
            var command = new PfCommand();
            int tps = game.Config.TicksPerSecond;
            var retained = new List<long>();
            var watch = new Stopwatch();
            long ticks = 0, bytes = 0, peakTick = 0, gen0Before = GC.CollectionCount(0);
            for (int minute = 1; minute <= PfLongDays * 1440; minute++)
            {
                command.Decide(game);
                for (int t = 0; t < tps; t++)
                {
                    long b = GC.GetAllocatedBytesForCurrentThread();
                    watch.Start();
                    game.Step(1);
                    watch.Stop();
                    long d = GC.GetAllocatedBytesForCurrentThread() - b;
                    ticks++;
                    bytes += d;
                    if (d > peakTick) peakTick = d;
                }

                if (minute % (5 * 1440) == 0)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                    retained.Add(GC.GetTotalMemory(false));
                }
            }

            long gen0 = GC.CollectionCount(0) - gen0Before;
            Line("MEMORIA RETENIDA CADA 5 JORNADAS: " + string.Join(" · ", retained.Select((r, i) => "D+" + (i + 1) * 5 + " " + (r / 1024) + " KB")));
            long lastTen = retained[retained.Count - 1] - retained[retained.Count - 3];
            Line(string.Format(CultureInfo.InvariantCulture,
                "{0} JORNADAS: {1} CICLOS · {2:0.00} µS/CICLO · {3:0.0} B/CICLO · PICO DE UN CICLO {4:0.0} KB · {5} RECOLECCIONES · CRECIMIENTO EN LAS 10 ÚLTIMAS JORNADAS {6} KB",
                PfLongDays, ticks, watch.Elapsed.TotalMilliseconds * 1000 / ticks, bytes / (double)ticks, peakTick / 1024.0, gen0, lastTen / 1024));
            var all = new List<SystemTiming>();
            for (int i = 0; i < game.Systems.Count; i++) all.Add(game.Systems.GetTiming(i));
            Line("MAYORES PICOS POR SUBSISTEMA: " + string.Join(" · ", all.OrderByDescending(t => t.MaxAllocatedBytes).Take(5)
                .Select(t => t.Id + " " + (t.MaxAllocatedBytes / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " KB EN EL CICLO " + t.MaxAllocatedTick)));
            Line("SUBSISTEMAS SIN ASIGNAR EN NINGÚN CICLO: " + all.Count(t => t.AllocatingSamples == 0) + " DE " + all.Count + " · CICLOS CON ASIGNACIÓN EN EL QUE MÁS: "
                + all.Max(t => t.AllocatingSamples) + " DE " + ticks);
            report.Check("LARGA DURACIÓN: la memoria retenida se estabiliza (menos de 128 KB en las 10 últimas jornadas)", lastTen < 128 * 1024);
            report.Check("LARGA DURACIÓN: menos de 64 B por ciclo de media y ningún ciclo por encima de 256 KB", bytes / (double)ticks < 64 && peakTick < 256 * 1024);
            report.Check("LARGA DURACIÓN: picos por subsistema registrados con su ciclo", all.All(t => t.MaxAllocatedBytes <= t.AllocatedBytes)
                && all.Where(t => t.MaxAllocatedBytes > 0).All(t => t.MaxAllocatedTick >= 1 && t.MaxAllocatedTick <= ticks) && all.Any(t => t.MaxAllocatedBytes > 0));
            game.Shutdown();
        }
    }
}
