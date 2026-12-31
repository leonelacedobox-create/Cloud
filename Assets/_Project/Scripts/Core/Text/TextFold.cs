using System.Collections.Generic;

namespace Retaguardia.Core.Text
{
    /// <summary>
    /// Plegado de texto para búsquedas y reconocimiento de términos (0.0.75): mayúsculas sin acentos (Á → A, ñ → N,
    /// ü → U). Lo comparten la búsqueda de la consola de radio (0.0.73) y el glosario, de modo que LOGÍSTICA y logistica
    /// son la misma palabra en los dos.
    /// </summary>
    public static class TextFold
    {
        /// <summary>Carácter en mayúscula y sin acento.</summary>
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

        /// <summary>
        /// Carácter de palabra: letra o cifra. Todo lo demás separa (espacio, puntuación, guion, barra, punto), así que
        /// "AMT-2/HC" son las palabras AMT, 2 y HC, y "SDO." es SDO.
        /// </summary>
        public static bool IsWordChar(char c) => char.IsLetterOrDigit(c);

        /// <summary>Palabras plegadas de un texto, en orden.</summary>
        public static List<string> Words(string text)
        {
            var words = new List<string>();
            if (string.IsNullOrEmpty(text)) return words;
            int i = 0;
            while (i < text.Length)
            {
                if (!IsWordChar(text[i]))
                {
                    i++;
                    continue;
                }

                int start = i;
                while (i < text.Length && IsWordChar(text[i])) i++;
                var chars = new char[i - start];
                for (int k = 0; k < chars.Length; k++) chars[k] = Fold(text[start + k]);
                words.Add(new string(chars));
            }

            return words;
        }

        /// <summary>Clave plegada de una forma: sus palabras separadas por un espacio ("T.R.C." → "T R C").</summary>
        public static string Key(string text) => string.Join(" ", Words(text));

        /// <summary>
        /// Huella de una palabra plegada leída del texto original sin crear cadenas (FNV-1a sobre los caracteres plegados).
        /// La misma palabra da la misma huella venga de una cadena plegada o del texto con acentos.
        /// </summary>
        public static int WordHash(string text, int start, int length)
        {
            unchecked
            {
                uint h = 2166136261;
                for (int i = 0; i < length; i++)
                {
                    h ^= Fold(text[start + i]);
                    h *= 16777619;
                }

                return (int)h;
            }
        }

        /// <summary>Compara la palabra del texto (plegando al vuelo) con una palabra ya plegada.</summary>
        public static bool WordEquals(string text, int start, int length, string folded)
        {
            if (folded.Length != length) return false;
            for (int i = 0; i < length; i++)
                if (Fold(text[start + i]) != folded[i]) return false;
            return true;
        }
    }
}
