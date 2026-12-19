using System;
using System.Collections.Generic;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Economy.Storage
{
    /// <summary>
    /// Depósito en ejecución: capacidad compartida (modificada por obras) y artículos que
    /// aloja. La ocupación se calcula siempre desde las existencias, en orden fijo (determinista).
    /// </summary>
    public sealed class Facility
    {
        private readonly List<ItemId> _items = new List<ItemId>();
        private readonly List<double> _measures = new List<double>();

        private readonly ModifierRegistry _modifiers;
        private readonly string _capacityStat;
        private long _capacityRevision = -1;
        private double _capacity;
        private string _alertKey;

        internal Facility(FacilityDefinition definition, Stockpile stock, ModifierRegistry modifiers)
        {
            Definition = definition;
            Stock = stock;
            _modifiers = modifiers;
            _capacityStat = StatKeys.StorageCapacity(definition.StorageClass);
            _capacity = definition.BaseCapacity;
        }

        public FacilityDefinition Definition { get; }

        public string Id => Definition.Id;

        public string Name => Definition.Name;

        public Stockpile Stock { get; }

        /// <summary>Clave de alerta "ubicación/depósito" calculada una vez (sin asignaciones por ciclo).</summary>
        public string AlertKey => _alertKey ?? (_alertKey = Stock.LocationId + "/" + Definition.Id);

        public IReadOnlyList<ItemId> Items => _items;

        public bool Unlimited => Definition.Measure == StorageMeasure.Unlimited;

        /// <summary>
        /// Capacidad compartida vigente (base × obras), en la magnitud del depósito. Se deriva
        /// siempre de los modificadores vigentes: no hay desfase tras una obra ni tras cargar.
        /// </summary>
        public double Capacity
        {
            get
            {
                if (_modifiers != null && _capacityRevision != _modifiers.Revision)
                {
                    _capacityRevision = _modifiers.Revision;
                    _capacity = Math.Max(Definition.BaseCapacity * 0.1, _modifiers.Apply(_capacityStat, Definition.BaseCapacity));
                }

                return _capacity;
            }
        }

        /// <summary>Ocupación actual en la magnitud del depósito.</summary>
        public double Used
        {
            get
            {
                double used = 0;
                for (int i = 0; i < _items.Count; i++)
                {
                    used += Stock.Get(_items[i]) * _measures[i];
                }

                return used;
            }
        }

        /// <summary>Ocupación [0, ∞) respecto de la capacidad (0 si no tiene límite).</summary>
        public double Fill => Unlimited || Capacity <= 0 ? 0 : Used / Capacity;

        /// <summary>Espacio disponible para un artículo de la prioridad indicada, en la magnitud del depósito.</summary>
        public double RoomFor(FillPriority priority)
        {
            if (Unlimited) return double.PositiveInfinity;
            return Math.Max(0, Capacity * priority.Ceiling() - Used);
        }

        /// <summary>Ocupación que aporta una unidad del artículo (0 si no ocupa).</summary>
        public double MeasureOf(ItemId item)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].Index == item.Index) return _measures[i];
            }

            return 0;
        }

        internal void AddItem(ItemId item, double measure)
        {
            _items.Add(item);
            _measures.Add(Math.Max(0, measure));
        }
    }
}
