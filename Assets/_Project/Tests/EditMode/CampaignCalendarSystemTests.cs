using System.Collections.Generic;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Timing;
using Retaguardia.Simulation.Calendar;

namespace Retaguardia.Tests
{
    public sealed class CampaignCalendarSystemTests
    {
        private const long TicksPerCampaignDay = 14400; // 10 ciclos/s, 1 s = 1 min

        private static GameManager StartDefault()
        {
            GameManager game = GameComposition.CreateGame(TestGames.Config());
            game.Start();
            game.SetSpeed(SimSpeed.Paused);
            return game;
        }

        private static List<LogEntry> OperationsReports(GameManager game)
        {
            var entries = new List<LogEntry>();
            game.Log.Query(LogFilter.ForChannel(LogChannel.Command), entries);
            entries.Reverse();
            return entries.FindAll(e => e.Origin == Callsigns.Operations);
        }

        [Test]
        public void StartsAtDawnOfDayZero()
        {
            GameManager game = StartDefault();
            var calendar = game.Context.GetSystem<CampaignCalendarSystem>();
            Assert.AreEqual(DayPhase.Dawn, calendar.CurrentPhase);
            Assert.AreEqual(0, calendar.CurrentDay);
            Assert.AreEqual(0, calendar.DaysCompleted);
        }

        [Test]
        public void FullDayProducesOrderedTransitionReports()
        {
            GameManager game = StartDefault();
            game.Step(TicksPerCampaignDay);

            List<LogEntry> reports = OperationsReports(game);
            Assert.AreEqual(5, reports.Count);
            StringAssert.StartsWith("CONDICIONES DIURNAS", reports[0].Message);
            Assert.AreEqual("D+0 07:00", reports[0].Time.ToString());
            StringAssert.StartsWith("CREPÚSCULO", reports[1].Message);
            Assert.AreEqual("D+0 19:00", reports[1].Time.ToString());
            StringAssert.StartsWith("NOCHE CERRADA", reports[2].Message);
            Assert.AreEqual(Precedence.Priority, reports[2].Precedence);
            Assert.AreEqual("D+0 20:00", reports[2].Time.ToString());
            Assert.AreEqual("D+1. CIERRE DE JORNADA 0. INICIO DE JORNADA OPERATIVA 1.", reports[3].Message);
            Assert.AreEqual("D+1 00:00", reports[3].Time.ToString());
            Assert.AreEqual("AMANECER. VISIBILIDAD EN RECUPERACIÓN. NOCHES RESISTIDAS: 1.", reports[4].Message);
            Assert.AreEqual("D+1 06:00", reports[4].Time.ToString());

            var calendar = game.Context.GetSystem<CampaignCalendarSystem>();
            Assert.AreEqual(1, calendar.DaysCompleted);
            Assert.AreEqual(1, calendar.NightsEndured);
            Assert.AreEqual(DayPhase.Dawn, calendar.CurrentPhase);
            Assert.AreEqual(TicksPerCampaignDay, calendar.LastTransitionTick);
        }

        [Test]
        public void TracksNightsAcrossSeveralDays()
        {
            GameManager game = StartDefault();
            game.Step(TicksPerCampaignDay * 3 + 600 * 15); // D+3 21:00

            var calendar = game.Context.GetSystem<CampaignCalendarSystem>();
            Assert.AreEqual(3, calendar.CurrentDay);
            Assert.AreEqual(3, calendar.DaysCompleted);
            Assert.AreEqual(3, calendar.NightsEndured);
            Assert.AreEqual(DayPhase.Night, calendar.CurrentPhase);
            Assert.IsTrue(calendar.IsLowVisibility);
            Assert.AreEqual(DayPhase.Night, game.CurrentPhase);
        }

        [Test]
        public void CalendarStateIsPartOfTheStateHash()
        {
            GameManager a = StartDefault();
            GameManager b = StartDefault();
            a.Step(1000);
            b.Step(1000);
            Assert.AreEqual(a.ComputeStateHash(), b.ComputeStateHash());
            b.Step(1);
            Assert.AreNotEqual(a.ComputeStateHash(), b.ComputeStateHash());
        }
    }
}
