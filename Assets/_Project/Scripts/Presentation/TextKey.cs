using System;

namespace Retaguardia.Presentation
{
    /// <summary>
    /// Firma de un texto de panel (0.0.74): los datos de los que sale. Si coinciden con los de la vez anterior, el
    /// texto ya compuesto sigue valiendo y no se vuelve a componer.
    /// </summary>
    /// <remarks>
    /// Uso: <see cref="Begin"/>, un <c>Add</c> por cada dato que entre en el texto (los objetos, con <see cref="AddRef"/>,
    /// cuentan por referencia: definiciones, recetas, catálogo) y <see cref="Changed"/> dice si hay que componerlo. Lo que no
    /// entre en la firma no puede cambiar el texto.
    /// </remarks>
    internal sealed class TextKey
    {
        private long[] _values = new long[8];
        private object[] _refs = new object[2];
        private int _count, _refCount, _previous = -1, _previousRefs = -1;
        private bool _changed;

        public TextKey Begin()
        {
            _count = 0;
            _refCount = 0;
            _changed = false;
            return this;
        }

        public TextKey Add(long value)
        {
            if (_count == _values.Length) Array.Resize(ref _values, _values.Length * 2);
            if (_count >= _previous || _values[_count] != value)
            {
                _values[_count] = value;
                _changed = true;
            }

            _count++;
            return this;
        }

        public TextKey Add(int value) => Add((long)value);

        public TextKey Add(bool value) => Add(value ? 1L : 0L);

        public TextKey Add(double value) => Add(BitConverter.DoubleToInt64Bits(value));

        /// <summary>
        /// Objeto por referencia (definición, receta, catálogo, texto ya compuesto). Nombre propio para que un valor
        /// (un enumerado) no entre por aquí encajonado: compararía otra caja cada vez.
        /// </summary>
        public TextKey AddRef(object value)
        {
            if (_refCount == _refs.Length) Array.Resize(ref _refs, _refs.Length * 2);
            if (_refCount >= _previousRefs || !ReferenceEquals(_refs[_refCount], value))
            {
                _refs[_refCount] = value;
                _changed = true;
            }

            _refCount++;
            return this;
        }

        /// <summary>Verdadero si algún dato cambió desde la vez anterior (o es la primera): hay que componer.</summary>
        public bool Changed()
        {
            bool changed = _changed || _count != _previous || _refCount != _previousRefs;
            _previous = _count;
            _previousRefs = _refCount;
            return changed;
        }
    }
}
