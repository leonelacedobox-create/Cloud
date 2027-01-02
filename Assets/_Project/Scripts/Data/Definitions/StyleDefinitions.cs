using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de entrada de style.json, la norma de redacción (0.0.94).</summary>
    public enum StyleKind
    {
        /// <summary>Sección de la norma (TONO, ORTOGRAFÍA, VOCABULARIO, CIFRAS Y UNIDADES, ABREVIATURAS Y CÓDIGOS).</summary>
        Section = 0,

        /// <summary>Palabras vetadas (anglicismos, formas sin tilde) con la forma que se usa en su lugar.</summary>
        Word = 1,

        /// <summary>Expresión regular sobre el texto compuesto (cifras, unidades, calibres, abreviaturas sin punto).</summary>
        Pattern = 2,

        /// <summary>Homógrafos que solo se distinguen por la tilde y conviven con razón (ESTA y ESTÁ, CAMBIO y CAMBIÓ).</summary>
        Pair = 3,

        /// <summary>Familia de abreviaturas o códigos del catálogo que comparten convención y espacio en la consola.</summary>
        Family = 4,

        /// <summary>Entrada del cuadro de abreviaturas: siglas, unidades y códigos compartidos con su desarrollo.</summary>
        Legend = 5,

        /// <summary>Literal interno que no es texto para el operador (identificadores de formato, claves).</summary>
        Exempt = 6,
    }

    /// <summary>A qué textos se aplica una regla.</summary>
    public enum StyleScope
    {
        /// <summary>A todo: rótulos, prosa, partes y fragmentos literales del código.</summary>
        All = 0,

        /// <summary>Solo a textos completos (rótulos, prosa y partes ya compuestos), no a fragmentos sueltos.</summary>
        Text = 1,

        /// <summary>Solo a rótulos y partes en mayúsculas (no a la prosa de las descripciones).</summary>
        Upper = 2,
    }

    /// <summary>Convención de una familia de abreviaturas.</summary>
    public enum AbbreviationClass
    {
        /// <summary>Código: letras mayúsculas y cifras, sin punto ni tilde (CHT, CJ09, HC, FRE).</summary>
        Code = 0,

        /// <summary>
        /// Abreviatura de renglón (RAE): palabra entera del nombre, número o unidad, sigla del cuadro, código de material o
        /// truncamiento con punto que conserva la tilde (FAB., INTEG., MÁQ., CAÍD.).
        /// </summary>
        Abbreviation = 1,
    }

    /// <summary>Entrada de style.json.</summary>
    public sealed class StyleDefinition : IDefinition
    {
        public string Id { get; set; } = string.Empty;

        public StyleKind Kind { get; set; }

        public string Name { get; set; } = string.Empty;

        public int Order { get; set; }

        public string Description { get; set; } = string.Empty;

        public int Index { get; internal set; }

        /// <summary>Sección de la regla.</summary>
        public string Section { get; set; } = string.Empty;

        /// <summary>Palabras vetadas (Word), homógrafos (Pair), literales exentos (Exempt) o desarrollos aceptados (Legend).</summary>
        public string[] Forms { get; set; } = new string[0];

        /// <summary>Forma correcta o ejemplo (Word, Pattern).</summary>
        public string Use { get; set; } = string.Empty;

        /// <summary>Expresión regular (Pattern).</summary>
        public string Pattern { get; set; } = string.Empty;

        /// <summary>Distingue mayúsculas (Pattern).</summary>
        public bool CaseSensitive { get; set; }

        public StyleScope Scope { get; set; }

        /// <summary>Convención de la familia (Family).</summary>
        public AbbreviationClass Class { get; set; }

        /// <summary>Campos de catálogo de la familia: «documento.campo» (items.abbr, sectors.callsign).</summary>
        public string[] Sources { get; set; } = new string[0];

        /// <summary>
        /// Qué nombra cada campo de <see cref="Sources"/>, en el mismo orden (Family, opcional): la definición de la ficha de
        /// ayuda de sus códigos («Orden ejecutiva.»). Sin ella, la ficha lleva la descripción de la familia.
        /// </summary>
        public string[] Kinds { get; set; } = new string[0];

        /// <summary>Longitud máxima de la abreviatura (Family).</summary>
        public int MaxLength { get; set; }

        /// <summary>Los códigos de la familia se forman con letras de su nombre en orden (CMB, COMBUSTIBLE).</summary>
        public bool Mnemonic { get; set; }

        /// <summary>La familia entra en la sección ABREVIATURAS Y CÓDIGOS de la ayuda.</summary>
        public bool Glossary { get; set; }

        /// <summary>Abreviatura de la entrada del cuadro (Legend).</summary>
        public string Abbr { get; set; } = string.Empty;
    }

    /// <summary>Una abreviatura del catálogo con su significado, su familia y su procedencia.</summary>
    public sealed class StyleAbbreviation
    {
        public string Abbr { get; internal set; } = string.Empty;

        /// <summary>Nombre de la entrada del catálogo que abrevia.</summary>
        public string Meaning { get; internal set; } = string.Empty;

        public StyleDefinition Family { get; internal set; }

        /// <summary>«documento.campo».</summary>
        public string Source { get; internal set; } = string.Empty;

        /// <summary>Clave de la entrada del catálogo.</summary>
        public string EntryId { get; internal set; } = string.Empty;

        /// <summary>Entrada del cuadro que la respalda, si la hay.</summary>
        public StyleDefinition Legend { get; internal set; }

        /// <summary>Qué nombra su campo («Orden ejecutiva.»); la descripción de la familia si la familia no lo dice.</summary>
        public string Kind { get; internal set; } = string.Empty;

        public override string ToString() => Abbr + " = " + Meaning + " (" + Source + ")";
    }

    /// <summary>
    /// Lectura de style.json (0.0.94): la norma de redacción de la consola, del diario y de los catálogos, y el índice de
    /// abreviaturas y códigos del catálogo por familia, leído de los documentos que cita cada familia.
    /// </summary>
    public sealed class StyleCatalog
    {
        private readonly List<StyleDefinition> _sections = new List<StyleDefinition>();
        private readonly List<StyleDefinition> _words = new List<StyleDefinition>();
        private readonly List<StyleDefinition> _patterns = new List<StyleDefinition>();
        private readonly List<StyleDefinition> _pairs = new List<StyleDefinition>();
        private readonly List<StyleDefinition> _families = new List<StyleDefinition>();
        private readonly List<StyleDefinition> _legend = new List<StyleDefinition>();
        private readonly HashSet<string> _exempt = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, StyleDefinition> _legendByAbbr = new Dictionary<string, StyleDefinition>(StringComparer.Ordinal);
        private readonly Dictionary<string, StyleDefinition> _sectionById = new Dictionary<string, StyleDefinition>(StringComparer.Ordinal);
        private readonly Dictionary<string, StyleDefinition> _familyBySource = new Dictionary<string, StyleDefinition>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _pairOf = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly List<StyleAbbreviation> _abbreviations = new List<StyleAbbreviation>();

        public static readonly StyleCatalog Empty = new StyleCatalog(new StyleDefinition[0], null);

        public StyleCatalog(IReadOnlyList<StyleDefinition> all, IReadOnlyList<StyleAbbreviation> abbreviations)
        {
            All = all ?? new StyleDefinition[0];
            for (int i = 0; i < All.Count; i++)
            {
                StyleDefinition d = All[i];
                d.Index = i;
                switch (d.Kind)
                {
                    case StyleKind.Section:
                        _sections.Add(d);
                        _sectionById[d.Id] = d;
                        break;
                    case StyleKind.Word:
                        _words.Add(d);
                        break;
                    case StyleKind.Pattern:
                        _patterns.Add(d);
                        break;
                    case StyleKind.Pair:
                        _pairs.Add(d);
                        string key = Fold(d.Forms.Length > 0 ? d.Forms[0] : string.Empty);
                        foreach (string f in d.Forms) _pairOf[f] = key;
                        break;
                    case StyleKind.Family:
                        _families.Add(d);
                        foreach (string s in d.Sources)
                            if (!_familyBySource.ContainsKey(s)) _familyBySource[s] = d;
                        break;
                    case StyleKind.Legend:
                        _legend.Add(d);
                        if (!_legendByAbbr.ContainsKey(d.Abbr)) _legendByAbbr[d.Abbr] = d;
                        break;
                    case StyleKind.Exempt:
                        foreach (string f in d.Forms) _exempt.Add(f);
                        break;
                }
            }

            if (abbreviations != null) _abbreviations.AddRange(abbreviations);
        }

        public IReadOnlyList<StyleDefinition> All { get; }

        public IReadOnlyList<StyleDefinition> Sections => _sections;

        public IReadOnlyList<StyleDefinition> Words => _words;

        public IReadOnlyList<StyleDefinition> Patterns => _patterns;

        public IReadOnlyList<StyleDefinition> Pairs => _pairs;

        public IReadOnlyList<StyleDefinition> Families => _families;

        public IReadOnlyList<StyleDefinition> Legend => _legend;

        /// <summary>Abreviaturas y códigos del catálogo, por familia y en el orden de sus documentos.</summary>
        public IReadOnlyList<StyleAbbreviation> Abbreviations => _abbreviations;

        public bool IsEmpty => All.Count == 0;

        public StyleDefinition SectionById(string id) => id != null && _sectionById.TryGetValue(id, out StyleDefinition d) ? d : null;

        public StyleDefinition FamilyOf(string source) => source != null && _familyBySource.TryGetValue(source, out StyleDefinition d) ? d : null;

        public StyleDefinition LegendOf(string abbr) => abbr != null && _legendByAbbr.TryGetValue(abbr, out StyleDefinition d) ? d : null;

        /// <summary>Faltas de las abreviaturas del catálogo según su familia (las mismas que rechaza la carga).</summary>
        public List<string> AbbreviationFaults() => StyleValidator.Faults(_abbreviations, LegendOf);

        /// <summary>El literal es interno (no es texto para el operador).</summary>
        public bool IsExempt(string literal) => literal != null && _exempt.Contains(literal);

        /// <summary>Las dos formas son homógrafos declarados (solo difieren en la tilde y conviven con razón).</summary>
        public bool ArePair(string a, string b) =>
            a != null && b != null && _pairOf.TryGetValue(a, out string ka) && _pairOf.TryGetValue(b, out string kb) && ka == kb;

        /// <summary>Forma sin tildes ni diéresis, conservando la Ñ; en mayúsculas.</summary>
        public static string Fold(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var sb = new StringBuilder(text.Length);
            foreach (char c in text.ToUpperInvariant())
            {
                switch (c)
                {
                    case 'Á': sb.Append('A'); break;
                    case 'É': sb.Append('E'); break;
                    case 'Í': sb.Append('I'); break;
                    case 'Ó': sb.Append('O'); break;
                    case 'Ú': case 'Ü': sb.Append('U'); break;
                    default: sb.Append(c); break;
                }
            }

            return sb.ToString();
        }

        /// <summary>El texto lleva alguna vocal con tilde o diéresis.</summary>
        public static bool HasAccent(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (char c in text)
            {
                switch (char.ToUpperInvariant(c))
                {
                    case 'Á': case 'É': case 'Í': case 'Ó': case 'Ú': case 'Ü': return true;
                }
            }

            return false;
        }

        /// <summary>Palabras de un texto: letras (con tildes y Ñ) y cifras, en mayúsculas.</summary>
        public static List<string> WordsOf(string text)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(text)) return list;
            int start = -1;
            for (int i = 0; i <= text.Length; i++)
            {
                bool part = i < text.Length && char.IsLetterOrDigit(text[i]);
                if (part && start < 0) start = i;
                else if (!part && start >= 0)
                {
                    list.Add(text.Substring(start, i - start).ToUpper(CultureInfo.InvariantCulture));
                    start = -1;
                }
            }

            return list;
        }
    }
}
