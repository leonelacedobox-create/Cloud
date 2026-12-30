using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Validación de prestige.json (0.0.60):
    /// <list type="bullet">
    /// <item>Un solo repliegue estratégico, con un ítem existente que se conserve en cada repliegue, al menos una
    /// jornada y un expediente de mínimo, plazo de confirmación de al menos 10 minutos, tope de bonificación, hoja de servicios de al menos una campaña y
    /// efectos por expediente con su texto de parte.</item>
    /// <item>Al menos un mérito; cada uno con contador, unidad positiva, peso no nulo, tope positivo y leyenda, y
    /// algún mérito de peso positivo para que la valoración pueda alcanzar el mínimo.</item>
    /// </list>
    /// </summary>
    internal static class PrestigeValidator
    {
        public static void Validate(CatalogReader r, List<PrestigeDefinition> entries)
        {
            if (entries.Count == 0) return;
            PrestigeDefinition regroup = null;
            int merits = 0, positive = 0;
            var counters = new HashSet<string>(StringComparer.Ordinal);
            foreach (PrestigeDefinition d in entries)
            {
                if (d.Kind == PrestigeKind.Regroup)
                {
                    if (regroup != null) r.Error("prestige.json [" + d.Id + "]: repliegue estratégico repetido.");
                    regroup = d;
                    continue;
                }

                merits++;
                if (string.IsNullOrEmpty(d.Counter)) r.Error("prestige.json [" + d.Id + "]: el mérito nombra un contador.");
                else if (!counters.Add(d.Counter)) r.Error("prestige.json [" + d.Id + "]: contador repetido en otro mérito '" + d.Counter + "'.");
                if (d.Per <= 0) r.Error("prestige.json [" + d.Id + "]: la unidad del mérito debe ser positiva.");
                if (d.Weight == 0) r.Error("prestige.json [" + d.Id + "]: el peso del mérito no puede ser nulo.");
                if (d.Cap <= 0) r.Error("prestige.json [" + d.Id + "]: el tope del mérito debe ser positivo.");
                if (d.Label.Length == 0) r.Error("prestige.json [" + d.Id + "]: el mérito lleva leyenda.");
                if (d.Weight > 0) positive++;
            }

            if (regroup == null)
            {
                r.Error("prestige.json: falta el repliegue estratégico.");
                return;
            }

            ItemId item;
            if (r.Items == null || !r.Items.TryGet(regroup.Item, out item)) r.Error("prestige.json [" + regroup.Id + "]: ítem desconocido '" + regroup.Item + "'.");
            else if (!r.Items[item].PersistsOnRegroup) r.Error("prestige.json [" + regroup.Id + "]: el ítem '" + regroup.Item + "' no se conserva en el repliegue.");
            if (regroup.MinDays < 1) r.Error("prestige.json [" + regroup.Id + "]: el repliegue exige al menos una jornada.");
            if (regroup.MinDossiers < 1) r.Error("prestige.json [" + regroup.Id + "]: el repliegue exige al menos un expediente de valoración.");
            if (regroup.BonusCap < 1) r.Error("prestige.json [" + regroup.Id + "]: el tope de la bonificación debe ser positivo.");
            if (regroup.Records < 1) r.Error("prestige.json [" + regroup.Id + "]: la hoja de servicios guarda al menos una campaña.");
            if (regroup.Window < 10) r.Error("prestige.json [" + regroup.Id + "]: el plazo de confirmación es de al menos 10 minutos.");
            if (regroup.Effects.Count == 0) r.Error("prestige.json [" + regroup.Id + "]: los expedientes en archivo deben tener algún efecto.");
            if (regroup.Measures.Length == 0) r.Error("prestige.json [" + regroup.Id + "]: faltan los efectos en texto de parte.");
            if (merits == 0) r.Error("prestige.json: falta al menos un mérito.");
            else if (positive == 0) r.Error("prestige.json: ningún mérito suma expedientes.");
        }
    }
}
