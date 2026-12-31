using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Logging;

namespace Retaguardia.Presentation
{
    /// <summary>
    /// Búsqueda de la consola de radio (0.0.73). Sin distinguir mayúsculas ni acentos ("convoy" encuentra "CONVOY";
    /// "logistica", "LOGÍSTICA"). Términos separados por espacios, todos obligatorios; entre comillas, una frase; con un
    /// guion delante, excluido; "#1234" busca el parte de ese número. Los términos se buscan en el origen y en el texto
    /// del parte. La comparación pliega carácter a carácter y no asigna memoria.
    /// </summary>
    public sealed class RadioSearch
    {
        public const int MaxTerms = 8;

        public const int MaxLength = 80;

        public static readonly RadioSearch None = new RadioSearch(string.Empty, Array.Empty<string>(), Array.Empty<string>(), 0);

        private readonly string[] _include;
        private readonly string[] _exclude;

        private RadioSearch(string text, string[] include, string[] exclude, long sequence)
        {
            Text = text;
            _include = include;
            _exclude = exclude;
            Sequence = sequence;
        }

        /// <summary>Texto tal como lo escribió el operador (recortado a <see cref="MaxLength"/>).</summary>
        public string Text { get; }

        /// <summary>Términos obligatorios, ya plegados.</summary>
        public IReadOnlyList<string> Include => _include;

        /// <summary>Términos excluidos, ya plegados.</summary>
        public IReadOnlyList<string> Exclude => _exclude;

        /// <summary>Número de parte pedido con "#N" (0 si ninguno).</summary>
        public long Sequence { get; }

        public bool IsEmpty => _include.Length == 0 && _exclude.Length == 0 && Sequence == 0;

        public static RadioSearch Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return None;
            text = text.Trim();
            if (text.Length > MaxLength) text = text.Substring(0, MaxLength);
            var include = new List<string>();
            var exclude = new List<string>();
            long sequence = 0;
            int i = 0;
            while (i < text.Length && include.Count + exclude.Count < MaxTerms)
            {
                while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
                if (i >= text.Length) break;
                bool negative = false;
                if (text[i] == '-' && i + 1 < text.Length && !char.IsWhiteSpace(text[i + 1]))
                {
                    negative = true;
                    i++;
                }

                string term;
                if (text[i] == '"')
                {
                    int end = text.IndexOf('"', i + 1);
                    if (end < 0) end = text.Length;
                    term = text.Substring(i + 1, end - i - 1);
                    i = end + 1;
                }
                else
                {
                    int start = i;
                    while (i < text.Length && !char.IsWhiteSpace(text[i])) i++;
                    term = text.Substring(start, i - start);
                }

                if (!negative && term.Length > 1 && term[0] == '#'
                    && long.TryParse(term.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out long seq) && seq > 0)
                {
                    sequence = seq;
                    continue;
                }

                string folded = FoldText(term).Trim();
                if (folded.Length == 0) continue;
                List<string> target = negative ? exclude : include;
                if (!target.Contains(folded)) target.Add(folded);
            }

            if (include.Count == 0 && exclude.Count == 0 && sequence == 0) return None;
            return new RadioSearch(text, include.ToArray(), exclude.ToArray(), sequence);
        }

        public bool Matches(in LogEntry e) => Matches(e.Sequence, e.Origin, e.Message);

        public bool Matches(long sequence, string origin, string message)
        {
            if (Sequence != 0 && sequence != Sequence) return false;
            for (int t = 0; t < _include.Length; t++)
            {
                string term = _include[t];
                if (IndexOfFolded(origin, term, 0) < 0 && IndexOfFolded(message, term, 0) < 0) return false;
            }

            for (int t = 0; t < _exclude.Length; t++)
            {
                string term = _exclude[t];
                if (IndexOfFolded(origin, term, 0) >= 0 || IndexOfFolded(message, term, 0) >= 0) return false;
            }

            return true;
        }

        /// <summary>
        /// Marca con <paramref name="open"/> y <paramref name="close"/> cada aparición de los términos obligatorios en
        /// <paramref name="text"/> (los tramos que se solapan se funden). Devuelve el texto sin tocar si no hay ninguna.
        /// </summary>
        public string Mark(string text, string open, string close)
        {
            if (string.IsNullOrEmpty(text) || _include.Length == 0) return text;
            bool[] hit = null;
            for (int t = 0; t < _include.Length; t++)
            {
                string term = _include[t];
                int at = IndexOfFolded(text, term, 0);
                while (at >= 0)
                {
                    hit = hit ?? new bool[text.Length];
                    for (int k = 0; k < term.Length; k++) hit[at + k] = true;
                    at = IndexOfFolded(text, term, at + 1);
                }
            }

            if (hit == null) return text;
            var sb = new StringBuilder(text.Length + 32);
            bool inside = false;
            for (int i = 0; i < text.Length; i++)
            {
                if (hit[i] != inside)
                {
                    sb.Append(hit[i] ? open : close);
                    inside = hit[i];
                }

                sb.Append(text[i]);
            }

            if (inside) sb.Append(close);
            return sb.ToString();
        }

        /// <summary>Carácter en mayúscula y sin acento (Á → A, ñ → N, ü → U).</summary>
        public static char Fold(char c)
        {
            if (c < 128) return c >= 'a' && c <= 'z' ? (char)(c - 32) : c;
            switch (c)
            {
                case 'á': case 'à': case 'â': case 'ä': case 'Á': case 'À': case 'Â': case 'Ä': return 'A';
                case 'é': case 'è': case 'ê': case 'ë': case 'É': case 'È': case 'Ê': case 'Ë': return 'E';
                case 'í': case 'ì': case 'î': case 'ï': case 'Í': case 'Ì': case 'Î': case 'Ï': return 'I';
                case 'ó': case 'ò': case 'ô': case 'ö': case 'Ó': case 'Ò': case 'Ô': case 'Ö': return 'O';
                case 'ú': case 'ù': case 'û': case 'ü': case 'Ú': case 'Ù': case 'Û': case 'Ü': return 'U';
                case 'ñ': case 'Ñ': return 'N';
                case 'ç': case 'Ç': return 'C';
                default: return char.ToUpperInvariant(c);
            }
        }

        public static string FoldText(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var chars = new char[text.Length];
            for (int i = 0; i < text.Length; i++) chars[i] = Fold(text[i]);
            return new string(chars);
        }

        /// <summary>Primera aparición de <paramref name="folded"/> (ya plegado) en <paramref name="text"/> plegando al vuelo.</summary>
        public static int IndexOfFolded(string text, string folded, int start)
        {
            if (text == null || folded == null || folded.Length == 0) return -1;
            int last = text.Length - folded.Length;
            char first = folded[0];
            for (int i = start < 0 ? 0 : start; i <= last; i++)
            {
                if (Fold(text[i]) != first) continue;
                int k = 1;
                while (k < folded.Length && Fold(text[i + k]) == folded[k]) k++;
                if (k == folded.Length) return i;
            }

            return -1;
        }
    }
}
