using Retaguardia.Data.Catalog;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Puesto o planta que ejecuta una receta.</summary>
    public enum RecipeStation
    {
        /// <summary>Puesto manual de la base: lo opera la dotación por órdenes del jugador.</summary>
        Manual = 0,

        /// <summary>Líneas de prensa automáticas (0.0.11).</summary>
        Press = 1,

        /// <summary>Fundición de metales (0.0.12).</summary>
        Foundry = 2,

        /// <summary>Refinería química (0.0.12).</summary>
        Refinery = 3,

        /// <summary>Planta de explosivos (0.0.14).</summary>
        Explosives = 4,

        /// <summary>Embalaje en cajas cerradas (0.0.11).</summary>
        Packing = 5,

        /// <summary>Taller de repuestos (0.0.23).</summary>
        Workshop = 6,

        /// <summary>Líneas de calibre pesado 7.62 / 12.7 (0.0.13).</summary>
        HeavyPress = 7,

        /// <summary>Reciclaje de vainas servidas (0.0.18).</summary>
        Recycling = 8,

        /// <summary>
        /// Muelle de expedición (0.0.19): armado de palés y paletizado de cajas. Lo operan los
        /// equipos de muelle de Logística, no una línea automática.
        /// </summary>
        Dock = 9,

        /// <summary>Refinería de diésel: bombeo de crudo y destilación de gasóleo (0.0.22).</summary>
        Distillery = 10,
    }

    /// <summary>
    /// Transformación de artículos: consume <see cref="Inputs"/> al empezar el ciclo y entrega
    /// <see cref="Outputs"/> al completarlo. Los ratios son exactos y se validan al cargar
    /// (conservación de masa, cajas con la dotación exacta de su calibre).
    /// </summary>
    public sealed class RecipeDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        /// <summary>Agrupación para la interfaz: RECUPERACIÓN, ENSAMBLAJE, PRENSA, EMPAQUETADO...</summary>
        public string Group { get; internal set; }

        public RecipeStation Station { get; internal set; }

        /// <summary>Duración base del ciclo en segundos de simulación (1 s = 1 min de campaña).</summary>
        public double Seconds { get; internal set; }

        public ItemBundle Inputs { get; internal set; }

        public ItemBundle Outputs { get; internal set; }

        /// <summary>Estadística que acelera el ciclo (porcentaje sobre la cadencia). Null = ninguna.</summary>
        public string SpeedStat
        {
            get => _speedStat;
            internal set
            {
                _speedStat = value;
                Industrial = value != null && value.StartsWith("ind.", System.StringComparison.Ordinal);
            }
        }

        /// <summary>
        /// Receta de una línea industrial (su cadencia es una estadística "ind."): además de la suya, le aplica la
        /// cadencia general de las líneas (<see cref="StatKeys.IndustrySpeed"/>).
        /// </summary>
        public bool Industrial { get; private set; }

        private string _speedStat;

        /// <summary>Estadística que multiplica las salidas. Null = ninguna.</summary>
        public string YieldStat { get; internal set; }

        /// <summary>Autorización que habilita la receta. Null = disponible desde el inicio.</summary>
        public string RequiredUnlock { get; internal set; }

        /// <summary>Planta cuya reforma autoriza el utillaje (0.0.21). Null = no depende de reforma.</summary>
        public PlantDefinition RequiredPlant { get; internal set; }

        /// <summary>Nivel del hito de <see cref="RequiredPlant"/> cuya reforma autoriza el utillaje.</summary>
        public int RequiredPlantLevel { get; internal set; }

        /// <summary>Rótulo corto opcional para el selector de utillaje (por defecto, el artículo de salida).</summary>
        public string ShortLabel { get; internal set; }

        /// <summary>Consume material recuperado del frente (reciclaje, 0.0.18). Derivado al cargar el catálogo.</summary>
        public bool UsesSalvage { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        public override string ToString() => Id;
    }
}
