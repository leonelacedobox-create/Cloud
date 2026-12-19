using System;
using System.Collections.Generic;
using NUnit.Framework;
using Retaguardia.Core;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;

namespace Retaguardia.Tests
{
    public sealed class SystemSchedulerTests
    {
        private static SimulationContext CreateContext(SystemScheduler scheduler)
        {
            GameConfig config = new GameConfig().Freeze();
            var calendar = new CampaignCalendar(10, 60, config.CampaignStart, 6, 19);
            return new SimulationContext(config, new MilitaryLog(64, 0), calendar, new ManualClock(), scheduler);
        }

        private static TickContext Tick(long index)
        {
            return new TickContext(index, 0.1, index * 0.1, default, DayPhase.Day);
        }

        [Test]
        public void ExecutionOrderIsPhaseThenOrderThenIdRegardlessOfRegistration()
        {
            var journal = new List<string>();
            var scheduler = new SystemScheduler();
            scheduler.Register(new OrderProbeSystem("z.report", SimulationPhase.Reporting, 0, journal));
            scheduler.Register(new OrderProbeSystem("b.prod", SimulationPhase.Production, 5, journal));
            scheduler.Register(new OrderProbeSystem("a.prod", SimulationPhase.Production, 5, journal));
            scheduler.Register(new OrderProbeSystem("c.prod", SimulationPhase.Production, -1, journal));
            scheduler.Register(new OrderProbeSystem("env", SimulationPhase.Environment, 100, journal));

            scheduler.InitializeAll(CreateContext(scheduler));
            journal.Clear();
            scheduler.TickAll(Tick(1));

            CollectionAssert.AreEqual(new[]
            {
                "tick:env:1", "tick:c.prod:1", "tick:a.prod:1", "tick:b.prod:1", "tick:z.report:1",
            }, journal);
        }

        [Test]
        public void ShutdownRunsInReverseOrderOnce()
        {
            var journal = new List<string>();
            var scheduler = new SystemScheduler();
            scheduler.Register(new OrderProbeSystem("a", SimulationPhase.Environment, 0, journal));
            scheduler.Register(new OrderProbeSystem("b", SimulationPhase.Logistics, 0, journal));
            scheduler.InitializeAll(CreateContext(scheduler));
            journal.Clear();

            scheduler.ShutdownAll();
            scheduler.ShutdownAll();
            CollectionAssert.AreEqual(new[] { "shutdown:b", "shutdown:a" }, journal);
            Assert.Throws<InvalidOperationException>(() => scheduler.TickAll(Tick(1)));
        }

        [Test]
        public void DuplicateIdsAndLateRegistrationAreRejected()
        {
            var journal = new List<string>();
            var scheduler = new SystemScheduler();
            scheduler.Register(new OrderProbeSystem("dup", SimulationPhase.Environment, 0, journal));
            Assert.Throws<InvalidOperationException>(() =>
                scheduler.Register(new OrderProbeSystem("dup", SimulationPhase.Production, 0, journal)));
            Assert.Throws<ArgumentException>(() =>
                scheduler.Register(new OrderProbeSystem("bad", (SimulationPhase)123, 0, journal)));

            scheduler.InitializeAll(CreateContext(scheduler));
            Assert.Throws<InvalidOperationException>(() =>
                scheduler.Register(new OrderProbeSystem("late", SimulationPhase.Environment, 0, journal)));
        }

        [Test]
        public void SystemExceptionIsWrappedWithIdentity()
        {
            var scheduler = new SystemScheduler();
            scheduler.Register(new FaultingSystem(failAtTick: 2));
            scheduler.InitializeAll(CreateContext(scheduler));
            scheduler.TickAll(Tick(1));

            SimulationFaultException fault = Assert.Throws<SimulationFaultException>(() => scheduler.TickAll(Tick(2)));
            Assert.AreEqual("test.faulting", fault.SourceId);
            Assert.AreEqual("SONDA DEFECTUOSA", fault.SourceName);
            Assert.AreEqual(2, fault.Tick);
            Assert.IsInstanceOf<InvalidOperationException>(fault.InnerException);
        }

        [Test]
        public void LookupByTypeAndId()
        {
            var journal = new List<string>();
            var scheduler = new SystemScheduler();
            var probe = new NoiseProbeSystem();
            scheduler.Register(probe);
            scheduler.Register(new OrderProbeSystem("x", SimulationPhase.Environment, 0, journal));

            Assert.AreSame(probe, scheduler.Get<NoiseProbeSystem>());
            Assert.AreSame(probe, scheduler.GetById("test.noise"));
            Assert.IsTrue(scheduler.Contains("x"));
            Assert.IsFalse(scheduler.TryGet(out FaultingSystem missing));
            Assert.IsNull(missing);
            Assert.Throws<KeyNotFoundException>(() => scheduler.Get<FaultingSystem>());
            Assert.Throws<KeyNotFoundException>(() => scheduler.GetById("nope"));
        }

        [Test]
        public void ProfilingRecordsSamples()
        {
            var scheduler = new SystemScheduler { ProfilingEnabled = true };
            scheduler.Register(new NoiseProbeSystem());
            scheduler.InitializeAll(CreateContext(scheduler));
            for (int i = 1; i <= 20; i++)
            {
                scheduler.TickAll(Tick(i));
            }

            Assert.IsTrue(scheduler.TryGetTiming("test.noise", out SystemTiming timing));
            Assert.AreEqual(20, timing.Samples);
            Assert.GreaterOrEqual(timing.MaxMs, timing.LastMs);
            Assert.GreaterOrEqual(scheduler.TotalAverageMs, 0.0);
        }

        [Test]
        public void ContextRequiresFrozenConfigAndReusesRandomStreams()
        {
            var scheduler = new SystemScheduler();
            var calendar = new CampaignCalendar(10, 60, default, 6, 19);
            Assert.Throws<ArgumentException>(() =>
                new SimulationContext(new GameConfig(), new MilitaryLog(64, 0), calendar, new ManualClock(), scheduler));

            SimulationContext context = CreateContext(scheduler);
            Assert.AreSame(context.GetRandomStream("a"), context.GetRandomStream("a"));
            context.GetRandomStream("c");
            context.GetRandomStream("b");
            CollectionAssert.AreEqual(new[] { "a", "b", "c" }, new List<string>(context.RandomStreams.Keys));
        }
    }
}
