using System;
using System.Collections.Generic;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Definitions
{
    /// <summary>
    /// Tipo de línea de producción automática (prensa, empaquetadora, fundición...). Una línea
    /// construida ejecuta en continuo una receta de su <see cref="Station"/> con N máquinas en
    /// paralelo: cada ciclo consume y entrega N veces la receta.
    /// </summary>
    public sealed class LineDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        /// <summary>Prefijo de indicativo de las líneas construidas ("PRN" → PRN-1).</summary>
        public string Abbreviation { get; internal set; }

        /// <summary>Puesto cuyas recetas admite la línea.</summary>
        public RecipeStation Station { get; internal set; }

        /// <summary>Coste de la obra de construcción (incluye la primera máquina).</summary>
        public ItemBundle BuildCost { get; internal set; }

        /// <summary>Coste de la segunda máquina; las siguientes se encarecen por <see cref="MachineGrowth"/>.</summary>
        public ItemBundle MachineCost { get; internal set; }

        public double MachineGrowth { get; internal set; }

        public int MaxMachines { get; internal set; }

        /// <summary>Líneas de este tipo que admite Base Central.</summary>
        public int MaxInstances { get; internal set; }

        /// <summary>
        /// Prefijo de las estadísticas propias del tipo ("ind.press"): cadencia (.speed),
        /// rendimiento (.yield), consumo eléctrico (.power), desgaste (.wear) y plazas de
        /// máquina adicionales (.machines). Las reformas de planta solo actúan sobre ellas.
        /// </summary>
        public string StatPrefix { get; internal set; }

        /// <summary>Factor sobre los kW por máquina (reformas de planta, 0.0.21).</summary>
        public string PowerStat { get; internal set; }

        /// <summary>Factor sobre el desgaste por ciclo (reformas de planta, 0.0.21).</summary>
        public string WearStat { get; internal set; }

        /// <summary>Plazas de máquina sobre <see cref="MaxMachines"/> (suma; reformas de planta, 0.0.21).</summary>
        public string MachinesStat { get; internal set; }

        /// <summary>Plazas de máquina adicionales que admite cualquier línea por encima del catálogo.</summary>
        public const int MaxExtraMachines = 4;

        /// <summary>Planta del tipo de línea (niveles, hitos y reformas; null sin plants.json).</summary>
        public PlantDefinition Plant { get; internal set; }

        /// <summary>Segundos de simulación para cambiar de utillaje (receta).</summary>
        public double RetoolSeconds { get; internal set; }

        /// <summary>
        /// Minutos de marcha para que hornos o reactores alcancen régimen (0 = sin calor). En frío
        /// la línea trabaja al <see cref="ColdSpeed"/> de su cadencia.
        /// </summary>
        public double WarmupSeconds { get; internal set; }

        /// <summary>Minutos sin ciclo cargado para enfriarse por completo.</summary>
        public double CooldownSeconds { get; internal set; }

        /// <summary>Fracción de cadencia con la línea en frío.</summary>
        public const double ColdSpeed = 0.25;

        public bool HasHeat => WarmupSeconds > 0;

        /// <summary>
        /// Fracción de la salida principal rechazada en banco de pruebas (0 = sin banco). Se
        /// rechazan unidades enteras; el metal vuelve como chatarra. La modifica "ind.heavy.reject".
        /// </summary>
        public double RejectRate { get; internal set; }

        /// <summary>Chatarra recuperada por kg de producto rechazado.</summary>
        public const double RejectRecovery = 0.8;

        /// <summary>
        /// Probabilidad de accidente por máquina y ciclo completado (0 = sin riesgo). La modifica
        /// "ind.explosives.risk" y la multiplica la saturación del polvorín.
        /// </summary>
        public double IncidentRate { get; internal set; }

        /// <summary>Segundos de parada de seguridad (investigación) tras un accidente.</summary>
        public double SafetyHoldSeconds { get; internal set; }

        public bool HasHazard => IncidentRate > 0;

        /// <summary>Potencia que demanda cada máquina con un ciclo en marcha (kW).</summary>
        public double PowerKw { get; internal set; }

        /// <summary>Llenado del polvorín a partir del cual crece el riesgo.</summary>
        public const double HazardFillThreshold = 0.6;

        /// <summary>Multiplicador de riesgo adicional con el polvorín lleno (lineal desde el umbral).</summary>
        public const double HazardFullBonus = 1.5;

        /// <summary>Multiplicador de riesgo por llenado del polvorín: 1 hasta el 60 %, 2,5 al 100 %.</summary>
        public static double HazardFactor(double magazineFill)
        {
            double over = (magazineFill - HazardFillThreshold) / (1 - HazardFillThreshold);
            if (over < 0) over = 0;
            if (over > 1) over = 1;
            return 1 + HazardFullBonus * over;
        }

        /// <summary>Desgaste que suma cada ciclo completado (fracción de 1; 0 = sin desgaste).</summary>
        public double WearPerCycle { get; internal set; }

        /// <summary>Probabilidad de avería por máquina y ciclo con el desgaste al 100 %.</summary>
        public double BreakdownRate { get; internal set; }

        /// <summary>Repuestos por máquina de un mantenimiento preventivo.</summary>
        public int MaintenanceParts { get; internal set; }

        /// <summary>Minutos de mantenimiento preventivo de una línea de una máquina.</summary>
        public double MaintenanceSeconds { get; internal set; }

        public bool HasWear => WearPerCycle > 0;

        /// <summary>Desgaste a partir del cual cae la cadencia.</summary>
        public const double WearSlowStart = 0.5;

        /// <summary>Pérdida de cadencia con el desgaste al 100 %.</summary>
        public const double WearSlowMax = 0.3;

        /// <summary>Desgaste a partir del cual hay riesgo de avería.</summary>
        public const double BreakdownWearStart = 0.4;

        /// <summary>La reparación tras avería consume el doble de repuestos que el mantenimiento...</summary>
        public const int RepairPartsFactor = 2;

        /// <summary>...tarda el triple...</summary>
        public const double RepairTimeFactor = 3;

        /// <summary>...y deja la línea con este desgaste (la avería se corrige, el resto no).</summary>
        public const double RepairWear = 0.35;

        /// <summary>Cada máquina adicional alarga el mantenimiento un 25 %.</summary>
        public const double MaintenancePerMachine = 0.25;

        /// <summary>Umbrales de mantenimiento automático que admite el mando (0 = solo por orden).</summary>
        public static readonly double[] MaintenancePolicies = { 0, 0.5, 0.7, 0.9 };

        /// <summary>Umbral por defecto de las líneas nuevas.</summary>
        public const double DefaultMaintenancePolicy = 0.7;

        /// <summary>Fracción de cadencia por desgaste: 1 hasta el 50 %, 0,7 al 100 %.</summary>
        public static double WearSpeed(double wear)
        {
            double over = (wear - WearSlowStart) / (1 - WearSlowStart);
            if (over < 0) over = 0;
            if (over > 1) over = 1;
            return 1 - WearSlowMax * over;
        }

        /// <summary>Curva de avería: 0 hasta el 40 % de desgaste, cuadrática hasta 1 al 100 %.</summary>
        public static double BreakdownCurve(double wear)
        {
            double over = (wear - BreakdownWearStart) / (1 - BreakdownWearStart);
            if (over < 0) over = 0;
            if (over > 1) over = 1;
            return over * over;
        }

        public int MaintenancePartsFor(int machines) => MaintenanceParts * Math.Max(1, machines);

        public double MaintenanceSecondsFor(int machines) => MaintenanceSeconds * (1 + MaintenancePerMachine * Math.Max(0, machines - 1));

        public static bool IsPolicy(double threshold)
        {
            for (int i = 0; i < MaintenancePolicies.Length; i++)
            {
                if (Math.Abs(MaintenancePolicies[i] - threshold) < 1e-9) return true;
            }

            return false;
        }

        /// <summary>Receta con la que sale de la obra.</summary>
        public string DefaultRecipe { get; internal set; }

        /// <summary>Autorización que habilita la construcción. Null = disponible desde el inicio.</summary>
        public string RequiredUnlock { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        /// <summary>
        /// Coste de añadir una máquina a una línea que ya tiene <paramref name="machines"/>:
        /// coste base × crecimiento^(máquinas − 1), redondeado a unidades enteras.
        /// </summary>
        public ItemBundle CostForMachine(int machines)
        {
            double factor = Math.Pow(MachineGrowth, Math.Max(0, machines - 1));
            var entries = new List<ItemAmount>(MachineCost.Count);
            for (int i = 0; i < MachineCost.Count; i++)
            {
                entries.Add(new ItemAmount(MachineCost[i].Item, Math.Ceiling(MachineCost[i].Amount * factor - 1e-9)));
            }

            return new ItemBundle(entries);
        }

        public override string ToString() => Id;
    }
}
