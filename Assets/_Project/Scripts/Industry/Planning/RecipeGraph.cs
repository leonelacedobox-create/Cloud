using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Industry.Planning
{
    /// <summary>
    /// Grafo de transformación derivado del catálogo: qué recetas producen y consumen cada
    /// artículo y en qué escalón de la cadena está (0 = materia prima obtenida sin entradas;
    /// después, la transformación más larga por recetas primarias: chatarra 0 → latón 1 →
    /// vainas 2 → cartuchos 3 → caja 4). Inmutable y sin estado de partida.
    /// </summary>
    public sealed class RecipeGraph
    {
        private readonly List<RecipeDefinition>[] _producers;
        private readonly List<RecipeDefinition>[] _consumers;
        private readonly int[] _tier;
        private readonly bool[] _cyclic;
        private readonly List<ItemId> _byTier = new List<ItemId>();

        public RecipeGraph(ItemCatalog items, IEnumerable<RecipeDefinition> recipes)
        {
            Items = items ?? throw new ArgumentNullException(nameof(items));
            int n = items.Count;
            _producers = new List<RecipeDefinition>[n];
            _consumers = new List<RecipeDefinition>[n];
            _tier = new int[n];
            _cyclic = new bool[n];
            for (int i = 0; i < n; i++)
            {
                _producers[i] = new List<RecipeDefinition>();
                _consumers[i] = new List<RecipeDefinition>();
                _tier[i] = -1;
            }

            var all = new List<RecipeDefinition>(recipes);
            all.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            Recipes = all;
            foreach (RecipeDefinition r in all)
            {
                for (int i = 0; i < r.Outputs.Count; i++) _producers[r.Outputs[i].Item.Index].Add(r);
                for (int i = 0; i < r.Inputs.Count; i++) _consumers[r.Inputs[i].Item.Index].Add(r);
            }

            // Primero las recetas cuyo producto principal es el artículo; después las que lo dan como subproducto.
            for (int i = 0; i < n; i++)
            {
                int item = i;
                _producers[i].Sort((a, b) =>
                {
                    bool pa = a.Outputs[0].Item.Index == item, pb = b.Outputs[0].Item.Index == item;
                    if (pa != pb) return pa ? -1 : 1;
                    return a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id);
                });
            }

            var visiting = new bool[n];
            for (int i = 0; i < n; i++) ComputeTier(i, visiting);
            foreach (ItemId id in items.DisplayOrder) _byTier.Add(id);
            _byTier.Sort((a, b) => _tier[a.Index] != _tier[b.Index] ? _tier[a.Index].CompareTo(_tier[b.Index]) : items[a].DisplayOrder.CompareTo(items[b].DisplayOrder));
            foreach (int t in _tier) MaxTier = Math.Max(MaxTier, t);
        }

        public ItemCatalog Items { get; }

        public IReadOnlyList<RecipeDefinition> Recipes { get; }

        /// <summary>Escalón más alto de la cadena.</summary>
        public int MaxTier { get; }

        /// <summary>Artículos ordenados de materia prima a producto final.</summary>
        public IReadOnlyList<ItemId> ItemsByTier => _byTier;

        public IReadOnlyList<RecipeDefinition> ProducersOf(ItemId item) => _producers[item.Index];

        public IReadOnlyList<RecipeDefinition> ConsumersOf(ItemId item) => _consumers[item.Index];

        public int TierOf(ItemId item) => _tier[item.Index];

        /// <summary>El artículo depende de sí mismo por recetas primarias (reciclado): se trata como materia prima.</summary>
        public bool IsCyclic(ItemId item) => _cyclic[item.Index];

        /// <summary>Receta primaria permitida que produce el artículo como salida principal, o null.</summary>
        public RecipeDefinition PrimaryProducer(ItemId item, Func<RecipeDefinition, bool> allowed = null)
        {
            List<RecipeDefinition> list = _producers[item.Index];
            for (int i = 0; i < list.Count; i++)
            {
                RecipeDefinition r = list[i];
                if (r.Outputs[0].Item.Index != item.Index) break;
                if (allowed == null || allowed(r)) return r;
            }

            return null;
        }

        private int ComputeTier(int item, bool[] visiting)
        {
            if (_tier[item] >= 0) return _tier[item];
            if (visiting[item])
            {
                _cyclic[item] = true;
                return 0;
            }

            visiting[item] = true;
            int tier = 0;
            RecipeDefinition primary = null;
            foreach (RecipeDefinition r in _producers[item])
            {
                if (r.Outputs[0].Item.Index == item)
                {
                    primary = r;
                    break;
                }
            }

            if (primary != null)
            {
                for (int i = 0; i < primary.Inputs.Count; i++)
                {
                    tier = Math.Max(tier, 1 + ComputeTier(primary.Inputs[i].Item.Index, visiting));
                }
            }

            visiting[item] = false;
            _tier[item] = tier;
            return tier;
        }
    }
}
