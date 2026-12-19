using System;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Lines;

namespace Retaguardia.Industry.Fuel
{
    /// <summary>Fija la reserva de flota (litros que los grupos no pueden quemar), en pasos de 20 L.</summary>
    public sealed class SetFleetReserveCommand : ISimCommand
    {
        public SetFleetReserveCommand(double liters)
        {
            Liters = liters;
        }

        public double Liters { get; }

        public string Name => "RESERVA DE FLOTA";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            FuelState state;
            if (!context.Services.TryGet(out state) || double.IsNaN(Liters) || double.IsInfinity(Liters))
            {
                Status = LineOrderStatus.Invalid;
                return;
            }

            if (!FuelState.IsActive(context))
            {
                Status = LineOrderStatus.Locked;
                context.Log.Routine(LogChannel.Logistics, FuelState.Callsign, "RESERVA DE FLOTA DENEGADA: EL PARQUE MÓVIL SE ABASTECE DEL ALTO MANDO");
                return;
            }

            EconomyState economy = context.Services.Get<EconomyState>();
            ItemId fuel = economy.Catalog.Require(ItemKeys.Fuel);
            double cap = Math.Floor(economy.Base.Capacity(fuel) / FuelState.ReserveStep) * FuelState.ReserveStep;
            double value = Math.Max(0, Math.Min(cap, Math.Round(Liters / FuelState.ReserveStep) * FuelState.ReserveStep));
            if (Math.Abs(value - state.FleetReserve) < 1e-9)
            {
                Status = LineOrderStatus.NoChange;
                return;
            }

            state.FleetReserve = value;
            state.Touch();
            Status = LineOrderStatus.Done;
            DutyRecord liaison = state.Of(DutyService.Ration);
            string runs = string.Empty;
            if (liaison != null)
            {
                double per = FuelState.LitersFor(liaison.Definition, context.Modifiers);
                runs = " (" + FuelState.Num(Math.Floor(value / per + 1e-9)) + " SALIDAS DE ENLACE)";
            }

            context.Log.Routine(LogChannel.Logistics, FuelState.Callsign, "RESERVA DE FLOTA FIJADA EN " + FuelState.Liters(value) + runs + ". LOS GRUPOS NO QUEMAN POR DEBAJO");
        }
    }

    /// <summary>Ordena el régimen de los grupos electrógenos o lo deja al jefe de combustibles (AUTO).</summary>
    public sealed class SetFuelRegimeCommand : ISimCommand
    {
        public SetFuelRegimeCommand(FuelRegime regime, bool auto = false)
        {
            Regime = regime;
            Auto = auto;
        }

        public FuelRegime Regime { get; }

        public bool Auto { get; }

        public string Name => "RÉGIMEN DE COMBUSTIBLE";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            FuelState state;
            if (!context.Services.TryGet(out state) || Regime < FuelRegime.Free || Regime > FuelRegime.Minimum)
            {
                Status = LineOrderStatus.Invalid;
                return;
            }

            if (!FuelState.IsActive(context))
            {
                Status = LineOrderStatus.Locked;
                context.Log.Routine(LogChannel.Industry, FuelState.Callsign, "RÉGIMEN DE COMBUSTIBLE DENEGADO: PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO");
                return;
            }

            if (Auto)
            {
                if (state.Auto)
                {
                    Status = LineOrderStatus.NoChange;
                    return;
                }

                state.Auto = true;
                state.Touch();
                Status = LineOrderStatus.Done;
                context.Log.Routine(LogChannel.Industry, FuelState.Callsign, "RÉGIMEN DE COMBUSTIBLE AUTOMÁTICO: RACIONADO POR DEBAJO DE "
                    + FuelState.Num(FuelState.RationEnterHours) + " H DE AUTONOMÍA, MÍNIMO POR DEBAJO DE " + FuelState.Num(FuelState.MinimumEnterHours) + " H");
                return;
            }

            if (!state.Auto && state.Regime == Regime && state.Effective == Regime)
            {
                Status = LineOrderStatus.NoChange;
                return;
            }

            state.Auto = false;
            state.Regime = Regime;
            state.SetEffective(Regime);
            state.Touch();
            Status = LineOrderStatus.Done;
            string text = "RÉGIMEN DE COMBUSTIBLE " + FuelState.Label(Regime) + " POR ORDEN DEL MANDO. " + FuelState.Scope(Regime);
            if (Regime == FuelRegime.Free) context.Log.Routine(LogChannel.Industry, FuelState.Callsign, text);
            else context.Log.Priority(LogChannel.Industry, FuelState.Callsign, text);
        }
    }
}
