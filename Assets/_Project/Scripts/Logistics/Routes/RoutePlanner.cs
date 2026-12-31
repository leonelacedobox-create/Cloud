using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Logistics.Routes
{
    /// <summary>Itinerario entre dos nodos con sus tramos, distancia, tiempo y riesgo acumulado.</summary>
    public sealed class RoutePlan
    {
        private static readonly RouteEdgeState[] NoLegs = new RouteEdgeState[0];

        internal RoutePlan(RouteNodeDefinition from, RouteNodeDefinition to, RouteCriterion criterion, double speedKmh,
            IReadOnlyList<RouteNodeDefinition> nodes, IReadOnlyList<RouteEdgeState> legs, double km, double hours, double risk)
        {
            From = from;
            To = to;
            Criterion = criterion;
            SpeedKmh = speedKmh;
            Nodes = nodes;
            Legs = legs ?? NoLegs;
            DistanceKm = km;
            Hours = hours;
            Risk = risk;
        }

        public RouteNodeDefinition From { get; }

        public RouteNodeDefinition To { get; }

        public RouteCriterion Criterion { get; }

        /// <summary>Marcha del vehículo para la que se calculó el tiempo (km/h).</summary>
        public double SpeedKmh { get; }

        /// <summary>Nodos recorridos, del origen al destino (vacío si no hay ruta).</summary>
        public IReadOnlyList<RouteNodeDefinition> Nodes { get; }

        /// <summary>Tramos recorridos en orden.</summary>
        public IReadOnlyList<RouteEdgeState> Legs { get; }

        public bool Reachable => Nodes.Count > 0;

        public double DistanceKm { get; }

        public double Hours { get; }

        /// <summary>Probabilidad de al menos un incidente en el itinerario: 1 − Π(1 − riesgo del tramo).</summary>
        public double Risk { get; }

        /// <summary>Itinerario por indicativos ("BC › DIN › PN").</summary>
        public string Path
        {
            get
            {
                if (!Reachable) return "SIN RUTA";
                var sb = new StringBuilder();
                for (int i = 0; i < Nodes.Count; i++)
                {
                    if (i > 0) sb.Append(" › ");
                    sb.Append(Nodes[i].Callsign);
                }

                return sb.ToString();
            }
        }

        /// <summary>El mismo texto que <see cref="Path"/>, compuesto sin crear cadenas (0.0.89).</summary>
        public TextComposer AddPath(TextComposer into)
        {
            if (!Reachable) return into.Add("SIN RUTA");
            for (int i = 0; i < Nodes.Count; i++)
            {
                if (i > 0) into.Add(" › ");
                into.Add(Nodes[i].Callsign);
            }

            return into;
        }

        /// <summary>Firma estable del itinerario (identificadores de tramo).</summary>
        public string Signature
        {
            get
            {
                var sb = new StringBuilder();
                for (int i = 0; i < Legs.Count; i++)
                {
                    if (i > 0) sb.Append('|');
                    sb.Append(Legs[i].Definition.Id);
                }

                return sb.ToString();
            }
        }

        public override string ToString()
        {
            return Path + " " + DistanceKm.ToString("0.#", CultureInfo.InvariantCulture) + " KM";
        }
    }

    /// <summary>
    /// Planificador de itinerarios terrestres sobre la red de rutas (0.0.26). Busca el camino de
    /// menor coste (Dijkstra, sin colas ni asignaciones por nodo salvo el resultado) entre tramos
    /// transitables. El coste de un tramo es su tiempo en horas más el peso del criterio por el
    /// riesgo expresado como −ln(1 − r), de modo que el riesgo acumulado del itinerario es aditivo:
    /// RÁPIDA solo mira el tiempo; SEGURA hace que el riesgo domine; EQUILIBRADA canjea seis horas
    /// por unidad de riesgo logarítmico (≈ 3,6 min por punto porcentual de riesgo).
    /// Los empates se resuelven por índice de nodo y de tramo: el resultado es determinista.
    /// </summary>
    /// <summary>
    /// Supuesto sobre una ruta para planificar "qué pasaría si" (0.0.37): la ruta abierta, con otro
    /// firme o con otro factor de puestos de control, sin tocar el estado de la red.
    /// </summary>
    public sealed class RouteVariant
    {
        public RouteVariant(RouteEdgeState edge, bool opened, RoadClass road, double fortification)
        {
            Edge = edge;
            Opened = opened;
            Road = road;
            Fortification = fortification;
        }

        public RouteEdgeState Edge { get; }

        public bool Opened { get; }

        public RoadClass Road { get; }

        public double Fortification { get; }

        /// <summary>La ruta tal y como estaría tras la obra indicada.</summary>
        public static RouteVariant After(RouteEdgeState edge, RoadWorkDefinition work)
        {
            if (edge == null || work == null) return null;
            switch (work.Kind)
            {
                case RoadWorkKind.Open: return new RouteVariant(edge, true, edge.Road, edge.Fortification);
                case RoadWorkKind.Pave: return new RouteVariant(edge, edge.Opened, RoadClasses.Improved(edge.Road), edge.Fortification);
                default: return new RouteVariant(edge, edge.Opened, edge.Road, edge.Fortification * work.RiskFactor);
            }
        }
    }

    public static class RoutePlanner
    {
        /// <summary>Horas de tránsito que vale una unidad de riesgo logarítmico, por criterio.</summary>
        public static double RiskWeight(RouteCriterion criterion)
        {
            switch (criterion)
            {
                case RouteCriterion.Fastest: return 0;
                case RouteCriterion.Safest: return 200;
                default: return 6;
            }
        }

        public static string Label(RouteCriterion criterion)
        {
            switch (criterion)
            {
                case RouteCriterion.Fastest: return "RÁPIDA";
                case RouteCriterion.Safest: return "SEGURA";
                default: return "EQUILIBRADA";
            }
        }

        /// <summary>Coste de un tramo para el criterio y la marcha indicados.</summary>
        public static double Cost(RouteNetworkState network, RouteEdgeState edge, double speedKmh, RouteCriterion criterion)
        {
            return Cost(network, edge, speedKmh, criterion, null);
        }

        private static double Cost(RouteNetworkState network, RouteEdgeState edge, double speedKmh, RouteCriterion criterion, RouteVariant variant)
        {
            double risk = RiskOf(network, edge, variant);
            return HoursOf(network, edge, speedKmh, variant) + RiskWeight(criterion) * -Math.Log(1 - risk);
        }

        /// <summary>Transitable, teniendo en cuenta el supuesto (null: estado real).</summary>
        public static bool Passable(RouteEdgeState edge, RouteVariant variant)
        {
            if (variant == null || variant.Edge != edge) return edge.Passable;
            return variant.Opened && edge.Status != RouteStatus.Blocked && !edge.Closed;
        }

        private static double HoursOf(RouteNetworkState network, RouteEdgeState edge, double speedKmh, RouteVariant variant)
        {
            if (variant == null || variant.Edge != edge) return network.Hours(edge, speedKmh);
            return edge.Definition.DistanceKm / network.SpeedOn(edge, speedKmh, variant.Road);
        }

        private static double RiskOf(RouteNetworkState network, RouteEdgeState edge, RouteVariant variant)
        {
            if (variant == null || variant.Edge != edge) return network.Risk(edge);
            return network.Risk(edge, network.Phase, variant.Fortification);
        }

        /// <summary>Itinerario con el criterio vigente del centro de control.</summary>
        public static RoutePlan Plan(RouteNetworkState network, RouteNodeDefinition from, RouteNodeDefinition to, double speedKmh)
        {
            return Plan(network, from, to, speedKmh, network.Criterion);
        }

        public static RoutePlan Plan(RouteNetworkState network, RouteNodeDefinition from, RouteNodeDefinition to, double speedKmh, RouteCriterion criterion)
        {
            return Plan(network, from, to, speedKmh, criterion, null);
        }

        /// <summary>Itinerario con un supuesto sobre una ruta (0.0.37; null: estado real).</summary>
        public static RoutePlan Plan(RouteNetworkState network, RouteNodeDefinition from, RouteNodeDefinition to, double speedKmh, RouteCriterion criterion,
            RouteVariant variant)
        {
            if (network == null) throw new ArgumentNullException(nameof(network));
            if (from == null) throw new ArgumentNullException(nameof(from));
            if (to == null) throw new ArgumentNullException(nameof(to));
            if (!Search(network, from, to, speedKmh, criterion, variant))
            {
                return new RoutePlan(from, to, criterion, speedKmh, Array.Empty<RouteNodeDefinition>(), null, 0, 0, 1);
            }

            var nodes = new List<RouteNodeDefinition>();
            var legs = new List<RouteEdgeState>();
            Trace(network, from, to, nodes, legs);
            return Measure(network, from, to, criterion, speedKmh, nodes, legs, variant);
        }

        /// <summary>
        /// El itinerario de <see cref="Plan(RouteNetworkState, RouteNodeDefinition, RouteNodeDefinition, double, RouteCriterion)"/>
        /// sin crear el plan (0.0.89): deja en <paramref name="nodes"/> y <paramref name="legs"/>, que vacía antes, los nodos y
        /// los tramos del origen al destino, y da su distancia, sus horas y su riesgo con las mismas sumas en el mismo orden.
        /// Sin ruta deja las listas vacías, 0 km, 0 h y riesgo 1, y devuelve false.
        /// </summary>
        public static bool PlanInto(RouteNetworkState network, RouteNodeDefinition from, RouteNodeDefinition to, double speedKmh, RouteCriterion criterion,
            List<RouteNodeDefinition> nodes, List<RouteEdgeState> legs, out double km, out double hours, out double risk)
        {
            if (network == null) throw new ArgumentNullException(nameof(network));
            if (from == null) throw new ArgumentNullException(nameof(from));
            if (to == null) throw new ArgumentNullException(nameof(to));
            if (nodes == null) throw new ArgumentNullException(nameof(nodes));
            if (legs == null) throw new ArgumentNullException(nameof(legs));
            nodes.Clear();
            legs.Clear();
            if (!Search(network, from, to, speedKmh, criterion, null))
            {
                km = hours = 0;
                risk = 1;
                return false;
            }

            Trace(network, from, to, nodes, legs);
            Sum(network, legs, speedKmh, null, out km, out hours, out risk);
            return true;
        }

        /// <summary>Nodos y tramos de la última búsqueda, del origen al destino.</summary>
        private static void Trace(RouteNetworkState network, RouteNodeDefinition from, RouteNodeDefinition to, List<RouteNodeDefinition> nodes, List<RouteEdgeState> legs)
        {
            RouteEdgeState[] via = network.SearchVia;
            RouteNodeDefinition at = to;
            nodes.Add(at);
            while (at != from)
            {
                RouteEdgeState e = via[at.Index];
                legs.Add(e);
                at = e.Definition.Other(at);
                nodes.Add(at);
            }

            nodes.Reverse();
            legs.Reverse();
        }

        /// <summary>
        /// Tramos del itinerario que daría <see cref="Plan(RouteNetworkState, RouteNodeDefinition, RouteNodeDefinition, double, RouteCriterion, RouteVariant)"/>,
        /// del origen al destino, sin componerlo (0.0.89). Los deja en <see cref="RouteNetworkState.SearchLegs"/>,
        /// que vale hasta la siguiente búsqueda en la red, y devuelve cuántos son (−1 sin ruta).
        /// Sirve para puntuar itinerarios que casi nunca se usan: se compone solo el elegido.
        /// </summary>
        internal static int Legs(RouteNetworkState network, RouteNodeDefinition from, RouteNodeDefinition to, double speedKmh, RouteCriterion criterion,
            RouteVariant variant)
        {
            if (!Search(network, from, to, speedKmh, criterion, variant)) return -1;
            RouteEdgeState[] via = network.SearchVia;
            RouteEdgeState[] legs = network.SearchLegs;
            int count = 0;
            RouteNodeDefinition at = to;
            while (at != from)
            {
                RouteEdgeState e = via[at.Index];
                legs[count++] = e;
                at = e.Definition.Other(at);
            }

            Array.Reverse(legs, 0, count);
            return count;
        }

        /// <summary>
        /// Camino de menor coste (Dijkstra) en las tablas de la red: deja en
        /// <see cref="RouteNetworkState.SearchVia"/> el tramo de llegada a cada nodo alcanzado.
        /// Desde la 0.0.89 usa los búferes de la red, sin crear sus tablas en cada itinerario.
        /// </summary>
        private static bool Search(RouteNetworkState network, RouteNodeDefinition from, RouteNodeDefinition to, double speedKmh, RouteCriterion criterion,
            RouteVariant variant)
        {
            int n = network.Catalog.RouteNodes.Count;
            double[] cost = network.SearchCost;
            bool[] done = network.SearchSeen;
            RouteEdgeState[] via = network.SearchVia;
            Array.Clear(done, 0, n);
            Array.Clear(via, 0, n);
            for (int i = 0; i < n; i++) cost[i] = double.PositiveInfinity;
            cost[from.Index] = 0;
            for (int step = 0; step < n; step++)
            {
                int best = -1;
                for (int i = 0; i < n; i++)
                {
                    if (!done[i] && !double.IsPositiveInfinity(cost[i]) && (best < 0 || cost[i] < cost[best])) best = i;
                }

                if (best < 0 || best == to.Index) break;
                done[best] = true;
                RouteNodeDefinition node = network.Catalog.RouteNodes[best];
                IReadOnlyList<RouteEdgeState> edges = network.EdgesOf(node);
                for (int k = 0; k < edges.Count; k++)
                {
                    RouteEdgeState e = edges[k];
                    if (!Passable(e, variant)) continue;
                    int j = e.Definition.Other(node).Index;
                    if (done[j]) continue;
                    double c = cost[best] + Cost(network, e, speedKmh, criterion, variant);
                    if (c < cost[j])
                    {
                        cost[j] = c;
                        via[j] = e;
                    }
                }
            }

            return !double.IsPositiveInfinity(cost[to.Index]);
        }

        /// <summary>Distancia, tiempo y riesgo acumulado de un itinerario dado.</summary>
        internal static RoutePlan Measure(RouteNetworkState network, RouteNodeDefinition from, RouteNodeDefinition to, RouteCriterion criterion,
            double speedKmh, List<RouteNodeDefinition> nodes, List<RouteEdgeState> legs, RouteVariant variant = null)
        {
            Sum(network, legs, speedKmh, variant, out double km, out double hours, out double risk);
            return new RoutePlan(from, to, criterion, speedKmh, nodes, legs, km, hours, risk);
        }

        private static void Sum(RouteNetworkState network, List<RouteEdgeState> legs, double speedKmh, RouteVariant variant, out double km, out double hours, out double risk)
        {
            double k = 0, h = 0, safe = 1;
            for (int i = 0; i < legs.Count; i++)
            {
                k += legs[i].Definition.DistanceKm;
                h += HoursOf(network, legs[i], speedKmh, variant);
                safe *= 1 - RiskOf(network, legs[i], variant);
            }

            km = k;
            hours = h;
            risk = 1 - safe;
        }

        /// <summary>Hay algún itinerario transitable entre los dos nodos (recorrido en anchura).</summary>
        public static bool Connected(RouteNetworkState network, RouteNodeDefinition from, RouteNodeDefinition to)
        {
            return Connected(network, from, to, null, null);
        }

        /// <summary>
        /// Conectividad con un supuesto (null: estado real) y sin la ruta <paramref name="without"/> (0.0.37).
        /// Desde la 0.0.89 recorre con los búferes de la red: cada nodo entra en la cola una sola
        /// vez, así que basta una cola del tamaño del catálogo, y no se asigna memoria.
        /// </summary>
        public static bool Connected(RouteNetworkState network, RouteNodeDefinition from, RouteNodeDefinition to, RouteVariant variant, RouteEdgeState without)
        {
            if (from == to) return true;
            bool[] seen = network.SearchSeen;
            RouteNodeDefinition[] queue = network.SearchQueue;
            Array.Clear(seen, 0, seen.Length);
            int head = 0, tail = 0;
            seen[from.Index] = true;
            queue[tail++] = from;
            while (head < tail)
            {
                RouteNodeDefinition node = queue[head++];
                IReadOnlyList<RouteEdgeState> edges = network.EdgesOf(node);
                for (int k = 0; k < edges.Count; k++)
                {
                    if (edges[k] == without || !Passable(edges[k], variant)) continue;
                    RouteNodeDefinition other = edges[k].Definition.Other(node);
                    if (seen[other.Index]) continue;
                    if (other == to) return true;
                    seen[other.Index] = true;
                    queue[tail++] = other;
                }
            }

            return false;
        }

        /// <summary>
        /// Vehículo de referencia para tiempos del mapa: el terrestre de carga general con mayor
        /// carga útil (null si el catálogo no tiene ninguno).
        /// </summary>
        public static VehicleDefinition ReferenceVehicle(IReadOnlyList<VehicleDefinition> vehicles)
        {
            VehicleDefinition best = null;
            for (int i = 0; i < vehicles.Count; i++)
            {
                VehicleDefinition v = vehicles[i];
                if (v.Airborne || v.Cargo != CargoRestriction.General) continue;
                if (best == null || v.PayloadKg > best.PayloadKg) best = v;
            }

            return best;
        }
    }
}
