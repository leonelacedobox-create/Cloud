using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Logistics.Routes
{
    /// <summary>Ruta cuya pérdida deja sin conexión terrestre a uno o más puestos avanzados.</summary>
    public sealed class RouteWeakPoint
    {
        internal RouteWeakPoint(RouteEdgeState edge, List<RouteNodeDefinition> outposts)
        {
            Edge = edge;
            Outposts = outposts;
        }

        public RouteEdgeState Edge { get; }

        /// <summary>Puestos conectados hoy que quedarían aislados sin esta ruta.</summary>
        public IReadOnlyList<RouteNodeDefinition> Outposts { get; }

        /// <summary>"PN, DF".</summary>
        public string Callsigns
        {
            get
            {
                var parts = new string[Outposts.Count];
                for (int i = 0; i < Outposts.Count; i++) parts[i] = Outposts[i].Callsign;
                return string.Join(", ", parts);
            }
        }
    }

    /// <summary>
    /// Redundancia de la red (0.0.37): puntos únicos de fallo, es decir, rutas transitables cuyo
    /// corte aislaría de Base Central a algún puesto avanzado hoy conectado. Admite el supuesto de
    /// una obra de vías para medir lo que aportaría. Recorridos en anchura sobre una red de una
    /// decena de nodos: uso de presentación e informes, no por minuto.
    /// </summary>
    public static class RouteRedundancy
    {
        public static List<RouteWeakPoint> WeakPoints(RouteNetworkState network, RouteVariant variant = null)
        {
            var result = new List<RouteWeakPoint>();
            if (network == null || !network.HasNetwork) return result;
            var connected = new List<RouteNodeDefinition>();
            for (int i = 0; i < network.Outposts.Count; i++)
            {
                RouteNodeDefinition node = network.Outposts[i].Node;
                if (RoutePlanner.Connected(network, network.Base, node, variant, null)) connected.Add(node);
            }

            for (int e = 0; e < network.Edges.Count; e++)
            {
                RouteEdgeState edge = network.Edges[e];
                if (!RoutePlanner.Passable(edge, variant)) continue;
                List<RouteNodeDefinition> lost = null;
                for (int i = 0; i < connected.Count; i++)
                {
                    if (RoutePlanner.Connected(network, network.Base, connected[i], variant, edge)) continue;
                    if (lost == null) lost = new List<RouteNodeDefinition>();
                    lost.Add(connected[i]);
                }

                if (lost != null) result.Add(new RouteWeakPoint(edge, lost));
            }

            return result;
        }

        /// <summary>Puestos (sin repetir, en orden del catálogo) expuestos a algún punto único de fallo.</summary>
        public static List<RouteNodeDefinition> Exposed(List<RouteWeakPoint> weakPoints)
        {
            var result = new List<RouteNodeDefinition>();
            for (int i = 0; i < weakPoints.Count; i++)
            {
                for (int k = 0; k < weakPoints[i].Outposts.Count; k++)
                {
                    RouteNodeDefinition n = weakPoints[i].Outposts[k];
                    if (!result.Contains(n)) result.Add(n);
                }
            }

            result.Sort((a, b) => a.Order.CompareTo(b.Order));
            return result;
        }
    }
}
