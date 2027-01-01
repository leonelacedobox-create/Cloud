using System;
using System.Collections.Generic;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Economy.Costing
{
    /// <summary>
    /// Coste de fabricación de cada artículo (0.0.91). Cada artículo se descompone por su receta
    /// canónica hasta las materias primas: la primera receta del catálogo que lo da como producto
    /// principal en una planta automática (sin puestos manuales, muelle ni reciclaje) y, si no la hay,
    /// la primera manual. Da, por unidad, los minutos de máquina de toda la cadena (1 s de
    /// simulación = 1 min de campaña) y las materias primas consumidas. Los subproductos no descuentan
    /// coste; un ciclo de recetas se corta tratando el artículo repetido como materia prima. Se calcula
    /// una vez al construirse: C# puro, sin estado de partida.
    /// </summary>
    public sealed class ProductionCost
    {
        private readonly RecipeDefinition[] _recipe;
        private readonly double[] _minutes;
        private readonly ItemBundle[] _raw;
        private readonly byte[] _state;
        private readonly List<ItemId> _rawItems = new List<ItemId>();

        public ProductionCost(GameCatalog catalog)
        {
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            int n = catalog.Items.Count;
            _recipe = new RecipeDefinition[n];
            _minutes = new double[n];
            _raw = new ItemBundle[n];
            _state = new byte[n];
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (RecipeDefinition r in catalog.Recipes)
                {
                    if (r.Outputs.Count == 0 || (pass == 0 && !Automatic(r))) continue;
                    int item = r.Outputs[0].Item.Index;
                    if (_recipe[item] == null) _recipe[item] = r;
                }
            }

            var used = new bool[n];
            for (int i = 0; i < n; i++)
            {
                Resolve(i);
                ItemBundle raw = _raw[i];
                for (int k = 0; k < raw.Count; k++) used[raw[k].Item.Index] = true;
            }

            for (int i = 0; i < n; i++)
            {
                if (used[i]) _rawItems.Add(new ItemId(i));
            }
        }

        public GameCatalog Catalog { get; }

        /// <summary>Materias primas que aparecen en algún coste, en orden de catálogo.</summary>
        public IReadOnlyList<ItemId> RawItems => _rawItems;

        /// <summary>Planta automática de la cadena: ni puesto manual, ni muelle, ni reciclaje.</summary>
        public static bool Automatic(RecipeDefinition r) =>
            r.Station != RecipeStation.Manual && r.Station != RecipeStation.Dock && r.Station != RecipeStation.Recycling;

        /// <summary>Receta canónica del artículo (null si no se fabrica).</summary>
        public RecipeDefinition RecipeOf(ItemId item) => Valid(item) ? _recipe[item.Index] : null;

        /// <summary>Minutos de máquina de toda la cadena por unidad del artículo.</summary>
        public double MinutesOf(ItemId item) => Valid(item) ? _minutes[item.Index] : 0;

        /// <summary>Materias primas por unidad del artículo (la propia unidad si es materia prima).</summary>
        public ItemBundle RawOf(ItemId item) => Valid(item) ? _raw[item.Index] : ItemBundle.Empty;

        /// <summary>El artículo no tiene receta con entradas: se recoge, se extrae o llega del frente.</summary>
        public bool IsRaw(ItemId item) => Valid(item) && (_recipe[item.Index] == null || _recipe[item.Index].Inputs.Count == 0);

        /// <summary>Minutos de máquina de un disparo del calibre: su caja repartida entre sus disparos.</summary>
        public double MinutesPerRound(CaliberDefinition caliber) =>
            caliber == null || caliber.RoundsPerBox <= 0 ? 0 : MinutesOf(caliber.BoxItem) / caliber.RoundsPerBox;

        /// <summary>Materia prima del calibre por disparo.</summary>
        public double RawPerRound(CaliberDefinition caliber, ItemId raw) =>
            caliber == null || caliber.RoundsPerBox <= 0 ? 0 : RawOf(caliber.BoxItem).AmountOf(raw) / caliber.RoundsPerBox;

        private bool Valid(ItemId item) => item.Index >= 0 && item.Index < _recipe.Length;

        private void Resolve(int item)
        {
            if (_state[item] != 0) return;
            RecipeDefinition r = _recipe[item];
            if (r == null || r.Inputs.Count == 0)
            {
                _raw[item] = ItemBundle.Single(new ItemId(item), 1);
                _minutes[item] = r != null ? r.Seconds / r.Outputs[0].Amount : 0;
                _state[item] = 2;
                return;
            }

            _state[item] = 1;
            double output = r.Outputs[0].Amount;
            double minutes = r.Seconds / output;
            var parts = new List<ItemAmount>();
            for (int k = 0; k < r.Inputs.Count; k++)
            {
                ItemAmount input = r.Inputs[k];
                int i = input.Item.Index;
                double share = input.Amount / output;
                Resolve(i);
                if (_state[i] != 2)
                {
                    // Ciclo de recetas: el artículo que se está descomponiendo cuenta aquí como materia prima.
                    parts.Add(new ItemAmount(input.Item, share));
                    continue;
                }

                minutes += _minutes[i] * share;
                ItemBundle sub = _raw[i];
                for (int m = 0; m < sub.Count; m++) parts.Add(sub[m].Scale(share));
            }

            _minutes[item] = minutes;
            _raw[item] = new ItemBundle(parts);
            _state[item] = 2;
        }
    }
}
