using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Fleet;

namespace Retaguardia.Logistics.Depots
{
    /// <summary>Situación de la obra de un depósito avanzado.</summary>
    public enum DepotStatus
    {
        /// <summary>Sin ordenar: el depósito intermedio es solo un nudo de la red viaria.</summary>
        Planned = 0,

        /// <summary>Obra en curso.</summary>
        Building = 1,

        /// <summary>Operativo: recibe troncos, guarda vehículos destacados y despacha convoyes.</summary>
        Operational = 2,
    }

    /// <summary>Depósito avanzado de un nudo intermedio (0.0.32), con sus existencias y su guarnición.</summary>
    public sealed class ForwardDepot
    {
        internal ForwardDepot(DepotDefinition definition, Stockpile stock)
        {
            Definition = definition;
            Stock = stock;
        }

        public DepotDefinition Definition { get; }

        public RouteNodeDefinition Node => Definition.Node;

        public string Name => Definition.Name;

        /// <summary>Indicativo del nudo ("DIN").</summary>
        public string Callsign => Definition.Node.Callsign;

        /// <summary>Existencias del depósito (ubicación propia de la economía).</summary>
        public Stockpile Stock { get; }

        public DepotStatus Status { get; internal set; }

        public bool Operational => Status == DepotStatus.Operational;

        /// <summary>Minutos totales de la obra.</summary>
        public double TotalMinutes => Math.Max(1, Definition.BuildHours * 60);

        /// <summary>Minutos de obra pendientes.</summary>
        public double Remaining { get; internal set; }

        /// <summary>Avance de la obra [0, 1].</summary>
        public double Progress => Status == DepotStatus.Operational ? 1 : Status == DepotStatus.Planned ? 0 : Math.Max(0, Math.Min(1, 1 - Remaining / TotalMinutes));

        /// <summary>Minuto de intendencia en que entró en servicio (−1 si no lo está).</summary>
        public long Since { get; internal set; } = -1;

        /// <summary>Aviso emitido: sin gasóleo para la guarnición.</summary>
        public bool DryAlerted { get; internal set; }

        /// <summary>Aviso emitido: sin munición para completar las dotaciones de escolta destacadas.</summary>
        public bool AmmoAlerted { get; internal set; }

        /// <summary>Carga recibida por tronco (kg).</summary>
        public double ReceivedKg { get; internal set; }

        /// <summary>Carga despachada desde el depósito (kg).</summary>
        public double ShippedKg { get; internal set; }

        /// <summary>Troncos descargados en el depósito.</summary>
        public int ConvoysIn { get; internal set; }

        /// <summary>Convoyes despachados desde el depósito.</summary>
        public int ConvoysOut { get; internal set; }

        /// <summary>Litros repostados a la guarnición.</summary>
        public double FuelPumped { get; internal set; }

        /// <summary>Cajas embarcadas en las dotaciones de escolta destacadas.</summary>
        public double AmmoLoaded { get; internal set; }

        /// <summary>Litros repostados en el minuto en curso (derivado; no se guarda).</summary>
        public double LastPumped { get; internal set; }

        /// <summary>Litros que faltaron en el minuto en curso por depósito vacío (derivado).</summary>
        public double LastShort { get; internal set; }
    }

    /// <summary>
    /// Intendencia de los depósitos avanzados (0.0.32): obra, existencias y guarnición de cada
    /// depósito avanzado del catálogo. Las existencias son una ubicación de la economía por
    /// depósito con capacidad = capacidad de catálogo × factor del depósito (palés, cajas,
    /// gasóleo y repuestos); los vehículos destacados son unidades del parque móvil con
    /// <see cref="FleetUnit.Home"/> en el nudo del depósito.
    /// </summary>
    public sealed class DepotState : ISaveParticipant, IStateHashContributor, IRestoreFinalizer
    {
        /// <summary>Autorización que permite ordenar las obras.</summary>
        public const string Unlock = "unl.depots";

        public const string Callsign = "INTENDENCIA AVANZADA";

        /// <summary>Intervalo del parte de depósitos avanzados (6 h de campaña).</summary>
        public const int ReportMinutes = 360;

        private readonly List<ForwardDepot> _depots = new List<ForwardDepot>();

        public DepotState(GameCatalog catalog, EconomyState economy)
        {
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            Economy = economy ?? throw new ArgumentNullException(nameof(economy));
            foreach (DepotDefinition def in catalog.Depots)
            {
                Stockpile stock;
                if (!economy.TryGetLocation(LocationOf(def), out stock)) stock = economy.RegisterLocation(LocationOf(def), def.Name);
                var depot = new ForwardDepot(def, stock);
                ApplyCapacities(depot);
                _depots.Add(depot);
            }
        }

        public GameCatalog Catalog { get; }

        public EconomyState Economy { get; }

        public IReadOnlyList<ForwardDepot> Depots => _depots;

        public bool HasDepots => _depots.Count > 0;

        /// <summary>Minutos de la intendencia avanzada desde la autorización.</summary>
        public long Minute { get; internal set; }

        /// <summary>Depósitos avanzados terminados en la campaña.</summary>
        public int TotalBuilt { get; internal set; }

        /// <summary>Se incrementa con cada obra, entrada en servicio, aviso o transbordo.</summary>
        public int Revision { get; private set; }

        internal void Touch() => Revision++;

        /// <summary>Identificador de la ubicación de existencias del depósito.</summary>
        public static string LocationOf(DepotDefinition definition) => "loc." + definition.Id;

        public int OperationalCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _depots.Count; i++)
                {
                    if (_depots[i].Operational) n++;
                }

                return n;
            }
        }

        /// <summary>Hay alguna obra en curso.</summary>
        public bool Building
        {
            get
            {
                for (int i = 0; i < _depots.Count; i++)
                {
                    if (_depots[i].Status == DepotStatus.Building) return true;
                }

                return false;
            }
        }

        public ForwardDepot Of(DepotDefinition definition)
        {
            for (int i = 0; i < _depots.Count; i++)
            {
                if (_depots[i].Definition == definition) return _depots[i];
            }

            return null;
        }

        /// <summary>Depósito avanzado del nudo (null si el nudo no tiene).</summary>
        public ForwardDepot At(RouteNodeDefinition node)
        {
            if (node == null) return null;
            for (int i = 0; i < _depots.Count; i++)
            {
                if (_depots[i].Node == node) return _depots[i];
            }

            return null;
        }

        /// <summary>Busca por clave del depósito ("dep.north"), del nudo ("node.depot_north") o indicativo ("DIN").</summary>
        public ForwardDepot Find(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            for (int i = 0; i < _depots.Count; i++)
            {
                ForwardDepot d = _depots[i];
                if (d.Definition.Id == key || d.Node.Id == key || d.Callsign == key) return d;
            }

            return null;
        }

        /// <summary>
        /// Existencias del nudo para despachar o recibir: Base Central (null o nudo base) o un
        /// depósito avanzado operativo. Null en cualquier otro caso.
        /// </summary>
        public Stockpile StockAt(RouteNodeDefinition node)
        {
            if (node == null || node.Kind == RouteNodeKind.Base) return Economy.Base;
            ForwardDepot depot = At(node);
            return depot != null && depot.Operational ? depot.Stock : null;
        }

        /// <summary>Nombre de mando del nudo: el del depósito avanzado operativo o el del mapa.</summary>
        public string PlaceName(RouteNodeDefinition node)
        {
            if (node == null) return "BASE CENTRAL";
            ForwardDepot depot = At(node);
            return depot != null && depot.Operational ? depot.Name : node.Name;
        }

        /// <summary>
        /// Puestos avanzados a una ruta del depósito ("PN, DF"), en el orden del catálogo de rutas:
        /// los que sirven sus convoyes cortos.
        /// </summary>
        public static List<RouteNodeDefinition> Served(GameCatalog catalog, RouteNodeDefinition node)
        {
            var list = new List<RouteNodeDefinition>();
            if (catalog == null || node == null) return list;
            foreach (RouteDefinition route in catalog.Routes)
            {
                // Por la red principal: una vía secundaria no sirve al puesto hasta abrirse (0.0.37).
                if (route.Secondary || !route.Touches(node)) continue;
                RouteNodeDefinition other = route.Other(node);
                if (other.Kind == RouteNodeKind.Outpost && !list.Contains(other)) list.Add(other);
            }

            return list;
        }

        /// <summary>"PN, DF".</summary>
        public static string ServedText(GameCatalog catalog, RouteNodeDefinition node)
        {
            var sb = new StringBuilder();
            foreach (RouteNodeDefinition n in Served(catalog, node))
            {
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(n.Callsign);
            }

            return sb.Length > 0 ? sb.ToString() : "NINGUNO";
        }

        /// <summary>
        /// El mismo texto que <see cref="ServedText"/>, compuesto en <paramref name="into"/> sin crear la lista de puestos
        /// ni cadenas (0.0.92): cada puesto, en la primera ruta que lo une al nudo.
        /// </summary>
        public static TextComposer AddServedText(TextComposer into, GameCatalog catalog, RouteNodeDefinition node)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            int start = into.Length;
            if (catalog != null && node != null)
            {
                DefinitionTable<RouteDefinition> routes = catalog.Routes;
                for (int i = 0; i < routes.Count; i++)
                {
                    RouteNodeDefinition other = ServedBy(routes[i], node);
                    if (other == null || ServedBefore(routes, i, node, other)) continue;
                    if (into.Length > start) into.Add(", ");
                    into.Add(other.Callsign);
                }
            }

            return into.Length > start ? into : into.Add("NINGUNO");
        }

        /// <summary>El puesto que la ruta une al nudo por la red principal, como en <see cref="Served"/> (null si ninguno).</summary>
        private static RouteNodeDefinition ServedBy(RouteDefinition route, RouteNodeDefinition node)
        {
            if (route.Secondary || !route.Touches(node)) return null;
            RouteNodeDefinition other = route.Other(node);
            return other.Kind == RouteNodeKind.Outpost ? other : null;
        }

        private static bool ServedBefore(DefinitionTable<RouteDefinition> routes, int index, RouteNodeDefinition node, RouteNodeDefinition outpost)
        {
            for (int i = 0; i < index; i++)
            {
                if (ServedBy(routes[i], node) == outpost) return true;
            }

            return false;
        }

        /// <summary>Capacidad de las existencias: capacidad de catálogo por el factor del depósito para cada artículo.</summary>
        internal void ApplyCapacities(ForwardDepot depot)
        {
            ItemCatalog items = Catalog.Items;
            for (int i = 0; i < items.Count; i++)
            {
                ItemDefinition def = items[i];
                depot.Stock.SetCapacity(new ItemId(i), def.BaseCapacity * depot.Definition.CapacityFactor(def));
            }
        }

        public string SaveKey => "log.depots";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            root.Set("minute", Minute);
            root.Set("built", TotalBuilt);
            var list = new JsonArray();
            for (int i = 0; i < _depots.Count; i++)
            {
                ForwardDepot d = _depots[i];
                if (d.Status == DepotStatus.Planned && d.ReceivedKg <= 0 && d.ConvoysOut == 0) continue;
                var o = new JsonObject();
                o.Set("id", d.Definition.Id);
                o.Set("status", (int)d.Status);
                o.Set("remaining", d.Remaining);
                o.Set("since", d.Since);
                o.Set("dry", d.DryAlerted);
                o.Set("ammo", d.AmmoAlerted);
                o.Set("receivedKg", d.ReceivedKg);
                o.Set("shippedKg", d.ShippedKg);
                o.Set("in", d.ConvoysIn);
                o.Set("out", d.ConvoysOut);
                o.Set("fuel", d.FuelPumped);
                o.Set("ammoLoaded", d.AmmoLoaded);
                list.Add(o);
            }

            root.Set("depots", list);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            Minute = Math.Max(0, state.GetLong("minute", 0));
            TotalBuilt = Math.Max(0, state.GetInt("built", 0));
            for (int i = 0; i < _depots.Count; i++)
            {
                ForwardDepot d = _depots[i];
                d.Status = DepotStatus.Planned;
                d.Remaining = 0;
                d.Since = -1;
                d.DryAlerted = d.AmmoAlerted = false;
                d.ReceivedKg = d.ShippedKg = d.FuelPumped = d.AmmoLoaded = 0;
                d.ConvoysIn = d.ConvoysOut = 0;
                d.LastPumped = d.LastShort = 0;
            }

            JsonArray list = state.GetArray("depots", true);
            for (int i = 0; i < list.Count; i++)
            {
                JsonObject o = list[i].AsObject();
                DepotDefinition def;
                string id = o.GetString("id", string.Empty);
                if (!Catalog.Depots.TryGet(id, out def))
                {
                    context.Warn("DEPÓSITO AVANZADO RETIRADO DEL CATÁLOGO DESCARTADO: " + id);
                    continue;
                }

                ForwardDepot d = Of(def);
                int status = o.GetInt("status", 0);
                d.Status = status >= 0 && status <= (int)DepotStatus.Operational ? (DepotStatus)status : DepotStatus.Planned;
                d.Remaining = d.Status == DepotStatus.Building ? Math.Max(1e-6, Math.Min(d.TotalMinutes, Finite(o.GetDouble("remaining", d.TotalMinutes), d.TotalMinutes))) : 0;
                d.Since = d.Status == DepotStatus.Operational ? Math.Max(0, Math.Min(Minute, o.GetLong("since", 0))) : -1;
                d.DryAlerted = o.GetBool("dry", false);
                d.AmmoAlerted = o.GetBool("ammo", false);
                d.ReceivedKg = Math.Max(0, Finite(o.GetDouble("receivedKg", 0), 0));
                d.ShippedKg = Math.Max(0, Finite(o.GetDouble("shippedKg", 0), 0));
                d.ConvoysIn = Math.Max(0, o.GetInt("in", 0));
                d.ConvoysOut = Math.Max(0, o.GetInt("out", 0));
                d.FuelPumped = Math.Max(0, Finite(o.GetDouble("fuel", 0), 0));
                d.AmmoLoaded = Math.Max(0, Finite(o.GetDouble("ammoLoaded", 0), 0));
            }

            Revision++;
        }

        /// <summary>
        /// Capacidades del catálogo (la carga de partida restaura las guardadas) y vuelta a Base
        /// Central de las unidades destacadas en un depósito que no está operativo.
        /// </summary>
        public void OnRestoreCompleted(RestoreContext context)
        {
            for (int i = 0; i < _depots.Count; i++) ApplyCapacities(_depots[i]);
            FleetState fleet;
            if (!context.Simulation.Services.TryGet(out fleet)) return;
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                FleetUnit unit = fleet.Units[i];
                if (!unit.Stationed) continue;
                ForwardDepot depot = At(unit.Home);
                if (depot != null && depot.Operational) continue;
                context.Warn("UNIDAD " + unit.Callsign + " DESTACADA EN UN DEPÓSITO SIN SERVICIO: VUELVE A BASE CENTRAL");
                fleet.Station(unit, null);
            }
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Minute).Add(TotalBuilt).Add(_depots.Count);
            for (int i = 0; i < _depots.Count; i++)
            {
                ForwardDepot d = _depots[i];
                hasher.Add(d.Definition.Id).Add((int)d.Status).Add(d.Remaining).Add(d.Since).Add(d.DryAlerted).Add(d.AmmoAlerted)
                    .Add(d.ReceivedKg).Add(d.ShippedKg).Add(d.ConvoysIn).Add(d.ConvoysOut).Add(d.FuelPumped).Add(d.AmmoLoaded);
            }
        }

        private static double Finite(double value, double fallback) => double.IsNaN(value) || double.IsInfinity(value) ? fallback : value;
    }
}
