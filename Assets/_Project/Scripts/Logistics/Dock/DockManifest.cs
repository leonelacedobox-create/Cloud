using System;
using System.Globalization;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Storage;
using Retaguardia.Core.Text;

namespace Retaguardia.Logistics.Dock
{
    /// <summary>
    /// Manifiesto de carga del muelle: palés cargados, masa, posiciones ocupadas y cuántos
    /// vehículos de un tipo harían falta para expedirlo todo (lo que limite antes: posiciones de
    /// caja o carga útil). Cálculo puro sobre existencias; base de la expedición de convoyes.
    /// </summary>
    public readonly struct DockManifest
    {
        public DockManifest(int pallets, double massKg, double positions, double capacity, double boxes)
        {
            Pallets = pallets;
            MassKg = massKg;
            Positions = positions;
            Capacity = capacity;
            Boxes = boxes;
        }

        /// <summary>Palés cargados en muelle.</summary>
        public int Pallets { get; }

        /// <summary>Masa de la carga paletizada.</summary>
        public double MassKg { get; }

        /// <summary>Posiciones ocupadas (palés cargados y pilas de vacíos).</summary>
        public double Positions { get; }

        /// <summary>Posiciones del muelle.</summary>
        public double Capacity { get; }

        /// <summary>Cajas cerradas sobre palé.</summary>
        public double Boxes { get; }

        public static DockManifest Of(Stockpile stock, DockState state)
        {
            int pallets = 0;
            double mass = 0, boxes = 0;
            ItemCatalog catalog = stock.Catalog;
            for (int i = 0; i < state.Rules.Count; i++)
            {
                PalletRule rule = state.Rules[i];
                double n = Math.Floor(stock.Get(rule.Pallet) + 1e-9);
                pallets += (int)n;
                mass += n * catalog[rule.Pallet].UnitMassKg;
                boxes += n * rule.BoxesPerPallet;
            }

            double positions = 0, capacity = 0;
            if (state.Rules.Count > 0 && stock.Layout != null)
            {
                Facility dock = stock.Layout.FacilityOf(state.Rules[0].Pallet);
                if (dock != null)
                {
                    positions = dock.Used;
                    capacity = dock.Capacity;
                }
            }

            return new DockManifest(pallets, mass, positions, capacity, boxes);
        }

        /// <summary>Vehículos del tipo necesarios para la carga completa (0 sin carga).</summary>
        public int LoadsFor(VehicleDefinition vehicle)
        {
            if (Pallets <= 0 || vehicle == null || vehicle.CargoSlots <= 0 || vehicle.PayloadKg <= 0) return 0;
            double bySlots = Pallets / (double)vehicle.CargoSlots;
            double byMass = MassKg / vehicle.PayloadKg;
            return (int)Math.Ceiling(Math.Max(bySlots, byMass) - 1e-9);
        }

        /// <summary>Palés que admite un vehículo del tipo con la masa media de la carga.</summary>
        public int PalletsPerVehicle(VehicleDefinition vehicle)
        {
            if (vehicle == null || vehicle.CargoSlots <= 0) return 0;
            if (Pallets <= 0) return vehicle.CargoSlots;
            double mean = MassKg / Pallets;
            return mean <= 0 ? vehicle.CargoSlots : Math.Min(vehicle.CargoSlots, (int)Math.Floor(vehicle.PayloadKg / mean + 1e-9));
        }

        public static string Tonnes(double kg) => (kg / 1000.0).ToString("0.0", CultureInfo.InvariantCulture);

        /// <summary>El mismo texto que <see cref="Tonnes"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.82).</summary>
        public static TextComposer AddTonnes(TextComposer into, double kg) => into.Add(kg / 1000.0, "0.0");
    }
}
