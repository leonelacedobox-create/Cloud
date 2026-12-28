using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Validación de recovery.json (0.0.47) y de la infestación del estado caído de sectorstatus.json:
    /// con planes de recaptura, el sector caído se infesta (infectados al caer, por hora y tope, con el
    /// tope por encima de los iniciales). Cada plan: escuadras mínimas que no pasan de las máximas,
    /// bajas del rechazo no menores que las del éxito,
    /// control de vuelta por debajo del pleno, consolidación completa (horas y ritmo, o ninguna de las
    /// dos), rechazo que bate algo sin acabar con la infestación, material sin repetidos y autorización
    /// conocida.
    /// </summary>
    internal static class RecoveryValidator
    {
        public static void Validate(CatalogReader r, List<UnlockDefinition> unlocks, List<SectorStatusDefinition> statuses, List<RecoveryPlanDefinition> plans)
        {
            if (plans.Count == 0) return;
            SectorStatusDefinition fallen = null;
            foreach (SectorStatusDefinition s in statuses) if (s.Status == SectorStatus.Fallen) fallen = s;
            if (fallen != null)
            {
                string where = "sectorstatus.json [" + fallen.Id + "]: ";
                if (fallen.InfestStart <= 0) r.Error(where + "un sector caído queda ocupado: hace falta la infestación inicial (infestStart).");
                if (fallen.InfestPerHour <= 0) r.Error(where + "la infestación de un sector caído crece con las horas (infestPerHour).");
                if (fallen.InfestCap < fallen.InfestStart) r.Error(where + "el tope de la infestación (infestCap) no puede quedar por debajo de la inicial.");
            }

            var unlockIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (UnlockDefinition u in unlocks) unlockIds.Add(u.Id);
            foreach (RecoveryPlanDefinition p in plans)
            {
                string where = "recovery.json [" + p.Id + "]: ";
                if (p.MinSquads > p.MaxSquads) r.Error(where + "las escuadras mínimas superan las máximas.");
                if (p.FailLoss < p.SuccessLoss) r.Error(where + "un asalto rechazado no cuesta menos bajas que uno con éxito.");
                if (p.Control >= 100) r.Error(where + "un sector recuperado no vuelve con el control completo del interior.");
                if ((p.ConsolidateHours > 0) != (p.ConsolidatePerHour > 0)) r.Error(where + "la consolidación necesita horas y ritmo (consolidateHours y consolidatePerHour), o ninguno.");
                if (p.Shield > 0 && p.ConsolidateHours <= 0) r.Error(where + "la contención (shield) solo actúa durante la consolidación: el plan no consolida.");
                if (p.Repulse <= 0 || p.MaxRepulse <= 0 || p.MaxRepulse >= 1) r.Error(where + "un asalto rechazado bate parte de la infestación sin acabar con ella (repulse, maxRepulse).");
                if (p.Unlock.Length > 0 && !unlockIds.Contains(p.Unlock)) r.Error(where + "autorización desconocida '" + p.Unlock + "'.");
                var seen = new HashSet<int>();
                for (int k = 0; k < p.Cost.Count; k++)
                {
                    if (!seen.Add(p.Cost[k].Item.Index)) r.Error(where + "artículo repetido en el material del plan.");
                    if (p.Cost[k].Amount <= 0) r.Error(where + "cantidad nula en el material del plan.");
                }
            }
        }
    }
}
