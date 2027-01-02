using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Retaguardia.Core.Text
{
    /// <summary>
    /// Compone un texto en un búfer reutilizado y solo crea la cadena cuando difiere de la que ya se
    /// tiene (0.0.96). Sirve para los textos de estado que un subsistema recalcula cada minuto o cada
    /// pocos minutos y que casi nunca cambian (motivos de espera, estado logístico): con él, el
    /// recálculo no asigna memoria. Los números salen con el mismo formato que <c>ToString</c>, de modo
    /// que el texto es idéntico al de la concatenación de siempre. No es seguro entre hilos: cada
    /// subsistema tiene el suyo.
    /// </summary>
    public sealed class TextComposer
    {
        private char[] _chars;
        private int _length;

        public TextComposer(int capacity = 128)
        {
            _chars = new char[Math.Max(16, capacity)];
        }

        /// <summary>Caracteres compuestos desde <see cref="Begin"/>.</summary>
        public int Length => _length;

        /// <summary>Carácter compuesto en la posición dada.</summary>
        public char this[int index]
        {
            get
            {
                if ((uint)index >= (uint)_length) throw new ArgumentOutOfRangeException(nameof(index));
                return _chars[index];
            }
        }

        /// <summary>Lo compuesto desde <see cref="Begin"/>, sin copiarlo (0.0.96). Deja de valer al seguir componiendo.</summary>
        public ReadOnlySpan<char> AsSpan() => new ReadOnlySpan<char>(_chars, 0, _length);

        /// <summary>Empieza un texto nuevo sobre el mismo búfer.</summary>
        public TextComposer Begin()
        {
            _length = 0;
            return this;
        }

        public TextComposer Add(string text)
        {
            if (string.IsNullOrEmpty(text)) return this;
            Reserve(text.Length);
            text.CopyTo(0, _chars, _length, text.Length);
            _length += text.Length;
            return this;
        }

        /// <summary>Un tramo de texto, como <c>Add(new string(text))</c> sin crear la cadena (0.0.96).</summary>
        public TextComposer Add(ReadOnlySpan<char> text)
        {
            if (text.IsEmpty) return this;
            Reserve(text.Length);
            text.CopyTo(new Span<char>(_chars, _length, text.Length));
            _length += text.Length;
            return this;
        }

        /// <summary>Añade lo compuesto en <paramref name="other"/>, que debe ser otro búfer (0.0.96).</summary>
        public TextComposer Add(TextComposer other)
        {
            if (ReferenceEquals(other, this)) throw new ArgumentException("Un búfer no se añade a sí mismo.", nameof(other));
            return other != null ? Add(other.AsSpan()) : this;
        }

        /// <summary>Lo escrito en <paramref name="text"/>, como <c>Add(text.ToString())</c> sin crear la cadena (0.0.96).</summary>
        public TextComposer Add(StringBuilder text)
        {
            if (text == null || text.Length == 0) return this;
            Reserve(text.Length);
            text.CopyTo(0, _chars, _length, text.Length);
            _length += text.Length;
            return this;
        }

        /// <summary>Deja lo compuesto en sus primeros <paramref name="length"/> caracteres (0.0.96).</summary>
        public TextComposer Truncate(int length)
        {
            if ((uint)length > (uint)_length) throw new ArgumentOutOfRangeException(nameof(length));
            _length = length;
            return this;
        }

        public TextComposer Add(char c)
        {
            Reserve(1);
            _chars[_length++] = c;
            return this;
        }

        /// <summary>Entero como en la concatenación (<c>"…" + n</c>), es decir, <c>n.ToString()</c>.</summary>
        public TextComposer Add(int value)
        {
            int written;
            while (!value.TryFormat(Free(), out written)) Grow();
            _length += written;
            return this;
        }

        /// <summary>Entero como <c>value.ToString(format)</c>, p. ej. <c>"00"</c> (0.0.96).</summary>
        public TextComposer Add(int value, string format)
        {
            int written;
            while (!value.TryFormat(Free(), out written, format)) Grow();
            _length += written;
            return this;
        }

        /// <summary>Entero largo como en la concatenación (<c>"…" + n</c>), es decir, <c>n.ToString()</c> (0.0.96).</summary>
        public TextComposer Add(long value)
        {
            int written;
            while (!value.TryFormat(Free(), out written)) Grow();
            _length += written;
            return this;
        }

        /// <summary>Entero largo como <c>value.ToString(format, CultureInfo.InvariantCulture)</c>, p. ej. <c>"00"</c> o <c>"#,0"</c> (0.0.96).</summary>
        public TextComposer Add(long value, string format)
        {
            int written;
            while (!value.TryFormat(Free(), out written, format, CultureInfo.InvariantCulture)) Grow();
            _length += written;
            return this;
        }

        /// <summary>El texto en mayúsculas, como <c>text.ToUpperInvariant()</c>, sin crear la cadena (0.0.96).</summary>
        public TextComposer AddUpperInvariant(string text)
        {
            if (string.IsNullOrEmpty(text)) return this;
            Reserve(text.Length);
            _length += text.AsSpan().ToUpperInvariant(new Span<char>(_chars, _length, text.Length));
            return this;
        }

        /// <summary>Número como en la concatenación (<c>"…" + x</c>), es decir, <c>x.ToString()</c> (0.0.96).</summary>
        public TextComposer Add(double value)
        {
            int written;
            while (!value.TryFormat(Free(), out written)) Grow();
            _length += written;
            return this;
        }

        /// <summary>Número como <c>value.ToString(format, CultureInfo.InvariantCulture)</c>.</summary>
        public TextComposer Add(double value, string format)
        {
            int written;
            while (!value.TryFormat(Free(), out written, format, CultureInfo.InvariantCulture)) Grow();
            _length += written;
            return this;
        }

        /// <summary>
        /// Pone en mayúsculas lo compuesto desde la posición <paramref name="start"/>, como <c>ToUpperInvariant</c> sobre
        /// ese tramo (0.0.96).
        /// </summary>
        public TextComposer UpperInvariant(int start)
        {
            if ((uint)start > (uint)_length) throw new ArgumentOutOfRangeException(nameof(start));
            int count = _length - start;
            if (count == 0) return this;
            Reserve(count);
            var source = new Span<char>(_chars, start, count);
            var copy = new Span<char>(_chars, _length, count);
            source.CopyTo(copy);
            ((ReadOnlySpan<char>)copy).ToUpperInvariant(source);
            return this;
        }

        /// <summary>
        /// Cambia <paramref name="from"/> por <paramref name="to"/> en lo compuesto desde la posición <paramref name="start"/>,
        /// como <c>Replace</c> sobre ese tramo (0.0.96).
        /// </summary>
        public TextComposer Replace(int start, char from, char to)
        {
            if ((uint)start > (uint)_length) throw new ArgumentOutOfRangeException(nameof(start));
            for (int i = start; i < _length; i++)
            {
                if (_chars[i] == from) _chars[i] = to;
            }

            return this;
        }

        /// <summary>
        /// Posición de la primera aparición, en el tramo que va de <paramref name="start"/> a <paramref name="end"/>, de lo compuesto
        /// desde <paramref name="from"/> hasta el final, o -1: como <c>IndexOf</c> ordinal de lo último sobre lo anterior (0.0.96).
        /// </summary>
        public int IndexOf(int start, int end, int from)
        {
            if ((uint)from > (uint)_length) throw new ArgumentOutOfRangeException(nameof(from));
            if ((uint)end > (uint)_length) throw new ArgumentOutOfRangeException(nameof(end));
            if ((uint)start > (uint)end) throw new ArgumentOutOfRangeException(nameof(start));
            int at = new ReadOnlySpan<char>(_chars, start, end - start).IndexOf(new ReadOnlySpan<char>(_chars, from, _length - from));
            return at < 0 ? -1 : start + at;
        }

        /// <summary>Verdadero si lo compuesto dice exactamente lo mismo que <paramref name="current"/>.</summary>
        public bool Matches(string current)
            => current != null && new ReadOnlySpan<char>(_chars, 0, _length).SequenceEqual(current.AsSpan());

        /// <summary>El texto compuesto: <paramref name="current"/> si dice lo mismo; si no, una cadena nueva.</summary>
        public string Text(string current) => Matches(current) ? current : ToString();

        /// <summary>Cadena nueva con lo compuesto.</summary>
        public override string ToString() => new string(_chars, 0, _length);

        /// <summary>
        /// El entero que escribe <c>value.ToString("0", CultureInfo.InvariantCulture)</c>, leído de vuelta sin crear la
        /// cadena (0.0.96). Si dos valores dan lo mismo, escriben lo mismo: un panel puede anotar esto en lugar del valor.
        /// Si lo escrito no es un entero de hasta 15 cifras (valores enormes, infinitos o NaN), devuelve el valor mismo.
        /// </summary>
        public static double PrintedWhole(double value)
        {
            Span<char> buf = stackalloc char[32];
            if (!value.TryFormat(buf, out int written, "0", CultureInfo.InvariantCulture)) return value;
            int i = written > 0 && buf[0] == '-' ? 1 : 0;
            if (written - i < 1 || written - i > 15) return value;
            double n = 0;
            for (int k = i; k < written; k++)
            {
                int digit = buf[k] - '0';
                if ((uint)digit > 9) return value;
                n = n * 10 + digit;
            }

            return i == 1 ? -n : n;
        }

        /// <summary>
        /// La cifra que escribe <c>value.ToString(format, CultureInfo.InvariantCulture)</c>, leída de vuelta sin crear la
        /// cadena (0.0.96): lo que debe anotar una firma para cambiar cuando cambia lo escrito. Hace falta porque los formatos
        /// no redondean igual: los estándar ("F0", "F1") van al par en los puntos medios, como <see cref="Math.Round(double)"/>,
        /// pero los personalizados ("0", "0.0", "#,0") se alejan de cero y antes redondean a 15 cifras. Una firma con
        /// Math.Round y un texto con "0.0" se desfasan en 0,25 (firma 2, texto 0.3) o en 244,5 (firma 244, texto 245).
        /// Si lo escrito no se lee como número (NaN), devuelve el valor mismo; "-0" se distingue de "0".
        /// </summary>
        public static double Printed(double value, string format)
        {
            Span<char> buf = stackalloc char[64];
            if (!value.TryFormat(buf, out int written, format, CultureInfo.InvariantCulture)) return value;
            if (!double.TryParse(buf.Slice(0, written), NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out double n)) return value;
            return n == 0 && written > 0 && buf[0] == '-' ? -double.Epsilon : n;
        }

        private Span<char> Free()
        {
            Reserve(16);
            return new Span<char>(_chars, _length, _chars.Length - _length);
        }

        private void Grow() => Array.Resize(ref _chars, _chars.Length * 2);

        private void Reserve(int extra)
        {
            if (_length + extra > _chars.Length) Array.Resize(ref _chars, Math.Max(_chars.Length * 2, _length + extra));
        }
    }

    /// <summary>
    /// Líneas de un diario que crece por la cabeza y se recorta por la cola (0.0.96). La línea de una entrada se compone una
    /// vez, a partir de su minuto y de su texto, y se conserva mientras la entrada siga en el diario, aunque entren otras por
    /// delante y la desplacen: al recomponer solo se componen, y asignan, las líneas de las entradas nuevas. La entrada se
    /// reconoce por su minuto y por la cadena de su texto (la misma referencia), de modo que la línea conservada es la que se
    /// compondría: quien la usa solo debe componerla a partir de esos dos datos. No es segura entre hilos.
    /// </summary>
    public sealed class TextLines
    {
        private readonly List<long> _minutes = new List<long>();
        private readonly List<string> _texts = new List<string>();
        private readonly List<string> _lines = new List<string>();
        private readonly List<long> _nextMinutes = new List<long>();
        private readonly List<string> _nextTexts = new List<string>();
        private readonly List<string> _nextLines = new List<string>();

        /// <summary>Empieza a recomponer: las entradas se dan luego en su orden, con <see cref="Keep"/> o <see cref="Add"/>.</summary>
        public void Begin()
        {
            _nextMinutes.Clear();
            _nextTexts.Clear();
            _nextLines.Clear();
        }

        /// <summary>
        /// Conserva la línea ya compuesta para la entrada si ya se mostraba; si no, devuelve false y la línea se compone y se
        /// da con <see cref="Add"/>.
        /// </summary>
        public bool Keep(long minute, string text)
        {
            for (int j = 0; j < _lines.Count; j++)
            {
                if (_minutes[j] != minute || !ReferenceEquals(_texts[j], text)) continue;
                Push(minute, text, _lines[j]);
                return true;
            }

            return false;
        }

        /// <summary>La línea compuesta para una entrada nueva.</summary>
        public void Add(long minute, string text, string line) => Push(minute, text, line);

        /// <summary>Termina: deja en <paramref name="lines"/>, en su orden, las líneas de las entradas dadas desde <see cref="Begin"/>.</summary>
        public void End(List<string> lines)
        {
            // Se copian (no se intercambian las listas): tras la primera recomposición ninguna lista vuelve a crecer.
            Copy(_nextMinutes, _minutes);
            Copy(_nextTexts, _texts);
            Copy(_nextLines, _lines);
            Copy(_nextLines, lines);
        }

        /// <summary>Olvida las líneas compuestas (el diario deja de mostrarse).</summary>
        public void Clear()
        {
            _minutes.Clear();
            _texts.Clear();
            _lines.Clear();
            Begin();
        }

        private void Push(long minute, string text, string line)
        {
            _nextMinutes.Add(minute);
            _nextTexts.Add(text);
            _nextLines.Add(line);
        }

        private static void Copy<T>(List<T> from, List<T> into)
        {
            if (into.Count > from.Count) into.RemoveRange(from.Count, into.Count - from.Count);
            for (int i = 0; i < from.Count; i++)
            {
                if (i < into.Count) into[i] = from[i];
                else into.Add(from[i]);
            }
        }
    }
}
