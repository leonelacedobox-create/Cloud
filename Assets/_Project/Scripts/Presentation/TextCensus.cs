using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Presentation
{
    /// <summary>Falta de redacción localizada: dónde apareció, el texto y la regla incumplida.</summary>
    public sealed class StyleFinding
    {
        public StyleFinding(string where, string text, string fault)
        {
            Where = where ?? string.Empty;
            Text = text ?? string.Empty;
            Fault = fault ?? string.Empty;
        }

        public string Where { get; }

        public string Text { get; }

        public string Fault { get; }

        public override string ToString() => Where + ": " + Fault + " · " + (Text.Length > 100 ? Text.Substring(0, 100) + "…" : Text);
    }

    /// <summary>
    /// CENSO DE TEXTOS (0.0.94): reúne todo texto que ve el operador (campos de los catálogos, literales del código, modelos
    /// de la consola recorridos por reflexión y partes del diario), lo pasa por la norma de redacción y reúne tres
    /// resultados: faltas por texto, variantes de tilde de una misma palabra que no son homógrafos declarados (ARCHIVO y
    /// ARCHIVÓ sí; DEBIL y DÉBIL no) y rótulos cortos del código que no figuran en el índice de abreviaturas ni en el cuadro.
    /// </summary>
    public sealed class TextCensus
    {
        /// <summary>Faltas que se guardan como máximo (el recuento sigue).</summary>
        public const int MaxFindings = 400;

        private readonly StyleGuide _guide;
        private readonly HashSet<string> _seen = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _faulted = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<StyleFinding> _findings = new List<StyleFinding>();
        private readonly Dictionary<string, Dictionary<string, string>> _forms = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _shortLabels = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly HashSet<string> _known = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _prose = new HashSet<string>(StringComparer.Ordinal);

        public TextCensus(StyleGuide guide)
        {
            _guide = guide ?? throw new ArgumentNullException(nameof(guide));
            foreach (StyleAbbreviation a in guide.Style.Abbreviations) _known.Add(a.Abbr);
            foreach (StyleDefinition d in guide.Style.Legend) _known.Add(d.Abbr);
        }

        public StyleGuide Guide => _guide;

        /// <summary>Textos distintos revisados (catálogo, modelos y diario).</summary>
        public int Texts { get; private set; }

        /// <summary>Literales del código revisados.</summary>
        public int Literals { get; private set; }

        public int CatalogTexts { get; private set; }

        public int ModelTexts { get; private set; }

        public int LogTexts { get; private set; }

        /// <summary>Faltas encontradas, también las que no caben en la lista.</summary>
        public int FaultCount { get; private set; }

        public IReadOnlyList<StyleFinding> Findings => _findings;

        /// <summary>Palabras distintas vistas (en mayúsculas).</summary>
        public int Words
        {
            get
            {
                int n = 0;
                foreach (Dictionary<string, string> f in _forms.Values) n += f.Count;
                return n;
            }
        }

        // ------------------------------------------------------------------ Entrada

        /// <summary>Un texto completo de la consola, del diario o del catálogo.</summary>
        public void Add(string where, string text, ToneStyle style)
        {
            if (string.IsNullOrEmpty(text)) return;
            // Códigos de transferencia y claves internas: largos y sin espacios, no son texto para el operador.
            if (text.Length > 40 && text.IndexOf(' ') < 0) return;
            if (!_seen.Add((int)style + "|" + text)) return;
            Texts++;
            Tally(text, where);
            if (style == ToneStyle.Prose || text.IndexOf(' ') > 0) Prose(text);
            StyleHit hit = _guide.First(text, style);
            if (hit != null) Fault(where, text, hit.Fault);
        }

        /// <summary>Un literal del código que forma parte de un texto compuesto en ejecución.</summary>
        public void AddLiteral(string where, string literal)
        {
            if (string.IsNullOrEmpty(literal) || !HasUpperRun(literal)) return;
            if (!_seen.Add("L|" + literal)) return;
            Literals++;
            Tally(literal, where);
            if (literal.IndexOf(' ') > 0) Prose(literal);
            string label = literal.Trim();
            if (IsShortLabel(label) && !_known.Contains(label) && !_shortLabels.ContainsKey(label)) _shortLabels[label] = where;
            StyleHit hit = _guide.Fragment(literal);
            if (hit != null) Fault(where, literal, hit.Fault);
        }

        /// <summary>Todos los documentos del catálogo menos la propia norma.</summary>
        public void AddCatalog(ICatalogSource source)
        {
            foreach (string name in CatalogDocuments.All)
            {
                if (name == CatalogDocuments.Style) continue;
                if (source.TryRead(name, out string json)) AddCatalogDocument(name, json);
            }
        }

        /// <summary>Un documento: rótulos y prosa por el nombre del campo; el resto de textos en mayúsculas, como rótulos.</summary>
        public void AddCatalogDocument(string name, string json)
        {
            JsonValue root = JsonReader.Parse(json);
            WalkJson(name, root, null);
        }

        /// <summary>Partes del diario: mensajes compuestos.</summary>
        public void AddLog(MilitaryLog log, long after = -1)
        {
            if (log == null) return;
            for (int i = 0; i < log.Count; i++)
            {
                LogEntry e = log[i];
                if (e.Sequence <= after) continue;
                int before = Texts;
                Add("DIARIO " + e.Origin, e.Message, ToneStyle.Message);
                if (Texts > before) LogTexts++;
            }
        }

        /// <summary>Recorre por reflexión los textos públicos de un modelo: cadenas, listas, pares clave-valor y submodelos.</summary>
        public void AddModel(object model, string where)
        {
            int before = Texts;
            Walk(model, where, 0, new HashSet<object>(Identity.Instance));
            ModelTexts += Texts - before;
        }

        /// <summary>Literales de un archivo de código: cadenas normales, literales e interpoladas, sin comentarios.</summary>
        public void AddSource(string where, string code)
        {
            string file = where;
            int slash = Math.Max(file.LastIndexOf('/'), file.LastIndexOf('\\'));
            if (slash >= 0) file = file.Substring(slash + 1);
            if (_guide.Style.IsExempt(file)) return;
            foreach (KeyValuePair<int, string> lit in Literal(code))
                AddLiteral(where + ":" + lit.Key.ToString(CultureInfo.InvariantCulture), lit.Value);
        }

        // ------------------------------------------------------------------ Resultados

        /// <summary>Grupos de formas que solo difieren en la tilde y no son homógrafos declarados: «DEBIL/DÉBIL (…)».</summary>
        public List<string> Variants()
        {
            var list = new List<string>();
            foreach (KeyValuePair<string, Dictionary<string, string>> g in _forms)
            {
                if (g.Value.Count < 2) continue;
                var forms = new List<string>(g.Value.Keys);
                forms.Sort(string.CompareOrdinal);
                bool declared = true;
                for (int i = 0; i < forms.Count && declared; i++)
                    for (int j = i + 1; j < forms.Count && declared; j++)
                        if (!_guide.Style.ArePair(forms[i], forms[j])) declared = false;
                if (declared) continue;
                var parts = new List<string>();
                foreach (string f in forms) parts.Add(f + " (" + g.Value[f] + ")");
                list.Add(string.Join(" / ", parts));
            }

            list.Sort(string.CompareOrdinal);
            return list;
        }

        /// <summary>Códigos cortos del código (dos a cuatro letras que no son palabra de la prosa) que no están en el índice ni en el cuadro.</summary>
        public List<string> UnlistedLabels()
        {
            var list = new List<string>();
            foreach (KeyValuePair<string, string> s in _shortLabels)
            {
                if (_prose.Contains(s.Key.TrimEnd('.'))) continue;
                list.Add(s.Key + " (" + s.Value + ")");
            }

            list.Sort(string.CompareOrdinal);
            return list;
        }

        /// <summary>Faltas de las abreviaturas del catálogo según su familia (la carga ya las rechaza).</summary>
        public List<string> AbbreviationFaults() => _guide.Style.AbbreviationFaults();

        /// <summary>«TEXTOS 4 210 · LITERALES 6 902 · PALABRAS 5 118 · FALTAS 0 · VARIANTES 0 · RÓTULOS SIN CUADRO 0».</summary>
        public string Summary()
        {
            return "TEXTOS " + N(Texts) + " (CATÁLOGO " + N(CatalogTexts) + ", CONSOLA " + N(ModelTexts) + ", DIARIO " + N(LogTexts) + ") · LITERALES " + N(Literals)
                   + " · PALABRAS " + N(Words) + " · FALTAS " + N(FaultCount) + " · VARIANTES " + N(Variants().Count) + " · RÓTULOS SIN CUADRO " + N(UnlistedLabels().Count);
        }

        // ------------------------------------------------------------------ Interior

        private void Fault(string where, string text, string fault)
        {
            FaultCount++;
            if (!_faulted.Add(fault + "|" + text)) return;
            if (_findings.Count < MaxFindings) _findings.Add(new StyleFinding(where, text, fault));
        }

        private void WalkJson(string doc, JsonValue value, string key)
        {
            switch (value)
            {
                case JsonObject o:
                    string id = o.GetString("id", string.Empty);
                    foreach (string k in o.Keys) WalkJson(id.Length > 0 ? doc + " [" + id + "]" : doc, o[k], k);
                    break;
                case JsonArray a:
                    for (int i = 0; i < a.Count; i++) WalkJson(doc, a[i], key);
                    break;
                case JsonString s:
                    CatalogText(doc + "." + key, key, s.Value);
                    break;
            }
        }

        private void CatalogText(string where, string key, string text)
        {
            if (key == null || string.IsNullOrEmpty(text)) return;
            int before = Texts;
            if (ToneAudit.IsProseField(key)) Add(where, text, ToneStyle.Prose);
            else if (ToneAudit.IsLabelField(key)) Add(where, text, ToneStyle.Label);
            else if (key != "id" && HasUpperRun(text) && StyleGuide.IsUpper(text)) Add(where, text, ToneStyle.Label);
            CatalogTexts += Texts - before;
        }

        private void Walk(object node, string where, int depth, HashSet<object> visited)
        {
            if (node == null || depth > 6 || !visited.Add(node)) return;
            foreach (PropertyInfo p in node.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (p.GetIndexParameters().Length > 0) continue;
                Type pt = p.PropertyType;
                if (pt != typeof(string) && !typeof(IEnumerable).IsAssignableFrom(pt) && !IsModel(pt)) continue;
                object value;
                try
                {
                    value = p.GetValue(node);
                }
                catch (Exception)
                {
                    continue;
                }

                string at = where + "." + p.Name;
                if (value is string s)
                {
                    if (p.Name != "Query" && IsConsoleText(s)) Add(at, s, ToneStyle.Message);
                }
                else if (value is IEnumerable list) Items(list, at, depth, visited);
                else if (value != null) Walk(value, at, depth + 1, visited);
            }
        }

        private void Items(IEnumerable list, string where, int depth, HashSet<object> visited)
        {
            int n = 0;
            foreach (object item in list)
            {
                if (n++ > 80) break;
                switch (item)
                {
                    case null:
                        continue;
                    case string t:
                        if (IsConsoleText(t)) Add(where + "[]", t, ToneStyle.Message);
                        continue;
                    case KeyValuePair<string, string> kv:
                        if (IsConsoleText(kv.Key)) Add(where + "[].Key", kv.Key, ToneStyle.Message);
                        if (IsConsoleText(kv.Value)) Add(where + "[].Value", kv.Value, ToneStyle.Message);
                        continue;
                }

                Type t2 = item.GetType();
                if (t2.IsGenericType && t2.GetGenericTypeDefinition() == typeof(KeyValuePair<,>))
                {
                    object k = t2.GetProperty("Key")?.GetValue(item), v = t2.GetProperty("Value")?.GetValue(item);
                    if (k is string ks && IsConsoleText(ks)) Add(where + "[].Key", ks, ToneStyle.Message);
                    if (v is string vs && IsConsoleText(vs)) Add(where + "[].Value", vs, ToneStyle.Message);
                    else if (v != null && IsModel(v.GetType())) Walk(v, where + "[].Value", depth + 1, visited);
                    continue;
                }

                if (IsModel(t2)) Walk(item, where + "[]", depth + 1, visited);
            }
        }

        /// <summary>
        /// Texto de la consola: lleva alguna mayúscula. Lo que va entero en minúsculas en un modelo son identificadores del
        /// catálogo (line.diesel, tre.ind.stock), ubicaciones del almacenamiento (memoria:save) o lo que teclea el operador;
        /// la consola no los rotula tal cual. La consulta de la paleta (Query) tampoco es texto de la consola.
        /// </summary>
        private static bool IsConsoleText(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            foreach (char c in s)
                if (char.IsUpper(c)) return true;
            return false;
        }

        private static bool IsModel(Type t) => t.IsClass && t != typeof(string) && t.Namespace != null && t.Namespace.StartsWith("Retaguardia.Presentation", StringComparison.Ordinal);

        private void Tally(string text, string where)
        {
            foreach (string w in StyleCatalog.WordsOf(text))
            {
                if (w.Length < 2 || !IsWord(w)) continue;
                string key = StyleCatalog.Fold(w);
                if (!_forms.TryGetValue(key, out Dictionary<string, string> forms)) _forms[key] = forms = new Dictionary<string, string>(StringComparer.Ordinal);
                if (!forms.ContainsKey(w)) forms[w] = where;
            }
        }

        private void Prose(string text)
        {
            foreach (string w in StyleCatalog.WordsOf(text)) _prose.Add(w);
        }

        private static bool IsWord(string w)
        {
            foreach (char c in w)
                if (!char.IsLetter(c)) return false;
            return true;
        }

        private static bool HasUpperRun(string s)
        {
            int run = 0;
            foreach (char c in s)
            {
                if (char.IsLetter(c) && char.IsUpper(c))
                {
                    if (++run >= 2) return true;
                }
                else run = 0;
            }

            return false;
        }

        /// <summary>
        /// Código de una sola pieza: de dos a cuatro letras mayúsculas sin punto (CMB, SIS, RPT). Los truncamientos con punto
        /// (JORN., SECC.) se explican solos y los números romanos (II, IV) no son abreviaturas.
        /// </summary>
        private static bool IsShortLabel(string s)
        {
            if (s.Length < 2 || s.Length > 4) return false;
            bool roman = true;
            foreach (char c in s)
            {
                if (!(char.IsLetter(c) && char.IsUpper(c))) return false;
                if (c != 'I' && c != 'V' && c != 'X') roman = false;
            }

            return !roman;
        }

        private static string N(int n) => n.ToString("#,0", CultureInfo.InvariantCulture).Replace(',', ' ');

        /// <summary>Literales de cadena de un archivo C# con su línea; los huecos de interpolación quedan como «X».</summary>
        public static List<KeyValuePair<int, string>> Literal(string code)
        {
            var list = new List<KeyValuePair<int, string>>();
            if (string.IsNullOrEmpty(code)) return list;
            int line = 1;
            int i = 0;
            while (i < code.Length)
            {
                char c = code[i];
                if (c == '\n')
                {
                    line++;
                    i++;
                    continue;
                }

                if (c == '/' && i + 1 < code.Length && code[i + 1] == '/')
                {
                    while (i < code.Length && code[i] != '\n') i++;
                    continue;
                }

                if (c == '/' && i + 1 < code.Length && code[i + 1] == '*')
                {
                    i += 2;
                    while (i + 1 < code.Length && !(code[i] == '*' && code[i + 1] == '/'))
                    {
                        if (code[i] == '\n') line++;
                        i++;
                    }

                    i += 2;
                    continue;
                }

                if (c == '\'')
                {
                    // Carácter: '\'' o 'x' o '\u00E1'.
                    i++;
                    while (i < code.Length && code[i] != '\'')
                    {
                        if (code[i] == '\\') i++;
                        i++;
                    }

                    i++;
                    continue;
                }

                bool verbatim = false, interpolated = false;
                int j = i;
                while (j < code.Length && (code[j] == '@' || code[j] == '$'))
                {
                    if (code[j] == '@') verbatim = true;
                    else interpolated = true;
                    j++;
                }

                if (j < code.Length && code[j] == '"' && (j == i || verbatim || interpolated))
                {
                    int start = line;
                    var sb = new StringBuilder();
                    i = j + 1;
                    int depth = 0;
                    while (i < code.Length)
                    {
                        char d = code[i];
                        if (d == '\n') line++;
                        if (depth > 0)
                        {
                            if (d == '{') depth++;
                            else if (d == '}' && --depth == 0) sb.Append('X');
                            else if (d == '"')
                            {
                                // Cadena dentro de un hueco: se salta.
                                i++;
                                while (i < code.Length && code[i] != '"')
                                {
                                    if (code[i] == '\\') i++;
                                    i++;
                                }
                            }

                            i++;
                            continue;
                        }

                        if (interpolated && d == '{')
                        {
                            if (i + 1 < code.Length && code[i + 1] == '{')
                            {
                                sb.Append('{');
                                i += 2;
                                continue;
                            }

                            depth = 1;
                            i++;
                            continue;
                        }

                        if (interpolated && d == '}' && i + 1 < code.Length && code[i + 1] == '}')
                        {
                            sb.Append('}');
                            i += 2;
                            continue;
                        }

                        if (verbatim)
                        {
                            if (d == '"')
                            {
                                if (i + 1 < code.Length && code[i + 1] == '"')
                                {
                                    sb.Append('"');
                                    i += 2;
                                    continue;
                                }

                                i++;
                                break;
                            }

                            sb.Append(d);
                            i++;
                            continue;
                        }

                        if (d == '\\' && i + 1 < code.Length)
                        {
                            char e = code[i + 1];
                            if (e == 'u' && i + 5 < code.Length && int.TryParse(code.Substring(i + 2, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int u))
                            {
                                sb.Append((char)u);
                                i += 6;
                                continue;
                            }

                            sb.Append(e == 'n' ? '\n' : e == 't' ? '\t' : e);
                            i += 2;
                            continue;
                        }

                        if (d == '"')
                        {
                            i++;
                            break;
                        }

                        sb.Append(d);
                        i++;
                    }

                    list.Add(new KeyValuePair<int, string>(start, sb.ToString()));
                    continue;
                }

                i = j == i ? i + 1 : j;
            }

            return list;
        }

        private sealed class Identity : IEqualityComparer<object>
        {
            public static readonly Identity Instance = new Identity();

            public new bool Equals(object x, object y) => ReferenceEquals(x, y);

            public int GetHashCode(object obj) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
        }
    }
}
