using System;
using System.Collections.Generic;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Timing;
using Retaguardia.Presentation;
using Retaguardia.Simulation;

namespace Retaguardia.Tests
{
    public sealed class GameManagerTests
    {
        private static GameManager CreateStarted(out NoiseProbeSystem probe, ulong seed = GameConfig.DefaultSeed)
        {
            probe = new NoiseProbeSystem();
            GameManager game = GameComposition.CreateGame(TestGames.Config(seed), new[] { new TestModule("SONDAS", probe) });
            game.Start();
            return game;
        }

        [Test]
        public void ConstructionFreezesACopyOfTheConfig()
        {
            var config = new GameConfig { TicksPerSecond = 20 };
            var game = new GameManager(config);
            Assert.IsTrue(game.Config.IsFrozen);
            Assert.IsFalse(config.IsFrozen);
            Assert.AreEqual(20, game.Config.TicksPerSecond);
            Assert.Throws<InvalidOperationException>(() => game.Config.Seed = 1);
            Assert.AreEqual(GameState.Created, game.State);
        }

        [Test]
        public void InvalidConfigIsRejected()
        {
            Assert.Throws<ArgumentException>(() => new GameManager(new GameConfig { TicksPerSecond = 0 }));
            Assert.Throws<ArgumentException>(() => new GameManager(new GameConfig { DawnHour = 10, DuskHour = 11 }));
            Assert.Throws<ArgumentException>(() => new GameManager(new GameConfig { LogCapacity = 1 }));
        }

        [Test]
        public void StartRunsBootSequenceAndAppliesInitialSpeed()
        {
            GameManager game = CreateStarted(out _);
            Assert.AreEqual(GameState.Running, game.State);
            Assert.AreEqual(SimSpeed.X1, game.Speed);
            var expectedModules = new List<string>();
            foreach (IGameModule module in Retaguardia.Composition.GameComposition.CreateDefaultModules(Retaguardia.Data.GameCatalog.LoadDefault()))
            {
                expectedModules.Add(module.Name);
            }

            expectedModules.Add("SONDAS");
            Assert.AreEqual(SimulationModule.ModuleName, expectedModules[0]);
            CollectionAssert.AreEqual(expectedModules, game.InstalledModules);

            var entries = new List<LogEntry>();
            game.Log.Query(LogFilter.All, entries);
            entries.Reverse();
            StringAssert.StartsWith(GameVersion.Label, entries[0].Message);
            Assert.IsTrue(entries.Exists(e => e.Message == "SUBSISTEMA EN LÍNEA: CALENDARIO DE CAMPAÑA."));
            Assert.IsTrue(entries.Exists(e => e.Channel == LogChannel.Command && e.Message.StartsWith("INICIO DE OPERACIONES. D+0 06:00, AMANECER.")));
            Assert.AreEqual("RELOJ DE CAMPAÑA A CADENCIA X1.", game.Log.Latest.Message);
        }

        [Test]
        public void LifecycleGuards()
        {
            GameManager game = CreateStarted(out _);
            Assert.Throws<InvalidOperationException>(() => game.Start());
            Assert.Throws<InvalidOperationException>(() => game.Install(new SimulationModule()));
            Assert.Throws<InvalidOperationException>(() => game.RegisterSystem(new NoiseProbeSystem("late")));

            var fresh = new GameManager(TestGames.Config());
            fresh.Install(new SimulationModule());
            Assert.Throws<InvalidOperationException>(() => fresh.Install(new SimulationModule()));
            Assert.AreEqual(0, fresh.Update(1.0));
            Assert.AreEqual(0, fresh.Step(10));
            Assert.IsFalse(fresh.SetSpeed(SimSpeed.X2));
        }

        [Test]
        public void UpdateAdvancesAtSelectedSpeed()
        {
            GameManager game = CreateStarted(out NoiseProbeSystem probe);
            for (int i = 0; i < 8; i++)
            {
                game.Update(0.125);
            }

            Assert.AreEqual(10, game.Engine.CompletedTicks);

            game.SetSpeed(SimSpeed.X4);
            for (int i = 0; i < 8; i++)
            {
                game.Update(0.125);
            }

            Assert.AreEqual(50, game.Engine.CompletedTicks);
            Assert.AreEqual(50, probe.TicksSeen);
            Assert.AreEqual("D+0 06:05", game.CurrentTime.ToString());
        }

        [Test]
        public void TogglePauseRestoresLastActiveSpeed()
        {
            GameManager game = CreateStarted(out _);
            game.SetSpeed(SimSpeed.X2);
            Assert.IsTrue(game.TogglePause());
            Assert.AreEqual(SimSpeed.Paused, game.Speed);
            Assert.AreEqual(0, game.Update(1.0));
            Assert.AreEqual("RELOJ DE CAMPAÑA EN PAUSA.", game.Log.Latest.Message);
            game.TogglePause();
            Assert.AreEqual(SimSpeed.X2, game.Speed);
        }

        [Test]
        public void CycleSpeedRotatesAndResumesFromPause()
        {
            GameManager game = CreateStarted(out _);
            game.CycleSpeed();
            Assert.AreEqual(SimSpeed.X2, game.Speed);
            game.CycleSpeed();
            Assert.AreEqual(SimSpeed.X4, game.Speed);
            game.CycleSpeed();
            Assert.AreEqual(SimSpeed.X1, game.Speed);
            game.SetSpeed(SimSpeed.X4);
            game.TogglePause();
            game.CycleSpeed();
            Assert.AreEqual(SimSpeed.X4, game.Speed);
        }

        [Test]
        public void SpeedChangedEventIsRaised()
        {
            GameManager game = CreateStarted(out _);
            var changes = new List<SimSpeed>();
            game.SpeedChanged += (previous, current) => changes.Add(current);
            game.SetSpeed(SimSpeed.X4);
            game.TogglePause();
            CollectionAssert.AreEqual(new[] { SimSpeed.X4, SimSpeed.Paused }, changes);
        }

        [Test]
        public void CommandsApplyAtStartOfNextTickInOrder()
        {
            GameManager game = CreateStarted(out NoiseProbeSystem probe);
            game.SetSpeed(SimSpeed.Paused);
            game.Step(5);

            var applied = new List<long>();
            double before = probe.Accumulator;
            game.Enqueue(new AddToProbeCommand(probe, 1000, applied));
            game.Enqueue(new AddToProbeCommand(probe, 10, applied));
            Assert.AreEqual(2, game.Commands.PendingCount);
            Assert.AreEqual(before, probe.Accumulator);

            game.Step(1);
            CollectionAssert.AreEqual(new long[] { 6, 6 }, applied);
            Assert.Greater(probe.Accumulator, before + 1010);
            Assert.AreEqual(0, game.Commands.PendingCount);
            Assert.AreEqual(2, game.Commands.ExecutedCount);
        }

        [Test]
        public void CommandEnqueuedDuringTickRunsNextTick()
        {
            GameManager game = CreateStarted(out NoiseProbeSystem probe);
            var applied = new List<long>();
            game.Enqueue(new ChainCommand(game.Commands, new AddToProbeCommand(probe, 1, applied), applied));
            game.Step(1);
            CollectionAssert.AreEqual(new long[] { 1 }, applied);
            game.Step(1);
            CollectionAssert.AreEqual(new long[] { 1, 2 }, applied);
        }

        [Test]
        public void SystemFaultStopsSimulationAndReportsFlash()
        {
            var faulting = new FaultingSystem(failAtTick: 15);
            GameManager game = GameComposition.CreateGame(TestGames.Config(), new[] { new TestModule("FALLAS", faulting) });
            var states = new List<GameState>();
            game.StateChanged += (previous, current) => states.Add(current);
            game.Start();

            Assert.AreEqual(14, game.Step(100));
            Assert.AreEqual(GameState.Faulted, game.State);
            Assert.AreEqual(SimSpeed.Paused, game.Speed);
            Assert.AreEqual("test.faulting", game.LastFault.SourceId);
            Assert.AreEqual(15, game.LastFault.Tick);

            LogEntry flash = game.Log.Latest;
            Assert.AreEqual(Precedence.Flash, flash.Precedence);
            StringAssert.StartsWith("FALLA CRÍTICA EN SONDA DEFECTUOSA, CICLO 15", flash.Message);

            Assert.AreEqual(0, game.Update(1.0));
            Assert.AreEqual(0, game.Step(1));
            Assert.IsFalse(game.SetSpeed(SimSpeed.X1));
            Assert.Throws<InvalidOperationException>(() => game.Enqueue(new AddToProbeCommand(new NoiseProbeSystem(), 1)));

            game.Shutdown();
            CollectionAssert.AreEqual(new[] { GameState.Running, GameState.Faulted, GameState.Shutdown }, states);
        }

        [Test]
        public void FaultDuringRealTimeUpdateIsContained()
        {
            var faulting = new FaultingSystem(failAtTick: 3);
            GameManager game = GameComposition.CreateGame(TestGames.Config(), new[] { new TestModule("FALLAS", faulting) });
            game.Start();
            game.SetSpeed(SimSpeed.X4);
            Assert.DoesNotThrow(() => game.Update(0.25));
            Assert.AreEqual(GameState.Faulted, game.State);
            Assert.AreEqual(2, game.Engine.CompletedTicks);
        }

        [Test]
        public void ClockReportsAFaultThatComesWhilePaused()
        {
            var faulting = new FaultingSystem(failAtTick: 3);
            GameManager game = GameComposition.CreateGame(TestGames.Config(), new[] { new TestModule("FALLAS", faulting) });
            game.Start();
            ClockModel.TogglePause(game);
            var clock = new ClockModel();
            clock.Refresh(game);
            Assert.AreEqual("RELOJ EN PAUSA", clock.StatusText);
            game.Step(5);
            Assert.AreEqual(GameState.Faulted, game.State);
            clock.Refresh(game);
            Assert.AreEqual("FALLA: SIMULACIÓN DETENIDA", clock.StatusText, "La cadencia no cambia, pero la falla sí se anuncia.");
            game.Shutdown();
        }

        [Test]
        public void ShutdownIsIdempotentAndDiscardsPendingCommands()
        {
            GameManager game = CreateStarted(out NoiseProbeSystem probe);
            game.Enqueue(new AddToProbeCommand(probe, 1));
            game.Shutdown();
            game.Shutdown();
            game.Dispose();

            Assert.AreEqual(GameState.Shutdown, game.State);
            Assert.AreEqual(0, game.Commands.PendingCount);
            StringAssert.StartsWith("FIN DE OPERACIONES. NÚCLEO DETENIDO EN CICLO 0", game.Log.Latest.Message);
            Assert.AreEqual(Precedence.Priority, FindLatest(game, "ANULADA(S) POR CIERRE").Precedence);
            Assert.AreEqual(0, game.Update(1.0));
        }

        [Test]
        public void LogEntriesDuringTickAreStampedWithExecutingTick()
        {
            GameManager game = CreateStarted(out _);
            game.SetSpeed(SimSpeed.Paused);
            game.Step(600); // 07:00, transición a DÍA durante el ciclo 600
            LogEntry dayReport = FindLatest(game, "CONDICIONES DIURNAS");
            Assert.AreEqual(600, dayReport.Tick);
            Assert.AreEqual("D+0 07:00", dayReport.Time.ToString());
        }

        [Test]
        public void SameSeedSameStateRegardlessOfFrameTimingAndSpeed()
        {
            // Partida A: tiempo real irregular y cambios de cadencia.
            GameManager a = CreateStarted(out _, seed: 777);
            double[] frames = { 0.016, 0.033, 0.007, 0.1, 0.25, 0.016, 0.05 };
            SimSpeed[] speeds = { SimSpeed.X1, SimSpeed.X4, SimSpeed.X2, SimSpeed.Paused, SimSpeed.X4 };
            int frame = 0;
            while (a.Engine.CompletedTicks < 3000)
            {
                if (frame % 97 == 0)
                {
                    a.SetSpeed(speeds[frame / 97 % speeds.Length]);
                }

                a.Update(frames[frame % frames.Length]);
                frame++;
                if (a.IsPaused && frame % 97 == 50)
                {
                    a.TogglePause();
                }
            }

            long reached = a.Engine.CompletedTicks;

            // Partida B: paso directo hasta el mismo ciclo.
            GameManager b = CreateStarted(out _, seed: 777);
            b.Step(reached);

            Assert.AreEqual(a.ComputeStateHash(), b.ComputeStateHash());

            // Partida C: otra semilla, mismo ciclo -> huella distinta.
            GameManager c = CreateStarted(out _, seed: 778);
            c.Step(reached);
            Assert.AreNotEqual(a.ComputeStateHash(), c.ComputeStateHash());
        }

        [Test]
        public void CommandsMakeStateDivergeOnlyWhenApplied()
        {
            GameManager a = CreateStarted(out NoiseProbeSystem probeA, seed: 5);
            GameManager b = CreateStarted(out NoiseProbeSystem probeB, seed: 5);
            a.Step(100);
            b.Step(100);
            Assert.AreEqual(a.ComputeStateHash(), b.ComputeStateHash());

            a.Enqueue(new AddToProbeCommand(probeA, 1));
            b.Enqueue(new AddToProbeCommand(probeB, 1));
            a.Step(50);
            b.Step(50);
            Assert.AreEqual(a.ComputeStateHash(), b.ComputeStateHash());

            a.Enqueue(new AddToProbeCommand(probeA, 1));
            a.Step(1);
            b.Step(1);
            Assert.AreNotEqual(a.ComputeStateHash(), b.ComputeStateHash());
        }

        [Test]
        public void DroppedTicksAreReported()
        {
            var config = TestGames.Config();
            config.MaxTicksPerFrame = 2;
            config.MaxFrameDeltaSeconds = 5.0;
            GameManager game = GameComposition.CreateGame(config);
            game.Start();
            game.SetSpeed(SimSpeed.X4);
            Assert.AreEqual(2, game.Update(1.0));
            Assert.AreEqual(38, game.Engine.DroppedTicks);
            Assert.AreEqual("DESFASE DE RELOJ. CICLOS DESCARTADOS POR SOBRECARGA.", game.Log.Latest.Message);
            Assert.AreEqual(Precedence.Priority, game.Log.Latest.Precedence);
        }

        private static LogEntry FindLatest(GameManager game, string fragment)
        {
            var entries = new List<LogEntry>();
            game.Log.Query(LogFilter.All, entries);
            LogEntry match = entries.Find(e => e.Message.Contains(fragment));
            Assert.IsTrue(match.IsValid, "No se encontró el parte: " + fragment);
            return match;
        }
    }
}
