using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Numerics;
using Retaguardia.Data;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Manual;
using Retaguardia.Industry.Planning;
using Retaguardia.Presentation;

namespace Retaguardia.Tests
{
    /// <summary>0.0.9: grafo de transformación, lista de materiales y orden encadenada.</summary>
    public sealed class RecipeChainTests
    {
        private GameManager _game;
        private EconomyState _eco;
        private ProductionPlanning _planning;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _eco = _game.Context.Services.Get<EconomyState>();
            _planning = _game.Context.Services.Get<ProductionPlanning>();
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private ItemId Id(string key) => _eco.Catalog.Require(key);

        private double Amount(string key) => _eco.Base.Get(Id(key));

        private RecipeGraph Graph => _planning.Graph;

        [Test]
        public void GraphTiersFollowRawToSubcomponentToCaliberToBox()
        {
            Assert.AreEqual(0, Graph.TierOf(Id(ItemKeys.Scrap)));
            Assert.AreEqual(0, Graph.TierOf(Id(ItemKeys.Chemicals)));
            Assert.AreEqual(1, Graph.TierOf(Id(ItemKeys.Brass)), "Latón fundido desde chatarra.");
            Assert.AreEqual(1, Graph.TierOf(Id(ItemKeys.Powder)));
            Assert.AreEqual(2, Graph.TierOf(Id("cmp.casing.light")));
            Assert.AreEqual(2, Graph.TierOf(Id("cmp.primer")));
            Assert.AreEqual(3, Graph.TierOf(Id(ItemKeys.Ammo9)));
            Assert.AreEqual(4, Graph.TierOf(Id(ItemKeys.Box9)));
            Assert.AreEqual(6, Graph.MaxTier, "Palés AT: explosivo → ojiva → cohete → caja → palé.");

            IReadOnlyList<Data.Definitions.RecipeDefinition> brass = Graph.ProducersOf(Id(ItemKeys.Brass));
            Assert.AreEqual("rec.manual.smelt.brass", brass[0].Id, "Primero la receta cuyo producto principal es el latón.");
            Assert.AreEqual("rec.auto.smelt.brass", brass[1].Id, "Después el horno de la fundición (mismo producto principal, orden posterior).");
            Assert.AreEqual("rec.auto.smelt.brass.flux", brass[2].Id, "El horno con fundente salino de la reforma de fundición (0.0.21).");
            Assert.AreEqual("rec.auto.melt.spent", brass[3].Id, "La fundición de vainas servidas (0.0.18) también da latón como producto principal.");
            Assert.AreEqual("rec.manual.scrap", brass[4].Id, "Después las que lo dan como subproducto.");
            CollectionAssert.IsSubsetOf(new[] { "rec.manual.casing.light", "rec.manual.primer" },
                Graph.ConsumersOf(Id(ItemKeys.Brass)).Select(r => r.Id).ToArray());
            Assert.IsFalse(Graph.ItemsByTier.Any(Graph.IsCyclic));
        }

        [Test]
        public void BillOfMaterialsFromEmptyBaseUsesWholeCycles()
        {
            ProductionPlan plan = ProductionPlanner.Plan(new PlanningContext(Graph), Id(ItemKeys.Box9), 1);
            Assert.IsTrue(plan.Feasible);
            AssertStep(plan, ItemKeys.Box9, "rec.manual.pack.9mm", 1, 0);
            AssertStep(plan, ItemKeys.Ammo9, "rec.manual.press.9mm", 10, 1);
            AssertStep(plan, "cmp.casing.light", "rec.manual.casing.light", 10, 2);
            AssertStep(plan, "cmp.bullet.light", "rec.manual.bullet.light", 10, 2);
            AssertStep(plan, "cmp.primer", "rec.manual.primer", 10, 2);
            AssertStep(plan, ItemKeys.EmptyCrate, "rec.manual.crate", 1, 1);
            AssertStep(plan, ItemKeys.Powder, "rec.manual.powder", 1, 2);
            AssertStep(plan, ItemKeys.Brass, "rec.manual.smelt.brass", 2, 3);
            AssertStep(plan, ItemKeys.Scrap, "rec.manual.scrap", 5, 4);
            AssertStep(plan, ItemKeys.Chemicals, "rec.manual.reagents", 1, 3);

            PlanStep brass = plan.StepFor(Id(ItemKeys.Brass));
            Assert.AreEqual(5 + 0.3, brass.Required, 1e-9, "1000 vainas (5 kg) + 1000 fulminantes (0,3 kg).");
            Assert.AreEqual(0.7, brass.Surplus, 1e-9, "Dos coladas completas de 3 kg.");
            PlanStep scrap = plan.StepFor(Id(ItemKeys.Scrap));
            Assert.AreEqual(9 + 2 + 24, scrap.Required, 1e-9, "Puntas, caja vacía y dos coladas de latón.");
            Assert.AreEqual(0.4, plan.StepFor(Id(ItemKeys.Powder)).Required, 1e-9, "10 cargas de 0,04 kg.");
            Assert.AreEqual(1.5 + 0.3, plan.StepFor(Id(ItemKeys.Chemicals)).Required, 1e-9);
            Assert.AreEqual(51, plan.TotalCycles);
            Assert.AreEqual(10, plan.Stations);
            Assert.AreEqual(6 + 80 + 100 + 40 + 30, plan.LeadSeconds, 1e-9, "Camino crítico: caja ← prensa ← fulminantes ← latón ← chatarra.");
            Assert.AreEqual(ItemKeys.Box9, _eco.Catalog.KeyOf(plan.Steps[0].Item), "El producto encabeza la lista.");
        }

        [Test]
        public void PlanNetsStockAndOrdersAlreadyInQueue()
        {
            ProductionPlan first = _planning.PlanManual(_game.Context, Id(ItemKeys.Box9), 1);
            AssertStep(first, "cmp.casing.light", "rec.manual.casing.light", 7, 2);
            Assert.AreEqual(300, first.StepFor(Id("cmp.casing.light")).FromStock, 1e-9, "300 vainas en base.");
            AssertStep(first, "cmp.primer", "rec.manual.primer", 6, 2);
            Assert.AreEqual(0, first.StepFor(Id(ItemKeys.Brass)).Cycles, "El latón de base cubre la cadena.");
            Assert.AreEqual(0, first.StepFor(Id(ItemKeys.Box9)).FromStock, "Lo pedido se fabrica aunque haya cajas en base.");

            var order = new PlanOrderCommand(ItemKeys.Box9, 1);
            _game.Enqueue(order);
            _game.Step(1);
            Assert.AreEqual(PlanOrderStatus.Ordered, order.Status);
            Assert.AreEqual(32, order.CyclesOrdered);

            ProductionPlan second = _planning.PlanManual(_game.Context, Id(ItemKeys.Box9), 1);
            AssertStep(second, "cmp.casing.light", "rec.manual.casing.light", 10, 2);
            Assert.AreEqual(0, second.StepFor(Id("cmp.casing.light")).FromStock, 1e-9, "Las vainas de base ya están comprometidas.");
        }

        [Test]
        public void ChainOrderDeliversTheBoxWithExactRatios()
        {
            double brass = Amount(ItemKeys.Brass), scrap = Amount(ItemKeys.Scrap), powder = Amount(ItemKeys.Powder);
            double chem = Amount(ItemKeys.Chemicals), boxes = Amount(ItemKeys.Box9);
            var order = new PlanOrderCommand(ItemKeys.Box9, 1);
            _game.Enqueue(order);
            _game.Step(1);
            Assert.AreEqual(PlanOrderStatus.Ordered, order.Status);
            Assert.IsTrue(_game.Log.FindLatestContaining("CADENA 1 ORDENADA: 1 CAJAS 9MM. 6 PUESTOS, 32 CICLOS").IsValid,
                _game.Log.FindLatestContaining("CADENA").Message);

            _game.Step(_game.Calendar.TicksForCampaignSeconds(4 * 3600));
            Assert.AreEqual(boxes + 1, Amount(ItemKeys.Box9), 1e-9);
            Assert.AreEqual(0, Amount(ItemKeys.Ammo9), 1e-9, "Los 1000 cartuchos van a la caja.");
            Assert.AreEqual(0, Amount("cmp.casing.light"), 1e-9);
            Assert.AreEqual(0, Amount("cmp.bullet.light"), 1e-9);
            Assert.AreEqual(0, Amount("cmp.primer"), 1e-9);
            Assert.AreEqual(0, Amount(ItemKeys.EmptyCrate), 1e-9);
            Assert.AreEqual(brass - 3.5 - 0.18, Amount(ItemKeys.Brass), 1e-9, "7 tandas de vainas y 6 de fulminantes.");
            Assert.AreEqual(scrap - 6.3 - 2, Amount(ItemKeys.Scrap), 1e-9);
            Assert.AreEqual(powder - 0.4, Amount(ItemKeys.Powder), 1e-9);
            Assert.AreEqual(chem - 0.18, Amount(ItemKeys.Chemicals), 1e-9);
            Assert.AreEqual(0, _game.Context.Counters.Get(ProductionCounters.Wasted), 1e-9);
            Assert.AreEqual(1, _game.Context.Counters.Get(ProductionCounters.PlansOrdered), 1e-9);

            var press = new List<LogEntry>();
            _game.Log.Query(LogFilter.All, press);
            int blocks = press.Count(e => e.Message.Contains("PRENSA MANUAL 9MM DETENIDO"));
            Assert.LessOrEqual(blocks, 2, "La prensa informa al detenerse, no a cada entrega parcial.");
        }

        [Test]
        public void LockedFinalStageMakesTheChainInfeasible()
        {
            var order = new PlanOrderCommand(ItemKeys.Box556, 1);
            _game.Enqueue(order);
            _game.Step(1);
            Assert.AreEqual(PlanOrderStatus.Infeasible, order.Status);
            Assert.AreEqual(0, order.CyclesOrdered);
            Assert.AreEqual(0, _game.Context.Services.Get<ManualProductionState>().Stations.Sum(s => s.Pending), "Nada se ordena.");
            LogEntry log = _game.Log.FindLatestContaining("CADENA INVIABLE PARA 1 CAJAS 5.56MM");
            Assert.IsTrue(log.IsValid);
            Assert.AreEqual(Precedence.Priority, log.Precedence);
        }

        [Test]
        public void ChainLargerThanQueuesWaitsForTurnAndCompletes()
        {
            double boxes = Amount(ItemKeys.Box9);
            var order = new PlanOrderCommand(ItemKeys.Box9, 2);
            _game.Enqueue(order);
            _game.Step(1);
            Assert.AreEqual(PlanOrderStatus.Backlogged, order.Status);
            Assert.Less(order.CyclesOrdered, order.CyclesRequested);
            ChainOrderBook book = _game.Context.Services.Get<ChainOrderBook>();
            Assert.AreEqual(1, book.Orders.Count);
            Assert.AreEqual(10, book.BacklogOf("rec.manual.press.9mm"), "20 ciclos de prensa: 10 en cola, 10 esperan turno.");
            ManualStation press;
            _game.Context.Services.Get<ManualProductionState>().TryGet("rec.manual.press.9mm", out press);
            Assert.AreEqual(10, press.Pending, "Cola llena.");
            StringAssert.Contains("CICLOS EN ESPERA DE TURNO DE PUESTO", _game.Log.FindLatestContaining("CADENA 1 ORDENADA").Message);

            ProductionPlan next = _planning.PlanManual(_game.Context, Id(ItemKeys.Box9), 1);
            Assert.AreEqual(0, next.StepFor(Id("cmp.casing.light")).FromStock, 1e-9, "Lo que espera turno también compromete material.");

            var saves = new SaveSystem.SaveGameService(new SaveSystem.MemorySaveStorage(), new SaveSystem.SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveSystem.SaveReason.Manual));
            SaveSystem.LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                long ticks = _game.Calendar.TicksForCampaignSeconds(8 * 3600);
                _game.Step(ticks);
                load.Game.Step(ticks);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "El libro de cadenas se guarda y continúa igual.");
            }
            finally
            {
                load.Game?.Dispose();
            }

            Assert.AreEqual(0, book.Orders.Count);
            Assert.AreEqual(boxes + 2, Amount(ItemKeys.Box9), 1e-9);
            Assert.IsTrue(_game.Log.FindLatestContaining("CADENA 1: TODOS LOS CICLOS EN COLA DE PUESTO").IsValid);
        }

        [Test]
        public void CancellingAChainDropsOnlyCyclesWaitingTurn()
        {
            var order = new PlanOrderCommand(ItemKeys.Box9, 2);
            _game.Enqueue(order);
            _game.Step(1);
            int waiting = _game.Context.Services.Get<ChainOrderBook>().Find(order.Serial).Backlog;
            var cancel = new ChainCancelCommand(order.Serial);
            _game.Enqueue(cancel);
            _game.Step(1);
            Assert.IsTrue(cancel.Succeeded);
            Assert.AreEqual(waiting, cancel.Dropped);
            Assert.AreEqual(0, _game.Context.Services.Get<ChainOrderBook>().Orders.Count);
            ManualStation press;
            _game.Context.Services.Get<ManualProductionState>().TryGet("rec.manual.press.9mm", out press);
            Assert.AreEqual(10, press.Pending, "Lo ya en cola continúa.");
        }

        [Test]
        public void PlannerModelListsTargetsAndOrdersTheChain()
        {
            var model = new PlannerModel();
            model.Refresh(_game);
            Assert.AreEqual(ItemKeys.Box9, model.Targets[0].ItemKey, "De producto final a refinado.");
            Assert.IsFalse(model.Targets.Any(t => t.ItemKey == ItemKeys.Box556), "Sin autorización no se ofrece.");
            Assert.IsFalse(model.Targets.Any(t => t.ItemKey == ItemKeys.Scrap), "La materia prima se recoge, no se planifica.");
            Assert.AreEqual(1, model.Amount);
            Assert.IsTrue(model.CanOrder);
            Assert.AreEqual("PEDIDO: 1 CAJAS 9MM", model.TitleText);
            StringAssert.StartsWith("6 PUESTOS · 32 CICLOS", model.SummaryText);
            PlanRow casings = model.Rows.Single(r => r.ItemKey == "cmp.casing.light");
            Assert.AreEqual(2, casings.Depth);
            Assert.AreEqual(PlanRowState.Produce, casings.State);
            Assert.AreEqual("NECESARIO 1000 · EN BASE 300 · FABRICAR 700", casings.NeedText);
            StringAssert.StartsWith("EMBUTIDO DE VAINAS LIGERAS · 7 CICLO(S) · 56 MIN", casings.ActionText);
            Assert.AreEqual(PlanRowState.Covered, model.Rows.Single(r => r.ItemKey == ItemKeys.Brass).State);

            model.Select(ItemKeys.Ammo9);
            model.SetMultiplier(5);
            model.Refresh(_game);
            Assert.AreEqual(500, model.Amount, "×5 ciclos de 100 cartuchos.");

            Assert.IsNotNull(PlannerModel.Order(_game, model.SelectedKey, model.Amount));
            _game.Step(1);
            Assert.AreEqual(1, _game.Context.Counters.Get(ProductionCounters.PlansOrdered), 1e-9);

            model.Select(ItemKeys.Box9);
            model.SetMultiplier(5);
            model.Refresh(_game);
            Assert.IsNotNull(PlannerModel.Order(_game, model.SelectedKey, model.Amount));
            _game.Step(1);
            model.Refresh(_game);
            Assert.AreEqual(1, model.Chains.Count, "5 cajas no caben en las colas: queda una orden abierta.");
            StringAssert.StartsWith("CADENA 2 · 5 CAJAS 9MM · ", model.Chains[0].Text);
            StringAssert.EndsWith("EN ESPERA DE TURNO", model.Chains[0].Text);
            Assert.IsNotNull(PlannerModel.CancelChain(_game, model.Chains[0].Serial));
            _game.Step(1);
            model.Refresh(_game);
            Assert.AreEqual(0, model.Chains.Count);
        }

        [Test]
        public void ThePlannerRecomputesOnlyWhenWhatItReadsChangesAndWritesAsBefore()
        {
            // 0.0.85: el plan no se recalcula en cada ciclo, solo cuando cambia lo que lee; los textos se componen.
            var model = new PlannerModel();
            Dictionary<string, string> before = null;
            int kept = 0, changed = 0, cycles = 0, plans = 0;
            ProductionPlan last = null;
            void Check(string where)
            {
                model.Refresh(_game);
                var fresh = new PlannerModel();
                fresh.Select(model.SelectedKey);
                fresh.SetMultiplier(model.Multiplier);
                fresh.Refresh(_game);
                Dictionary<string, string> now = PanelTexts.Of(model);
                PanelTexts.AreEqual(PanelTexts.Of(fresh), now, where);
                AsBefore(model, where);
                PanelTexts.Kept(before, now, where, ref kept, ref changed);
                before = now;
                if (!ReferenceEquals(last, model.Plan)) plans++;
                last = model.Plan;
                cycles++;
            }

            void Watch(int minutes, string what)
            {
                for (int c = 0; c < minutes * _game.Config.TicksPerSecond; c++)
                {
                    _game.Step(1);
                    Check(what + ", ciclo " + _game.CurrentTick);
                }
            }

            Check("inicio");
            Watch(2, "en reposo");
            Assert.AreEqual(1, plans, "Sin nada que cambie lo que lee, el plan no se recalcula.");

            // Lo que no entra en el plan no lo recalcula; lo que entra, sí, también fuera de un ciclo.
            ProductionPlan plan = model.Plan;
            ItemId outside = _eco.Catalog.DisplayOrder.First(id => plan.StepFor(id) == null && _eco.Base.Capacity(id) > 10);
            _eco.Base.SetAmount(outside, _eco.Base.Get(outside) + 3);
            Check("otro artículo");
            Assert.AreSame(plan, model.Plan, "Un artículo que el plan no pide no lo recalcula.");
            _eco.Base.SetAmount(Id("cmp.casing.light"), 1000);
            Check("vainas");
            Assert.AreNotSame(plan, model.Plan);
            StringAssert.StartsWith("NECESARIO 1000 · EN BASE 1000 · FABRICAR 0", model.Rows.Single(r => r.ItemKey == "cmp.casing.light").NeedText);

            // Una cadena que espera turno: el libro y los puestos avanzan; el plan sigue lo proyectado.
            model.Select(ItemKeys.Box9);
            model.SetMultiplier(5);
            Check("×5");
            Assert.IsNotNull(PlannerModel.Order(_game, model.SelectedKey, model.Amount));
            int before5 = plans;
            Watch(30, "cadena");
            Assert.Greater(plans, before5, "Los ciclos que se despachan cambian lo proyectado.");
            Assert.Less(plans - before5, 30 * _game.Config.TicksPerSecond / 4, "Pero no en cada ciclo.");

            // Por debajo del millón, la cifra exacta; desde el millón, con prefijo.
            string selected = model.SelectedKey;
            int multiplier = model.Multiplier;
            model.Select(ItemKeys.Ammo9);
            model.SetMultiplier(10000);
            Check("un millón");
            Assert.AreEqual(1e6, model.Amount, "10.000 ciclos de 100 cartuchos.");
            StringAssert.StartsWith("NECESARIO 1.00 M · ", model.Rows.Single(r => r.ItemKey == ItemKeys.Ammo9).NeedText);
            model.Select(selected);
            model.SetMultiplier(multiplier);

            // Rendimiento por encima de 1 y una autorización nueva: sobrantes y otros productos.
            _game.Context.Modifiers.SetSource("test.planner", new[] { new StatModifier("manual.press.yield", ModifierKind.Multiply, 1.3) });
            Check("rendimiento");
            _game.Context.Services.Get<Retaguardia.Progression.Unlocks.UnlockState>().GrantSilently("unl.press.rifle");
            Check("autorización");
            model.Select(ItemKeys.Ammo9);
            model.SetMultiplier(10);
            Watch(5, "cartuchos");
            _eco.Base.SetAmount(Id(ItemKeys.Powder), 0);
            _eco.Base.SetAmount(Id(ItemKeys.Scrap), 0);
            Check("sin pólvora");
            Watch(5, "sin pólvora");
            TestContext.WriteLine(cycles + " refrescos · " + plans + " planes · conservó " + kept + ", cambió " + changed);
            Assert.Greater(kept, changed, "Lo que dice lo mismo sigue siendo la misma cadena.");
        }

        /// <summary>Los textos del planificador tal como se escribían antes de 0.0.85.</summary>
        private void AsBefore(PlannerModel model, string where)
        {
            ItemCatalog catalog = _eco.Catalog;
            string Fmt(double v) => v < 1e6 ? v.ToString("0.##", CultureInfo.InvariantCulture) : NumberFormatter.Format(v, NotationStyle.SiPrefix);
            string F0(double v) => v.ToString("0", CultureInfo.InvariantCulture);
            ProductionPlan plan = model.Plan;
            ItemId item = catalog.Require(model.SelectedKey);
            Assert.AreEqual("PEDIDO: " + ItemBundle.Single(item, model.Amount).Describe(catalog), model.TitleText, where);
            Assert.AreEqual(plan.Stations + " PUESTOS · " + plan.TotalCycles + " CICLOS · PLAZO MÁXIMO " + F0(plan.LeadSeconds) + " MIN (SIN SOLAPE DE FASES)", model.SummaryText, where);
            Assert.AreEqual(plan.Feasible ? "CADENA VIABLE CON MEDIOS DE BASE CENTRAL" : "CADENA INVIABLE: SIN MEDIOS PARA " + new ItemBundle(plan.Missing).Describe(catalog), model.StatusText, where);
            Assert.AreEqual(plan.Steps.Count, model.Rows.Count, where);
            for (int i = 0; i < plan.Steps.Count; i++)
            {
                PlanStep step = plan.Steps[i];
                PlanRow row = model.Rows[i];
                ItemDefinition def = catalog[step.Item];
                string unit = def.Unit.Length > 0 ? " " + def.Unit.ToUpperInvariant() : string.Empty;
                string at = where + " " + def.Id;
                Assert.AreEqual("NECESARIO " + Fmt(step.Required) + unit + " · EN BASE " + Fmt(step.FromStock) + unit + " · FABRICAR " + Fmt(step.ToProduce) + unit, row.NeedText, at);
                string action = step.Missing > 1e-9 ? "SIN MEDIOS: FALTAN " + Fmt(step.Missing) + unit
                    : step.Recipe != null && step.Cycles > 0 ? step.Recipe.Name + " · " + step.Cycles + " CICLO(S) · " + F0(step.StationSeconds) + " MIN"
                        + (step.Surplus > 1e-9 ? " · SOBRANTE " + Fmt(step.Surplus) + unit : string.Empty)
                    : "CUBIERTO CON EXISTENCIAS";
                Assert.AreEqual(action, row.ActionText, at);
            }

            ChainOrderBook book = _game.Context.Services.Get<ChainOrderBook>();
            Assert.AreEqual(book.Orders.Count, model.Chains.Count, where);
            for (int i = 0; i < book.Orders.Count; i++)
            {
                ChainOrder order = book.Orders[i];
                int total = order.TotalCycles, backlog = order.Backlog;
                Assert.AreEqual("CADENA " + order.Serial + " · " + ItemBundle.Single(catalog.Require(order.ItemKey), order.Amount).Describe(catalog) + " · " + (total - backlog) + "/" + total
                    + " CICLOS DESPACHADOS · " + backlog + " EN ESPERA DE TURNO", model.Chains[i].Text, where);
            }
        }

        [Test]
        public void CatalogSummaryCountsTheChain()
        {
            StringAssert.Contains("68 RECETAS", GameCatalog.LoadDefault().Summary());
        }

        private void AssertStep(ProductionPlan plan, string key, string recipe, int cycles, int depth)
        {
            PlanStep step = plan.StepFor(Id(key));
            Assert.IsNotNull(step, key);
            Assert.AreEqual(recipe, step.Recipe?.Id, key);
            Assert.AreEqual(cycles, step.Cycles, key);
            Assert.AreEqual(depth, step.Depth, key + " profundidad");
        }
    }
}
