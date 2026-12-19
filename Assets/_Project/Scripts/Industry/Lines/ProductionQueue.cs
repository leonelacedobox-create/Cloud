using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;

namespace Retaguardia.Industry.Lines
{
    /// <summary>Modalidad de una orden de fabricación en la cola de una línea.</summary>
    public enum QueueMode
    {
        /// <summary>Lote cerrado: fabricar N unidades entregadas y retirar la orden.</summary>
        Lot = 0,

        /// <summary>Nivel de existencias: mantener N en Base Central (orden permanente).</summary>
        Stock = 1,

        /// <summary>Continua: fabricar mientras haya material y espacio (orden permanente).</summary>
        Continuous = 2,
    }

    /// <summary>Situación de una orden de la cola en el último despacho (dato derivado, no guardado).</summary>
    public enum QueueEntryState
    {
        /// <summary>Lista para trabajar (con urgencia si no es la vigente).</summary>
        Ready = 0,

        /// <summary>Existencias por debajo del nivel pero sobre el rearme: solo se atiende si no hay otra lista.</summary>
        Standby = 1,

        /// <summary>Existencias en su nivel.</summary>
        Covered = 2,

        /// <summary>Lote entregado completo.</summary>
        Done = 3,

        /// <summary>Sin material para las cargas exigidas.</summary>
        Starved = 4,

        /// <summary>Sin hueco en almacén para la salida principal.</summary>
        Blocked = 5,

        /// <summary>Utillaje pendiente de autorización del Alto Mando.</summary>
        Locked = 6,
    }

    /// <summary>Orden de fabricación en la cola de una línea.</summary>
    public sealed class QueueEntry
    {
        internal QueueEntry(RecipeDefinition recipe, QueueMode mode, double amount)
        {
            Recipe = recipe;
            Mode = mode;
            Amount = mode == QueueMode.Continuous ? 0 : amount;
        }

        public RecipeDefinition Recipe { get; }

        public QueueMode Mode { get; }

        /// <summary>Tamaño del lote o nivel de existencias (0 en continua).</summary>
        public double Amount { get; internal set; }

        /// <summary>Unidades del lote entregadas a almacén (solo lotes; guardado).</summary>
        public double Delivered { get; internal set; }

        /// <summary>Situación en el último despacho (derivada).</summary>
        public QueueEntryState State { get; internal set; }

        /// <summary>Existencias de la salida principal en el último despacho (derivada).</summary>
        public double Stock { get; internal set; }

        public double LotRemaining => Mode == QueueMode.Lot ? Math.Max(0, Amount - Delivered) : double.PositiveInfinity;
    }

    /// <summary>
    /// Cola de fabricación de una línea (0.0.17). Hasta <see cref="MaxEntries"/> órdenes por
    /// prioridad (posición): la línea trabaja la primera lista, salta las que no tienen material,
    /// espacio o autorización tras <see cref="SwitchStallSeconds"/> de espera, vuelve a una orden
    /// anterior cuando reúne material para amortizar el cambio (<see cref="ReadyCycles"/>) y sus
    /// existencias están bajo el rearme del 80 %, y cambia el utillaje sola. Al agotarse, la línea
    /// vuelve a su utillaje permanente. El despacho solo actúa entre ciclos.
    /// </summary>
    public static class LineQueue
    {
        public const int MaxEntries = 6;

        /// <summary>Minutos de espera de la orden vigente antes de saltar a otra.</summary>
        public const double SwitchStallSeconds = 10;

        /// <summary>Mínimo de ciclos completos de material que exige una orden no vigente para tomar la línea.</summary>
        public const double ReadyLoads = 3;

        /// <summary>
        /// El material exigido cubre además este múltiplo del cambio de utillaje en ciclos: una
        /// orden no toma la línea si el montaje cuesta más de lo que va a fabricar.
        /// </summary>
        public const double RetoolAmortization = 2;

        /// <summary>Fracción del nivel bajo la que una orden de existencias no vigente pasa a urgente.</summary>
        public const double StockRearm = 0.8;

        /// <summary>Lote máximo o nivel máximo admitido en una orden.</summary>
        public const double MaxAmount = 1e7;

        public static string ModeLabel(QueueMode mode)
        {
            switch (mode)
            {
                case QueueMode.Lot:
                    return "LOTE";
                case QueueMode.Stock:
                    return "EXISTENCIAS";
                default:
                    return "CONTINUA";
            }
        }

        public static QueueMode NextMode(QueueMode mode) => mode == QueueMode.Lot ? QueueMode.Stock : mode == QueueMode.Stock ? QueueMode.Continuous : QueueMode.Lot;

        public static string StateLabel(QueueEntryState state)
        {
            switch (state)
            {
                case QueueEntryState.Ready:
                    return "LISTA";
                case QueueEntryState.Standby:
                    return "EN RESERVA";
                case QueueEntryState.Covered:
                    return "CUBIERTA";
                case QueueEntryState.Done:
                    return "CUMPLIDA";
                case QueueEntryState.Starved:
                    return "SIN MATERIAL";
                case QueueEntryState.Blocked:
                    return "SIN ESPACIO";
                default:
                    return "SIN AUTORIZACIÓN";
            }
        }

        /// <summary>"LOTE DE 2000 CARTUCHOS 9MM" · "EXISTENCIAS DE 6000 FULMINANTES" · "CONTINUA DE CAJAS 9MM".</summary>
        public static string Describe(QueueEntry e, ItemCatalog items)
        {
            string item = items[e.Recipe.Outputs[0].Item].Name;
            return e.Mode == QueueMode.Continuous
                ? "CONTINUA DE " + item
                : ModeLabel(e.Mode) + " DE " + LineOperations.FormatAmount(e.Amount) + " " + item;
        }

        /// <summary>
        /// Entre ciclos (sin ciclo cargado, sin cambio de utillaje ni servicio): decide la orden
        /// vigente y monta su utillaje. Devuelve true si la línea no debe cargar ciclo ahora.
        /// </summary>
        internal static bool Dispatch(ProductionLine line, SimulationContext context)
        {
            List<QueueEntry> q = line.QueueEntries;
            if (q.Count == 0 && line.StandingRecipe == null) return false;
            EconomyState economy = context.Services.Get<EconomyState>();
            Stockpile stock = economy.Base;
            int cur = line.QueueActive >= 0 && line.QueueActive < q.Count ? line.QueueActive : -1;

            // Lote vigente completo: se retira y se informa.
            if (cur >= 0 && q[cur].Mode == QueueMode.Lot && q[cur].Delivered + 1e-9 >= q[cur].Amount)
            {
                QueueEntry done = q[cur];
                q.RemoveAt(cur);
                line.QueueActive = cur = -1;
                line.LotsCompleted++;
                context.Counters.Increment(ProductionCounters.QueueLots);
                context.Services.Get<LineState>().Touch();
                context.Log.Routine(LogChannel.Industry, LineOperations.Callsign, line.Callsign + ": ORDEN DE FABRICACIÓN CUMPLIDA: " + Describe(done, economy.Catalog)
                    + " ENTREGADO" + (q.Count > 0 ? ". " + q.Count.ToString(CultureInfo.InvariantCulture) + " EN COLA" : string.Empty));
            }

            if (q.Count == 0) return Release(line, context);

            int ready = -1, fallback = -1, pending = -1;
            bool locked = false;
            for (int i = 0; i < q.Count; i++)
            {
                // Sin orden vigente, la que usa el utillaje montado no paga cambio: se evalúa como vigente.
                bool mounted = i == cur || (cur < 0 && ReferenceEquals(q[i].Recipe, line.Recipe));
                QueueEntryState s = Evaluate(line, q[i], mounted, context, stock);
                q[i].State = s;
                locked |= s == QueueEntryState.Locked;
                if (ready < 0 && s == QueueEntryState.Ready) ready = i;
                if (fallback < 0 && (s == QueueEntryState.Ready || s == QueueEntryState.Standby)) fallback = i;
                if (pending < 0 && s != QueueEntryState.Covered && s != QueueEntryState.Done && s != QueueEntryState.Locked) pending = i;
            }

            if (cur < 0)
            {
                int pick = ready >= 0 ? ready : fallback >= 0 ? fallback : pending;
                if (pick < 0) return Idle(line, locked);
                return Activate(line, pick, context, economy, "INICIO DE ORDEN");
            }

            QueueEntry c = q[cur];
            if (!ReferenceEquals(c.Recipe, line.Recipe)) return Activate(line, cur, context, economy, "UTILLAJE DE LA ORDEN VIGENTE");
            if (ready >= 0 && ready < cur) return Activate(line, ready, context, economy, "PRIORIDAD");
            switch (c.State)
            {
                case QueueEntryState.Ready:
                    return false;
                case QueueEntryState.Covered:
                    if (fallback >= 0) return Activate(line, fallback, context, economy, "EXISTENCIAS CUBIERTAS");
                    return pending < 0 && Idle(line, locked);
                default:
                    bool waited = c.State == QueueEntryState.Locked || line.StalledSeconds + 1e-9 >= SwitchStallSeconds;
                    if (fallback >= 0 && waited) return Activate(line, fallback, context, economy, StateLabel(c.State));
                    return false;
            }
        }

        /// <summary>
        /// Situación de una orden: la vigente basta con material para una máquina; otra exige cargas
        /// completas de lo que el utillaje montado no consume (lo compartido no cambia con el cambio).
        /// </summary>
        private static QueueEntryState Evaluate(ProductionLine line, QueueEntry e, bool current, SimulationContext context, Stockpile stock)
        {
            RecipeDefinition r = e.Recipe;
            ItemId primary = r.Outputs[0].Item;
            double have = stock.Get(primary);
            e.Stock = have;
            if (e.Mode == QueueMode.Lot && e.Delivered + 1e-9 >= e.Amount) return QueueEntryState.Done;
            if (e.Mode == QueueMode.Stock && have + 1e-9 >= e.Amount) return QueueEntryState.Covered;
            if (!LineOrders.IsUnlocked(context, r.RequiredUnlock)) return QueueEntryState.Locked;
            if (stock.Free(primary) <= 1e-9) return QueueEntryState.Blocked;
            double loads = current ? 1 : ReadyCycles(line, e) * line.Machines;
            for (int i = 0; i < r.Inputs.Count; i++)
            {
                // Las entradas que el utillaje montado ya consume no justifican ni impiden el cambio: basta una carga.
                ItemId input = r.Inputs[i].Item;
                double need = current || line.Recipe.Inputs.AmountOf(input) > 0 ? 1 : loads;
                if (stock.Get(input) + 1e-9 < r.Inputs[i].Amount * need) return QueueEntryState.Starved;
            }

            if (!current && e.Mode == QueueMode.Stock && have + 1e-9 >= e.Amount * StockRearm) return QueueEntryState.Standby;
            return QueueEntryState.Ready;
        }

        /// <summary>
        /// Ciclos completos de material que exige una orden no vigente: el mayor de
        /// <see cref="ReadyLoads"/> y <see cref="RetoolAmortization"/> × montaje / ciclo, sin pasar
        /// de los ciclos que faltan a un lote.
        /// </summary>
        public static double ReadyCycles(ProductionLine line, QueueEntry e)
        {
            RecipeDefinition r = e.Recipe;
            double cycles = Math.Max(ReadyLoads, Math.Ceiling(RetoolAmortization * line.Definition.RetoolSeconds / r.Seconds - 1e-9));
            if (e.Mode == QueueMode.Lot)
            {
                double perCycle = r.Outputs[0].Amount * line.Machines;
                if (perCycle > 0) cycles = Math.Min(cycles, Math.Max(1, Math.Ceiling(e.LotRemaining / perCycle - 1e-9)));
            }

            return cycles;
        }

        /// <summary>Hace vigente la orden <paramref name="index"/>; si su utillaje no está montado, inicia el cambio.</summary>
        private static bool Activate(ProductionLine line, int index, SimulationContext context, EconomyState economy, string reason)
        {
            QueueEntry e = line.QueueEntries[index];
            bool changed = line.QueueActive != index;
            line.QueueActive = index;
            line.StalledSeconds = 0;
            if (ReferenceEquals(e.Recipe, line.Recipe))
            {
                if (changed)
                {
                    line.ResetText();
                    context.Services.Get<LineState>().Touch();
                    Report(line, e, context, economy, reason, false);
                }

                return false;
            }

            LineOperations.Mount(line, e.Recipe, context);
            line.QueueSwitches++;
            context.Counters.Increment(ProductionCounters.QueueSwitches);
            Report(line, e, context, economy, reason, true);
            return true;
        }

        private static void Report(ProductionLine line, QueueEntry e, SimulationContext context, EconomyState economy, string reason, bool retool)
        {
            string progress = e.Mode == QueueMode.Lot
                ? " (" + LineOperations.FormatAmount(Math.Floor(e.Delivered + 1e-9)) + " ENTREGADOS)"
                : e.Mode == QueueMode.Stock ? " (EN BASE " + LineOperations.FormatAmount(Math.Floor(e.Stock + 1e-9)) + ")" : string.Empty;
            context.Log.Routine(LogChannel.Industry, LineOperations.Callsign, line.Callsign + ": COLA DE FABRICACIÓN: PASA A " + Describe(e, economy.Catalog) + progress
                + " POR " + reason + (retool
                    ? ". CAMBIO DE UTILLAJE " + LineOperations.FormatAmount(Math.Ceiling(line.Definition.RetoolSeconds)) + " MIN"
                    : string.Empty));
        }

        /// <summary>Todas las órdenes cubiertas (o pendientes de autorización): la línea espera sin cargar ciclo.</summary>
        private static bool Idle(ProductionLine line, bool locked)
        {
            if (LineOperations.NeedsText(line, LineStatus.AtTarget, locked ? -3 : -2))
            {
                LineOperations.SetText(line, locked ? "COLA DE FABRICACIÓN CUBIERTA SALVO ÓRDENES PENDIENTES DE AUTORIZACIÓN" : "COLA DE FABRICACIÓN CUBIERTA");
            }

            line.StalledSeconds = 0;
            return true;
        }

        /// <summary>Cola agotada: vuelta al utillaje permanente (con su tope) si se cambió.</summary>
        private static bool Release(ProductionLine line, SimulationContext context)
        {
            RecipeDefinition standing = line.StandingRecipe;
            line.StandingRecipe = null;
            line.QueueActive = -1;
            line.ResetText();
            context.Services.Get<LineState>().Touch();
            if (standing == null || ReferenceEquals(standing, line.Recipe))
            {
                context.Log.Routine(LogChannel.Industry, LineOperations.Callsign, line.Callsign + ": COLA DE FABRICACIÓN AGOTADA. LÍNEA EN RÉGIMEN PERMANENTE CON " + line.Recipe.Name);
                return false;
            }

            LineOperations.Mount(line, standing, context);
            context.Log.Routine(LogChannel.Industry, LineOperations.Callsign, line.Callsign + ": COLA DE FABRICACIÓN AGOTADA. VUELTA AL UTILLAJE PERMANENTE "
                + standing.Name + ". CAMBIO DE UTILLAJE " + LineOperations.FormatAmount(Math.Ceiling(line.Definition.RetoolSeconds)) + " MIN");
            return true;
        }
    }
}
