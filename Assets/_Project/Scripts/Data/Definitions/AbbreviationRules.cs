using System;
using System.Collections.Generic;

namespace Retaguardia.Data.Definitions
{
    /// <summary>
    /// Reglas de formación de abreviaturas y códigos (0.0.94), compartidas por el validador de style.json y el censo de
    /// textos. Un código es un bloque de mayúsculas y cifras sin punto ni tilde, con letras de su nombre en orden si la
    /// familia es mnemónica. Una abreviatura de renglón se compone de palabras enteras del nombre, números, unidades o
    /// siglas del cuadro, códigos de material y truncamientos o contracciones con punto que conservan la tilde.
    /// </summary>
    public static class AbbreviationRules
    {
        private static readonly HashSet<string> Stop = new HashSet<string>(StringComparer.Ordinal)
        {
            "DE", "DEL", "LA", "LAS", "LOS", "EL", "EN", "Y", "E", "O", "CON", "SIN", "POR", "PARA", "A", "AL", "UN", "UNA", "MÁS",
        };

        /// <summary>Palabras del nombre que cuentan para la comparación (ni artículos ni preposiciones).</summary>
        public static List<string> Significant(string meaning)
        {
            var list = new List<string>();
            foreach (string w in StyleCatalog.WordsOf(meaning))
                if (!Stop.Contains(w)) list.Add(w);
            return list;
        }

        /// <summary>Abreviatura sin puntos, para comparar códigos y abreviaturas de familias distintas (MUE y MUE.).</summary>
        public static string Normal(string abbr) => StyleCatalog.Fold((abbr ?? string.Empty).Replace(".", string.Empty).Replace(" ", string.Empty));

        /// <summary>Un nombre contiene al otro (RACIONES y RACIONES EN BASE CENTRAL): el mismo concepto.</summary>
        public static bool SameConcept(string a, string b)
        {
            string fa = StyleCatalog.Fold(a), fb = StyleCatalog.Fold(b);
            if (fa.Length == 0 || fb.Length == 0) return false;
            return fa == fb || Contains(fa, fb) || Contains(fb, fa);
        }

        /// <summary>Los nombres comparten una palabra significativa (igual o con cinco letras iniciales comunes).</summary>
        public static bool Overlap(string a, string b)
        {
            List<string> wa = Significant(a), wb = Significant(b);
            foreach (string x in wa)
            {
                string fx = StyleCatalog.Fold(x);
                if (fx.Length < 4) continue;
                foreach (string y in wb)
                {
                    string fy = StyleCatalog.Fold(y);
                    if (fy.Length < 4) continue;
                    if (fx == fy || CommonPrefix(fx, fy) >= 5) return true;
                }
            }

            return false;
        }

        /// <summary>
        /// La entrada del cuadro respalda ese significado para su abreviatura. Una unidad o sigla sin desarrollos aceptados
        /// (KM, H, TRC) rotula cualquier magnitud que se mida en ella.
        /// </summary>
        public static bool Vouches(StyleDefinition legend, string meaning)
        {
            if (legend == null) return false;
            if (legend.Forms.Length == 0) return true;
            if (SameConcept(legend.Name, meaning)) return true;
            foreach (string f in legend.Forms)
                if (SameConcept(f, meaning)) return true;
            return false;
        }

        /// <summary>Falta de un código o null: mayúsculas, Ñ y cifras, de 2 a <paramref name="max"/> caracteres.</summary>
        public static string CodeFault(string code, int max)
        {
            if (string.IsNullOrEmpty(code)) return "código vacío";
            if (code.Length < 2 || (max > 0 && code.Length > max)) return "código de " + code.Length + " caracteres (de 2 a " + max + ")";
            foreach (char c in code)
            {
                bool ok = (c >= 'A' && c <= 'Z') || c == 'Ñ' || (c >= '0' && c <= '9');
                if (!ok) return "código con '" + c + "': solo mayúsculas sin tilde, Ñ y cifras, sin punto";
            }

            return null;
        }

        /// <summary>
        /// El código empieza por la inicial de una palabra significativa del nombre y el resto de sus letras aparecen en orden
        /// a partir de ella (CMB en COMBUSTIBLE, PSP en PRODUCCIÓN SIN PARADAS, PRN en LÍNEA DE PRENSA AUTOMÁTICA; SPA no:
        /// la S es de SIN, que no cuenta). Las cifras del código no cuentan (CJ09 en CAJA DE CARTUCHOS 9MM).
        /// </summary>
        public static bool Mnemonic(string code, string meaning)
        {
            var letters = new System.Text.StringBuilder();
            var starts = new List<int>();
            foreach (string w in StyleCatalog.WordsOf(meaning))
            {
                if (!Stop.Contains(w)) starts.Add(letters.Length);
                letters.Append(StyleCatalog.Fold(w));
            }

            string pool = letters.ToString();
            var chars = new List<char>();
            foreach (char c in StyleCatalog.Fold(code))
                if (!(c >= '0' && c <= '9')) chars.Add(c);
            if (chars.Count == 0) return true;
            foreach (int start in starts)
            {
                if (start >= pool.Length || pool[start] != chars[0]) continue;
                int at = start + 1;
                bool ok = true;
                for (int k = 1; k < chars.Count && ok; k++)
                {
                    int found = pool.IndexOf(chars[k], at);
                    if (found < 0) ok = false;
                    else at = found + 1;
                }

                if (ok) return true;
            }

            return false;
        }

        /// <summary>Partes de una abreviatura de renglón: palabras y tramos terminados en punto («M.RET.» da «M.» y «RET.»).</summary>
        public static List<string> Tokens(string abbr)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(abbr)) return list;
            foreach (string word in abbr.Split(' '))
            {
                if (word.Length == 0) continue;
                if (IsNumber(word))
                {
                    list.Add(word);
                    continue;
                }

                int start = 0;
                for (int i = 0; i < word.Length; i++)
                {
                    if (word[i] != '.') continue;
                    list.Add(word.Substring(start, i - start + 1));
                    start = i + 1;
                }

                if (start < word.Length) list.Add(word.Substring(start));
            }

            return list;
        }

        /// <summary>Número, decimal u ordinal (12.7, 1.º, 24).</summary>
        public static bool IsNumber(string token)
        {
            if (string.IsNullOrEmpty(token)) return false;
            bool digit = false;
            for (int i = 0; i < token.Length; i++)
            {
                char c = token[i];
                if (c >= '0' && c <= '9') digit = true;
                else if (c != '.' && c != ',' && c != 'º' && c != 'ª') return false;
            }

            return digit;
        }

        /// <summary>
        /// Falta de una parte de abreviatura de renglón o null. <paramref name="known"/> dice si la parte es una sigla o unidad
        /// del cuadro o un código de material que nombra lo mismo.
        /// </summary>
        public static string TokenFault(string token, string meaning, Func<string, bool> known)
        {
            if (IsNumber(token) || (known != null && known(token))) return null;
            List<string> words = StyleCatalog.WordsOf(meaning);
            bool dotted = token.EndsWith(".", StringComparison.Ordinal);
            string body = dotted ? token.Substring(0, token.Length - 1) : token;
            if (body.Length == 0) return "punto suelto";
            if (!dotted)
            {
                foreach (string w in words)
                    if (w == body) return null;
                foreach (string w in words)
                {
                    if (StyleCatalog.Fold(w) == StyleCatalog.Fold(body)) return "'" + body + "' sin la tilde de " + w;
                    if (StyleCatalog.Fold(w).StartsWith(StyleCatalog.Fold(body), StringComparison.Ordinal)) return "truncamiento '" + body + "' sin punto (" + body + ". por " + w + ")";
                }

                return "'" + body + "' no es palabra del nombre, sigla del cuadro ni código de material";
            }

            foreach (string w in words)
            {
                if (w.Length > body.Length && w.StartsWith(body, StringComparison.Ordinal)) return null;
                if (Contraction(body, w)) return null;
            }

            foreach (string w in words)
            {
                string fw = StyleCatalog.Fold(w), fb = StyleCatalog.Fold(body);
                if (fw.Length > fb.Length && fw.StartsWith(fb, StringComparison.Ordinal)) return "'" + token + "' no conserva la tilde de " + w;
            }

            return "'" + token + "' no abrevia ninguna palabra del nombre";
        }

        /// <summary>Truncamiento de la palabra (parte inicial exacta, tilde incluida); vacío si no lo es.</summary>
        public static string TruncatedWord(string token, string meaning)
        {
            if (!token.EndsWith(".", StringComparison.Ordinal)) return string.Empty;
            string body = token.Substring(0, token.Length - 1);
            if (body.Length < 2) return string.Empty;
            foreach (string w in StyleCatalog.WordsOf(meaning))
                if (w.Length > body.Length && w.StartsWith(body, StringComparison.Ordinal)) return w;
            return string.Empty;
        }

        private static bool Contraction(string body, string word)
        {
            if (body.Length < 2 || body.Length >= word.Length || body[0] != word[0]) return false;
            if (body[body.Length - 1] != word[word.Length - 1]) return false;
            int at = 0;
            foreach (char c in body)
            {
                int j = word.IndexOf(c, at);
                if (j < 0) return false;
                at = j + 1;
            }

            return true;
        }

        private static bool Contains(string haystack, string needle)
        {
            int i = haystack.IndexOf(needle, StringComparison.Ordinal);
            while (i >= 0)
            {
                bool left = i == 0 || !char.IsLetterOrDigit(haystack[i - 1]);
                int end = i + needle.Length;
                bool right = end == haystack.Length || !char.IsLetterOrDigit(haystack[end]);
                if (left && right) return true;
                i = haystack.IndexOf(needle, i + 1, StringComparison.Ordinal);
            }

            return false;
        }

        private static int CommonPrefix(string a, string b)
        {
            int n = Math.Min(a.Length, b.Length), i = 0;
            while (i < n && a[i] == b[i]) i++;
            return i;
        }
    }
}
