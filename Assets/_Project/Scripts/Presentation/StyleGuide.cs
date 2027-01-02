using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Presentation
{
    /// <summary>Una regla de style.json incumplida: la regla, el tramo del texto que la incumple y la forma correcta.</summary>
    public sealed class StyleHit
    {
        public StyleHit(StyleDefinition rule, string match, string fault)
        {
            Rule = rule;
            Match = match ?? string.Empty;
            Fault = fault ?? string.Empty;
        }

        /// <summary>Regla de style.json; null si la falta es de la auditoría de tono.</summary>
        public StyleDefinition Rule { get; }

        public string Match { get; }

        /// <summary>«VOCABULARIO: STOCK → EXISTENCIAS», «CIFRAS Y UNIDADES: 52,800 → 1 000» o la falta de tono.</summary>
        public string Fault { get; }

        public override string ToString() => Fault;
    }

    /// <summary>
    /// NORMA DE REDACCIÓN (0.0.94): la auditoría de tono de 0.0.85 más las reglas de style.json (vocabulario, tildes, cifras,
    /// unidades y abreviaturas). Un texto completo pasa todas las reglas; un fragmento literal del código (parte de un texto
    /// que se compone en ejecución) pasa las de palabra y las expresiones de alcance general, y las de rótulo si va en
    /// mayúsculas. Es la misma comprobación para los catálogos, la consola, el diario y el código.
    /// </summary>
    public sealed class StyleGuide
    {
        private readonly Regex _banned;
        private readonly Dictionary<string, StyleDefinition> _byForm = new Dictionary<string, StyleDefinition>(StringComparer.Ordinal);
        private readonly List<KeyValuePair<StyleDefinition, Regex>> _patterns = new List<KeyValuePair<StyleDefinition, Regex>>();

        public StyleGuide(StyleCatalog style)
        {
            Style = style ?? StyleCatalog.Empty;
            var forms = new List<string>();
            foreach (StyleDefinition d in Style.Words)
            {
                foreach (string f in d.Forms)
                {
                    if (_byForm.ContainsKey(f)) continue;
                    _byForm[f] = d;
                    forms.Add(Regex.Escape(f));
                }
            }

            // Las formas largas primero: «STOCKS» antes que «STOCK».
            forms.Sort((a, b) => b.Length != a.Length ? b.Length.CompareTo(a.Length) : string.CompareOrdinal(a, b));
            _banned = forms.Count == 0
                ? null
                : new Regex(@"(?<![\p{L}\p{N}])(" + string.Join("|", forms) + @")(?![\p{L}\p{N}])", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
            foreach (StyleDefinition d in Style.Patterns)
            {
                RegexOptions o = RegexOptions.CultureInvariant;
                if (!d.CaseSensitive) o |= RegexOptions.IgnoreCase;
                _patterns.Add(new KeyValuePair<StyleDefinition, Regex>(d, new Regex(d.Pattern, o)));
            }
        }

        public StyleCatalog Style { get; }

        /// <summary>Primera falta de un texto completo o null si es conforme.</summary>
        public string Check(string text, ToneStyle style) => First(text, style)?.Fault;

        /// <summary>Primera falta de un texto completo o null.</summary>
        public StyleHit First(string text, ToneStyle style)
        {
            string tone = ToneAudit.Fault(text, style);
            if (tone != null) return new StyleHit(null, text, "TONO: " + tone);
            if (Style.IsExempt(text)) return null;
            return Rules(text, style != ToneStyle.Prose && IsUpper(text), false);
        }

        /// <summary>Primera falta de un fragmento literal del código o null.</summary>
        public StyleHit Fragment(string literal)
        {
            if (string.IsNullOrEmpty(literal) || Style.IsExempt(literal)) return null;
            if (literal.IndexOf('!') >= 0 || literal.IndexOf('¡') >= 0) return new StyleHit(null, literal, "TONO: EXCLAMACIÓN");
            for (int i = 0; i < literal.Length; i++)
                if (ToneAudit.Decorative(literal[i])) return new StyleHit(null, literal, "TONO: EMOTICONO O SÍMBOLO DECORATIVO");
            if (ToneAudit.Fault(literal.Trim().Length == 0 ? "X" : "X " + literal.Trim(), ToneStyle.Message) == "REGISTRO COLOQUIAL")
                return new StyleHit(null, literal, "TONO: REGISTRO COLOQUIAL");
            return Rules(literal, IsUpper(literal), true);
        }

        /// <summary>Todas las faltas de un texto (una por regla).</summary>
        public List<StyleHit> All(string text, ToneStyle style)
        {
            var list = new List<StyleHit>();
            string tone = ToneAudit.Fault(text, style);
            if (tone != null) list.Add(new StyleHit(null, text, "TONO: " + tone));
            if (string.IsNullOrEmpty(text) || Style.IsExempt(text)) return list;
            Collect(text, style != ToneStyle.Prose && IsUpper(text), false, list);
            return list;
        }

        private StyleHit Rules(string text, bool upper, bool fragment)
        {
            var list = new List<StyleHit>(1);
            Collect(text, upper, fragment, list, true);
            return list.Count > 0 ? list[0] : null;
        }

        private void Collect(string text, bool upper, bool fragment, List<StyleHit> into, bool first = false)
        {
            if (_banned != null)
            {
                Match m = _banned.Match(text);
                if (m.Success)
                {
                    StyleDefinition d = _byForm.TryGetValue(m.Value.ToUpperInvariant(), out StyleDefinition w) ? w : null;
                    if (d != null)
                    {
                        into.Add(new StyleHit(d, m.Value, SectionName(d) + ": " + m.Value + " → " + d.Use));
                        if (first) return;
                    }
                }
            }

            foreach (KeyValuePair<StyleDefinition, Regex> p in _patterns)
            {
                StyleDefinition d = p.Key;
                if (d.Scope == StyleScope.Text && fragment) continue;
                if (d.Scope == StyleScope.Upper && !upper) continue;
                Match m = p.Value.Match(text);
                if (!m.Success) continue;
                into.Add(new StyleHit(d, m.Value, SectionName(d) + ": " + d.Name + " («" + m.Value.Trim() + "» → " + d.Use + ")"));
                if (first) return;
            }
        }

        private string SectionName(StyleDefinition d) => Style.SectionById(d.Section)?.Name ?? d.Section;

        /// <summary>Sin minúsculas fuera de las unidades del sistema internacional.</summary>
        public static bool IsUpper(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            int letters = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (!char.IsLetter(c)) continue;
                letters++;
                if (!char.IsLower(c)) continue;
                // kg, km, kW, h, min, s, l: unidades en minúscula dentro de un rótulo.
                int j = i;
                while (j < text.Length && char.IsLetter(text[j])) j++;
                bool start = i == 0 || !char.IsLetter(text[i - 1]);
                string word = start ? text.Substring(i, j - i) : string.Empty;
                if (!start || !IsUnit(word)) return false;
                i = j - 1;
            }

            return letters > 0;
        }

        private static bool IsUnit(string w)
        {
            switch (w)
            {
                case "kg":
                case "km":
                case "kW":
                case "kWh":
                case "mm":
                case "cm":
                case "m":
                case "h":
                case "min":
                case "s":
                case "l":
                    return true;
                default:
                    return false;
            }
        }
    }
}
