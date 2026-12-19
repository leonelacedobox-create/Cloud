using System;
using System.Collections.Generic;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Definitions
{
    /// <summary>
    /// Hito de una planta (0.0.21): al alcanzar su nivel queda disponible una REFORMA que el mando
    /// ordena pagando su coste. Durante la reforma las líneas de la planta quedan paradas; al
    /// concluir aplica sus efectos (estadísticas propias del tipo de línea) y autoriza sus recetas.
    /// </summary>
    public sealed class PlantMilestone
    {
        /// <summary>Nivel de planta que abre la reforma.</summary>
        public int Level { get; internal set; }

        public string Name { get; internal set; }

        /// <summary>Minutos de campaña de reforma con las líneas de la planta paradas.</summary>
        public double Minutes { get; internal set; }

        public ItemBundle Cost { get; internal set; }

        /// <summary>Modificadores que deja la reforma (solo estadísticas del tipo de línea).</summary>
        public IReadOnlyList<StatModifier> Effects { get; internal set; }

        /// <summary>Utillajes que autoriza la reforma (recetas del puesto de la línea).</summary>
        public IReadOnlyList<RecipeDefinition> Recipes { get; internal set; }

        public string Description { get; internal set; }

        public override string ToString() => Level + " " + Name;
    }

    /// <summary>
    /// Planta de producción (0.0.21): el conjunto de líneas de un tipo. Gana nivel con las
    /// horas-máquina de trabajo nominal que entregan sus líneas (ciclos completados × máquinas
    /// cargadas × minutos de receta) y abre reformas en sus hitos.
    /// </summary>
    public sealed class PlantDefinition : IDefinition
    {
        /// <summary>Nivel máximo de una planta.</summary>
        public const int MaxLevel = 100;

        /// <summary>Niveles de hito del Alto Mando.</summary>
        public static readonly int[] MilestoneLevels = { 10, 25, 50, 100 };

        private double[] _thresholds;

        public string Id { get; internal set; }

        public string Name { get; internal set; }

        public LineDefinition Line { get; internal set; }

        /// <summary>Horas-máquina para pasar del nivel 1 al 2.</summary>
        public double BaseHours { get; internal set; }

        /// <summary>Crecimiento del tramo de cada nivel respecto al anterior.</summary>
        public double Growth { get; internal set; }

        /// <summary>Hitos en orden de nivel.</summary>
        public IReadOnlyList<PlantMilestone> Milestones { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        /// <summary>Horas-máquina acumuladas necesarias para alcanzar <paramref name="level"/> (0 para el nivel 1).</summary>
        public double HoursForLevel(int level)
        {
            if (level <= 1) return 0;
            if (level > MaxLevel) return double.PositiveInfinity;
            return Thresholds()[level];
        }

        /// <summary>Nivel que corresponde a unas horas-máquina acumuladas (1..100).</summary>
        public int LevelFor(double hours)
        {
            double[] t = Thresholds();
            int lo = 1, hi = MaxLevel;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (hours + 1e-9 >= t[mid]) lo = mid;
                else hi = mid - 1;
            }

            return lo;
        }

        /// <summary>Hito de un nivel exacto (null si el nivel no es hito).</summary>
        public PlantMilestone MilestoneAt(int level)
        {
            for (int i = 0; i < Milestones.Count; i++)
            {
                if (Milestones[i].Level == level) return Milestones[i];
            }

            return null;
        }

        /// <summary>Primer hito por encima de un nivel (null si no quedan).</summary>
        public PlantMilestone NextMilestoneAfter(int level)
        {
            for (int i = 0; i < Milestones.Count; i++)
            {
                if (Milestones[i].Level > level) return Milestones[i];
            }

            return null;
        }

        /// <summary>Umbrales acumulados: tramo del nivel n = base × crecimiento^(n−2).</summary>
        private double[] Thresholds()
        {
            if (_thresholds != null) return _thresholds;
            var t = new double[MaxLevel + 1];
            double step = BaseHours;
            for (int level = 2; level <= MaxLevel; level++)
            {
                t[level] = t[level - 1] + step;
                step *= Growth;
            }

            _thresholds = t;
            return t;
        }

        public override string ToString() => Id;
    }
}
