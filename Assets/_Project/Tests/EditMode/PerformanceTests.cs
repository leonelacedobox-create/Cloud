using System;
using System.Globalization;
using System.Threading;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem.Settings;

namespace Retaguardia.Tests.EditMode
{
    /// <summary>
    /// Rendimiento de simulación (0.0.79): presupuesto de ciclos por cuadro, monitor de rendimiento, picos de memoria por
    /// subsistema, cadencia de los paneles, reloj sin recomposición y ajustes de RENDIMIENTO.
    /// </summary>
    public sealed class PerformanceTests
    {
        private static GameCatalog _catalog;

        private static GameCatalog Catalog => _catalog ?? (_catalog = GameCatalog.Load(new DirectoryCatalogSource(CatalogLocator.FindDirectory())));

        /// <summary>Destino de ciclos que avanza un reloj simulado al ejecutar cada ciclo.</summary>
        private sealed class CostlyTarget : ITickTarget
        {
            public long Now;
            public long CostPerTick = 3;
            public long Executed;
            public long LastTick;

            public void ExecuteTick(long tick)
            {
                Now += CostPerTick;
                Executed++;
                Assert.AreEqual(LastTick + 1, tick, "los ciclos se ejecutan en orden y sin saltos");
                LastTick = tick;
            }
        }

        private static TickEngine Engine(CostlyTarget target, double budgetMs)
        {
            var engine = new TickEngine(target, 10, 40, 10.0);
            engine.SetBudgetClock(() => target.Now, 1.0);
            engine.FrameBudgetMs = budgetMs;
            engine.SetSpeed(SimSpeed.X1);
            return engine;
        }

        [Test]
        public void TheBudgetSpreadsDueTicksOverFramesWithoutLosingAny()
        {
            var target = new CostlyTarget();
            TickEngine engine = Engine(target, 8);

            // 1 s real a x1 = 10 ciclos vencidos; a 3 ms por ciclo, el presupuesto de 8 ms deja pasar 3 por cuadro.
            Assert.AreEqual(3, engine.Advance(1.0));
            Assert.AreEqual(7, engine.Backlog);
            Assert.AreEqual(1, engine.BudgetCuts);
            Assert.AreEqual(7, engine.DeferredTicks);
            Assert.AreEqual(9.0, engine.LastAdvanceMs, 1e-9);

            int frames = 1;
            while (engine.Backlog > 0 && frames < 10)
            {
                engine.Advance(1e-6);
                frames++;
            }

            Assert.AreEqual(10, target.Executed, "los diez ciclos vencidos se ejecutan, repartidos");
            Assert.AreEqual(4, frames, "3 + 3 + 3 + 1");
            Assert.AreEqual(0, engine.DroppedTicks);
            Assert.AreEqual(7, engine.MaxBacklog);
        }

        [Test]
        public void ASingleCostlyTickStillAdvancesAndNoBudgetMeansNoCut()
        {
            var target = new CostlyTarget { CostPerTick = 50 };
            TickEngine engine = Engine(target, 8);
            Assert.AreEqual(1, engine.Advance(0.2), "al menos un ciclo por cuadro, aunque supere el presupuesto");
            Assert.AreEqual(1, engine.Backlog);

            var free = new CostlyTarget { CostPerTick = 50 };
            TickEngine unbounded = Engine(free, 0);
            Assert.AreEqual(2, unbounded.Advance(0.2));
            Assert.AreEqual(0, unbounded.BudgetCuts);
        }

        [Test]
        public void ABacklogBeyondOneFullAdvanceIsDropped()
        {
            var target = new CostlyTarget { CostPerTick = 10 };
            var engine = new TickEngine(target, 10, 5, 60.0);
            engine.SetBudgetClock(() => target.Now, 1.0);
            engine.FrameBudgetMs = 8;
            engine.SetSpeed(SimSpeed.X4);
            // 1 s a x4 = 40 ciclos vencidos: se ejecuta 1, esperan 5 (una llamada completa) y se descartan 34.
            Assert.AreEqual(1, engine.Advance(1.0));
            Assert.AreEqual(5, engine.Backlog);
            Assert.AreEqual(34, engine.DroppedTicks);
        }

        [Test]
        public void TheBudgetDoesNotChangeTheCampaign()
        {
            GameManager budgeted = GameComposition.CreateGame(TestGames.Config(), null, Catalog);
            budgeted.Start();
            long clock = 0;
            budgeted.Engine.SetBudgetClock(() => clock += 2, 1.0);
            budgeted.SetFrameBudget(5);
            budgeted.SetSpeed(SimSpeed.X4);
            // Cuadros de 0.2 s a x4 (8 ciclos vencidos); a 2 ms por consulta del reloj y 5 ms de presupuesto pasan 3 por
            // llamada: el resto espera a los cuadros siguientes.
            for (int frame = 0; frame < 150; frame++)
            {
                budgeted.Update(0.2);
                budgeted.Update(1e-6);
                budgeted.Update(1e-6);
            }

            while (budgeted.Engine.Backlog > 0) budgeted.Update(1e-6);
            Assert.Greater(budgeted.Engine.BudgetCuts, 0, "con 2 ms por consulta del reloj el presupuesto corta");
            Assert.AreEqual(0, budgeted.Engine.DroppedTicks);

            GameManager direct = GameComposition.CreateGame(TestGames.Config(), null, Catalog);
            direct.Start();
            direct.Step(budgeted.Engine.CompletedTicks);
            Assert.AreEqual(1200, budgeted.Engine.CompletedTicks, "30 s reales a x4");
            Assert.AreEqual(direct.ComputeStateHash(), budgeted.ComputeStateHash(), "mismos ciclos, mismo orden, misma campaña");
        }

        [Test]
        public void TheMonitorKeepsAWindowWithPeaksAndTotals()
        {
            var m = new PerformanceMonitor { BudgetMs = 4 };
            long allocated = 0;
            int collections = 0;
            m.AllocationProbe = () => allocated;
            m.CollectionProbe = () => collections;
            for (int i = 0; i < PerformanceMonitor.WindowFrames + 100; i++)
            {
                m.BeginFrame(1.0 / 60.0);
                m.NoteSimulation(1, i == 50 ? 9.0 : 1.0, 0);
                m.NoteInterface(0.5);
                allocated += i % 2 == 0 ? 100 : 300;
                if (i % 100 == 99) collections++;
            }

            m.EndFrame();
            Assert.AreEqual(PerformanceMonitor.WindowFrames + 100, m.TotalFrames);
            Assert.AreEqual(PerformanceMonitor.WindowFrames, m.Count);
            Assert.AreEqual(9.0, m.PeakSimulationMs, 1e-9);
            Assert.AreEqual(1, m.FramesOverBudget);
            Assert.AreEqual(7, m.TotalCollections);
            PerformanceWindow w = m.Window();
            Assert.AreEqual(PerformanceMonitor.WindowFrames, w.Frames);
            Assert.AreEqual(1.0, w.PeakSimulationMs, 1e-9, "el pico del cuadro 50 ya salió de la ventana");
            Assert.AreEqual(200, w.BytesPerFrame, 1e-9);
            Assert.AreEqual(300, w.PeakAllocatedBytes);
            Assert.AreEqual(60, w.TicksPerSecond, 1e-6);
            Assert.AreEqual(0.5, w.AverageInterfaceMs, 1e-9);
        }

        [Test]
        public void AFailingProbeIsDroppedAndTheMonitorDoesNotAllocate()
        {
            var m = new PerformanceMonitor();
            m.AllocationProbe = () => throw new NotSupportedException();
            m.BeginFrame(0.016);
            m.EndFrame();
            Assert.IsNull(m.AllocationProbe, "una sonda que falla se retira");

            m.AllocationProbe = GC.GetAllocatedBytesForCurrentThread;
            for (int i = 0; i < 10; i++)
            {
                m.BeginFrame(0.016);
                m.NoteSimulation(1, 0.1, 0);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                m.BeginFrame(0.016);
                m.NoteSimulation(1, 0.1, 0);
                m.NoteInterface(0.2);
            }

            PerformanceWindow w = m.Window();
            long cost = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0, cost, "registrar y resumir no asigna memoria");
            Assert.Greater(w.Frames, 0);
        }

        [Test]
        public void TheSchedulerRecordsTheAllocationPeakOfEachSubsystem()
        {
            GameManager game = GameComposition.CreateGame(TestGames.Config(), null, Catalog);
            game.Systems.AllocationProbe = GC.GetAllocatedBytesForCurrentThread;
            game.Systems.ProfilingEnabled = true;
            game.Start();
            game.Step(14400);
            long total = 0, peak = 0;
            for (int i = 0; i < game.Systems.Count; i++)
            {
                SystemTiming t = game.Systems.GetTiming(i);
                total += t.AllocatedBytes;
                if (t.MaxAllocatedBytes > peak) peak = t.MaxAllocatedBytes;
                Assert.LessOrEqual(t.MaxAllocatedBytes, t.AllocatedBytes, t.Id);
                Assert.LessOrEqual(t.AllocatingSamples, t.Samples, t.Id);
                if (t.MaxAllocatedBytes > 0) Assert.That(t.MaxAllocatedTick, Is.InRange(1, 14400), t.Id);
            }

            Assert.Greater(total, 0, "los partes de radio asignan sus textos");
            Assert.Greater(peak, 0);
        }

        [Test]
        public void TheCadenceRefreshesOnlyWithNewTicksOrWhenAsked()
        {
            var c = new RefreshCadence { Hz = 4 };
            Assert.IsTrue(c.Due(0.0, 0), "la primera consulta refresca");
            Assert.IsFalse(c.Due(0.1, 1), "antes del plazo de 0.25 s");
            Assert.IsTrue(c.Due(0.25, 3), "plazo vencido con ciclos nuevos");
            Assert.IsFalse(c.Due(0.5, 3), "sin ciclos nuevos: se omite");
            Assert.AreEqual(1, c.Skipped);
            Assert.IsFalse(c.Due(1.5, 3));
            Assert.IsTrue(c.Due(2.3, 3), "latido cada 2 s aun sin ciclos nuevos");
            Assert.AreEqual(1, c.Heartbeats);
            c.Force();
            Assert.IsTrue(c.Due(2.31, 3), "una orden pide refresco al momento");
            Assert.IsFalse(c.Due(2.32, 3), "una sola vez");
            Assert.AreEqual(2, c.Forced, "la primera consulta y la orden");
            c.Hz = 100;
            Assert.AreEqual(RefreshCadence.MaxHz, c.Hz);
            c.Hz = 0;
            Assert.AreEqual(RefreshCadence.MinHz, c.Hz);
        }

        [Test]
        public void TheClockRebuildsOnlyWhenWhatItShowsChanges()
        {
            GameManager game = GameComposition.CreateGame(TestGames.Config(), null, Catalog);
            game.Start();
            var clock = new ClockModel();
            clock.Refresh(game);
            Assert.AreEqual(1, clock.Rebuilds);
            string time = clock.TimeText;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) clock.Refresh(game);
            long cost = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0, cost, "consultado a cada cuadro sin cambios, el reloj no asigna memoria");
            Assert.AreEqual(1, clock.Rebuilds);
            game.Step(10);
            clock.Refresh(game);
            Assert.AreEqual(2, clock.Rebuilds);
            Assert.AreNotEqual(time, clock.TimeText);
            game.SetSpeed(SimSpeed.X4);
            clock.Refresh(game);
            Assert.AreEqual("CADENCIA X4", clock.StatusText);
            game.SetSpeed(SimSpeed.Paused);
            clock.Refresh(game);
            Assert.AreEqual("RELOJ EN PAUSA", clock.StatusText);
        }

        /// <summary>
        /// La hora compuesta (0.0.94) dice lo mismo que <c>CampaignTime.ToString</c>: en cada hora y minuto de un día, en días
        /// de una a siete cifras y en segundos sueltos, también detrás de otro texto y con otras culturas activas.
        /// </summary>
        [Test]
        public void TheComposedCampaignTimeSaysWhatItsStringSays()
        {
            var t = new TextComposer(4);
            CultureInfo culture = Thread.CurrentThread.CurrentCulture;
            int checks = 0;
            try
            {
                foreach (string name in new[] { "", "es-ES", "ar-SA", "fa-IR", "de-CH" })
                {
                    Thread.CurrentThread.CurrentCulture = new CultureInfo(name);
                    foreach (int day in new[] { 0, 1, 9, 10, 99, 123, 1000, 1234567 })
                    {
                        for (int minute = 0; minute < 1440; minute += day == 0 ? 1 : 7)
                        {
                            var time = CampaignTime.FromComponents(day, minute / 60, minute % 60, minute % 60);
                            Assert.AreEqual(time.ToString(), time.AddTo(t.Begin()).ToString(), name + " " + day + " " + minute);
                            checks++;
                        }
                    }

                    var late = CampaignTime.FromComponents(3, 23, 59, 59);
                    Assert.AreEqual("HORA " + late, late.AddTo(t.Begin().Add("HORA ")).ToString(), name);
                }
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = culture;
            }

            Assert.Greater(checks, 5 * 1440);
        }

        /// <summary>
        /// El reloj (0.0.94) compone la hora en un búfer: ciclo a ciclo durante dos horas, dice lo mismo que la hora de la
        /// partida, en cada minuto nuevo solo asigna la cadena de su texto y dentro del minuto conserva la suya, también al
        /// cambiar la cadencia.
        /// </summary>
        [Test]
        public void TheClockAllocatesOnlyItsNewTimeEachMinute()
        {
            GameManager game = GameComposition.CreateGame(TestGames.Config(), null, Catalog);
            game.Start();
            int tps = game.Config.TicksPerSecond;
            var clock = new ClockModel();
            clock.Refresh(game);
            long bytes = 0, expected = 0;
            int wrong = 0, kept = 0, minutes = 0;
            for (int i = 0; i < 120 * tps; i++)
            {
                game.Step(1); // un ciclo: los de dentro del minuto no cambian la hora
                string before = clock.TimeText;
                long a = GC.GetAllocatedBytesForCurrentThread();
                clock.Refresh(game);
                bytes += GC.GetAllocatedBytesForCurrentThread() - a;
                string text = clock.TimeText;
                if (text != game.CurrentTime.ToString()) wrong++;
                if (ReferenceEquals(text, before)) kept++;
                else
                {
                    expected += (22 + 2 * text.Length + 7) / 8 * 8;
                    minutes++;
                }
            }

            Assert.AreEqual(0, wrong, "La hora que muestra es la de la partida.");
            Assert.GreaterOrEqual(minutes, 119, "Una hora nueva en cada minuto.");
            Assert.Greater(kept, minutes, "Dentro del minuto, la misma hora con la misma cadena.");
            Assert.Greater(expected, 0);
            Assert.LessOrEqual(bytes, expected, bytes + " B para " + expected + " B de cadenas nuevas.");

            // Un cambio de cadencia dentro del minuto cambia el estado, no la hora.
            string shown = clock.TimeText;
            game.SetSpeed(SimSpeed.X4);
            long b = GC.GetAllocatedBytesForCurrentThread();
            clock.Refresh(game);
            long spent = GC.GetAllocatedBytesForCurrentThread() - b;
            Assert.AreEqual("CADENCIA X4", clock.StatusText);
            Assert.AreSame(shown, clock.TimeText, "La misma hora con la misma cadena.");
            Assert.AreEqual(0, spent);
            game.Dispose();
        }

        [Test]
        public void ThePerformanceSettingsReachTheCoreAndTheConsole()
        {
            var s = new CommandSettings(Catalog.Settings);
            Assert.AreEqual("4", s.GetText(SettingIds.PanelRefresh));
            Assert.AreEqual("8", s.GetText(SettingIds.FrameBudget));
            Assert.IsFalse(s.GetBool(SettingIds.SystemProfile));
            foreach (string id in new[] { SettingIds.PanelRefresh, SettingIds.FrameBudget, SettingIds.SystemProfile })
                Assert.AreEqual(SettingSection.Performance, s.Definitions[s.IndexOf(id)].Section, id);

            GameManager game = GameComposition.CreateGame(TestGames.Config(), null, Catalog);
            game.Start();
            Assert.AreEqual(0, game.Engine.FrameBudgetMs, "el núcleo arranca sin presupuesto: lo fija el anfitrión");
            PerformanceSettings.Apply(s, game);
            Assert.AreEqual(8, game.Engine.FrameBudgetMs);
            Assert.AreEqual(8, game.Performance.BudgetMs);
            Assert.IsFalse(game.Systems.ProfilingEnabled);

            Assert.AreEqual(SettingResult.Ok, s.SetChoice(SettingIds.FrameBudget, "0"));
            Assert.AreEqual(SettingResult.Ok, s.SetChoice(SettingIds.PanelRefresh, "10"));
            Assert.AreEqual(SettingResult.Ok, s.SetBool(SettingIds.SystemProfile, true));
            PerformanceSettings.Apply(s, game);
            Assert.AreEqual(0, game.Engine.FrameBudgetMs, "SIN LÍMITE");
            Assert.IsTrue(game.Systems.ProfilingEnabled);

            var console = new CommandCenterModel();
            SettingsBridge.Apply(s, console);
            Assert.AreEqual(10, console.Cadence.Hz);

            var panel = new SettingsModel();
            panel.Show();
            panel.Select(SettingSection.Performance);
            game.Step(100);
            Assert.IsTrue(console.Performance.Refresh(game, console.Cadence, 10.0));
            panel.PerformanceNote = console.Performance.Note;
            panel.Refresh(s, null);
            Assert.AreEqual(3, panel.Rows.Count);
            StringAssert.StartsWith("SIMULACIÓN: ", panel.SectionNote);
            StringAssert.Contains("SIN PRESUPUESTO", console.Performance.SimulationText);
            StringAssert.StartsWith("SUBSISTEMAS MÁS COSTOSOS: ", console.Performance.SystemsText);
            StringAssert.StartsWith("MEMORIA: SIN SONDA", console.Performance.MemoryText);
            Assert.IsFalse(console.Performance.Refresh(game, console.Cadence, 10.5), "como mucho una vez por segundo");
        }
    }
}
