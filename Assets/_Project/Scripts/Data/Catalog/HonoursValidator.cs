using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>Validación cruzada de honours.json (0.0.64).</summary>
    internal static class HonoursValidator
    {
        public const int MaxTiers = 5;

        public static void Validate(CatalogReader r, List<HonourDefinition> list)
        {
            HonourDefinition board = null;
            var abbrs = new HashSet<string>();
            var deeds = new HashSet<int>();
            var counters = new HashSet<string>();
            bool any = false;
            for (int i = 0; i < list.Count; i++)
            {
                HonourDefinition d = list[i];
                string at = "honours.json [" + d.Id + "]: ";
                any = true;
                switch (d.Kind)
                {
                    case HonourKind.Board:
                        if (board != null) r.Error(at + "junta de recompensas repetida.");
                        board = d;
                        Items.ItemId item;
                        if (r.Items == null || !r.Items.TryGet(d.Item, out item)) r.Error(at + "artículo desconocido '" + d.Item + "'.");
                        else if (!r.Items[item].PersistsOnRegroup) r.Error(at + "el artículo '" + d.Item + "' no se conserva en el repliegue.");
                        if (d.Roll < 1) r.Error(at + "el libro de honor necesita al menos una entrada.");
                        break;
                    case HonourKind.Medal:
                        if (d.Abbr.Length == 0) r.Error(at + "una condecoración necesita abreviatura.");
                        else if (!abbrs.Add(d.Abbr)) r.Error(at + "abreviatura repetida '" + d.Abbr + "'.");
                        bool rearDeed = d.Deed == HonourDeed.Service;
                        if (rearDeed != (d.Side == HonourSide.Rear)) r.Error(at + "el hecho no corresponde a quien se concede.");
                        if (!deeds.Add((int)d.Deed)) r.Error(at + "hecho repetido en otra condecoración.");
                        if (d.Automatic && d.Quota != 0) r.Error(at + "la condecoración por derecho no tiene cupo.");
                        if (!d.Automatic && d.Quota < 1) r.Error(at + "el cupo por campaña es de al menos una concesión.");
                        if ((d.Deed == HonourDeed.Engagements || d.Deed == HonourDeed.Service) && d.Threshold < 1) r.Error(at + "el umbral es de al menos uno.");
                        if (d.Morale < 0) r.Error(at + "la moral no puede ser negativa.");
                        break;
                    case HonourKind.Milestone:
                        if (d.Counter.Length == 0) r.Error(at + "un hito necesita contador.");
                        else if (d.Scope == MilestoneScope.Service && !counters.Add(d.Counter)) r.Error(at + "contador repetido en otro hito de servicio.");
                        if (d.Label.Length == 0) r.Error(at + "un hito necesita leyenda de lo que mide.");
                        if (d.Tiers.Count < 1 || d.Tiers.Count > MaxTiers) r.Error(at + "los grados van de 1 a " + MaxTiers + ".");
                        if (d.Scope == MilestoneScope.Campaign && d.Tiers.Count != 1) r.Error(at + "un hito de campaña tiene un solo grado.");
                        if (d.Scope == MilestoneScope.Service && d.Guard.Length > 0) r.Error(at + "solo los hitos de campaña llevan condición.");
                        if (d.Guard.Length > 0 && (d.GuardMax < 0 || d.GuardLabel.Length == 0)) r.Error(at + "la condición necesita un máximo no negativo y su leyenda.");
                        if (d.Effects.Count > 0 && d.Legend.Length == 0) r.Error(at + "los efectos necesitan leyenda.");
                        double last = 0;
                        for (int k = 0; k < d.Tiers.Count; k++)
                        {
                            HonourTier t = d.Tiers[k];
                            if (t.At <= last) r.Error(at + "cada grado exige una cifra mayor que el anterior.");
                            if (t.Reward < 0) r.Error(at + "el ingreso de un grado no puede ser negativo.");
                            last = t.At;
                        }

                        break;
                }
            }

            if (any && board == null) r.Error("honours.json: falta la junta de recompensas.");
        }
    }
}
