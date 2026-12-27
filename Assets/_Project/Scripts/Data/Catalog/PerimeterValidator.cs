using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Validación de perimeter.json (0.0.41): un perímetro por sector y todos los sectores con el
    /// suyo; flancos que cierran el anillo (el flanco derecho de A tiene a A por flanco izquierdo);
    /// al menos dos accesos con exposición que suma 1; identificadores únicos; cada acceso con alguna
    /// posición y al menos una posición de fuego construida en el sector; las posiciones por construir
    /// llevan material y horas, y las construidas no.
    /// </summary>
    internal static class PerimeterValidator
    {
        public static void Validate(CatalogReader r, List<UnlockDefinition> unlocks, List<SectorDefinition> sectors, List<PerimeterDefinition> perimeters)
        {
            if (perimeters.Count == 0) return;
            var unlockIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (UnlockDefinition u in unlocks) unlockIds.Add(u.Id);
            var bySector = new Dictionary<SectorDefinition, PerimeterDefinition>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (PerimeterDefinition p in perimeters)
            {
                string where = "perimeter.json [" + p.Id + "]: ";
                if (bySector.ContainsKey(p.Sector)) r.Error(where + "el sector " + p.Sector.Callsign + " ya tiene perímetro.");
                else bySector[p.Sector] = p;
                if (p.Left == p.Sector || p.Right == p.Sector) r.Error(where + "un sector no es flanco de sí mismo.");
                if (p.Left == p.Right) r.Error(where + "los flancos izquierdo y derecho deben ser sectores distintos.");
                if (p.Approaches.Count < 2) r.Error(where + "un perímetro exige al menos dos accesos.");
                double exposure = 0;
                foreach (ApproachDefinition a in p.Approaches)
                {
                    exposure += a.Exposure;
                    if (!ids.Add(a.Id)) r.Error(where + "identificador repetido '" + a.Id + "'.");
                    bool any = false;
                    foreach (FieldPositionDefinition pos in p.Positions) any |= pos.Approach == a;
                    if (!any) r.Error(where + "el acceso '" + a.Id + "' no tiene ninguna posición.");
                }

                if (Math.Abs(exposure - 1) > 0.001) r.Error(where + "la exposición de los accesos debe sumar 1 (suma " + exposure.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ").");
                bool fire = false;
                foreach (FieldPositionDefinition pos in p.Positions)
                {
                    string at = where + "posición '" + pos.Id + "': ";
                    if (!ids.Add(pos.Id)) r.Error(where + "identificador repetido '" + pos.Id + "'.");
                    if (pos.Built)
                    {
                        if (pos.Cost.Count > 0 || pos.BuildHours > 0) r.Error(at + "una posición construida no lleva material ni horas de construcción.");
                        if (pos.Role == FieldPositionRole.Fire) fire = true;
                    }
                    else
                    {
                        if (pos.Cost.Count == 0) r.Error(at + "una posición por construir exige material.");
                        if (pos.BuildHours <= 0) r.Error(at + "una posición por construir exige horas de construcción.");
                    }

                    if (pos.Unlock.Length > 0 && !unlockIds.Contains(pos.Unlock)) r.Error(at + "autorización desconocida '" + pos.Unlock + "'.");
                }

                if (!fire) r.Error(where + "el sector debe empezar con al menos una posición de fuego construida.");
            }

            foreach (SectorDefinition s in sectors)
            {
                if (!bySector.ContainsKey(s)) r.Error("perimeter.json: el sector " + s.Callsign + " no tiene perímetro.");
            }

            foreach (PerimeterDefinition p in perimeters)
            {
                PerimeterDefinition right;
                if (bySector.TryGetValue(p.Right, out right) && right.Left != p.Sector)
                {
                    r.Error("perimeter.json [" + p.Id + "]: su flanco derecho es " + p.Right.Callsign + ", cuyo flanco izquierdo no es " + p.Sector.Callsign + ".");
                }
            }
        }
    }
}
