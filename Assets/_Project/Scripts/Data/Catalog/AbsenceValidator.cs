using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Coherencia de absence.json (0.0.92): secciones con renglones; renglones con sección catalogada e indicador válido (una
    /// familia por sector o calibre si el renglón se abre, un acumulado si es de diferencia); reglas de alto sobre un
    /// acumulado; y el ajuste RÉGIMEN DE AUSENCIA, si existe, solo con opciones de cómputo completo, sin cómputo o una regla
    /// de alto catalogada.
    /// </summary>
    internal static class AbsenceValidator
    {
        public const int MaxName = 40;

        public const int MaxAbbreviation = 10;

        public const int MaxDescription = 260;

        public const int MaxUnit = 8;

        public const int MaxMessage = 60;

        /// <summary>Renglones del parte de radio de una línea: más no caben en el resumen.</summary>
        public const int MaxSummary = 8;

        /// <summary>Valor del ajuste para computar la ausencia entera, hasta el límite.</summary>
        public const string Full = "full";

        /// <summary>Valor del ajuste para no computar la ausencia.</summary>
        public const string None = "none";

        /// <summary>Ajuste de mando que elige la regla de alto.</summary>
        public const string RegimeSetting = "set.campaign.absence";

        public static void Validate(CatalogReader r, List<AbsenceDefinition> list, ItemCatalog items, IReadOnlyList<SectorDefinition> sectors,
            IReadOnlyList<CaliberDefinition> calibers, IReadOnlyList<SettingDefinition> settings)
        {
            var sections = new Dictionary<string, int>(StringComparer.Ordinal);
            var halts = new HashSet<string>(StringComparer.Ordinal);
            var abbreviations = new HashSet<string>(StringComparer.Ordinal);
            int lineCount = 0, summary = 0;
            foreach (AbsenceDefinition d in list)
            {
                if (d.Kind == AbsenceKind.Section) sections[d.Id] = 0;
                if (d.Kind == AbsenceKind.Halt) halts.Add(d.Id);
            }

            foreach (AbsenceDefinition d in list)
            {
                string at = "absence.json [" + d.Id + "]: ";
                if (d.Name.Length == 0 || d.Name.Length > MaxName) r.Error(at + "nombre vacío o de más de " + MaxName + " caracteres.");
                if (d.Abbreviation.Length > MaxAbbreviation) r.Error(at + "abreviatura de más de " + MaxAbbreviation + " caracteres.");
                if (d.Description.Length == 0 || d.Description.Length > MaxDescription) r.Error(at + "descripción vacía o de más de " + MaxDescription + " caracteres.");
                if (d.Name != d.Name.ToUpperInvariant() || d.Abbreviation != d.Abbreviation.ToUpperInvariant()) r.Error(at + "nombre y abreviatura van en mayúsculas.");
                switch (d.Kind)
                {
                    case AbsenceKind.Section:
                        break;
                    case AbsenceKind.Line:
                    {
                        lineCount++;
                        if (!sections.ContainsKey(d.Section)) r.Error(at + "sección desconocida '" + d.Section + "'.");
                        else sections[d.Section]++;
                        if (d.Unit.Length > MaxUnit) r.Error(at + "unidad de más de " + MaxUnit + " caracteres.");
                        if (d.Summary)
                        {
                            summary++;
                            if (d.Abbreviation.Length == 0) r.Error(at + "un renglón del resumen de radio lleva abreviatura.");
                            else if (!abbreviations.Add(d.Abbreviation)) r.Error(at + "abreviatura de resumen repetida '" + d.Abbreviation + "'.");
                            if (d.Expand != AbsenceExpand.None) r.Error(at + "un renglón abierto por sector o calibre no entra en el resumen de radio.");
                        }

                        CheckGauge(r, at, d, items, sectors, calibers);
                        break;
                    }

                    case AbsenceKind.Halt:
                        if (d.Message.Length == 0 || d.Message.Length > MaxMessage) r.Error(at + "texto del alto vacío o de más de " + MaxMessage + " caracteres.");
                        if (!d.Gauge.StartsWith(GaugeKeys.Counter, StringComparison.Ordinal)) r.Error(at + "la regla de alto vigila un acumulado (counter:).");
                        GaugeKeys.Check(r, at, d.Gauge, items, sectors, calibers);
                        break;
                }
            }

            if (list.Count > 0)
            {
                if (lineCount == 0) r.Error("absence.json: no hay renglones.");
                foreach (KeyValuePair<string, int> s in sections)
                    if (s.Value == 0) r.Error("absence.json [" + s.Key + "]: sección sin renglones.");
                if (summary == 0) r.Error("absence.json: ningún renglón entra en el parte de radio.");
                if (summary > MaxSummary) r.Error("absence.json: más de " + MaxSummary + " renglones en el parte de radio.");
            }

            SettingDefinition regime = null;
            for (int i = 0; settings != null && i < settings.Count; i++)
                if (settings[i].Id == RegimeSetting) regime = settings[i];
            if (regime == null) return;
            if (regime.Kind != SettingKind.Choice) r.Error("settings.json [" + RegimeSetting + "]: el régimen de ausencia es una elección.");
            bool full = false;
            foreach (SettingOption o in regime.Options)
            {
                if (o.Value == Full) full = true;
                else if (o.Value != None && !halts.Contains(o.Value)) r.Error("settings.json [" + RegimeSetting + "]: opción '" + o.Value + "' sin regla de alto en absence.json.");
            }

            if (!full) r.Error("settings.json [" + RegimeSetting + "]: falta la opción de cómputo completo '" + Full + "'.");
        }

        private static void CheckGauge(CatalogReader r, string at, AbsenceDefinition d, ItemCatalog items, IReadOnlyList<SectorDefinition> sectors, IReadOnlyList<CaliberDefinition> calibers)
        {
            switch (d.Expand)
            {
                case AbsenceExpand.Sectors:
                    if (d.Gauge != GaugeKeys.Integrity && d.Gauge != GaugeKeys.Endurance) r.Error(at + "un renglón por sector cita la familia integrity: o endurance:.");
                    return;
                case AbsenceExpand.Calibers:
                    if (d.Gauge != GaugeKeys.Fired) r.Error(at + "un renglón por calibre cita la familia fired:.");
                    if (d.Mode != AbsenceMode.Delta) r.Error(at + "el consumo por calibre es un acumulado (Delta).");
                    return;
            }

            GaugeKeys.Check(r, at, d.Gauge, items, sectors, calibers);
            bool cumulative = d.Gauge.StartsWith(GaugeKeys.Counter, StringComparison.Ordinal) || d.Gauge.StartsWith(GaugeKeys.Fired, StringComparison.Ordinal);
            if (d.Mode == AbsenceMode.Delta && !cumulative && !Cumulative(d.Gauge)) r.Error(at + "un renglón de diferencia lee un acumulado (counter:, fired: o un total).");
            if (d.Mode != AbsenceMode.Delta && cumulative) r.Error(at + "un acumulado se lee como diferencia (Delta).");
        }

        /// <summary>Indicadores fijos que son totales de la campaña (no bajan): se admiten como diferencia.</summary>
        private static bool Cumulative(string gauge) => gauge.EndsWith(".total", StringComparison.Ordinal) || gauge.EndsWith(".raised", StringComparison.Ordinal)
            || gauge.EndsWith(".flash", StringComparison.Ordinal);
    }
}
