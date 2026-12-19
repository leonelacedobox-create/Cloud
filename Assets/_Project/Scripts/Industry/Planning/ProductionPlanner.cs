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
    /// Calculadora de lista de materiales: descompone una cantidad de producto en ciclos
    /// exactos por receta, descontando existencias, hasta la materia prima. Recorre los
    /// artículos de mayor a menor escalón para que toda la demanda de un artículo esté
    /// acumulada antes de decidir cuántos ciclos lanzar (lotes completos, sin fracciones).
    /// </summary>
    public static class ProductionPlanner
    {
        private const double Epsilon = 1e-9;
        private const int MaxPasses = 10000;

        public static ProductionPlan Plan(PlanningContext context, ItemId target, double amount)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            RecipeGraph graph = context.Graph;
            int n = graph.Items.Count;
            var plan = new ProductionPlan { Target = target, Amount = amount };
            if (!target.IsValid || !(amount > 0) || double.IsInfinity(amount)) return plan;

            var demand = new double[n];
            var satisfied = new double[n];
            var stock = new double[n];
            var credit = new double[n];
            var depth = new int[n];
            var steps = new PlanStep[n];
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
                    step = new PlanStep { Item = id, Tier = graph.TierOf(id), Depth = Math.Max(0, depth[item]) };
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

            var stations = new HashSet<string>(StringComparer.Ordinal);
            foreach (ItemId id in graph.ItemsByTier)
            {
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

            plan.StepList.Sort((a, b) => a.Depth != b.Depth ? a.Depth.CompareTo(b.Depth)
                : a.Tier != b.Tier ? b.Tier.CompareTo(a.Tier)
                : graph.Items[a.Item].DisplayOrder != graph.Items[b.Item].DisplayOrder ? graph.Items[a.Item].DisplayOrder.CompareTo(graph.Items[b.Item].DisplayOrder)
                : a.Item.Index.CompareTo(b.Item.Index));
            plan.Stations = stations.Count;
            PlanStep top = steps[target.Index];
            plan.LeadSeconds = top != null ? top.LeadSeconds : 0;
            return plan;
        }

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
