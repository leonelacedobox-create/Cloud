using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Numerics;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Planning;
using Retaguardia.Industry.Plants;
using Retaguardia.Progression.Unlocks;

namespace Retaguardia.Presentation
{
    public enum PlanRowState
    {
        /// <summary>Cubierto con existencias (o excedentes): no se fabrica.</summary>
        Covered = 0,

        /// <summary>Se fabrica en un puesto.</summary>
        Produce = 1,

        /// <summary>Falta y ningún puesto autorizado lo obtiene.</summary>
        Missing = 2,
    }

    /// <summary>Producto que se puede pedir al planificador.</summary>
    public sealed class PlanTarget
    {
        public string ItemKey { get; internal set; }

        public string Name { get; internal set; }

        /// <summary>Salida por ciclo de su receta (la cantidad pedida es múltiplo de ella).</summary>
        public double PerCycle { get; internal set; }

        public int Tier { get; internal set; }
    }

    /// <summary>Renglón de la lista de materiales mostrada.</summary>
    public sealed class PlanRow
    {
        public string ItemKey { get; internal set; }

        public string Name { get; internal set; }

        public int Depth { get; internal set; }

        public string NeedText { get; internal set; }

        public string ActionText { get; internal set; }

        public PlanRowState State { get; internal set; }
    }

    /// <summary>Orden de cadena abierta (con ciclos esperando turno de puesto).</summary>
    public sealed class ChainRow
    {
        public int Serial { get; internal set; }

        public string Text { get; internal set; }

        public double Progress { get; internal set; }
    }

    /// <summary>
    /// Planificador de cadena (0.0.9) en la pestaña INDUSTRIA: el jefe elige un producto y una
    /// cantidad (×1/×5/×10 ciclos de su receta) y ve la lista de materiales completa, de la
    /// caja a la chatarra, con lo que cubre la base y lo que hay que fabricar.
    /// </summary>
    public sealed class PlannerModel
    {
        public const string DefaultTarget = "box.9mm";

        public static readonly int[] Multipliers = { 1, 5, 10 };

        private readonly List<PlanTarget> _targets = new List<PlanTarget>();
        private readonly List<PlanRow> _rows = new List<PlanRow>();
        private readonly List<ChainRow> _chains = new List<ChainRow>();
        private readonly RefreshGate _gate = new RefreshGate();

        public IReadOnlyList<ChainRow> Chains => _chains;

        public IReadOnlyList<PlanTarget> Targets => _targets;

        public IReadOnlyList<PlanRow> Rows => _rows;

        public string SelectedKey { get; private set; } = DefaultTarget;

        public int Multiplier { get; private set; } = 1;

        /// <summary>Cantidad que se pedirá (múltiplo exacto de la salida por ciclo).</summary>
        public double Amount { get; private set; }

        public string TitleText { get; private set; } = string.Empty;

        public string SummaryText { get; private set; } = string.Empty;

        public string StatusText { get; private set; } = string.Empty;

        public bool Feasible { get; private set; }

        public bool CanOrder { get; private set; }

        /// <summary>Cambia cuando cambia la lista de productos disponibles.</summary>
        public int TargetsRevision { get; private set; }

        /// <summary>Último plan calculado (para pruebas e inspección).</summary>
        public ProductionPlan Plan { get; private set; }

        public void Select(string itemKey)
        {
            if (!string.IsNullOrEmpty(itemKey)) SelectedKey = itemKey;
        }

        public void SetMultiplier(int multiplier)
        {
            if (multiplier > 0) Multiplier = multiplier;
        }

        public void Refresh(GameManager game)
        {
            ProductionPlanning planning;
            EconomyState economy;
            if (!game.Context.Services.TryGet(out planning) || !game.Context.Services.TryGet(out economy))
            {
                _rows.Clear();
                CanOrder = false;
                _gate.Reset();
                return;
            }

            // Puerta de refresco (0.0.78): el plan lee la base, los puestos y las líneas, que avanzan en cada ciclo,
            // y la elección del jefe.
            _gate.Begin(game);
            _gate.Add(game.CurrentTick);
            _gate.Add(economy.Base.Revision);
            _gate.Add(game.Context.Counters.Revision);
            UnlockState granted;
            _gate.Add(game.Context.Services.TryGet(out granted) ? granted.GrantedCount : -1);
            LineState lines;
            _gate.Add(game.Context.Services.TryGet(out lines) ? lines.Revision : -1);
            PlantState plants;
            _gate.Add(game.Context.Services.TryGet(out plants) ? plants.Revision : -1);
            _gate.Add(SelectedKey);
            _gate.Add(Multiplier);
            if (!_gate.End()) return;

            RefreshTargets(game, planning, economy.Catalog);
            RefreshChains(game, economy.Catalog);
            PlanTarget target = null;
            for (int i = 0; i < _targets.Count; i++)
            {
                if (_targets[i].ItemKey == SelectedKey) target = _targets[i];
            }

            if (target == null && _targets.Count > 0)
            {
                target = _targets[0];
                SelectedKey = target.ItemKey;
            }

            if (target == null)
            {
                _rows.Clear();
                CanOrder = false;
                TitleText = "SIN PRODUCTOS PLANIFICABLES";
                return;
            }

            ItemCatalog catalog = economy.Catalog;
            ItemId item = catalog.Require(target.ItemKey);
            Amount = target.PerCycle * Multiplier;
            Plan = planning.PlanManual(game.Context, item, Amount);
            Feasible = Plan.Feasible;
            CanOrder = Feasible && Plan.TotalCycles > 0 && game.State == GameState.Running;
            TitleText = "PEDIDO: " + ItemBundle.Single(item, Amount).Describe(catalog);
            SummaryText = Plan.Stations + " PUESTOS · " + Plan.TotalCycles + " CICLOS · PLAZO MÁXIMO "
                + F0(Plan.LeadSeconds) + " MIN (SIN SOLAPE DE FASES)";
            StatusText = Feasible ? "CADENA VIABLE CON MEDIOS DE BASE CENTRAL"
                : "CADENA INVIABLE: SIN MEDIOS PARA " + new ItemBundle(Plan.Missing).Describe(catalog);

            while (_rows.Count < Plan.Steps.Count) _rows.Add(new PlanRow());
            if (_rows.Count > Plan.Steps.Count) _rows.RemoveRange(Plan.Steps.Count, _rows.Count - Plan.Steps.Count);
            for (int i = 0; i < Plan.Steps.Count; i++) Bind(_rows[i], Plan.Steps[i], catalog);
        }

        public static ChainCancelCommand CancelChain(GameManager game, int serial)
        {
            if (game == null || game.State != GameState.Running) return null;
            var cmd = new ChainCancelCommand(serial);
            game.Enqueue(cmd);
            return cmd;
        }

        public static PlanOrderCommand Order(GameManager game, string itemKey, double amount)
        {
            if (game == null || game.State != GameState.Running || !(amount > 0)) return null;
            var cmd = new PlanOrderCommand(itemKey, amount);
            game.Enqueue(cmd);
            return cmd;
        }

        private void RefreshChains(GameManager game, ItemCatalog catalog)
        {
            ChainOrderBook book;
            if (!game.Context.Services.TryGet(out book))
            {
                _chains.Clear();
                return;
            }

            while (_chains.Count < book.Orders.Count) _chains.Add(new ChainRow());
            if (_chains.Count > book.Orders.Count) _chains.RemoveRange(book.Orders.Count, _chains.Count - book.Orders.Count);
            for (int i = 0; i < book.Orders.Count; i++)
            {
                ChainOrder order = book.Orders[i];
                ChainRow row = _chains[i];
                int total = order.TotalCycles;
                int backlog = order.Backlog;
                ItemId item;
                string what = catalog.TryGet(order.ItemKey, out item) ? ItemBundle.Single(item, order.Amount).Describe(catalog) : order.ItemKey;
                row.Serial = order.Serial;
                row.Progress = total > 0 ? (total - backlog) / (double)total : 1;
                row.Text = "CADENA " + order.Serial + " · " + what + " · " + (total - backlog) + "/" + total
                    + " CICLOS DESPACHADOS · " + backlog + " EN ESPERA DE TURNO";
            }
        }

        private void RefreshTargets(GameManager game, ProductionPlanning planning, ItemCatalog catalog)
        {
            int index = 0;
            bool changed = false;
            IReadOnlyList<ItemId> byTier = planning.Graph.ItemsByTier;
            for (int i = byTier.Count - 1; i >= 0; i--)
            {
                ItemId item = byTier[i];
                int tier = planning.Graph.TierOf(item);
                if (tier == 0) continue;
                RecipeDefinition recipe;
                double perCycle = planning.PerCycle(game.Context, item, out recipe);
                if (perCycle <= 0) continue;
                if (index == _targets.Count)
                {
                    _targets.Add(new PlanTarget());
                    changed = true;
                }

                PlanTarget t = _targets[index++];
                string key = catalog.KeyOf(item);
                if (t.ItemKey != key)
                {
                    changed = true;
                    t.ItemKey = key;
                    t.Name = catalog[item].Name;
                }

                t.PerCycle = perCycle;
                t.Tier = tier;
            }

            if (_targets.Count > index)
            {
                _targets.RemoveRange(index, _targets.Count - index);
                changed = true;
            }

            if (changed) TargetsRevision++;
        }

        private static void Bind(PlanRow row, PlanStep step, ItemCatalog catalog)
        {
            ItemDefinition def = catalog[step.Item];
            string unit = def.Unit.Length > 0 ? " " + def.Unit.ToUpperInvariant() : string.Empty;
            row.ItemKey = def.Id;
            row.Name = def.Name;
            row.Depth = step.Depth;
            row.NeedText = "NECESARIO " + Fmt(step.Required) + unit
                + " · EN BASE " + Fmt(step.FromStock) + unit
                + " · FABRICAR " + Fmt(step.ToProduce) + unit;
            if (step.Missing > 1e-9)
            {
                row.State = PlanRowState.Missing;
                row.ActionText = "SIN MEDIOS: FALTAN " + Fmt(step.Missing) + unit;
            }
            else if (step.Recipe != null && step.Cycles > 0)
            {
                row.State = PlanRowState.Produce;
                row.ActionText = step.Recipe.Name + " · " + step.Cycles + " CICLO(S) · " + F0(step.StationSeconds) + " MIN"
                    + (step.Surplus > 1e-9 ? " · SOBRANTE " + Fmt(step.Surplus) + unit : string.Empty);
            }
            else
            {
                row.State = PlanRowState.Covered;
                row.ActionText = "CUBIERTO CON EXISTENCIAS";
            }
        }

        /// <summary>Cantidades exactas hasta el millón (la lista de materiales debe cuadrar a la unidad).</summary>
        private static string Fmt(double v) => v < 1e6 ? v.ToString("0.##", CultureInfo.InvariantCulture) : NumberFormatter.Format(v, NotationStyle.SiPrefix);

        private static string F0(double v) => v.ToString("0", CultureInfo.InvariantCulture);
    }
}
