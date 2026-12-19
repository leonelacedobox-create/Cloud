using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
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
            double risk = network.Risk(edge);
            return network.Hours(edge, speedKmh) + RiskWeight(criterion) * -Math.Log(1 - risk);
        }

        /// <summary>Itinerario con el criterio vigente del centro de control.</summary>
        public static RoutePlan Plan(RouteNetworkState network, RouteNodeDefinition from, RouteNodeDefinition to, double speedKmh)
        {
            return Plan(network, from, to, speedKmh, network.Criterion);
        }

        public static RoutePlan Plan(RouteNetworkState network, RouteNodeDefinition from, RouteNodeDefinition to, double speedKmh, RouteCriterion criterion)
        {
            if (network == null) throw new ArgumentNullException(nameof(network));
            if (from == null) throw new ArgumentNullException(nameof(from));
            if (to == null) throw new ArgumentNullException(nameof(to));
            int n = network.Catalog.RouteNodes.Count;
            var cost = new double[n];
            var done = new bool[n];
            var via = new RouteEdgeState[n];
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
                    if (!e.Passable) continue;
                    int j = e.Definition.Other(node).Index;
                    if (done[j]) continue;
                    double c = cost[best] + Cost(network, e, speedKmh, criterion);
                    if (c < cost[j])
                    {
                        cost[j] = c;
                        via[j] = e;
                    }
                }
            }

            if (double.IsPositiveInfinity(cost[to.Index]))
            {
                return new RoutePlan(from, to, criterion, speedKmh, new RouteNodeDefinition[0], null, 0, 0, 1);
            }

            var nodes = new List<RouteNodeDefinition>();
            var legs = new List<RouteEdgeState>();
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
            return Measure(network, from, to, criterion, speedKmh, nodes, legs);
        }

        /// <summary>Distancia, tiempo y riesgo acumulado de un itinerario dado.</summary>
        internal static RoutePlan Measure(RouteNetworkState network, RouteNodeDefinition from, RouteNodeDefinition to, RouteCriterion criterion,
            double speedKmh, List<RouteNodeDefinition> nodes, List<RouteEdgeState> legs)
        {
            double km = 0, hours = 0, safe = 1;
            for (int i = 0; i < legs.Count; i++)
            {
                km += legs[i].Definition.DistanceKm;
                hours += network.Hours(legs[i], speedKmh);
                safe *= 1 - network.Risk(legs[i]);
            }

            return new RoutePlan(from, to, criterion, speedKmh, nodes, legs, km, hours, 1 - safe);
        }

        /// <summary>Hay algún itinerario transitable entre los dos nodos (recorrido en anchura).</summary>
        public static bool Connected(RouteNetworkState network, RouteNodeDefinition from, RouteNodeDefinition to)
        {
            if (from == to) return true;
            int n = network.Catalog.RouteNodes.Count;
            var seen = new bool[n];
            var queue = new Queue<RouteNodeDefinition>();
            seen[from.Index] = true;
            queue.Enqueue(from);
            while (queue.Count > 0)
            {
                RouteNodeDefinition node = queue.Dequeue();
                IReadOnlyList<RouteEdgeState> edges = network.EdgesOf(node);
                for (int k = 0; k < edges.Count; k++)
                {
                    if (!edges[k].Passable) continue;
                    RouteNodeDefinition other = edges[k].Definition.Other(node);
                    if (seen[other.Index]) continue;
                    if (other == to) return true;
                    seen[other.Index] = true;
                    queue.Enqueue(other);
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
