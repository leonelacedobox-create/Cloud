using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Validación de ranks.json y names.json (0.0.43): escala con grados distintos que empieza sin
    /// experiencia exigida y cuya experiencia de ascenso no baja con el grado, con algún empleo de
    /// mando accidental; relaciones de nombres de pila y de apellidos con al menos 20 nombres cada una,
    /// en mayúsculas y sin repetir. El empleo de plantilla de las plazas de jefe es de mando.
    /// </summary>
    internal static class PersonnelValidator
    {
        public const int MinNames = 20;

        public static void Validate(CatalogReader r, List<RankDefinition> ranks, List<NamePoolDefinition> names, List<SquadDefinition> squads)
        {
            if (ranks.Count == 0) r.Error("ranks.json: la escala de empleos está vacía.");
            bool command = false;
            for (int i = 0; i < ranks.Count; i++)
            {
                RankDefinition k = ranks[i];
                string where = "ranks.json [" + k.Id + "]: ";
                command |= k.Command;
                if (i == 0 && k.Experience > 0) r.Error(where + "el empleo más bajo no exige experiencia.");
                if (i > 0 && k.Grade == ranks[i - 1].Grade) r.Error(where + "grado repetido con " + ranks[i - 1].Id + ".");
                if (i > 0 && k.Experience < ranks[i - 1].Experience) r.Error(where + "exige menos experiencia que un empleo inferior.");
            }

            if (ranks.Count > 0 && !command) r.Error("ranks.json: ningún empleo puede asumir el mando accidental de una escuadra.");

            int given = 0, surnames = 0;
            foreach (NamePoolDefinition pool in names)
            {
                string where = "names.json [" + pool.Id + "]: ";
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (string n in pool.Names)
                {
                    if (!seen.Add(n)) r.Error(where + "nombre repetido '" + n + "'.");
                    if (n != n.ToUpperInvariant()) r.Error(where + "los nombres van en mayúsculas: '" + n + "'.");
                }

                if (pool.Kind == NamePoolKind.Given) given += pool.Names.Count;
                else surnames += pool.Names.Count;
            }

            if (given < MinNames) r.Error("names.json: hacen falta al menos " + MinNames + " nombres de pila (hay " + given + ").");
            if (surnames < MinNames) r.Error("names.json: hacen falta al menos " + MinNames + " apellidos (hay " + surnames + ").");

            foreach (SquadDefinition s in squads)
            {
                foreach (CrewSlotDefinition c in s.Crew)
                {
                    if (c.Role == CrewRole.Leader && c.Rank != null && !c.Rank.Command)
                        r.Error("squads.json [" + s.Id + "]: el empleo de plantilla del " + c.Name + " (" + c.Rank.Id + ") no tiene mando.");
                }
            }
        }
    }
}
