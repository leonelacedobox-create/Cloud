using System.Globalization;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de obra de vías (0.0.37).</summary>
    public enum RoadWorkKind
    {
        /// <summary>Apertura de una vía secundaria: la deja transitable.</summary>
        Open = 0,

        /// <summary>Afirmado: sube una clase el firme (pista → carretera → autovía).</summary>
        Pave = 1,

        /// <summary>Puestos de control a lo largo de la ruta: multiplica su riesgo base.</summary>
        Fortify = 2,
    }

    public static class RoadWorkKinds
    {
        public static string Label(RoadWorkKind kind)
        {
            switch (kind)
            {
                case RoadWorkKind.Open: return "APERTURA";
                case RoadWorkKind.Pave: return "AFIRMADO";
                default: return "PUESTOS DE CONTROL";
            }
        }
    }

    /// <summary>
    /// Obra de vías del catálogo (roadworks.json, 0.0.37): una ruta, una clase de obra, material
    /// entregado al ordenarla, horas de reconocimiento y horas de obra de una sección de zapadores.
    /// </summary>
    public sealed class RoadWorkDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        public RoadWorkKind Kind { get; internal set; }

        public RouteDefinition Route { get; internal set; }

        /// <summary>Obra que debe estar terminada antes (vacío si ninguna).</summary>
        public string RequiresId { get; internal set; }

        /// <summary>Obra previa resuelta tras la validación (null si ninguna).</summary>
        public RoadWorkDefinition Requires { get; internal set; }

        public ItemBundle Cost { get; internal set; }

        /// <summary>Reconocimiento de la traza antes de la obra (horas de sección).</summary>
        public double ReconHours { get; internal set; }

        /// <summary>Obra propiamente dicha (horas de sección a pleno rendimiento).</summary>
        public double BuildHours { get; internal set; }

        /// <summary>Factor del riesgo base de la ruta tras los puestos de control (1 en otras obras).</summary>
        public double RiskFactor { get; internal set; }

        /// <summary>Autorización adicional (vacío: basta la de obras de vías).</summary>
        public string Unlock { get; internal set; }

        public int Index { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        public double ReconMinutes => ReconHours * 60;

        public double BuildMinutes => BuildHours * 60;

        /// <summary>Efecto en una línea: "ABRE DF–HC · CARRETERA · 20 KM".</summary>
        public string EffectText
        {
            get
            {
                RouteDefinition r = Route;
                string ends = r.From.Callsign + "–" + r.To.Callsign;
                switch (Kind)
                {
                    case RoadWorkKind.Open:
                        return "ABRE " + ends + " · " + RoadClasses.Label(r.Road) + " · " + r.DistanceKm.ToString("0.#", CultureInfo.InvariantCulture) + " KM";
                    case RoadWorkKind.Pave:
                        RoadClass from = r.Road;
                        RoadClass to = RoadClasses.Improved(from);
                        return RoadClasses.Label(from) + " → " + RoadClasses.Label(to) + " EN " + ends + ": MARCHA ×"
                            + (RoadClasses.SpeedFactor(to) / RoadClasses.SpeedFactor(from)).ToString("0.00", CultureInfo.InvariantCulture) + ", DESGASTE ×"
                            + (RoadClasses.WearFactor(to) / RoadClasses.WearFactor(from)).ToString("0.00", CultureInfo.InvariantCulture);
                    default:
                        return "RIESGO BASE DE " + ends + " ×" + RiskFactor.ToString("0.00", CultureInfo.InvariantCulture);
                }
            }
        }

        public override string ToString() => Id;
    }
}
