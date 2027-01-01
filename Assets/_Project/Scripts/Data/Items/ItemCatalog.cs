using System;
using System.Collections.Generic;
using Retaguardia.Core.Diagnostics;

namespace Retaguardia.Data.Items
{
    /// <summary>Catálogo inmutable de artículos con resolución clave ↔ índice.</summary>
    public sealed class ItemCatalog
    {
        private readonly ItemDefinition[] _items;
        private readonly Dictionary<string, int> _byId;
        private readonly ItemId[] _displayOrder;

        public ItemCatalog(IEnumerable<ItemDefinition> items)
        {
            Guard.NotNull(items, nameof(items));
            var list = new List<ItemDefinition>(items);
            _items = list.ToArray();
            _byId = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < _items.Length; i++)
            {
                if (_items[i] == null)
                {
                    throw new ArgumentException("Definición de artículo nula en posición " + i + ".");
                }

                if (_byId.ContainsKey(_items[i].Id))
                {
                    throw new ArgumentException("Artículo duplicado: '" + _items[i].Id + "'.");
                }

                _byId.Add(_items[i].Id, i);
            }

            var order = new List<ItemId>(_items.Length);
            for (int i = 0; i < _items.Length; i++)
            {
                order.Add(new ItemId(i));
            }

            order.Sort((a, b) =>
            {
                int byOrder = _items[a.Index].DisplayOrder.CompareTo(_items[b.Index].DisplayOrder);
                return byOrder != 0 ? byOrder : string.CompareOrdinal(_items[a.Index].Id, _items[b.Index].Id);
            });
            _displayOrder = order.ToArray();
        }

        public int Count => _items.Length;

        public ItemDefinition this[ItemId id] => _items[id.Index];

        public ItemDefinition this[int index] => _items[index];

        /// <summary>Artículos en orden de presentación.</summary>
        public IReadOnlyList<ItemId> DisplayOrder => _displayOrder;

        public ItemId Require(string id)
        {
            int index;
            if (id == null || !_byId.TryGetValue(id, out index))
            {
                throw new KeyNotFoundException("Artículo no definido en catálogo: '" + id + "'.");
            }

            return new ItemId(index);
        }

        public bool TryGet(string id, out ItemId item)
        {
            int index;
            if (id != null && _byId.TryGetValue(id, out index))
            {
                item = new ItemId(index);
                return true;
            }

            item = ItemId.None;
            return false;
        }

        public bool Contains(string id)
        {
            return id != null && _byId.ContainsKey(id);
        }

        /// <summary>El artículo es de este catálogo (0.0.89: un índice fuera de rango nunca llega a un almacén).</summary>
        public bool Contains(ItemId id) => id.Index >= 0 && id.Index < _items.Length;

        public string KeyOf(ItemId id)
        {
            return _items[id.Index].Id;
        }
    }
}
