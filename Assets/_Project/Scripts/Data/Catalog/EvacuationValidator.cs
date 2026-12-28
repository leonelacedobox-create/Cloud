using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Validación de evacuation.json (0.0.54): cada plan saca el depósito o repliega escuadras (o las dos
    /// cosas); el depósito necesita capacidad de transporte y una reserva de munición por debajo del
    /// total; los escalones necesitan su intervalo; la retaguardia y la cesión solo con toda la guarnición
    /// en repliegue, y la cesión además con el depósito fuera y sin reserva que dejar; un plan no se
    /// ordena con el sector ya caído; material sin repetidos y autorización conocida.
    /// </summary>
    internal static class EvacuationValidator
    {
        public static void Validate(CatalogReader r, List<UnlockDefinition> unlocks, List<EvacuationPlanDefinition> plans)
        {
            var unlockIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (UnlockDefinition u in unlocks) unlockIds.Add(u.Id);
            foreach (EvacuationPlanDefinition p in plans)
            {
                string where = "evacuation.json [" + p.Id + "]: ";
                if (!p.Depot && p.Withdraw == EvacuationScope.None) r.Error(where + "el plan no saca el depósito ni repliega escuadras.");
                if (p.Depot && p.LiftKgPerHour <= 0) r.Error(where + "sacar el depósito exige capacidad de transporte (liftKgPerHour).");
                if (!p.Depot && (p.LiftKgPerHour > 0 || p.AmmoReserve > 0)) r.Error(where + "capacidad de transporte o reserva de munición sin sacar el depósito.");
                if (p.AmmoReserve >= 1) r.Error(where + "la reserva de combate (ammoReserve) deja algo que sacar: por debajo de 1.");
                if (p.Withdraw != EvacuationScope.None && p.EchelonMinutes < 5) r.Error(where + "los escalones salen cada 5 minutos como poco (echelonMinutes).");
                if (p.Withdraw == EvacuationScope.None && (p.EchelonMinutes > 0 || p.PressureLoss > 0)) r.Error(where + "escalones o bajas del repliegue sin escuadras que replegar.");
                if (p.Rearguard > 0 && p.Withdraw != EvacuationScope.All) r.Error(where + "la retaguardia solo cubre el repliegue de toda la guarnición.");
                if (p.Cede && p.Withdraw != EvacuationScope.All) r.Error(where + "un sector solo se cede con toda la guarnición en repliegue.");
                if (p.Cede && (!p.Depot || p.AmmoReserve > 0)) r.Error(where + "un sector se cede con el depósito fuera y sin reserva de combate que dejar.");
                if (p.PressureLoss < 0 || p.PressureLoss >= 1) r.Error(where + "las bajas del repliegue bajo presión (pressureLoss) van de 0 a menos de 1 por hombre.");
                if (p.MinStatus == SectorStatus.Fallen) r.Error(where + "un sector caído ya no se evacúa (minStatus).");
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
