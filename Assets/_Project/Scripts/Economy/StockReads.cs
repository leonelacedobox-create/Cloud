using System;

namespace Retaguardia.Economy
{
    /// <summary>
    /// Lo que una vista muestra de un artículo, en función de lo que hay de él (<paramref name="amount"/>) y de dos
    /// parámetros de la vista (0.0.91). Ha de ser una función pura y guardarse en un campo estático, para que leerla no
    /// asigne memoria.
    /// </summary>
    public delegate double StockView(double amount, double a, double b);

    /// <summary>
    /// Registro de lo que una vista lee de unas existencias mientras compone (0.0.91). Abierto con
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
    /// <para>
    /// <see cref="Stockpile.View"/> tampoco anota el artículo, sino la vista con sus parámetros y su resultado: el
    /// artículo solo cuenta como cambiado si la vista daría ahora otro resultado (bit a bit). Un panel que muestra los
    /// litros enteros de gasóleo, o las unidades enteras que faltan de un coste, recompone al cambiar el entero.
    /// </para>
    /// <para>
    /// Si un artículo también se leyó por su valor, cualquier cambio suyo cuenta, y sus comprobaciones y vistas no
    /// hacen falta.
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

        private int[] _viewItems = new int[4];
        private StockView[] _views = new StockView[4];
        private double[] _viewA = new double[4];
        private double[] _viewB = new double[4];
        private double[] _viewResults = new double[4];
        private int _viewCount;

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

        /// <summary>Vistas distintas anotadas (artículo, función y parámetros).</summary>
        public int ViewCount => _viewCount;

        /// <summary>Índice del artículo de la vista <paramref name="index"/>.</summary>
        public int ViewItem(int index) => _viewItems[index];

        /// <summary>Función de la vista <paramref name="index"/>.</summary>
        public StockView ViewOf(int index) => _views[index];

        /// <summary>Primer parámetro de la vista <paramref name="index"/>.</summary>
        public double ViewA(int index) => _viewA[index];

        /// <summary>Segundo parámetro de la vista <paramref name="index"/>.</summary>
        public double ViewB(int index) => _viewB[index];

        /// <summary>Lo que dio la vista <paramref name="index"/> al anotarla.</summary>
        public double ViewResult(int index) => _viewResults[index];

        internal void Clear(int size)
        {
            for (int i = 0; i < _count; i++) _marked[_items[i]] = false;
            _count = 0;
            for (int i = 0; i < _checkCount; i++) _checked[_checks[i]] = false;
            _checkCount = 0;
            _viewCount = 0;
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

        /// <summary>
        /// Anota una vista y lo que dio. La misma vista con los mismos parámetros sobre el mismo artículo se anota una
        /// vez: mientras se compone, lo que hay no cambia, y da lo mismo.
        /// </summary>
        internal void View(int index, StockView view, double a, double b, double result)
        {
            long ab = BitConverter.DoubleToInt64Bits(a);
            long bb = BitConverter.DoubleToInt64Bits(b);
            for (int k = 0; k < _viewCount; k++)
            {
                if (_viewItems[k] == index && ReferenceEquals(_views[k], view)
                    && BitConverter.DoubleToInt64Bits(_viewA[k]) == ab && BitConverter.DoubleToInt64Bits(_viewB[k]) == bb) return;
            }

            if (_viewCount == _views.Length)
            {
                int size = _views.Length * 2;
                Array.Resize(ref _viewItems, size);
                Array.Resize(ref _views, size);
                Array.Resize(ref _viewA, size);
                Array.Resize(ref _viewB, size);
                Array.Resize(ref _viewResults, size);
            }

            _viewItems[_viewCount] = index;
            _views[_viewCount] = view;
            _viewA[_viewCount] = a;
            _viewB[_viewCount] = b;
            _viewResults[_viewCount] = result;
            _viewCount++;
        }
    }
}
