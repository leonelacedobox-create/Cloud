using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Validación de radio.json (0.0.39): una estación fija como mucho por nodo y siempre la de Base
    /// Central; los repetidores llevan material y horas de instalación y de reparación, y las
    /// estaciones fijas no; autorizaciones conocidas.
    /// </summary>
    internal static class RadioValidator
    {
        public static void Validate(CatalogReader r, List<UnlockDefinition> unlocks, List<RadioSiteDefinition> sites)
        {
            var unlockIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (UnlockDefinition u in unlocks) unlockIds.Add(u.Id);
            var nodes = new Dictionary<RouteNodeDefinition, string>();
            bool baseStation = false;
            foreach (RadioSiteDefinition s in sites)
            {
                string where = "radio.json [" + s.Id + "]: ";
                if (s.Kind == RadioSiteKind.Station)
                {
                    if (s.Node == null)
                    {
                        r.Error(where + "una estación fija exige su nodo.");
                        continue;
                    }

                    string other;
                    if (nodes.TryGetValue(s.Node, out other)) r.Error(where + "el nodo " + s.Node.Callsign + " ya tiene la estación '" + other + "'.");
                    else nodes[s.Node] = s.Id;
                    if (s.Node.Kind == RouteNodeKind.Base) baseStation = true;
                    if (s.Cost.Count > 0 || s.InstallHours > 0) r.Error(where + "una estación fija no se instala: sin material ni horas de instalación.");
                }
                else
                {
                    if (s.Node != null) r.Error(where + "un repetidor de campaña no va en un nodo: se sitúa con x e y.");
                    if (s.Cost.Count == 0) r.Error(where + "un repetidor exige material de instalación.");
                    if (s.InstallHours <= 0) r.Error(where + "un repetidor exige horas de instalación.");
                    if (s.RepairHours <= 0) r.Error(where + "un repetidor exige horas de reparación.");
                }

                if (s.Unlock.Length > 0 && !unlockIds.Contains(s.Unlock)) r.Error(where + "autorización desconocida '" + s.Unlock + "'.");
            }

            if (sites.Count > 0 && !baseStation) r.Error("radio.json: falta la estación directora de Base Central.");
        }
    }
}
