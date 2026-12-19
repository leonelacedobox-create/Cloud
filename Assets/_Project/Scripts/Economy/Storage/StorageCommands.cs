using Retaguardia.Core.Commands;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Items;

namespace Retaguardia.Economy.Storage
{
    /// <summary>Orden de Intendencia: fija o retira el límite de stock de un artículo en una ubicación.</summary>
    public sealed class SetStockLimitCommand : ISimCommand
    {
        public SetStockLimitCommand(string locationId, string itemKey, double limit)
        {
            LocationId = Guard.NotNullOrWhiteSpace(locationId, nameof(locationId));
            ItemKey = Guard.NotNullOrWhiteSpace(itemKey, nameof(itemKey));
            LimitValue = limit;
        }

        public string LocationId { get; }

        public string ItemKey { get; }

        /// <summary>Límite pedido; negativo o +∞ lo retira.</summary>
        public double LimitValue { get; }

        public string Name => "LÍMITE DE STOCK";

        public bool Succeeded { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            EconomyState economy = context.Services.Get<EconomyState>();
            Stockpile stock;
            ItemId item;
            if (!economy.TryGetLocation(LocationId, out stock) || !economy.Catalog.TryGet(ItemKey, out item)) return;
            stock.SetLimit(item, LimitValue);
            Succeeded = true;
            ItemDefinition def = economy.Catalog[item];
            string unit = def.Unit.Length > 0 ? " " + def.Unit.ToUpperInvariant() : string.Empty;
            context.Log.Routine(LogChannel.Logistics, EconomySystem.QuartermasterCallsign, stock.HasLimit(item)
                ? "LÍMITE DE STOCK DE " + def.Name + " FIJADO EN " + NumberFormatter.Format(stock.Limit(item)) + unit + " (" + stock.DisplayName + ")"
                : "LÍMITE DE STOCK DE " + def.Name + " RETIRADO (" + stock.DisplayName + ")");
        }
    }

    /// <summary>Orden de Intendencia: cambia la prioridad de llenado de un artículo en su depósito.</summary>
    public sealed class SetFillPriorityCommand : ISimCommand
    {
        public SetFillPriorityCommand(string locationId, string itemKey, FillPriority priority)
        {
            LocationId = Guard.NotNullOrWhiteSpace(locationId, nameof(locationId));
            ItemKey = Guard.NotNullOrWhiteSpace(itemKey, nameof(itemKey));
            Priority = priority;
        }

        public string LocationId { get; }

        public string ItemKey { get; }

        public FillPriority Priority { get; }

        public string Name => "PRIORIDAD DE LLENADO";

        public bool Succeeded { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            StorageState storage = context.Services.Get<StorageState>();
            StorageLayout layout = storage.LayoutOf(LocationId);
            ItemId item;
            if (layout == null || !layout.Stock.Catalog.TryGet(ItemKey, out item) || layout.FacilityOf(item) == null) return;
            if (layout.PriorityOf(item) == Priority)
            {
                Succeeded = true;
                return;
            }

            layout.SetPriority(item, Priority);
            Succeeded = true;
            context.Log.Routine(LogChannel.Logistics, EconomySystem.QuartermasterCallsign, "PRIORIDAD DE LLENADO DE " + layout.Stock.Catalog[item].Name
                + ": " + Priority.ToLabel() + " (" + layout.FacilityOf(item).Name + ", HASTA EL " + (Priority.Ceiling() * 100).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "%)");
        }
    }
}
