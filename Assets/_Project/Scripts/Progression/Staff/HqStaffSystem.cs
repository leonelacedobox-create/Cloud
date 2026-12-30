using System.Collections.Generic;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Progression.Prestige;

namespace Retaguardia.Progression.Staff
{
    /// <summary>
    /// JEFATURA DE ESTADO MAYOR (0.0.70, Resolution, orden 20: tras el enlace del Alto Mando, para estudiar el pliego en
    /// el minuto en que ya está publicado). Cada minuto de campaña:
    /// <list type="bullet">
    /// <item>La primera vez en la campaña: entra en servicio con las delegaciones (heredadas si hubo repliegue) y la
    /// primera foto de contadores para medir el ritmo de los contratos.</item>
    /// <item>En el minuto del parte: parte de Estado Mayor con una línea por área y la serie de valoración.</item>
    /// <item>En el minuto de revisión de cada hora: por cada competencia, actúa si está delegada; si no, mantiene,
    /// retira o eleva su propuesta. Tras un pliego nuevo, foto de contadores para el siguiente.</item>
    /// </list>
    /// </summary>
    public sealed class HqStaffSystem : SimulationSystemBase
    {
        public const string SystemId = "prog.staff";

        private static readonly StaffArea[] Order0 = { StaffArea.Research, StaffArea.Doctrine, StaffArea.Contracts, StaffArea.Regroup };

        private HqStaffState _state;

        public override string Id => SystemId;

        public override string DisplayName => "JEFATURA DE ESTADO MAYOR";

        public override SimulationPhase Phase => SimulationPhase.Resolution;

        public override int Order => 20;

        protected override string Callsign => HqStaffState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<HqStaffState>();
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

            if (now % 1440 == _state.Office.ReportMinute) DailyReport(now);
            if (now % 60 == _state.Office.ReviewMinute) Review(now, tick);
        }

        private void Start(long now)
        {
            _state.Started = true;
            _state.Snapshot(now);
            string legacy = _state.Inherited
                ? " (HEREDADAS DE " + _state.PastCampaigns + (_state.PastCampaigns == 1 ? " CAMPAÑA, " : " CAMPAÑAS, ") + _state.PastActions + " ACTUACIONES)"
                : string.Empty;
            int report = _state.Office.ReportMinute;
            string text = "JEFATURA DE ESTADO MAYOR EN SERVICIO EN BASE CENTRAL. COMPETENCIAS DELEGADAS: " + _state.DelegatedText() + legacy
                          + ". REVISIÓN A LOS " + _state.Office.ReviewMinute + " MINUTOS DE CADA HORA; PARTE DE ESTADO MAYOR A LAS "
                          + (report / 60).ToString("00") + (report % 60).ToString("00") + ".";
            _state.Note(now, StaffArea.Research, false, text);
            Report(LogChannel.Command, Precedence.Routine, text);
        }

        private void DailyReport(long now)
        {
            double gain = _state.GainSinceReport();
            List<string> lines = _state.ReportLines(gain);
            _state.AddReport(now, gain, lines);
            Report(LogChannel.Command, Precedence.Routine, "PARTE DE ESTADO MAYOR " + PrestigeState.Clock(now) + ". " + string.Join(" ", lines));
        }

        private void Review(long now, in TickContext tick)
        {
            _state.CountReview();
            bool fresh = _state.FreshPliego;
            for (int i = 0; i < Order0.Length; i++)
            {
                StaffArea area = Order0[i];
                if (_state.DefinitionOf(area) == null) continue;
                if (_state.IsDelegated(area))
                {
                    Act(area, now, tick, fresh);
                    continue;
                }

                HqProposal open = _state.OpenProposal(area);
                if (open != null)
                {
                    bool replaced = fresh && open.Action == HqStaffState.DeliverAction;
                    if (!replaced && _state.Pertinent(open)) continue;
                    string why = replaced ? "SUSTITUIDA POR EL PLIEGO DEL ALTO MANDO" : "YA NO PROCEDE";
                    _state.Resolve(open, HqProposalStatus.Lapsed, now, why);
                    _state.Note(now, area, false, "PROPUESTA " + open.Number + " DECAÍDA: " + why + ".");
                    Report(LogChannel.Command, Precedence.Routine, "PROPUESTA " + open.Number + " DECAÍDA: " + open.Text + ". " + why + ".");
                }

                HqPlan plan = Plan(area, fresh);
                if (!plan.Valid || _state.IsDeclined(plan.Key, now)) continue;
                HqProposal p = _state.Raise(area, plan, now);
                _state.Note(now, area, false, "PROPUESTA " + p.Number + ": " + p.Text + ".");
                Report(LogChannel.Command, Precedence.Routine, "PROPUESTA " + p.Number + " DE ESTADO MAYOR (" + HqStaffState.AreaName(area) + "): " + p.Text + ". " + p.Reason
                                                               + ". APRUEBE O DENIEGUE.");
            }

            if (fresh)
            {
                _state.PliegoSeen = _state.Contracts.LastPliegoDay;
                _state.Snapshot(now);
            }
        }

        private HqPlan Plan(StaffArea area, bool fresh)
        {
            switch (area)
            {
                case StaffArea.Research:
                    return _state.PlanResearch();
                case StaffArea.Doctrine:
                    return _state.PlanDoctrine();
                case StaffArea.Contracts:
                {
                    HqPlan plan = fresh ? _state.PlanAccept() : default(HqPlan);
                    return plan.Valid ? plan : _state.PlanDeliver();
                }
                default:
                    return _state.PlanRegroup();
            }
        }

        private void Act(StaffArea area, long now, in TickContext tick, bool fresh)
        {
            switch (area)
            {
                case StaffArea.Research:
                {
                    int guard = _state.Research != null ? _state.Research.QueueCapacity : 0;
                    for (int k = 0; k < guard; k++)
                    {
                        HqPlan plan = _state.PlanResearch();
                        if (!plan.Valid || !Carry(area, plan, now, tick)) break;
                    }

                    break;
                }
                case StaffArea.Doctrine:
                {
                    HqPlan plan = _state.PlanDoctrine();
                    if (plan.Valid) Carry(area, plan, now, tick);
                    break;
                }
                case StaffArea.Contracts:
                {
                    if (fresh)
                    {
                        HqPlan accept = _state.PlanAccept();
                        if (accept.Valid) Carry(area, accept, now, tick);
                    }

                    HqPlan deliver = _state.PlanDeliver();
                    if (deliver.Valid) Carry(area, deliver, now, tick);
                    break;
                }
                default:
                {
                    int day = (int)(now / 1440);
                    if (_state.RegroupAskedDay == day) break;
                    HqPlan plan = _state.PlanRegroup();
                    if (!plan.Valid) break;
                    _state.RegroupAskedDay = day;
                    Carry(area, plan, now, tick);
                    break;
                }
            }
        }

        private bool Carry(StaffArea area, HqPlan plan, long now, in TickContext tick)
        {
            bool ok = HqActions.Carry(Context, tick, plan.Action, plan.Target, out string done, out int count);
            if (ok)
            {
                _state.ClearRefusal(area);
                _state.CountAction(area, count);
                string text = done + ". " + plan.Reason + ".";
                _state.Note(now, area, true, text);
                Report(LogChannel.Command, Precedence.Routine, HqStaffState.AreaName(area) + " POR DELEGACIÓN: " + text);
                return true;
            }

            if (_state.Refused(area, done))
            {
                _state.Note(now, area, true, "ORDEN SIN EFECTO: " + done + ".");
                Report(LogChannel.Command, Precedence.Routine, HqStaffState.AreaName(area) + " POR DELEGACIÓN, ORDEN SIN EFECTO: " + done + ".");
            }

            return false;
        }
    }
}
