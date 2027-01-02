using System;
using System.Collections.Generic;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Depots;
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

        /// <summary>Origen o destino no admitido para la orden (0.0.32): salida desde un puesto, mismo nudo, traslado a un puesto.</summary>
        WrongNode = 15,

        /// <summary>El depósito avanzado de destino no tiene plazas de guarnición libres.</summary>
        GarrisonFull = 16,

        /// <summary>El depósito avanzado de origen o destino no está operativo.</summary>
        DepotNotReady = 17,

        /// <summary>El puesto de destino se perdió con la caída de su sector (0.0.46).</summary>
        SectorLost = 18,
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
                case ConvoyOrderResult.WrongNode: return "ORIGEN O DESTINO NO ADMITIDO";
                case ConvoyOrderResult.GarrisonFull: return "GUARNICIÓN COMPLETA";
                case ConvoyOrderResult.DepotNotReady: return "DEPÓSITO AVANZADO NO OPERATIVO";
                case ConvoyOrderResult.SectorLost: return "SECTOR CAÍDO";
                default: return "ORDEN NO VÁLIDA";
            }
        }
    }

    /// <summary>
    /// Despacha un convoy con las unidades y la carga indicadas desde Base Central o un depósito
    /// avanzado operativo (0.0.32) a un puesto avanzado, a un depósito avanzado operativo
    /// (transbordo) o a Base Central. Comprueba unidades listas con su parque en el origen,
    /// existencias del origen, reparto de la carga, ruta transitable y autonomía de ida y vuelta
    /// con margen (solo ida en un traslado); retira la carga y reserva las unidades. Con
    /// <see cref="AutoEscort"/> (0.0.31) añade las escoltas del origen que pida la política del
    /// centro según el riesgo del itinerario. Un traslado (<see cref="Relocate"/>) va sin carga a
    /// un depósito avanzado con guarnición libre o a Base Central y deja allí sus unidades.
    /// </summary>
    public sealed class DispatchConvoyCommand : ISimCommand
    {
        private readonly int[] _serials;
        private readonly (string Item, double Amount)[] _cargo;

        /// <summary>Convoy de Base Central al puesto avanzado del sector.</summary>
        public DispatchConvoyCommand(string sectorId, IReadOnlyList<int> serials, IReadOnlyList<(string Item, double Amount)> cargo, bool autoEscort = false)
            : this(null, sectorId, serials, cargo, autoEscort, false)
        {
        }

        /// <summary>
        /// Convoy entre nudos: <paramref name="origin"/> vacío es Base Central; los nudos admiten
        /// clave de nodo, de sector, de depósito avanzado o indicativo.
        /// </summary>
        public DispatchConvoyCommand(string origin, string target, IReadOnlyList<int> serials, IReadOnlyList<(string Item, double Amount)> cargo, bool autoEscort, bool relocate)
        {
            AutoEscort = autoEscort;
            Relocate = relocate;
            Origin = origin;
            SectorId = target;
            _serials = new int[serials != null ? serials.Count : 0];
            for (int i = 0; i < _serials.Length; i++) _serials[i] = serials[i];
            _cargo = new (string, double)[cargo != null ? cargo.Count : 0];
            for (int i = 0; i < _cargo.Length; i++) _cargo[i] = cargo[i];
        }

        /// <summary>Destino: sector, nodo, depósito avanzado o indicativo.</summary>
        public string SectorId { get; }

        /// <summary>Origen (vacío: Base Central).</summary>
        public string Origin { get; }

        /// <summary>Aplica la política de escolta automática del centro de convoyes.</summary>
        public bool AutoEscort { get; }

        /// <summary>Traslado de unidades: quedan destacadas (o replegadas) en el destino.</summary>
        public bool Relocate { get; }

        public string Name => Relocate ? "TRASLADO DE UNIDADES" : "DESPACHO DE CONVOY";

        public ConvoyOrderResult Result { get; private set; }

        /// <summary>Número del convoy despachado (0 si se rechazó).</summary>
        public int Number { get; private set; }

        /// <summary>Motivo detallado si la carga no cabe ("CARGA ÚTIL AGOTADA: NO CABEN 800 L DE COMBUSTIBLE").</summary>
        public string Detail { get; private set; } = string.Empty;

        /// <summary>Escoltas añadidas por la política automática.</summary>
        public int AddedEscorts { get; private set; }

        /// <summary>Riesgo de contacto del itinerario en el despacho (ida y vuelta; solo ida en un traslado).</summary>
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
            DepotState depots;
            context.Services.TryGet(out depots);
            GameCatalog catalog = state.Catalog;
            RouteNodeDefinition origin = ConvoyNodes.Resolve(catalog, Origin, true);
            RouteNodeDefinition target = ConvoyNodes.Resolve(catalog, SectorId, false);
            if (origin == null || target == null) return ConvoyOrderResult.Invalid;
            if (origin == target || origin.Kind == RouteNodeKind.Outpost || (Relocate && target.Kind == RouteNodeKind.Outpost)) return ConvoyOrderResult.WrongNode;
            if (!ConvoyNodes.Open(depots, origin) || !ConvoyNodes.Open(depots, target)) return ConvoyOrderResult.DepotNotReady;
            if (ConvoyNodes.Lost(context, target)) return ConvoyOrderResult.SectorLost;
            Stockpile stock = ConvoyNodes.StockAt(depots, economy, origin);
            if (stock == null) return ConvoyOrderResult.DepotNotReady;
            if (state.Convoys.Count >= ConvoyState.MaxConvoys) return ConvoyOrderResult.TooMany;
            if (_serials.Length == 0) return ConvoyOrderResult.NoUnits;
            var units = new List<FleetUnit>(_serials.Length);
            for (int i = 0; i < _serials.Length; i++)
            {
                FleetUnit u = fleet.Unit(_serials[i]);
                if (u == null || units.Contains(u)) return ConvoyOrderResult.Invalid;
                if (u.Definition.Airborne) return ConvoyOrderResult.Airborne;
                if (!u.Ready) return ConvoyOrderResult.UnitNotReady;
                if (!u.StationedAt(origin))
                {
                    Detail = u.Callsign + (u.Stationed ? " DESTACADO EN " + u.Home.Callsign : " EN BASE CENTRAL");
                    return ConvoyOrderResult.UnitNotReady;
                }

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
                if (catalog.CargoOf(item) == null)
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

            if (Relocate)
            {
                if (loads.Count > 0)
                {
                    Detail = "EL TRASLADO DE UNIDADES VA SIN CARGA";
                    return ConvoyOrderResult.Invalid;
                }

                ForwardDepot garrison = depots != null ? depots.At(target) : null;
                if (garrison != null)
                {
                    int incoming = ConvoyNodes.Incoming(state, target);
                    int stationed = fleet.StationedCount(target);
                    if (stationed + incoming + units.Count > garrison.Definition.Garrison)
                    {
                        Detail = "GUARNICIÓN " + (stationed + incoming) + "/" + garrison.Definition.Garrison + " EN " + target.Callsign;
                        return ConvoyOrderResult.GarrisonFull;
                    }
                }
            }
            else if (loads.Count == 0)
            {
                return ConvoyOrderResult.NoCargo;
            }

            for (int i = 0; i < loads.Count; i++)
            {
                if (!stock.Has(loads[i].Item, loads[i].Amount)) return ConvoyOrderResult.NoStock;
            }

            LoadPlan plan = ConvoyPlanner.Allocate(catalog, units, loads);
            if (!plan.Fits)
            {
                Detail = ConvoyPlanner.ShortfallText(catalog, plan, loads);
                return plan.Shortfall == CargoShortfall.NotCargo ? ConvoyOrderResult.NotCargo : plan.Shortfall == CargoShortfall.Fractional ? ConvoyOrderResult.Invalid : ConvoyOrderResult.NoLift;
            }

            double legs = Relocate ? 1 : 2;
            double speed = double.PositiveInfinity;
            for (int i = 0; i < units.Count; i++) speed = Math.Min(speed, units[i].SpeedKmh);
            RoutePlan route = RoutePlanner.Plan(network, origin, target, speed);
            if (!route.Reachable) return ConvoyOrderResult.NoRoute;
            double need = route.DistanceKm * legs * ConvoyState.RangeMargin;
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i].RangeKm < need) return ConvoyOrderResult.NoRange;
            }

            double oneWay = ConvoyHazards.PathRisk(network, route.Legs);
            Risk = Relocate ? oneWay : ConvoyHazards.RoundTrip(oneWay);
            // Aviso de escolta (0.0.96: se compone al dar el parte): 0 ninguno, 1 sale sin escolta, 2 escolta incompleta.
            int escortNote = 0, escortHave = 0;
            if (AutoEscort && !Relocate && (state.EscortPolicy == EscortPolicy.Always || (state.EscortPolicy == EscortPolicy.HighRisk && ConvoyHazards.HighRiskTrip(Risk))))
            {
                int have = 0;
                for (int i = 0; i < units.Count; i++)
                {
                    if (units[i].Definition.Escort != null && units[i].Armed) have++;
                }

                int want = state.EscortsPerConvoy - have;
                if (want > 0)
                {
                    List<FleetUnit> ready = ConvoyHazards.ReadyEscorts(fleet, need, Math.Max(0, context.Modifiers.Factor(StatKeys.EscortFirepower)), origin);
                    var picked = new List<FleetUnit>();
                    for (int i = 0; i < ready.Count && picked.Count < want; i++)
                    {
                        if (!units.Contains(ready[i])) picked.Add(ready[i]);
                    }

                    double slowest = speed;
                    for (int i = 0; i < picked.Count; i++) slowest = Math.Min(slowest, picked[i].SpeedKmh);
                    if (picked.Count > 0 && slowest < speed - 1e-9)
                    {
                        // Una escolta más lenta marca la marcha: se replanea y se comprueba la autonomía.
                        RoutePlan slow = RoutePlanner.Plan(network, origin, target, slowest);
                        double slowNeed = slow.DistanceKm * legs * ConvoyState.RangeMargin;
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
                        escortNote = picked.Count == 0 && have == 0 ? 1 : 2;
                        escortHave = have + picked.Count;
                    }
                }
            }

            for (int i = 0; i < loads.Count; i++) stock.Remove(loads[i].Item, loads[i].Amount);
            var serials = new int[units.Count];
            for (int i = 0; i < units.Count; i++) serials[i] = units[i].Serial;
            Convoy convoy = state.Open(origin, target, serials, Relocate);
            for (int i = 0; i < units.Count; i++)
            {
                fleet.TryAssign(units[i], convoy.Label);
                convoy.UnitLoadKg[i] = i < plan.LoadKg.Length ? plan.LoadKg[i] : 0;
            }

            convoy.Cargo.AddRange(loads);
            state.Custody.Load(loads);
            convoy.Pallets = plan.Pallets;
            convoy.Liters = plan.Liters;
            convoy.MassKg = plan.MassKg;
            convoy.TareKg = plan.TareKg;
            convoy.Positions = plan.Positions;
            convoy.SpeedKmh = speed;
            convoy.HandlingMinutes = Math.Max(ConvoyState.MinHandlingMinutes, plan.HandlingMinutes);
            convoy.Phase = ConvoyPhase.Loading;
            convoy.PhaseMinutes = ConvoyState.FormMinutes + convoy.HandlingMinutes;
            convoy.At = origin;
            for (int i = 0; i < route.Legs.Count; i++) convoy.Path.Add(route.Legs[i]);
            Number = convoy.Number;
            context.Counters.Increment(LogisticsCounters.ConvoysDispatched);
            ForwardDepot from = depots != null ? depots.At(origin) : null;
            if (from != null)
            {
                double kg = Math.Max(0, plan.MassKg - plan.TareKg);
                from.ShippedKg += kg;
                from.ConvoysOut++;
                depots.Touch();
                if (kg > 0) context.Counters.Add(LogisticsCounters.DepotShippedKg, kg);
            }

            // 0.0.96: el parte de formación y el aviso de escolta se componen en el búfer de los convoyes y se publican con
            // una sola cadena cada uno (los mismos textos).
            string place = target.Sector != null ? target.Sector.Name : depots != null ? depots.PlaceName(target) : target.Name;
            TextComposer text = convoy.AddLabel(state.Drafting).Add(" EN FORMACIÓN");
            if (origin.Kind != RouteNodeKind.Base) text.Add(" EN ").Add(origin.Callsign);
            text.Add(Relocate ? (target.Kind == RouteNodeKind.Base ? " PARA REPLEGAR EN " : " PARA DESTACAR EN ") : " PARA ").Add(place).Add(" (").Add(target.Callsign).Add("): ");
            ConvoySystem.AddUnitsText(text, fleet, convoy).Add(" · ");
            if (Relocate) text.Add("SIN CARGA");
            else ConvoySystem.AddCargoText(text, catalog, convoy);
            route.AddPath(FleetSystem.AddHours(text.Add(" · SALIDA EN "), convoy.PhaseMinutes).Add(" POR ")).Add(", ").Add(route.DistanceKm, "0").Add(" KM");
            context.Log.Post(LogChannel.Logistics, Precedence.Routine, ConvoyState.Callsign, ConvoySystem.AddEscortText(text, fleet, convoy));
            if (escortNote != 0)
            {
                TextComposer note = convoy.AddLabel(state.Drafting).Add(" A ").Add(target.Callsign).Add(": ");
                if (escortNote == 1) note.Add("SALE SIN ESCOLTA: NINGUNA ESCOLTA LISTA EN ").Add(origin.Callsign);
                else note.Add("ESCOLTA INCOMPLETA: ").Add(escortHave).Add(" DE ").Add(state.EscortsPerConvoy);
                context.Log.Post(LogChannel.Logistics, Precedence.Priority, ConvoyState.Callsign, FleetSystem.AddPercent(note.Add(" (RIESGO "), Risk).Add(')'));
            }

            return ConvoyOrderResult.Done;
        }
    }

    /// <summary>Resolución de nudos de las órdenes de convoy (0.0.32).</summary>
    public static class ConvoyNodes
    {
        /// <summary>
        /// Nudo de una clave de nodo ("node.depot_north"), de sector ("sec.north_bridge"), de
        /// depósito avanzado ("dep.north") o de un indicativo ("DIN"). Vacío: Base Central si
        /// <paramref name="emptyIsBase"/>, null si no.
        /// </summary>
        public static RouteNodeDefinition Resolve(GameCatalog catalog, string key, bool emptyIsBase)
        {
            if (catalog == null) return null;
            if (string.IsNullOrEmpty(key)) return emptyIsBase ? catalog.BaseNode : null;
            RouteNodeDefinition node;
            if (catalog.RouteNodes.TryGet(key, out node)) return node;
            SectorDefinition sector;
            if (catalog.Sectors.TryGet(key, out sector)) return catalog.OutpostOf(sector);
            DepotDefinition depot;
            if (catalog.Depots.TryGet(key, out depot)) return depot.Node;
            foreach (RouteNodeDefinition n in catalog.RouteNodes)
            {
                if (n.Callsign == key) return n;
            }

            return null;
        }

        /// <summary>El nudo es el puesto de un sector caído (0.0.46): no recibe convoyes ni vuelos.</summary>
        public static bool Lost(SimulationContext context, RouteNodeDefinition node)
        {
            ISectorSupply supply;
            return node != null && node.Kind == RouteNodeKind.Outpost && node.Sector != null && context.Services.TryGet(out supply) && supply.IsAbandoned(node.Sector);
        }

        /// <summary>El nudo admite convoyes: Base Central, un puesto avanzado o un depósito avanzado operativo.</summary>
        public static bool Open(DepotState depots, RouteNodeDefinition node)
        {
            if (node == null) return false;
            if (node.Kind != RouteNodeKind.Depot) return true;
            ForwardDepot depot = depots != null ? depots.At(node) : null;
            return depot != null && depot.Operational;
        }

        /// <summary>Existencias del nudo de salida: Base Central o un depósito avanzado operativo.</summary>
        public static Stockpile StockAt(DepotState depots, EconomyState economy, RouteNodeDefinition node)
        {
            if (depots != null) return depots.StockAt(node);
            return node == null || node.Kind == RouteNodeKind.Base ? economy.Base : null;
        }

        /// <summary>Unidades en traslado hacia el nudo.</summary>
        public static int Incoming(ConvoyState state, RouteNodeDefinition node)
        {
            int n = 0;
            for (int i = 0; i < state.Convoys.Count; i++)
            {
                Convoy c = state.Convoys[i];
                if (c.Relocate && c.Target == node) n += c.Serials.Length;
            }

            return n;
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
    /// cisterna sin bajar de la reserva indicada) y lo despacha al puesto avanzado del sector. Desde
    /// un depósito avanzado (0.0.32) compone con sus existencias y sus vehículos destacados; el
    /// destino puede ser también un depósito avanzado (tronco de transbordo).
    /// </summary>
    public sealed class QuickConvoyCommand : ISimCommand
    {
        private List<int> _serials;
        private List<ConvoyLoad> _cargo;

        public QuickConvoyCommand(string sectorId, ConvoyKind kind, double keepLiters = 0, string origin = null)
        {
            SectorId = sectorId;
            Kind = kind;
            KeepLiters = keepLiters;
            Origin = origin;
        }

        /// <summary>
        /// Deja la orden como recién creada con estos datos (cupo, carga suelta, tope de litros, palés y
        /// resultado de la ejecución anterior incluidos). Para quien la ejecuta en el acto y no la guarda,
        /// como la mesa de movimientos en cada intento de despacho: reutilizarla no asigna memoria.
        /// </summary>
        internal QuickConvoyCommand Reset(string sectorId, ConvoyKind kind, double keepLiters = 0, string origin = null)
        {
            SectorId = sectorId;
            Kind = kind;
            KeepLiters = keepLiters;
            Origin = origin;
            PalletQuota = null;
            Extras = null;
            MaxLiters = double.PositiveInfinity;
            Pallets = 0;
            Result = default(ConvoyOrderResult);
            Number = 0;
            AddedEscorts = 0;
            Detail = string.Empty;
            return this;
        }

        /// <summary>Destino: sector, nodo, depósito avanzado o indicativo.</summary>
        public string SectorId { get; private set; }

        /// <summary>Origen (vacío: Base Central).</summary>
        public string Origin { get; private set; }

        public ConvoyKind Kind { get; private set; }

        /// <summary>Litros que el despacho de combustible deja en Base Central.</summary>
        public double KeepLiters { get; private set; }

        /// <summary>Cupo de palés por regla del muelle (null: reparto por turno; 0.0.33).</summary>
        public int[] PalletQuota { get; set; }

        /// <summary>
        /// Carga suelta que acompaña a los palés (repuestos de un puesto; 0.0.33): va si hay existencias
        /// y cabe en los vehículos del convoy; sin palés que enviar, sale sola en el vehículo menor que la lleve.
        /// </summary>
        public IReadOnlyList<ConvoyLoad> Extras { get; set; }

        /// <summary>Tope de litros del despacho de combustible (infinito: hasta los litros por cisterna; 0.0.33).</summary>
        public double MaxLiters { get; set; } = double.PositiveInfinity;

        /// <summary>Palés del convoy (0: los de la carga fijada en el centro de convoyes; 0.0.52).</summary>
        public int Pallets { get; set; }

        /// <summary>Cajas sueltas cargadas cuando aún no hay muelle de expedición (0.0.86).</summary>
        public int LooseBoxes { get; private set; }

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

            DepotState depots;
            context.Services.TryGet(out depots);
            RouteNodeDefinition origin = ConvoyNodes.Resolve(state.Catalog, Origin, true);
            if (origin == null)
            {
                Result = ConvoyOrderResult.Invalid;
                return;
            }

            Stockpile stock = ConvoyNodes.StockAt(depots, economy, origin);
            if (stock == null)
            {
                Result = origin.Kind == RouteNodeKind.Depot ? ConvoyOrderResult.DepotNotReady : ConvoyOrderResult.WrongNode;
                return;
            }

            // Listas de trabajo de la orden: la composición las vacía y el despacho copia su contenido.
            List<int> serials = _serials ?? (_serials = new List<int>());
            List<ConvoyLoad> cargo = _cargo ?? (_cargo = new List<ConvoyLoad>());
            serials.Clear();
            cargo.Clear();
            if (Kind == ConvoyKind.Fuel)
            {
                if (!fleet.HasFuelItem)
                {
                    Result = ConvoyOrderResult.Invalid;
                    return;
                }

                if (!AnyReady(fleet, CargoRestriction.LiquidOnly, origin))
                {
                    Result = ConvoyOrderResult.NoUnits;
                    return;
                }

                double keep = double.IsNaN(KeepLiters) ? 0 : Math.Max(0, KeepLiters);
                double cap = double.IsNaN(MaxLiters) ? 0 : Math.Max(0, MaxLiters);
                if (ConvoyPlanner.ComposeFuel(fleet, Math.Min(cap, stock.Get(fleet.FuelItem) - keep), fleet.FuelItem, state.LitersPerTanker, serials, cargo, origin) <= 0)
                {
                    Result = ConvoyOrderResult.NoStock;
                    return;
                }
            }
            else
            {
                if (!AnyReady(fleet, CargoRestriction.General, origin))
                {
                    Result = ConvoyOrderResult.NoUnits;
                    return;
                }

                DockState dock;
                context.Services.TryGet(out dock);
                int wanted = Pallets > 0 ? Math.Min(ConvoyState.MaxPallets, Pallets) : state.PalletsPerConvoy;
                int loaded = dock != null ? ConvoyPlanner.ComposePallets(state.Catalog, fleet, stock, dock, wanted, serials, cargo, origin, PalletQuota, Extras) : 0;
                if (loaded == 0)
                {
                    // 0.0.86: sin palés, el convoy carga cajas sueltas del polvorín: las que consume el destino o, con cuota, las de sus calibres.
                    // 0.0.87: también con el muelle de expedición autorizado (palé entero si lo hay; si no, cajas sueltas): las cajas que no
                    // completan un palé no quedan retenidas en Base Central mientras el frente las consume.
                    // Si no hay cajas que cargar, el convoy sale como lo compuso el muelle (solo los añadidos, si los hay).
                    IReadOnlyList<ItemId> demand = null;
                    List<int> caps = null;
                    if (PalletQuota != null && dock != null)
                    {
                        // Con cuota (orden permanente, Jefatura, abastecimiento urgente): los calibres de la cuota, cada uno hasta las cajas de sus palés.
                        // Sin ninguna caja de esos calibres no se compone nada (las órdenes reintentan sin asignar memoria).
                        if (AnyQuotaBox(dock, stock))
                        {
                            var quoted = new List<ItemId>();
                            caps = new List<int>();
                            for (int r = 0; r < dock.Rules.Count && r < PalletQuota.Length; r++)
                            {
                                if (PalletQuota[r] <= 0) continue;
                                quoted.Add(dock.Rules[r].Box);
                                caps.Add((int)Math.Floor(PalletQuota[r] * dock.Rules[r].BoxesPerPallet + 1e-9));
                            }

                            demand = quoted;
                        }
                    }
                    else
                    {
                        Outposts.OutpostState outposts;
                        context.Services.TryGet(out outposts);
                        demand = ConvoyPlanner.LooseDemand(economy, outposts, ConvoyNodes.Resolve(state.Catalog, SectorId, false));
                    }

                    var looseSerials = demand != null && demand.Count > 0 ? new List<int>() : null;
                    var looseCargo = looseSerials != null ? new List<ConvoyLoad>() : null;
                    LooseBoxes = looseSerials != null
                        ? ConvoyPlanner.ComposeLoose(state.Catalog, fleet, stock, demand, wanted * ConvoyPlanner.LooseBoxesPerPallet, looseSerials, looseCargo, origin, Extras, caps)
                        : 0;
                    if (LooseBoxes > 0)
                    {
                        serials.Clear();
                        serials.AddRange(looseSerials);
                        cargo.Clear();
                        cargo.AddRange(looseCargo);
                    }
                }

                if (cargo.Count == 0)
                {
                    Result = ConvoyOrderResult.NoStock;
                    return;
                }
            }

            var lines = new (string, double)[cargo.Count];
            for (int i = 0; i < cargo.Count; i++) lines[i] = (economy.Catalog.KeyOf(cargo[i].Item), cargo[i].Amount);
            var dispatch = new DispatchConvoyCommand(Origin, SectorId, serials, lines, true, false);
            dispatch.Execute(context, tick);
            Result = dispatch.Result;
            Number = dispatch.Number;
            AddedEscorts = dispatch.AddedEscorts;
            Detail = dispatch.Detail;
        }

        /// <summary>Motivo detallado del rechazo del despacho.</summary>
        public string Detail { get; private set; } = string.Empty;

        /// <summary>Alguna caja suelta en el polvorín de origen de los calibres con cuota.</summary>
        private bool AnyQuotaBox(DockState dock, Stockpile stock)
        {
            for (int r = 0; r < dock.Rules.Count && r < PalletQuota.Length; r++)
            {
                if (PalletQuota[r] > 0 && stock.Get(dock.Rules[r].Box) + 1e-9 >= 1) return true;
            }

            return false;
        }

        private static bool AnyReady(FleetState fleet, CargoRestriction cargo, RouteNodeDefinition home)
        {
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                FleetUnit u = fleet.Units[i];
                if (u.Ready && u.StationedAt(home) && !u.Definition.Airborne && u.Definition.Cargo == cargo) return true;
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
    /// carga general de más a menos posiciones, sin sobrantes) y despacha el convoy. Desde un
    /// depósito avanzado (0.0.32) con sus existencias y sus vehículos destacados.
    /// </summary>
    public sealed class ManifestConvoyCommand : ISimCommand
    {
        public ManifestConvoyCommand(string sectorId, string origin = null)
        {
            SectorId = sectorId;
            Origin = origin;
        }

        /// <summary>Destino: sector, nodo, depósito avanzado o indicativo.</summary>
        public string SectorId { get; }

        /// <summary>Origen (vacío: Base Central).</summary>
        public string Origin { get; }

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

            DepotState depots;
            context.Services.TryGet(out depots);
            RouteNodeDefinition origin = ConvoyNodes.Resolve(state.Catalog, Origin, true);
            Stockpile stock = origin != null ? ConvoyNodes.StockAt(depots, economy, origin) : null;
            if (stock == null)
            {
                Result = origin == null ? ConvoyOrderResult.Invalid : origin.Kind == RouteNodeKind.Depot ? ConvoyOrderResult.DepotNotReady : ConvoyOrderResult.WrongNode;
                return;
            }

            for (int i = 0; i < state.Manifest.Count; i++)
            {
                if (stock.Has(state.Manifest[i].Item, state.Manifest[i].Amount)) continue;
                Detail = "FALTAN " + ConvoyPlanner.AmountText(state.Catalog, state.Manifest[i].Item, state.Manifest[i].Amount - stock.Get(state.Manifest[i].Item));
                Result = ConvoyOrderResult.NoStock;
                return;
            }

            var units = new List<FleetUnit>();
            LoadPlan plan = ConvoyPlanner.ComposeManifest(state.Catalog, fleet, state.Manifest, units, origin);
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
            var dispatch = new DispatchConvoyCommand(Origin, SectorId, serials, lines, true, false);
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
