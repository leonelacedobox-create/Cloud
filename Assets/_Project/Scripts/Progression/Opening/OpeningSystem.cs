using System.Globalization;
using System.Text;
using Retaguardia.Core.Events;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy.Personnel;
using Retaguardia.Progression.Unlocks;

namespace Retaguardia.Progression.Opening
{
    /// <summary>
    /// PLAN DE APERTURA (0.0.86, Reporting, orden 0: tras el barrido de autorizaciones del mismo ciclo). Cada minuto de
    /// campaña:
    /// <list type="bullet">
    /// <item>Hitos de apertura: anota el minuto del primer cumplimiento de cada uno.</item>
    /// <item>Con el enlace concedido en campaña: pone en vigor la primera fase y su apoyo.</item>
    /// <item>Avisa con antelación de la fase siguiente y la pone en vigor a su minuto, si cumple su requisito; si no lo
    /// cumple, comunica una vez la espera. Una fase posterior ya vencida y sin requisito pendiente se adelanta a la que espera.</item>
    /// </list>
    /// </summary>
    public sealed class OpeningSystem : SimulationSystemBase, IRestoreFinalizer
    {
        public const string SystemId = "prog.opening";

        private OpeningState _state;
        private UnlockState _unlocks;

        public override string Id => SystemId;

        public override string DisplayName => "ALTO MANDO: PLAN DE APERTURA";

        public override SimulationPhase Phase => SimulationPhase.Reporting;

        public override int Order => 0;

        protected override string Callsign => OpeningState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<OpeningState>();
            Context.Services.TryGet(out _unlocks);
            if (_state.Configured) Context.Events.Subscribe<UnlockGranted>(OnUnlock);
        }

        public override void Shutdown()
        {
            if (_state != null && _state.Configured) Context.Events.Unsubscribe<UnlockGranted>(OnUnlock);
            base.Shutdown();
        }

        public void OnRestoreCompleted(RestoreContext context)
        {
            if (_state != null && _state.Configured) _state.Apply();
        }

        /// <summary>Solo la concesión en campaña (con parte) llega por aquí; la concesión directa no publica el evento.</summary>
        private void OnUnlock(UnlockGranted e)
        {
            if (_state.Linked || e.UnlockId != _state.Plan.Plan.Link) return;
            _state.LinkedAt = Context.Clock.CurrentTime.TotalSeconds / 60;
            _state.Touch();
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!_state.Configured) return;
            long now = tick.CampaignTime.TotalSeconds / 60;
            if (now == _state.Now) return;
            _state.Now = now;
            Milestones(now);
            if (!_state.Linked || _state.Concluded) return;
            if (_state.Stage < 0)
            {
                Enter(0, now);
                return;
            }

            int due = -1;
            var stages = _state.Plan.Stages;
            for (int k = _state.Stage + 1; k < stages.Count; k++)
            {
                if (now >= _state.DueAt(stages[k]) && _state.ConditionsMet(stages[k], Context)) due = k;
            }

            if (due > _state.Stage)
            {
                Enter(due, now);
                return;
            }

            OpeningDefinition next = _state.Next;
            if (next == null) return;
            long at = _state.DueAt(next);
            int notice = _state.Plan.Plan.Notice;
            if (_state.Noticed < _state.Stage + 1 && notice > 0 && now < at && now >= at - notice && _state.ConditionsMet(next, Context))
            {
                _state.Noticed = _state.Stage + 1;
                Say(now, Precedence.Routine, "AVISO DEL PLAN DE APERTURA: " + next.Name + " A LAS " + RearPersonnelState.When(at) + " (EN " + (at - now).ToString(CultureInfo.InvariantCulture)
                    + " MIN). " + (next.Effects.Count > 0 ? "EL APOYO QUEDA EN " + next.Legend : "LA RESERVA SE RETIRA DEL PERÍMETRO") + ".");
            }

            if (_state.Waiting < _state.Stage + 1 && now >= at && next.Conditions.Count > 0)
            {
                _state.Waiting = _state.Stage + 1;
                _state.Touch();
                Say(now, Precedence.Routine, next.Name + " EN ESPERA: EL ALTO MANDO LO CONDICIONA A " + next.Requirement + " ("
                    + (_state.ConditionProgress(next, Context) * 100).ToString("0", CultureInfo.InvariantCulture) + " %). LA FASE " + _state.Current.Name + " SIGUE EN VIGOR.");
            }
        }

        private void Milestones(long now)
        {
            if (_unlocks == null) return;
            var list = _state.Plan.Milestones;
            for (int i = 0; i < list.Count; i++)
            {
                if (_state.ReachedAt(i) >= 0 || list[i].Goal == null) continue;
                if (_unlocks.Progress(list[i].Goal, Context) >= 1) _state.Reach(i, now);
            }
        }

        private void Enter(int stage, long now)
        {
            _state.Enter(stage, now);
            OpeningDefinition d = _state.Current;
            var text = new StringBuilder();
            if (stage == 0) text.Append(_state.Plan.Plan.Name).Append(" EN VIGOR DESDE EL ENLACE CON LOS SECTORES. ");
            text.Append(d.Name).Append(": ").Append(d.Message);
            if (d.Effects.Count > 0) text.Append(". APOYO DE LA RESERVA: ").Append(d.Legend);
            OpeningDefinition next = _state.Next;
            if (next != null)
            {
                text.Append(". SIGUIENTE FASE, ").Append(next.Name).Append(", DESDE ").Append(RearPersonnelState.When(_state.DueAt(next)));
                if (next.Conditions.Count > 0) text.Append(" CON ").Append(next.Requirement);
            }

            text.Append('.');
            Say(now, _state.Concluded ? Precedence.Priority : stage == 0 ? Precedence.Priority : Precedence.Routine, text.ToString());
            Context.Counters.Increment(OpeningCounters.Stages);
        }

        private void Say(long now, Precedence precedence, string text)
        {
            _state.Say(now, text);
            Report(LogChannel.Command, precedence, text);
        }
    }

    /// <summary>Contadores de campaña del plan de apertura.</summary>
    public static class OpeningCounters
    {
        /// <summary>Fases del plan de apertura que han entrado en vigor.</summary>
        public const string Stages = "opn.stages";
    }
}
