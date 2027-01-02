using System.Collections.Generic;
using Retaguardia.Core;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Text;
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

        // 0.0.96: los textos se componen aquí y solo se crea la cadena cuando dice otra cosa.
        private readonly TextComposer _text = new TextComposer();

        // 0.0.96: el plan se recalcula en los mismos búferes; Plan es siempre el mismo objeto y PlanRevision cuenta los cálculos.
        private readonly PlanBuffers _buffers = new PlanBuffers();

        // 0.0.96: lo proyectado de los artículos del plan en vigor, tal como estaba al calcularlo, y cuántas veces se movió.
        private ItemId[] _planItems = new ItemId[16];
        private long[] _planProjected = new long[16];
        private int _planCount;
        private long _projectedMoves;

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

        /// <summary>Planes calculados desde que se creó el panel (0.0.96): el plan se reescribe en el mismo objeto.</summary>
        public int PlanRevision { get; private set; }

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
                _planCount = 0;
                return;
            }

            // Puerta de refresco (0.0.96). El plan solo lee, de los artículos que pide, lo proyectado (existencias, ciclos
            // en cola y turnos del libro); de las recetas, si un puesto autorizado las hace y sus factores. Los productos
            // dependen de las autorizaciones y de los modificadores, y las cadenas, del libro. Nada de eso avanza con cada
            // ciclo: la firma lleva si se movió lo proyectado de los artículos del plan en vigor (los mismos artículos con
            // lo mismo dan el mismo plan), las autorizaciones, los modificadores, el libro y la elección.
            if (ProjectionMoved(planning, economy.Base)) _projectedMoves++;
            _gate.BeginPart(game);
            _gate.Add(game.Context.Modifiers.Revision);
            UnlockState granted;
            _gate.Add(game.Context.Services.TryGet(out granted) ? granted.GrantedCount : -1);
            _gate.Add(SelectedKey);
            _gate.Add(Multiplier);
            ChainOrderBook book;
            if (game.Context.Services.TryGet(out book))
            {
                IReadOnlyList<ChainOrder> orders = book.Orders;
                _gate.Add(orders.Count);
                for (int i = 0; i < orders.Count; i++)
                {
                    ChainOrder order = orders[i];
                    _gate.Add(order.Serial);
                    _gate.Add(order.ItemKey);
                    _gate.Add(order.Amount);
                    _gate.Add(order.TotalCycles);
                    _gate.Add(order.Backlog);
                }
            }
            else
            {
                _gate.Add(-1);
            }

            _gate.Add(_projectedMoves);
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
                _planCount = 0;
                return;
            }

            ItemCatalog catalog = economy.Catalog;
            ItemId item = catalog.Require(target.ItemKey);
            Amount = target.PerCycle * Multiplier;
            Plan = planning.PlanManual(game.Context, item, Amount, _buffers);
            PlanRevision++;
            Sign(planning, economy.Base, Plan);
            Feasible = Plan.Feasible;
            CanOrder = Feasible && Plan.TotalCycles > 0 && game.State == GameState.Running;
            TitleText = ItemBundle.AddDescribeSingle(_text.Begin().Add("PEDIDO: "), catalog, item, Amount).Text(TitleText);
            SummaryText = _text.Begin().Add(Plan.Stations).Add(" PUESTOS · ").Add(Plan.TotalCycles).Add(" CICLOS · PLAZO MÁXIMO ")
                .Add(Plan.LeadSeconds, "0").Add(" MIN (SIN SOLAPE DE FASES)").Text(SummaryText);
            StatusText = Feasible ? "CADENA VIABLE CON MEDIOS DE BASE CENTRAL"
                : ItemBundle.AddDescribe(_text.Begin().Add("CADENA INVIABLE: SIN MEDIOS PARA "), catalog, Plan.Missing).Text(StatusText);

            while (_rows.Count < Plan.Steps.Count) _rows.Add(new PlanRow());
            if (_rows.Count > Plan.Steps.Count) _rows.RemoveRange(Plan.Steps.Count, _rows.Count - Plan.Steps.Count);
            for (int i = 0; i < Plan.Steps.Count; i++) Bind(_text, _rows[i], Plan.Steps[i], catalog);
        }

        /// <summary>Guarda lo proyectado de los artículos que pide el plan recién calculado, con lo que se calculó.</summary>
        private void Sign(ProductionPlanning planning, Stockpile stock, ProductionPlan plan)
        {
            IReadOnlyList<PlanStep> steps = plan.Steps;
            if (_planItems.Length < steps.Count)
            {
                System.Array.Resize(ref _planItems, steps.Count);
                System.Array.Resize(ref _planProjected, steps.Count);
            }

            for (int i = 0; i < steps.Count; i++)
            {
                _planItems[i] = steps[i].Item;
                _planProjected[i] = System.BitConverter.DoubleToInt64Bits(planning.Projected(stock, steps[i].Item));
            }

            _planCount = steps.Count;
        }

        /// <summary>Verdadero si lo proyectado de algún artículo del plan en vigor ya no es lo que era al calcularlo.</summary>
        private bool ProjectionMoved(ProductionPlanning planning, Stockpile stock)
        {
            for (int i = 0; i < _planCount; i++)
            {
                if (System.BitConverter.DoubleToInt64Bits(planning.Projected(stock, _planItems[i])) != _planProjected[i]) return true;
            }

            return false;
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
                row.Serial = order.Serial;
                row.Progress = total > 0 ? (total - backlog) / (double)total : 1;
                _text.Begin().Add("CADENA ").Add(order.Serial).Add(" · ");
                if (catalog.TryGet(order.ItemKey, out item)) ItemBundle.AddDescribeSingle(_text, catalog, item, order.Amount);
                else _text.Add(order.ItemKey);
                row.Text = _text.Add(" · ").Add(total - backlog).Add('/').Add(total).Add(" CICLOS DESPACHADOS · ").Add(backlog).Add(" EN ESPERA DE TURNO")
                    .Text(row.Text);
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

        private static void Bind(TextComposer text, PlanRow row, PlanStep step, ItemCatalog catalog)
        {
            ItemDefinition def = catalog[step.Item];
            string unit = def.Unit;
            row.ItemKey = def.Id;
            row.Name = def.Name;
            row.Depth = step.Depth;
            text.Begin().Add("NECESARIO ");
            AddUnit(AddAmount(text, step.Required), unit).Add(" · EN BASE ");
            AddUnit(AddAmount(text, step.FromStock), unit).Add(" · FABRICAR ");
            row.NeedText = AddUnit(AddAmount(text, step.ToProduce), unit).Text(row.NeedText);
            if (step.Missing > 1e-9)
            {
                row.State = PlanRowState.Missing;
                row.ActionText = AddUnit(AddAmount(text.Begin().Add("SIN MEDIOS: FALTAN "), step.Missing), unit).Text(row.ActionText);
            }
            else if (step.Recipe != null && step.Cycles > 0)
            {
                row.State = PlanRowState.Produce;
                text.Begin().Add(step.Recipe.Name).Add(" · ").Add(step.Cycles).Add(" CICLO(S) · ").Add(step.StationSeconds, "0").Add(" MIN");
                if (step.Surplus > 1e-9) AddUnit(AddAmount(text.Add(" · SOBRANTE "), step.Surplus), unit);
                row.ActionText = text.Text(row.ActionText);
            }
            else
            {
                row.State = PlanRowState.Covered;
                row.ActionText = "CUBIERTO CON EXISTENCIAS";
            }
        }

        /// <summary>Cantidades exactas hasta el millón (la lista de materiales debe cuadrar a la unidad).</summary>
        private static TextComposer AddAmount(TextComposer into, double v) => v < 1e6 ? into.Add(v, "0.##") : NumberFormatter.AddFormat(into, v, NotationStyle.SiPrefix);

        /// <summary>" KG" tras la cantidad; nada si el artículo va sin unidad.</summary>
        private static TextComposer AddUnit(TextComposer into, string unit) => unit.Length > 0 ? into.Add(' ').AddUpperInvariant(unit) : into;
    }
}
