using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Validación de holdgrades.json y exploitation.json (0.0.51): los tres grados de sostenimiento, uno
    /// por clase, el inicial desde 0 horas, con horas y parte de la bonificación que suben y el último a
    /// la bonificación entera; los tres niveles de explotación, el ordinario neutro, el restringido con
    /// menos bonificación y sin más atracción, el intensivo con más bonificación y sin menos atracción; y
    /// la parte de la bonificación de cada estado de sector, entera en VERDE, nula en CAÍDO y que no sube
    /// al empeorar.
    /// </summary>
    internal static class StrategicValidator
    {
        public static void Validate(CatalogReader r, List<HoldGradeDefinition> grades, List<ExploitationDefinition> levels, List<SectorStatusDefinition> statuses)
        {
            Grades(r, grades);
            Levels(r, levels);
            Statuses(r, statuses);
        }

        private static void Grades(CatalogReader r, List<HoldGradeDefinition> grades)
        {
            if (grades.Count == 0) return;
            var byGrade = new HoldGradeDefinition[3];
            foreach (HoldGradeDefinition g in grades)
            {
                int i = (int)g.Grade;
                if (i < 0 || i >= byGrade.Length) continue;
                if (byGrade[i] != null) r.Error("holdgrades.json [" + g.Id + "]: grado repetido " + g.Grade + ".");
                byGrade[i] = g;
            }

            for (int i = 0; i < byGrade.Length; i++)
            {
                if (byGrade[i] == null)
                {
                    r.Error("holdgrades.json: falta el grado " + (HoldGrade)i + ".");
                    return;
                }
            }

            if (byGrade[0].Hours > 1e-9) r.Error("holdgrades.json [" + byGrade[0].Id + "]: el grado inicial rige desde 0 horas.");
            for (int i = 1; i < byGrade.Length; i++)
            {
                HoldGradeDefinition better = byGrade[i], worse = byGrade[i - 1];
                string where = "holdgrades.json [" + better.Id + "]: ";
                if (better.Hours <= worse.Hours) r.Error(where + "las horas tienen que quedar por encima de las de " + worse.Name + ".");
                if (better.Factor <= worse.Factor) r.Error(where + "la bonificación tiene que quedar por encima de la de " + worse.Name + ".");
                if (better.Precedence < worse.Precedence) r.Error(where + "un grado mejor no se da con menos precedencia que " + worse.Name + ".");
            }

            HoldGradeDefinition last = byGrade[byGrade.Length - 1];
            if (last.Factor < 1 - 1e-9) r.Error("holdgrades.json [" + last.Id + "]: el último grado da la bonificación entera.");
        }

        private static void Levels(CatalogReader r, List<ExploitationDefinition> levels)
        {
            if (levels.Count == 0) return;
            var byLevel = new ExploitationDefinition[3];
            foreach (ExploitationDefinition l in levels)
            {
                int i = (int)l.Level;
                if (i < 0 || i >= byLevel.Length) continue;
                if (byLevel[i] != null) r.Error("exploitation.json [" + l.Id + "]: nivel repetido " + l.Level + ".");
                byLevel[i] = l;
            }

            for (int i = 0; i < byLevel.Length; i++)
            {
                if (byLevel[i] == null)
                {
                    r.Error("exploitation.json: falta el nivel " + (ExploitationLevel)i + ".");
                    return;
                }
            }

            ExploitationDefinition restricted = byLevel[0], normal = byLevel[1], intensive = byLevel[2];
            if (System.Math.Abs(normal.Bonus - 1) > 1e-9 || System.Math.Abs(normal.Attraction - 1) > 1e-9)
                r.Error("exploitation.json [" + normal.Id + "]: la explotación ordinaria no cambia bonificación ni atracción.");
            if (normal.WorstStatus != SectorStatus.Red) r.Error("exploitation.json [" + normal.Id + "]: la explotación ordinaria rige en cualquier estado del sector sostenido.");
            if (restricted.Bonus >= 1 - 1e-9) r.Error("exploitation.json [" + restricted.Id + "]: la explotación restringida da menos bonificación.");
            if (restricted.Attraction > 1 + 1e-9) r.Error("exploitation.json [" + restricted.Id + "]: la explotación restringida no atrae más infectados.");
            if (intensive.Bonus <= 1 + 1e-9) r.Error("exploitation.json [" + intensive.Id + "]: la explotación intensiva da más bonificación.");
            if (intensive.Attraction < 1 - 1e-9) r.Error("exploitation.json [" + intensive.Id + "]: la explotación intensiva no atrae menos infectados.");
            for (int i = 0; i < byLevel.Length; i++)
            {
                if (byLevel[i].WorstStatus == SectorStatus.Fallen) r.Error("exploitation.json [" + byLevel[i].Id + "]: un sector caído no se explota.");
            }
        }

        private static void Statuses(CatalogReader r, List<SectorStatusDefinition> statuses)
        {
            if (statuses.Count == 0) return;
            var byStatus = new SectorStatusDefinition[4];
            foreach (SectorStatusDefinition s in statuses)
            {
                int i = (int)s.Status;
                if (i >= 0 && i < byStatus.Length && byStatus[i] == null) byStatus[i] = s;
            }

            if (byStatus[0] != null && byStatus[0].Hold < 1 - 1e-9) r.Error("sectorstatus.json [" + byStatus[0].Id + "]: el sector en VERDE da la bonificación entera.");
            if (byStatus[3] != null && byStatus[3].Hold > 1e-9) r.Error("sectorstatus.json [" + byStatus[3].Id + "]: el sector caído no da bonificación.");
            for (int i = 1; i < byStatus.Length; i++)
            {
                if (byStatus[i] == null || byStatus[i - 1] == null) continue;
                if (byStatus[i].Hold > byStatus[i - 1].Hold + 1e-9) r.Error("sectorstatus.json [" + byStatus[i].Id + "]: un estado peor no da más bonificación que " + byStatus[i - 1].Name + ".");
            }
        }
    }
}
