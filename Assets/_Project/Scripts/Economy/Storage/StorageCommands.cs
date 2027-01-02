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

        public string Name => "LÍMITE DE EXISTENCIAS";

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
                ? "LÍMITE DE EXISTENCIAS DE " + def.Name + " FIJADO EN " + NumberFormatter.Format(stock.Limit(item)) + unit + " (" + stock.DisplayName + ")"
                : "LÍMITE DE EXISTENCIAS DE " + def.Name + " RETIRADO (" + stock.DisplayName + ")");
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
                + ": " + Priority.ToLabel() + " (" + layout.FacilityOf(item).Name + ", HASTA EL " + (Priority.Ceiling() * 100).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " %)");
        }
    }

    /// <summary>Resultado de una orden de sección de depósito.</summary>
    public enum SectionResult
    {
        /// <summary>Ubicación, artículo o depósito sin capacidad compartida: orden sin efecto.</summary>
        Invalid = 0,

        /// <summary>La sección ya tenía ese tamaño.</summary>
        NoChange = 1,

        Done = 2,

        /// <summary>Concedida, recortada a lo que dejan libre las demás secciones (el 10 % queda común).</summary>
        Clipped = 3,
    }

    /// <summary>
    /// Orden de Intendencia (0.0.19): reserva al artículo una SECCIÓN de su depósito, en pasos
    /// del 5 % de la capacidad (0 la suprime). Lo que el artículo ocupa dentro de su sección no
    /// compite con los demás; las secciones de un depósito no pasan del 90 %. No retira nada:
    /// si la zona común queda por encima de su capacidad, se vacía con las salidas.
    /// </summary>
    public sealed class SetStorageSectionCommand : ISimCommand
    {
        public SetStorageSectionCommand(string locationId, string itemKey, double fraction)
        {
            LocationId = Guard.NotNullOrWhiteSpace(locationId, nameof(locationId));
            ItemKey = Guard.NotNullOrWhiteSpace(itemKey, nameof(itemKey));
            Fraction = fraction;
        }

        public string LocationId { get; }

        public string ItemKey { get; }

        public double Fraction { get; }

        public string Name => "SECCIÓN DE DEPÓSITO";

        public SectionResult Result { get; private set; }

        /// <summary>Fracción concedida.</summary>
        public double Granted { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            StorageState storage = context.Services.Get<StorageState>();
            StorageLayout layout = storage.LayoutOf(LocationId);
            ItemId item;
            Facility facility;
            if (layout == null || double.IsNaN(Fraction) || !layout.Stock.Catalog.TryGet(ItemKey, out item)
                || (facility = layout.FacilityOf(item)) == null || facility.Unlimited)
            {
                Result = SectionResult.Invalid;
                return;
            }

            double step = Facility.SectionStep;
            double wanted = System.Math.Round(System.Math.Min(1, System.Math.Max(0, Fraction)) / step) * step;
            double granted = System.Math.Min(wanted, facility.MaxSectionFor(item));
            double current = facility.SectionOf(item);
            Granted = granted;
            bool clipped = granted < wanted - 1e-9;
            if (System.Math.Abs(granted - current) < 1e-9)
            {
                Result = clipped ? SectionResult.Clipped : SectionResult.NoChange;
                return;
            }

            layout.SetSection(item, granted);
            Result = clipped ? SectionResult.Clipped : SectionResult.Done;
            string name = layout.Stock.Catalog[item].Name;
            string common = " ZONA COMÚN " + Pct(1 - facility.TotalReserved) + ".";
            string text;
            if (granted <= 0)
            {
                text = facility.Name + ": SECCIÓN DE " + name + " SUPRIMIDA." + common;
            }
            else
            {
                text = facility.Name + ": SECCIÓN RESERVADA PARA " + name + " AL " + Pct(granted) + " ("
                    + NumberFormatter.Format(granted * facility.Capacity) + " " + facility.Definition.MeasureUnit + ")." + common;
                if (clipped) text += " RECORTADA: EL " + Pct(1 - Facility.MaxReserved) + " DEL DEPÓSITO QUEDA COMO ZONA COMÚN";
            }

            context.Log.Routine(LogChannel.Logistics, EconomySystem.QuartermasterCallsign, text.TrimEnd('.'));
        }

        private static string Pct(double fraction) => (fraction * 100).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " %";
    }
}
