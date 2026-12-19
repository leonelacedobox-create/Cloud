using Retaguardia.Data.Catalog;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Definitions
{
    /// <summary>
    /// Depósito avanzado (0.0.32): obra que convierte un depósito intermedio del mapa de rutas en
    /// nodo de transbordo. Recibe por tronco desde Base Central palés, cajas, repuestos y gasóleo
    /// sin desembalar, guarda vehículos destacados (guarnición) que reponen allí combustible y
    /// dotación, y despacha convoyes cortos a los puestos avanzados que tiene a una ruta.
    /// </summary>
    public sealed class DepotDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        /// <summary>Nodo del mapa de rutas (tipo depósito) donde se levanta.</summary>
        public RouteNodeDefinition Node { get; internal set; }

        /// <summary>Capacidad para palés cargados y vacíos: múltiplo de la de catálogo.</summary>
        public double PalletFactor { get; internal set; }

        /// <summary>Capacidad para cajas cerradas: múltiplo de la de catálogo.</summary>
        public double SupplyFactor { get; internal set; }

        /// <summary>Capacidad del parque de combustibles: múltiplo de la de catálogo.</summary>
        public double FuelFactor { get; internal set; }

        /// <summary>Capacidad para repuestos: múltiplo de la de catálogo.</summary>
        public double PartsFactor { get; internal set; }

        /// <summary>Vehículos destacados como máximo.</summary>
        public int Garrison { get; internal set; }

        /// <summary>Caudal del surtidor del depósito (L/min).</summary>
        public double PumpRate { get; internal set; }

        /// <summary>Material de la obra, que sale de Base Central al ordenarla.</summary>
        public ItemBundle Cost { get; internal set; }

        public double BuildHours { get; internal set; }

        /// <summary>Autorización que permite ordenar la obra.</summary>
        public string Unlock { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        /// <summary>
        /// Múltiplo de la capacidad de catálogo con que el depósito guarda el artículo (0: no lo
        /// guarda): palés del andén, cajas, gasóleo y repuestos.
        /// </summary>
        public double CapacityFactor(ItemDefinition item)
        {
            if (item == null) return 0;
            if (item.StorageClass == StorageClass.Dock) return PalletFactor;
            if (item.StorageClass == StorageClass.Fuel) return item.Category == ItemCategory.Fuel ? FuelFactor : 0;
            if (item.Category == ItemCategory.Supply) return SupplyFactor;
            if (item.Category == ItemCategory.Parts) return PartsFactor;
            return 0;
        }

        public override string ToString() => Id;
    }
}
