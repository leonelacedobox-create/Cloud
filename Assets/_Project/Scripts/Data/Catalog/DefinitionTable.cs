using System;
using System.Collections;
using System.Collections.Generic;
using Retaguardia.Core.Diagnostics;

namespace Retaguardia.Data.Catalog
{
    /// <summary>Definición de datos identificada por clave estable (p. ej. "cal.762").</summary>
    public interface IDefinition
    {
        string Id { get; }
    }

    /// <summary>Tabla inmutable de definiciones, en el orden del archivo de catálogo, con búsqueda por clave.</summary>
    public sealed class DefinitionTable<T> : IReadOnlyList<T> where T : class, IDefinition
    {
        private readonly T[] _items;
        private readonly Dictionary<string, int> _byId = new Dictionary<string, int>(StringComparer.Ordinal);

        public DefinitionTable(IEnumerable<T> items, string kindLabel)
        {
            Guard.NotNull(items, nameof(items));
            KindLabel = kindLabel ?? typeof(T).Name;
            _items = new List<T>(items).ToArray();
            for (int i = 0; i < _items.Length; i++)
            {
                if (_items[i] == null) throw new ArgumentException(KindLabel + ": definición nula en posición " + i + ".");
                if (_byId.ContainsKey(_items[i].Id)) throw new ArgumentException(KindLabel + ": clave duplicada '" + _items[i].Id + "'.");
                _byId.Add(_items[i].Id, i);
            }
        }

        public static DefinitionTable<T> Empty(string kindLabel) => new DefinitionTable<T>(Array.Empty<T>(), kindLabel);

        public string KindLabel { get; }

        public int Count => _items.Length;

        public T this[int index] => _items[index];

        public T Require(string id)
        {
            int index;
            if (id == null || !_byId.TryGetValue(id, out index))
            {
                throw new KeyNotFoundException(KindLabel + " no definido en catálogo: '" + id + "'.");
            }

            return _items[index];
        }

        public bool TryGet(string id, out T definition)
        {
            int index;
            if (id != null && _byId.TryGetValue(id, out index))
            {
                definition = _items[index];
                return true;
            }

            definition = null;
            return false;
        }

        public bool Contains(string id) => id != null && _byId.ContainsKey(id);

        public int IndexOf(string id)
        {
            int index;
            return id != null && _byId.TryGetValue(id, out index) ? index : -1;
        }

        public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)_items).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => _items.GetEnumerator();
    }
}
