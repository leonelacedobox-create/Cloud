using System;

namespace Retaguardia.Economy
{
    /// <summary>
    /// Registro de lo que una vista lee de unas existencias mientras compone (0.0.73). Abierto con
    /// <see cref="Stockpile.BeginReads"/>, cada consulta de un artículo lo anota. Cerrado con
    /// <see cref="Stockpile.EndReads"/>, <see cref="Stockpile.ChangedSince"/> dice si alguno de los artículos
    /// leídos ha cambiado desde entonces. Así un panel que lee las raciones no recompone porque los grupos
    /// electrógenos quemen gasóleo. No entra en la huella ni en el guardado.
    /// </summary>
    /// <remarks>
    /// Las lecturas se anotan también en los registros abiertos antes (un panel que compone dentro de otro):
    /// lo que lee el de dentro también lo lee el de fuera.
    /// </remarks>
    public sealed class StockReads
    {
        private bool[] _marked = Array.Empty<bool>();
        private int[] _items = new int[16];
        private int _count;

        internal StockReads Outer;
        internal Stockpile Open;

        /// <summary>Existencias de la última lectura cerrada (null si no hubo).</summary>
        public Stockpile Source { get; internal set; }

        /// <summary>Revisión de <see cref="Source"/> al cerrar la lectura.</summary>
        public long Revision { get; internal set; }

        /// <summary>Artículos distintos leídos.</summary>
        public int Count => _count;

        public int this[int index] => _items[index];

        internal void Clear(int size)
        {
            for (int i = 0; i < _count; i++) _marked[_items[i]] = false;
            _count = 0;
            if (_marked.Length < size) _marked = new bool[size];
        }

        internal void Mark(int index)
        {
            if (_marked[index]) return;
            _marked[index] = true;
            if (_count == _items.Length) Array.Resize(ref _items, _items.Length * 2);
            _items[_count++] = index;
        }
    }
}
