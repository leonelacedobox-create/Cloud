using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Fleet;

namespace Retaguardia.Logistics.Depots
{
    /// <summary>Resultado de una orden de obra de depósito avanzado.</summary>
    public enum DepotOrderResult
    {
        /// <summary>Depósito inexistente.</summary>
        Invalid = 0,

        /// <summary>Obras de depósitos avanzados sin autorizar.</summary>
        Locked = 1,

        /// <summary>La obra ya está ordenada o terminada.</summary>
        AlreadyBuilt = 2,

        /// <summary>Material insuficiente en Base Central.</summary>
        NoMaterial = 3,

        Done = 4,
    }

    public static class DepotOrderResults
    {
        public static string Label(DepotOrderResult result)
        {
            switch (result)
            {
                case DepotOrderResult.Locked: return "OBRAS DE DEPÓSITOS AVANZADOS SIN AUTORIZAR";
                case DepotOrderResult.AlreadyBuilt: return "OBRA YA ORDENADA";
                case DepotOrderResult.NoMaterial: return "MATERIAL INSUFICIENTE";
                case DepotOrderResult.Done: return "CUMPLIDA";
                default: return "ORDEN NO VÁLIDA";
            }
        }
    }

    /// <summary>Tipo de vehículo de las órdenes de destacamento.</summary>
    public enum StationKind
    {
        /// <summary>Vehículo terrestre de carga general (camión, camioneta, blindado).</summary>
        Cargo = 0,

        /// <summary>Cisterna de combustible.</summary>
        Tanker = 1,

        /// <summary>Vehículo de escolta sin carga.</summary>
        Escort = 2,
    }

    /// <summary>
    /// Ordena la obra de un depósito avanzado (0.0.32): con la autorización concedida y el material
    /// del catálogo en Base Central, lo retira y la intendencia avanzada levanta el depósito en el
    /// plazo de obra.
    /// </summary>
    public sealed class BuildDepotCommand : ISimCommand
    {
        public BuildDepotCommand(string depot)
        {
            Depot = depot;
        }

        /// <summary>Clave del depósito, del nudo o indicativo.</summary>
        public string Depot { get; }

        public string Name => "OBRA DE DEPÓSITO AVANZADO";

        public DepotOrderResult Result { get; private set; }

        /// <summary>Material que falta ("FALTAN 120 CHATARRA").</summary>
        public string Detail { get; private set; } = string.Empty;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            Result = Apply(context);
        }

        private DepotOrderResult Apply(SimulationContext context)
        {
            DepotState state;
            EconomyState economy;
            if (!context.Services.TryGet(out state) || !context.Services.TryGet(out economy)) return DepotOrderResult.Invalid;
            ForwardDepot depot = state.Find(Depot);
            if (depot == null) return DepotOrderResult.Invalid;
            if (!DepotSystem.Authorized(context, depot.Definition)) return DepotOrderResult.Locked;
            if (depot.Status != DepotStatus.Planned) return DepotOrderResult.AlreadyBuilt;
            ItemBundle cost = depot.Definition.Cost;
            if (!economy.Base.TrySpend(cost))
            {
                Detail = "FALTAN " + Missing(economy, cost);
                return DepotOrderResult.NoMaterial;
            }

            depot.Status = DepotStatus.Building;
            depot.Remaining = depot.TotalMinutes;
            state.Touch();
            context.Log.Routine(LogChannel.Logistics, DepotState.Callsign, "OBRA ORDENADA: " + depot.Name + " EN " + depot.Callsign + ". MATERIAL ENTREGADO: "
                + cost.Describe(economy.Catalog) + ". PLAZO " + FleetSystem.Hours(depot.TotalMinutes) + ". GUARNICIÓN PREVISTA " + depot.Definition.Garrison
                + " VEHÍCULOS, SERVIRÁ A " + DepotState.ServedText(state.Catalog, depot.Node));
            return DepotOrderResult.Done;
        }

        /// <summary>
        /// Unidades enteras que faltan de la cantidad <c>a</c> (0 si alcanza): lo que muestra «FALTAN …» (0.0.91). En una
        /// lectura abierta de Base Central se anota esta vista, y el panel no recompone por cada unidad que se gaste.
        /// </summary>
        public static readonly StockView Shortfall = (have, amount, unused) =>
        {
            double gap = amount - have;
            return gap <= 1e-9 ? 0 : Math.Ceiling(gap - 1e-9);
        };

        /// <summary>"120 CHATARRA, 5 REPUESTOS": lo que falta en Base Central para el coste.</summary>
        public static string Missing(EconomyState economy, ItemBundle cost)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < cost.Count; i++)
            {
                // Si falta algo, al menos una unidad: 0 es que alcanza.
                double units = economy.Base.View(cost[i].Item, Shortfall, cost[i].Amount);
                if (units == 0) continue;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(units.ToString("0", CultureInfo.InvariantCulture)).Append(' ').Append(economy.Catalog[cost[i].Item].Name);
            }

            return sb.Length > 0 ? sb.ToString() : "NADA";
        }

        /// <summary><see cref="Missing"/> compuesto en <paramref name="into"/> (0.0.91).</summary>
        public static TextComposer AddMissing(TextComposer into, EconomyState economy, ItemBundle cost)
        {
            int start = into.Length;
            for (int i = 0; i < cost.Count; i++)
            {
                double units = economy.Base.View(cost[i].Item, Shortfall, cost[i].Amount);
                if (units == 0) continue;
                if (into.Length > start) into.Add(", ");
                into.Add(units, "0").Add(' ').Add(economy.Catalog[cost[i].Item].Name);
            }

            return into.Length > start ? into : into.Add("NADA");
        }
    }

    /// <summary>
    /// DESTACAR (0.0.32): traslada a un depósito avanzado operativo con guarnición libre la unidad
    /// lista de Base Central del tipo pedido (la indicada, o la de más capacidad y combustible) en
    /// un convoy de traslado sin carga. Al llegar queda destacada: sale, repone y vuelve allí.
    /// </summary>
    public sealed class StationUnitCommand : ISimCommand
    {
        public StationUnitCommand(string depot, StationKind kind, int serial = 0)
        {
            Depot = depot;
            Kind = kind;
            Serial = serial;
        }

        public string Depot { get; }

        public StationKind Kind { get; }

        /// <summary>Unidad pedida (0: la elige el parque).</summary>
        public int Serial { get; private set; }

        public string Name => "DESTACAMENTO A DEPÓSITO AVANZADO";

        public ConvoyOrderResult Result { get; private set; }

        public int Number { get; private set; }

        public string Detail { get; private set; } = string.Empty;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            DepotState state;
            FleetState fleet;
            if (!context.Services.TryGet(out state) || !context.Services.TryGet(out fleet))
            {
                Result = ConvoyOrderResult.Invalid;
                return;
            }

            ForwardDepot depot = state.Find(Depot);
            if (depot == null)
            {
                Result = ConvoyOrderResult.Invalid;
                return;
            }

            if (!depot.Operational)
            {
                Result = ConvoyOrderResult.DepotNotReady;
                return;
            }

            FleetUnit unit = Serial > 0 ? fleet.Unit(Serial) : Pick(fleet, null, Kind);
            if (unit == null)
            {
                Result = Serial > 0 ? ConvoyOrderResult.Invalid : ConvoyOrderResult.NoUnits;
                return;
            }

            Serial = unit.Serial;
            var dispatch = new DispatchConvoyCommand(null, depot.Node.Id, new[] { unit.Serial }, null, false, true);
            dispatch.Execute(context, tick);
            Result = dispatch.Result;
            Number = dispatch.Number;
            Detail = dispatch.Detail;
        }

        /// <summary>El tipo de vehículo responde a la clase de destacamento.</summary>
        public static bool Matches(VehicleDefinition def, StationKind kind)
        {
            if (def == null || def.Airborne) return false;
            switch (kind)
            {
                case StationKind.Tanker: return def.Cargo == CargoRestriction.LiquidOnly;
                case StationKind.Escort: return def.EscortOnly && def.Escort != null;
                default: return def.Cargo == CargoRestriction.General;
            }
        }

        /// <summary>
        /// Unidad lista con su parque en <paramref name="home"/> (Base Central con null) de la clase
        /// pedida: la de más carga útil (o potencia de fuego), después más combustible y menor registro.
        /// </summary>
        public static FleetUnit Pick(FleetState fleet, RouteNodeDefinition home, StationKind kind)
        {
            FleetUnit best = null;
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                FleetUnit u = fleet.Units[i];
                if (!u.Ready || !u.StationedAt(home) || !Matches(u.Definition, kind)) continue;
                if (best == null || Better(u, best)) best = u;
            }

            return best;
        }

        private static bool Better(FleetUnit a, FleetUnit b)
        {
            double ca = a.Definition.PayloadKg + (a.Definition.Escort != null ? a.Definition.Escort.Firepower * 1000 : 0);
            double cb = b.Definition.PayloadKg + (b.Definition.Escort != null ? b.Definition.Escort.Firepower * 1000 : 0);
            if (Math.Abs(ca - cb) > 1e-9) return ca > cb;
            if (Math.Abs(a.FuelFraction - b.FuelFraction) > 1e-9) return a.FuelFraction > b.FuelFraction;
            return a.Serial < b.Serial;
        }
    }

    /// <summary>
    /// REPLEGAR (0.0.32): devuelve a Base Central una unidad lista destacada en el depósito (la
    /// indicada, o la de la clase pedida) en un convoy de traslado sin carga.
    /// </summary>
    public sealed class WithdrawUnitCommand : ISimCommand
    {
        public WithdrawUnitCommand(string depot, StationKind kind, int serial = 0)
        {
            Depot = depot;
            Kind = kind;
            Serial = serial;
        }

        public string Depot { get; }

        public StationKind Kind { get; }

        public int Serial { get; private set; }

        public string Name => "REPLIEGUE A BASE CENTRAL";

        public ConvoyOrderResult Result { get; private set; }

        public int Number { get; private set; }

        public string Detail { get; private set; } = string.Empty;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            DepotState state;
            FleetState fleet;
            if (!context.Services.TryGet(out state) || !context.Services.TryGet(out fleet))
            {
                Result = ConvoyOrderResult.Invalid;
                return;
            }

            ForwardDepot depot = state.Find(Depot);
            if (depot == null)
            {
                Result = ConvoyOrderResult.Invalid;
                return;
            }

            if (!depot.Operational)
            {
                Result = ConvoyOrderResult.DepotNotReady;
                return;
            }

            FleetUnit unit = Serial > 0 ? fleet.Unit(Serial) : StationUnitCommand.Pick(fleet, depot.Node, Kind);
            if (unit == null)
            {
                Result = Serial > 0 ? ConvoyOrderResult.Invalid : ConvoyOrderResult.NoUnits;
                return;
            }

            Serial = unit.Serial;
            string home = state.Catalog.BaseNode != null ? state.Catalog.BaseNode.Id : null;
            var dispatch = new DispatchConvoyCommand(depot.Node.Id, home, new[] { unit.Serial }, null, false, true);
            dispatch.Execute(context, tick);
            Result = dispatch.Result;
            Number = dispatch.Number;
            Detail = dispatch.Detail;
        }
    }

    /// <summary>Unidades destacadas por clase en un nudo (para paneles y partes).</summary>
    public static class Garrisons
    {
        /// <summary>"2 TTE, 1 CIS, 1 ESC" de las unidades con su parque en el nudo.</summary>
        public static string Composition(FleetState fleet, RouteNodeDefinition node)
        {
            var counts = new List<KeyValuePair<string, int>>();
            foreach (VehicleDefinition def in fleet.Catalog.Vehicles)
            {
                int n = 0;
                for (int i = 0; i < fleet.Units.Count; i++)
                {
                    if (fleet.Units[i].Definition == def && fleet.Units[i].StationedAt(node)) n++;
                }

                if (n > 0) counts.Add(new KeyValuePair<string, int>(def.Code, n));
            }

            var sb = new StringBuilder();
            for (int i = 0; i < counts.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(counts[i].Value).Append(' ').Append(counts[i].Key);
            }

            return sb.Length > 0 ? sb.ToString() : "SIN VEHÍCULOS";
        }

        /// <summary>El mismo texto que <see cref="Composition"/>, compuesto en <paramref name="into"/> sin crear listas ni cadenas (0.0.91).</summary>
        public static TextComposer AddComposition(TextComposer into, FleetState fleet, RouteNodeDefinition node)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            int start = into.Length;
            foreach (VehicleDefinition def in fleet.Catalog.Vehicles)
            {
                int n = 0;
                for (int i = 0; i < fleet.Units.Count; i++)
                {
                    if (fleet.Units[i].Definition == def && fleet.Units[i].StationedAt(node)) n++;
                }

                if (n == 0) continue;
                if (into.Length > start) into.Add(", ");
                into.Add(n).Add(' ').Add(def.Code);
            }

            return into.Length > start ? into : into.Add("SIN VEHÍCULOS");
        }
    }
}
