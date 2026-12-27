using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;

namespace Retaguardia.Logistics.Chain
{
    /// <summary>Resultado de una orden a la Jefatura de Logística o al centro logístico.</summary>
    public enum StaffOrderResult : byte
    {
        Invalid = 0,
        Locked = 1,
        NoChange = 2,
        Done = 3,
    }

    /// <summary>
    /// Delega o retira una competencia de la Jefatura de Logística (0.0.40). Delegar el
    /// sostenimiento levanta los vetos: la Jefatura vuelve a dar servicio a todos los puestos.
    /// </summary>
    public sealed class SetStaffDelegationCommand : ISimCommand
    {
        public SetStaffDelegationCommand(StaffDelegation delegation, bool delegated)
        {
            Delegation = delegation;
            Delegate = delegated;
        }

        public StaffDelegation Delegation { get; }

        public bool Delegate { get; }

        public string Name => "DELEGACIÓN EN LA JEFATURA DE LOGÍSTICA";

        public StaffOrderResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            LogisticsStaffState state;
            if (!context.Services.TryGet(out state) || Delegation > StaffDelegation.Means)
            {
                Result = StaffOrderResult.Invalid;
                return;
            }

            if (!LogisticsStaffSystem.IsUnlocked(context))
            {
                Result = StaffOrderResult.Locked;
                return;
            }

            if (state.Delegated(Delegation) == Delegate)
            {
                Result = StaffOrderResult.NoChange;
                return;
            }

            state.SetDelegated(Delegation, Delegate);
            if (Delegation == StaffDelegation.Supply && Delegate)
            {
                state.ClearVetoes();
                state.Services.Clear();
            }

            string text = Delegate
                ? "EL MANDO DELEGA EN LA JEFATURA EL " + LogisticsStaffState.Label(Delegation) + ": " + LogisticsStaffState.Scope(Delegation)
                : "EL MANDO RETIRA A LA JEFATURA EL " + LogisticsStaffState.Label(Delegation) + ". LAS ÓRDENES Y POLÍTICAS VIGENTES SE MANTIENEN";
            state.Note(StaffEntryKind.Delegation, text);
            context.Log.Routine(LogChannel.Logistics, LogisticsStaffState.Callsign, text);
            Result = StaffOrderResult.Done;
        }
    }

    /// <summary>Pide al centro logístico un parte inmediato: balance del día en curso, sin cerrarlo.</summary>
    public sealed class RequestLogisticsReportCommand : ISimCommand
    {
        public string Name => "PARTE LOGÍSTICO INMEDIATO";

        public StaffOrderResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            SupplyChainState chain;
            if (!context.Services.TryGet(out chain) || !chain.Started)
            {
                Result = StaffOrderResult.Invalid;
                return;
            }

            if (chain.ReportRequested)
            {
                Result = StaffOrderResult.NoChange;
                return;
            }

            chain.ReportRequested = true;
            chain.Touch();
            Result = StaffOrderResult.Done;
        }
    }
}
