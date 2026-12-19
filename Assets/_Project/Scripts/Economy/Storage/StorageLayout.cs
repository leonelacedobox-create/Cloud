using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Economy.Storage
{
    /// <summary>
    /// Árbol de almacenamiento de una ubicación: depósitos y, por artículo, depósito asignado
    /// y prioridad de llenado. Al adjuntarse a una <see cref="Stockpile"/>, su espacio libre
    /// pasa a ser el mínimo entre el hueco del artículo (capacidad y límite de stock) y el
    /// hueco que su prioridad le deja en el depósito.
    /// </summary>
    public sealed class StorageLayout
    {
        private string[] _itemKeys;
        private readonly List<Facility> _facilities = new List<Facility>();
        private readonly Facility[] _facilityOf;
        private readonly double[] _measureOf;
        private readonly FillPriority[] _priority;

        public StorageLayout(Stockpile stock, IEnumerable<FacilityDefinition> definitions, Core.Modifiers.ModifierRegistry modifiers = null)
        {
            Stock = stock;
            ItemCatalog catalog = stock.Catalog;
            _facilityOf = new Facility[catalog.Count];
            _measureOf = new double[catalog.Count];
            _priority = new FillPriority[catalog.Count];
            foreach (FacilityDefinition def in definitions)
            {
                if (!string.Equals(def.LocationId, stock.LocationId, StringComparison.Ordinal)) continue;
                var facility = new Facility(def, stock, modifiers);
                _facilities.Add(facility);
                for (int i = 0; i < catalog.Count; i++)
                {
                    ItemDefinition item = catalog[i];
                    if (item.StorageClass != def.StorageClass || _facilityOf[i] != null) continue;
                    double measure = def.MeasureOf(item);
                    facility.AddItem(new ItemId(i), measure);
                    _facilityOf[i] = facility;
                    _measureOf[i] = measure;
                }
            }

            for (int i = 0; i < catalog.Count; i++) _priority[i] = DefaultPriority(catalog[i]);
        }

        public Stockpile Stock { get; }

        /// <summary>Clave de alerta "ubicación/artículo" calculada una vez por artículo.</summary>
        public string ItemAlertKey(ItemId item)
        {
            if (_itemKeys == null) _itemKeys = new string[Stock.Catalog.Count];
            return _itemKeys[item.Index] ?? (_itemKeys[item.Index] = Stock.LocationId + "/" + Stock.Catalog.KeyOf(item));
        }

        public IReadOnlyList<Facility> Facilities => _facilities;

        /// <summary>Cajas cerradas: prioridad alta por defecto (el producto terminado nunca queda fuera).</summary>
        public static FillPriority DefaultPriority(ItemDefinition item)
        {
            return item.Category == ItemCategory.Supply ? FillPriority.High : FillPriority.Normal;
        }

        public Facility FacilityOf(ItemId item) => _facilityOf[item.Index];

        public bool TryGetFacility(string facilityId, out Facility facility)
        {
            for (int i = 0; i < _facilities.Count; i++)
            {
                if (_facilities[i].Id == facilityId)
                {
                    facility = _facilities[i];
                    return true;
                }
            }

            facility = null;
            return false;
        }

        public FillPriority PriorityOf(ItemId item) => _priority[item.Index];

        public void SetPriority(ItemId item, FillPriority priority)
        {
            _priority[item.Index] = priority;
        }

        /// <summary>Unidades del artículo que caben aún en su depósito según su prioridad.</summary>
        public double Room(ItemId item)
        {
            Facility f = _facilityOf[item.Index];
            double measure = _measureOf[item.Index];
            if (f == null || f.Unlimited || measure <= 0) return double.PositiveInfinity;
            return f.RoomFor(_priority[item.Index]) / measure;
        }
    }
}
