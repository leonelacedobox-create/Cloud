using System;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Items
{
    /// <summary>Familia de un artículo: ordena paneles y determina reglas de reinicio.</summary>
    public enum ItemCategory
    {
        Raw = 0,
        Refined = 1,
        Component = 2,
        Ammunition = 3,
        Supply = 4,
        Fuel = 5,
        Parts = 6,
        Provision = 7,
        Strategic = 8,

        /// <summary>Material recuperado del frente para reciclaje (vainas servidas, 0.0.18).</summary>
        Salvage = 9,

        /// <summary>Carga paletizada lista para convoy (0.0.19): solo sale del muelle de expedición.</summary>
        Cargo = 10,
    }

    /// <summary>Tipo de almacenamiento que exige el artículo (0.0.8: almacenes por clase).</summary>
    public enum StorageClass
    {
        Bulk = 0,
        Liquid = 1,
        Crate = 2,
        Munitions = 3,
        Archive = 4,

        /// <summary>Andén de carga: palés vacíos y palés cargados (0.0.19).</summary>
        Dock = 5,

        /// <summary>Parque de combustibles: crudo de recuperación y gasóleo (0.0.22).</summary>
        Fuel = 6,

        /// <summary>Cámara de víveres: raciones de campaña del personal de retaguardia (0.0.56).</summary>
        Provisions = 7,
    }

    /// <summary>
    /// Definición inmutable de un artículo de juego (recurso, componente, calibre, caja...).
    /// Se identifica por clave estable (<see cref="Id"/>, p. ej. "res.scrap"); el índice
    /// numérico solo es válido dentro del catálogo que lo asignó.
    /// </summary>
    public sealed class ItemDefinition : IDefinition
    {
        public ItemDefinition(string id, string name, string abbreviation, string unit, ItemCategory category,
            StorageClass storageClass, double unitMassKg, double baseCapacity, double initialAmount,
            bool persistsOnRegroup, bool showInTopBar, int displayOrder, string description, double positions = 1)
        {
            Id = Guard.NotNullOrWhiteSpace(id, nameof(id));
            Name = Guard.NotNullOrWhiteSpace(name, nameof(name));
            Abbreviation = Guard.NotNullOrWhiteSpace(abbreviation, nameof(abbreviation));
            Unit = unit ?? string.Empty;
            Category = category;
            StorageClass = storageClass;
            if (unitMassKg < 0 || double.IsNaN(unitMassKg)) throw new ArgumentOutOfRangeException(nameof(unitMassKg));
            if (baseCapacity <= 0 || double.IsNaN(baseCapacity)) throw new ArgumentOutOfRangeException(nameof(baseCapacity));
            if (initialAmount < 0 || initialAmount > baseCapacity) throw new ArgumentOutOfRangeException(nameof(initialAmount));
            UnitMassKg = unitMassKg;
            BaseCapacity = baseCapacity;
            InitialAmount = initialAmount;
            PersistsOnRegroup = persistsOnRegroup;
            ShowInTopBar = showInTopBar;
            DisplayOrder = displayOrder;
            Description = description ?? string.Empty;
            if (positions <= 0 || double.IsNaN(positions) || double.IsInfinity(positions)) throw new ArgumentOutOfRangeException(nameof(positions));
            Positions = positions;
        }

        public string Id { get; }

        /// <summary>Nombre operativo en mayúsculas ("CHATARRA").</summary>
        public string Name { get; }

        /// <summary>Abreviatura de 2-4 letras para la barra superior ("CHT").</summary>
        public string Abbreviation { get; }

        /// <summary>Unidad de medida ("kg", "L", "u", "cart.").</summary>
        public string Unit { get; }

        public ItemCategory Category { get; }

        public StorageClass StorageClass { get; }

        /// <summary>Masa por unidad, para carga de vehículos (0.0.29).</summary>
        public double UnitMassKg { get; }

        /// <summary>Capacidad inicial de la base antes de almacenes (0.0.8).</summary>
        public double BaseCapacity { get; }

        public double InitialAmount { get; }

        /// <summary>Se conserva al ejecutar un Reagrupamiento (0.0.60).</summary>
        public bool PersistsOnRegroup { get; }

        public bool ShowInTopBar { get; }

        public int DisplayOrder { get; }

        public string Description { get; }

        /// <summary>
        /// Posiciones de palé que ocupa una unidad en un depósito medido por posiciones (0.0.19):
        /// 1 para un palé cargado, 0.1 para un palé vacío (se apilan de diez en diez).
        /// </summary>
        public double Positions { get; }

        public override string ToString()
        {
            return Id;
        }
    }
}
