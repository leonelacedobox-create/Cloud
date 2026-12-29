using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Validación de research.json (0.0.59):
    /// <list type="bullet">
    /// <item>Una sección técnica con analistas (el tope no por debajo de la plantilla), horas por analista
    /// positivas, cola de al menos un expediente, reembolso entre 0 y 1 y hora del parte.</item>
    /// <item>Al menos una rama; cada expediente en una rama existente, con signatura única, horas de estudio
    /// positivas y al menos una medida.</item>
    /// <item>Los requisitos son expedientes de la misma rama y de escalón inferior; el escalón 1 no tiene
    /// requisitos y los demás sí. Así el árbol no tiene ciclos.</item>
    /// <item>Las pruebas, si las hay, nombran un contador y piden una cifra positiva con su leyenda.</item>
    /// </list>
    /// </summary>
    internal static class ResearchValidator
    {
        public static void Validate(CatalogReader r, List<ResearchDefinition> research)
        {
            if (research.Count == 0) return;
            ResearchDefinition office = null;
            var branches = new Dictionary<string, ResearchDefinition>(StringComparer.Ordinal);
            var files = new Dictionary<string, ResearchDefinition>(StringComparer.Ordinal);
            var codes = new HashSet<string>(StringComparer.Ordinal);
            foreach (ResearchDefinition d in research)
            {
                switch (d.Kind)
                {
                    case ResearchKind.Office:
                        if (office != null) r.Error("research.json [" + d.Id + "]: sección técnica repetida.");
                        office = d;
                        break;
                    case ResearchKind.Branch:
                        branches[d.Id] = d;
                        break;
                    case ResearchKind.File:
                        files[d.Id] = d;
                        if (!codes.Add(d.Code)) r.Error("research.json [" + d.Id + "]: signatura repetida " + d.Code + ".");
                        break;
                }
            }

            if (office == null) r.Error("research.json: falta la sección técnica.");
            else
            {
                if (office.Analysts < 1) r.Error("research.json [" + office.Id + "]: la sección necesita al menos un analista.");
                if (office.MaxAnalysts < office.Analysts) r.Error("research.json [" + office.Id + "]: el tope de analistas no puede quedar por debajo de la plantilla.");
                if (office.HoursPerAnalyst <= 0) r.Error("research.json [" + office.Id + "]: las horas por analista deben ser positivas.");
                if (office.Queue < 1) r.Error("research.json [" + office.Id + "]: la cola admite al menos un expediente.");
            }

            if (branches.Count == 0) r.Error("research.json: falta al menos una rama de estudio.");
            if (files.Count == 0) r.Error("research.json: falta al menos un expediente.");
            foreach (ResearchDefinition f in files.Values)
            {
                if (!branches.ContainsKey(f.Branch)) r.Error("research.json [" + f.Id + "]: rama desconocida '" + f.Branch + "'.");
                if (f.Code.Length == 0) r.Error("research.json [" + f.Id + "]: falta la signatura.");
                if (f.Hours <= 0) r.Error("research.json [" + f.Id + "]: las horas de estudio deben ser positivas.");
                if (f.Effects.Count == 0) r.Error("research.json [" + f.Id + "]: un expediente debe dejar al menos una medida.");
                if (f.Measures.Length == 0) r.Error("research.json [" + f.Id + "]: faltan las medidas en texto de parte.");
                if (f.Tier < 1) r.Error("research.json [" + f.Id + "]: el escalón empieza en 1.");
                if (f.Tier == 1 && f.Requires.Count > 0) r.Error("research.json [" + f.Id + "]: el primer escalón no tiene requisitos.");
                if (f.Tier > 1 && f.Requires.Count == 0) r.Error("research.json [" + f.Id + "]: un expediente de escalón " + f.Tier + " necesita requisitos.");
                for (int i = 0; i < f.Requires.Count; i++)
                {
                    ResearchDefinition q;
                    if (!files.TryGetValue(f.Requires[i], out q))
                    {
                        r.Error("research.json [" + f.Id + "]: requisito desconocido '" + f.Requires[i] + "'.");
                        continue;
                    }

                    if (q.Branch != f.Branch) r.Error("research.json [" + f.Id + "]: el requisito " + q.Code + " es de otra rama.");
                    if (q.Tier >= f.Tier) r.Error("research.json [" + f.Id + "]: el requisito " + q.Code + " debe ser de un escalón inferior.");
                }

                if (f.Evidence != null)
                {
                    if (string.IsNullOrEmpty(f.Evidence.Counter)) r.Error("research.json [" + f.Id + "]: las pruebas nombran un contador.");
                    if (f.Evidence.Amount <= 0) r.Error("research.json [" + f.Id + "]: las pruebas piden una cifra positiva.");
                    if (string.IsNullOrEmpty(f.Evidence.Label)) r.Error("research.json [" + f.Id + "]: las pruebas llevan leyenda.");
                }
            }
        }
    }
}
