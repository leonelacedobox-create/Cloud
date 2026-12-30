using System.Text;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy.Personnel;

namespace Retaguardia.Progression.Contracts
{
    /// <summary>
    /// ENLACE DEL ALTO MANDO (0.0.69, Resolution, orden 10: tras los sistemas de juego del ciclo, para que la subida de
    /// un contador cuente en su mismo minuto). Cada minuto de campaña:
    /// <list type="bullet">
    /// <item>La primera vez en la campaña: entra en servicio con su crédito y anuncia el primer pliego.</item>
    /// <item>Contratos en curso: avance contra el contador o lo entregado; cumplido, incumplido o vencido en el minuto.</item>
    /// <item>Medidas de contratos: se retiran al vencer sus horas.</item>
    /// <item>A la hora del pliego, desde su jornada: retira las ofertas no aceptadas y remite el pliego nuevo.</item>
    /// </list>
    /// Las órdenes están en <see cref="AcceptContractCommand"/>, <see cref="RefuseContractCommand"/>,
    /// <see cref="DeliverContractCommand"/> y <see cref="AbandonContractCommand"/>.
    /// </summary>
    public sealed class ContractSystem : SimulationSystemBase, IRestoreFinalizer
    {
        public const string SystemId = "prog.contracts";

        private ContractState _state;

        public override string Id => SystemId;

        public override string DisplayName => "ENLACE DEL ALTO MANDO: CONTRATOS";

        public override SimulationPhase Phase => SimulationPhase.Resolution;

        public override int Order => 10;

        protected override string Callsign => ContractState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<ContractState>();
        }

        public void OnRestoreCompleted(RestoreContext context)
        {
            if (_state != null && _state.Configured) _state.ApplyAll();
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

            for (int i = _state.Active.Count - 1; i >= 0; i--) Step(_state.Active[i], now);
            ContractMeasure lapsed;
            while ((lapsed = _state.Lapse(now)) != null) Lapsed(lapsed, now);
            int day = (int)(now / 1440);
            if (now % 1440 == _state.Office.PliegoMinute && day >= _state.Office.StartDay && _state.LastPliegoDay != day) Pliego(now);
        }

        private void Start(long now)
        {
            _state.Started = true;
            var text = new StringBuilder("ENLACE DEL ALTO MANDO EN SERVICIO EN BASE CENTRAL. CRÉDITO ANTE EL ALTO MANDO ").Append(_state.Credit).Append("/100");
            if (_state.PastCampaigns > 0)
            {
                text.Append(" HEREDADO DE ").Append(_state.PastCampaigns).Append(_state.PastCampaigns == 1 ? " CAMPAÑA" : " CAMPAÑAS").Append(" (")
                    .Append(_state.PastFulfilled).Append(" CUMPLIDOS, ").Append(_state.PastFailed).Append(" INCUMPLIDOS)");
            }

            text.Append(". ").Append(_state.OfferCount).Append(" OFERTAS POR PLIEGO, ").Append(_state.Slots).Append(" PLAZAS DE CONTRATO. PRIMER PLIEGO ")
                .Append(RearPersonnelState.When(_state.NextPliego(now))).Append('.');
            Say(now, Precedence.Routine, text.ToString());
            _state.Touch();
        }

        private void Step(ContractRun run, long now)
        {
            run.Progress = _state.ProgressOf(run);
            ContractDefinition d = run.Definition;
            if (d.Goal == ContractGoal.Limit)
            {
                if (run.Progress > run.Amount + 1e-9) Close(run, ContractEnd.Failed, now);
                else if (now >= run.Deadline) Close(run, ContractEnd.Fulfilled, now);
                return;
            }

            if (run.Progress >= run.Amount - 1e-9) Close(run, ContractEnd.Fulfilled, now);
            else if (now >= run.Deadline) Close(run, ContractEnd.Failed, now);
        }

        internal void Close(ContractRun run, ContractEnd end, long now)
        {
            Say(now, Precedence.Priority, CloseText(_state, run, end, now));
        }

        /// <summary>Cierra el contrato y devuelve su parte.</summary>
        internal static string CloseText(ContractState s, ContractRun run, ContractEnd end, long now)
        {
            ContractDefinition d = run.Definition;
            ContractClosure c = s.Close(run, end, now);
            var text = new StringBuilder("CONTRATO ").Append(c.Serial).Append(' ').Append(d.Abbr).Append(' ').Append(d.Name);
            switch (end)
            {
                case ContractEnd.Fulfilled:
                    text.Append(" CUMPLIDO: ").Append(ContractState.ProgressText(run)).Append('.');
                    if (c.Received.Length > 0) text.Append(" RECIBIDO EN BASE CENTRAL: ").Append(c.Received).Append('.');
                    if (d.Effects.Count > 0) text.Append(" EN VIGOR ").Append(d.EffectHours).Append(" H: ").Append(d.Legend).Append('.');
                    break;
                case ContractEnd.Failed:
                    text.Append(" INCUMPLIDO: ").Append(ContractState.ProgressText(run)).Append(now >= run.Deadline && d.Goal != ContractGoal.Limit ? " AL VENCER EL PLAZO." : ".");
                    if (d.FailEffects.Count > 0) text.Append(" EN VIGOR ").Append(d.FailHours).Append(" H: ").Append(d.FailLegend).Append('.');
                    break;
                default:
                    text.Append(" RESCINDIDO POR EL MANDO: ").Append(ContractState.ProgressText(run)).Append('.');
                    if (d.FailEffects.Count > 0) text.Append(" EN VIGOR ").Append(d.FailHours).Append(" H: ").Append(d.FailLegend).Append('.');
                    break;
            }

            text.Append(" CRÉDITO ANTE EL ALTO MANDO ").Append(c.CreditBefore).Append(" → ").Append(c.CreditAfter).Append('.');
            return text.ToString();
        }

        private void Lapsed(ContractMeasure m, long now)
        {
            Say(now, Precedence.Routine, (m.Fail ? "FIN DE LA PENALIZACIÓN DEL CONTRATO " : "FIN DE LAS MEDIDAS DEL CONTRATO ") + m.Definition.Abbr + " " + m.Definition.Name
                + ": " + m.Legend + ".");
        }

        private void Pliego(long now)
        {
            int expired = _state.Pliego(now, Context.GetRandomStream(ContractState.Stream));
            var text = new StringBuilder("PLIEGO DE CONTRATOS DEL ALTO MANDO ").Append(RearPersonnelState.When(now)).Append(": ");
            if (_state.Offers.Count == 0) text.Append("SIN CONTRATOS QUE OFRECER");
            else
            {
                text.Append(_state.Offers.Count).Append(_state.Offers.Count == 1 ? " CONTRATO OFRECIDO" : " CONTRATOS OFRECIDOS");
                for (int i = 0; i < _state.Offers.Count; i++)
                {
                    ContractOffer o = _state.Offers[i];
                    text.Append(i == 0 ? ": " : "; ").Append(o.Definition.Abbr).Append(' ').Append(o.Definition.Name).Append(", ")
                        .Append(ContractState.GoalText(o.Definition, o.Amount));
                }
            }

            text.Append(". CRÉDITO ").Append(_state.Credit).Append("/100");
            if (_state.RewardFactor > 1 + 1e-9) text.Append(", RECOMPENSA ×").Append(_state.RewardFactor.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
            text.Append(". ").Append(_state.Active.Count).Append(" EN CURSO DE ").Append(_state.Slots).Append(" PLAZAS");
            if (expired > 0) text.Append(". ").Append(expired).Append(expired == 1 ? " OFERTA ANTERIOR RETIRADA SIN ACEPTAR" : " OFERTAS ANTERIORES RETIRADAS SIN ACEPTAR");
            text.Append('.');
            Say(now, Precedence.Routine, text.ToString());
        }

        private void Say(long now, Precedence precedence, string text)
        {
            _state.Say(now, text);
            Report(LogChannel.Command, precedence, text);
        }
    }
}
