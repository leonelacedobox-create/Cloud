using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Coherencia de inspection.json (0.0.85): una ficha por clase de unidad (línea, convoy, sector) y un umbral por
    /// magnitud, con el aviso antes que la alarma en el sentido en que la magnitud empeora.
    /// </summary>
    internal static class InspectionValidator
    {
        public const int MaxName = 40;

        public const int MaxAbbreviation = 8;

        public const int MaxDescription = 260;

        public const int MaxHistory = 20;

        public const int MinScan = 100;

        public const int MaxScan = 20000;

        public static void Validate(CatalogReader r, List<InspectionDefinition> list)
        {
            if (list.Count == 0) return;
            var sheets = new InspectionDefinition[3];
            var metrics = new HashSet<InspectionMetric>();
            var abbreviations = new HashSet<string>(StringComparer.Ordinal);
            foreach (InspectionDefinition d in list)
            {
                string at = "inspection.json [" + d.Id + "]: ";
                if (d.Name.Length == 0 || d.Name.Length > MaxName) r.Error(at + "nombre vacío o de más de " + MaxName + " caracteres.");
                if (d.Abbreviation.Length == 0 || d.Abbreviation.Length > MaxAbbreviation) r.Error(at + "rótulo corto vacío o de más de " + MaxAbbreviation + " caracteres.");
                if (d.Description.Length == 0 || d.Description.Length > MaxDescription) r.Error(at + "descripción vacía o de más de " + MaxDescription + " caracteres.");
                if (!abbreviations.Add(d.Kind + "|" + d.Target + "|" + d.Abbreviation)) r.Error(at + "rótulo corto repetido '" + d.Abbreviation + "'.");
                if (d.Kind == InspectionKind.Sheet)
                {
                    int t = (int)d.Target;
                    if (sheets[t] != null) r.Error(at + "la clase " + d.Target + " ya tiene ficha ('" + sheets[t].Id + "').");
                    else sheets[t] = d;
                    if (d.History < 1 || d.History > MaxHistory) r.Error(at + "partes del diario fuera de 1-" + MaxHistory + ".");
                    if (d.Scan < MinScan || d.Scan > MaxScan) r.Error(at + "alcance de búsqueda fuera de " + MinScan + "-" + MaxScan + " partes.");
                    if (d.Scan < d.History) r.Error(at + "el alcance de búsqueda no cubre los partes que se muestran.");
                    continue;
                }

                if (InspectionMetrics.TargetOf(d.Metric) != d.Target)
                {
                    r.Error(at + "la magnitud " + d.Metric + " es de " + InspectionMetrics.TargetOf(d.Metric) + ", no de " + d.Target + ".");
                }

                if (!metrics.Add(d.Metric)) r.Error(at + "la magnitud " + d.Metric + " ya tiene umbral.");
                double max = InspectionMetrics.MaxValue(d.Metric);
                if (!Finite(d.Warning) || !Finite(d.Critical) || d.Warning < 0 || d.Critical < 0 || d.Warning > max || d.Critical > max)
                {
                    r.Error(at + "umbrales fuera de 0-" + max.ToString(CultureInfo.InvariantCulture) + ".");
                    continue;
                }

                bool worseUp = InspectionMetrics.HigherIsWorse(d.Metric);
                if (worseUp ? d.Critical <= d.Warning : d.Critical >= d.Warning)
                {
                    r.Error(at + "la alarma debe ir " + (worseUp ? "por encima" : "por debajo") + " del aviso: la magnitud empeora al "
                            + (worseUp ? "subir" : "bajar") + ".");
                }
            }

            for (int t = 0; t < sheets.Length; t++)
            {
                if (sheets[t] == null) r.Error("inspection.json: falta la ficha de la clase " + (InspectionTarget)t + ".");
            }

            foreach (InspectionMetric m in InspectionMetrics.All)
            {
                if (!metrics.Contains(m)) r.Error("inspection.json: falta el umbral de la magnitud " + m + ".");
            }
        }

        private static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
    }
}
