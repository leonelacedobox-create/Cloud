using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Catalog
{
    /// <summary>Coherencia de trends.json (0.0.74): resoluciones del registrador y series de la pestaña TENDENCIAS.</summary>
    internal static class TrendValidator
    {
        public const int MaxResolutions = 4;

        public const int MaxAbbreviation = 6;

        /// <summary>Lo más que puede cubrir una resolución: 30 jornadas.</summary>
        public const int MaxSpanMinutes = 30 * 1440;

        /// <summary>Familias de indicadores que conoce el catálogo; los indicadores fijos los registran los módulos.</summary>
        public static readonly string[] Families = { "counter:", "stock:" };

        public static void Validate(CatalogReader r, List<TrendDefinition> list, ItemCatalog items)
        {
            var resolutionAbbr = new HashSet<string>(StringComparer.Ordinal);
            var seriesAbbr = new HashSet<string>(StringComparer.Ordinal);
            var intervals = new HashSet<int>();
            var groups = new HashSet<TrendGroup>();
            int resolutions = 0, series = 0;
            for (int i = 0; i < list.Count; i++)
            {
                TrendDefinition d = list[i];
                string at = "trends.json [" + d.Id + "]: ";
                if (d.Description.Length == 0) r.Error(at + "falta la descripción.");
                if (d.Abbreviation.Length > MaxAbbreviation) r.Error(at + "abreviatura de más de " + MaxAbbreviation + " caracteres.");
                if (d.Kind == TrendKind.Resolution)
                {
                    resolutions++;
                    if (!resolutionAbbr.Add(d.Abbreviation)) r.Error(at + "abreviatura de resolución repetida '" + d.Abbreviation + "'.");
                    if (!intervals.Add(d.IntervalMinutes)) r.Error(at + "intervalo repetido: dos resoluciones con " + d.IntervalMinutes + " min.");
                    if (d.FitSamples < 2 || d.FitSamples > d.Samples) r.Error(at + "la tendencia se calcula con 2 muestras como mínimo y no más de las retenidas.");
                    if (d.SpanMinutes > MaxSpanMinutes) r.Error(at + "la resolución cubre más de 30 jornadas.");
                    continue;
                }

                series++;
                groups.Add(d.Group);
                if (!seriesAbbr.Add(d.Abbreviation)) r.Error(at + "abreviatura de serie repetida '" + d.Abbreviation + "'.");
                if (d.HasWarnBelow && d.HasWarnAbove) r.Error(at + "una serie lleva un solo umbral: por abajo o por arriba.");
                if (d.Cap > 0 && d.HasThreshold && d.Threshold > d.Cap) r.Error(at + "el umbral supera el tope de la serie.");
                ValidateGauge(r, at, d, items);
            }

            if (resolutions == 0) r.Error("trends.json: no hay resoluciones.");
            if (resolutions > MaxResolutions) r.Error("trends.json: más de " + MaxResolutions + " resoluciones.");
            if (series == 0) r.Error("trends.json: no hay series.");
            foreach (TrendGroup g in (TrendGroup[])Enum.GetValues(typeof(TrendGroup)))
                if (series > 0 && !groups.Contains(g)) r.Error("trends.json: el grupo " + g + " no tiene series.");
        }

        private static void ValidateGauge(CatalogReader r, string at, TrendDefinition d, ItemCatalog items)
        {
            string g = d.Gauge;
            if (g.Length == 0)
            {
                r.Error(at + "falta el indicador.");
                return;
            }

            int colon = g.IndexOf(':');
            if (colon >= 0)
            {
                string prefix = g.Substring(0, colon + 1), argument = g.Substring(colon + 1);
                if (Array.IndexOf(Families, prefix) < 0)
                {
                    r.Error(at + "familia de indicadores desconocida '" + prefix + "'.");
                    return;
                }

                if (argument.Length == 0) r.Error(at + "el indicador '" + g + "' no lleva argumento.");
                else if (prefix == "stock:" && (items == null || !items.Contains(argument))) r.Error(at + "artículo desconocido '" + argument + "'.");
                return;
            }

            if (!FixedKey(g)) r.Error(at + "clave de indicador mal formada '" + g + "' (módulo.magnitud en minúsculas).");
        }

        /// <summary>Clave fija: dos o más tramos en minúsculas, cifras o '_' separados por puntos.</summary>
        private static bool FixedKey(string key)
        {
            int parts = 1;
            bool empty = true;
            for (int i = 0; i < key.Length; i++)
            {
                char c = key[i];
                if (c == '.')
                {
                    if (empty) return false;
                    parts++;
                    empty = true;
                    continue;
                }

                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_')) return false;
                empty = false;
            }

            return !empty && parts >= 2;
        }
    }
}
