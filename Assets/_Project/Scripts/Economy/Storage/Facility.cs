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
    /// Desde 0.0.19 el depósito se puede fraccionar en SECCIONES: fracciones de la capacidad
    /// reservadas a un artículo. Lo que un artículo ocupa dentro de su sección no compite con
    /// nadie; lo que la excede, y todo lo de los artículos sin sección, se reparte la ZONA COMÚN
    /// (capacidad no reservada), donde rige la prioridad de llenado.
    /// </summary>
    public sealed class Facility
    {
        /// <summary>Fracción máxima reservable en secciones: el resto es siempre zona común.</summary>
        public const double MaxReserved = 0.90;

        /// <summary>Paso de las secciones (5 % de la capacidad).</summary>
        public const double SectionStep = 0.05;

        private readonly List<ItemId> _items = new List<ItemId>();
        private readonly List<double> _measures = new List<double>();
        private readonly List<double> _sections = new List<double>();
        private double _reserved;
        private string _commonKey;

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

        /// <summary>Clave de alerta de la zona común ("ubicación/depósito/común").</summary>
        public string CommonAlertKey => _commonKey ?? (_commonKey = AlertKey + "/común");

        /// <summary>Fracción de la capacidad reservada en secciones (0 sin secciones).</summary>
        public double TotalReserved => _reserved;

        public bool HasSections => _reserved > 1e-9;

        /// <summary>Capacidad de la zona común (no reservada), en la magnitud del depósito.</summary>
        public double CommonCapacity => Unlimited ? double.PositiveInfinity : Capacity * (1 - _reserved);

        /// <summary>Ocupación de la zona común: artículos sin sección y excesos sobre su sección.</summary>
        public double CommonUsed
        {
            get
            {
                if (!HasSections) return Used;
                double capacity = Capacity, used = 0;
                for (int i = 0; i < _items.Count; i++)
                {
                    double over = Stock.Get(_items[i]) * _measures[i] - _sections[i] * capacity;
                    if (over > 0) used += over;
                }

                return used;
            }
        }

        /// <summary>Ocupación [0, ∞) de la zona común respecto de su capacidad.</summary>
        public double CommonFill
        {
            get
            {
                if (Unlimited) return 0;
                double capacity = CommonCapacity;
                return capacity > 0 ? CommonUsed / capacity : (CommonUsed > 1e-9 ? 1 : 0);
            }
        }

        /// <summary>Posición del artículo en el depósito (−1 si no lo aloja).</summary>
        public int SlotOf(ItemId item)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].Index == item.Index) return i;
            }

            return -1;
        }

        /// <summary>Fracción de la capacidad reservada al artículo (0 sin sección).</summary>
        public double SectionOf(ItemId item)
        {
            int slot = SlotOf(item);
            return slot < 0 ? 0 : _sections[slot];
        }

        /// <summary>Ocupación del artículo dentro de su sección [0, 1] (0 sin sección).</summary>
        public double SectionFill(ItemId item)
        {
            int slot = SlotOf(item);
            if (slot < 0 || _sections[slot] <= 0) return 0;
            double reserved = _sections[slot] * Capacity;
            return reserved > 0 ? Math.Min(1, Stock.Get(item) * _measures[slot] / reserved) : 0;
        }

        /// <summary>Espacio disponible sin tener en cuenta secciones (artículo sin sección en depósito sin secciones).</summary>
        public double RoomFor(FillPriority priority)
        {
            if (Unlimited) return double.PositiveInfinity;
            return Math.Max(0, Capacity * priority.Ceiling() - Used);
        }

        /// <summary>
        /// Espacio disponible para un artículo, en la magnitud del depósito: el hueco de su
        /// sección más el hueco que su prioridad le deja en la zona común.
        /// </summary>
        public double RoomFor(ItemId item, FillPriority priority) => RoomForSlot(SlotOf(item), priority);

        internal double RoomForSlot(int slot, FillPriority priority)
        {
            if (Unlimited) return double.PositiveInfinity;
            double capacity = Capacity;
            if (!HasSections) return Math.Max(0, capacity * priority.Ceiling() - Used);
            double own = 0, commonUsed = 0;
            for (int i = 0; i < _items.Count; i++)
            {
                double used = Stock.Get(_items[i]) * _measures[i];
                double reserved = _sections[i] * capacity;
                if (used > reserved) commonUsed += used - reserved;
                else if (i == slot) own = reserved - used;
            }

            return own + Math.Max(0, capacity * (1 - _reserved) * priority.Ceiling() - commonUsed);
        }

        /// <summary>Fracción máxima que admitiría la sección del artículo (lo que dejan libre las demás).</summary>
        public double MaxSectionFor(ItemId item)
        {
            double others = _reserved - SectionOf(item);
            return Math.Max(0, Math.Floor((MaxReserved - others) / SectionStep + 1e-6) * SectionStep);
        }

        internal void SetSection(ItemId item, double fraction)
        {
            int slot = SlotOf(item);
            if (slot < 0) return;
            _sections[slot] = Math.Max(0, fraction);
            double total = 0;
            for (int i = 0; i < _sections.Count; i++) total += _sections[i];
            _reserved = total;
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
            _sections.Add(0);
        }
    }
}
