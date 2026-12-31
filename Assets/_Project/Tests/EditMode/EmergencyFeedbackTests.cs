using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Combat.Alerts;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Definitions;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;

namespace Retaguardia.Tests
{
    /// <summary>0.0.82: respuesta de emergencia de la consola (sacudida de la radio, filo, pulso de los sectores rojos).</summary>
    public sealed class EmergencyFeedbackTests
    {
        private const string Pn = "sec.north_bridge";
        private const double Frame = 1.0 / 60;

        private GameManager _game;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _game.Step(1);
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private int _posted;

        /// <summary>Parte de prueba con texto propio (los repetidos se consolidan y no traen secuencia nueva).</summary>
        private void Post(Precedence p, LogChannel channel = LogChannel.Combat) => _game.Log.Post(channel, p, "PRUEBA", "PARTE DE PRUEBA " + p + " NÚMERO " + ++_posted);

        private static void Run(EmergencyFeedback f, double seconds, Action<EmergencyFeedback> each = null)
        {
            for (double t = 0; t < seconds - 1e-9; t += Frame)
            {
                f.Step(Frame);
                each?.Invoke(f);
            }
        }

        [Test]
        public void TheFirstReadingTakesTheReferenceWithoutShakingForTheBacklog()
        {
            Post(Precedence.Flash);
            Post(Precedence.Immediate);
            var f = new EmergencyFeedback();
            f.Observe(_game, LogChannelMask.All);
            f.Step(Frame);
            Assert.AreEqual(0, f.Jolts, "Lo que ya estaba en la radio al abrir la consola no sacude.");
            Assert.IsFalse(f.Shaking);
            Assert.AreEqual(0f, f.Edge);
            f.Observe(_game, LogChannelMask.All);
            Assert.AreEqual(0, f.Jolts, "Sin tráfico nuevo, nada.");
        }

        [Test]
        public void AnImmediateReportShakesTheRadioBrieflyWithinItsAmplitudeAndSettlesExactly()
        {
            var f = new EmergencyFeedback();
            f.Observe(_game, LogChannelMask.All);
            Post(Precedence.Immediate);
            f.Observe(_game, LogChannelMask.All);
            Assert.AreEqual(1, f.Jolts);
            Assert.AreEqual(JoltCause.Report, f.LastCause);
            Assert.AreEqual(Precedence.Immediate, f.LastPrecedence);
            Assert.AreEqual(Precedence.Immediate, f.EdgePrecedence);
            float peak = 0, peakY = 0;
            int signChanges = 0;
            float last = 0;
            double shaking = 0;
            Run(f, EmergencyFeedback.EdgeSeconds + 0.3, e =>
            {
                peak = Math.Max(peak, Math.Abs(e.ShakeX));
                peakY = Math.Max(peakY, Math.Abs(e.ShakeY));
                if (e.Shaking) shaking += Frame;
                if (last != 0 && e.ShakeX != 0 && Math.Sign(last) != Math.Sign(e.ShakeX)) signChanges++;
                if (e.ShakeX != 0) last = e.ShakeX;
            });
            Assert.Greater(peak, 0.5f, "Se nota.");
            Assert.LessOrEqual(peak, EmergencyFeedback.ImmediateAmplitude, "Sutil: dentro de la amplitud de O.");
            Assert.LessOrEqual(peakY, EmergencyFeedback.ImmediateAmplitude * EmergencyFeedback.VerticalShare + 1e-6f);
            Assert.GreaterOrEqual(signChanges, 2, "Oscila, no se desplaza sin más.");
            Assert.AreEqual(EmergencyFeedback.JoltSeconds, shaking, 2 * Frame, "Dura lo que manda.");
            Assert.IsFalse(f.Shaking);
            Assert.AreEqual(0f, f.ShakeX, "Al acabar vuelve exactamente a su sitio.");
            Assert.AreEqual(0f, f.ShakeY);
            Assert.AreEqual(0f, f.Edge, "El filo se apaga en algo más de un segundo.");
        }

        [Test]
        public void RoutineAndPriorityTrafficAndMutedNetsNeverShake()
        {
            var f = new EmergencyFeedback();
            f.Observe(_game, LogChannelMask.All);
            Post(Precedence.Routine);
            Post(Precedence.Priority);
            f.Observe(_game, LogChannelMask.All);
            Assert.AreEqual(0, f.Jolts);
            Assert.AreEqual(0f, f.Edge);
            Post(Precedence.Flash, LogChannel.Industry);
            f.Observe(_game, LogChannel.Combat.ToMask());
            Assert.AreEqual(0, f.Jolts, "Un parte Z de una red que no se escucha no sacude.");
            Post(Precedence.Flash, LogChannel.Combat);
            f.Observe(_game, LogChannel.Combat.ToMask());
            Assert.AreEqual(1, f.Jolts);
            Assert.AreEqual(1, f.FlashJolts);
        }

        [Test]
        public void AfterAJoltTheSameOrLowerPrecedenceWaitsOnlyALouderOneShakesAgain()
        {
            var f = new EmergencyFeedback();
            f.Observe(_game, LogChannelMask.All);
            Post(Precedence.Immediate);
            f.Observe(_game, LogChannelMask.All);
            Run(f, 2);
            Post(Precedence.Immediate);
            f.Observe(_game, LogChannelMask.All);
            Assert.AreEqual(1, f.Jolts, "Otra O dentro de la espera no sacude.");
            Assert.AreEqual(1, f.Held);
            Assert.AreEqual(1f, f.Edge, "Pero aviva el filo.");
            Post(Precedence.Flash);
            f.Observe(_game, LogChannelMask.All);
            Assert.AreEqual(2, f.Jolts, "Una Z sí, aunque esté en la espera de una O.");
            Run(f, 3);
            Post(Precedence.Flash);
            f.Observe(_game, LogChannelMask.All);
            Assert.AreEqual(2, f.Jolts, "Otra Z dentro de su espera, no.");
            Assert.AreEqual(2, f.Held);
            Run(f, EmergencyFeedback.CooldownSeconds);
            Post(Precedence.Immediate);
            f.Observe(_game, LogChannelMask.All);
            Assert.AreEqual(3, f.Jolts, "Cumplida la espera, vuelve a sacudir.");

            float peak = 0;
            Post(Precedence.Flash);
            Run(f, EmergencyFeedback.CooldownSeconds + 0.1);
            f.Observe(_game, LogChannelMask.All);
            Run(f, 1, e => peak = Math.Max(peak, Math.Abs(e.ShakeX)));
            Assert.Greater(peak, EmergencyFeedback.ImmediateAmplitude, "La Z sacude más que la O.");
            Assert.LessOrEqual(peak, EmergencyFeedback.FlashAmplitude, "Y nunca más que su techo.");
        }

        [Test]
        public void WithTheShakeSwitchedOffOnlyTheEdgeLights()
        {
            var f = new EmergencyFeedback { ShakeEnabled = false };
            f.Observe(_game, LogChannelMask.All);
            Post(Precedence.Flash);
            f.Observe(_game, LogChannelMask.All);
            Assert.AreEqual(0, f.Jolts);
            Assert.AreEqual(1, f.Muted);
            Assert.AreEqual(1f, f.Edge);
            Assert.AreEqual(Precedence.Flash, f.EdgePrecedence);
            float moved = 0;
            Run(f, 1, e => moved = Math.Max(moved, Math.Abs(e.ShakeX) + Math.Abs(e.ShakeY)));
            Assert.AreEqual(0f, moved);
        }

        [Test]
        public void ACatchUpJumpOrAnotherCampaignRetakesTheReferenceWithoutShaking()
        {
            var f = new EmergencyFeedback();
            f.Observe(_game, LogChannelMask.All);
            _game.Step(EmergencyFeedback.CatchUpTicks + _tps);
            Post(Precedence.Flash);
            f.Observe(_game, LogChannelMask.All);
            Assert.AreEqual(0, f.Jolts, "Una puesta al día (ausencia, carga) no sacude por lo pasado.");
            Assert.AreEqual(1, f.CatchUps);
            Post(Precedence.Flash);
            f.Observe(_game, LogChannelMask.All);
            Assert.AreEqual(1, f.Jolts, "Tras la referencia, lo nuevo sí.");

            using (GameManager other = GameComposition.CreateGame(TestGames.Config()))
            {
                other.Start();
                other.Step(1);
                other.Log.Post(LogChannel.Combat, Precedence.Flash, "PRUEBA", "PARTE ANTERIOR");
                f.Observe(other, LogChannelMask.All);
                Assert.AreEqual(1, f.Jolts, "Otra campaña (repliegue) empieza con referencia nueva.");
            }
        }

        [Test]
        public void ThePulseBreathesSlowlyBetweenItsBoundsWellUnderThreeFlashesASecond()
        {
            var f = new EmergencyFeedback();
            float min = float.MaxValue, max = float.MinValue;
            int rises = 0;
            bool above = false;
            Run(f, 10, e =>
            {
                min = Math.Min(min, e.Pulse);
                max = Math.Max(max, e.Pulse);
                bool now = e.Pulse > (EmergencyFeedback.PulseLow + EmergencyFeedback.PulseHigh) / 2;
                if (now && !above) rises++;
                above = now;
            });
            Assert.AreEqual(EmergencyFeedback.PulseLow, min, 0.01f, "Nunca se apaga del todo.");
            Assert.AreEqual(EmergencyFeedback.PulseHigh, max, 0.01f);
            Assert.AreEqual(5, rises, 1, "Un latido cada dos segundos: 0,5 Hz.");
            Assert.Less(rises / 10.0, 3, "Muy lejos del umbral de tres destellos por segundo.");
            Assert.AreEqual(EmergencyFeedback.SteadyLevel, f.Level(SectorCue.Steady));
            Assert.AreEqual(0f, f.Level(SectorCue.None));
            Assert.AreEqual(f.Pulse, f.Level(SectorCue.Pulsing));
            f.Step(double.NaN);
            f.Step(-3);
            f.Step(1e9);
            Assert.That(f.Pulse, Is.InRange(EmergencyFeedback.PulseLow, EmergencyFeedback.PulseHigh), "Pasos imposibles no rompen el pulso.");
        }

        [Test]
        public void ARedSectorPulsesWhileItsAlertIsUnacknowledgedAndHoldsSteadyAfterTheAcknowledgement()
        {
            FrontAlertState alerts = _game.Context.Services.Get<FrontAlertState>();
            SectorIntegrityState integrity = _game.Context.Services.Get<SectorIntegrityState>();
            PerimeterState perimeter = _game.Context.Services.Get<PerimeterState>();
            OutpostState outposts = _game.Context.Services.Get<OutpostState>();
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            _game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, 0) });
            unlocks.GrantSilently(RouteNetworkState.Unlock);
            unlocks.GrantSilently(PerimeterState.Unlock);
            for (int i = 0; i < 5 && !(integrity.Active && outposts.Initialized && outposts.CombatSeeded && alerts.Active); i++) _game.Step(_tps);
            Assert.IsTrue(alerts.Active);

            var f = new EmergencyFeedback();
            var map = new LogisticsMapModel();
            f.Observe(_game, LogChannelMask.All);
            Assert.AreEqual(0, f.RedCount);
            Assert.AreEqual(SectorCue.None, f.CueOf(Pn));
            int revision = f.Revision;

            FrontSector pn = perimeter.Find(Pn);
            foreach (Squad q in pn.Squads.ToArray())
            {
                var cmd = new WithdrawSquadCommand(q.Id);
                _game.Enqueue(cmd);
                _game.Step(1);
                Assert.AreEqual(GarrisonResult.Done, cmd.Result);
            }

            FrontAlert alert = null;
            for (int i = 0; i < 5 && alert == null; i++)
            {
                _game.Step(_tps);
                f.Observe(_game, LogChannelMask.All);
                alert = alerts.Of(pn, AlertKind.Integrity);
            }

            Assert.IsNotNull(alert, "Sin nadie en posición, alerta de sector en rojo.");
            Assert.AreEqual(SectorStatus.Red, integrity.Of(pn).Status);
            Assert.AreEqual(1, f.RedCount);
            Assert.AreEqual(1, f.PulsingCount);
            Assert.AreEqual(SectorCue.Pulsing, f.CueOf(Pn));
            Assert.Greater(f.Revision, revision);
            Assert.GreaterOrEqual(f.Jolts, 1, "La alerta O del sector en rojo sacude la radio.");
            Assert.IsTrue(f.Animating);
            f.Step(0.5);
            Assert.AreEqual(f.Pulse, f.LevelOf(Pn));
            Assert.AreEqual(0f, f.LevelOf("sec.inexistente"));

            map.Refresh(_game);
            MapNodeMark node = map.Nodes.FirstOrDefault(n => n.SectorId == Pn);
            Assert.IsNotNull(node, "El puesto del sector en el plano lleva su sector para el destaque.");
            Assert.IsTrue(map.Nodes.Where(n => n.Kind != RouteNodeKind.Outpost).All(n => n.SectorId.Length == 0));

            var ack = new AcknowledgeAlertCommand(alert.Number);
            _game.Enqueue(ack);
            _game.Step(1);
            Assert.AreEqual(AlertAckResult.Done, ack.Result);
            f.Observe(_game, LogChannelMask.All);
            Assert.AreEqual(SectorCue.Steady, f.CueOf(Pn), "Acusada, el sector queda en rojo fijo: no insiste.");
            Assert.AreEqual(0, f.PulsingCount);
            Assert.AreEqual(EmergencyFeedback.SteadyLevel, f.LevelOf(Pn));

            f.BlinkEnabled = false;
            var g = new EmergencyFeedback { BlinkEnabled = false };
            g.Observe(_game, LogChannelMask.All);
            Assert.AreEqual(SectorCue.Steady, g.CueOf(Pn), "Sin parpadeo de alertas, fijo desde el principio.");
        }

        [Test]
        public void ReadingAndSteppingEveryFrameReservesNoMemory()
        {
            var f = new EmergencyFeedback();
            f.Observe(_game, LogChannelMask.All);
            for (int i = 0; i < 200; i++)
            {
                f.Observe(_game, LogChannelMask.All);
                f.Step(Frame);
            }

            Post(Precedence.Flash);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 20000; i++)
            {
                f.Observe(_game, LogChannelMask.All);
                f.Step(Frame);
            }

            Assert.Less(GC.GetAllocatedBytesForCurrentThread() - before, 64, "Cero reservas por cuadro.");
            Assert.AreEqual(1, f.Jolts);
            Assert.AreEqual(20200 + 1, f.Observations);
        }
    }
}
