using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>Validación cruzada de recon.json (0.0.67).</summary>
    internal static class ReconValidator
    {
        public const int MaxTeams = 6;

        public static void Validate(CatalogReader r, List<ReconDefinition> list, List<UnlockDefinition> unlocks)
        {
            var unlockIds = new HashSet<string>();
            for (int i = 0; unlocks != null && i < unlocks.Count; i++) unlockIds.Add(unlocks[i].Id);
            ReconDefinition section = null;
            var abbrs = new HashSet<string>();
            int missions = 0;
            for (int i = 0; i < list.Count; i++)
            {
                ReconDefinition d = list[i];
                string at = "recon.json [" + d.Id + "]: ";
                if (d.Unlock.Length > 0 && !unlockIds.Contains(d.Unlock)) r.Error(at + "autorización desconocida '" + d.Unlock + "'.");
                if (d.Kind == ReconKind.Section)
                {
                    if (section != null) r.Error(at + "sección de reconocimiento repetida.");
                    section = d;
                    if (d.Teams < 1 || d.Teams > MaxTeams) r.Error(at + "los equipos de plantilla van de 1 a " + MaxTeams + ".");
                    if (d.MinMen < 1 || d.MinMen > d.Men) r.Error(at + "el mínimo para salir va de 1 a los hombres del equipo.");
                    if (d.Validity < 1) r.Error(at + "la información necesita horas de vigencia.");
                    continue;
                }

                missions++;
                if (d.Abbr.Length == 0) r.Error(at + "una misión necesita abreviatura.");
                else if (!abbrs.Add(d.Abbr)) r.Error(at + "abreviatura repetida '" + d.Abbr + "'.");
                if (d.WoundsMax < d.WoundsMin) r.Error(at + "las bajas máximas no pueden ser menos que las mínimas.");
                if (d.Coverage == ReconCoverage.All && d.Team) r.Error(at + "una misión sobre todo el frente no lleva equipo.");
                if (d.Coverage == ReconCoverage.Wide && d.Spill <= 0) r.Error(at + "el alcance amplio necesita parte para los vecinos.");
                if (d.Coverage != ReconCoverage.Wide && d.Spill > 0) r.Error(at + "solo el alcance amplio da parte a los vecinos.");
                if (!d.Team && d.Risk > 0) r.Error(at + "una misión sin equipo no tiene riesgo de contacto.");
                if (d.Risk > 0 && d.WoundsMax == 0) r.Error(at + "el riesgo de contacto necesita bajas posibles.");
                if (!d.Team && d.Cooldown == 0) r.Error(at + "una misión sin equipo necesita enfriamiento.");
                if (d.Continuous && d.Hours < 2) r.Error(at + "la observación continua dura al menos 2 h.");
            }

            if (missions > 0 && section == null) r.Error("recon.json: misiones sin sección de reconocimiento.");
        }
    }
}
