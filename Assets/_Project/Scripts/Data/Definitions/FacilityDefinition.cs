using Retaguardia.Data.Catalog;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Magnitud con la que un depósito mide su ocupación.</summary>
    public enum StorageMeasure
    {
        /// <summary>Kilogramos (masa unitaria del artículo).</summary>
        Mass = 0,

        /// <summary>Litros (artículos en L).</summary>
        Volume = 1,

        /// <summary>Unidades.</summary>
        Units = 2,

        /// <summary>Sin límite compartido (solo el límite por artículo).</summary>
        Unlimited = 3,

        /// <summary>Posiciones de palé (<see cref="Items.ItemDefinition.Positions"/> por unidad, 0.0.19).</summary>
        Positions = 4,
    }

    /// <summary>
    /// Depósito de una ubicación (patio, tanques, polvorín, pañol, archivo): capacidad compartida
    /// por todos los artículos de su clase de almacenamiento. Nodo intermedio del árbol
    /// ubicación → depósito → artículo.
    /// </summary>
    public sealed class FacilityDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        public string Abbreviation { get; internal set; }

        public string LocationId { get; internal set; }

        public StorageClass StorageClass { get; internal set; }

        public StorageMeasure Measure { get; internal set; }

        /// <summary>Capacidad compartida base (en la magnitud del depósito). La modifica "storage.cap.&lt;clase&gt;".</summary>
        public double BaseCapacity { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        /// <summary>Unidad corta de la magnitud: "KG", "L", "U" o "".</summary>
        public string MeasureUnit
        {
            get
            {
                switch (Measure)
                {
                    case StorageMeasure.Mass: return "KG";
                    case StorageMeasure.Volume: return "L";
                    case StorageMeasure.Units: return "U";
                    case StorageMeasure.Positions: return "POS";
                    default: return string.Empty;
                }
            }
        }

        /// <summary>Ocupación que aporta una unidad de un artículo.</summary>
        public double MeasureOf(ItemDefinition item)
        {
            switch (Measure)
            {
                case StorageMeasure.Mass: return item.UnitMassKg;
                case StorageMeasure.Volume:
                case StorageMeasure.Units: return 1;
                case StorageMeasure.Positions: return item.Positions;
                default: return 0;
            }
        }

        public override string ToString() => Id;
    }
}
