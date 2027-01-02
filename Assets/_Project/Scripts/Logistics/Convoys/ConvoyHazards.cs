using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Logistics.Convoys
{
    /// <summary>Desenlace de una emboscada según la escolta (0.0.31).</summary>
    public enum EscortOutcome
    {
        /// <summary>Sin escolta armada: saqueo completo de la carga.</summary>
        Unescorted = 0,

        /// <summary>La escolta contiene el ataque: pérdida reducida en la fracción no detenida.</summary>
        Contained = 1,

        /// <summary>La escolta rechaza el ataque: sin pérdida de carga.</summary>
        Repelled = 2,
    }

    /// <summary>Política de escolta automática del centro de convoyes (0.0.31).</summary>
    public enum EscortPolicy
    {
        /// <summary>Nunca asigna escolta automática.</summary>
        Never = 0,

        /// <summary>Asigna escolta si el riesgo de ida y vuelta llega a <see cref="ConvoyHazards.HighRisk"/>.</summary>
        HighRisk = 1,

        /// <summary>Asigna escolta a todos los convoyes.</summary>
        Always = 2,
    }

    /// <summary>
    /// Riesgo en ruta de los convoyes (0.0.30): fórmulas puras de contacto, protección y avería.
    /// <list type="bullet">
    /// <item>El riesgo de cada tramo (<see cref="RouteNetworkState.Risk(RouteEdgeState)"/>) es la
    /// probabilidad de contacto en un tránsito completo; se reparte por kilómetro, de modo que
    /// recorrer el tramo a trozos da la misma probabilidad total.</item>
    /// <item>La protección del convoy es el blindaje máximo de sus unidades: reduce la carga perdida
    /// y los daños de chasis.</item>
    /// <item>Escoltas armadas (0.0.31): las unidades con perfil de escolta suman potencia de fuego,
    /// limitada por las cajas de munición a bordo. La potencia disuade (menos contactos) y decide el
    /// combate frente a la intensidad del ataque: rechazado sin pérdida de carga, contenido con
    /// pérdida reducida o, sin escolta, el saqueo completo de 0.0.30.</item>
    /// <item>Las averías dependen del firme, del estado del chasis y de la carga de cada unidad.</item>
    /// </list>
    /// </summary>
    public static class ConvoyHazards
    {
        /// <summary>Flujo de azar propio del riesgo en ruta.</summary>
        public const string RandomStream = "log.convoys.risk";

        public const double MinContactMinutes = 10;

        public const double MaxContactMinutes = 40;

        /// <summary>Detención y daños relativos de un ataque rechazado por la escolta.</summary>
        public const double RepelledFactor = 0.5;

        /// <summary>Detención y daños relativos de un ataque contenido por la escolta.</summary>
        public const double ContainedFactor = 0.75;

        /// <summary>Reducción máxima de la probabilidad de contacto por disuasión (potencia ≥ 1).</summary>
        public const double Deterrence = 0.3;

        /// <summary>Intensidad base de una emboscada (antes de amenaza del sector y actividad del tramo).</summary>
        public const double MinIntensity = 0.4;

        public const double MaxIntensity = 1.2;

        /// <summary>Intensidad que suma la actividad hostil del tramo: × (1 + 0,5·actividad).</summary>
        public const double ActivityIntensity = 0.5;

        /// <summary>Riesgo de ida y vuelta a partir del cual se recomienda (y se asigna en automático) escolta.</summary>
        public const double HighRisk = 0.25;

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

        /// <summary>Intensidad de una emboscada a partir de una tirada uniforme [0, 1).</summary>
        public static double Intensity(double roll, double threat, double activity)
        {
            double r = Math.Max(0, Math.Min(1, roll));
            return (MinIntensity + (MaxIntensity - MinIntensity) * r) * Math.Max(0, threat) * (1 + ActivityIntensity * Math.Max(0, Math.Min(1, activity)));
        }

        /// <summary>Cajas que una escolta gasta en un contacto de la intensidad dada (al menos una).</summary>
        public static double BoxesFor(EscortProfile profile, double intensity)
        {
            if (profile == null) return 0;
            return Math.Max(1, Math.Ceiling(profile.BoxesPerContact * Math.Max(0, intensity) - 1e-9));
        }

        /// <summary>
        /// Potencia de fuego de una unidad frente a un ataque: la de su perfil, limitada por la
        /// munición a bordo respecto a la que pide el contacto. Cero sin perfil, sin munición o con el
        /// chasis fuera de servicio.
        /// </summary>
        public static double UnitFirepower(FleetUnit unit, double intensity, double factor)
        {
            EscortProfile profile = unit?.Definition.Escort;
            if (profile == null || unit.Unserviceable || !unit.Armed || !(factor > 0)) return 0;
            double need = BoxesFor(profile, intensity);
            return profile.Firepower * Math.Min(1, unit.Ammo / need) * factor;
        }

        /// <summary>Potencia de fuego de escolta del convoy frente a un ataque de la intensidad dada.</summary>
        public static double Firepower(FleetState fleet, IReadOnlyList<int> serials, double intensity, double factor)
        {
            double total = 0;
            if (fleet == null || serials == null) return 0;
            for (int k = 0; k < serials.Count; k++) total += UnitFirepower(fleet.Unit(serials[k]), intensity, factor);
            return total;
        }

        /// <summary>Potencia de fuego nominal (frente a un ataque de intensidad 1) de las unidades indicadas.</summary>
        public static double Firepower(FleetState fleet, IReadOnlyList<int> serials, double factor) => Firepower(fleet, serials, 1, factor);

        /// <summary>Probabilidad de contacto reducida por la disuasión de la escolta.</summary>
        public static double Deterred(double chance, double firepower)
        {
            double f = Math.Max(0, Math.Min(1, firepower));
            return Math.Max(0, chance) * (1 - Deterrence * f);
        }

        /// <summary>Desenlace del contacto según la potencia de fuego frente a la intensidad.</summary>
        public static EscortOutcome Outcome(double firepower, double intensity)
        {
            if (!(firepower > 1e-9)) return EscortOutcome.Unescorted;
            return firepower + 1e-9 >= intensity ? EscortOutcome.Repelled : EscortOutcome.Contained;
        }

        /// <summary>Fracción del ataque que la escolta no detiene: 1 sin escolta, 0 si lo rechaza.</summary>
        public static double Shortfall(double firepower, double intensity)
        {
            if (!(firepower > 1e-9)) return 1;
            if (!(intensity > 1e-9)) return 0;
            return Math.Max(0, Math.Min(1, 1 - firepower / intensity));
        }

        /// <summary>Detención y daños relativos de cada desenlace.</summary>
        public static double HaltFactor(EscortOutcome outcome)
        {
            switch (outcome)
            {
                case EscortOutcome.Repelled: return RepelledFactor;
                case EscortOutcome.Contained: return ContainedFactor;
                default: return 1;
            }
        }

        /// <summary>
        /// Escolta principal del convoy: la unidad armada con perfil de escolta y más potencia de
        /// fuego nominal (a igualdad, la de menor número), o null si el convoy va sin escolta.
        /// </summary>
        public static FleetUnit Escort(FleetState fleet, IReadOnlyList<int> serials)
        {
            FleetUnit best = null;
            double top = 0;
            if (fleet == null || serials == null) return null;
            for (int k = 0; k < serials.Count; k++)
            {
                FleetUnit unit = fleet.Unit(serials[k]);
                double f = UnitFirepower(unit, 1, 1);
                if (f > top + 1e-9 || (f > 1e-9 && Math.Abs(f - top) <= 1e-9 && best != null && unit.Serial < best.Serial))
                {
                    best = unit;
                    top = f;
                }
            }

            return best;
        }

        /// <summary>Unidades con perfil de escolta entre las indicadas (armadas o no).</summary>
        public static int EscortCount(FleetState fleet, IReadOnlyList<int> serials)
        {
            int n = 0;
            if (fleet == null || serials == null) return 0;
            for (int k = 0; k < serials.Count; k++)
            {
                FleetUnit unit = fleet.Unit(serials[k]);
                if (unit != null && unit.Definition.Escort != null) n++;
            }

            return n;
        }

        /// <summary>
        /// Las mismas escoltas que <see cref="ReadyEscorts(FleetState, double, double, RouteNodeDefinition)"/>, en el mismo orden, en
        /// <paramref name="into"/> (0.0.94): el panel las lee en cada recomposición sin crear la lista ni el comparador. El orden es
        /// total (el número desempata), así que cualquier ordenación da el mismo.
        /// </summary>
        public static List<FleetUnit> ReadyEscorts(FleetState fleet, double minRangeKm, double factor, RouteNodeDefinition home, List<FleetUnit> into)
        {
            into.Clear();
            if (fleet == null) return into;
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                FleetUnit u = fleet.Units[i];
                if (!u.Ready || !u.StationedAt(home) || u.Definition.Airborne || !u.Definition.EscortOnly || !u.Armed || u.RangeKm + 1e-9 < minRangeKm) continue;
                int at = into.Count;
                into.Add(u);
                while (at > 0 && CompareEscorts(into[at - 1], u, factor) > 0)
                {
                    into[at] = into[at - 1];
                    at--;
                }

                into[at] = u;
            }

            return into;
        }

        private static int CompareEscorts(FleetUnit x, FleetUnit y, double factor)
        {
            int c = UnitFirepower(y, 1, factor).CompareTo(UnitFirepower(x, 1, factor));
            if (c != 0) return c;
            c = y.AmmoFraction.CompareTo(x.AmmoFraction);
            return c != 0 ? c : x.Serial.CompareTo(y.Serial);
        }

        /// <summary>
        /// Probabilidad de algún contacto por el itinerario que daría <see cref="RoutePlanner.Plan(RouteNetworkState, RouteNodeDefinition, RouteNodeDefinition, double)"/>
        /// (0 sin ruta), con los tramos en el mismo orden y sin componerlo (0.0.94).
        /// </summary>
        public static double PlannedRisk(RouteNetworkState network, RouteNodeDefinition from, RouteNodeDefinition to, double speedKmh)
        {
            int count = RoutePlanner.Legs(network, from, to, speedKmh, network.Criterion, null);
            if (count < 0) return 0;
            RouteEdgeState[] legs = network.SearchLegs;
            double clear = 1;
            for (int i = 0; i < count; i++) clear *= 1 - network.Risk(legs[i]);
            return Math.Max(0, Math.Min(1, 1 - clear));
        }

        /// <summary>
        /// Escoltas listas para salir en convoy: unidades terrestres solo de escolta, listas, armadas y
        /// con autonomía para <paramref name="minRangeKm"/>, ordenadas por potencia de fuego nominal,
        /// dotación y número. Solo las que tienen su parque en <paramref name="home"/> (Base Central con
        /// null; 0.0.32).
        /// </summary>
        public static List<FleetUnit> ReadyEscorts(FleetState fleet, double minRangeKm, double factor = 1, RouteNodeDefinition home = null)
        {
            var list = new List<FleetUnit>();
            if (fleet == null) return list;
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                FleetUnit u = fleet.Units[i];
                if (!u.Ready || !u.StationedAt(home) || u.Definition.Airborne || !u.Definition.EscortOnly || !u.Armed || u.RangeKm + 1e-9 < minRangeKm) continue;
                list.Add(u);
            }

            list.Sort((x, y) =>
            {
                int c = UnitFirepower(y, 1, factor).CompareTo(UnitFirepower(x, 1, factor));
                if (c != 0) return c;
                c = y.AmmoFraction.CompareTo(x.AmmoFraction);
                return c != 0 ? c : x.Serial.CompareTo(y.Serial);
            });
            return list;
        }

        /// <summary>El riesgo de ida y vuelta recomienda escolta.</summary>
        public static bool HighRiskTrip(double roundTrip) => roundTrip + 1e-9 >= HighRisk;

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
