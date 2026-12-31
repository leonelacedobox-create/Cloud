using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;

namespace Retaguardia.Progression.Prestige
{
    /// <summary>
    /// ALTO MANDO: valoración de la campaña y repliegue estratégico (0.0.60, Environment, orden 70: tras la
    /// Sección Técnica, que ya ha contado sus expedientes cerrados en el minuto). Cada minuto de campaña:
    /// <list type="bullet">
    /// <item>Al arrancar da parte de apertura de la campaña con la hoja de servicios y los expedientes de
    /// doctrina recibidos.</item>
    /// <item>Pone en vigor la bonificación de los expedientes en archivo cuando cambia su número.</item>
    /// <item>Retira la solicitud de repliegue que llega al final de su plazo sin confirmar.</item>
    /// <item>A cada hora en punto, la primera vez que la campaña cumple jornadas y valoración mínimas, da parte
    /// de que el Alto Mando autoriza el repliegue.</item>
    /// <item>A la hora del parte da la valoración diaria con su variación y sus méritos principales.</item>
    /// </list>
    /// </summary>
    public sealed class PrestigeSystem : SimulationSystemBase, IRestoreFinalizer
    {
        public const string SystemId = "prog.prestige";

        private readonly List<string> _dividends = new List<string>();
        private PrestigeState _state;

        public override string Id => SystemId;

        public override string DisplayName => "ALTO MANDO: VALORACIÓN Y REPLIEGUE";

        public override SimulationPhase Phase => SimulationPhase.Environment;

        public override int Order => 70;

        protected override string Callsign => PrestigeState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<PrestigeState>();
        }

        public void OnRestoreCompleted(RestoreContext context)
        {
            if (_state != null && _state.Configured) _state.RestoreBonus();
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!_state.Configured) return;
            long now = tick.CampaignTime.TotalSeconds / 60;
            if (now == _state.Now) return;
            _state.Now = now;
            if (!_state.Started)
            {
                Start(now);
                return;
            }

            if (_state.Refresh()) Bonus(now);
            if (_state.Requested && !_state.RequestValid(now))
            {
                _state.Withdraw(true);
                Say(now, Precedence.Priority, "SOLICITUD DE REPLIEGUE ESTRATÉGICO CADUCADA SIN CONFIRMAR. LA CAMPAÑA CONTINÚA");
            }

            if (now % 60 == 0)
            {
                if (!_state.Announced && _state.Authorized) Authorize(now);
                if (_state.Track(now)) Culminate(now);
            }

            if (now % 1440 == _state.Regroup.ReportMinute) Daily(now);
        }

        private void Start(long now)
        {
            _state.Started = true;
            _state.Refresh(true);
            _state.LastReported = _state.Valuation;
            var text = new StringBuilder("CAMPAÑA ").Append(_state.Campaign).Append(" ABIERTA. ");
            if (_state.Regroups == 0)
            {
                text.Append("EL ALTO MANDO AUTORIZARÁ EL REPLIEGUE ESTRATÉGICO DESDE LA JORNADA ").Append(_state.Regroup.MinDays)
                    .Append(" CON UNA VALORACIÓN DE AL MENOS ").Append(_state.Regroup.MinDossiers).Append(" EXPEDIENTE")
                    .Append(_state.Regroup.MinDossiers == 1 ? string.Empty : "S").Append(" DE DOCTRINA");
            }
            else
            {
                text.Append("HOJA DE SERVICIOS: ").Append(_state.Regroups).Append(_state.Regroups == 1 ? " REPLIEGUE, " : " REPLIEGUES, ")
                    .Append(_state.TotalEarned).Append(" EXPEDIENTES GANADOS EN ").Append(_state.TotalDays).Append(" JORNADAS. RECIBIDOS ")
                    .Append(PrestigeState.Number(_state.Inherited)).Append(" EXPEDIENTES DE DOCTRINA");
            }

            if (_state.Counted > 0) text.Append(". EN VIGOR POR ").Append(_state.Counted).Append(" EXPEDIENTES EN ARCHIVO: ").Append(Measures(_state.Counted));
            Say(now, Precedence.Priority, text.ToString());
        }

        private void Bonus(long now)
        {
            int n = _state.Counted;
            Say(now, Precedence.Routine, n > 0
                ? "ARCHIVO DE DOCTRINA: " + n + " EXPEDIENTES EN VIGOR. " + Measures(n)
                : "ARCHIVO DE DOCTRINA VACÍO: SIN BONIFICACIÓN EN VIGOR");
        }

        private void Authorize(long now)
        {
            _state.Announced = true;
            Say(now, Precedence.Priority, "EL ALTO MANDO AUTORIZA EL REPLIEGUE ESTRATÉGICO. VALORACIÓN DE LA CAMPAÑA "
                + _state.Campaign + ": " + _state.Earned + " EXPEDIENTES DE DOCTRINA (" + Principal(3) + "). EL MANDO PUEDE SOLICITARLO EN ARCHIVO"
                + Afterwards());
        }

        /// <summary>
        /// Punto culminante rebasado (0.0.88): la valoración cae bajo el máximo de la campaña con el repliegue autorizado. Los
        /// méritos no retroceden; lo que resta son los deméritos, y el Alto Mando recomienda replegarse antes de perder más.
        /// </summary>
        private void Culminate(long now)
        {
            var text = new StringBuilder("PUNTO CULMINANTE DE LA CAMPAÑA ").Append(_state.Campaign).Append(" REBASADO: LA VALORACIÓN CAE A ")
                .Append(_state.Earned).Append(" EXPEDIENTES DESDE EL MÁXIMO DE ").Append(_state.PeakEarned).Append(" (")
                .Append(PrestigeState.Clock(_state.PeakAt)).Append(")");
            string demerits = Demerits();
            if (demerits.Length > 0) text.Append(". DEMÉRITOS: ").Append(demerits);
            text.Append(". EL ALTO MANDO RECOMIENDA EL REPLIEGUE ESTRATÉGICO").Append(Afterwards());
            Say(now, Precedence.Priority, text.ToString());
        }

        /// <summary>
        /// Lo que dejaría el repliegue ahora: expedientes en archivo (lo que hay, la valoración y lo que otros servicios
        /// ingresan al abrir la campaña siguiente, como los grados de los hitos del mando) y bonificación en vigor.
        /// </summary>
        private string Afterwards()
        {
            double after = _state.Held + _state.Earned + _state.Dividend(Context.Services.All, _dividends);
            int counted = (int)Math.Min(Math.Floor(after + 1e-9), _state.Regroup.BonusCap);
            if (counted <= 0) return string.Empty;
            return ". TRAS EL REPLIEGUE: " + PrestigeState.Number(after) + " EXPEDIENTES EN ARCHIVO"
                + (_dividends.Count > 0 ? " (" + _state.Earned + " DE LA VALORACIÓN, " + string.Join(", ", _dividends) + ")" : string.Empty)
                + ", EN VIGOR " + Measures(counted);
        }

        private string Demerits()
        {
            var text = new StringBuilder();
            List<MeritScore> ranked = _state.Ranked();
            for (int i = 0; i < ranked.Count; i++)
            {
                if (!ranked[i].Demerit) continue;
                text.Append(text.Length == 0 ? string.Empty : ", ").Append(ranked[i].Name).Append(' ').Append(PrestigeState.Number(ranked[i].Score));
            }

            return text.ToString();
        }

        private void Daily(long now)
        {
            double v = _state.Valuation;
            double delta = v - _state.LastReported;
            _state.LastReported = v;
            var text = new StringBuilder("VALORACIÓN DEL ALTO MANDO ").Append(PrestigeState.Clock(now)).Append(": ")
                .Append(_state.Earned).Append(" EXPEDIENTES DE DOCTRINA (").Append(delta >= 0 ? "+" : string.Empty)
                .Append(PrestigeState.Number(delta)).Append(" EN 24 H). ").Append(Principal(3));
            if (!_state.Authorized)
            {
                string detail;
                _state.CanRequest(out detail);
                text.Append(". REPLIEGUE NO AUTORIZADO: ").Append(detail);
            }
            else
            {
                text.Append(". REPLIEGUE AUTORIZADO");
            }

            if (_state.PeakEarned > _state.Earned) text.Append(". MÁXIMO DE LA CAMPAÑA: ").Append(_state.PeakEarned).Append(" (").Append(PrestigeState.Clock(_state.PeakAt)).Append(')');
            if (_state.Culminated) text.Append(". PUNTO CULMINANTE REBASADO: REPLIEGUE RECOMENDADO");
            Say(now, Precedence.Routine, text.ToString());
        }

        private string Principal(int max)
        {
            List<MeritScore> ranked = _state.Ranked();
            if (ranked.Count == 0) return "SIN MÉRITOS ANOTADOS";
            var text = new StringBuilder();
            for (int i = 0; i < ranked.Count && i < max; i++)
            {
                MeritScore s = ranked[i];
                text.Append(i == 0 ? string.Empty : ", ").Append(s.Name).Append(' ').Append(s.Score >= 0 ? "+" : string.Empty)
                    .Append(PrestigeState.Number(s.Score));
            }

            return text.ToString();
        }

        private string Measures(int n)
        {
            var text = new StringBuilder();
            List<Retaguardia.Core.Modifiers.StatModifier> bonus = _state.BonusFor(n);
            for (int i = 0; i < bonus.Count; i++) text.Append(i == 0 ? string.Empty : " · ").Append(PrestigeCommands.Describe(bonus[i]));
            return text.ToString();
        }

        private void Say(long now, Precedence precedence, string text)
        {
            _state.Note(now, text);
            Report(LogChannel.Command, precedence, text);
        }
    }
}
