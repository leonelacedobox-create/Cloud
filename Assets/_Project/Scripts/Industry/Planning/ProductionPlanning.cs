using System.Collections.Generic;
using Retaguardia.Core;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Manual;

namespace Retaguardia.Industry.Planning
{
    /// <summary>
    /// Servicio de planificación de Base Central: grafo de recetas del catálogo y planes
    /// calculados sobre la situación real (existencias más lo que ya está en cola en los
    /// puestos manuales). Sin estado propio: no se guarda ni entra en la huella.
    /// </summary>
    public sealed class ProductionPlanning
    {
        private readonly ManualProductionState _manual;
        private readonly ChainOrderBook _book;
        private readonly double[] _projected;

        // 0.0.81: el filtro de PerCycle, creado una vez; lee las autorizaciones de la llamada en curso.
        private readonly System.Func<RecipeDefinition, bool> _allowedNow;
        private IUnlockQuery _unlocksNow;

        public ProductionPlanning(RecipeGraph graph, ManualProductionState manual, ChainOrderBook book)
        {
            Graph = graph;
            _manual = manual;
            _book = book;
            _projected = new double[graph.Items.Count];
            _allowedNow = AllowedNow;
        }

        public RecipeGraph Graph { get; }

        /// <summary>
        /// Existencias proyectadas: lo que hay en Base Central más lo que entregarán los ciclos
        /// en cola y en curso y los que esperan turno en el libro de cadenas, menos lo que
        /// retirarán los ciclos que aún no han empezado. Así dos planes seguidos no cuentan dos
        /// veces el mismo material.
        /// </summary>
        public double Projected(Stockpile stock, ItemId item)
        {
            double value = stock.Get(item);
            IReadOnlyList<ManualStation> stations = _manual.Stations;
            for (int s = 0; s < stations.Count; s++)
            {
                ManualStation st = stations[s];
                int backlog = _book != null ? _book.BacklogOf(st.Id) : 0;
                if (st.Pending == 0 && backlog == 0) continue;
                RecipeDefinition r = st.Recipe;
                double outAmount = r.Outputs.AmountOf(item);
                if (outAmount > 0) value += outAmount * st.YieldFactor * (st.Pending + backlog);
                double inAmount = r.Inputs.AmountOf(item);
                if (inAmount > 0) value -= inAmount * (st.Queued + backlog);
            }

            return value;
        }

        /// <summary>
        /// Plan de fabricación de <paramref name="amount"/> unidades con los puestos manuales
        /// autorizados. Solo lee estado: lo puede llamar la presentación sin alterar la partida.
        /// </summary>
        public ProductionPlan PlanManual(SimulationContext context, ItemId target, double amount)
        {
            EconomyState economy = context.Services.Get<EconomyState>();
            Stockpile stock = economy.Base;
            for (int i = 0; i < _projected.Length; i++) _projected[i] = Projected(stock, new ItemId(i));
            IUnlockQuery unlocks;
            context.Services.TryGet(out unlocks);
            ModifierRegistry modifiers = context.Modifiers;
            var planning = new PlanningContext(Graph)
            {
                Available = item => _projected[item.Index],
                Allowed = r =>
                {
                    ManualStation st;
                    return _manual.TryGet(r.Id, out st)
                        && (r.RequiredUnlock == null || (unlocks != null && unlocks.IsUnlocked(r.RequiredUnlock)));
                },
                Yield = r => r.YieldStat != null ? modifiers.Factor(r.YieldStat) : 1,
                CycleSeconds = r =>
                {
                    double speed = r.SpeedStat != null ? modifiers.Factor(r.SpeedStat) : 1;
                    return speed > 0 ? r.Seconds / speed : double.PositiveInfinity;
                },
            };
            return ProductionPlanner.Plan(planning, target, amount);
        }

        /// <summary>Salida principal por ciclo de la receta primaria autorizada del artículo (0 si no se fabrica).</summary>
        public double PerCycle(SimulationContext context, ItemId item, out RecipeDefinition recipe)
        {
            IUnlockQuery unlocks;
            context.Services.TryGet(out unlocks);
            _unlocksNow = unlocks;
            try
            {
                recipe = Graph.PrimaryProducer(item, _allowedNow);
            }
            finally
            {
                _unlocksNow = null;
            }

            if (recipe == null) return 0;
            return recipe.Outputs[0].Amount * (recipe.YieldStat != null ? context.Modifiers.Factor(recipe.YieldStat) : 1);
        }

        private bool AllowedNow(RecipeDefinition r)
        {
            ManualStation st;
            return _manual.TryGet(r.Id, out st)
                && (r.RequiredUnlock == null || (_unlocksNow != null && _unlocksNow.IsUnlocked(r.RequiredUnlock)));
        }
    }
}
