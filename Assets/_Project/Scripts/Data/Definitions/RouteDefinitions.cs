using System;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Función de un nodo del mapa táctico de rutas (0.0.26).</summary>
    public enum RouteNodeKind
    {
        /// <summary>Base Central: origen de todo convoy. Exactamente uno.</summary>
        Base = 0,

        /// <summary>Depósito intermedio: nudo de paso y, desde 0.0.32, reserva cerca del frente.</summary>
        Depot = 1,

        /// <summary>Puesto avanzado: punto de entrega de un sector del perímetro.</summary>
        Outpost = 2,
    }

    /// <summary>Clase de vía de una ruta: fija la velocidad relativa y el desgaste del firme.</summary>
    public enum RoadClass
    {
        Highway = 0,
        Road = 1,
        Track = 2,
    }

    /// <summary>Factores de diseño por clase de vía.</summary>
    public static class RoadClasses
    {
        /// <summary>Fracción de la velocidad de marcha del vehículo que permite la vía.</summary>
        public static double SpeedFactor(RoadClass road)
        {
            switch (road)
            {
                case RoadClass.Highway: return 1.0;
                case RoadClass.Road: return 0.8;
                default: return 0.55;
            }
        }

        /// <summary>Propensión relativa del firme a degradarse.</summary>
        public static double WearFactor(RoadClass road)
        {
            switch (road)
            {
                case RoadClass.Highway: return 0.5;
                case RoadClass.Road: return 1.0;
                default: return 2.0;
            }
        }

        /// <summary>Pendiente de la congestión: por cada capacidad completa de más, la marcha se divide por 1 + 0,5.</summary>
        public const double CongestionSlope = 0.5;

        /// <summary>Carga desde la que una ruta se tiene por densa (fracción de su capacidad).</summary>
        public const double DenseLoad = 0.5;

        /// <summary>
        /// Convoyes que la vía admite a la vez sin estorbarse (0.0.81): por encima, la marcha de todos cae según
        /// <see cref="CongestionFactor"/>.
        /// </summary>
        public static int Capacity(RoadClass road)
        {
            switch (road)
            {
                case RoadClass.Highway: return 8;
                case RoadClass.Road: return 5;
                default: return 3;
            }
        }

        /// <summary>Carga de la vía: convoyes en ella entre su capacidad.</summary>
        public static double Load(RoadClass road, int traffic) => Math.Max(0, traffic) / (double)Capacity(road);

        /// <summary>Factor de marcha por congestión: 1 hasta la capacidad; 1 / (1 + 0,5 × exceso) por encima.</summary>
        public static double CongestionFactor(RoadClass road, int traffic)
        {
            double load = Load(road, traffic);
            return load <= 1 ? 1 : 1 / (1 + CongestionSlope * (load - 1));
        }

        /// <summary>Clase de firme tras un afirmado (0.0.37): pista → carretera → autovía.</summary>
        public static RoadClass Improved(RoadClass road)
        {
            switch (road)
            {
                case RoadClass.Track: return RoadClass.Road;
                default: return RoadClass.Highway;
            }
        }

        public static string Label(RoadClass road)
        {
            switch (road)
            {
                case RoadClass.Highway: return "AUTOVÍA";
                case RoadClass.Road: return "CARRETERA";
                default: return "PISTA";
            }
        }
    }

    /// <summary>
    /// Nodo del mapa táctico de rutas (0.0.26): Base Central, depósito intermedio o puesto avanzado
    /// de un sector. Las coordenadas son kilómetros sobre el plano (x al este, y al norte) con Base
    /// Central en el origen; la distancia en línea recta nunca supera la distancia por carretera.
    /// </summary>
    public sealed class RouteNodeDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        /// <summary>Indicativo de radio; en un puesto avanzado, el del sector.</summary>
        public string Callsign { get; internal set; }

        public RouteNodeKind Kind { get; internal set; }

        /// <summary>Sector servido (solo puestos avanzados).</summary>
        public SectorDefinition Sector { get; internal set; }

        /// <summary>Kilómetros al este de Base Central.</summary>
        public double X { get; internal set; }

        /// <summary>Kilómetros al norte de Base Central.</summary>
        public double Y { get; internal set; }

        /// <summary>Posición en la tabla de nodos (orden del catálogo).</summary>
        public int Index { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        /// <summary>Distancia en línea recta a otro nodo, en km.</summary>
        public double StraightKm(RouteNodeDefinition other)
        {
            double dx = other.X - X;
            double dy = other.Y - Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        public override string ToString() => Id;
    }

    /// <summary>
    /// Ruta (arista) del mapa táctico (0.0.26): tramo de doble sentido entre dos nodos con su
    /// distancia por carretera, clase de vía y riesgo base por tránsito (probabilidad de incidente
    /// de un vehículo que la recorre de día, sin actividad hostil ni amenaza de sector).
    /// </summary>
    public sealed class RouteDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        public RouteNodeDefinition From { get; internal set; }

        public RouteNodeDefinition To { get; internal set; }

        public double DistanceKm { get; internal set; }

        public RoadClass Road { get; internal set; }

        /// <summary>Riesgo base por tránsito [0, 0.5].</summary>
        public double BaseRisk { get; internal set; }

        /// <summary>
        /// Vía secundaria (0.0.37): trazado existente pero intransitable hasta que una obra de vías
        /// la abre. No cuenta para la distancia de referencia de los sectores.
        /// </summary>
        public bool Secondary { get; internal set; }

        /// <summary>
        /// Sombra de radio (0.0.39) [0, 0.8]: fracción del alcance de toda estación que se pierde en
        /// la ruta por el relieve (trinchera, valle, casco urbano). 0 en campo abierto.
        /// </summary>
        public double RadioShadow { get; internal set; }

        /// <summary>Posición en la tabla de rutas (orden del catálogo).</summary>
        public int Index { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        /// <summary>Amenaza de los sectores que toca la ruta (la mayor de sus extremos; 1 si no toca ninguno).</summary>
        public double SectorThreat
        {
            get
            {
                double threat = 1.0;
                if (From.Sector != null) threat = Math.Max(threat, From.Sector.ThreatLevel);
                if (To.Sector != null) threat = Math.Max(threat, To.Sector.ThreatLevel);
                return threat;
            }
        }

        /// <summary>Extremo opuesto a <paramref name="node"/> (null si la ruta no lo toca).</summary>
        public RouteNodeDefinition Other(RouteNodeDefinition node)
        {
            if (node == From) return To;
            if (node == To) return From;
            return null;
        }

        public bool Touches(RouteNodeDefinition node) => node == From || node == To;

        public override string ToString() => Id;
    }
}
