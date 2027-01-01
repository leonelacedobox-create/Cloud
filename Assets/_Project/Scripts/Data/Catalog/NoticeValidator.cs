using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>Coherencia de notices.json (0.0.77): una clase por fuente, pestaña conocida y titulares con sus marcas.</summary>
    internal static class NoticeValidator
    {
        public const int MaxName = 24;

        public const int MaxTitle = 96;

        public const int MaxText = 300;

        public const int MaxCoalesce = 1440;

        public const int MaxLead = 72;

        /// <summary>Marcas que admite el titular de cada fuente.</summary>
        public static string[] TokensOf(string source)
        {
            switch (source)
            {
                case NoticeSources.Unlock: return new[] { "name", "detail" };
                case NoticeSources.UpgradeDone: return new[] { "name", "n" };
                case NoticeSources.UpgradeReady: return new[] { "name", "n" };
                case NoticeSources.StorageFull: return new[] { "name", "detail", "n" };
                case NoticeSources.Waste: return new[] { "name", "detail", "amount", "unit" };
                case NoticeSources.ResearchClosed: return new[] { "name" };
                case NoticeSources.ResearchIdle: return new[] { "n" };
                case NoticeSources.IncidentOpen: return new[] { "name", "detail", "when" };
                case NoticeSources.ContractOffer: return new[] { "name", "amount", "unit", "when" };
                case NoticeSources.ContractDue: return new[] { "name", "left", "n" };
                case NoticeSources.HonourProposal: return new[] { "name", "detail" };
                case NoticeSources.RegroupAdvised: return new[] { "n", "detail" };
                case NoticeSources.IntegrityFault: return new[] { "n", "detail", "when" };
                default: return Array.Empty<string>();
            }
        }

        /// <summary>Marcas {x} de una plantilla, en orden; null si una llave queda sin cerrar.</summary>
        public static List<string> Tokens(string template)
        {
            var list = new List<string>();
            int i = 0;
            while (i < template.Length)
            {
                int open = template.IndexOf('{', i);
                if (open < 0) break;
                int close = template.IndexOf('}', open + 1);
                if (close < 0) return null;
                list.Add(template.Substring(open + 1, close - open - 1));
                i = close + 1;
            }

            return template.IndexOf('}', i) >= 0 ? null : list;
        }

        public static void Validate(CatalogReader r, List<NoticeDefinition> list, IReadOnlyList<SettingDefinition> settings)
        {
            if (list.Count == 0) return;
            var tabs = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; settings != null && i < settings.Count; i++)
            {
                SettingDefinition s = settings[i];
                if (s.Kind == SettingKind.Key && s.Id.StartsWith(GlossaryValidator.TabKeyPrefix, StringComparison.Ordinal))
                {
                    tabs.Add(s.Id.Substring(GlossaryValidator.TabKeyPrefix.Length));
                }
            }

            var orders = new Dictionary<int, string>();
            var sources = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (NoticeDefinition d in list)
            {
                string at = "notices.json: " + d.Id + ": ";
                if (orders.TryGetValue(d.Order, out string other)) r.Error(at + "el orden " + d.Order + " ya es de " + other + ".");
                else orders[d.Order] = d.Id;
                if (!NoticeSources.IsKnown(d.Source)) r.Error(at + "fuente desconocida '" + d.Source + "'.");
                else if (sources.TryGetValue(d.Source, out string owner)) r.Error(at + "la fuente '" + d.Source + "' ya es de " + owner + ".");
                else sources[d.Source] = d.Id;
                if (d.Name.Length > MaxName) r.Error(at + "el rótulo pasa de " + MaxName + " caracteres.");
                if (d.Title.Length == 0) r.Error(at + "falta el titular.");
                else if (d.Title.Length > MaxTitle) r.Error(at + "el titular pasa de " + MaxTitle + " caracteres.");
                if (d.Description.Length == 0) r.Error(at + "falta la descripción.");
                else if (d.Description.Length > MaxText) r.Error(at + "la descripción pasa de " + MaxText + " caracteres.");
                if (d.Tab.Length > 0 && !tabs.Contains(d.Tab)) r.Error(at + "pestaña desconocida '" + d.Tab + "'.");
                if (d.Coalesce < 0 || d.Coalesce > MaxCoalesce) r.Error(at + "la agrupación ha de ir de 0 a " + MaxCoalesce + " minutos.");
                else if (d.Coalesce > 0 && NoticeSources.IsHeld(d.Source)) r.Error(at + "un aviso de estado no se agrupa: dura lo que dura su condición.");
                if (d.Source == NoticeSources.ContractDue)
                {
                    if (d.Lead < 1 || d.Lead > MaxLead) r.Error(at + "el aviso de plazo pide una antelación de 1 a " + MaxLead + " horas.");
                }
                else if (d.Lead != 0)
                {
                    r.Error(at + "solo el aviso de plazo lleva antelación.");
                }

                List<string> tokens = Tokens(d.Title);
                if (tokens == null)
                {
                    r.Error(at + "llave sin cerrar en el titular.");
                    continue;
                }

                string[] allowed = TokensOf(d.Source);
                foreach (string t in tokens)
                {
                    if (Array.IndexOf(allowed, t) < 0) r.Error(at + "la marca {" + t + "} no es de la fuente '" + d.Source + "'.");
                }
            }
        }
    }
}
