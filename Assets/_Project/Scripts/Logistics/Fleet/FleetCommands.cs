using System.Globalization;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;

namespace Retaguardia.Logistics.Fleet
{
    /// <summary>Resultado de una orden al parque móvil.</summary>
    public enum FleetOrderResult
    {
        /// <summary>Tipo, alta o unidad inexistente.</summary>
        Invalid = 0,

        /// <summary>Parque móvil sin constituir.</summary>
        Locked = 1,

        /// <summary>Tipo de vehículo sin autorización.</summary>
        Unauthorized = 2,

        /// <summary>Sin plazas libres en el parque.</summary>
        NoCapacity = 3,

        /// <summary>Cola de altas completa.</summary>
        QueueFull = 4,

        /// <summary>Material insuficiente en Base Central.</summary>
        NoMaterial = 5,

        /// <summary>La unidad no está en el parque (asignada a una misión o en taller).</summary>
        NotInBase = 6,

        Done = 7,
    }

    /// <summary>Texto de mando de los resultados de las órdenes al parque móvil.</summary>
    public static class FleetOrderResults
    {
        public static string Label(FleetOrderResult result)
        {
            switch (result)
            {
                case FleetOrderResult.Locked: return "PARQUE SIN CONSTITUIR";
                case FleetOrderResult.Unauthorized: return "SIN AUTORIZACIÓN";
                case FleetOrderResult.NoCapacity: return "PARQUE COMPLETO";
                case FleetOrderResult.QueueFull: return "COLA DE ALTAS COMPLETA";
                case FleetOrderResult.NoMaterial: return "MATERIAL INSUFICIENTE";
                case FleetOrderResult.NotInBase: return "FUERA DEL PARQUE";
                case FleetOrderResult.Done: return "CUMPLIDA";
                default: return "ORDEN NO VÁLIDA";
            }
        }
    }

    /// <summary>Base común de las órdenes al parque móvil: autorización y acceso al estado.</summary>
    public abstract class FleetCommand : ISimCommand
    {
        public abstract string Name { get; }

        public FleetOrderResult Result { get; protected set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            FleetState state;
            EconomyState economy;
            if (!context.Services.TryGet(out state) || !state.HasFleet || !context.Services.TryGet(out economy))
            {
                Result = FleetOrderResult.Invalid;
                return;
            }

            if (!FleetSystem.IsUnlocked(context) || !state.Issued)
            {
                Result = FleetOrderResult.Locked;
                return;
            }

            Result = Apply(context, state, economy);
        }

        protected abstract FleetOrderResult Apply(SimulationContext context, FleetState state, EconomyState economy);

        protected static void Routine(SimulationContext context, string text) => context.Log.Routine(LogChannel.Logistics, FleetState.Callsign, text);

        protected static string Describe(EconomyState economy, ItemBundle bundle) => bundle.IsEmpty ? "NADA" : bundle.Describe(economy.Catalog);
    }

    /// <summary>
    /// Ordena el alta de un vehículo: entrega el material a la nave de preparación y lo pone en
    /// cola. Exige autorización del tipo, plaza libre en el parque y hueco en la cola.
    /// </summary>
    public sealed class OrderVehicleCommand : FleetCommand
    {
        public OrderVehicleCommand(string vehicleId)
        {
            VehicleId = vehicleId;
        }

        public string VehicleId { get; }

        /// <summary>Número del alta ordenada (0 si se rechazó).</summary>
        public int Ticket { get; private set; }

        public override string Name => "ALTA DE VEHÍCULO";

        protected override FleetOrderResult Apply(SimulationContext context, FleetState state, EconomyState economy)
        {
            VehicleDefinition def;
            if (string.IsNullOrEmpty(VehicleId) || !state.Catalog.Vehicles.TryGet(VehicleId, out def)) return FleetOrderResult.Invalid;
            if (!FleetSystem.Authorized(context, def)) return FleetOrderResult.Unauthorized;
            if (state.FreeSlots <= 0) return FleetOrderResult.NoCapacity;
            if (state.Queue.Count >= FleetState.MaxQueue) return FleetOrderResult.QueueFull;
            if (!economy.Base.TrySpend(def.Cost)) return FleetOrderResult.NoMaterial;
            int ahead = state.Queue.Count;
            FleetOrder order = state.Enqueue(def);
            Ticket = order.Ticket;
            string wait = ahead >= state.Bays ? ", EN ESPERA DE NAVE (" + (ahead - state.Bays + 1) + " POR DELANTE)" : string.Empty;
            Routine(context, "ORDEN DE ALTA N.º " + order.Ticket + ": " + def.Name + ". MATERIAL ENTREGADO A LA NAVE DE PREPARACIÓN: "
                + Describe(economy, def.Cost) + ". MONTAJE " + FleetSystem.Hours(order.TotalMinutes) + wait);
            return FleetOrderResult.Done;
        }
    }

    /// <summary>Cancela un alta en cola: se recupera el material aún no montado.</summary>
    public sealed class CancelVehicleOrderCommand : FleetCommand
    {
        public CancelVehicleOrderCommand(int ticket)
        {
            Ticket = ticket;
        }

        public int Ticket { get; }

        public override string Name => "CANCELAR ALTA";

        protected override FleetOrderResult Apply(SimulationContext context, FleetState state, EconomyState economy)
        {
            FleetOrder order = state.Order(Ticket);
            if (order == null) return FleetOrderResult.Invalid;
            ItemBundle refund = FleetState.Refund(order);
            economy.Base.AddAll(refund);
            state.Dequeue(order);
            Routine(context, "ALTA N.º " + order.Ticket + " (" + order.Definition.Name + ") CANCELADA CON EL MONTAJE AL "
                + FleetSystem.Percent(order.Progress) + ". SE RECUPERA: " + Describe(economy, refund));
            return FleetOrderResult.Done;
        }
    }

    /// <summary>
    /// Da de baja una unidad del parque: el desguace recupera la mitad del coste por el estado del
    /// chasis y, si el parque reposta del depósito propio, el gasóleo del depósito vuelve a Base Central.
    /// </summary>
    public sealed class DecommissionVehicleCommand : FleetCommand
    {
        public DecommissionVehicleCommand(int serial)
        {
            Serial = serial;
        }

        public int Serial { get; }

        public override string Name => "BAJA DE VEHÍCULO";

        protected override FleetOrderResult Apply(SimulationContext context, FleetState state, EconomyState economy)
        {
            FleetUnit unit = state.Unit(Serial);
            if (unit == null) return FleetOrderResult.Invalid;
            if (unit.Status != FleetUnitStatus.InBase || unit.Stationed) return FleetOrderResult.NotInBase;
            ItemBundle salvage = FleetState.Salvage(unit);
            economy.Base.AddAll(salvage);
            string drained = string.Empty;
            if (state.OwnFuel && state.HasFuelItem && unit.Fuel > 1e-6)
            {
                double back = economy.Base.Add(state.FuelItem, unit.Fuel);
                state.FuelDrawn = System.Math.Max(0, state.FuelDrawn - back);
                if (back > 0.5) drained = " · " + FleetSystem.L(back) + " L DE GASÓLEO TRASVASADOS AL DEPÓSITO";
            }

            state.Remove(unit);
            state.TotalDecommissioned++;
            context.Counters.Increment(LogisticsCounters.FleetDecommissioned);
            Routine(context, "BAJA DEL VEHÍCULO " + unit.Callsign + " (" + unit.Definition.Name + ") CON "
                + unit.Odometer.ToString("0", CultureInfo.InvariantCulture) + " KM Y CHASIS AL " + FleetSystem.Percent(unit.Condition)
                + ". EL DESGUACE RECUPERA: " + Describe(economy, salvage) + drained);
            return FleetOrderResult.Done;
        }
    }
}
