using System;
using System.Collections.Generic;
using Retaguardia.Core.Text;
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
        private readonly int[] _slotOf;
        private readonly double[] _measureOf;
        private readonly FillPriority[] _priority;

        public StorageLayout(Stockpile stock, IEnumerable<FacilityDefinition> definitions, Core.Modifiers.ModifierRegistry modifiers = null)
        {
            Stock = stock;
            ItemCatalog catalog = stock.Catalog;
            _facilityOf = new Facility[catalog.Count];
            _slotOf = new int[catalog.Count];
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
                    _slotOf[i] = facility.Items.Count;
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

        /// <summary>Unidades del artículo que caben aún en su depósito según su sección y su prioridad.</summary>
        public double Room(ItemId item)
        {
            Facility f = _facilityOf[item.Index];
            double measure = _measureOf[item.Index];
            if (f == null || f.Unlimited || measure <= 0) return double.PositiveInfinity;
            return f.RoomForSlot(_slotOf[item.Index], _priority[item.Index]) / measure;
        }

        /// <summary>Fracción de su depósito reservada al artículo (0 sin sección).</summary>
        public double SectionOf(ItemId item)
        {
            Facility f = _facilityOf[item.Index];
            return f == null ? 0 : f.SectionOf(item);
        }

        internal void SetSection(ItemId item, double fraction)
        {
            Facility f = _facilityOf[item.Index];
            if (f != null) f.SetSection(item, fraction);
        }

        /// <summary>
        /// Por qué el depósito no admite más del artículo (sin hueco en el depósito): zona común
        /// llena o, si tiene sección, sección y zona común completas.
        /// </summary>
        public string FacilityBlockText(ItemId item)
        {
            Facility f = _facilityOf[item.Index];
            if (f == null) return string.Empty;
            string priority = _priority[item.Index].ToLabel();
            if (!f.HasSections) return f.Name + " SIN ESPACIO PARA PRIORIDAD " + priority;
            if (f.SectionOf(item) > 0) return "SECCIÓN COMPLETA Y ZONA COMÚN DE " + f.Name + " SIN ESPACIO PARA PRIORIDAD " + priority;
            return "ZONA COMÚN DE " + f.Name + " SIN ESPACIO PARA PRIORIDAD " + priority;
        }

        /// <summary>
        /// El mismo texto que <see cref="FacilityBlockText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.95).
        /// </summary>
        public TextComposer AddFacilityBlockText(TextComposer into, ItemId item)
        {
            Facility f = _facilityOf[item.Index];
            if (f == null) return into;
            if (f.HasSections) into.Add(f.SectionOf(item) > 0 ? "SECCIÓN COMPLETA Y ZONA COMÚN DE " : "ZONA COMÚN DE ");
            return into.Add(f.Name).Add(" SIN ESPACIO PARA PRIORIDAD ").Add(_priority[item.Index].ToLabel());
        }
    }
}
