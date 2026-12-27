using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Validación cruzada del mapa táctico de rutas (0.0.26): una sola Base Central, un puesto
    /// avanzado por sector, indicativos únicos, sin tramos repetidos, plano coherente con las
    /// distancias por carretera, red conexa desde Base Central y distancia mínima por carretera a
    /// cada puesto igual a la distancia del sector (sectors.json no puede contradecir la red).
    /// </summary>
    internal static class RouteCatalogValidator
    {
        /// <summary>Tolerancia entre la distancia del sector y la ruta mínima de la red, en km.</summary>
        public const double DistanceToleranceKm = 0.5;

        public static void Validate(CatalogReader r, List<SectorDefinition> sectors, List<RouteNodeDefinition> nodes, List<RouteDefinition> routes)
        {
            if (nodes.Count == 0 && routes.Count == 0) return;
            RouteNodeDefinition origin = null;
            int bases = 0;
            var callsigns = new HashSet<string>(StringComparer.Ordinal);
            var served = new Dictionary<string, RouteNodeDefinition>(StringComparer.Ordinal);
            foreach (RouteNodeDefinition n in nodes)
            {
                string where = "routenodes.json [" + n.Id + "]: ";
                if (n.Kind == RouteNodeKind.Base)
                {
                    bases++;
                    origin = n;
                    if (Math.Abs(n.X) > 1e-9 || Math.Abs(n.Y) > 1e-9) r.Error(where + "Base Central es el origen del plano (x = 0, y = 0).");
                }

                if (!callsigns.Add(n.Callsign)) r.Error(where + "indicativo duplicado '" + n.Callsign + "'.");
                if (n.Sector != null)
                {
                    if (served.ContainsKey(n.Sector.Id)) r.Error(where + "el sector " + n.Sector.Id + " ya tiene puesto avanzado.");
                    else served[n.Sector.Id] = n;
                    if (n.Callsign != n.Sector.Callsign) r.Error(where + "el indicativo del puesto debe ser el del sector (" + n.Sector.Callsign + ").");
                }
            }

            if (bases != 1) r.Error("routenodes.json: se requiere exactamente una Base Central (hay " + bases + ").");
            foreach (SectorDefinition s in sectors)
            {
                if (!served.ContainsKey(s.Id)) r.Error("routenodes.json: el sector " + s.Id + " no tiene puesto avanzado.");
            }

            var pairs = new HashSet<string>(StringComparer.Ordinal);
            foreach (RouteDefinition e in routes)
            {
                string where = "routes.json [" + e.Id + "]: ";
                string a = string.CompareOrdinal(e.From.Id, e.To.Id) < 0 ? e.From.Id : e.To.Id;
                string b = a == e.From.Id ? e.To.Id : e.From.Id;
                if (!pairs.Add(a + "|" + b)) r.Error(where + "tramo repetido entre " + a + " y " + b + ".");
                double straight = e.From.StraightKm(e.To);
                if (straight > e.DistanceKm + DistanceToleranceKm)
                {
                    r.Error(where + "la línea recta en el plano (" + F1(straight) + " km) supera la distancia por carretera (" + F1(e.DistanceKm) + " km).");
                }
            }

            if (bases != 1) return;
            // La referencia de los sectores es la red principal: las vías secundarias (0.0.37) no cuentan.
            double[] distance = ShortestKm(origin, nodes, routes.FindAll(x => !x.Secondary));
            for (int i = 0; i < nodes.Count; i++)
            {
                RouteNodeDefinition n = nodes[i];
                if (double.IsPositiveInfinity(distance[i]))
                {
                    r.Error("routenodes.json [" + n.Id + "]: sin ruta de la red principal desde Base Central.");
                    continue;
                }

                if (n.Sector != null && Math.Abs(distance[i] - n.Sector.DistanceKm) > DistanceToleranceKm)
                {
                    r.Error("routenodes.json [" + n.Id + "]: la ruta mínima desde Base Central mide " + F1(distance[i]) + " km y sectors.json declara "
                        + F1(n.Sector.DistanceKm) + " km para " + n.Sector.Id + ".");
                }
            }
        }

        /// <summary>Distancias mínimas por carretera desde <paramref name="origin"/> (Dijkstra; infinito si no hay ruta).</summary>
        internal static double[] ShortestKm(RouteNodeDefinition origin, List<RouteNodeDefinition> nodes, List<RouteDefinition> routes)
        {
            var distance = new double[nodes.Count];
            var done = new bool[nodes.Count];
            for (int i = 0; i < distance.Length; i++) distance[i] = double.PositiveInfinity;
            distance[nodes.IndexOf(origin)] = 0;
            for (int step = 0; step < nodes.Count; step++)
            {
                int best = -1;
                for (int i = 0; i < nodes.Count; i++)
                {
                    if (!done[i] && !double.IsPositiveInfinity(distance[i]) && (best < 0 || distance[i] < distance[best])) best = i;
                }

                if (best < 0) break;
                done[best] = true;
                foreach (RouteDefinition e in routes)
                {
                    RouteNodeDefinition other = e.Other(nodes[best]);
                    if (other == null) continue;
                    int j = nodes.IndexOf(other);
                    if (distance[best] + e.DistanceKm < distance[j]) distance[j] = distance[best] + e.DistanceKm;
                }
            }

            return distance;
        }

        private static string F1(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);
    }
}
