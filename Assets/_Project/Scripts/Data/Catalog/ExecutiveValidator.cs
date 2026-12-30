using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>Validación cruzada de executive.json (0.0.65).</summary>
    internal static class ExecutiveValidator
    {
        public const int MaxSlots = 6;

        public const int MaxGroup = 3;

        public static void Validate(CatalogReader r, List<ExecutiveOrderDefinition> list, List<UnlockDefinition> unlocks)
        {
            var unlockIds = new HashSet<string>();
            for (int i = 0; unlocks != null && i < unlocks.Count; i++) unlockIds.Add(unlocks[i].Id);
            ExecutiveOrderDefinition cabinet = null;
            var abbrs = new HashSet<string>();
            var groups = new Dictionary<string, int>();
            int orders = 0;
            for (int i = 0; i < list.Count; i++)
            {
                ExecutiveOrderDefinition d = list[i];
                string at = "executive.json [" + d.Id + "]: ";
                if (d.Kind == ExecutiveKind.Cabinet)
                {
                    if (cabinet != null) r.Error(at + "gabinete del mando repetido.");
                    cabinet = d;
                    if (d.Slots < 1 || d.Slots > MaxSlots) r.Error(at + "las plazas de orden simultánea van de 1 a " + MaxSlots + ".");
                    continue;
                }

                orders++;
                if (d.Abbr.Length == 0) r.Error(at + "una orden ejecutiva necesita abreviatura.");
                else if (!abbrs.Add(d.Abbr)) r.Error(at + "abreviatura repetida '" + d.Abbr + "'.");
                if (d.Effects.Count == 0) r.Error(at + "una orden ejecutiva necesita al menos una medida.");
                if (d.Legend.Length == 0) r.Error(at + "falta la leyenda de las medidas.");
                if ((d.Aftermath > 0) != (d.AfterEffects.Count > 0)) r.Error(at + "la secuela necesita duración y efectos a la vez.");
                if (d.AfterEffects.Count > 0 && d.AfterLegend.Length == 0) r.Error(at + "falta la leyenda de la secuela.");
                if (d.Aftermath > d.Cooldown) r.Error(at + "la secuela no puede durar más que el enfriamiento.");
                if (d.Unlock.Length > 0 && !unlockIds.Contains(d.Unlock)) r.Error(at + "autorización desconocida '" + d.Unlock + "'.");
                if (d.Group.Length > 0)
                {
                    int n;
                    groups.TryGetValue(d.Group, out n);
                    groups[d.Group] = n + 1;
                    if (n + 1 > MaxGroup) r.Error(at + "más de " + MaxGroup + " órdenes en el grupo '" + d.Group + "'.");
                }
            }

            if (orders > 0 && cabinet == null) r.Error("executive.json: órdenes ejecutivas sin gabinete del mando.");
            foreach (KeyValuePair<string, int> g in groups)
            {
                if (g.Value < 2) r.Error("executive.json: el grupo de exclusión '" + g.Key + "' tiene una sola orden.");
            }
        }
    }
}
