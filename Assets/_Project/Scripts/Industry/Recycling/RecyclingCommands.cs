using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Lines;

namespace Retaguardia.Industry.Recycling
{
    /// <summary>Acepta o suspende la recepción de remesas de vainas servidas del frente.</summary>
    public sealed class SetCasingReturnCommand : ISimCommand
    {
        public SetCasingReturnCommand(bool accept)
        {
            Accept = accept;
        }

        public bool Accept { get; }

        public string Name => Accept ? "RECEPCIÓN DE REMESAS DE VAINAS" : "SUSPENSIÓN DE REMESAS DE VAINAS";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            RecyclingState state = context.Services.Get<RecyclingState>();
            if (!LineOrders.IsUnlocked(context, RecyclingState.Unlock))
            {
                Status = LineOrderStatus.Locked;
                context.Log.Routine(LogChannel.Logistics, CasingReturnSystem.RecoveryCallsign, "ORDEN DENEGADA: PROGRAMA DE RECUPERACIÓN DE VAINAS PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO");
                return;
            }

            if (state.Accepting == Accept)
            {
                Status = LineOrderStatus.NoChange;
                return;
            }

            state.Accepting = Accept;
            Status = LineOrderStatus.Done;
            context.Log.Priority(LogChannel.Logistics, CasingReturnSystem.RecoveryCallsign, Accept
                ? "BASE CENTRAL REANUDA LA RECEPCIÓN DE REMESAS DE VAINAS SERVIDAS. PRÓXIMA REMESA EN " + Minutes(state.NextRemesaIn)
                : "BASE CENTRAL SUSPENDE LA RECEPCIÓN DE REMESAS DE VAINAS SERVIDAS. EL FRENTE RETIENE LA RECOGIDA");
        }

        public static string Minutes(double seconds)
        {
            int minutes = (int)System.Math.Ceiling(seconds - 1e-9);
            return (minutes / 60) + " H " + (minutes % 60).ToString("00") + " MIN";
        }

        /// <summary>El mismo texto que <see cref="Minutes"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.85).</summary>
        public static TextComposer AddMinutes(TextComposer into, double seconds)
        {
            int minutes = (int)System.Math.Ceiling(seconds - 1e-9);
            return into.Add(minutes / 60).Add(" H ").Add(minutes % 60, "00").Add(" MIN");
        }
    }

    /// <summary>Contabilidad de reciclaje en las entregas de producción.</summary>
    internal static class RecyclingLedger
    {
        /// <summary>Cuenta vainas recalibradas y latón recuperado de una entrega de receta con material del frente.</summary>
        public static void Delivered(SimulationContext context, EconomyState economy, RecipeDefinition recipe, ItemId item, double accepted)
        {
            if (recipe == null || !recipe.UsesSalvage || accepted <= 0) return;
            ItemDefinition def = economy.Catalog[item];
            if (def.Category == ItemCategory.Component)
            {
                context.Counters.Add(ProductionCounters.Reconditioned, accepted);
                context.Counters.Add(ProductionCounters.BrassRecovered, accepted * def.UnitMassKg);
            }
            else if (def.Id == ItemKeys.Brass)
            {
                context.Counters.Add(ProductionCounters.BrassRecovered, accepted);
            }
        }

        /// <summary>
        /// Cartuchos rechazados en banco de pruebas: con el programa autorizado y en servicio se
        /// desmontan y la vaina va al patio de acopio; el resto del cartucho se recupera como
        /// chatarra. Con el programa suspendido todo vuelve como chatarra. Devuelve los kilos de
        /// chatarra que quedan por entregar.
        /// </summary>
        public static double Rejected(SimulationContext context, EconomyState economy, Data.GameCatalog catalog, string recipeId,
            ItemId round, double whole, double recovery)
        {
            double roundMass = economy.Catalog[round].UnitMassKg;
            CaliberDefinition caliber;
            RecyclingState state;
            if (catalog == null || !catalog.TryGetCaliberForRound(round, out caliber) || !caliber.HasSpent
                || !LineOrders.IsUnlocked(context, RecyclingState.Unlock) || !context.Services.TryGet(out state) || !state.Accepting)
            {
                return whole * roundMass * recovery;
            }

            double got = ProductionDelivery.Deliver(context, economy, catalog, recipeId, caliber.SpentItem, whole, false);
            double miss = System.Math.Max(0, whole - got);
            state.Account(got, miss);
            context.Counters.Add(ProductionCounters.SpentReceived, got);
            if (miss > 1e-9) context.Counters.Add(ProductionCounters.SpentLost, miss);
            double spentMass = economy.Catalog[caliber.SpentItem].UnitMassKg;
            return whole * System.Math.Max(0, roundMass - spentMass) * recovery;
        }
    }
}
