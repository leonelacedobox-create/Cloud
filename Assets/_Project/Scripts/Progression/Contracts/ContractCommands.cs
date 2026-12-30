using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy.Personnel;

namespace Retaguardia.Progression.Contracts
{
    /// <summary>Base de las órdenes del mando sobre los contratos del Alto Mando (0.0.69).</summary>
    public abstract class ContractCommandBase : ISimCommand
    {
        protected ContractCommandBase(string contractId)
        {
            ContractId = contractId ?? string.Empty;
        }

        public abstract string Name { get; }

        public string ContractId { get; }

        public ContractResult Result { get; protected set; } = ContractResult.Closed;

        public string Detail { get; protected set; } = string.Empty;

        public static string Describe(ContractResult r)
        {
            switch (r)
            {
                case ContractResult.Ok: return "ATENDIDA";
                case ContractResult.Closed: return "ENLACE DEL ALTO MANDO SIN SERVICIO";
                case ContractResult.Unknown: return "CONTRATO DESCONOCIDO";
                case ContractResult.NotOffered: return "NO FIGURA EN EL PLIEGO";
                case ContractResult.NoSlot: return "SIN PLAZA DE CONTRATO";
                case ContractResult.NotActive: return "CONTRATO NO EN CURSO";
                case ContractResult.NotDelivery: return "NO ES DE ENTREGA";
                case ContractResult.NothingToDeliver: return "NADA QUE ENTREGAR";
                default: return "ORDEN NO VÁLIDA";
            }
        }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ContractState s;
            if (!context.Services.TryGet(out s) || !s.Configured || !s.Started)
            {
                Result = ContractResult.Closed;
                Detail = "ENLACE DEL ALTO MANDO SIN SERVICIO";
                return;
            }

            Run(context, s, tick.CampaignTime.TotalSeconds / 60);
        }

        protected abstract void Run(SimulationContext context, ContractState s, long now);

        protected static void Say(SimulationContext context, ContractState s, long now, Precedence precedence, string text)
        {
            s.Say(now, text);
            if (precedence == Precedence.Priority) context.Log.Priority(LogChannel.Command, ContractState.Callsign, text);
            else context.Log.Routine(LogChannel.Command, ContractState.Callsign, text);
        }

        protected static void Denied(SimulationContext context, string what, string detail)
        {
            context.Log.Routine(LogChannel.Command, ContractState.Callsign, what + " DENEGADA: " + detail + ".");
        }
    }

    /// <summary>
    /// Acepta un contrato del pliego en vigor: exige que figure en el pliego y plaza libre. Fija la base del contador,
    /// el plazo y el factor de recompensa del crédito en ese minuto.
    /// </summary>
    public sealed class AcceptContractCommand : ContractCommandBase
    {
        public AcceptContractCommand(string contractId) : base(contractId)
        {
        }

        public override string Name => "contracts.accept";

        protected override void Run(SimulationContext context, ContractState s, long now)
        {
            string detail;
            Result = s.CanAccept(ContractId, out detail);
            Detail = detail;
            if (Result != ContractResult.Ok)
            {
                Denied(context, "ACEPTACIÓN DE CONTRATO", detail);
                return;
            }

            ContractRun run = s.Accept(ContractId, now);
            ContractDefinition d = run.Definition;
            Detail = "ACEPTADO";
            string reward = s.RewardText(d, run.RewardFactor);
            Say(context, s, now, Precedence.Priority, "CONTRATO " + run.Serial + " " + d.Abbr + " " + d.Name + " ACEPTADO: " + ContractState.GoalText(d, run.Amount)
                + ", PLAZO HASTA " + RearPersonnelState.When(run.Deadline) + "." + (reward.Length > 0 ? " RECOMPENSA: " + reward + "." : string.Empty)
                + " SI SE INCUMPLE: " + ContractState.PenaltyText(d) + ". PLAZAS EN USO: " + s.Active.Count + " DE " + s.Slots + ".");
        }
    }

    /// <summary>Rehúsa un contrato del pliego: sale del pliego y entra en enfriamiento; no cuesta crédito.</summary>
    public sealed class RefuseContractCommand : ContractCommandBase
    {
        public RefuseContractCommand(string contractId) : base(contractId)
        {
        }

        public override string Name => "contracts.refuse";

        protected override void Run(SimulationContext context, ContractState s, long now)
        {
            string detail;
            Result = s.CanRefuse(ContractId, out detail);
            Detail = detail;
            if (Result != ContractResult.Ok)
            {
                Denied(context, "RENUNCIA A LA OFERTA", detail);
                return;
            }

            ContractOffer o = s.FindOffer(ContractId);
            ContractDefinition d = o.Definition;
            s.Refuse(ContractId, now);
            Detail = "REHUSADO";
            Say(context, s, now, Precedence.Routine, "OFERTA " + d.Abbr + " " + d.Name + " REHUSADA. NO VOLVERÁ A OFRECERSE ANTES DE " + RearPersonnelState.When(s.ReadyAt(d.Id)) + ".");
        }
    }

    /// <summary>
    /// Orden de entrega de un contrato de entrega en curso: retira de Base Central lo que falta o lo que haya. El
    /// contrato se cumple en el acto si queda completo.
    /// </summary>
    public sealed class DeliverContractCommand : ContractCommandBase
    {
        public DeliverContractCommand(string contractId) : base(contractId)
        {
        }

        public override string Name => "contracts.deliver";

        /// <summary>Lo entregado con esta orden.</summary>
        public double Delivered { get; private set; }

        protected override void Run(SimulationContext context, ContractState s, long now)
        {
            string detail;
            Result = s.CanDeliver(ContractId, out detail);
            Detail = detail;
            if (Result != ContractResult.Ok)
            {
                Denied(context, "ORDEN DE ENTREGA", detail);
                return;
            }

            ContractRun run = s.FindActive(ContractId);
            ContractDefinition d = run.Definition;
            Delivered = s.Deliver(run);
            Detail = "ENTREGADO " + ContractState.Number(Delivered);
            if (run.Delivered >= run.Amount - 1e-9)
            {
                Say(context, s, now, Precedence.Priority, ContractSystem.CloseText(s, run, ContractEnd.Fulfilled, now));
                return;
            }

            Say(context, s, now, Precedence.Routine, "ENTREGA DEL CONTRATO " + run.Serial + " " + d.Abbr + ": " + ContractState.Number(Delivered) + " " + d.Label + ". "
                + ContractState.ProgressText(run) + ", PLAZO HASTA " + RearPersonnelState.When(run.Deadline) + ".");
        }
    }

    /// <summary>Rescinde un contrato en curso: cuenta como incumplido, con su pérdida de crédito y su penalización.</summary>
    public sealed class AbandonContractCommand : ContractCommandBase
    {
        public AbandonContractCommand(string contractId) : base(contractId)
        {
        }

        public override string Name => "contracts.abandon";

        protected override void Run(SimulationContext context, ContractState s, long now)
        {
            string detail;
            Result = s.CanAbandon(ContractId, out detail);
            Detail = detail;
            if (Result != ContractResult.Ok)
            {
                Denied(context, "RESCISIÓN DE CONTRATO", detail);
                return;
            }

            ContractRun run = s.FindActive(ContractId);
            run.Progress = s.ProgressOf(run);
            Detail = "RESCINDIDO";
            Say(context, s, now, Precedence.Priority, ContractSystem.CloseText(s, run, ContractEnd.Abandoned, now));
        }
    }
}
