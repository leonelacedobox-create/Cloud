using System.Collections.Generic;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Origen de unos restos en ruta (0.0.38).</summary>
    public enum SalvageSource
    {
        /// <summary>Carga dispersa por una emboscada: parte de lo perdido queda en la cuneta.</summary>
        Ambush = 0,

        /// <summary>Restos calcinados de un convoy, apartados al despejar el corte que causaron.</summary>
        Wreck = 1,

        /// <summary>Vehículos abandonados: apartados al despejar un corte o localizados por las patrullas.</summary>
        Abandoned = 2,

        /// <summary>Restos hallados por el reconocimiento de una obra de vías.</summary>
        Finding = 3,
    }

    public static class SalvageSources
    {
        public const int Count = 4;

        public static string Label(SalvageSource source)
        {
            switch (source)
            {
                case SalvageSource.Ambush: return "CARGA DISPERSA";
                case SalvageSource.Wreck: return "RESTOS CALCINADOS";
                case SalvageSource.Abandoned: return "VEHÍCULOS ABANDONADOS";
                default: return "RESTOS EN LA TRAZA";
            }
        }
    }

    /// <summary>Línea de contenido de unos restos: cantidad aleatoria entre mínimo y máximo.</summary>
    public sealed class SalvageLineDefinition
    {
        public SalvageLineDefinition(ItemId item, double min, double max)
        {
            Item = item;
            Min = min;
            Max = max;
        }

        public ItemId Item { get; }

        public double Min { get; }

        public double Max { get; }
    }

    /// <summary>
    /// Clase de restos en ruta (salvage.json, 0.0.38): contenido de chatarra, repuestos o
    /// combustible, parte recuperable de la carga perdida (solo emboscadas), probabilidad de trampa
    /// explosiva, permanencia antes de quedar saqueados y saqueo por hora.
    /// </summary>
    public sealed class SalvageKindDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        public SalvageSource Source { get; internal set; }

        public IReadOnlyList<SalvageLineDefinition> Contents { get; internal set; }

        /// <summary>Fracción de la carga perdida que queda recuperable (emboscadas; 0 en las demás).</summary>
        public double CargoFraction { get; internal set; }

        /// <summary>Probabilidad de que los restos estén minados.</summary>
        public double TrapChance { get; internal set; }

        /// <summary>Horas hasta que los restos quedan saqueados por completo.</summary>
        public double LifetimeHours { get; internal set; }

        /// <summary>Fracción del contenido que se pierde por hora (por la actividad hostil, más).</summary>
        public double LootPerHour { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        public int Index { get; internal set; }
    }
}
