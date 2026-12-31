using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Coherencia de opening.json (0.0.86): un plan con autorización de enlace catalogada; fases con minutos crecientes
    /// desde el enlace, la primera en el propio enlace y la última de responsabilidad plena (sin apoyo); un apoyo que nunca
    /// crece de una fase a la siguiente; hitos con condición y ventana de referencia ordenada.
    /// </summary>
    internal static class OpeningValidator
    {
        public const int MaxName = 40;

        public const int MaxAbbreviation = 10;

        public const int MaxDescription = 260;

        public const int MaxMessage = 300;

        public const int MaxNotice = 240;

        /// <summary>Tope de los minutos desde el enlace de una fase (siete jornadas).</summary>
        public const int MaxAfter = 7 * 1440;

        /// <summary>Tope de la ventana de referencia de un hito (tres jornadas desde el inicio).</summary>
        public const int MaxWindow = 3 * 1440;

        /// <summary>Apoyo máximo admitido: el Alto Mando nunca cubre más del 90 % de una magnitud.</summary>
        public const double MaxSupport = 0.9;

        public static void Validate(CatalogReader r, List<OpeningDefinition> list, IEnumerable<UnlockDefinition> unlocks)
        {
            if (list.Count == 0) return;
            var known = new HashSet<string>(StringComparer.Ordinal);
            foreach (UnlockDefinition u in unlocks) known.Add(u.Id);
            var abbreviations = new HashSet<string>(StringComparer.Ordinal);
            int plans = 0;
            var stages = new List<OpeningDefinition>();
            int milestones = 0;
            foreach (OpeningDefinition d in list)
            {
                string at = "opening.json [" + d.Id + "]: ";
                if (d.Name.Length == 0 || d.Name.Length > MaxName) r.Error(at + "nombre vacío o de más de " + MaxName + " caracteres.");
                if (d.Abbreviation.Length == 0 || d.Abbreviation.Length > MaxAbbreviation) r.Error(at + "rótulo corto vacío o de más de " + MaxAbbreviation + " caracteres.");
                if (d.Description.Length == 0 || d.Description.Length > MaxDescription) r.Error(at + "descripción vacía o de más de " + MaxDescription + " caracteres.");
                if (!abbreviations.Add(d.Kind + "|" + d.Abbreviation)) r.Error(at + "rótulo corto repetido '" + d.Abbreviation + "'.");
                switch (d.Kind)
                {
                    case OpeningKind.Plan:
                        plans++;
                        if (d.Link.Length == 0 || !known.Contains(d.Link)) r.Error(at + "la autorización de enlace '" + d.Link + "' no está catalogada.");
                        if (d.Notice < 0 || d.Notice > MaxNotice) r.Error(at + "antelación del aviso fuera de 0-" + MaxNotice + " minutos.");
                        break;
                    case OpeningKind.Stage:
                        stages.Add(d);
                        if (d.After < 0 || d.After > MaxAfter) r.Error(at + "minutos desde el enlace fuera de 0-" + MaxAfter + ".");
                        if (d.Message.Length == 0 || d.Message.Length > MaxMessage) r.Error(at + "parte vacío o de más de " + MaxMessage + " caracteres.");
                        if (d.Effects.Count > 0 && d.Legend.Length == 0) r.Error(at + "el apoyo necesita leyenda.");
                        if (d.Conditions.Count > 0 && (d.Requirement.Length == 0 || d.Requirement.Length > MaxName * 2)) r.Error(at + "las condiciones necesitan el requisito (hasta " + (MaxName * 2) + " caracteres).");
                        if (d.Conditions.Count == 0 && d.Requirement.Length > 0) r.Error(at + "requisito sin condiciones.");
                        for (int i = 0; i < d.Effects.Count; i++)
                        {
                            StatModifier e = d.Effects[i];
                            if (e.Kind != ModifierKind.Percent || e.Value >= 0 || e.Value < -MaxSupport)
                            {
                                r.Error(at + "el apoyo sobre " + e.Stat + " debe ser una reducción porcentual de hasta el " + Percent(MaxSupport) + ".");
                            }
                        }

                        for (int i = 0; i < d.Conditions.Count; i++)
                        {
                            Condition c = d.Conditions[i];
                            if (c.Kind == ConditionKind.Unlock && !known.Contains(c.Key)) r.Error(at + "condición con autorización no catalogada '" + c.Key + "'.");
                        }

                        break;
                    default:
                        milestones++;
                        if (d.Goal == null) r.Error(at + "hito sin condición.");
                        else if (d.Goal.Kind == ConditionKind.Unlock && !known.Contains(d.Goal.Key)) r.Error(at + "hito con autorización no catalogada '" + d.Goal.Key + "'.");
                        if (d.From < 0 || d.To > MaxWindow || d.From > d.To) r.Error(at + "ventana de referencia fuera de 0-" + MaxWindow + " minutos o invertida.");
                        break;
                }
            }

            if (plans != 1) r.Error("opening.json: debe haber un solo plan de apertura (hay " + plans + ").");
            if (milestones == 0) r.Error("opening.json: faltan los hitos de apertura.");
            if (stages.Count < 2)
            {
                r.Error("opening.json: el plan necesita al menos una fase de apoyo y la de responsabilidad plena.");
                return;
            }

            stages.Sort((a, b) => a.After != b.After ? a.After.CompareTo(b.After) : string.CompareOrdinal(a.Id, b.Id));
            if (stages[0].After != 0) r.Error("opening.json [" + stages[0].Id + "]: la primera fase entra en vigor con el enlace (0 minutos).");
            if (stages[0].Effects.Count == 0) r.Error("opening.json [" + stages[0].Id + "]: la primera fase debe traer el apoyo del Alto Mando.");
            if (stages[stages.Count - 1].Effects.Count > 0) r.Error("opening.json [" + stages[stages.Count - 1].Id + "]: la última fase es la de responsabilidad plena, sin apoyo.");
            for (int i = 1; i < stages.Count; i++)
            {
                OpeningDefinition prev = stages[i - 1], next = stages[i];
                if (next.After <= prev.After) r.Error("opening.json [" + next.Id + "]: dos fases en el mismo minuto desde el enlace.");
                var stats = new HashSet<string>(StringComparer.Ordinal);
                for (int k = 0; k < prev.Effects.Count; k++) stats.Add(prev.Effects[k].Stat);
                for (int k = 0; k < next.Effects.Count; k++) stats.Add(next.Effects[k].Stat);
                foreach (string stat in stats)
                {
                    if (Math.Abs(OpeningCatalog.EffectOn(next, stat)) > Math.Abs(OpeningCatalog.EffectOn(prev, stat)) + 1e-9)
                    {
                        r.Error("opening.json [" + next.Id + "]: el apoyo sobre " + stat + " crece respecto de la fase anterior.");
                    }
                }
            }
        }

        private static string Percent(double v) => (v * 100).ToString("0", CultureInfo.InvariantCulture) + " %";
    }
}
