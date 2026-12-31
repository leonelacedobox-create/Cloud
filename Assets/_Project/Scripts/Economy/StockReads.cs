using System;

namespace Retaguardia.Economy
{
    /// <summary>
    /// Registro de lo que una vista lee de unas existencias mientras compone (0.0.75). Abierto con
    /// <see cref="Stockpile.BeginReads"/>, cada consulta de un artículo lo anota. Cerrado con
    /// <see cref="Stockpile.EndReads"/>, <see cref="Stockpile.ChangedSince"/> dice si alguno de los artículos
    /// leídos ha cambiado desde entonces. Así un panel que lee las raciones no recompone porque los grupos
    /// electrógenos quemen gasóleo. No entra en la huella ni en el guardado.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Las lecturas se anotan también en los registros abiertos antes (un panel que compone dentro de otro):
    /// lo que lee el de dentro también lo lee el de fuera.
    /// </para>
    /// <para>
    /// <see cref="Stockpile.Has"/> (y con ella <see cref="Stockpile.CanAfford"/>) no anota el artículo, sino la
    /// comprobación: la mayor cantidad pedida que había y la menor que faltaba. El artículo solo cuenta como
    /// cambiado si alguna comprobación daría ahora otro resultado. Un panel que solo pregunta si alcanza el
    /// gasóleo para un coste no recompone porque se queme gasóleo mientras siga alcanzando.
    /// </para>
    /// </remarks>
    public sealed class StockReads
    {
        private bool[] _marked = Array.Empty<bool>();
        private int[] _items = new int[16];
        private int _count;

        private bool[] _checked = Array.Empty<bool>();
        private double[] _atLeast = Array.Empty<double>();
        private double[] _below = Array.Empty<double>();
        private int[] _checks = new int[8];
        private int _checkCount;

        internal StockReads Outer;
        internal Stockpile Open;

        /// <summary>Existencias de la última lectura cerrada (null si no hubo).</summary>
        public Stockpile Source { get; internal set; }

        /// <summary>Revisión de <see cref="Source"/> al cerrar la lectura.</summary>
        public long Revision { get; internal set; }

        /// <summary>Artículos distintos leídos por su valor: cualquier cambio suyo cuenta.</summary>
        public int Count => _count;

        public int this[int index] => _items[index];

        /// <summary>Artículos distintos de los que solo se comprobó si había una cantidad (también leídos por su valor, si lo fueron).</summary>
        public int CheckCount => _checkCount;

        /// <summary>Índice del artículo de la comprobación <paramref name="index"/>.</summary>
        public int CheckAt(int index) => _checks[index];

        /// <summary>Verdadero si el artículo se leyó por su valor.</summary>
        public bool IsMarked(int item) => item >= 0 && item < _marked.Length && _marked[item];

        /// <summary>La mayor cantidad comprobada que había del artículo (−∞ si ninguna).</summary>
        public double AtLeast(int item) => item >= 0 && item < _checked.Length && _checked[item] ? _atLeast[item] : double.NegativeInfinity;

        /// <summary>La menor cantidad comprobada que faltaba del artículo (+∞ si ninguna).</summary>
        public double Below(int item) => item >= 0 && item < _checked.Length && _checked[item] ? _below[item] : double.PositiveInfinity;

        internal void Clear(int size)
        {
            for (int i = 0; i < _count; i++) _marked[_items[i]] = false;
            _count = 0;
            for (int i = 0; i < _checkCount; i++) _checked[_checks[i]] = false;
            _checkCount = 0;
            if (_marked.Length < size) _marked = new bool[size];
            if (_checked.Length < size)
            {
                _checked = new bool[size];
                _atLeast = new double[size];
                _below = new double[size];
            }
        }

        internal void Mark(int index)
        {
            if (_marked[index]) return;
            _marked[index] = true;
            if (_count == _items.Length) Array.Resize(ref _items, _items.Length * 2);
            _items[_count++] = index;
        }

        /// <summary>Anota una comprobación: si había <paramref name="amount"/> del artículo.</summary>
        internal void Check(int index, double amount, bool reached)
        {
            if (double.IsNaN(amount))
            {
                // Sin umbral que comparar: cuenta como leído por su valor.
                Mark(index);
                return;
            }

            if (reached) Merge(index, amount, double.PositiveInfinity);
            else Merge(index, double.NegativeInfinity, amount);
        }

        /// <summary>Añade las cotas de otra lectura: la que había sube, la que faltaba baja.</summary>
        internal void Merge(int index, double atLeast, double below)
        {
            if (!_checked[index])
            {
                _checked[index] = true;
                _atLeast[index] = double.NegativeInfinity;
                _below[index] = double.PositiveInfinity;
                if (_checkCount == _checks.Length) Array.Resize(ref _checks, _checks.Length * 2);
                _checks[_checkCount++] = index;
            }

            if (atLeast > _atLeast[index]) _atLeast[index] = atLeast;
            if (below < _below[index]) _below[index] = below;
        }
    }
}
