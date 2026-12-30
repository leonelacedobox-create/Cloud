using System.Text;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Progression.Contracts;
using Retaguardia.Progression.Doctrine;
using Retaguardia.Progression.Prestige;
using Retaguardia.Progression.Research;

namespace Retaguardia.Progression.Staff
{
    /// <summary>
    /// Órdenes que cursa la Jefatura de Estado Mayor (0.0.70), por delegación o al aprobar el mando una propuesta. Son
    /// las mismas órdenes del mando: cada oficina comprueba y deniega lo que no procede.
    /// </summary>
    public static class HqActions
    {
        /// <summary>Cursa la orden y devuelve si tuvo efecto; <paramref name="done"/> resume lo hecho o la causa.</summary>
        public static bool Carry(SimulationContext context, in TickContext tick, string action, string target, out string done, out int count)
        {
            count = 0;
            switch (action)
            {
                case HqStaffState.OpenAction:
                {
                    var c = new OpenResearchCommand(target);
                    c.Execute(context, tick);
                    bool ok = c.Result == ResearchResult.Ok;
                    if (ok) count = 1;
                    ResearchState rs;
                    ResearchFile f = context.Services.TryGet(out rs) ? rs.Find(target) : null;
                    string title = f != null ? f.Title : target;
                    done = ok ? "EXPEDIENTE " + title + " ABIERTO" : "APERTURA DE " + title + " DENEGADA: " + c.Detail;
                    return ok;
                }
                case HqStaffState.DoctrineAction:
                {
                    var c = new FollowBoardRecommendationCommand(target);
                    c.Execute(context, tick);
                    bool ok = c.Result == BoardResult.Ok;
                    if (ok) count = 1;
                    done = ok ? "RECOMENDACIÓN DEL CUADRO ATENDIDA" : FollowBoardRecommendationCommand.Describe(c.Result) + (c.Detail.Length > 0 && c.Result != BoardResult.Stale ? ": " + c.Detail : string.Empty);
                    return ok;
                }
                case HqStaffState.AcceptAction:
                {
                    var okText = new StringBuilder();
                    var failText = new StringBuilder();
                    string[] ids = target.Split(',');
                    for (int i = 0; i < ids.Length; i++)
                    {
                        var c = new AcceptContractCommand(ids[i]);
                        c.Execute(context, tick);
                        string abbr = Abbr(context, ids[i]);
                        if (c.Result == ContractResult.Ok)
                        {
                            count++;
                            okText.Append(okText.Length > 0 ? ", " : string.Empty).Append(abbr);
                        }
                        else failText.Append(failText.Length > 0 ? "; " : string.Empty).Append(abbr).Append(": ").Append(c.Detail);
                    }

                    done = (count > 0 ? "ACEPTADOS " + okText : "SIN CONTRATOS ACEPTADOS") + (failText.Length > 0 ? " (DENEGADOS " + failText + ")" : string.Empty);
                    return count > 0;
                }
                case HqStaffState.DeliverAction:
                {
                    var okText = new StringBuilder();
                    string[] ids = target.Split(',');
                    for (int i = 0; i < ids.Length; i++)
                    {
                        var c = new DeliverContractCommand(ids[i]);
                        c.Execute(context, tick);
                        if (c.Result != ContractResult.Ok || c.Delivered <= 0) continue;
                        count++;
                        okText.Append(okText.Length > 0 ? ", " : string.Empty).Append(Abbr(context, ids[i])).Append(' ').Append(ContractState.Number(c.Delivered));
                    }

                    done = count > 0 ? "ENTREGADO " + okText : "SIN MATERIAL QUE ENTREGAR";
                    return count > 0;
                }
                case HqStaffState.RegroupAction:
                {
                    var c = new RequestRegroupCommand();
                    c.Execute(context, tick);
                    bool ok = c.Result == RegroupResult.Ok;
                    if (ok) count = 1;
                    done = ok ? "SOLICITUD DE REPLIEGUE CURSADA; LA CONFIRMACIÓN ES DEL MANDO" : "SOLICITUD DE REPLIEGUE DENEGADA: " + c.Detail;
                    return ok;
                }
                default:
                    done = "ORDEN DESCONOCIDA";
                    return false;
            }
        }

        private static string Abbr(SimulationContext context, string id)
        {
            ContractState s;
            if (context.Services.TryGet(out s) && s.Catalog.Contracts.TryGet(id, out ContractDefinition d)) return d.Abbr;
            return id;
        }
    }

    /// <summary>Delega una competencia en la Jefatura de Estado Mayor o la reasume el mando (0.0.70).</summary>
    public sealed class SetHqDelegationCommand : ISimCommand
    {
        public SetHqDelegationCommand(StaffArea area, bool delegated)
        {
            Area = area;
            Delegated = delegated;
        }

        public StaffArea Area { get; }

        public bool Delegated { get; }

        public string Name => "staff.delegate";

        public HqResult Result { get; private set; } = HqResult.NotReady;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            HqStaffState s;
            if (!context.Services.TryGet(out s) || !s.Configured || s.DefinitionOf(Area) == null)
            {
                Result = HqResult.NotReady;
                return;
            }

            if (s.IsDelegated(Area) == Delegated)
            {
                Result = HqResult.Unchanged;
                return;
            }

            long now = tick.CampaignTime.TotalSeconds / 60;
            s.SetDelegated(Area, Delegated);
            string name = HqStaffState.AreaName(Area);
            string text = Delegated ? "COMPETENCIA DE " + name + " DELEGADA EN LA JEFATURA DE ESTADO MAYOR" : "COMPETENCIA DE " + name + " REASUMIDA POR EL MANDO";
            HqProposal open = s.OpenProposal(Area);
            if (Delegated && open != null)
            {
                s.Resolve(open, HqProposalStatus.Lapsed, now, "COMPETENCIA DELEGADA");
                text += ". PROPUESTA " + open.Number + " DECAÍDA: LA JEFATURA ACTÚA EN LA PRÓXIMA REVISIÓN";
            }

            s.Note(now, Area, false, text + ".");
            context.Log.Routine(LogChannel.Command, HqStaffState.Callsign, text + ". DELEGADAS: " + s.DelegatedText() + ".");
            Result = HqResult.Ok;
        }
    }

    /// <summary>Base de las resoluciones del mando sobre una propuesta.</summary>
    public abstract class HqProposalCommandBase : ISimCommand
    {
        protected HqProposalCommandBase(int number)
        {
            Number = number;
        }

        public int Number { get; }

        public abstract string Name { get; }

        public HqResult Result { get; protected set; } = HqResult.NotReady;

        public string Detail { get; protected set; } = string.Empty;

        public abstract void Execute(SimulationContext context, in TickContext tick);

        protected bool Ready(SimulationContext context, out HqStaffState s, out HqProposal p)
        {
            p = null;
            if (!context.Services.TryGet(out s) || !s.Configured || !s.Started)
            {
                Result = HqResult.NotReady;
                Detail = "JEFATURA DE ESTADO MAYOR SIN SERVICIO";
                return false;
            }

            p = s.FindProposal(Number);
            if (p == null)
            {
                Result = HqResult.Unknown;
                Detail = "PROPUESTA " + Number + " DESCONOCIDA";
                return false;
            }

            if (!p.IsOpen)
            {
                Result = HqResult.NotOpen;
                Detail = "PROPUESTA " + Number + " " + HqStaffState.StatusName(p.Status);
                return false;
            }

            return true;
        }
    }

    /// <summary>Aprueba una propuesta: la orden se cursa en el acto (0.0.70).</summary>
    public sealed class ApproveHqProposalCommand : HqProposalCommandBase
    {
        public ApproveHqProposalCommand(int number) : base(number)
        {
        }

        public override string Name => "staff.approve";

        public override void Execute(SimulationContext context, in TickContext tick)
        {
            HqStaffState s;
            HqProposal p;
            if (!Ready(context, out s, out p))
            {
                context.Log.Routine(LogChannel.Command, HqStaffState.Callsign, "APROBACIÓN DENEGADA: " + Detail + ".");
                return;
            }

            long now = tick.CampaignTime.TotalSeconds / 60;
            bool ok = HqActions.Carry(context, tick, p.Action, p.Target, out string done, out int _);
            Detail = done;
            if (!ok)
            {
                s.Resolve(p, HqProposalStatus.Failed, now, done);
                s.Note(now, p.Area, false, "PROPUESTA " + p.Number + " APROBADA SIN EFECTO: " + done + ".");
                context.Log.Routine(LogChannel.Command, HqStaffState.Callsign, "PROPUESTA " + p.Number + " APROBADA SIN EFECTO: " + done + ".");
                Result = HqResult.Refused;
                return;
            }

            s.Resolve(p, HqProposalStatus.Approved, now, done);
            context.Counters.Increment(HqStaffState.ApprovedCounter);
            s.Note(now, p.Area, false, "PROPUESTA " + p.Number + " APROBADA: " + done + ".");
            context.Log.Routine(LogChannel.Command, HqStaffState.Callsign, "PROPUESTA " + p.Number + " APROBADA POR EL MANDO: " + p.Text + ". " + done + ".");
            Result = HqResult.Ok;
        }
    }

    /// <summary>Deniega una propuesta: la Jefatura no la repite durante sus horas (0.0.70).</summary>
    public sealed class DeclineHqProposalCommand : HqProposalCommandBase
    {
        public DeclineHqProposalCommand(int number) : base(number)
        {
        }

        public override string Name => "staff.decline";

        public override void Execute(SimulationContext context, in TickContext tick)
        {
            HqStaffState s;
            HqProposal p;
            if (!Ready(context, out s, out p))
            {
                context.Log.Routine(LogChannel.Command, HqStaffState.Callsign, "DENEGACIÓN SIN EFECTO: " + Detail + ".");
                return;
            }

            long now = tick.CampaignTime.TotalSeconds / 60;
            s.Resolve(p, HqProposalStatus.Declined, now, "DENEGADA POR EL MANDO");
            string until = PrestigeState.Clock(s.DeclinedUntil(p.Key));
            Detail = "NO SE REPITE HASTA " + until;
            s.Note(now, p.Area, false, "PROPUESTA " + p.Number + " DENEGADA. " + Detail + ".");
            context.Log.Routine(LogChannel.Command, HqStaffState.Callsign, "PROPUESTA " + p.Number + " DENEGADA POR EL MANDO: " + p.Text + ". " + Detail + ".");
            Result = HqResult.Ok;
        }
    }
}
