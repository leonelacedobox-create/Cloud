using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Storage;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Manual;
using Retaguardia.Industry.Recycling;
using Retaguardia.Industry.Telemetry;
using Retaguardia.Logistics.Dock;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;

namespace Retaguardia.Tests
{
    /// <summary>0.0.20: plano de fábrica (nodos, flujos, semáforo, limitantes, filtro de cadena, ficha y balance).</summary>
    public sealed class FactoryFlowTests
    {
        private const string Press9 = "rec.auto.press.9mm";
        private const string Press556 = "rec.auto.press.556";
        private const string Pack9 = "rec.auto.pack.9mm";

        private GameManager _game;
        private EconomyState _eco;
        private LineState _lines;
        private FactoryFlowModel _model;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _eco = _game.Context.Services.Get<EconomyState>();
            _lines = _game.Context.Services.Get<LineState>();
            _model = new FactoryFlowModel();
            _tps = _game.Config.TicksPerSecond;
            Grant("unl.lines.press", "unl.lines.pack");
            Stock();
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private void SetAmount(string key, double amount) => _eco.Base.SetAmount(_eco.Catalog.Require(key), amount);

        private double Amount(string key) => _eco.Base.Get(_eco.Catalog.Require(key));

        private void Seconds(double seconds) => _game.Step((long)System.Math.Round(seconds * _tps));

        private void Grant(params string[] unlocks)
        {
            UnlockState state = _game.Context.Services.Get<UnlockState>();
            foreach (string u in unlocks) state.GrantSilently(u);
        }

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        /// <summary>Materia prima holgada para prensas y empaquetado.</summary>
        private void Stock()
        {
            SetAmount(ItemKeys.Scrap, 480);
            SetAmount(ItemKeys.Brass, 190);
            SetAmount("cmp.primer", 30000);
            SetAmount(ItemKeys.Powder, 140);
            SetAmount("cmp.crate", 30);
        }

        private ProductionLine Build(string type, string recipe)
        {
            Stock();
            BuildLineCommand cmd = Run(new BuildLineCommand(type, recipe));
            Assert.AreEqual(LineOrderStatus.Done, cmd.Status, cmd.Status.ToString());
            ProductionLine line;
            Assert.IsTrue(_lines.TryGet(cmd.LineKey, out line));
            Stock();
            return line;
        }

        private FlowNode Node(string id)
        {
            _model.Refresh(_game);
            FlowNode n = _model.Find(id);
            Assert.IsNotNull(n, "Nodo ausente: " + id);
            return n;
        }

        private FlowMaterialRow Material(string key) => _model.Materials.Single(m => m.ItemKey == key);

        [Test]
        public void TelemetryKeepsLoadAndStatusSharePerLine()
        {
            ProductionLine press = Build("line.press", Press9);
            Seconds(40);
            ProductionTelemetry telemetry = _game.Context.Services.Get<ProductionTelemetry>();
            Assert.GreaterOrEqual(telemetry.LineSamples(0), 40);
            Assert.Greater(telemetry.LineLoad(0), 0.9, "Prensa con material: plena carga.");
            Assert.AreEqual(0, telemetry.LineShare(0, LineStatus.Starved), 1e-9);

            SetAmount(ItemKeys.Brass, 0);
            Seconds(30);
            Assert.AreEqual(LineStatus.Starved, press.Status);
            Assert.Greater(telemetry.LineShare(0, LineStatus.Starved), 0.3);
            Assert.Less(telemetry.LineLoad(0), 0.8);
            Assert.AreEqual(0, telemetry.LineSamples(1), "Sin segunda línea no hay muestras en su posición.");
        }

        [Test]
        public void PlanPlacesLinesByTierAndLinksThemByMaterial()
        {
            ProductionLine press = Build("line.press", Press9);
            ProductionLine pack = Build("line.pack", Pack9);
            Seconds(2);
            FlowNode p = Node(press.Key);
            FlowNode k = Node(pack.Key);
            Assert.IsTrue(_model.Visible);
            Assert.AreEqual(2, _model.Nodes.Count);
            Assert.AreEqual(FlowNodeKind.Line, p.Kind);
            Assert.AreEqual(press.Callsign, p.Code);
            Assert.AreEqual("9MM", p.Title);
            Assert.Less(p.Column, k.Column, "La caja va en un escalón posterior al cartucho.");
            Assert.AreEqual(2, _model.ColumnCount);
            Assert.AreEqual(1, _model.Edges.Count);
            FlowEdge e = _model.Edges[0];
            Assert.AreEqual(ItemKeys.Ammo9, e.ItemKey);
            Assert.AreSame(p, _model.Nodes[e.From]);
            Assert.AreSame(k, _model.Nodes[e.To]);
            Assert.IsFalse(e.Backward);
            Assert.AreEqual(1, e.FromSlots);
            Assert.AreEqual(1, e.ToSlots);
            StringAssert.StartsWith("PLANO: 2 NODOS", _model.SummaryText);
            StringAssert.Contains("1 FLUJOS", _model.SummaryText);
            Assert.IsTrue(_model.Materials.Any(m => m.ItemKey == ItemKeys.Ammo9));
            Assert.IsTrue(_model.Materials.Any(m => m.ItemKey == ItemKeys.Box9));
            Assert.AreEqual(new[] { "ESCALÓN 3", "ESCALÓN 4" }, _model.ColumnTitles.ToArray());
        }

        [Test]
        public void StarvedConsumerTurnsItsInputFlowAndMaterialRed()
        {
            ProductionLine press = Build("line.press", Press9);
            ProductionLine pack = Build("line.pack", Pack9);
            SetAmount(ItemKeys.Ammo9, 0);
            Run(new ToggleLineCommand(press.Key, false));
            Seconds(3);
            Assert.AreEqual(LineStatus.Starved, pack.Status);
            FlowNode k = Node(pack.Key);
            Assert.AreEqual(FlowState.Critical, k.State);
            StringAssert.StartsWith("SIN MATERIAL · ", k.StatusText);
            StringAssert.Contains(_eco.Catalog[_eco.Catalog.Require(ItemKeys.Ammo9)].Abbreviation, k.StatusText);
            Assert.AreEqual(FlowState.Idle, Node(press.Key).State, "Parada por orden: gris.");
            Assert.AreEqual(FlowState.Critical, _model.Edges[0].State);
            FlowMaterialRow rounds = Material(ItemKeys.Ammo9);
            Assert.AreEqual(FlowState.Critical, rounds.State);
            Assert.AreEqual("FALTA EN 1 PUESTO", rounds.ReasonText);
            Assert.AreEqual(1, _model.Stopped);
            Assert.AreEqual(1, _model.Waiting);
            StringAssert.Contains("1 DETENIDO ", _model.SummaryText);
        }

        [Test]
        public void ProducerWithoutRoomMarksItsOutputRed()
        {
            ProductionLine press = Build("line.press", Press9);
            ProductionLine pack = Build("line.pack", Pack9);
            Run(new ToggleLineCommand(pack.Key, false));
            Run(new SetStockLimitCommand(EconomyState.BaseLocationId, ItemKeys.Ammo9, 100));
            Seconds(20);
            Assert.AreEqual(LineStatus.OutputBlocked, press.Status);
            FlowNode p = Node(press.Key);
            Assert.AreEqual(FlowState.Critical, p.State);
            StringAssert.StartsWith("SIN ESPACIO · ", p.StatusText);
            Assert.AreEqual(FlowState.Critical, _model.Edges[0].State, "El productor bloqueado tiñe su salida.");
            FlowMaterialRow rounds = Material(ItemKeys.Ammo9);
            Assert.AreEqual(FlowState.Critical, rounds.State);
            Assert.AreEqual("SIN HUECO PARA 1 PUESTO", rounds.ReasonText);
            _model.Select(press.Key);
            _model.Refresh(_game);
            Assert.IsTrue(_model.Inspect.Any(r => r.State == FlowState.Critical && r.Text.StartsWith("SALE ") && r.Text.Contains("LÍMITE")),
                string.Join(" | ", _model.Inspect.Select(r => r.Text)));
        }

        [Test]
        public void LineAtFullLoadWithStarvedConsumersIsLimiting()
        {
            ProductionLine press = Build("line.press", Press9);
            ProductionLine pack = Build("line.pack", Pack9);
            for (int i = 0; i < 40; i++)
            {
                Stock();
                Seconds(1);
            }

            ProductionTelemetry telemetry = _game.Context.Services.Get<ProductionTelemetry>();
            Assert.Greater(telemetry.LineLoad(0), FactoryFlowModel.FullLoad, "La prensa no para.");
            Assert.Greater(telemetry.LineShare(1, LineStatus.Starved), FactoryFlowModel.StarvedShare, "La empaquetadora espera cartuchos.");
            FlowNode p = Node(press.Key);
            Assert.IsTrue(p.Limiting);
            Assert.AreEqual(FlowState.Warning, p.State);
            Assert.AreEqual("A PLENA CARGA · LIMITANTE", p.StatusText);
            Assert.IsFalse(Node(pack.Key).Limiting);
            Assert.AreEqual(1, _model.LimitingCount);
            StringAssert.Contains("LIMITANTE " + press.Callsign + " (9MM)", _model.SummaryText);
            _model.Select(press.Key);
            _model.Refresh(_game);
            Assert.IsTrue(_model.Inspect.Any(r => r.Text.StartsWith("LIMITANTE: ") && r.State == FlowState.Warning));
            Assert.IsTrue(_model.Inspect.Any(r => r.Text.StartsWith("ÚLTIMA HORA: CARGA ")));

            // Con el consumidor parado por orden no hay víctimas: no hay limitante.
            Run(new ToggleLineCommand(pack.Key, false));
            _model.Refresh(_game);
            Assert.IsFalse(_model.Find(press.Key).Limiting, "Sin consumidores sin material no hay limitante.");
        }

        [Test]
        public void ChainFilterHighlightsOnlyTheUpstreamOfTheChosenBox()
        {
            Grant("unl.press.rifle");
            ProductionLine press9 = Build("line.press", Press9);
            ProductionLine press556 = Build("line.press", Press556);
            ProductionLine pack = Build("line.pack", Pack9);
            _model.Refresh(_game);
            Assert.IsTrue(_model.Nodes.All(n => n.Highlighted));
            Assert.AreEqual(7, _model.Chains.Count, "TODAS y las seis cajas.");
            Assert.IsTrue(_model.Chains[0].Selected);

            _model.SelectChain(ItemKeys.Box556);
            Assert.IsFalse(Node(press9.Key).Highlighted);
            Assert.IsFalse(Node(pack.Key).Highlighted);
            Assert.IsTrue(Node(press556.Key).Highlighted);
            Assert.IsFalse(_model.Edges.Single().Highlighted);
            Assert.IsTrue(_model.Materials.Single(m => m.ItemKey == ItemKeys.Ammo556).Highlighted);
            Assert.IsFalse(_model.Materials.Single(m => m.ItemKey == ItemKeys.Box9).Highlighted);
            Assert.IsTrue(_model.Materials.Single(m => m.ItemKey == ItemKeys.Brass).Highlighted, "El latón está aguas arriba de 5.56.");
            Assert.IsTrue(_model.Chains.Single(c => c.ItemKey == ItemKeys.Box556).Selected);

            _model.SelectChain(ItemKeys.Box9);
            Assert.IsTrue(Node(press9.Key).Highlighted);
            Assert.IsTrue(Node(pack.Key).Highlighted);
            Assert.IsFalse(Node(press556.Key).Highlighted);
            Assert.IsTrue(_model.Edges.Single().Highlighted);

            _model.SelectChain(null);
            Assert.IsTrue(Node(press556.Key).Highlighted);
        }

        [Test]
        public void ManualStationsShowWhileInUseAndForAnHourAfter()
        {
            _model.Refresh(_game);
            Assert.IsFalse(_model.Visible);
            StringAssert.Contains("SIN UNIDADES", _model.SummaryText);

            SetAmount(ItemKeys.Scrap, 100);
            Run(new ManualOrderCommand("rec.manual.scrap", 1));
            FlowNode n = Node("rec.manual.scrap");
            Assert.AreEqual(FlowNodeKind.Manual, n.Kind);
            Assert.AreEqual("MAN", n.Code);
            Assert.AreEqual(FlowState.Normal, n.State);
            Assert.AreEqual("EN CICLO", n.StatusText);
            Seconds(10);
            n = Node("rec.manual.scrap");
            Assert.AreEqual(FlowState.Idle, n.State, "Ciclo cumplido: en espera durante la hora siguiente.");
            Seconds(61);
            _model.Refresh(_game);
            Assert.IsNull(_model.Find("rec.manual.scrap"));
            Assert.IsFalse(_model.Visible);
        }

        [Test]
        public void SelectionInspectsLineAndIssuesItsOrders()
        {
            ProductionLine press = Build("line.press", Press9);
            Seconds(3);
            _model.Refresh(_game);
            StringAssert.StartsWith("SELECCIONE", _model.InspectTitle);
            Assert.IsFalse(_model.InspectIsLine);

            _model.Select(press.Key);
            _model.Refresh(_game);
            Assert.IsTrue(_model.Find(press.Key).Selected);
            StringAssert.StartsWith(press.Callsign + " · ", _model.InspectTitle);
            Assert.IsTrue(_model.InspectIsLine);
            Assert.AreEqual("PARAR LÍNEA", _model.ToggleText);
            StringAssert.StartsWith("+ MÁQUINA · ", _model.ExpandText);
            StringAssert.StartsWith("ESTADO: EN MARCHA", _model.Inspect[0].Text);
            Assert.IsTrue(_model.Inspect.Any(r => r.Text.StartsWith("ENTRA ")));
            Assert.IsTrue(_model.Inspect.Any(r => r.Text.StartsWith("SALE ")));
            Assert.IsTrue(_model.Inspect.Any(r => r.Text == "ABASTECE A: NADIE EN EL PLANO: VA AL ALMACÉN"));

            // 0.0.81: al recomponerse, la ficha reutiliza sus filas, también tras soltar la línea y volver a elegirla.
            FlowInspectRow[] rows = _model.Inspect.ToArray();
            _model.Select(press.Key);
            Seconds(1);
            _model.Refresh(_game);
            Assert.IsNull(_model.SelectedId);
            _model.Select(press.Key);
            Seconds(1);
            _model.Refresh(_game);
            StringAssert.StartsWith("ESTADO: EN MARCHA", _model.Inspect[0].Text);
            Assert.Greater(_model.Inspect.Count, 2);
            for (int i = 0; i < System.Math.Min(rows.Length, _model.Inspect.Count); i++) Assert.AreSame(rows[i], _model.Inspect[i], "fila " + i);

            Assert.IsNotNull(_model.ToggleSelected(_game));
            _game.Step(1);
            Assert.IsFalse(press.Enabled);
            _model.Refresh(_game);
            Assert.AreEqual("PONER EN MARCHA", _model.ToggleText);
            Assert.AreEqual(FlowState.Idle, _model.Find(press.Key).State);

            _model.Select(press.Key);
            _model.Refresh(_game);
            Assert.IsNull(_model.SelectedId, "Pulsar el nodo seleccionado lo deselecciona.");
            Assert.IsNull(_model.ToggleSelected(_game));
        }

        [Test]
        public void DockAndRemittanceNodesFollowTheirAuthorizations()
        {
            ProductionLine pack = Build("line.pack", Pack9);
            _model.Refresh(_game);
            Assert.IsNull(_model.Find(FactoryFlowModel.DockId));
            Assert.IsNull(_model.Find(FactoryFlowModel.RemittanceId));

            Grant(DockState.Unlock, RecyclingState.Unlock);
            FlowNode dock = Node(FactoryFlowModel.DockId);
            FlowNode front = Node(FactoryFlowModel.RemittanceId);
            Assert.AreEqual("MUE", dock.Code);
            Assert.AreEqual("FRENTE", front.Code);
            Assert.AreEqual(0, front.Column, "Las remesas entran en el primer escalón.");
            Assert.Greater(dock.Column, _model.Find(pack.Key).Column, "El palé va después de la caja.");
            Assert.IsTrue(_model.Edges.Any(e => _model.Nodes[e.From].Id == pack.Key && _model.Nodes[e.To] == dock && e.ItemKey == ItemKeys.Box9));
            Assert.AreEqual(FlowState.Normal, front.State);
            StringAssert.StartsWith("PRÓXIMA EN ", front.MetricText);
        }

        [Test]
        public void RevisionOnlyChangesWithTheStructure()
        {
            ProductionLine press = Build("line.press", Press9);
            _model.Refresh(_game);
            int revision = _model.Revision;
            Seconds(5);
            _model.Refresh(_game);
            _model.Refresh(_game);
            Assert.AreEqual(revision, _model.Revision, "Cambios de estado no rehacen el plano.");

            Build("line.pack", Pack9);
            _model.Refresh(_game);
            Assert.AreNotEqual(revision, _model.Revision);
            revision = _model.Revision;
            Run(new RetoolLineCommand(press.Key, "rec.auto.primer"));
            _model.Refresh(_game);
            Assert.AreNotEqual(revision, _model.Revision, "Otro utillaje cambia los flujos.");
        }

        [Test]
        public void RefreshLeavesSimulationUntouchedAndFeedsTheDashboard()
        {
            Build("line.press", Press9);
            Build("line.pack", Pack9);
            Seconds(5);
            ulong before = _game.ComputeStateHash();
            _model.Select(_lines.Lines[0].Key);
            _model.SelectChain(ItemKeys.Box9);
            for (int i = 0; i < 5; i++) _model.Refresh(_game);
            Assert.AreEqual(before, _game.ComputeStateHash());

            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(_game);
            StringAssert.StartsWith("PLANO: ", dashboard.FactoryText);
            Assert.IsTrue(dashboard.FactoryAlert, "La empaquetadora espera el lote de cartuchos de la prensa.");
        }

        [Test]
        public void AWornFurnaceThatFinishesWarmingSaysItsWear()
        {
            // Antes de la 0.0.81 la firma del estado no distinguía el precalentamiento en una línea gastada: al acabar de
            // precalentar seguía diciendo «PRECALENTANDO» mientras un plano recién creado decía «EN MARCHA · DESGASTE 75%».
            Grant("unl.lines.foundry");
            SetAmount(ItemKeys.Scrap, 500);
            SetAmount(ItemKeys.Brass, 150);
            BuildLineCommand cmd = Run(new BuildLineCommand("line.foundry"));
            Assert.AreEqual(LineOrderStatus.Done, cmd.Status, cmd.Status.ToString());
            JsonObject state = _lines.CaptureState();
            JsonArray saved = state.GetArray("lines");
            Assert.AreEqual(1, saved.Count);
            saved[0].AsObject().Set("wear", 0.75).Set("policy", 0.9).Set("heat", 0.9);
            _lines.RestoreState(state, new RestoreContext(_game.Context));
            ProductionLine line = _lines.Lines[0];
            Assert.IsTrue(line.WarmingUp);

            bool warming = false, worn = false;
            for (int i = 0; i < 12; i++)
            {
                _model.Refresh(_game);
                var fresh = new FactoryFlowModel();
                fresh.Refresh(_game);
                FlowNode node = _model.Nodes.First(n => n.Id == line.Key);
                Assert.AreEqual(fresh.Nodes.First(n => n.Id == line.Key).StatusText, node.StatusText, "segundo " + i);
                warming |= node.StatusText == "PRECALENTANDO";
                worn |= warming && node.StatusText.StartsWith("EN MARCHA · DESGASTE ");
                Seconds(1);
            }

            Assert.IsTrue(warming && worn, "Pasa del precalentamiento a la marcha con desgaste.");
        }

        [Test]
        public void HoursFormatting()
        {
            Assert.AreEqual("35 MIN", FactoryFlowModel.Hours(35 / 60.0));
            Assert.AreEqual("2.4 H", FactoryFlowModel.Hours(2.4));
            Assert.AreEqual("> 99 H", FactoryFlowModel.Hours(double.PositiveInfinity));
            Assert.AreEqual("9MM", FactoryFlowModel.ShortName("CARTUCHOS 9MM"));
            Assert.AreEqual("PALÉS VACÍOS", FactoryFlowModel.ShortName("PALÉS VACÍOS"));
        }
    }
}
