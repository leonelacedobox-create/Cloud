using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Fleet;

namespace Retaguardia.Logistics.Convoys
{
    /// <summary>Reparto de la carga de un convoy entre sus vehículos.</summary>
    public sealed class LoadPlan
    {
        internal LoadPlan(int units)
        {
            LoadKg = new double[units];
            PalletsOn = new int[units];
            LitersOn = new double[units];
        }

        /// <summary>Masa cargada por vehículo.</summary>
        public double[] LoadKg { get; }

        /// <summary>Palés por vehículo.</summary>
        public int[] PalletsOn { get; }

        /// <summary>Litros por cisterna.</summary>
        public double[] LitersOn { get; }

        public bool Fits { get; internal set; }

        public double Pallets { get; internal set; }

        public double Liters { get; internal set; }

        public double MassKg { get; internal set; }

        /// <summary>Minutos de carga (o descarga) del vehículo más cargado: cargan en paralelo.</summary>
        public double HandlingMinutes
        {
            get
            {
                double max = 0;
                for (int i = 0; i < PalletsOn.Length; i++)
                {
                    max = Math.Max(max, Math.Max(PalletsOn[i] * ConvoyState.PalletMinutes, LitersOn[i] / ConvoyState.PumpLitersPerMinute));
                }

                return Math.Ceiling(max - 1e-9);
            }
        }
    }

    /// <summary>
    /// Carga de convoyes (0.0.28): reparte palés (una posición y su masa cada uno) entre los
    /// vehículos de carga general y combustible entre las cisternas, y compone convoyes para las
    /// órdenes rápidas de despacho con la flota lista. Cálculo puro y determinista.
    /// </summary>
    public static class ConvoyPlanner
    {
        /// <summary>Densidad del gasóleo (kg/L) para la masa de la carga de las cisternas.</summary>
        public const double FuelDensity = 0.85;

        /// <summary>Regla de paletizado del palé (null si el artículo no es un palé cargado).</summary>
        public static PalletRule RuleOf(DockState dock, ItemId item) => dock?.RuleForPallet(item);

        /// <summary>
        /// Reparte la carga entre los vehículos por primer hueco: palés en vehículos de carga
        /// general (posiciones y carga útil), combustible en cisternas (litros = carga útil). Otros
        /// artículos no se admiten hasta la carga mixta (0.0.29).
        /// </summary>
        public static LoadPlan Allocate(ItemCatalog items, DockState dock, IReadOnlyList<FleetUnit> units, IReadOnlyList<ConvoyLoad> cargo, ItemId fuel, bool hasFuel)
        {
            var plan = new LoadPlan(units.Count);
            plan.Fits = true;
            for (int c = 0; c < cargo.Count && plan.Fits; c++)
            {
                ConvoyLoad line = cargo[c];
                if (hasFuel && line.Item.Index == fuel.Index)
                {
                    double left = line.Amount;
                    for (int u = 0; u < units.Count && left > 1e-9; u++)
                    {
                        VehicleDefinition def = units[u].Definition;
                        if (def.Cargo != CargoRestriction.LiquidOnly) continue;
                        double room = def.PayloadKg - plan.LitersOn[u];
                        if (room <= 1e-9) continue;
                        double put = Math.Min(room, left);
                        plan.LitersOn[u] += put;
                        plan.LoadKg[u] += put * FuelDensity;
                        left -= put;
                    }

                    plan.Liters += line.Amount - Math.Max(0, left);
                    plan.MassKg += (line.Amount - Math.Max(0, left)) * FuelDensity;
                    if (left > 1e-9) plan.Fits = false;
                    continue;
                }

                PalletRule rule = RuleOf(dock, line.Item);
                if (rule == null || Math.Abs(line.Amount - Math.Round(line.Amount)) > 1e-9)
                {
                    plan.Fits = false;
                    break;
                }

                double mass = items[line.Item].UnitMassKg;
                int count = (int)Math.Round(line.Amount);
                for (int p = 0; p < count; p++)
                {
                    bool placed = false;
                    for (int u = 0; u < units.Count; u++)
                    {
                        VehicleDefinition def = units[u].Definition;
                        if (def.Cargo != CargoRestriction.General || def.Airborne) continue;
                        if (plan.PalletsOn[u] >= def.CargoSlots || plan.LoadKg[u] + mass > def.PayloadKg + 1e-9) continue;
                        plan.PalletsOn[u]++;
                        plan.LoadKg[u] += mass;
                        plan.Pallets++;
                        plan.MassKg += mass;
                        placed = true;
                        break;
                    }

                    if (!placed)
                    {
                        plan.Fits = false;
                        break;
                    }
                }
            }

            return plan;
        }

        /// <summary>
        /// Compone un convoy de palés: hasta <paramref name="wanted"/> palés del muelle repartidos
        /// por turno entre los tipos con existencias, y los vehículos de carga general listos (de
        /// más a menos posiciones) que hagan falta. Si la flota lista no basta, lleva lo que quepa.
        /// Devuelve los palés compuestos (0 sin carga o sin vehículos).
        /// </summary>
        public static int ComposePallets(FleetState fleet, Stockpile stock, DockState dock, int wanted, List<int> serials, List<ConvoyLoad> cargo)
        {
            serials.Clear();
            cargo.Clear();
            if (fleet == null || stock == null || dock == null || wanted <= 0) return 0;
            var candidates = new List<FleetUnit>();
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                FleetUnit u = fleet.Units[i];
                if (u.Ready && !u.Definition.Airborne && u.Definition.Cargo == CargoRestriction.General) candidates.Add(u);
            }

            candidates.Sort((a, b) => a.Definition.CargoSlots != b.Definition.CargoSlots ? b.Definition.CargoSlots.CompareTo(a.Definition.CargoSlots) : a.Serial.CompareTo(b.Serial));
            int lift = 0;
            for (int i = 0; i < candidates.Count; i++) lift += candidates[i].Definition.CargoSlots;
            var available = new int[dock.Rules.Count];
            int total = 0;
            for (int r = 0; r < dock.Rules.Count; r++)
            {
                available[r] = (int)Math.Floor(stock.Get(dock.Rules[r].Pallet) + 1e-9);
                total += available[r];
            }

            int target = Math.Min(wanted, Math.Min(total, lift));
            var units = new List<FleetUnit>();
            ItemId none = default(ItemId);
            for (; target > 0; target--)
            {
                var take = new int[dock.Rules.Count];
                int picked = 0;
                while (picked < target)
                {
                    bool any = false;
                    for (int r = 0; r < dock.Rules.Count && picked < target; r++)
                    {
                        if (take[r] >= available[r]) continue;
                        take[r]++;
                        picked++;
                        any = true;
                    }

                    if (!any) break;
                }

                cargo.Clear();
                for (int r = 0; r < dock.Rules.Count; r++)
                {
                    if (take[r] > 0) cargo.Add(new ConvoyLoad(dock.Rules[r].Pallet, take[r]));
                }

                units.Clear();
                for (int i = 0; i < candidates.Count; i++)
                {
                    units.Add(candidates[i]);
                    if (Allocate(stock.Catalog, dock, units, cargo, none, false).Fits) break;
                }

                if (Allocate(stock.Catalog, dock, units, cargo, none, false).Fits)
                {
                    // Sobra un vehículo si sin él también cabe (empezando por el último añadido).
                    for (int i = units.Count - 1; i >= 0 && units.Count > 1; i--)
                    {
                        FleetUnit removed = units[i];
                        units.RemoveAt(i);
                        if (!Allocate(stock.Catalog, dock, units, cargo, none, false).Fits) units.Insert(i, removed);
                    }

                    for (int i = 0; i < units.Count; i++) serials.Add(units[i].Serial);
                    return target;
                }
            }

            cargo.Clear();
            return 0;
        }

        /// <summary>
        /// Compone un convoy de cisternas listas para llevar hasta <paramref name="liters"/> litros
        /// (limitados por las existencias y la capacidad de las cisternas). Devuelve los litros.
        /// </summary>
        public static double ComposeFuel(FleetState fleet, double available, ItemId fuel, double liters, List<int> serials, List<ConvoyLoad> cargo)
        {
            serials.Clear();
            cargo.Clear();
            if (fleet == null || liters <= 0 || available <= 0) return 0;
            double want = Math.Floor(Math.Min(liters, available));
            double room = 0;
            for (int i = 0; i < fleet.Units.Count && room < want; i++)
            {
                FleetUnit u = fleet.Units[i];
                if (!u.Ready || u.Definition.Cargo != CargoRestriction.LiquidOnly) continue;
                serials.Add(u.Serial);
                room += u.Definition.PayloadKg;
            }

            double load = Math.Floor(Math.Min(want, room));
            if (load <= 0)
            {
                serials.Clear();
                return 0;
            }

            cargo.Add(new ConvoyLoad(fuel, load));
            return load;
        }
    }
}
