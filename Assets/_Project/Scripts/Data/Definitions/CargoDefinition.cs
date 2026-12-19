using Retaguardia.Data.Catalog;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Definitions
{
    /// <summary>
    /// Embalaje de carga de convoy (0.0.29): cómo viaja un artículo (o una categoría de artículos) en
    /// los vehículos. Cada posición de carga de un vehículo lleva un solo artículo, hasta
    /// <see cref="PerPosition"/> unidades; la masa de la línea es unidades × (masa unitaria + tara).
    /// Las cargas líquidas van a granel en cisterna (litros = carga útil) o, sin cisterna, embaladas
    /// en vehículos de carga general. Un artículo sin embalaje no se transporta en convoy.
    /// </summary>
    public sealed class CargoDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        /// <summary>La regla se aplica a un artículo concreto (si no, a toda una categoría).</summary>
        public bool HasItem { get; internal set; }

        public ItemId Item { get; internal set; }

        public ItemCategory Category { get; internal set; }

        /// <summary>Unidades por posición de carga.</summary>
        public double PerPosition { get; internal set; }

        /// <summary>Minutos de carga (o descarga) por unidad en vehículos de carga general.</summary>
        public double MinutesPerUnit { get; internal set; }

        /// <summary>Tara del embalaje por unidad (bidón por litro); vuelve vacía con el convoy.</summary>
        public double TareKgPerUnit { get; internal set; }

        /// <summary>Paso de las órdenes de manifiesto.</summary>
        public double Step { get; internal set; }

        /// <summary>Carga líquida: admite cisterna a granel.</summary>
        public bool Liquid { get; internal set; }

        /// <summary>Unidades enteras (palés, cajas, lotes); los líquidos admiten fracciones.</summary>
        public bool Discrete => !Liquid;

        /// <summary>Unidad en plural para textos de mando ("PALÉS", "L DE COMBUSTIBLE").</summary>
        public string Unit { get; internal set; }

        public string UnitOne { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        public bool Matches(ItemId id, ItemDefinition item) => HasItem ? id.Index == Item.Index : item.Category == Category;

        /// <summary>Posiciones que ocupan <paramref name="units"/> unidades de este embalaje.</summary>
        public int PositionsFor(double units)
        {
            if (units <= 1e-9) return 0;
            return (int)System.Math.Ceiling(units / PerPosition - 1e-9);
        }

        /// <summary>"3 PALÉS" / "1 PALÉ".</summary>
        public string UnitFor(double units) => System.Math.Abs(units - 1) < 1e-9 ? UnitOne : Unit;
    }
}
