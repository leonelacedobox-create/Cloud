using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Catalog
{
    /// <summary>Coherencia de contracts.json (0.0.69).</summary>
    internal static class ContractValidator
    {
        public const int MaxSlots = 4;

        public const int MaxOffers = 6;

        public static void Validate(CatalogReader r, List<ContractDefinition> list, List<UnlockDefinition> unlocks)
        {
            var unlockIds = new HashSet<string>();
            for (int i = 0; unlocks != null && i < unlocks.Count; i++) unlockIds.Add(unlocks[i].Id);
            ContractDefinition office = null;
            var abbrs = new HashSet<string>();
            int contracts = 0;
            for (int i = 0; i < list.Count; i++)
            {
                ContractDefinition d = list[i];
                string at = "contracts.json [" + d.Id + "]: ";
                if (d.Kind == ContractKind.Office)
                {
                    if (office != null) r.Error(at + "enlace del Alto Mando repetido.");
                    office = d;
                    if (d.Slots < 1 || d.Slots > MaxSlots) r.Error(at + "las plazas de contrato en curso van de 1 a " + MaxSlots + ".");
                    if (d.Offers < 1 || d.Offers + d.CreditSteps.Count > MaxOffers) r.Error(at + "las ofertas por pliego, con las del crédito, van de 1 a " + MaxOffers + ".");
                    if (d.StartCredit < 0 || d.StartCredit > 100) r.Error(at + "el crédito inicial va de 0 a 100.");
                    for (int k = 0; k < d.CreditSteps.Count; k++)
                    {
                        if (d.CreditSteps[k] <= 0 || d.CreditSteps[k] > 100) r.Error(at + "los escalones de crédito van de 1 a 100.");
                        if (k > 0 && d.CreditSteps[k] <= d.CreditSteps[k - 1]) r.Error(at + "los escalones de crédito deben ser crecientes.");
                    }

                    if (d.MaxReward < 1) r.Error(at + "el tope del factor de recompensa no puede ser menor que 1.");
                    continue;
                }

                contracts++;
                if (d.Abbr.Length == 0) r.Error(at + "un contrato necesita abreviatura.");
                else if (!abbrs.Add(d.Abbr)) r.Error(at + "abreviatura repetida '" + d.Abbr + "'.");
                if (d.Label.Length == 0) r.Error(at + "falta el rótulo de la cantidad.");
                if (d.Goal == ContractGoal.Deliver)
                {
                    if (!d.Item.IsValid) r.Error(at + "un contrato de entrega necesita el ítem que se entrega.");
                    if (d.Counter.Length > 0) r.Error(at + "un contrato de entrega no mide contadores.");
                    if (d.Amount <= 0) r.Error(at + "la cantidad a entregar debe ser positiva.");
                }
                else
                {
                    if (d.Counter.Length == 0) r.Error(at + "un contrato de cifra o de límite necesita su contador.");
                    if (d.Item.IsValid) r.Error(at + "solo los contratos de entrega llevan ítem.");
                    if (d.Goal == ContractGoal.Reach && d.Amount <= 0) r.Error(at + "la cifra a alcanzar debe ser positiva.");
                    if (d.Goal == ContractGoal.Limit && d.Growth > 0) r.Error(at + "un límite no crece con las jornadas.");
                }

                if (d.MaxScale < 1) r.Error(at + "el tope de crecimiento no puede ser menor que 1.");
                if (d.Reward.IsEmpty && d.Effects.Count == 0) r.Error(at + "un contrato necesita recompensa en Base Central o medidas al cumplirse.");
                if (d.Credit <= 0) r.Error(at + "cumplir un contrato debe sumar crédito.");
                if (d.Penalty <= 0) r.Error(at + "incumplir un contrato debe restar crédito.");
                if (d.Effects.Count > 0 && (d.EffectHours <= 0 || d.Legend.Length == 0)) r.Error(at + "las medidas al cumplir necesitan horas y leyenda.");
                if (d.Effects.Count == 0 && d.EffectHours > 0) r.Error(at + "horas de medida sin medidas.");
                if (d.FailEffects.Count > 0 && (d.FailHours <= 0 || d.FailLegend.Length == 0)) r.Error(at + "las medidas al incumplir necesitan horas y leyenda.");
                if (d.FailEffects.Count == 0 && d.FailHours > 0) r.Error(at + "horas de penalización sin medidas.");
                if (d.Unlock.Length > 0 && !unlockIds.Contains(d.Unlock)) r.Error(at + "autorización desconocida '" + d.Unlock + "'.");
            }

            if (list.Count == 0) return;
            if (office == null) r.Error("contracts.json: falta el enlace del Alto Mando.");
            else if (contracts < office.Offers + office.CreditSteps.Count + office.Slots) r.Error("contracts.json: no hay contratos para llenar el pliego más lleno con las plazas ocupadas.");
        }
    }
}
