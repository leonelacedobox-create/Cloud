using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>Validación cruzada de incidents.json (0.0.66).</summary>
    internal static class IncidentValidator
    {
        public const int MaxOpen = 4;

        public const int MinOptions = 2;

        public const int MaxOptions = 3;

        public static void Validate(CatalogReader r, List<IncidentDefinition> list, List<UnlockDefinition> unlocks, ICollection<string> items)
        {
            var unlockIds = new HashSet<string>();
            for (int i = 0; unlocks != null && i < unlocks.Count; i++) unlockIds.Add(unlocks[i].Id);
            IncidentDefinition board = null;
            var abbrs = new HashSet<string>();
            int incidents = 0;
            for (int i = 0; i < list.Count; i++)
            {
                IncidentDefinition d = list[i];
                string at = "incidents.json [" + d.Id + "]: ";
                if (d.Kind == IncidentKind.Board)
                {
                    if (board != null) r.Error(at + "centro de operaciones tácticas repetido.");
                    board = d;
                    if (d.MaxOpen < 1 || d.MaxOpen > MaxOpen) r.Error(at + "los incidentes abiertos a la vez van de 1 a " + MaxOpen + ".");
                    if (d.Gap > d.Mean) r.Error(at + "la separación mínima no puede pasar de la media entre incidentes.");
                    continue;
                }

                incidents++;
                if (d.Abbr.Length == 0) r.Error(at + "un incidente necesita abreviatura.");
                else if (!abbrs.Add(d.Abbr)) r.Error(at + "abreviatura repetida '" + d.Abbr + "'.");
                if (d.Report.Length == 0) r.Error(at + "falta el parte del incidente.");
                if (d.Unlock.Length > 0 && !unlockIds.Contains(d.Unlock)) r.Error(at + "autorización desconocida '" + d.Unlock + "'.");
                if (d.RequireItem.Length > 0 && items != null && !items.Contains(d.RequireItem)) r.Error(at + "artículo de la condición desconocido '" + d.RequireItem + "'.");
                if (d.Options.Count < MinOptions || d.Options.Count > MaxOptions)
                {
                    r.Error(at + "un incidente lleva de " + MinOptions + " a " + MaxOptions + " opciones.");
                    continue;
                }

                if (d.Default < 0 || d.Default >= d.Options.Count) r.Error(at + "la opción sin orden del mando no existe.");
                else if (!d.Options[d.Default].Cost.IsEmpty) r.Error(at + "la opción sin orden del mando no puede tener coste.");
                var labels = new HashSet<string>();
                for (int k = 0; k < d.Options.Count; k++)
                {
                    IncidentOption o = d.Options[k];
                    string op = at + "opción " + (k + 1) + ": ";
                    if (o.Label.Length == 0) r.Error(op + "falta el rótulo.");
                    else if (!labels.Add(o.Label)) r.Error(op + "rótulo repetido.");
                    if ((o.Chance < 1) != (o.Failure != null)) r.Error(op + "el fracaso necesita probabilidad de éxito menor que 1 y al revés.");
                    Outcome(r, op + "éxito: ", o.Success);
                    if (o.Failure != null) Outcome(r, op + "fracaso: ", o.Failure);
                }
            }

            if (incidents > 0 && board == null) r.Error("incidents.json: incidentes sin centro de operaciones tácticas.");
        }

        private static void Outcome(CatalogReader r, string at, IncidentOutcome o)
        {
            if (o.Text.Length == 0) r.Error(at + "falta el texto del parte.");
            if ((o.Effects.Count > 0) != (o.Hours > 0)) r.Error(at + "los efectos necesitan horas de duración y al revés.");
            if (o.Effects.Count > 0 && o.Legend.Length == 0) r.Error(at + "falta la leyenda de los efectos.");
            if ((o.Injured > 0) != (o.InjuredHours > 0)) r.Error(at + "los hombres a enfermería necesitan horas y al revés.");
            for (int i = 0; i < o.Losses.Count; i++)
            {
                if (o.Losses[i].Share <= 0 || o.Losses[i].Share > 1) r.Error(at + "la parte perdida va de más de 0 a 1.");
            }
        }
    }
}
