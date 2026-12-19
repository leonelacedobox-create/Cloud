using System;
using NUnit.Framework;
using Retaguardia.Core.Timing;

namespace Retaguardia.Tests
{
    public sealed class TickEngineTests
    {
        private RecordingTickTarget _target;

        [SetUp]
        public void SetUp()
        {
            _target = new RecordingTickTarget();
        }

        private TickEngine Create(int tps = 10, int maxTicks = 40, double maxDelta = 0.25)
        {
            return new TickEngine(_target, tps, maxTicks, maxDelta);
        }

        /// <summary>Alimenta tiempo real con cuadros de 1/8 s (exactos en binario).</summary>
        private static int Feed(TickEngine engine, double realSeconds, double frame = 0.125)
        {
            int executed = 0;
            int frames = (int)Math.Round(realSeconds / frame);
            for (int i = 0; i < frames; i++)
            {
                executed += engine.Advance(frame);
            }

            return executed;
        }

        [Test]
        public void StartsPausedAndAdvancesNothing()
        {
            TickEngine engine = Create();
            Assert.AreEqual(SimSpeed.Paused, engine.Speed);
            Assert.AreEqual(0, Feed(engine, 5.0));
            Assert.AreEqual(0, engine.CompletedTicks);
        }

        [TestCase(SimSpeed.X1, 10)]
        [TestCase(SimSpeed.X2, 20)]
        [TestCase(SimSpeed.X4, 40)]
        public void SpeedMultipliesTicksPerRealSecond(SimSpeed speed, int expectedPerSecond)
        {
            TickEngine engine = Create();
            engine.SetSpeed(speed);
            Assert.AreEqual(expectedPerSecond * 3, Feed(engine, 3.0));
            Assert.AreEqual(expectedPerSecond * 3, engine.CompletedTicks);
        }

        [Test]
        public void SixtyFpsFramesProduceExactlyTenTicksPerSecond()
        {
            TickEngine engine = Create();
            engine.SetSpeed(SimSpeed.X1);
            int executed = 0;
            for (int i = 0; i < 600; i++)
            {
                executed += engine.Advance(1.0 / 60.0);
            }

            Assert.AreEqual(100, executed);
        }

        [Test]
        public void TicksAreSequentialFromOne()
        {
            TickEngine engine = Create();
            engine.SetSpeed(SimSpeed.X4);
            Feed(engine, 1.0);
            for (int i = 0; i < _target.Ticks.Count; i++)
            {
                Assert.AreEqual(i + 1, _target.Ticks[i]);
            }
        }

        [Test]
        public void SimulationSecondsDeriveFromTickCount()
        {
            TickEngine engine = Create();
            engine.Step(12345);
            Assert.AreEqual(1234.5, engine.SimulationSeconds, 1e-9);
            Assert.AreEqual(0.1, engine.TickDuration, 1e-12);
        }

        [Test]
        public void LargeFrameIsClampedAndAccounted()
        {
            TickEngine engine = Create(maxDelta: 0.25);
            engine.SetSpeed(SimSpeed.X1);
            int executed = engine.Advance(10.0);
            Assert.AreEqual(2, executed); // 0.25 s * 10 = 2.5 ciclos -> 2 + fracción pendiente
            Assert.AreEqual(9.75, engine.ClampedRealSeconds, 1e-9);
            Assert.AreEqual(0.5, engine.Alpha, 1e-9);
        }

        [Test]
        public void ExcessTicksBeyondBudgetAreDroppedNotQueued()
        {
            TickEngine engine = Create(maxTicks: 5, maxDelta: 10.0);
            engine.SetSpeed(SimSpeed.X4);
            int executed = engine.Advance(1.0); // 40 ciclos vencidos, presupuesto 5
            Assert.AreEqual(5, executed);
            Assert.AreEqual(35, engine.DroppedTicks);
            Assert.AreEqual(0, engine.Advance(0.0));
            Assert.Less(engine.Alpha, 1.0);
        }

        [Test]
        public void PauseDiscardsPendingFraction()
        {
            TickEngine engine = Create();
            engine.SetSpeed(SimSpeed.X1);
            engine.Advance(0.05); // medio ciclo
            Assert.AreEqual(0.5, engine.Alpha, 1e-9);
            engine.SetSpeed(SimSpeed.Paused);
            Assert.AreEqual(0.0, engine.Alpha);
            engine.SetSpeed(SimSpeed.X1);
            Assert.AreEqual(0, engine.Advance(0.05));
        }

        [Test]
        public void StepIgnoresPause()
        {
            TickEngine engine = Create();
            Assert.IsTrue(engine.IsPaused);
            Assert.AreEqual(25, engine.Step(25));
            Assert.AreEqual(25, engine.CompletedTicks);
        }

        [Test]
        public void InvalidDeltasAreIgnored()
        {
            TickEngine engine = Create();
            engine.SetSpeed(SimSpeed.X1);
            Assert.AreEqual(0, engine.Advance(-1.0));
            Assert.AreEqual(0, engine.Advance(double.NaN));
            Assert.AreEqual(0, engine.Advance(0.0));
            Assert.AreEqual(0, engine.CompletedTicks);
        }

        [Test]
        public void TargetCanPauseMidAdvance()
        {
            TickEngine engine = Create(maxDelta: 10.0);
            engine.SetSpeed(SimSpeed.X4);
            _target.OnTick = t =>
            {
                if (t == 3)
                {
                    engine.SetSpeed(SimSpeed.Paused);
                }
            };

            Assert.AreEqual(3, engine.Advance(1.0));
            Assert.AreEqual(3, engine.CompletedTicks);
        }

        [Test]
        public void ReentrantAdvanceThrows()
        {
            TickEngine engine = Create();
            engine.SetSpeed(SimSpeed.X1);
            _target.OnTick = t => engine.Step(1);
            Assert.Throws<InvalidOperationException>(() => engine.Step(1));
        }

        [Test]
        public void FailedTickIsNotCounted()
        {
            TickEngine engine = Create();
            _target.OnTick = t =>
            {
                if (t == 4)
                {
                    throw new InvalidOperationException("falla");
                }
            };

            Assert.Throws<InvalidOperationException>(() => engine.Step(10));
            Assert.AreEqual(3, engine.CompletedTicks);
            Assert.IsFalse(engine.IsExecuting);
        }

        [Test]
        public void ActiveTickReportsTickInProgress()
        {
            TickEngine engine = Create();
            long observed = -1;
            _target.OnTick = t => observed = engine.ActiveTick;
            engine.Step(7);
            Assert.AreEqual(7, observed);
            Assert.AreEqual(7, engine.ActiveTick);
        }

        [Test]
        public void SpeedChangedFiresOnlyOnEffectiveChange()
        {
            TickEngine engine = Create();
            int changes = 0;
            engine.SpeedChanged += (previous, current) => changes++;
            engine.SetSpeed(SimSpeed.X2);
            engine.SetSpeed(SimSpeed.X2);
            engine.SetSpeed(SimSpeed.Paused);
            Assert.AreEqual(2, changes);
        }

        [Test]
        public void UndefinedSpeedIsRejected()
        {
            TickEngine engine = Create();
            Assert.Throws<ArgumentOutOfRangeException>(() => engine.SetSpeed((SimSpeed)3));
        }

        [Test]
        public void ConstructorValidatesArguments()
        {
            Assert.Throws<ArgumentNullException>(() => new TickEngine(null, 10, 40, 0.25));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TickEngine(_target, 0, 40, 0.25));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TickEngine(_target, 10, 0, 0.25));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TickEngine(_target, 10, 40, 0));
        }

        [Test]
        public void SpeedCycleOrder()
        {
            Assert.AreEqual(SimSpeed.X2, SimSpeed.X1.NextActive());
            Assert.AreEqual(SimSpeed.X4, SimSpeed.X2.NextActive());
            Assert.AreEqual(SimSpeed.X1, SimSpeed.X4.NextActive());
            Assert.AreEqual(SimSpeed.X1, SimSpeed.Paused.NextActive());
            Assert.AreEqual("PAUSA", SimSpeed.Paused.ToLabel());
            Assert.AreEqual(4, SimSpeed.X4.Multiplier());
        }
    }
}
