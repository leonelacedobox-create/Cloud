using System;
using NUnit.Framework;
using Retaguardia.Core.Timing;

namespace Retaguardia.Tests
{
    public sealed class CampaignCalendarTests
    {
        private static CampaignCalendar Default()
        {
            return new CampaignCalendar(10, 60, CampaignTime.FromComponents(0, 6, 0), 6, 19);
        }

        [Test]
        public void TickZeroIsCampaignStart()
        {
            Assert.AreEqual("D+0 06:00", Default().TimeAtTick(0).ToString());
        }

        [Test]
        public void TenTicksAreOneCampaignMinuteAtDefaultScale()
        {
            CampaignCalendar calendar = Default();
            Assert.AreEqual("D+0 06:01", calendar.TimeAtTick(10).ToString());
            Assert.AreEqual("D+0 07:00", calendar.TimeAtTick(600).ToString());
            Assert.AreEqual("D+1 06:00", calendar.TimeAtTick(14400).ToString());
            Assert.AreEqual(6.0, calendar.CampaignSecondsPerTick, 1e-12);
        }

        [Test]
        public void NonIntegralScaleNeverDriftsBackwards()
        {
            var calendar = new CampaignCalendar(7, 60, CampaignTime.FromComponents(0, 0, 0), 6, 19);
            long previous = -1;
            for (long tick = 0; tick < 10000; tick++)
            {
                long seconds = calendar.TimeAtTick(tick).TotalSeconds;
                Assert.GreaterOrEqual(seconds, previous);
                previous = seconds;
            }

            Assert.AreEqual(60, calendar.TimeAtTick(7).TotalSeconds);
        }

        [TestCase(5, 59, DayPhase.Night)]
        [TestCase(6, 0, DayPhase.Dawn)]
        [TestCase(6, 59, DayPhase.Dawn)]
        [TestCase(7, 0, DayPhase.Day)]
        [TestCase(18, 59, DayPhase.Day)]
        [TestCase(19, 0, DayPhase.Dusk)]
        [TestCase(20, 0, DayPhase.Night)]
        [TestCase(23, 59, DayPhase.Night)]
        [TestCase(0, 0, DayPhase.Night)]
        public void PhaseBoundaries(int hour, int minute, DayPhase expected)
        {
            Assert.AreEqual(expected, Default().PhaseAt(CampaignTime.FromComponents(3, hour, minute)));
        }

        [Test]
        public void FirstTickAtOrAfterIsInverseOfTimeAtTick()
        {
            CampaignCalendar calendar = Default();
            CampaignTime dusk = CampaignTime.FromComponents(0, 19, 0);
            long tick = calendar.FirstTickAtOrAfter(dusk);
            Assert.AreEqual(dusk, calendar.TimeAtTick(tick));
            Assert.IsTrue(calendar.TimeAtTick(tick - 1) < dusk);
            Assert.AreEqual(0, calendar.FirstTickAtOrAfter(CampaignTime.FromComponents(0, 0, 0)));
        }

        [Test]
        public void TicksForCampaignSecondsRoundsUp()
        {
            CampaignCalendar calendar = Default();
            Assert.AreEqual(600, calendar.TicksForCampaignSeconds(3600));
            Assert.AreEqual(1, calendar.TicksForCampaignSeconds(1));
            Assert.AreEqual(0, calendar.TicksForCampaignSeconds(0));
        }

        [Test]
        public void ScaleDescription()
        {
            Assert.AreEqual("1 S = 1 MIN DE CAMPAÑA", Default().DescribeScale());
            Assert.AreEqual("1 S = 1 H DE CAMPAÑA",
                new CampaignCalendar(10, 3600, default, 6, 19).DescribeScale());
            Assert.AreEqual("1 S = 45 S DE CAMPAÑA",
                new CampaignCalendar(10, 45, default, 6, 19).DescribeScale());
        }

        [Test]
        public void InvalidDawnDuskRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new CampaignCalendar(10, 60, default, 6, 7));
            Assert.Throws<ArgumentOutOfRangeException>(() => new CampaignCalendar(10, 60, default, 6, 23));
        }

        [Test]
        public void CampaignTimeComponentsAndFormats()
        {
            CampaignTime time = CampaignTime.FromComponents(12, 23, 5, 9);
            Assert.AreEqual(12, time.Day);
            Assert.AreEqual(23, time.Hour);
            Assert.AreEqual(5, time.Minute);
            Assert.AreEqual(9, time.Second);
            Assert.AreEqual("D+12 23:05", time.ToString());
            Assert.AreEqual("D+12/2305", time.ToCompactString());
            Assert.IsTrue(time > CampaignTime.FromComponents(12, 23, 5));
            Assert.Throws<ArgumentOutOfRangeException>(() => new CampaignTime(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => CampaignTime.FromComponents(0, 24, 0));
        }
    }
}
