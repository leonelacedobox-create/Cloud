using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Validación de trades.json y rationing.json (0.0.56): los cinco oficios, uno por clase, con dotación
    /// inicial dentro del tope, plantilla no mayor que el tope y efectos sin estadísticas repetidas; factores
    /// que mejoran al crecer la plantilla (o empeoran, si la estadística es una avería); una intendencia con
    /// cupo, comidas ordenadas y el artículo de raciones en el catálogo; las tres órdenes de racionamiento con
    /// partes que bajan; los cuatro estados de ración, el último desde 0, con umbrales y rendimientos que bajan.
    /// </summary>
    internal static class RearPersonnelValidator
    {
        public const int TradeCount = 5;

        public const int OrderCount = 3;

        public const int StateCount = 4;

        public static void Validate(CatalogReader r, List<TradeDefinition> trades, List<RationingDefinition> rationing, ItemCatalog items)
        {
            if (trades.Count > 0)
            {
                var byTrade = new TradeDefinition[TradeCount];
                foreach (TradeDefinition t in trades)
                {
                    int i = (int)t.Trade;
                    if (i < 0 || i >= TradeCount) continue;
                    if (byTrade[i] != null) r.Error("trades.json [" + t.Id + "]: oficio repetido " + t.Trade + ".");
                    byTrade[i] = t;
                    if (t.Establishment > t.Max) r.Error("trades.json [" + t.Id + "]: la plantilla (" + t.Establishment + ") no puede pasar del tope (" + t.Max + ").");
                    if (t.Initial > t.Max) r.Error("trades.json [" + t.Id + "]: la dotación inicial (" + t.Initial + ") no puede pasar del tope (" + t.Max + ").");
                    var seen = new HashSet<string>();
                    for (int k = 0; k < t.Effects.Count; k++)
                    {
                        TradeEffect e = t.Effects[k];
                        if (!seen.Add(e.Stat)) r.Error("trades.json [" + t.Id + "]: estadística repetida '" + e.Stat + "'.");
                        if (e.Kind != TradeEffectKind.Factor) continue;
                        bool improves = e.AtZero <= 1 && e.AtMax >= 1;
                        bool worsens = e.AtZero >= 1 && e.AtMax <= 1;
                        if (!improves && !worsens) r.Error("trades.json [" + t.Id + "]: el efecto sobre '" + e.Stat + "' tiene que pasar por 1 con la plantilla justa (sin nadie " + e.AtZero + ", al tope " + e.AtMax + ").");
                    }
                }

                for (int i = 0; i < TradeCount; i++)
                {
                    if (byTrade[i] == null) r.Error("trades.json: falta el oficio " + (RearTrade)i + ".");
                }
            }

            if (rationing.Count == 0) return;
            RationingDefinition commissary = null;
            var orders = new RationingDefinition[OrderCount];
            var states = new RationingDefinition[StateCount];
            foreach (RationingDefinition d in rationing)
            {
                switch (d.Kind)
                {
                    case RationingKind.Commissary:
                        if (commissary != null) r.Error("rationing.json [" + d.Id + "]: intendencia repetida.");
                        commissary = d;
                        break;
                    case RationingKind.Order:
                        if (d.Level >= OrderCount) r.Error("rationing.json [" + d.Id + "]: orden de racionamiento fuera de escala (" + d.Level + ").");
                        else if (orders[d.Level] != null) r.Error("rationing.json [" + d.Id + "]: orden repetida en el escalón " + d.Level + ".");
                        else orders[d.Level] = d;
                        break;
                    case RationingKind.State:
                        if (d.Level >= StateCount) r.Error("rationing.json [" + d.Id + "]: estado de ración fuera de escala (" + d.Level + ").");
                        else if (states[d.Level] != null) r.Error("rationing.json [" + d.Id + "]: estado repetido en el escalón " + d.Level + ".");
                        else states[d.Level] = d;
                        break;
                }
            }

            if (commissary == null) r.Error("rationing.json: falta la intendencia (kind Commissary).");
            else
            {
                if (commissary.Meals.Count == 0) r.Error("rationing.json [" + commissary.Id + "]: la intendencia necesita al menos una comida.");
                for (int i = 1; i < commissary.Meals.Count; i++)
                {
                    if (commissary.Meals[i] <= commissary.Meals[i - 1]) r.Error("rationing.json [" + commissary.Id + "]: las comidas van en orden de hora y sin repetir.");
                }
            }

            if (items != null)
            {
                ItemId rations;
                if (!items.TryGet(ItemKeys.Rations, out rations)) r.Error("rationing.json: el catálogo de artículos no tiene '" + ItemKeys.Rations + "'.");
            }

            for (int i = 0; i < OrderCount; i++)
            {
                if (orders[i] == null)
                {
                    r.Error("rationing.json: falta la orden de racionamiento del escalón " + i + ".");
                    continue;
                }

                if (i == 0 && orders[i].Share < 1) r.Error("rationing.json [" + orders[i].Id + "]: la ración normal es completa (share 1).");
                if (i > 0 && orders[i - 1] != null && orders[i].Share >= orders[i - 1].Share) r.Error("rationing.json [" + orders[i].Id + "]: cada orden reparte menos que la anterior.");
            }

            for (int i = 0; i < StateCount; i++)
            {
                if (states[i] == null)
                {
                    r.Error("rationing.json: falta el estado de ración del escalón " + i + ".");
                    continue;
                }

                if (i == 0 && states[i].Efficiency < 1) r.Error("rationing.json [" + states[i].Id + "]: con ración completa el rendimiento es pleno (efficiency 1).");
                if (i == StateCount - 1 && states[i].From > 0) r.Error("rationing.json [" + states[i].Id + "]: el último estado rige desde 0.");
                if (i > 0 && states[i - 1] != null)
                {
                    if (states[i].From >= states[i - 1].From) r.Error("rationing.json [" + states[i].Id + "]: los umbrales bajan al empeorar el estado.");
                    if (states[i].Efficiency > states[i - 1].Efficiency) r.Error("rationing.json [" + states[i].Id + "]: el rendimiento no puede subir al empeorar el estado.");
                    if (states[i].Precedence < states[i - 1].Precedence) r.Error("rationing.json [" + states[i].Id + "]: la precedencia no puede bajar al empeorar el estado.");
                }
            }
        }
    }
}
