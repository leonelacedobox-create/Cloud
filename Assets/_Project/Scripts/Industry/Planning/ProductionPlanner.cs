using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Industry.Planning
{
    /// <summary>Renglón de la lista de materiales: un artículo de la cadena y cómo se cubre.</summary>
    public sealed class PlanStep
    {
        public ItemId Item { get; internal set; }

        /// <summary>Receta con la que se fabrica (null si no se fabrica: materia sin receta o cubierta).</summary>
        public RecipeDefinition Recipe { get; internal set; }

        /// <summary>Cantidad total que la cadena necesita de este artículo.</summary>
        public double Required { get; internal set; }

        /// <summary>Parte cubierta con existencias (y excedentes de otros pasos).</summary>
        public double FromStock { get; internal set; }

        /// <summary>Parte que se fabrica.</summary>
        public double ToProduce { get; internal set; }

        public int Cycles { get; internal set; }

        /// <summary>Lo que entregan los ciclos (múltiplo exacto de la salida por ciclo).</summary>
        public double Produced { get; internal set; }

        /// <summary>Sobrante tras redondear a ciclos completos.</summary>
        public double Surplus => Produced - ToProduce;

        /// <summary>Parte sin cubrir: no hay receta permitida ni existencias.</summary>
        public double Missing { get; internal set; }

        /// <summary>Tiempo de puesto de esta fase (ciclos × duración efectiva).</summary>
        public double StationSeconds { get; internal set; }

        /// <summary>Plazo de esta fase y todas las que la alimentan, sin solape.</summary>
        public double LeadSeconds { get; internal set; }

        /// <summary>Distancia en la cadena desde el producto pedido (0 = el propio producto).</summary>
        public int Depth { get; internal set; }

        public int Tier { get; internal set; }

        /// <summary>El paso recién abierto para <paramref name="item"/>: todo a cero salvo el artículo, su escalón y su profundidad.</summary>
        internal void Reset(ItemId item, int tier, int depth)
        {
            Item = item;
            Recipe = null;
            Required = 0;
            FromStock = 0;
            ToProduce = 0;
            Cycles = 0;
            Produced = 0;
            Missing = 0;
            StationSeconds = 0;
            LeadSeconds = 0;
            Depth = depth;
            Tier = tier;
        }
    }

    /// <summary>Plan completo: pasos de producto final a materia prima.</summary>
    public sealed class ProductionPlan
    {
        internal readonly List<PlanStep> StepList = new List<PlanStep>();
        internal readonly List<ItemAmount> MissingList = new List<ItemAmount>();

        public ItemId Target { get; internal set; }

        public double Amount { get; internal set; }

        public IReadOnlyList<PlanStep> Steps => StepList;

        /// <summary>Lo que no se puede obtener: ni receta permitida ni existencias.</summary>
        public IReadOnlyList<ItemAmount> Missing => MissingList;

        public bool Feasible => MissingList.Count == 0;

        public int TotalCycles { get; internal set; }

        /// <summary>Puestos distintos que intervienen.</summary>
        public int Stations { get; internal set; }

        /// <summary>Plazo máximo sin solapar fases (cota superior; los puestos trabajan en paralelo).</summary>
        public double LeadSeconds { get; internal set; }

        /// <summary>El plan vacío de <paramref name="amount"/> de <paramref name="target"/>, antes de calcularlo.</summary>
        internal void Reset(ItemId target, double amount)
        {
            Target = target;
            Amount = amount;
            StepList.Clear();
            MissingList.Clear();
            TotalCycles = 0;
            Stations = 0;
            LeadSeconds = 0;
        }

        public PlanStep StepFor(ItemId item)
        {
            for (int i = 0; i < StepList.Count; i++)
            {
                if (StepList[i].Item.Index == item.Index) return StepList[i];
            }

            return null;
        }
    }

    /// <summary>Cómo ve el planificador la situación de la base. Todo opcional salvo el grafo.</summary>
    public sealed class PlanningContext
    {
        public PlanningContext(RecipeGraph graph)
        {
            Graph = graph ?? throw new ArgumentNullException(nameof(graph));
        }

        public RecipeGraph Graph { get; }

        /// <summary>Existencias disponibles para la cadena (null = nada en base).</summary>
        public Func<ItemId, double> Available { get; set; }

        /// <summary>Recetas que se pueden ordenar (autorizadas y con puesto). Null = todas.</summary>
        public Func<RecipeDefinition, bool> Allowed { get; set; }

        /// <summary>Factor de rendimiento de una receta (modificadores). Null = 1.</summary>
        public Func<RecipeDefinition, double> Yield { get; set; }

        /// <summary>Duración efectiva de un ciclo. Null = duración nominal.</summary>
        public Func<RecipeDefinition, double> CycleSeconds { get; set; }

        /// <summary>Si las existencias del propio producto cuentan (por defecto no: se pide fabricar).</summary>
        public bool UseTargetStock { get; set; }
    }

    /// <summary>
    /// Lo que el planificador reutiliza de un plan al siguiente (0.0.95): el plan mismo, sus pasos, los arreglos de demanda y
    /// existencias y los puestos. Con ellos, <see cref="ProductionPlanner.Plan(PlanningContext, ItemId, double, PlanBuffers)"/>
    /// reescribe <see cref="Plan"/> en cada llamada sin asignar: un panel que recalcula el plan cuando se mueven las existencias
    /// lo tiene así sin crear uno nuevo cada vez. El plan anterior deja de valer al calcular el siguiente.
    /// </summary>
    public sealed class PlanBuffers
    {
        internal double[] Demand = new double[0];
        internal double[] Satisfied = new double[0];
        internal double[] Stock = new double[0];
        internal double[] Credit = new double[0];
        internal int[] Depth = new int[0];
        internal PlanStep[] Steps = new PlanStep[0];
        internal readonly List<PlanStep> Pool = new List<PlanStep>();
        internal int Used;
        internal readonly HashSet<string> Stations = new HashSet<string>(StringComparer.Ordinal);
        internal RecipeGraph OrderGraph;
        internal Comparison<PlanStep> Order;

        /// <summary>El plan que reescribe cada llamada.</summary>
        public ProductionPlan Plan { get; } = new ProductionPlan();

        internal void Size(int n)
        {
            if (Demand.Length == n) return;
            Demand = new double[n];
            Satisfied = new double[n];
            Stock = new double[n];
            Credit = new double[n];
            Depth = new int[n];
            Steps = new PlanStep[n];
        }

        internal PlanStep Take()
        {
            if (Used == Pool.Count) Pool.Add(new PlanStep());
            return Pool[Used++];
        }
    }

    /// <summary>
    /// Calculadora de lista de materiales: descompone una cantidad de producto en ciclos
    /// exactos por receta, descontando existencias, hasta la materia prima. Recorre los
    /// artículos de mayor a menor escalón para que toda la demanda de un artículo esté
    /// acumulada antes de decidir cuántos ciclos lanzar (lotes completos, sin fracciones).
    /// </summary>
    public static class ProductionPlanner
    {
        private const double Epsilon = 1e-9;
        private const int MaxPasses = 10000;

        public static ProductionPlan Plan(PlanningContext context, ItemId target, double amount) => Plan(context, target, amount, null);

        /// <summary>
        /// El plan de <see cref="Plan(PlanningContext, ItemId, double)"/>, escrito en <see cref="PlanBuffers.Plan"/> con lo que
        /// guarda <paramref name="buffers"/> (0.0.95): el mismo cálculo, en el mismo orden, sin asignar desde que los búferes tienen
        /// el tamaño del grafo. Sin búferes, un plan nuevo.
        /// </summary>
        public static ProductionPlan Plan(PlanningContext context, ItemId target, double amount, PlanBuffers buffers)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            RecipeGraph graph = context.Graph;
            int n = graph.Items.Count;
            ProductionPlan plan = buffers != null ? buffers.Plan : new ProductionPlan();
            plan.Reset(target, amount);
            if (!target.IsValid || !(amount > 0) || double.IsInfinity(amount)) return plan;

            double[] demand, satisfied, stock, credit;
            int[] depth;
            PlanStep[] steps;
            if (buffers != null)
            {
                buffers.Size(n);
                buffers.Used = 0;
                demand = buffers.Demand;
                satisfied = buffers.Satisfied;
                stock = buffers.Stock;
                credit = buffers.Credit;
                depth = buffers.Depth;
                steps = buffers.Steps;
                Array.Clear(demand, 0, n);
                Array.Clear(satisfied, 0, n);
                Array.Clear(credit, 0, n);
                Array.Clear(steps, 0, n);
            }
            else
            {
                demand = new double[n];
                satisfied = new double[n];
                stock = new double[n];
                credit = new double[n];
                depth = new int[n];
                steps = new PlanStep[n];
            }

            for (int i = 0; i < n; i++)
            {
                stock[i] = context.Available != null ? Math.Max(0, context.Available(new ItemId(i))) : 0;
                depth[i] = -1;
            }

            if (!context.UseTargetStock) stock[target.Index] = 0;
            demand[target.Index] = amount;
            depth[target.Index] = 0;

            for (int pass = 0; pass < MaxPasses; pass++)
            {
                int item = NextPending(graph, demand, satisfied);
                if (item < 0) break;
                var id = new ItemId(item);
                PlanStep step = steps[item];
                if (step == null)
                {
                    step = buffers != null ? buffers.Take() : new PlanStep();
                    step.Reset(id, graph.TierOf(id), Math.Max(0, depth[item]));
                    steps[item] = step;
                }

                double pending = demand[item] - satisfied[item];
                step.Required += pending;

                double fromCredit = Math.Min(credit[item], pending);
                credit[item] -= fromCredit;
                pending -= fromCredit;
                double fromStock = Math.Min(stock[item], pending);
                stock[item] -= fromStock;
                pending -= fromStock;
                step.FromStock += fromCredit + fromStock;
                satisfied[item] = demand[item];
                if (pending <= Epsilon) continue;

                RecipeDefinition recipe = graph.IsCyclic(id) ? null : graph.PrimaryProducer(id, context.Allowed);
                if (recipe == null)
                {
                    step.Missing += pending;
                    continue;
                }

                double yield = context.Yield != null ? Math.Max(Epsilon, context.Yield(recipe)) : 1;
                double perCycle = recipe.Outputs[0].Amount * yield;
                int cycles = (int)Math.Ceiling(pending / perCycle - 1e-9);
                step.Recipe = recipe;
                step.ToProduce += pending;
                step.Cycles += cycles;
                step.Produced += cycles * perCycle;
                credit[item] += cycles * perCycle - pending;
                double seconds = context.CycleSeconds != null ? context.CycleSeconds(recipe) : recipe.Seconds;
                step.StationSeconds += cycles * seconds;

                for (int i = 1; i < recipe.Outputs.Count; i++)
                {
                    credit[recipe.Outputs[i].Item.Index] += recipe.Outputs[i].Amount * yield * cycles;
                }

                for (int i = 0; i < recipe.Inputs.Count; i++)
                {
                    int input = recipe.Inputs[i].Item.Index;
                    demand[input] += recipe.Inputs[i].Amount * cycles;
                    depth[input] = Math.Max(depth[input], step.Depth + 1);
                    if (steps[input] != null) steps[input].Depth = Math.Max(steps[input].Depth, step.Depth + 1);
                }
            }

            HashSet<string> stations;
            if (buffers != null)
            {
                stations = buffers.Stations;
                stations.Clear();
            }
            else
            {
                stations = new HashSet<string>(StringComparer.Ordinal);
            }

            IReadOnlyList<ItemId> byTier = graph.ItemsByTier;
            for (int k = 0; k < byTier.Count; k++)
            {
                ItemId id = byTier[k];
                PlanStep step = steps[id.Index];
                if (step == null) continue;
                step.LeadSeconds = step.StationSeconds;
                if (step.Recipe != null)
                {
                    double upstream = 0;
                    for (int i = 0; i < step.Recipe.Inputs.Count; i++)
                    {
                        PlanStep feed = steps[step.Recipe.Inputs[i].Item.Index];
                        if (feed != null) upstream = Math.Max(upstream, feed.LeadSeconds);
                    }

                    step.LeadSeconds += upstream;
                    stations.Add(step.Recipe.Id);
                    plan.TotalCycles += step.Cycles;
                }

                if (step.Missing > Epsilon) plan.MissingList.Add(new ItemAmount(id, step.Missing));
            }

            for (int i = graph.ItemsByTier.Count - 1; i >= 0; i--)
            {
                PlanStep step = steps[graph.ItemsByTier[i].Index];
                if (step != null) plan.StepList.Add(step);
            }

            Comparison<PlanStep> order;
            if (buffers == null) order = OrderOf(graph);
            else
            {
                if (!ReferenceEquals(buffers.OrderGraph, graph))
                {
                    buffers.OrderGraph = graph;
                    buffers.Order = OrderOf(graph);
                }

                order = buffers.Order;
            }

            plan.StepList.Sort(order);
            plan.Stations = stations.Count;
            PlanStep top = steps[target.Index];
            plan.LeadSeconds = top != null ? top.LeadSeconds : 0;
            return plan;
        }

        /// <summary>Orden de los pasos: por profundidad, de mayor a menor escalón, por orden de catálogo y por artículo.</summary>
        private static Comparison<PlanStep> OrderOf(RecipeGraph graph) => (a, b) => a.Depth != b.Depth ? a.Depth.CompareTo(b.Depth)
            : a.Tier != b.Tier ? b.Tier.CompareTo(a.Tier)
            : graph.Items[a.Item].DisplayOrder != graph.Items[b.Item].DisplayOrder ? graph.Items[a.Item].DisplayOrder.CompareTo(graph.Items[b.Item].DisplayOrder)
            : a.Item.Index.CompareTo(b.Item.Index);

        /// <summary>Artículo con demanda sin atender de mayor escalón (desempate: orden de catálogo).</summary>
        private static int NextPending(RecipeGraph graph, double[] demand, double[] satisfied)
        {
            for (int i = graph.ItemsByTier.Count - 1; i >= 0; i--)
            {
                int item = graph.ItemsByTier[i].Index;
                if (demand[item] - satisfied[item] > Epsilon) return item;
            }

            return -1;
        }
    }
}
