using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>Coherencia de palette.json (0.0.78): órdenes de consola conocidas y únicas, familias con sus marcas.</summary>
    internal static class PaletteValidator
    {
        public const int MaxName = 40;

        public const int MaxSection = 20;

        public const int MaxTitle = 96;

        public const int MaxText = 200;

        public const int MaxKeywords = 8;

        public const int MaxKeyword = 24;

        public const int MaxAmount = 100;

        /// <summary>Marcas que admite el rótulo de cada familia.</summary>
        public static string[] TokensOf(string family)
        {
            switch (family)
            {
                case PaletteFamilies.Upgrade: return new[] { "name", "n" };
                case PaletteFamilies.Manual: return new[] { "name", "n" };
                case PaletteFamilies.Research: return new[] { "name", "detail" };
                case PaletteFamilies.Contract: return new[] { "name", "amount", "unit", "when" };
                case PaletteFamilies.Executive: return new[] { "name", "detail" };
                default: return Array.Empty<string>();
            }
        }

        public static void Validate(CatalogReader r, List<PaletteDefinition> list, IReadOnlyList<SettingDefinition> settings)
        {
            if (list.Count == 0) return;
            var tabs = new HashSet<string>(StringComparer.Ordinal);
            var keys = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; settings != null && i < settings.Count; i++)
            {
                SettingDefinition s = settings[i];
                if (s.Kind != SettingKind.Key) continue;
                keys.Add(s.Id);
                if (s.Id.StartsWith(GlossaryValidator.TabKeyPrefix, StringComparison.Ordinal))
                {
                    tabs.Add(s.Id.Substring(GlossaryValidator.TabKeyPrefix.Length));
                }
            }

            var orders = new Dictionary<int, string>();
            var actions = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (PaletteDefinition d in list)
            {
                string at = "palette.json: " + d.Id + ": ";
                if (orders.TryGetValue(d.Order, out string other)) r.Error(at + "el orden " + d.Order + " ya es de " + other + ".");
                else orders[d.Order] = d.Id;
                if (d.Name.Length > MaxName) r.Error(at + "el rótulo pasa de " + MaxName + " caracteres.");
                if (d.Section.Length == 0) r.Error(at + "falta la sección.");
                else if (d.Section.Length > MaxSection) r.Error(at + "la sección pasa de " + MaxSection + " caracteres.");
                if (d.Description.Length == 0) r.Error(at + "falta la descripción.");
                else if (d.Description.Length > MaxText) r.Error(at + "la descripción pasa de " + MaxText + " caracteres.");
                Keywords(r, at, d.Keywords);

                if (d.Kind == PaletteKind.Console)
                {
                    if (!PaletteActions.IsKnown(d.Action)) r.Error(at + "orden de consola desconocida '" + d.Action + "'.");
                    if (d.Action == PaletteActions.Tab)
                    {
                        if (!tabs.Contains(d.Tab)) r.Error(at + "pestaña desconocida '" + d.Tab + "'.");
                    }
                    else if (d.Tab.Length > 0)
                    {
                        r.Error(at + "solo la orden Tab lleva pestaña.");
                    }

                    if (d.Family.Length > 0 || d.Title.Length > 0 || d.Amount != 0) r.Error(at + "una orden de consola no lleva familia, plantilla ni cantidad.");
                    string shortcut = PaletteDefinition.ShortcutOf(d.Action, d.Tab);
                    if (keys.Count > 0 && PaletteActions.IsKnown(d.Action) && !keys.Contains(shortcut)) r.Error(at + "la orden no tiene atajo '" + shortcut + "' en los ajustes.");
                    string key = d.Action + "|" + d.Tab;
                    if (actions.TryGetValue(key, out string owner)) r.Error(at + "esa orden de consola ya es de " + owner + ".");
                    else actions[key] = d.Id;
                    continue;
                }

                if (!PaletteFamilies.IsKnown(d.Family))
                {
                    r.Error(at + "familia desconocida '" + d.Family + "'.");
                    continue;
                }

                if (d.Action.Length > 0 || d.Tab.Length > 0) r.Error(at + "una orden de partida no lleva orden de consola ni pestaña.");
                if (d.Family == PaletteFamilies.Manual)
                {
                    if (d.Amount < 1 || d.Amount > MaxAmount) r.Error(at + "la producción manual pide de 1 a " + MaxAmount + " ciclos.");
                }
                else if (d.Amount != 0)
                {
                    r.Error(at + "solo la producción manual lleva cantidad.");
                }

                string familyKey = "family|" + d.Family + "|" + d.Amount;
                if (actions.TryGetValue(familyKey, out string twin)) r.Error(at + "esa familia y cantidad ya son de " + twin + ".");
                else actions[familyKey] = d.Id;

                if (d.Title.Length == 0)
                {
                    r.Error(at + "falta la plantilla del rótulo.");
                    continue;
                }

                if (d.Title.Length > MaxTitle) r.Error(at + "la plantilla pasa de " + MaxTitle + " caracteres.");
                List<string> tokens = NoticeValidator.Tokens(d.Title);
                if (tokens == null)
                {
                    r.Error(at + "llave sin cerrar en la plantilla.");
                    continue;
                }

                if (!tokens.Contains("name")) r.Error(at + "la plantilla ha de nombrar el asunto con {name}.");
                string[] allowed = TokensOf(d.Family);
                foreach (string t in tokens)
                {
                    if (Array.IndexOf(allowed, t) < 0) r.Error(at + "la marca {" + t + "} no es de la familia '" + d.Family + "'.");
                }
            }
        }

        private static void Keywords(CatalogReader r, string at, IReadOnlyList<string> words)
        {
            if (words.Count > MaxKeywords) r.Error(at + "más de " + MaxKeywords + " palabras de búsqueda.");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string w in words)
            {
                if (w.Length < 2 || w.Length > MaxKeyword) r.Error(at + "la palabra de búsqueda '" + w + "' ha de tener de 2 a " + MaxKeyword + " caracteres.");
                else if (!seen.Add(w.ToUpperInvariant())) r.Error(at + "palabra de búsqueda repetida '" + w + "'.");
            }
        }
    }
}
