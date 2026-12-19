using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Logistics.Convoys
{
    /// <summary>
    /// Riesgo en ruta de los convoyes (0.0.30): fórmulas puras de contacto, protección y avería.
    /// <list type="bullet">
    /// <item>El riesgo de cada tramo (<see cref="RouteNetworkState.Risk(RouteEdgeState)"/>) es la
    /// probabilidad de contacto en un tránsito completo; se reparte por kilómetro, de modo que
    /// recorrer el tramo a trozos da la misma probabilidad total.</item>
    /// <item>La protección del convoy es el blindaje máximo de sus unidades. Con una unidad blindada
    /// (blindaje ≥ <see cref="EscortArmor"/>) el convoy va escoltado: rechaza el ataque sin perder
    /// carga, con la mitad de detención y de daños.</item>
    /// <item>Las averías dependen del firme, del estado del chasis y de la carga de cada unidad.</item>
    /// </list>
    /// </summary>
    public static class ConvoyHazards
    {
        /// <summary>Flujo de azar propio del riesgo en ruta.</summary>
        public const string RandomStream = "log.convoys.risk";

        /// <summary>Blindaje a partir del cual una unidad del convoy actúa como escolta.</summary>
        public const double EscortArmor = 0.4;

        public const double MinContactMinutes = 10;

        public const double MaxContactMinutes = 40;

        /// <summary>Detención y daños relativos de un convoy escoltado.</summary>
        public const double EscortFactor = 0.5;

        /// <summary>Fracción mínima de cada línea de carga perdida en una emboscada sin escolta (antes de blindaje).</summary>
        public const double MinLoss = 0.10;

        public const double MaxLoss = 0.35;

        /// <summary>
        /// Daño de chasis por unidad en una emboscada (antes de blindaje). Moderado mientras el
        /// parque no tenga taller de chasis.
        /// </summary>
        public const double MinDamage = 0.02;

        public const double MaxDamage = 0.08;

        /// <summary>Actividad hostil que suma la emboscada al tramo.</summary>
        public const double AmbushActivity = 0.5;

        /// <summary>Probabilidad de que los vehículos calcinados de un convoy sin escolta corten la vía.</summary>
        public const double WreckChance = 0.15;

        public const double MinWreckMinutes = 180;

        public const double MaxWreckMinutes = 360;

        /// <summary>Averías por unidad y kilómetro en carretera, con el chasis nuevo y a plena carga.</summary>
        public const double BreakdownPerKm = 0.0012;

        /// <summary>Peso del desgaste del chasis: con condición c el riesgo se multiplica por 1 + 3·(1 − c).</summary>
        public const double ConditionWeight = 3;

        /// <summary>Riesgo de avería en vacío respecto al de plena carga.</summary>
        public const double EmptyBreakdownFactor = 0.7;

        public const double MinRepairMinutes = 20;

        public const double MaxRepairMinutes = 60;

        /// <summary>Lotes de repuestos de la carga que consume una reparación en ruta.</summary>
        public const double RepairParts = 2;

        /// <summary>Tiempo de reparación relativo con repuestos a bordo.</summary>
        public const double PartsRepairFactor = 0.5;

        /// <summary>Probabilidad de que la avería sea grave (unidad a remolque).</summary>
        public const double SevereChance = 0.10;

        /// <summary>Daño de chasis de una avería grave.</summary>
        public const double SevereDamage = 0.15;

        /// <summary>Causas de avería para los partes de radio.</summary>
        public static readonly string[] BreakdownCauses =
        {
            "FALLO DE TRANSMISIÓN",
            "SOBRECALENTAMIENTO DEL MOTOR",
            "REVENTÓN Y LLANTA DAÑADA",
            "FALLO DE INYECCIÓN",
            "SUSPENSIÓN ROTA",
            "FALLO ELÉCTRICO",
        };

        /// <summary>Probabilidad de contacto al recorrer <paramref name="km"/> de un tramo de <paramref name="legKm"/> con riesgo por tránsito <paramref name="risk"/>.</summary>
        public static double ContactChance(double risk, double legKm, double km)
        {
            if (!(risk > 0) || !(km > 0) || !(legKm > 0)) return 0;
            if (risk >= 1) return 1;
            return 1 - Math.Pow(1 - risk, Math.Min(1, km / legKm));
        }

        /// <summary>Probabilidad de avería de una unidad al recorrer <paramref name="km"/> por un firme.</summary>
        public static double BreakdownChance(double condition, RoadClass road, double km, double load, double factor)
        {
            if (!(km > 0) || !(factor > 0)) return 0;
            double c = Math.Max(0, Math.Min(1, condition));
            double l = Math.Max(0, Math.Min(1, load));
            double rate = BreakdownPerKm * RoadClasses.WearFactor(road) * (1 + ConditionWeight * (1 - c)) * (EmptyBreakdownFactor + (1 - EmptyBreakdownFactor) * l) * factor;
            return 1 - Math.Exp(-rate * km);
        }

        /// <summary>Blindaje máximo de las unidades del convoy.</summary>
        public static double Protection(FleetState fleet, Convoy convoy) => Protection(fleet, convoy.Serials);

        public static double Protection(FleetState fleet, IReadOnlyList<int> serials)
        {
            double armor = 0;
            if (fleet == null || serials == null) return 0;
            for (int k = 0; k < serials.Count; k++)
            {
                FleetUnit unit = fleet.Unit(serials[k]);
                if (unit != null) armor = Math.Max(armor, unit.Definition.Armor);
            }

            return armor;
        }

        /// <summary>Unidad que escolta el convoy (la de más blindaje si llega al umbral), o null.</summary>
        public static FleetUnit Escort(FleetState fleet, IReadOnlyList<int> serials)
        {
            FleetUnit best = null;
            if (fleet == null || serials == null) return null;
            for (int k = 0; k < serials.Count; k++)
            {
                FleetUnit unit = fleet.Unit(serials[k]);
                if (unit != null && (best == null || unit.Definition.Armor > best.Definition.Armor)) best = unit;
            }

            return best != null && Escorted(best.Definition.Armor) ? best : null;
        }

        public static bool Escorted(double protection) => protection + 1e-9 >= EscortArmor;

        /// <summary>Probabilidad de al menos un contacto en un itinerario (tramos con su riesgo actual).</summary>
        public static double PathRisk(RouteNetworkState network, IReadOnlyList<RouteEdgeState> legs)
        {
            if (network == null || legs == null) return 0;
            double clear = 1;
            for (int i = 0; i < legs.Count; i++) clear *= 1 - network.Risk(legs[i]);
            return Math.Max(0, Math.Min(1, 1 - clear));
        }

        /// <summary>Probabilidad de al menos un contacto en ida y vuelta por el mismo itinerario.</summary>
        public static double RoundTrip(double oneWay)
        {
            double p = Math.Max(0, Math.Min(1, oneWay));
            return 1 - (1 - p) * (1 - p);
        }

        /// <summary>Pérdida esperada de carga en una emboscada sin escolta con la protección dada.</summary>
        public static double ExpectedLoss(double protection) => (MinLoss + MaxLoss) / 2 * (1 - Math.Max(0, Math.Min(1, protection)));
    }
}
