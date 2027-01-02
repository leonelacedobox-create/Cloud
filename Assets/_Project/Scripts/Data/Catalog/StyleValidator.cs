using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Coherencia de style.json y de las abreviaturas del catálogo (0.0.94). De la norma: secciones usadas, palabras vetadas
    /// en mayúsculas y sin repetir, expresiones que compilan, homógrafos que solo difieren en la tilde, familias que citan
    /// campos de documentos del catálogo y entradas del cuadro sin repetir. De las abreviaturas de cada familia: la forma
    /// de su clase (código o abreviatura de renglón), la longitud, la formación mnemónica, una sola abreviatura por
    /// significado dentro de la familia, ninguna abreviatura con dos significados entre familias salvo que el cuadro los
    /// respalde, y un solo truncamiento por palabra en todas las abreviaturas de renglón.
    /// </summary>
    internal static class StyleValidator
    {
        public const int MaxName = 48;

        public const int MaxDescription = 320;

        public static void Validate(CatalogReader r, List<StyleDefinition> list, List<StyleAbbreviation> abbreviations)
        {
            if (list.Count == 0) return;
            var sections = new HashSet<string>(StringComparer.Ordinal);
            foreach (StyleDefinition d in list)
                if (d.Kind == StyleKind.Section) sections.Add(d.Id);
            if (sections.Count == 0) r.Error("style.json: sin secciones.");
            var used = new HashSet<string>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.Ordinal);
            var banned = new Dictionary<string, string>(StringComparer.Ordinal);
            var paired = new HashSet<string>(StringComparer.Ordinal);
            var sources = new Dictionary<string, string>(StringComparer.Ordinal);
            var legend = new HashSet<string>(StringComparer.Ordinal);
            var documents = new HashSet<string>(CatalogDocuments.All, StringComparer.Ordinal);
            foreach (StyleDefinition d in list)
            {
                string at = "style.json [" + d.Id + "]: ";
                if (d.Name.Length == 0 || d.Name.Length > MaxName) r.Error(at + "nombre vacío o de más de " + MaxName + " caracteres.");
                if (d.Description.Length > MaxDescription) r.Error(at + "descripción de más de " + MaxDescription + " caracteres.");
                if (d.Kind == StyleKind.Section)
                {
                    if (!names.Add("S|" + d.Name)) r.Error(at + "nombre de sección repetido.");
                    continue;
                }

                if (!sections.Contains(d.Section)) r.Error(at + "sección '" + d.Section + "' inexistente.");
                else used.Add(d.Section);
                switch (d.Kind)
                {
                    case StyleKind.Word:
                        if (d.Forms.Length == 0) r.Error(at + "sin formas vetadas.");
                        foreach (string f in d.Forms)
                        {
                            if (f.Length == 0 || f != f.ToUpperInvariant()) r.Error(at + "forma vetada '" + f + "' vacía o en minúsculas.");
                            if (banned.TryGetValue(f, out string first)) r.Error(at + "la forma '" + f + "' ya la veta " + first + ".");
                            else banned[f] = d.Id;
                        }

                        if (d.Use.Length == 0) r.Error(at + "sin la forma que se usa en su lugar.");
                        break;
                    case StyleKind.Pattern:
                        if (d.Pattern.Length == 0) r.Error(at + "sin expresión.");
                        else
                        {
                            try
                            {
                                new Regex(d.Pattern, RegexOptions.CultureInvariant);
                            }
                            catch (ArgumentException ex)
                            {
                                r.Error(at + "expresión inválida: " + ex.Message);
                            }
                        }

                        if (d.Use.Length == 0) r.Error(at + "sin la forma correcta de ejemplo.");
                        break;
                    case StyleKind.Pair:
                        if (d.Forms.Length < 2) r.Error(at + "un homógrafo necesita dos formas como mínimo.");
                        var seen = new HashSet<string>(StringComparer.Ordinal);
                        foreach (string f in d.Forms)
                        {
                            if (!seen.Add(f)) r.Error(at + "forma repetida '" + f + "'.");
                            if (!paired.Add(f)) r.Error(at + "la forma '" + f + "' ya está en otro homógrafo.");
                            if (StyleCatalog.Fold(f) != StyleCatalog.Fold(d.Forms[0])) r.Error(at + "'" + f + "' no difiere de '" + d.Forms[0] + "' solo en la tilde.");
                        }

                        break;
                    case StyleKind.Family:
                        if (d.Sources.Length == 0) r.Error(at + "familia sin campos.");
                        if (d.Kinds.Length > 0 && d.Kinds.Length != d.Sources.Length) r.Error(at + "un rótulo de ficha por campo: " + d.Kinds.Length + " para " + d.Sources.Length + " campos.");
                        if (d.MaxLength < 2 || d.MaxLength > 12) r.Error(at + "longitud máxima fuera de 2 a 12.");
                        foreach (string s in d.Sources)
                        {
                            int dot = s.IndexOf('.');
                            if (dot <= 0 || dot == s.Length - 1 || !documents.Contains(s.Substring(0, dot))) r.Error(at + "campo '" + s + "' no es documento.campo del catálogo.");
                            if (sources.TryGetValue(s, out string owner)) r.Error(at + "el campo " + s + " ya pertenece a " + owner + ".");
                            else sources[s] = d.Id;
                        }

                        break;
                    case StyleKind.Legend:
                        if (d.Abbr.Length == 0) r.Error(at + "entrada del cuadro sin abreviatura.");
                        else if (!legend.Add(d.Abbr)) r.Error(at + "la abreviatura '" + d.Abbr + "' ya está en el cuadro.");
                        break;
                    case StyleKind.Exempt:
                        if (d.Forms.Length == 0) r.Error(at + "sin literales exentos.");
                        break;
                }
            }

            foreach (string s in sections)
                if (!used.Contains(s)) r.Error("style.json [" + s + "]: sección sin reglas.");
            foreach (string f in paired)
                if (banned.ContainsKey(f)) r.Error("style.json: la forma '" + f + "' está vetada y es a la vez homógrafo admitido.");
            if (abbreviations != null)
            {
                var byAbbr = new Dictionary<string, StyleDefinition>(StringComparer.Ordinal);
                foreach (StyleDefinition d in list)
                    if (d.Kind == StyleKind.Legend && !byAbbr.ContainsKey(d.Abbr)) byAbbr[d.Abbr] = d;
                foreach (string f in Faults(abbreviations, a => byAbbr.TryGetValue(a, out StyleDefinition d) ? d : null)) r.Error(f);
            }
        }

        /// <summary>Reglas de las abreviaturas del catálogo (también las aplica el censo de textos).</summary>
        public static List<string> Faults(IReadOnlyList<StyleAbbreviation> abbreviations, Func<string, StyleDefinition> legendOf)
        {
            var faults = new List<string>();
            var codes = new Dictionary<string, List<StyleAbbreviation>>(StringComparer.Ordinal);
            foreach (StyleAbbreviation a in abbreviations)
            {
                if (a.Family.Class != AbbreviationClass.Code) continue;
                string n = AbbreviationRules.Normal(a.Abbr);
                if (!codes.TryGetValue(n, out List<StyleAbbreviation> l)) codes[n] = l = new List<StyleAbbreviation>();
                l.Add(a);
            }

            Func<StyleAbbreviation, string, bool> known = (a, token) =>
            {
                StyleDefinition legend = legendOf?.Invoke(token);
                if (legend != null && (legend.Forms.Length == 0 || AbbreviationRules.Vouches(legend, a.Meaning))) return true;
                if (codes.TryGetValue(token, out List<StyleAbbreviation> same))
                    foreach (StyleAbbreviation c in same)
                        if (c.Abbr == token && (AbbreviationRules.Overlap(c.Meaning, a.Meaning) || AbbreviationRules.SameConcept(c.Meaning, a.Meaning))) return true;
                return false;
            };

            var truncations = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            foreach (StyleAbbreviation a in abbreviations)
            {
                string at = a.Source.Substring(0, a.Source.IndexOf('.')) + ".json [" + a.EntryId + "]: ";
                if (a.Family.Class == AbbreviationClass.Code)
                {
                    string fault = AbbreviationRules.CodeFault(a.Abbr, a.Family.MaxLength);
                    if (fault != null) faults.Add(at + fault + " ('" + a.Abbr + "', " + a.Family.Name + ").");
                    else if (a.Family.Mnemonic && !AbbreviationRules.Mnemonic(a.Abbr, a.Meaning)
                             && !(a.Legend != null && AbbreviationRules.Vouches(a.Legend, a.Meaning) && AbbreviationRules.Mnemonic(a.Abbr, a.Legend.Name)))
                        faults.Add(at + "el código '" + a.Abbr + "' no sale de las letras de " + a.Meaning + " (" + a.Family.Name + ").");
                    continue;
                }

                if (a.Abbr.Length > a.Family.MaxLength) faults.Add(at + "abreviatura '" + a.Abbr + "' de más de " + a.Family.MaxLength + " caracteres (" + a.Family.Name + ").");
                foreach (string token in AbbreviationRules.Tokens(a.Abbr))
                {
                    string fault = AbbreviationRules.TokenFault(token, a.Meaning, t => known(a, t));
                    if (fault != null)
                    {
                        faults.Add(at + "abreviatura '" + a.Abbr + "' de " + a.Meaning + ": " + fault + ".");
                        continue;
                    }

                    string word = AbbreviationRules.TruncatedWord(token, a.Meaning);
                    if (word.Length == 0) continue;
                    if (!truncations.TryGetValue(word, out Dictionary<string, string> forms)) truncations[word] = forms = new Dictionary<string, string>(StringComparer.Ordinal);
                    if (!forms.ContainsKey(token)) forms[token] = a.Source + " " + a.EntryId;
                }
            }

            foreach (KeyValuePair<string, Dictionary<string, string>> t in truncations)
            {
                if (t.Value.Count < 2) continue;
                var parts = new List<string>();
                foreach (KeyValuePair<string, string> f in t.Value) parts.Add(f.Key + " (" + f.Value + ")");
                faults.Add("style.json: " + t.Key + " se abrevia de " + t.Value.Count + " maneras: " + string.Join(", ", parts) + ".");
            }

            // Un significado por abreviatura en la familia; entre familias, el mismo concepto o el respaldo del cuadro.
            var byNormal = new Dictionary<string, List<StyleAbbreviation>>(StringComparer.Ordinal);
            foreach (StyleAbbreviation a in abbreviations)
            {
                string n = AbbreviationRules.Normal(a.Abbr);
                if (!byNormal.TryGetValue(n, out List<StyleAbbreviation> l)) byNormal[n] = l = new List<StyleAbbreviation>();
                l.Add(a);
            }

            foreach (KeyValuePair<string, List<StyleAbbreviation>> g in byNormal)
            {
                List<StyleAbbreviation> l = g.Value;
                for (int i = 0; i < l.Count; i++)
                {
                    for (int j = i + 1; j < l.Count; j++)
                    {
                        StyleAbbreviation a = l[i], b = l[j];
                        StyleDefinition legend = a.Legend ?? b.Legend;
                        bool vouched = legend != null && AbbreviationRules.Vouches(legend, a.Meaning) && AbbreviationRules.Vouches(legend, b.Meaning);
                        if (vouched || AbbreviationRules.SameConcept(a.Meaning, b.Meaning)) continue;
                        bool sameFamily = a.Family == b.Family;
                        if (!sameFamily && AbbreviationRules.Overlap(a.Meaning, b.Meaning)) continue;
                        faults.Add("style.json: '" + a.Abbr + "' nombra " + a.Meaning + " (" + a.Source + " " + a.EntryId + ") y '" + b.Abbr + "' " + b.Meaning + " ("
                                   + b.Source + " " + b.EntryId + ")" + (sameFamily ? " en la misma familia." : "; el cuadro no lo respalda."));
                    }
                }
            }

            return faults;
        }
    }
}
