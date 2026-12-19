using Retaguardia.Data.Catalog;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Definitions
{
    /// <summary>
    /// Fuente de la red eléctrica de retaguardia (0.0.15): acometida fija o grupo electrógeno
    /// construible. Los grupos consumen gasóleo en proporción a la potencia que entregan.
    /// </summary>
    public sealed class GeneratorDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        /// <summary>Prefijo de indicativo ("GE" → GE-1).</summary>
        public string Abbreviation { get; internal set; }

        /// <summary>Potencia máxima entregable.</summary>
        public double CapacityKw { get; internal set; }

        /// <summary>Litros de gasóleo por kWh entregado (0 = sin combustible).</summary>
        public double FuelPerKwh { get; internal set; }

        /// <summary>Fuente instalada desde el inicio (acometida civil): no se construye ni se para.</summary>
        public bool Fixed { get; internal set; }

        public ItemBundle BuildCost { get; internal set; }

        public int MaxInstances { get; internal set; }

        public string RequiredUnlock { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        /// <summary>
        /// Capacidad restringida de una fuente fija una vez concedida <see cref="RestrictedBy"/>
        /// (la subestación civil saturada recorta la acometida); 0 si no se restringe.
        /// </summary>
        public double RestrictedKw { get; internal set; }

        /// <summary>Autorización a partir de la cual rige <see cref="RestrictedKw"/>.</summary>
        public string RestrictedBy { get; internal set; }

        /// <summary>Horas de marcha entre revisiones de taller (0 = sin revisión obligatoria).</summary>
        public double ServiceHours { get; internal set; }

        /// <summary>Minutos de campaña fuera de servicio durante la revisión.</summary>
        public double ServiceMinutes { get; internal set; }

        /// <summary>Material consumido en cada revisión (repuestos, rodamientos, filtros).</summary>
        public ItemBundle ServiceCost { get; internal set; }

        public bool UsesFuel => FuelPerKwh > 0;

        public bool NeedsService => ServiceHours > 0;

        public bool HasRestriction => RestrictedBy != null && RestrictedKw > 0;
    }
}
