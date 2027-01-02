using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Catalog
{
    /// <summary>Coherencia de glossary.json (0.0.75): secciones por pestaña, términos, remisiones y fuentes del catálogo.</summary>
    internal static class GlossaryValidator
    {
        public const string TabKeyPrefix = "set.key.tab.";

        public const int MaxHeadword = 40;

        public const int MaxText = 700;

        public static void Validate(CatalogReader r, List<GlossaryDefinition> list, IReadOnlyList<SettingDefinition> settings,
            IReadOnlyList<TrendDefinition> trends, ItemCatalog items, IReadOnlyList<SectorDefinition> sectors)
        {
            if (list.Count == 0) return;
            var byId = new Dictionary<string, GlossaryDefinition>(StringComparer.Ordinal);
            foreach (GlossaryDefinition d in list) byId[d.Id] = d;

            var tabs = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; settings != null && i < settings.Count; i++)
            {
                SettingDefinition s = settings[i];
                if (s.Kind == SettingKind.Key && s.Id.StartsWith(TabKeyPrefix, StringComparison.Ordinal)) tabs.Add(s.Id.Substring(TabKeyPrefix.Length));
            }

            var tabOwner = new Dictionary<string, string>(StringComparer.Ordinal);
            var used = new HashSet<string>(StringComparer.Ordinal);
            var forms = new Dictionary<string, string>(StringComparer.Ordinal);
            var tables = new Dictionary<GlossaryTable, string>();
            int sections = 0;
            foreach (GlossaryDefinition d in list)
            {
                string at = "glossary.json: " + d.Id + ": ";
                switch (d.Kind)
                {
                    case GlossaryKind.Section:
                        sections++;
                        if (d.Description.Length == 0) r.Error(at + "falta la descripción.");
                        if (d.General && d.Tabs.Length > 0) r.Error(at + "una sección general no es ayuda de ninguna pestaña.");
                        else if (!d.General && d.Tabs.Length == 0) r.Error(at + "la sección no es ayuda de ninguna pestaña.");
                        foreach (string tab in d.Tabs)
                        {
                            if (!tabs.Contains(tab)) r.Error(at + "pestaña desconocida '" + tab + "' (sin atajo " + TabKeyPrefix + tab + ").");
                            else if (tabOwner.TryGetValue(tab, out string other)) r.Error(at + "la pestaña '" + tab + "' ya es de la sección " + other + ".");
                            else tabOwner[tab] = d.Id;
                        }

                        break;
                    case GlossaryKind.Term:
                        CheckSection(r, at, d, byId, used);
                        if (d.Description.Length == 0) r.Error(at + "falta la definición.");
                        else if (d.Description.Length > MaxText) r.Error(at + "la definición pasa de " + MaxText + " caracteres.");
                        if (d.Name.Length > MaxHeadword) r.Error(at + "la voz pasa de " + MaxHeadword + " caracteres.");
                        CheckForm(r, at, d.Id, d.Name, forms, true);
                        if (d.Title.Length > 0) CheckForm(r, at, d.Id, d.Title, forms, true);
                        foreach (string a in d.Aliases) CheckForm(r, at, d.Id, a, forms, true);
                        var see = new HashSet<string>(StringComparer.Ordinal);
                        foreach (string s in d.SeeAlso)
                        {
                            if (s == d.Id) r.Error(at + "remisión a sí mismo.");
                            else if (!byId.TryGetValue(s, out GlossaryDefinition target) || target.Kind != GlossaryKind.Term) r.Error(at + "remisión a término desconocido '" + s + "'.");
                            else if (!see.Add(s)) r.Error(at + "remisión repetida '" + s + "'.");
                        }

                        if (d.Gauge.Length > 0) GaugeKeys.Check(r, at, d.Gauge, items, sectors);
                        else if (d.Reading.Length > 0 || d.Unit.Length > 0) r.Error(at + "lectura sin indicador.");
                        if (d.Trend.Length > 0 && !HasSeries(trends, d.Trend)) r.Error(at + "serie de tendencia desconocida '" + d.Trend + "'.");
                        break;
                    case GlossaryKind.Source:
                        CheckSection(r, at, d, byId, used);
                        if (tables.TryGetValue(d.Table, out string first)) r.Error(at + "la tabla " + d.Table + " ya la deriva " + first + ".");
                        else tables[d.Table] = d.Id;
                        if (d.Qualifier.Length > 0 && GlossaryCatalog.FormKey(d.Qualifier).Length == 0) r.Error(at + "calificativo inservible '" + d.Qualifier + "'.");
                        if (d.Qualifier.Length == 0 && !d.Bare) r.Error(at + "sin calificativo, el nombre tiene que reconocerse solo.");
                        if (d.Parent.Length > 0 && (!byId.TryGetValue(d.Parent, out GlossaryDefinition p) || p.Kind != GlossaryKind.Term))
                            r.Error(at + "término principal desconocido '" + d.Parent + "'.");
                        break;
                }
            }

            if (sections == 0) r.Error("glossary.json: no hay secciones.");
            foreach (string tab in tabs)
                if (sections > 0 && !tabOwner.ContainsKey(tab)) r.Error("glossary.json: la pestaña '" + tab + "' no tiene sección de ayuda.");
            foreach (GlossaryDefinition d in list)
                if (d.Kind == GlossaryKind.Section && !used.Contains(d.Id)) r.Error("glossary.json: " + d.Id + ": la sección no tiene términos ni fuentes.");
        }

        private static void CheckSection(CatalogReader r, string at, GlossaryDefinition d, Dictionary<string, GlossaryDefinition> byId, HashSet<string> used)
        {
            if (!byId.TryGetValue(d.Section, out GlossaryDefinition s) || s.Kind != GlossaryKind.Section) r.Error(at + "sección desconocida '" + d.Section + "'.");
            else used.Add(d.Section);
        }

        private static void CheckForm(CatalogReader r, string at, string id, string form, Dictionary<string, string> forms, bool required)
        {
            string key = GlossaryCatalog.FormKey(form);
            if (key.Length == 0)
            {
                if (required) r.Error(at + "forma inservible '" + form + "' (dos caracteres y una letra como mínimo).");
                return;
            }

            if (forms.TryGetValue(key, out string owner))
            {
                if (owner != id) r.Error(at + "la forma '" + form + "' ya es de " + owner + ".");
                else r.Error(at + "forma repetida '" + form + "'.");
                return;
            }

            forms[key] = id;
        }

        private static bool HasSeries(IReadOnlyList<TrendDefinition> trends, string id)
        {
            for (int i = 0; trends != null && i < trends.Count; i++)
                if (trends[i].Id == id && trends[i].Kind == TrendKind.Series) return true;
            return false;
        }
    }
}
