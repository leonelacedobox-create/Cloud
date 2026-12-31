using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Catalog
{
    /// <summary>Coherencia de records.json (0.0.80): cifras del registro de campaña.</summary>
    internal static class RecordValidator
    {
        public const int MaxName = 40;

        public const int MaxAbbreviation = 6;

        public const int MaxUnit = 12;

        public const int MaxGauges = 4;

        public const int MinHeadlines = 3;

        public const int MaxHeadlines = 6;

        public const int MaxDescription = 240;

        public const int MaxLedgerColumns = 8;

        public static void Validate(CatalogReader r, List<RecordDefinition> list, ItemCatalog items, IReadOnlyList<SectorDefinition> sectors)
        {
            if (list.Count == 0) return;
            var abbreviations = new HashSet<string>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.Ordinal);
            var groups = new HashSet<TrendGroup>();
            int headlines = 0, elapsed = 0, columns = 0;
            for (int i = 0; i < list.Count; i++)
            {
                RecordDefinition d = list[i];
                string at = "records.json [" + d.Id + "]: ";
                groups.Add(d.Group);
                if (d.Description.Length == 0) r.Error(at + "falta la descripción.");
                if (d.Description.Length > MaxDescription) r.Error(at + "descripción de más de " + MaxDescription + " caracteres.");
                if (d.Name.Length > MaxName) r.Error(at + "nombre de más de " + MaxName + " caracteres.");
                if (!names.Add(d.Name)) r.Error(at + "nombre repetido '" + d.Name + "'.");
                if (d.Abbreviation.Length > MaxAbbreviation) r.Error(at + "abreviatura de más de " + MaxAbbreviation + " caracteres.");
                if (!abbreviations.Add(d.Abbreviation)) r.Error(at + "abreviatura repetida '" + d.Abbreviation + "'.");
                if (d.Unit.Length > MaxUnit) r.Error(at + "unidad de más de " + MaxUnit + " caracteres.");
                if (d.Headline) headlines++;
                if (d.Ledger && d.Mode != RecordMode.Total) r.Error(at + "solo un acumulado va en el diario de jornadas.");
                if (d.InLedger) columns++;
                if (d.Mode == RecordMode.Elapsed)
                {
                    elapsed++;
                    if (d.Gauges.Count > 0) r.Error(at + "el tiempo sostenido no lleva indicador.");
                    if (d.Adverse) r.Error(at + "el tiempo sostenido no es una cifra adversa.");
                    continue;
                }

                if (d.Gauges.Count == 0) r.Error(at + "falta el indicador.");
                if (d.Gauges.Count > MaxGauges) r.Error(at + "más de " + MaxGauges + " indicadores.");
                if ((d.Mode == RecordMode.Peak || d.Mode == RecordMode.Low) && d.Gauges.Count > 1)
                    r.Error(at + "un máximo o un mínimo se toma de un solo indicador.");
                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (int k = 0; k < d.Gauges.Count; k++)
                {
                    string g = d.Gauges[k];
                    if (!seen.Add(g)) r.Error(at + "indicador repetido '" + g + "'.");
                    GaugeKeys.Check(r, at, g, items, sectors);
                    bool counter = g.StartsWith(GaugeKeys.Counter, StringComparison.Ordinal);
                    if ((d.Mode == RecordMode.Total || d.Mode == RecordMode.Streak) && !counter)
                        r.Error(at + "un acumulado o una racha se toman de contadores de campaña ('" + GaugeKeys.Counter + "'), no de '" + g + "'.");
                    if ((d.Mode == RecordMode.Peak || d.Mode == RecordMode.Low) && counter)
                        r.Error(at + "un máximo o un mínimo se toma de un indicador de nivel, no de un contador.");
                }

                if (d.Mode == RecordMode.Streak && d.Adverse) r.Error(at + "una racha cuenta jornadas limpias: no es una cifra adversa.");
                if (d.Mode == RecordMode.Streak && d.Headline) r.Error(at + "una racha no va en la cabecera.");
            }

            if (headlines < MinHeadlines || headlines > MaxHeadlines)
                r.Error("records.json: entre " + MinHeadlines + " y " + MaxHeadlines + " cifras de cabecera (hay " + headlines + ").");
            if (columns > MaxLedgerColumns) r.Error("records.json: más de " + MaxLedgerColumns + " columnas en el diario de jornadas (hay " + columns + ").");
            if (elapsed > 1) r.Error("records.json: un solo tiempo sostenido.");
            foreach (TrendGroup g in (TrendGroup[])Enum.GetValues(typeof(TrendGroup)))
                if (!groups.Contains(g)) r.Error("records.json: la sección " + g + " no tiene cifras.");
        }
    }
}
