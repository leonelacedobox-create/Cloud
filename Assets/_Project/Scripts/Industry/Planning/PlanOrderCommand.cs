using System.Globalization;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Manual;

namespace Retaguardia.Industry.Planning
{
    public enum PlanOrderStatus
    {
        Unknown = 0,

        /// <summary>Todos los ciclos entraron ya en las colas de los puestos.</summary>
        Ordered = 1,

        /// <summary>Orden abierta: parte de los ciclos espera turno en el libro de cadenas.</summary>
        Backlogged = 2,

        Infeasible = 3,
        NothingToDo = 4,
        Invalid = 5,

        /// <summary>El libro de cadenas está completo.</summary>
        BookFull = 6,
    }

    /// <summary>
    /// Orden encadenada: calcula la lista de materiales de un producto y abre una orden de
    /// cadena con los ciclos exactos de cada puesto, de la materia prima al producto final.
    /// Lo que cabe entra en las colas en el acto; el resto espera turno y lo despacha
    /// <see cref="ChainDispatchSystem"/>. Si falta algo que ningún puesto autorizado puede
    /// obtener, no se ordena nada.
    /// </summary>
    public sealed class PlanOrderCommand : ISimCommand
    {
        public const string Callsign = "OFICINA DE PLANIFICACIÓN";

        public PlanOrderCommand(string itemKey, double amount)
        {
            ItemKey = Guard.NotNullOrWhiteSpace(itemKey, nameof(itemKey));
            Amount = amount;
        }

        public string ItemKey { get; }

        public double Amount { get; }

        public string Name => "ORDEN DE CADENA DE PRODUCCIÓN";

        public PlanOrderStatus Status { get; private set; } = PlanOrderStatus.Unknown;

        /// <summary>Plan calculado al ejecutar (null si la orden no era válida).</summary>
        public ProductionPlan Plan { get; private set; }

        /// <summary>Ciclos que entraron en cola al ejecutar la orden.</summary>
        public int CyclesOrdered { get; private set; }

        /// <summary>Ciclos totales de la cadena.</summary>
        public int CyclesRequested { get; private set; }

        /// <summary>Número de la orden abierta en el libro (0 si no se abrió).</summary>
        public int Serial { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            EconomyState economy = context.Services.Get<EconomyState>();
            ProductionPlanning planning = context.Services.Get<ProductionPlanning>();
            ManualProductionState manual = context.Services.Get<ManualProductionState>();
            ItemId target;
            if (!economy.Catalog.TryGet(ItemKey, out target) || !(Amount > 0) || double.IsInfinity(Amount))
            {
                Status = PlanOrderStatus.Invalid;
                return;
            }

            Plan = planning.PlanManual(context, target, Amount);
            string what = ItemBundle.Single(target, Amount).Describe(economy.Catalog);
            if (!Plan.Feasible)
            {
                Status = PlanOrderStatus.Infeasible;
                context.Log.Priority(LogChannel.Industry, Callsign, "CADENA INVIABLE PARA " + what + ". SIN MEDIOS PARA OBTENER: "
                    + new ItemBundle(Plan.Missing).Describe(economy.Catalog));
                return;
            }

            if (Plan.TotalCycles == 0)
            {
                Status = PlanOrderStatus.NothingToDo;
                return;
            }

            ChainOrderBook book = context.Services.Get<ChainOrderBook>();
            if (book.IsFull)
            {
                Status = PlanOrderStatus.BookFull;
                context.Log.Routine(LogChannel.Industry, Callsign, "ORDEN DENEGADA: LIBRO DE CADENAS COMPLETO ("
                    + ChainOrderBook.Capacity + " ÓRDENES ABIERTAS)");
                return;
            }

            // De la materia prima al producto: cada puesto recibe su lote antes que quien lo consume.
            ChainOrder order = book.Open(ItemKey, Amount, context.Clock.CurrentTick);
            Serial = order.Serial;
            for (int i = Plan.Steps.Count - 1; i >= 0; i--)
            {
                PlanStep step = Plan.Steps[i];
                if (step.Recipe == null || step.Cycles == 0 || !manual.TryGet(step.Recipe.Id, out _)) continue;
                order.StageList.Add(new ChainStage(step.Recipe.Id, step.Cycles, step.Cycles));
                CyclesRequested += step.Cycles;
            }

            CyclesOrdered = ChainDispatchSystem.Dispatch(book, manual, context);
            Status = order.Backlog == 0 ? PlanOrderStatus.Ordered : PlanOrderStatus.Backlogged;
            context.Counters.Add(ProductionCounters.PlansOrdered, 1);
            string summary = "CADENA " + order.Serial + " ORDENADA: " + what + ". " + Plan.Stations + " PUESTOS, "
                + CyclesRequested + " CICLOS. PLAZO MÁXIMO " + Format(Plan.LeadSeconds) + " MIN";
            if (Status == PlanOrderStatus.Backlogged)
            {
                summary += ". " + order.Backlog + " CICLOS EN ESPERA DE TURNO DE PUESTO";
            }

            context.Log.Routine(LogChannel.Industry, Callsign, summary);
        }

        private static string Format(double v) => v.ToString(v >= 100 ? "0" : "0.##", CultureInfo.InvariantCulture);
    }
}
