using System;
using Retaguardia.Data.Definitions;
using Retaguardia.Logistics.Air;
using Retaguardia.Logistics.Convoys;

namespace Retaguardia.Logistics.Map
{
    /// <summary>Punto del plano de operaciones en las coordenadas de catálogo de los nodos (km, este y norte de Base Central).</summary>
    public readonly struct MapPoint : IEquatable<MapPoint>
    {
        public MapPoint(double x, double y)
        {
            X = x;
            Y = y;
        }

        public double X { get; }

        public double Y { get; }

        public static MapPoint Lerp(MapPoint a, MapPoint b, double t)
        {
            double f = Math.Max(0, Math.Min(1, t));
            return new MapPoint(a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f);
        }

        public double DistanceTo(MapPoint other)
        {
            double dx = other.X - X, dy = other.Y - Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>Distancia al segmento [a, b].</summary>
        public double DistanceToSegment(MapPoint a, MapPoint b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double len = dx * dx + dy * dy;
            if (len < 1e-12) return DistanceTo(a);
            double t = Math.Max(0, Math.Min(1, ((X - a.X) * dx + (Y - a.Y) * dy) / len));
            return DistanceTo(new MapPoint(a.X + dx * t, a.Y + dy * t));
        }

        public bool Equals(MapPoint other) => X.Equals(other.X) && Y.Equals(other.Y);

        public override bool Equals(object obj) => obj is MapPoint p && Equals(p);

        public override int GetHashCode() => X.GetHashCode() * 397 ^ Y.GetHashCode();

        public override string ToString() => "(" + X.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture) + ", "
            + Y.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture) + ")";
    }

    /// <summary>
    /// Situación geográfica de nodos, convoyes y vuelos en el plano de operaciones (0.0.36). C# puro:
    /// los convoyes se sitúan sobre el tramo que recorren según los kilómetros hechos en él; los
    /// vuelos, sobre la recta Base Central–puesto según la fase y los kilómetros que les faltan.
    /// </summary>
    public static class MapGeometry
    {
        public static MapPoint Of(RouteNodeDefinition node) => node == null ? default : new MapPoint(node.X, node.Y);

        /// <summary>Punto de la ruta a la fracción <paramref name="fraction"/> de su trazado, de <c>From</c> a <c>To</c>.</summary>
        public static MapPoint OnRoute(RouteDefinition route, double fraction) => MapPoint.Lerp(Of(route.From), Of(route.To), fraction);

        /// <summary>Punto a <paramref name="km"/> kilómetros de <paramref name="from"/> por la ruta.</summary>
        public static MapPoint Along(RouteDefinition route, RouteNodeDefinition from, double km)
        {
            RouteNodeDefinition start = from == route.To ? route.To : route.From;
            double t = route.DistanceKm > 1e-9 ? km / route.DistanceKm : 0;
            return MapPoint.Lerp(Of(start), Of(route.Other(start)), t);
        }

        /// <summary>Situación del convoy: en el muelle al cargar, en el puesto al descargar y sobre el tramo en marcha.</summary>
        public static MapPoint Of(Convoy convoy)
        {
            if (convoy == null) return default;
            switch (convoy.Phase)
            {
                case ConvoyPhase.Loading: return Of(convoy.Origin);
                case ConvoyPhase.Unloading: return Of(convoy.Target);
            }

            RouteNodeDefinition at = convoy.At ?? (convoy.Phase == ConvoyPhase.Return ? convoy.Target : convoy.Origin);
            return convoy.Leg != null ? Along(convoy.Leg.Definition, at, convoy.LegKm) : Of(at);
        }

        /// <summary>Fracción del tramo actual hecha por el convoy, contada desde el nodo de salida (0 sin tramo).</summary>
        public static double LegFraction(Convoy convoy)
        {
            if (convoy?.Leg == null || convoy.Leg.Definition.DistanceKm <= 1e-9) return 0;
            return Math.Max(0, Math.Min(1, convoy.LegKm / convoy.Leg.Definition.DistanceKm));
        }

        /// <summary>Fracción del tramo actual medida de <c>From</c> a <c>To</c> de la ruta.</summary>
        public static double RouteFraction(Convoy convoy)
        {
            if (convoy?.Leg == null) return 0.5;
            double f = LegFraction(convoy);
            return convoy.At == convoy.Leg.Definition.To ? 1 - f : f;
        }

        /// <summary>Rumbo de marcha (vector unitario; cero parado o sin tramo).</summary>
        public static MapPoint Heading(Convoy convoy)
        {
            if (convoy?.Leg == null || !convoy.Moving) return default;
            RouteDefinition route = convoy.Leg.Definition;
            RouteNodeDefinition start = convoy.At == route.To ? route.To : route.From;
            return Unit(Of(start), Of(route.Other(start)));
        }

        /// <summary>Situación del vuelo: carga en Base Central, recta de ida y vuelta según los km que faltan, y sobre el puesto.</summary>
        public static MapPoint Of(AirSortie sortie, RouteNodeDefinition origin)
        {
            if (sortie == null) return default;
            MapPoint home = Of(origin);
            MapPoint target = Of(sortie.Target);
            double flown = sortie.DistanceKm > 1e-9 ? 1 - sortie.LegKm / sortie.DistanceKm : 1;
            switch (sortie.Phase)
            {
                case AirPhase.Loading: return home;
                case AirPhase.Outbound: return MapPoint.Lerp(home, target, flown);
                case AirPhase.OverTarget: return target;
                default: return MapPoint.Lerp(target, home, flown);
            }
        }

        /// <summary>Rumbo del vuelo (cero en carga o sobre el puesto).</summary>
        public static MapPoint Heading(AirSortie sortie, RouteNodeDefinition origin)
        {
            if (sortie == null) return default;
            if (sortie.Phase == AirPhase.Outbound) return Unit(Of(origin), Of(sortie.Target));
            if (sortie.Phase == AirPhase.Return) return Unit(Of(sortie.Target), Of(origin));
            return default;
        }

        private static MapPoint Unit(MapPoint a, MapPoint b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            return len < 1e-9 ? default : new MapPoint(dx / len, dy / len);
        }

        /// <summary>
        /// Fracción determinista del trazado para una incidencia de la red sin convoy presente: varía
        /// con la ruta y el contador de sucesos, sin consumir azar.
        /// </summary>
        public static double Spot(RouteDefinition route, int salt)
        {
            int index = route?.Index ?? 0;
            int h = Math.Abs(unchecked(index * 7919 + salt * 104729 + 31)) % 1000;
            return 0.2 + 0.6 * h / 1000.0;
        }
    }
}
