using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Events;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;

namespace Retaguardia.Industry.Manual
{
    public enum OrderStatus
    {
        Accepted = 0,
        QueueFull = 1,
        Locked = 2,
        Unknown = 3,
        Invalid = 4,
    }

    /// <summary>
    /// Reglas de los puestos manuales, compartidas por el subsistema y las órdenes del jugador
    /// (que se ejecutan dentro del ciclo, antes de los subsistemas).
    /// </summary>
    internal static class ManualOperations
    {
        public const string Callsign = "JEFE DE TALLER";

        private static readonly List<ItemAmount> Scratch = new List<ItemAmount>();

        public static void RefreshFactors(ManualStation s, SimulationContext context)
        {
            RecipeDefinition r = s.Recipe;
            s.SpeedFactor = r.SpeedStat != null ? context.Modifiers.Factor(r.SpeedStat) : 1;
            s.YieldFactor = r.YieldStat != null ? context.Modifiers.Factor(r.YieldStat) : 1;
            IUnlockQuery unlocks;
            s.Unlocked = r.RequiredUnlock == null
                || (context.Services.TryGet(out unlocks) && unlocks.IsUnlocked(r.RequiredUnlock));
        }

        public static OrderStatus Order(ManualStation s, int cycles, SimulationContext context, out int accepted)
        {
            accepted = 0;
            if (cycles <= 0) return OrderStatus.Invalid;
            RefreshFactors(s, context);
            if (!s.Unlocked)
            {
                context.Log.Routine(LogChannel.Industry, Callsign, "ORDEN DENEGADA: " + s.Recipe.Name + ". PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO");
                return OrderStatus.Locked;
            }

            int room = ManualProductionState.QueueLimit(context.Modifiers) - s.Pending;
            if (room <= 0) return OrderStatus.QueueFull;
            accepted = cycles < room ? cycles : room;
            bool idle = s.Pending == 0;
            s.Queued += accepted;
            if (idle)
            {
                s.BatchCycles = 0;
                System.Array.Clear(s.BatchOutput, 0, s.BatchOutput.Length);
                context.Log.Routine(LogChannel.Industry, Callsign, s.Recipe.Name + ": LOTE DE " + accepted + " CICLO(S) ORDENADO");
                TryStart(s, context, 0);
            }

            return OrderStatus.Accepted;
        }

        public static int Cancel(ManualStation s, SimulationContext context)
        {
            int dropped = s.Queued;
            s.Queued = 0;
            s.Block = BlockReason.None;
            s.BlockDetail = string.Empty;
            if (dropped > 0)
            {
                context.Log.Routine(LogChannel.Industry, Callsign, s.Recipe.Name + ": " + dropped + " CICLO(S) EN COLA ANULADOS"
                    + (s.Running ? ". EL CICLO EN CURSO SE COMPLETA" : string.Empty));
                if (!s.Running) CloseBatch(s, context);
            }

            return dropped;
        }

        /// <summary>Avanza un ciclo de simulación.</summary>
        public static void Advance(ManualStation s, SimulationContext context, in TickContext tick)
        {
            RefreshFactors(s, context);
            if (s.Running)
            {
                s.ProgressSeconds += tick.DeltaSeconds * s.SpeedFactor;
                if (s.ProgressSeconds + 1e-9 >= s.Recipe.Seconds)
                {
                    double carry = s.ProgressSeconds - s.Recipe.Seconds;
                    Complete(s, context, tick.Tick);
                    if (s.Queued > 0) TryStart(s, context, carry > 0 ? carry : 0);
                    else CloseBatch(s, context);
                }

                return;
            }

            if (s.Queued > 0) TryStart(s, context, 0);
        }

        private static void TryStart(ManualStation s, SimulationContext context, double carry)
        {
            if (!s.Unlocked)
            {
                SetBlock(s, context, BlockReason.MissingInputs, "PENDIENTE DE AUTORIZACIÓN");
                return;
            }

            EconomyState economy = context.Services.Get<EconomyState>();
            Stockpile stock = economy.Base;
            RecipeDefinition r = s.Recipe;
            if (!stock.CanAfford(r.Inputs))
            {
                SetBlock(s, context, BlockReason.MissingInputs, "FALTA " + Shortfall(stock, r.Inputs).Describe(economy.Catalog));
                return;
            }

            if (!AnyRoom(stock, r.Outputs))
            {
                SetBlock(s, context, BlockReason.StorageFull, "ALMACÉN LLENO PARA " + Names(r.Outputs, economy.Catalog));
                return;
            }

            stock.TrySpend(r.Inputs);
            s.Queued--;
            s.Running = true;
            s.ProgressSeconds = carry;
            s.Block = BlockReason.None;
            s.BlockDetail = string.Empty;
        }

        private static void Complete(ManualStation s, SimulationContext context, long tick)
        {
            EconomyState economy = context.Services.Get<EconomyState>();
            GameCatalog catalog;
            context.Services.TryGet(out catalog);
            Stockpile stock = economy.Base;
            RecipeDefinition r = s.Recipe;
            for (int i = 0; i < r.Outputs.Count; i++)
            {
                ItemAmount output = r.Outputs[i];
                double amount = output.Amount * s.YieldFactor;
                double accepted = stock.Add(output.Item, amount);
                string key = economy.Catalog.KeyOf(output.Item);
                s.BatchOutput[i] += accepted;
                if (accepted > 0) context.Events.Publish(new ProductionCompleted(r.Id, key, accepted, stock.LocationId, true));
                if (amount - accepted > 1e-9)
                {
                    context.Counters.Add(ProductionCounters.Wasted, amount - accepted);
                    context.Events.Publish(new ResourceWasted(stock.LocationId, key, amount - accepted, "ALMACÉN LLENO"));
                }

                CaliberDefinition caliber;
                if (catalog != null && catalog.TryGetCaliberForBox(output.Item, out caliber)) context.Counters.Add(ProductionCounters.Boxes, accepted);
                else if (catalog != null && catalog.TryGetCaliberForRound(output.Item, out caliber)) context.Counters.Add(ProductionCounters.Rounds, accepted);
                else if (key == ItemKeys.Scrap) context.Counters.Add(ProductionCounters.ScrapCollected, accepted);
            }

            s.Running = false;
            s.ProgressSeconds = 0;
            s.CyclesCompleted++;
            s.BatchCycles++;
            s.LastCompletedTick = tick;
            context.Counters.Increment(ProductionCounters.ManualCycles);
        }

        private static void CloseBatch(ManualStation s, SimulationContext context)
        {
            if (s.BatchCycles == 0) return;
            EconomyState economy = context.Services.Get<EconomyState>();
            var delivered = new List<ItemAmount>(s.BatchOutput.Length);
            for (int i = 0; i < s.BatchOutput.Length; i++)
            {
                if (s.BatchOutput[i] > 0) delivered.Add(new ItemAmount(s.Recipe.Outputs[i].Item, s.BatchOutput[i]));
            }

            context.Log.Routine(LogChannel.Industry, Callsign, s.Recipe.Name + ": LOTE COMPLETADO, " + s.BatchCycles
                + " CICLO(S). ENTREGADO EN BASE CENTRAL: " + new ItemBundle(delivered).Describe(economy.Catalog));
            s.BatchCycles = 0;
            System.Array.Clear(s.BatchOutput, 0, s.BatchOutput.Length);
        }

        private static void SetBlock(ManualStation s, SimulationContext context, BlockReason reason, string detail)
        {
            bool changed = s.Block != reason || s.BlockDetail != detail;
            s.Block = reason;
            s.BlockDetail = detail;
            if (changed)
            {
                context.Log.Routine(LogChannel.Industry, Callsign, s.Recipe.Name + " DETENIDO: " + detail + ". "
                    + s.Queued.ToString(CultureInfo.InvariantCulture) + " CICLO(S) EN ESPERA");
            }
        }

        private static ItemBundle Shortfall(Stockpile stock, ItemBundle inputs)
        {
            Scratch.Clear();
            for (int i = 0; i < inputs.Count; i++)
            {
                double missing = inputs[i].Amount - stock.Get(inputs[i].Item);
                if (missing > 1e-9) Scratch.Add(new ItemAmount(inputs[i].Item, missing));
            }

            return new ItemBundle(Scratch);
        }

        /// <summary>
        /// Un ciclo arranca si al menos una salida tiene hueco: se acepta perder el pico de un
        /// ciclo, no trabajar contra un almacén completamente lleno.
        /// </summary>
        private static bool AnyRoom(Stockpile stock, ItemBundle outputs)
        {
            for (int i = 0; i < outputs.Count; i++)
            {
                if (stock.Free(outputs[i].Item) > 1e-9) return true;
            }

            return false;
        }

        private static string Names(ItemBundle bundle, ItemCatalog catalog)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < bundle.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(catalog[bundle[i].Item].Name);
            }

            return sb.ToString();
        }
    }
}
