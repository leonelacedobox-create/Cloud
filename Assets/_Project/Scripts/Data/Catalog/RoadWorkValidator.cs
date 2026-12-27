using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Validación de roadworks.json (0.0.37):
    /// <list type="bullet">
    /// <item>cada vía secundaria tiene exactamente una obra de apertura y solo las secundarias se abren;</item>
    /// <item>como mucho un afirmado y unos puestos de control por ruta; no se afirma una autovía;</item>
    /// <item>las obras sobre una vía secundaria exigen, directa o indirectamente, su apertura;</item>
    /// <item>la obra previa existe y la cadena de obras previas no forma ciclos;</item>
    /// <item>toda obra entrega material y su autorización adicional existe.</item>
    /// </list>
    /// </summary>
    internal static class RoadWorkValidator
    {
        public static void Validate(CatalogReader r, List<UnlockDefinition> unlocks, List<RouteDefinition> routes, List<RoadWorkDefinition> works)
        {
            var unlockIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (UnlockDefinition u in unlocks) unlockIds.Add(u.Id);
            var byId = new Dictionary<string, RoadWorkDefinition>(StringComparer.Ordinal);
            foreach (RoadWorkDefinition w in works) byId[w.Id] = w;
            var opens = new Dictionary<string, RoadWorkDefinition>(StringComparer.Ordinal);
            var paves = new HashSet<string>(StringComparer.Ordinal);
            var forts = new HashSet<string>(StringComparer.Ordinal);
            foreach (RoadWorkDefinition w in works)
            {
                string where = "roadworks.json [" + w.Id + "]: ";
                if (w.Cost.IsEmpty) r.Error(where + "la obra exige material.");
                if (w.Unlock.Length > 0 && !unlockIds.Contains(w.Unlock)) r.Error(where + "autorización desconocida '" + w.Unlock + "'.");
                if (w.RequiresId.Length > 0)
                {
                    RoadWorkDefinition previous;
                    if (w.RequiresId == w.Id) r.Error(where + "la obra no puede exigirse a sí misma.");
                    else if (!byId.TryGetValue(w.RequiresId, out previous)) r.Error(where + "obra previa desconocida '" + w.RequiresId + "'.");
                    else w.Requires = previous;
                }

                switch (w.Kind)
                {
                    case RoadWorkKind.Open:
                        if (!w.Route.Secondary) r.Error(where + "solo se abren vías secundarias ('" + w.Route.Id + "' es de la red principal).");
                        else if (opens.ContainsKey(w.Route.Id)) r.Error(where + "la vía '" + w.Route.Id + "' ya tiene obra de apertura.");
                        else opens[w.Route.Id] = w;
                        break;
                    case RoadWorkKind.Pave:
                        if (w.Route.Road == RoadClass.Highway) r.Error(where + "una autovía no admite afirmado.");
                        if (!paves.Add(w.Route.Id)) r.Error(where + "la ruta '" + w.Route.Id + "' ya tiene obra de afirmado.");
                        break;
                    default:
                        if (!forts.Add(w.Route.Id)) r.Error(where + "la ruta '" + w.Route.Id + "' ya tiene puestos de control.");
                        break;
                }
            }

            foreach (RouteDefinition route in routes)
            {
                if (route.Secondary && !opens.ContainsKey(route.Id)) r.Error("routes.json [" + route.Id + "]: vía secundaria sin obra de apertura en roadworks.json.");
            }

            foreach (RoadWorkDefinition w in works)
            {
                string where = "roadworks.json [" + w.Id + "]: ";
                // Cadena de obras previas: sin ciclos y, sobre una vía secundaria, pasando por su apertura.
                var seen = new HashSet<string>(StringComparer.Ordinal) { w.Id };
                bool opened = w.Kind == RoadWorkKind.Open || !w.Route.Secondary;
                RoadWorkDefinition at = w.Requires;
                while (at != null)
                {
                    if (!seen.Add(at.Id))
                    {
                        r.Error(where + "la cadena de obras previas forma un ciclo.");
                        break;
                    }

                    if (at.Kind == RoadWorkKind.Open && at.Route == w.Route) opened = true;
                    at = at.Requires;
                }

                if (!opened) r.Error(where + "una obra sobre la vía secundaria '" + w.Route.Id + "' exige antes su apertura.");
            }
        }
    }
}
