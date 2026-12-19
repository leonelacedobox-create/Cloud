using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Economy;
using Retaguardia.Industry.Lines;

namespace Retaguardia.Industry.Workshop
{
    /// <summary>
    /// Orden de revisión (o reparación, si está averiado) de un grupo electrógeno o del vehículo de
    /// un servicio de flota, fuera de la programación del jefe de taller. Un grupo entra en taller
    /// aunque haya otro en revisión: la rotación es solo de la programación automática.
    /// </summary>
    public sealed class ServiceAssetCommand : ISimCommand
    {
        public ServiceAssetCommand(string key)
        {
            Key = key;
        }

        public string Key { get; }

        public string Name => "REVISIÓN DE TALLER";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ServiceState state;
            if (!context.Services.TryGet(out state))
            {
                Status = LineOrderStatus.Invalid;
                return;
            }

            if (!ServiceState.IsActive(context))
            {
                Status = LineOrderStatus.Locked;
                context.Log.Routine(LogChannel.Industry, ServiceState.Callsign, "REVISIÓN DENEGADA: LAS REVISIONES SIGUEN A CARGO DEL TALLER DIVISIONAL");
                return;
            }

            ServiceRecord r = state.Find(Key);
            if (r == null)
            {
                Status = LineOrderStatus.Invalid;
                return;
            }

            if (r.InService || (!r.Broken && r.Usage < 1e-9))
            {
                Status = LineOrderStatus.NoChange;
                return;
            }

            if (!ServiceSystem.Start(context, state, context.Services.Get<EconomyState>(), r, true))
            {
                Status = LineOrderStatus.InsufficientResources;
                return;
            }

            state.Apply(true);
            Status = LineOrderStatus.Done;
        }
    }

    /// <summary>Deja (o retira) al jefe de taller la programación de las revisiones debidas.</summary>
    public sealed class SetServiceAutoCommand : ISimCommand
    {
        public SetServiceAutoCommand(bool auto)
        {
            Auto = auto;
        }

        public bool Auto { get; }

        public string Name => "PROGRAMACIÓN DE TALLER";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ServiceState state;
            if (!context.Services.TryGet(out state))
            {
                Status = LineOrderStatus.Invalid;
                return;
            }

            if (!ServiceState.IsActive(context))
            {
                Status = LineOrderStatus.Locked;
                return;
            }

            if (state.Auto == Auto)
            {
                Status = LineOrderStatus.NoChange;
                return;
            }

            state.Auto = Auto;
            state.Touch();
            Status = LineOrderStatus.Done;
            context.Log.Routine(LogChannel.Industry, ServiceState.Callsign, Auto
                ? "PROGRAMACIÓN DE REVISIONES A CARGO DEL JEFE DE TALLER: ENTRADA EN TALLER AL 90 % DEL INTERVALO, UN GRUPO CADA VEZ"
                : "PROGRAMACIÓN DE REVISIONES SUSPENDIDA: SOLO REVISIONES POR ORDEN DEL MANDO");
        }
    }
}
