using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>Coherencia de staff.json (0.0.70).</summary>
    internal static class StaffValidator
    {
        public static void Validate(CatalogReader r, List<StaffDefinition> list)
        {
            StaffDefinition office = null;
            var areas = new HashSet<StaffArea>();
            var abbrs = new HashSet<string>();
            for (int i = 0; i < list.Count; i++)
            {
                StaffDefinition d = list[i];
                string at = "staff.json [" + d.Id + "]: ";
                if (d.Kind == StaffKind.Office)
                {
                    if (office != null) r.Error(at + "Jefatura de Estado Mayor repetida.");
                    office = d;
                    if (d.DeclineHours < 1) r.Error(at + "una propuesta denegada debe esperar al menos 1 hora para repetirse.");
                    if (d.ContractMargin < 1) r.Error(at + "el margen de los contratos no puede ser menor que 1.");
                    if (d.RegroupRatio <= 0 || d.RegroupRatio > 1) r.Error(at + "la razón de la asesoría de repliegue va de 0 a 1.");
                    if (d.SeriesDays < 2) r.Error(at + "la serie del parte necesita al menos 2 días.");
                    if (d.ReviewMinute == d.ReportMinute % 60) r.Error(at + "la revisión y el parte no pueden caer en el mismo minuto de la hora.");
                    continue;
                }

                if (!areas.Add(d.Area)) r.Error(at + "competencia repetida '" + d.Area + "'.");
                if (d.Abbr.Length == 0) r.Error(at + "una competencia necesita abreviatura.");
                else if (!abbrs.Add(d.Abbr)) r.Error(at + "abreviatura repetida '" + d.Abbr + "'.");
                if (d.Description.Length == 0) r.Error(at + "falta la descripción de la competencia.");
            }

            if (office == null) r.Error("staff.json: falta la Jefatura de Estado Mayor.");
            foreach (StaffArea a in System.Enum.GetValues(typeof(StaffArea)))
            {
                if (!areas.Contains(a)) r.Error("staff.json: falta la competencia " + a + ".");
            }
        }
    }
}
