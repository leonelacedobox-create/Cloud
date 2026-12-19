using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Logistics.Convoys
{
    /// <summary>Resultado de una orden al centro de convoyes.</summary>
    public enum ConvoyOrderResult
    {
        /// <summary>Sector, unidad o artículo inexistente.</summary>
        Invalid = 0,

        /// <summary>Centro de control de rutas o parque móvil sin constituir.</summary>
        Locked = 1,

        /// <summary>Sin vehículos asignados.</summary>
        NoUnits = 2,

        /// <summary>Alguna unidad no está lista (fuera del parque, sin depósito o con el chasis fuera de servicio).</summary>
        UnitNotReady = 3,

        /// <summary>Unidad aérea: sale por el puente aéreo (0.0.34), no en convoy.</summary>
        Airborne = 4,

        /// <summary>Sin carga.</summary>
        NoCargo = 5,

        /// <summary>Existencias insuficientes en Base Central.</summary>
        NoStock = 6,

        /// <summary>La carga no cabe en los vehículos asignados.</summary>
        NoLift = 7,

        /// <summary>Sin ruta transitable hasta el puesto avanzado.</summary>
        NoRoute = 8,

        /// <summary>Alguna unidad no tiene autonomía para ida y vuelta con margen.</summary>
        NoRange = 9,

        /// <summary>Demasiados convoyes en marcha.</summary>
        TooMany = 10,

        NoChange = 11,

        Done = 12,

        /// <summary>Artículo sin embalaje de convoy (0.0.29).</summary>
        NotCargo = 13,

        /// <summary>Manifiesto sin líneas libres.</summary>
        ManifestFull = 14,
    }

    /// <summary>Texto de mando de los resultados de las órdenes de convoy.</summary>
    public static class ConvoyOrderResults
    {
        public static string Label(ConvoyOrderResult result)
        {
            switch (result)
            {
                case ConvoyOrderResult.Locked: return "CENTRO DE CONVOYES SIN CONSTITUIR";
                case ConvoyOrderResult.NoUnits: return "SIN VEHÍCULOS LISTOS";
                case ConvoyOrderResult.UnitNotReady: return "UNIDAD NO LISTA";
                case ConvoyOrderResult.Airborne: return "UNIDAD AÉREA";
                case ConvoyOrderResult.NoCargo: return "SIN CARGA";
                case ConvoyOrderResult.NoStock: return "EXISTENCIAS INSUFICIENTES";
                case ConvoyOrderResult.NoLift: return "LA CARGA NO CABE";
                case ConvoyOrderResult.NoRoute: return "SIN RUTA TERRESTRE";
                case ConvoyOrderResult.NoRange: return "AUTONOMÍA INSUFICIENTE";
                case ConvoyOrderResult.TooMany: return "DEMASIADOS CONVOYES EN MARCHA";
                case ConvoyOrderResult.NoChange: return "SIN CAMBIOS";
                case ConvoyOrderResult.Done: return "CUMPLIDA";
                case ConvoyOrderResult.NotCargo: return "ARTÍCULO NO TRANSPORTABLE EN CONVOY";
                case ConvoyOrderResult.ManifestFull: return "MANIFIESTO COMPLETO";
                default: return "ORDEN NO VÁLIDA";
            }
        }
    }

    /// <summary>
    /// Despacha un convoy de Base Central al puesto avanzado de un sector con las unidades y la
    /// carga indicadas. Comprueba unidades listas, existencias, reparto de la carga, ruta
    /// transitable y autonomía de ida y vuelta con margen; retira la carga del muelle o del
    /// parque de combustibles y reserva las unidades. Con <see cref="AutoEscort"/> (0.0.31) añade
    /// las escoltas que pida la política del centro según el riesgo del itinerario.
    /// </summary>
    public sealed class DispatchConvoyCommand : ISimCommand
    {
        private readonly int[] _serials;
        private readonly (string Item, double Amount)[] _cargo;

        public DispatchConvoyCommand(string sectorId, IReadOnlyList<int> serials, IReadOnlyList<(string Item, double Amount)> cargo, bool autoEscort = false)
        {
            AutoEscort = autoEscort;
            SectorId = sectorId;
            _serials = new int[serials != null ? serials.Count : 0];
            for (int i = 0; i < _serials.Length; i++) _serials[i] = serials[i];
            _cargo = new (string, double)[cargo != null ? cargo.Count : 0];
            for (int i = 0; i < _cargo.Length; i++) _cargo[i] = cargo[i];
        }

        public string SectorId { get; }

        /// <summary>Aplica la política de escolta automática del centro de convoyes.</summary>
        public bool AutoEscort { get; }

        public string Name => "DESPACHO DE CONVOY";

        public ConvoyOrderResult Result { get; private set; }

        /// <summary>Número del convoy despachado (0 si se rechazó).</summary>
        public int Number { get; private set; }

        /// <summary>Motivo detallado si la carga no cabe ("CARGA ÚTIL AGOTADA: NO CABEN 800 L DE COMBUSTIBLE").</summary>
        public string Detail { get; private set; } = string.Empty;

        /// <summary>Escoltas añadidas por la política automática.</summary>
        public int AddedEscorts { get; private set; }

        /// <summary>Riesgo de contacto de ida y vuelta del itinerario en el despacho.</summary>
        public double Risk { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            Result = Apply(context);
        }

        private ConvoyOrderResult Apply(SimulationContext context)
        {
            ConvoyState state;
            FleetState fleet;
            RouteNetworkState network;
            EconomyState economy;
            if (!context.Services.TryGet(out state) || !context.Services.TryGet(out fleet) || !context.Services.TryGet(out network)
                || !context.Services.TryGet(out economy) || !network.HasNetwork)
            {
                return ConvoyOrderResult.Invalid;
            }

            if (!ConvoySystem.IsUnlocked(context, fleet)) return ConvoyOrderResult.Locked;
            SectorDefinition sector;
            if (string.IsNullOrEmpty(SectorId) || !state.Catalog.Sectors.TryGet(SectorId, out sector)) return ConvoyOrderResult.Invalid;
            RouteNodeDefinition outpost = state.Catalog.OutpostOf(sector);
            if (outpost == null) return ConvoyOrderResult.Invalid;
            if (state.Convoys.Count >= ConvoyState.MaxConvoys) return ConvoyOrderResult.TooMany;
            if (_serials.Length == 0) return ConvoyOrderResult.NoUnits;
            var units = new List<FleetUnit>(_serials.Length);
            for (int i = 0; i < _serials.Length; i++)
            {
                FleetUnit u = fleet.Unit(_serials[i]);
                if (u == null || units.Contains(u)) return ConvoyOrderResult.Invalid;
                if (u.Definition.Airborne) return ConvoyOrderResult.Airborne;
                if (!u.Ready) return ConvoyOrderResult.UnitNotReady;
                units.Add(u);
            }

            ItemCatalog items = economy.Catalog;
            var loads = new List<ConvoyLoad>(_cargo.Length);
            for (int i = 0; i < _cargo.Length; i++)
            {
                ItemId item;
                if (string.IsNullOrEmpty(_cargo[i].Item) || !items.TryGet(_cargo[i].Item, out item)) return ConvoyOrderResult.Invalid;
                double amount = _cargo[i].Amount;
                if (double.IsNaN(amount) || double.IsInfinity(amount) || amount < 0) return ConvoyOrderResult.Invalid;
                if (amount <= 0) continue;
                if (state.Catalog.CargoOf(item) == null)
                {
                    Detail = "SIN EMBALAJE DE CONVOY: " + items[item].Name;
                    return ConvoyOrderResult.NotCargo;
                }

                bool merged = false;
                for (int k = 0; k < loads.Count; k++)
                {
                    if (loads[k].Item.Index != item.Index) continue;
                    loads[k] = new ConvoyLoad(item, loads[k].Amount + amount);
                    merged = true;
                }

                if (!merged) loads.Add(new ConvoyLoad(item, amount));
            }

            if (loads.Count == 0) return ConvoyOrderResult.NoCargo;
            Stockpile stock = economy.Base;
            for (int i = 0; i < loads.Count; i++)
            {
                if (!stock.Has(loads[i].Item, loads[i].Amount)) return ConvoyOrderResult.NoStock;
            }

            LoadPlan plan = ConvoyPlanner.Allocate(state.Catalog, units, loads);
            if (!plan.Fits)
            {
                Detail = ConvoyPlanner.ShortfallText(state.Catalog, plan, loads);
                return plan.Shortfall == CargoShortfall.NotCargo ? ConvoyOrderResult.NotCargo : plan.Shortfall == CargoShortfall.Fractional ? ConvoyOrderResult.Invalid : ConvoyOrderResult.NoLift;
            }
            double speed = double.PositiveInfinity;
            for (int i = 0; i < units.Count; i++) speed = Math.Min(speed, units[i].Definition.SpeedKmh);
            RoutePlan route = RoutePlanner.Plan(network, network.Base, outpost, speed);
            if (!route.Reachable) return ConvoyOrderResult.NoRoute;
            double need = route.DistanceKm * 2 * ConvoyState.RangeMargin;
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i].RangeKm < need) return ConvoyOrderResult.NoRange;
            }

            Risk = ConvoyHazards.RoundTrip(ConvoyHazards.PathRisk(network, route.Legs));
            string escortNote = null;
            if (AutoEscort && (state.EscortPolicy == EscortPolicy.Always || (state.EscortPolicy == EscortPolicy.HighRisk && ConvoyHazards.HighRiskTrip(Risk))))
            {
                int have = 0;
                for (int i = 0; i < units.Count; i++)
                {
                    if (units[i].Definition.Escort != null && units[i].Armed) have++;
                }

                int want = state.EscortsPerConvoy - have;
                if (want > 0)
                {
                    List<FleetUnit> ready = ConvoyHazards.ReadyEscorts(fleet, need, Math.Max(0, context.Modifiers.Factor(StatKeys.EscortFirepower)));
                    var picked = new List<FleetUnit>();
                    for (int i = 0; i < ready.Count && picked.Count < want; i++)
                    {
                        if (!units.Contains(ready[i])) picked.Add(ready[i]);
                    }

                    double slowest = speed;
                    for (int i = 0; i < picked.Count; i++) slowest = Math.Min(slowest, picked[i].Definition.SpeedKmh);
                    if (picked.Count > 0 && slowest < speed - 1e-9)
                    {
                        // Una escolta más lenta marca la marcha: se replanea y se comprueba la autonomía.
                        RoutePlan slow = RoutePlanner.Plan(network, network.Base, outpost, slowest);
                        double slowNeed = slow.DistanceKm * 2 * ConvoyState.RangeMargin;
                        bool ok = slow.Reachable;
                        for (int i = 0; i < units.Count && ok; i++) ok = units[i].RangeKm >= slowNeed;
                        for (int i = 0; i < picked.Count && ok; i++) ok = picked[i].RangeKm >= slowNeed;
                        if (ok)
                        {
                            route = slow;
                            speed = slowest;
                        }
                        else
                        {
                            picked.Clear();
                        }
                    }

                    units.AddRange(picked);
                    AddedEscorts = picked.Count;
                    if (picked.Count < want)
                    {
                        escortNote = picked.Count == 0 && have == 0
                            ? "SALE SIN ESCOLTA: NINGUNA ESCOLTA LISTA (RIESGO " + FleetSystem.Percent(Risk) + ")"
                            : "ESCOLTA INCOMPLETA: " + (have + picked.Count) + " DE " + state.EscortsPerConvoy + " (RIESGO " + FleetSystem.Percent(Risk) + ")";
                    }
                }
            }

            for (int i = 0; i < loads.Count; i++) stock.Remove(loads[i].Item, loads[i].Amount);
            var serials = new int[units.Count];
            for (int i = 0; i < units.Count; i++) serials[i] = units[i].Serial;
            Convoy convoy = state.Open(sector, outpost, serials);
            for (int i = 0; i < units.Count; i++)
            {
                fleet.TryAssign(units[i], convoy.Label);
                convoy.UnitLoadKg[i] = i < plan.LoadKg.Length ? plan.LoadKg[i] : 0;
            }

            convoy.Cargo.AddRange(loads);
            convoy.Pallets = plan.Pallets;
            convoy.Liters = plan.Liters;
            convoy.MassKg = plan.MassKg;
            convoy.TareKg = plan.TareKg;
            convoy.Positions = plan.Positions;
            convoy.SpeedKmh = speed;
            convoy.HandlingMinutes = Math.Max(ConvoyState.MinHandlingMinutes, plan.HandlingMinutes);
            convoy.Phase = ConvoyPhase.Loading;
            convoy.PhaseMinutes = ConvoyState.FormMinutes + convoy.HandlingMinutes;
            convoy.At = network.Base;
            for (int i = 0; i < route.Legs.Count; i++) convoy.Path.Add(route.Legs[i]);
            Number = convoy.Number;
            context.Counters.Increment(LogisticsCounters.ConvoysDispatched);
            context.Log.Routine(LogChannel.Logistics, ConvoyState.Callsign, convoy.Label + " EN FORMACIÓN PARA " + sector.Name + " (" + sector.Callsign + "): "
                + ConvoySystem.UnitsText(fleet, convoy) + " · " + ConvoySystem.CargoText(state.Catalog, convoy) + " · SALIDA EN " + FleetSystem.Hours(convoy.PhaseMinutes)
                + " POR " + route.Path + ", " + route.DistanceKm.ToString("0", CultureInfo.InvariantCulture) + " KM" + ConvoySystem.EscortText(fleet, convoy));
            if (escortNote != null) context.Log.Priority(LogChannel.Logistics, ConvoyState.Callsign, convoy.Label + " A " + sector.Callsign + ": " + escortNote);
            return ConvoyOrderResult.Done;
        }
    }

    /// <summary>Tipo de convoy de las órdenes rápidas de despacho.</summary>
    public enum ConvoyKind
    {
        /// <summary>Palés cargados del muelle en vehículos de carga general.</summary>
        Pallets = 0,

        /// <summary>Gasóleo del parque de combustibles en cisternas.</summary>
        Fuel = 1,
    }

    /// <summary>
    /// Orden rápida de despacho: compone el convoy con la flota lista y las existencias del momento
    /// (palés del muelle repartidos por tipo hasta la carga fijada, o gasóleo hasta los litros por
    /// cisterna sin bajar de la reserva indicada) y lo despacha al puesto avanzado del sector.
    /// </summary>
    public sealed class QuickConvoyCommand : ISimCommand
    {
        public QuickConvoyCommand(string sectorId, ConvoyKind kind, double keepLiters = 0)
        {
            SectorId = sectorId;
            Kind = kind;
            KeepLiters = keepLiters;
        }

        public string SectorId { get; }

        public ConvoyKind Kind { get; }

        /// <summary>Litros que el despacho de combustible deja en Base Central.</summary>
        public double KeepLiters { get; }

        public string Name => "DESPACHO RÁPIDO DE CONVOY";

        public ConvoyOrderResult Result { get; private set; }

        public int Number { get; private set; }

        /// <summary>Escoltas añadidas por la política automática (0.0.31).</summary>
        public int AddedEscorts { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ConvoyState state;
            FleetState fleet;
            EconomyState economy;
            if (!context.Services.TryGet(out state) || !context.Services.TryGet(out fleet) || !context.Services.TryGet(out economy))
            {
                Result = ConvoyOrderResult.Invalid;
                return;
            }

            if (!ConvoySystem.IsUnlocked(context, fleet))
            {
                Result = ConvoyOrderResult.Locked;
                return;
            }

            var serials = new List<int>();
            var cargo = new List<ConvoyLoad>();
            Stockpile stock = economy.Base;
            if (Kind == ConvoyKind.Fuel)
            {
                if (!fleet.HasFuelItem)
                {
                    Result = ConvoyOrderResult.Invalid;
                    return;
                }

                if (!AnyReady(fleet, CargoRestriction.LiquidOnly))
                {
                    Result = ConvoyOrderResult.NoUnits;
                    return;
                }

                double keep = double.IsNaN(KeepLiters) ? 0 : Math.Max(0, KeepLiters);
                if (ConvoyPlanner.ComposeFuel(fleet, stock.Get(fleet.FuelItem) - keep, fleet.FuelItem, state.LitersPerTanker, serials, cargo) <= 0)
                {
                    Result = ConvoyOrderResult.NoStock;
                    return;
                }
            }
            else
            {
                if (!AnyReady(fleet, CargoRestriction.General))
                {
                    Result = ConvoyOrderResult.NoUnits;
                    return;
                }

                DockState dock;
                context.Services.TryGet(out dock);
                if (ConvoyPlanner.ComposePallets(state.Catalog, fleet, stock, dock, state.PalletsPerConvoy, serials, cargo) <= 0)
                {
                    Result = ConvoyOrderResult.NoStock;
                    return;
                }
            }

            var lines = new (string, double)[cargo.Count];
            for (int i = 0; i < cargo.Count; i++) lines[i] = (economy.Catalog.KeyOf(cargo[i].Item), cargo[i].Amount);
            var dispatch = new DispatchConvoyCommand(SectorId, serials, lines, true);
            dispatch.Execute(context, tick);
            Result = dispatch.Result;
            Number = dispatch.Number;
            AddedEscorts = dispatch.AddedEscorts;
        }

        private static bool AnyReady(FleetState fleet, CargoRestriction cargo)
        {
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                FleetUnit u = fleet.Units[i];
                if (u.Ready && !u.Definition.Airborne && u.Definition.Cargo == cargo) return true;
            }

            return false;
        }
    }

    /// <summary>Fija la carga de las órdenes rápidas de despacho: palés por convoy y litros por cisterna.</summary>
    public sealed class SetConvoyLoadCommand : ISimCommand
    {
        public SetConvoyLoadCommand(int pallets, double liters)
        {
            Pallets = pallets;
            Liters = liters;
        }

        public int Pallets { get; }

        public double Liters { get; }

        public string Name => "CARGA DE CONVOY";

        public ConvoyOrderResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ConvoyState state;
            if (!context.Services.TryGet(out state) || double.IsNaN(Liters))
            {
                Result = ConvoyOrderResult.Invalid;
                return;
            }

            int pallets = Math.Max(1, Math.Min(ConvoyState.MaxPallets, Pallets));
            double liters = Math.Max(ConvoyState.LitersStep, Math.Min(ConvoyState.MaxLiters, Math.Round(Liters / ConvoyState.LitersStep) * ConvoyState.LitersStep));
            if (pallets == state.PalletsPerConvoy && Math.Abs(liters - state.LitersPerTanker) < 1e-9)
            {
                Result = ConvoyOrderResult.NoChange;
                return;
            }

            state.PalletsPerConvoy = pallets;
            state.LitersPerTanker = liters;
            state.Touch();
            Result = ConvoyOrderResult.Done;
        }
    }

    /// <summary>
    /// Fija la cantidad de un artículo en el manifiesto de carga (0 retira la línea). Solo artículos
    /// con embalaje de convoy; las unidades enteras se redondean y el máximo por línea es
    /// <see cref="ConvoyState.MaxManifestAmount"/>.
    /// </summary>
    public sealed class SetManifestLineCommand : ISimCommand
    {
        public SetManifestLineCommand(string item, double amount)
        {
            Item = item;
            Amount = amount;
        }

        public string Item { get; }

        public double Amount { get; }

        public string Name => "LÍNEA DE MANIFIESTO";

        public ConvoyOrderResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ConvoyState state;
            ItemId item;
            if (!context.Services.TryGet(out state) || string.IsNullOrEmpty(Item) || !state.Catalog.Items.TryGet(Item, out item)
                || double.IsNaN(Amount) || double.IsInfinity(Amount) || Amount < 0)
            {
                Result = ConvoyOrderResult.Invalid;
                return;
            }

            CargoDefinition rule = state.Catalog.CargoOf(item);
            if (rule == null)
            {
                Result = ConvoyOrderResult.NotCargo;
                return;
            }

            double amount = Math.Min(ConvoyState.MaxManifestAmount, rule.Discrete ? Math.Round(Amount) : Math.Round(Amount * 10) / 10);
            if (Math.Abs(amount - state.ManifestAmount(item)) < 1e-9)
            {
                Result = ConvoyOrderResult.NoChange;
                return;
            }

            Result = state.SetManifest(item, amount) ? ConvoyOrderResult.Done : ConvoyOrderResult.ManifestFull;
        }
    }

    /// <summary>Vacía el manifiesto de carga.</summary>
    public sealed class ClearManifestCommand : ISimCommand
    {
        public string Name => "MANIFIESTO EN BLANCO";

        public ConvoyOrderResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ConvoyState state;
            if (!context.Services.TryGet(out state))
            {
                Result = ConvoyOrderResult.Invalid;
                return;
            }

            if (state.Manifest.Count == 0)
            {
                Result = ConvoyOrderResult.NoChange;
                return;
            }

            state.Manifest.Clear();
            state.Touch();
            Result = ConvoyOrderResult.Done;
        }
    }

    /// <summary>
    /// Despacha el manifiesto de carga al puesto avanzado de un sector: exige existencias de todas
    /// las líneas, compone los vehículos listos que hagan falta (cisternas para el líquido y de
    /// carga general de más a menos posiciones, sin sobrantes) y despacha el convoy.
    /// </summary>
    public sealed class ManifestConvoyCommand : ISimCommand
    {
        public ManifestConvoyCommand(string sectorId)
        {
            SectorId = sectorId;
        }

        public string SectorId { get; }

        public string Name => "DESPACHO DE MANIFIESTO";

        public ConvoyOrderResult Result { get; private set; }

        public int Number { get; private set; }

        public string Detail { get; private set; } = string.Empty;

        /// <summary>Escoltas añadidas por la política automática (0.0.31).</summary>
        public int AddedEscorts { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ConvoyState state;
            FleetState fleet;
            EconomyState economy;
            if (!context.Services.TryGet(out state) || !context.Services.TryGet(out fleet) || !context.Services.TryGet(out economy))
            {
                Result = ConvoyOrderResult.Invalid;
                return;
            }

            if (!ConvoySystem.IsUnlocked(context, fleet))
            {
                Result = ConvoyOrderResult.Locked;
                return;
            }

            if (state.Manifest.Count == 0)
            {
                Result = ConvoyOrderResult.NoCargo;
                return;
            }

            Stockpile stock = economy.Base;
            for (int i = 0; i < state.Manifest.Count; i++)
            {
                if (stock.Has(state.Manifest[i].Item, state.Manifest[i].Amount)) continue;
                Detail = "FALTAN " + ConvoyPlanner.AmountText(state.Catalog, state.Manifest[i].Item, state.Manifest[i].Amount - stock.Get(state.Manifest[i].Item));
                Result = ConvoyOrderResult.NoStock;
                return;
            }

            var units = new List<FleetUnit>();
            LoadPlan plan = ConvoyPlanner.ComposeManifest(state.Catalog, fleet, state.Manifest, units);
            if (plan == null)
            {
                Result = ConvoyOrderResult.NoUnits;
                return;
            }

            if (!plan.Fits)
            {
                Detail = ConvoyPlanner.ShortfallText(state.Catalog, plan, state.Manifest);
                Result = plan.Shortfall == CargoShortfall.NotCargo ? ConvoyOrderResult.NotCargo : ConvoyOrderResult.NoLift;
                return;
            }

            var serials = new int[units.Count];
            for (int i = 0; i < units.Count; i++) serials[i] = units[i].Serial;
            var lines = new (string, double)[state.Manifest.Count];
            for (int i = 0; i < lines.Length; i++) lines[i] = (economy.Catalog.KeyOf(state.Manifest[i].Item), state.Manifest[i].Amount);
            var dispatch = new DispatchConvoyCommand(SectorId, serials, lines, true);
            dispatch.Execute(context, tick);
            Result = dispatch.Result;
            Number = dispatch.Number;
            AddedEscorts = dispatch.AddedEscorts;
            Detail = dispatch.Detail;
        }
    }

    /// <summary>
    /// Fija la política de escolta automática del centro de convoyes (0.0.31): nunca, con riesgo
    /// alto (ida y vuelta ≥ <see cref="ConvoyHazards.HighRisk"/>) o siempre, y las escoltas que
    /// asigna a cada convoy (1–<see cref="ConvoyState.MaxEscorts"/>).
    /// </summary>
    public sealed class SetEscortPolicyCommand : ISimCommand
    {
        public SetEscortPolicyCommand(EscortPolicy policy, int escorts)
        {
            Policy = policy;
            Escorts = escorts;
        }

        public EscortPolicy Policy { get; }

        public int Escorts { get; }

        public string Name => "POLÍTICA DE ESCOLTA";

        public ConvoyOrderResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ConvoyState state;
            if (!context.Services.TryGet(out state) || Policy < EscortPolicy.Never || Policy > EscortPolicy.Always)
            {
                Result = ConvoyOrderResult.Invalid;
                return;
            }

            int escorts = Math.Max(1, Math.Min(ConvoyState.MaxEscorts, Escorts));
            if (Policy == state.EscortPolicy && escorts == state.EscortsPerConvoy)
            {
                Result = ConvoyOrderResult.NoChange;
                return;
            }

            state.EscortPolicy = Policy;
            state.EscortsPerConvoy = escorts;
            state.Touch();
            context.Log.Routine(LogChannel.Logistics, ConvoyState.Callsign, "POLÍTICA DE ESCOLTA: " + ConvoySystem.PolicyText(Policy, escorts));
            Result = ConvoyOrderResult.Done;
        }
    }
}
