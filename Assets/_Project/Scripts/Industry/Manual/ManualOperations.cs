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
using Retaguardia.Economy.Storage;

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
            s.BlockCode = -1;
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
                if (BlockChanged(s, BlockReason.MissingInputs, LockedCode)) ReportBlock(s, context, "PENDIENTE DE AUTORIZACIÓN");
                return;
            }

            EconomyState economy = context.Services.Get<EconomyState>();
            Stockpile stock = economy.Base;
            RecipeDefinition r = s.Recipe;
            if (!stock.CanAfford(r.Inputs))
            {
                // El parte y el detalle se componen solo al cambiar qué falta: sin basura por ciclo.
                if (BlockChanged(s, BlockReason.MissingInputs, ProductionDelivery.MissingMask(stock, r.Inputs, 1)))
                {
                    ReportBlock(s, context, "FALTA " + ProductionDelivery.Shortfall(stock, r.Inputs, 1).Describe(economy.Catalog));
                }

                return;
            }

            if (stock.Free(r.Outputs[0].Item) <= 1e-9)
            {
                // Sin hueco para la salida principal no se trabaja; los subproductos sí pueden perderse.
                if (BlockChanged(s, BlockReason.StorageFull, (long)stock.NoRoomReason(r.Outputs[0].Item)))
                {
                    ReportBlock(s, context, ProductionDelivery.NoRoomText(stock, r.Outputs[0].Item));
                }

                return;
            }

            stock.TrySpend(r.Inputs);
            s.Queued--;
            s.Running = true;
            s.ProgressSeconds = carry;
            s.Block = BlockReason.None;
            s.BlockDetail = string.Empty;
            s.BlockCode = -1;
        }

        private static void Complete(ManualStation s, SimulationContext context, long tick)
        {
            EconomyState economy = context.Services.Get<EconomyState>();
            GameCatalog catalog;
            context.Services.TryGet(out catalog);
            RecipeDefinition r = s.Recipe;
            for (int i = 0; i < r.Outputs.Count; i++)
            {
                ItemAmount output = r.Outputs[i];
                double accepted = ProductionDelivery.Deliver(context, economy, catalog, r.Id, output.Item, output.Amount * s.YieldFactor, true);
                Recycling.RecyclingLedger.Delivered(context, economy, r, output.Item, accepted);
                Fuel.FuelState.Siphon(context, output.Item, accepted);
                s.BatchOutput[i] += accepted;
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

        private const long LockedCode = -2;

        /// <summary>Fija el motivo de detención; true si cambió el motivo o lo que falta (no la cantidad).</summary>
        private static bool BlockChanged(ManualStation s, BlockReason reason, long code)
        {
            if (s.Block == reason && s.BlockCode == code) return false;
            s.Block = reason;
            s.BlockCode = code;
            return true;
        }

        private static void ReportBlock(ManualStation s, SimulationContext context, string detail)
        {
            s.BlockDetail = detail;
            context.Log.Routine(LogChannel.Industry, Callsign, s.Recipe.Name + " DETENIDO: " + detail + ". "
                + s.Queued.ToString(CultureInfo.InvariantCulture) + " CICLO(S) EN ESPERA");
        }
    }
}
