using Retaguardia.Core.Commands;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;

namespace Retaguardia.Industry.Manual
{
    /// <summary>Orden del jugador: encola ciclos en un puesto manual (limitado por la cola del puesto).</summary>
    public sealed class ManualOrderCommand : ISimCommand
    {
        public ManualOrderCommand(string recipeId, int cycles)
        {
            RecipeId = Guard.NotNullOrWhiteSpace(recipeId, nameof(recipeId));
            Cycles = cycles;
        }

        public string RecipeId { get; }

        public int Cycles { get; }

        public string Name => "ORDEN DE PRODUCCIÓN MANUAL";

        public bool Executed { get; private set; }

        public OrderStatus Status { get; private set; } = OrderStatus.Unknown;

        public int Accepted { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            Executed = true;
            ManualProductionState state = context.Services.Get<ManualProductionState>();
            ManualStation station;
            if (!state.TryGet(RecipeId, out station))
            {
                Status = OrderStatus.Unknown;
                context.Log.Routine(LogChannel.Industry, ManualOperations.Callsign, "ORDEN DENEGADA: PUESTO DESCONOCIDO " + RecipeId.ToUpperInvariant());
                return;
            }

            int accepted;
            Status = ManualOperations.Order(station, Cycles, context, out accepted);
            Accepted = accepted;
        }
    }

    /// <summary>Anula los ciclos en cola de un puesto manual; el ciclo en curso termina.</summary>
    public sealed class ManualCancelCommand : ISimCommand
    {
        public ManualCancelCommand(string recipeId)
        {
            RecipeId = Guard.NotNullOrWhiteSpace(recipeId, nameof(recipeId));
        }

        public string RecipeId { get; }

        public string Name => "ANULACIÓN DE COLA MANUAL";

        public int Dropped { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ManualStation station;
            if (context.Services.Get<ManualProductionState>().TryGet(RecipeId, out station))
            {
                Dropped = ManualOperations.Cancel(station, context);
            }
        }
    }
}
