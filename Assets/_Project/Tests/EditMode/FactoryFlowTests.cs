using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Persistence;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Storage;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Manual;
using Retaguardia.Industry.Planning;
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

            // 0.0.94: al recomponerse, la ficha reutiliza sus filas, también tras soltar la línea y volver a elegirla.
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

            // El cuadro de mando lleva el plano «solo resumen» (0.0.94): los mismos nodos, sin sus textos, cadenas ni ficha.
            var factory = (FactoryFlowModel)typeof(ProductionDashboardModel).GetField("_factory", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(dashboard);
            Assert.AreEqual(_model.Nodes.Count, factory.Nodes.Count);
            Assert.IsTrue(factory.Nodes.All(n => n.MetricText.Length == 0), "Sin los textos de los nodos.");
            Assert.AreEqual(0, factory.Chains.Count + factory.Inspect.Count, "Sin cadenas ni ficha.");
            Assert.AreEqual(_model.ShortText, dashboard.FactoryText);
        }

        [Test]
        public void AWornFurnaceThatFinishesWarmingSaysItsWear()
        {
            // Antes de la 0.0.94 la firma del estado no distinguía el precalentamiento en una línea gastada: al acabar de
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

        [Test]
        public void TheFactoryPlanComposesItsSummaryAndItsCardAndKeepsTheStringsThatSayTheSame()
        {
            var seen = new HashSet<string>();
            var check = new FactoryFlowPanelCheck(seen);
            FactoryFlowModel plan = check.Model;
            void Look(string where) => check.Check(_game, where);
            void Card(string where)
            {
                // Cada nodo en la ficha, uno tras otro, y al final ninguno.
                foreach (string id in plan.Nodes.Select(n => n.Id).ToList())
                {
                    plan.Select(id);
                    Look(where + " · " + id);
                }

                if (plan.SelectedId != null) plan.Select(plan.SelectedId);
                Look(where + " · sin ficha");
            }

            Look("sin unidades");
            ProductionLine press = Build("line.press", Press9);
            plan.Select(press.Key);
            Look("la prensa recién construida");
            ProductionTelemetry telemetry = _game.Context.Services.Get<ProductionTelemetry>();
            for (int i = 0; i < 10 && telemetry.LineSamples(0) < 2; i++) Seconds(1);
            Assert.AreEqual(2, telemetry.LineSamples(0), "Con dos muestras ya dice la última hora.");
            Look("la prensa con dos muestras");
            StringAssert.StartsWith("ÚLTIMA HORA: CARGA ", plan.Inspect[2].Text);
            Seconds(3);
            Look("la prensa con telemetría");
            ProductionLine pack = Build("line.pack", Pack9);
            for (int i = 1; i <= 40; i++)
            {
                Stock();
                Seconds(1);
                if (i % 10 == 0) Card("prensa y empaquetadora +" + i + " S");
            }

            // Otra prensa, parada por orden: un nodo más en espera y un flujo más, y la línea corta dice lo mismo.
            Stock();
            Look("antes de la prensa de reserva");
            ProductionLine spare = Build("line.press", Press9);
            Run(new ToggleLineCommand(spare.Key, false));
            Look("la prensa de reserva parada");
            Assert.IsTrue(seen.Contains("resumen distinto con la misma línea corta"), plan.SummaryText);

            // Dos puestos manuales que dan latón: la ficha de la prensa los nombra una vez.
            SetAmount(ItemKeys.Scrap, 500);
            Run(new ManualOrderCommand("rec.manual.scrap", 3));
            Run(new ManualOrderCommand("rec.manual.smelt.brass", 3));
            Card("puestos manuales");
            // Y un tercero que solo consume latón: los dos que lo dan, y el repetido es el primero.
            Run(new ManualOrderCommand("rec.manual.casing.light", 3));
            Card("tres puestos manuales");

            // Muelle y remesas, con el paletizado en marcha y suspendido.
            Grant(DockState.Unlock, RecyclingState.Unlock);
            Card("recién concedidos el muelle y las remesas");
            Seconds(2);
            Card("muelle y remesas");
            Run(new SetDockActiveCommand(false));
            Card("paletizado suspendido");

            // La empaquetadora parada, la prensa sin hueco para su salida y, después, la empaquetadora sin material.
            Run(new ToggleLineCommand(pack.Key, false));
            Run(new SetStockLimitCommand(EconomyState.BaseLocationId, ItemKeys.Ammo9, 100));
            Seconds(20);
            Card("prensa sin hueco");
            Run(new SetStockLimitCommand(EconomyState.BaseLocationId, ItemKeys.Ammo9, 1e9));
            Run(new ToggleLineCommand(press.Key, false));
            Run(new ToggleLineCommand(pack.Key, true));
            SetAmount(ItemKeys.Ammo9, 0);
            Seconds(3);
            Card("empaquetadora sin material");

            // La prensa ampliada con su ficha abierta: la máquina siguiente cuesta más.
            plan.Select(press.Key);
            Look("la prensa antes de ampliarla");
            string nextMachine = plan.ExpandText;
            SetAmount(ItemKeys.Scrap, 500);
            SetAmount(ItemKeys.Brass, 200);
            Assert.AreEqual(LineOrderStatus.Done, Run(new ExpandLineCommand(press.Key)).Status);
            Look("la prensa recién ampliada");
            StringAssert.StartsWith("+ MÁQUINA · ", plan.ExpandText);
            Assert.AreNotEqual(nextMachine, plan.ExpandText, "La máquina siguiente cuesta más.");
            Card("prensa ampliada");

            // La prensa al máximo de máquinas.
            JsonObject state = _lines.CaptureState();
            foreach (JsonValue v in state.GetArray("lines").Items)
            {
                JsonObject o = v.AsObject();
                if (o.GetString("type", null) == press.Definition.Id) o.Set("machines", press.MaxMachines);
            }

            _lines.RestoreState(state, new RestoreContext(_game.Context));
            press = _lines.Lines.Single(l => l.Key == press.Key);
            Assert.IsFalse(press.CanExpand);
            Run(new ToggleLineCommand(press.Key, true));
            Seconds(2);
            Card("prensa al máximo");

            // Dos cadenas limitadas a la vez: «+1».
            TearDown();
            SetUp();
            Grant("unl.press.rifle");
            Build("line.press", Press9);
            Build("line.pack", Pack9);
            Build("line.press", Press556);
            Build("line.pack", "rec.auto.pack.556");
            for (int i = 1; i <= 60; i++)
            {
                Stock();
                Seconds(1);
                if (i % 15 == 0) Card("dos cadenas +" + i + " S");
            }

            string[] required =
            {
                "sin unidades", "visible", "un detenido", "varios detenidos", "limitante", "ficha vacía", "línea", "línea sin telemetría", "línea con telemetría",
                "línea limitante", "ampliable", "al máximo", "en marcha", "parada", "manual", "muelle", "muelle suspendido", "remesas", "entra", "entra con falta",
                "sale", "sale sin hueco con motivo", "nadie abastece", "nadie recibe", "abastecido", "abastece", "vecino repetido",
                "resumen distinto con la misma línea corta", "vecino repetido el primero",
            };
            foreach (string r in required) Assert.IsTrue(seen.Contains(r), "Sin pasar por «" + r + "»: " + string.Join(", ", seen.OrderBy(x => x)));
            string counts = " (" + check.Checks + " comprobaciones, " + check.Kept + " conservadas, " + check.Changed + " cambiadas, " + check.Held + " iguales)";
            Assert.Greater(check.Checks, 70, counts);
            Assert.Greater(check.Kept, 100, "Lo que dice lo mismo conserva su cadena" + counts);
            Assert.Greater(check.Held, 800, counts);
            Assert.Greater(check.SummaryKept, 80, "El plano del cuadro de mando conserva su línea" + counts);
            Assert.Greater(check.SummaryChanged, 15, counts);
        }

        /// <summary>Todo el catálogo en existencias: cualquier línea se puede construir o reequipar.</summary>
        private void Plenty()
        {
            for (int i = 0; i < _eco.Catalog.Count; i++) _eco.Base.SetAmount(_eco.Catalog.Require(_eco.Catalog[i].Id), 5000);
        }

        private ProductionLine Raise(string type, string recipe)
        {
            Plenty();
            BuildLineCommand cmd = Run(new BuildLineCommand(type, recipe));
            Assert.AreEqual(LineOrderStatus.Done, cmd.Status, type + " " + recipe + ": " + cmd.Status);
            ProductionLine line;
            Assert.IsTrue(_lines.TryGet(cmd.LineKey, out line));
            Plenty();
            return line;
        }

        private void Retool(ProductionLine line, string recipe)
        {
            Plenty();
            Run(new RetoolLineCommand(line.Key, recipe));
            Seconds(120);
            Plenty();
        }

        /// <summary>
        /// El plano se redispone (0.0.94) reutilizando sus listas, sus aristas y sus comparaciones: en cada cambio de su
        /// estructura, al crecer y al menguar, con productores que comparten salida (y dos consumidores que piden sus dos
        /// artículos en órdenes contrarios), empates de baricentro entre recetas
        /// distintas y entre la misma, retornos, el muelle, las remesas, un puesto manual que aparece y se va, un escalón
        /// que se vacía y un filtro de cadena, queda como lo disponía el código de antes y como lo dispone un plano recién
        /// creado.
        /// </summary>
        [Test]
        public void TheFactoryPlanLaysItselfOutAsBefore()
        {
            Grant("unl.lines.foundry", "unl.lines.refinery", "unl.lines.diesel", "unl.lines.workshop", "unl.lines.heavy", "unl.lines.explosives", "unl.press.rifle", "unl.press.127");
            RecipeGraph graph = _game.Context.Services.Get<ProductionPlanning>().Graph;
            int checks = 0, shrank = 0, emptied = 0, backward = 0, shared = 0, crowded = 0, revisions = 0, lastEdges = 0, lastColumns = 0, lastRevision = _model.Revision;
            Action<string> check = where =>
            {
                _model.Refresh(_game);
                var fresh = new FactoryFlowModel();
                fresh.SelectChain(_model.ChainKey);
                fresh.Refresh(_game);
                string now = FactoryLayoutBefore.Now(_model);
                Assert.AreEqual(FactoryLayoutBefore.Before(_model, graph), now, where);
                Assert.AreEqual(FactoryLayoutBefore.Now(fresh), now, where + " (recién creado)");
                checks++;
                if (_model.Revision != lastRevision) revisions++;
                if (_model.Edges.Count < lastEdges) shrank++;
                if (_model.ColumnCount < lastColumns) emptied++;
                lastRevision = _model.Revision;
                lastEdges = _model.Edges.Count;
                lastColumns = _model.ColumnCount;
                if (_model.Edges.Any(e => e.Backward)) backward++;
                if (_model.Edges.Any(e => e.FromSlots > 1 && e.ToSlots > 1)) shared++;
                if (_model.RowCount > 2) crowded++;
            };

            ProductionLine a = Raise("line.press", Press9);
            check("una prensa");
            SetAmount(ItemKeys.Scrap, 100);
            SetAmount(ItemKeys.Brass, 100); // con sitio para lo que saca: un puesto bloqueado no se va
            Run(new ManualOrderCommand("rec.manual.scrap", 1));
            check("una prensa y un puesto manual en el primer escalón");
            Seconds(71);
            Plenty();
            check("el primer escalón se vacía");
            ProductionLine b = Raise("line.press", Press9);
            check("dos prensas con la misma receta");
            Raise("line.pack", Pack9);
            check("empaquetado");
            ProductionLine salvage = Raise("line.foundry", "rec.auto.salvage");
            check("salvamento");
            ProductionLine smelt = Raise("line.foundry", "rec.auto.smelt.brass");
            check("fundición de latón");
            Raise("line.workshop", "rec.auto.parts");
            check("taller: chatarra y latón del salvamento en el orden contrario al de la prensa");
            Raise("line.refinery", "rec.auto.reagents");
            Raise("line.refinery", "rec.auto.powder");
            check("refinería");
            ProductionLine c = Raise("line.press", "rec.auto.primer");
            check("fulminantes");
            Retool(b, Press556);
            check("reequipada a 5,56");
            Raise("line.pack", "rec.auto.pack.556");
            check("empaquetado de 5,56");
            Raise("line.diesel", "rec.auto.crude.pump");
            Raise("line.diesel", "rec.auto.diesel");
            check("destilería");
            Raise("line.foundry", "rec.auto.crate");
            Raise("line.explosives", "rec.auto.tnt");
            Raise("line.explosives", "rec.auto.warhead");
            check("cajas y explosivos");
            Grant(DockState.Unlock, RecyclingState.Unlock);
            check("muelle y remesas");
            Raise("line.foundry", "rec.auto.melt.spent");
            Raise("line.recycling", "rec.auto.recondition.light");
            check("reciclado");
            Retool(a, "rec.auto.press.9mm.rc");
            check("prensa de vainas recuperadas");
            Run(new ManualOrderCommand("rec.manual.scrap", 1));
            check("puesto manual");
            _model.SelectChain(ItemKeys.Box9);
            check("cadena de 9 mm");
            Retool(smelt, "rec.auto.link");
            check("eslabones en vez de latón");
            Seconds(61);
            check("el puesto manual se va");
            _model.SelectChain(null);
            Retool(salvage, "rec.auto.crate");
            Retool(c, Press9);
            check("sin fulminantes ni salvamento");
            Retool(c, "rec.auto.primer");
            Retool(smelt, "rec.auto.smelt.brass");
            check("vuelven");

            string counts = " (" + checks + " comprobaciones, " + revisions + " redisposiciones, " + shrank + " menguas, " + emptied + " columnas vaciadas, " + backward + " con retornos, " + shared + " con puertos compartidos, " + crowded + " con más de dos filas)";
            Assert.AreEqual(23, checks, counts);
            Assert.GreaterOrEqual(revisions, 20, counts);
            Assert.Greater(emptied, 0, counts);
            Assert.GreaterOrEqual(shrank, 2, counts);
            Assert.Greater(shared, 5, counts);
            Assert.Greater(crowded, 5, counts);
            Assert.Greater(backward, 0, counts);
        }

        /// <summary>
        /// Redisponer el plano (0.0.94) no asigna: con trece nodos y sus flujos, 200 redisposiciones seguidas lo dejan como
        /// estaba, con las mismas aristas.
        /// </summary>
        [Test]
        public void TheFactoryPlanLaysItselfOutAgainWithoutAllocating()
        {
            Grant("unl.lines.foundry", "unl.lines.refinery", "unl.lines.heavy", "unl.lines.explosives", "unl.press.rifle", "unl.press.127", "unl.recycling", DockState.Unlock, RecyclingState.Unlock);
            Raise("line.press", Press9);
            Raise("line.press", Press556);
            Raise("line.press", "rec.auto.primer");
            Raise("line.pack", Pack9);
            Raise("line.pack", "rec.auto.pack.556");
            Raise("line.foundry", "rec.auto.salvage");
            Raise("line.foundry", "rec.auto.smelt.brass");
            Raise("line.foundry", "rec.auto.melt.spent");
            Raise("line.refinery", "rec.auto.reagents");
            Raise("line.refinery", "rec.auto.powder");
            Raise("line.heavy", "rec.auto.press.127");
            _model.Refresh(_game);
            _model.Refresh(_game);
            var signature = (System.Collections.IList)typeof(FactoryFlowModel).GetField("_signature", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(_model);
            string layout = FactoryLayoutBefore.Now(_model);
            FlowEdge[] edges = _model.Edges.ToArray();
            FlowNode[] nodes = _model.Nodes.ToArray();
            int revision = _model.Revision;
            Assert.AreEqual(13, nodes.Length);
            Assert.Greater(edges.Length, 20);
            long bytes = 0;
            for (int i = 0; i < 200; i++)
            {
                signature.Clear();
                long start = GC.GetAllocatedBytesForCurrentThread();
                _model.Refresh(_game);
                bytes += GC.GetAllocatedBytesForCurrentThread() - start;
            }

            Assert.AreEqual(revision + 200, _model.Revision, "Cada vuelta redispone el plano.");
            Assert.AreEqual(layout, FactoryLayoutBefore.Now(_model));
            Assert.AreEqual(edges.Length, _model.Edges.Count);
            for (int i = 0; i < edges.Length; i++) Assert.AreSame(edges[i], _model.Edges[i], "arista " + i);
            for (int i = 0; i < nodes.Length; i++) Assert.AreSame(nodes[i], _model.Nodes[i], "nodo " + i);
            Assert.Less(bytes, 64, "Sin reservas al redisponer: " + bytes + " B en 200 redisposiciones.");
        }

        [Test]
        public void TheFactoryPlanRecomposesItsCardWithoutAllocatingWhenItSaysTheSame()
        {
            ProductionLine press = Build("line.press", Press9);
            ProductionLine pack = Build("line.pack", Pack9);
            SetAmount(ItemKeys.Scrap, 500);
            Run(new ManualOrderCommand("rec.manual.scrap", 3));
            Run(new ManualOrderCommand("rec.manual.smelt.brass", 3));
            Grant(DockState.Unlock, RecyclingState.Unlock);
            Seconds(5);
            foreach (string id in new[] { press.Key, pack.Key, FactoryFlowModel.DockId, FactoryFlowModel.RemittanceId, "rec.manual.scrap", null })
            {
                string where = id ?? "sin ficha";
                _model.Select(id ?? _model.SelectedId);
                _model.Refresh(_game);
                _model.Refresh(_game);
                Assert.AreEqual(id, _model.SelectedId, where);
                string summary = _model.SummaryText, shortText = _model.ShortText, title = _model.InspectTitle, expand = _model.ExpandText;
                FlowInspectRow[] rows = _model.Inspect.ToArray();
                string[] texts = rows.Select(r => r.Text).ToArray();
                long bytes = 0;
                for (int i = 0; i < 200; i++)
                {
                    long start = GC.GetAllocatedBytesForCurrentThread();
                    _model.Refresh(_game);
                    bytes += GC.GetAllocatedBytesForCurrentThread() - start;
                }

                Assert.AreSame(summary, _model.SummaryText, where);
                Assert.AreSame(shortText, _model.ShortText, where);
                Assert.AreSame(title, _model.InspectTitle, where);
                Assert.AreSame(expand, _model.ExpandText, where);
                Assert.AreEqual(rows.Length, _model.Inspect.Count, where);
                for (int i = 0; i < rows.Length; i++)
                {
                    Assert.AreSame(rows[i], _model.Inspect[i], where + " · fila " + i);
                    Assert.AreSame(texts[i], _model.Inspect[i].Text, where + " · fila " + i);
                }

                Assert.Less(bytes, 64, where + ": sin reservas al recomponer la ficha que dice lo mismo: " + bytes + " B en 200 recomposiciones.");
            }
        }
    }

    /// <summary>
    /// El plano de fábrica frente a uno recién creado y a la concatenación de siempre (0.0.94): el resumen, la línea corta y la
    /// ficha dicen lo mismo, y lo que no cambia es la misma cadena. Lo interno de los nodos se lee por reflexión, como lo leía la
    /// ficha de antes.
    /// </summary>
    internal sealed class FactoryFlowPanelCheck
    {
        private Dictionary<string, string> _last;
        public int Checks;
        public int Kept;
        public int Changed;
        public int Held;
        public readonly HashSet<string> Seen;

        public FactoryFlowPanelCheck(HashSet<string> seen) => Seen = seen;

        public FactoryFlowModel Model { get; } = new FactoryFlowModel();

        /// <summary>El plano del cuadro de mando (0.0.94): solo estados, limitantes y resumen.</summary>
        public FactoryFlowModel Summary { get; } = new FactoryFlowModel(true);

        public int SummaryKept;
        public int SummaryChanged;

        public void Check(GameManager game, string where)
        {
            Model.Refresh(game);
            AsSummary(game, where);
            var fresh = new FactoryFlowModel();
            if (Model.SelectedId != null) fresh.Select(Model.SelectedId);
            fresh.SelectChain(Model.ChainKey);
            fresh.Refresh(game);
            Dictionary<string, string> now = Texts(Model);
            PanelTexts.AreEqual(Texts(fresh), now, where + " (recién creado) ");
            AsBefore(game, where);
            if (_last != null && _last[".SummaryText"] != now[".SummaryText"] && _last[".ShortText"] == now[".ShortText"] && now[".ShortText"].Length > 0)
            {
                Seen.Add("resumen distinto con la misma línea corta");
            }

            PanelTexts.Kept(_last, now, where + " ", ref Kept, ref Changed);
            _last = now;
            Checks++;

            // Otro refresco sin que pase nada: las mismas cadenas.
            Model.Refresh(game);
            foreach (KeyValuePair<string, string> kv in Texts(Model))
            {
                Assert.AreSame(now[kv.Key], kv.Value, where + " (otra vez) " + kv.Key);
                Held++;
            }
        }

        /// <summary>
        /// El plano «solo resumen» del cuadro de mando dice lo mismo que el plano entero: nodos, flujos y materiales con el mismo
        /// estado, los mismos limitantes, recuentos, resumen y línea corta; conserva la cadena que dice lo mismo y, refrescado
        /// otra vez sin que pase nada, no asigna.
        /// </summary>
        private void AsSummary(GameManager game, string where)
        {
            string shortText = Summary.ShortText;
            string summaryText = Summary.SummaryText;
            Summary.Refresh(game);
            FactoryFlowModel m = Model;
            FactoryFlowModel s = Summary;
            Assert.AreEqual(m.Visible, s.Visible, where + " (solo resumen): visible");
            Assert.AreEqual(m.ShortText, s.ShortText, where + " (solo resumen)");
            Assert.AreEqual(m.SummaryText, s.SummaryText, where + " (solo resumen)");
            Assert.AreEqual(m.Running + "/" + m.Warnings + "/" + m.Stopped + "/" + m.Waiting + "/" + m.LimitingCount,
                s.Running + "/" + s.Warnings + "/" + s.Stopped + "/" + s.Waiting + "/" + s.LimitingCount, where + " (solo resumen): recuentos");
            Assert.AreEqual(m.Nodes.Count, s.Nodes.Count, where + " (solo resumen): nodos");
            for (int i = 0; i < m.Nodes.Count; i++)
            {
                FlowNode a = m.Nodes[i], b = s.Nodes[i];
                string node = where + " (solo resumen) " + a.Id;
                Assert.AreEqual(a.Id, b.Id, node);
                Assert.AreEqual(a.State, b.State, node + ": estado");
                Assert.AreEqual(a.Limiting, b.Limiting, node + ": limitante");
                Assert.AreEqual(a.Load, b.Load, node + ": carga");
                Assert.AreEqual(string.Empty, b.MetricText, node + ": sin el texto de sus cifras");
                if (b.Kind == FlowNodeKind.Line) Assert.AreEqual(string.Empty, b.StatusText, node + ": sin el texto de su estado");
                Assert.IsFalse(b.Bottleneck, node + ": sin el diagnóstico");
            }

            Assert.AreEqual(m.Edges.Count, s.Edges.Count, where + " (solo resumen): flujos");
            for (int i = 0; i < m.Edges.Count; i++) Assert.AreEqual(m.Edges[i].State, s.Edges[i].State, where + " (solo resumen): flujo " + i);
            Assert.AreEqual(m.Materials.Count, s.Materials.Count, where + " (solo resumen): materiales");
            for (int i = 0; i < m.Materials.Count; i++)
            {
                Assert.AreEqual(m.Materials[i].ItemKey, s.Materials[i].ItemKey, where + " (solo resumen): material " + i);
                Assert.AreEqual(m.Materials[i].State, s.Materials[i].State, where + " (solo resumen): " + m.Materials[i].ItemKey);
                Assert.IsNull(s.Materials[i].StockText, where + " (solo resumen): sin los textos de " + m.Materials[i].ItemKey);
                Assert.IsNull(s.Materials[i].ReasonText, where + " (solo resumen): sin el motivo de " + m.Materials[i].ItemKey);
                Assert.IsFalse(s.Materials[i].Brake, where + " (solo resumen): sin el freno de " + m.Materials[i].ItemKey);
            }

            Assert.AreEqual(0, s.Chains.Count + s.Inspect.Count, where + " (solo resumen): sin cadenas ni ficha");

            if (s.ShortText == shortText && s.SummaryText == summaryText)
            {
                Assert.AreSame(shortText, s.ShortText, where + " (solo resumen): conserva la línea corta");
                Assert.AreSame(summaryText, s.SummaryText, where + " (solo resumen): conserva el resumen");
                SummaryKept++;
            }
            else
            {
                SummaryChanged++;
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 20; i++) Summary.Refresh(game);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0, bytes, where + " (solo resumen): otros veinte refrescos sin que pase nada");
        }

        private static Dictionary<string, string> Texts(FactoryFlowModel m)
        {
            var d = new Dictionary<string, string>
            {
                [".SummaryText"] = m.SummaryText,
                [".ShortText"] = m.ShortText,
                [".InspectTitle"] = m.InspectTitle,
                [".ToggleText"] = m.ToggleText,
                [".ExpandText"] = m.ExpandText,
            };
            for (int i = 0; i < m.Inspect.Count; i++) d[".Inspect[" + i + "].Text"] = m.Inspect[i].Text;
            return d;
        }

        private static T Get<T>(object o, string name)
        {
            FieldInfo f = o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(f, name);
            return (T)f.GetValue(o);
        }

        /// <summary>El resumen y la ficha de antes (0.0.20–0.0.90), tal cual, frente a lo que dice el plano.</summary>
        private void AsBefore(GameManager game, string where)
        {
            FactoryFlowModel m = Model;
            EconomyState economy = game.Context.Services.Get<EconomyState>();
            ItemCatalog items = economy.Catalog;
            Stockpile stock = economy.Base;
            LineState lines = game.Context.Services.Get<LineState>();
            ManualProductionState manual = game.Context.Services.Get<ManualProductionState>();
            DockState dock = game.Context.Services.Get<DockState>();
            RecyclingState recycling = game.Context.Services.Get<RecyclingState>();
            ProductionTelemetry telemetry = game.Context.Services.Get<ProductionTelemetry>();

            int running = 0, warnings = 0, stopped = 0, waiting = 0;
            FlowNode firstLimiting = null;
            for (int i = 0; i < m.Nodes.Count; i++)
            {
                FlowNode n = m.Nodes[i];
                switch (n.State)
                {
                    case FlowState.Normal: running++; break;
                    case FlowState.Warning: warnings++; break;
                    case FlowState.Critical: stopped++; break;
                    default: waiting++; break;
                }

                if (n.Limiting && firstLimiting == null) firstLimiting = n;
            }

            Assert.AreEqual(running, m.Running, where);
            Assert.AreEqual(warnings, m.Warnings, where);
            Assert.AreEqual(stopped, m.Stopped, where);
            Assert.AreEqual(waiting, m.Waiting, where);
            string summary, shortText;
            if (!m.Visible)
            {
                summary = "PLANO DE FÁBRICA SIN UNIDADES EN SERVICIO";
                shortText = string.Empty;
                Seen.Add("sin unidades");
            }
            else
            {
                string limiting = firstLimiting != null
                    ? " · LIMITANTE " + firstLimiting.Code + " (" + firstLimiting.Title + ")" + (m.LimitingCount > 1 ? " +" + (m.LimitingCount - 1) : string.Empty)
                    : string.Empty;
                summary = "PLANO: " + m.Nodes.Count + " NODOS · " + running + " EN SERVICIO · " + warnings + " CON AVISO · " + stopped
                    + (stopped == 1 ? " DETENIDO" : " DETENIDOS") + " · " + waiting + " EN ESPERA · " + m.Edges.Count + " FLUJOS" + limiting;
                shortText = "PLANO: " + running + " EN SERVICIO · " + warnings + " CON AVISO · " + stopped + (stopped == 1 ? " DETENIDO" : " DETENIDOS")
                    + (firstLimiting != null ? " · LIMITANTE " + firstLimiting.Code : string.Empty);
                Seen.Add("visible");
                Seen.Add(stopped == 1 ? "un detenido" : "varios detenidos");
                if (firstLimiting != null) Seen.Add(m.LimitingCount > 1 ? "varios limitantes" : "limitante");
            }

            Assert.AreEqual(summary, m.SummaryText, where + " · resumen");
            Assert.AreEqual(shortText, m.ShortText, where + " · línea corta");

            // Ficha.
            var rows = new List<KeyValuePair<string, FlowState>>();
            void Add(string text, FlowState state) => rows.Add(new KeyValuePair<string, FlowState>(text, state));
            string title, toggle = string.Empty, expand = string.Empty;
            bool isLine = false, canExpand = false, canMaintain = false;
            FlowNode node = m.SelectedId != null ? m.Find(m.SelectedId) : null;
            if (node == null)
            {
                title = "SELECCIONE UNA UNIDAD DEL PLANO";
                Add("Pulse un nodo para ver su estado, sus materiales y quién lo abastece.", FlowState.Idle);
                Seen.Add("ficha vacía");
            }
            else
            {
                FlowNode n = node;
                int index = -1;
                for (int i = 0; i < m.Nodes.Count; i++)
                {
                    if (ReferenceEquals(m.Nodes[i], n)) index = i;
                }

                int slot = Get<int>(n, "Slot");
                ItemId primary = Get<ItemId>(n, "Primary");
                switch (n.Kind)
                {
                    case FlowNodeKind.Line:
                    {
                        ProductionLine line = lines.Lines[slot];
                        title = line.Callsign + " · " + line.Definition.Name + " · " + items[primary].Name;
                        Add("ESTADO: " + LinesModel.StatusText(line), n.State);
                        Add("MÁQUINAS " + line.Machines + "/" + line.MaxMachines + " · CAPACIDAD " + NumberFormatter.Format(line.NominalPerHour) + " "
                            + items[primary].Name + "/H · ENTREGADO " + NumberFormatter.Format(line.Produced), FlowState.Idle);
                        if (telemetry != null && telemetry.LineSamples(slot) >= 2)
                        {
                            Add("ÚLTIMA HORA: CARGA " + NumberFormatter.FormatPercent(n.Load)
                                + " · SIN MATERIAL " + NumberFormatter.FormatPercent(telemetry.LineShare(slot, LineStatus.Starved))
                                + " · SIN ESPACIO " + NumberFormatter.FormatPercent(telemetry.LineShare(slot, LineStatus.OutputBlocked))
                                + " · EN TOPE " + NumberFormatter.FormatPercent(telemetry.LineShare(slot, LineStatus.AtTarget))
                                + " · SIN ENERGÍA " + NumberFormatter.FormatPercent(telemetry.LineShare(slot, LineStatus.NoPower)), n.Limiting ? FlowState.Warning : FlowState.Idle);
                            Seen.Add("línea con telemetría");
                        }
                        else
                        {
                            Seen.Add("línea sin telemetría");
                        }

                        isLine = true;
                        toggle = line.Enabled ? "PARAR LÍNEA" : "PONER EN MARCHA";
                        canExpand = line.CanExpand && stock.CanAfford(line.Definition.CostForMachine(line.Machines));
                        expand = line.CanExpand ? "+ MÁQUINA · " + line.Definition.CostForMachine(line.Machines).Describe(items) : "AL MÁXIMO DE MÁQUINAS";
                        canMaintain = line.Definition.HasWear && !line.Broken && !line.InService && !line.MaintenanceOrdered;
                        Seen.Add("línea");
                        Seen.Add(line.CanExpand ? "ampliable" : "al máximo");
                        Seen.Add(line.Enabled ? "en marcha" : "parada");
                        if (n.Limiting) Seen.Add("línea limitante");
                        break;
                    }

                    case FlowNodeKind.Manual:
                    {
                        ManualStation st;
                        manual.TryGet(n.Id, out st);
                        title = "PUESTO MANUAL · " + st.Recipe.Name;
                        Add("ESTADO: " + n.StatusText + (st.Status == StationStatus.Blocked && !string.IsNullOrEmpty(st.BlockDetail) ? " · " + st.BlockDetail : string.Empty)
                            + " · COLA " + st.Pending, n.State);
                        Seen.Add("manual");
                        if (st.Status == StationStatus.Blocked && !string.IsNullOrEmpty(st.BlockDetail)) Seen.Add("manual bloqueado");
                        break;
                    }

                    case FlowNodeKind.Dock:
                        title = "MUE · MUELLE DE EXPEDICIÓN · PALÉS DE CARGA";
                        Add("ESTADO: " + n.StatusText + " · " + n.MetricText + (dock.Active ? string.Empty : " · PALETIZADO SUSPENDIDO"), n.State);
                        Seen.Add(dock.Active ? "muelle" : "muelle suspendido");
                        break;

                    default:
                        title = "FRENTE · REMESAS DE VAINAS SERVIDAS";
                        Add("ESTADO: " + n.StatusText + " · " + n.MetricText + " · " + recycling.Remesas + " REMESAS RECIBIDAS", n.State);
                        Seen.Add("remesas");
                        break;
                }

                if (n.Limiting)
                {
                    Add("LIMITANTE: A PLENA CARGA Y AGUAS ABAJO SIN MATERIAL. AMPLÍE MÁQUINAS O DUPLIQUE LA LÍNEA", FlowState.Warning);
                }

                List<ItemId> inputs = Get<List<ItemId>>(n, "Inputs");
                List<ItemId> outputs = Get<List<ItemId>>(n, "Outputs");
                bool starved = Get<bool>(n, "Starved"), blockedNode = Get<bool>(n, "Blocked");
                string blockText = Get<string>(n, "BlockText");
                RecipeDefinition recipe = Get<RecipeDefinition>(n, "Recipe");
                for (int k = 0; k < inputs.Count; k++)
                {
                    FlowMaterialRow row = RowOf(inputs[k]);
                    if (row == null) continue;
                    FlowState state = row.State;
                    if (starved && row.Stock + 1e-9 < NeedOf(recipe, Get<ItemId>(row, "Item"))) state = FlowState.Critical;
                    else if (state == FlowState.Critical) state = FlowState.Warning;
                    Add("ENTRA " + row.Abbreviation + " " + row.Name + ": EN BASE " + row.StockText + " · CONSUMO " + row.OutText.Substring(1) + " · " + row.CoverageText
                        + (state == FlowState.Critical ? " · FALTA" : string.Empty), state);
                    Seen.Add(state == FlowState.Critical ? "entra con falta" : "entra");
                }

                for (int k = 0; k < outputs.Count; k++)
                {
                    FlowMaterialRow row = RowOf(outputs[k]);
                    if (row == null) continue;
                    bool blocked = blockedNode && primary.Index == Get<ItemId>(row, "Item").Index;
                    FlowState state = blocked ? FlowState.Critical : row.State == FlowState.Critical ? FlowState.Warning : row.State;
                    Add("SALE " + row.Abbreviation + " " + row.Name + ": EN BASE " + row.StockText + " · ENTRADAS " + row.InText.Substring(1)
                        + (blocked && !string.IsNullOrEmpty(blockText) ? " · " + blockText : string.Empty), state);
                    Seen.Add(blocked && !string.IsNullOrEmpty(blockText) ? "sale sin hueco con motivo" : "sale");
                }

                Add("ABASTECIDO POR: " + Neighbours(index, false), FlowState.Idle);
                Add("ABASTECE A: " + Neighbours(index, true), FlowState.Idle);
            }

            Assert.AreEqual(title, m.InspectTitle, where + " · título de la ficha");
            Assert.AreEqual(rows.Count, m.Inspect.Count, where + " · filas de la ficha: " + string.Join(" | ", m.Inspect.Select(r => r.Text)));
            for (int i = 0; i < rows.Count; i++)
            {
                Assert.AreEqual(rows[i].Key, m.Inspect[i].Text, where + " · ficha [" + i + "]");
                Assert.AreEqual(rows[i].Value, m.Inspect[i].State, where + " · ficha [" + i + "]");
            }

            Assert.AreEqual(toggle, m.ToggleText, where);
            Assert.AreEqual(expand, m.ExpandText, where + " · ampliación");
            Assert.AreEqual(isLine, m.InspectIsLine, where);
            Assert.AreEqual(canExpand, m.CanExpand, where);
            Assert.AreEqual(canMaintain, m.CanMaintain, where);
        }

        private FlowMaterialRow RowOf(ItemId item)
        {
            for (int i = 0; i < Model.Materials.Count; i++)
            {
                if (Get<ItemId>(Model.Materials[i], "Item").Index == item.Index) return Model.Materials[i];
            }

            return null;
        }

        private static double NeedOf(RecipeDefinition r, ItemId item)
        {
            if (r == null) return 0;
            for (int i = 0; i < r.Inputs.Count; i++)
            {
                if (r.Inputs[i].Item.Index == item.Index) return r.Inputs[i].Amount;
            }

            return 0;
        }

        private string Neighbours(int index, bool outgoing)
        {
            var sb = new StringBuilder();
            bool repeated = false;
            string first = null;
            for (int i = 0; i < Model.Edges.Count; i++)
            {
                FlowEdge e = Model.Edges[i];
                if ((outgoing ? e.From : e.To) != index) continue;
                FlowNode other = Model.Nodes[outgoing ? e.To : e.From];
                string part = other.Code + " (" + e.Abbreviation + ")";
                if (sb.ToString().IndexOf(part, StringComparison.Ordinal) >= 0)
                {
                    repeated = true;
                    if (part == first) Seen.Add("vecino repetido el primero");
                    continue;
                }

                if (first == null) first = part;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(part);
            }

            if (repeated) Seen.Add("vecino repetido");
            Seen.Add(sb.Length > 0 ? (outgoing ? "abastece" : "abastecido") : (outgoing ? "nadie recibe" : "nadie abastece"));
            return sb.Length > 0 ? sb.ToString() : outgoing ? "NADIE EN EL PLANO: VA AL ALMACÉN" : "NADIE EN EL PLANO: SALE DEL ALMACÉN";
        }
    }

    /// <summary>
    /// La disposición del plano tal como la hacía el código de antes (0.0.94, para comparar), sobre una copia de sus nodos:
    /// columnas por escalón, filas por baricentro y aristas con sus puertos. Lo interno de los nodos se lee por reflexión.
    /// </summary>
    internal static class FactoryLayoutBefore
    {
        private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        private static readonly FieldInfo InputsField = typeof(FlowNode).GetField("Inputs", Hidden);
        private static readonly FieldInfo OutputsField = typeof(FlowNode).GetField("Outputs", Hidden);
        private static readonly FieldInfo PrimaryField = typeof(FlowNode).GetField("Primary", Hidden);
        private static readonly FieldInfo ItemField = typeof(FlowEdge).GetField("Item", Hidden);

        private sealed class Node
        {
            public FlowNodeKind Kind;
            public string Id;
            public List<ItemId> Inputs;
            public List<ItemId> Outputs;
            public ItemId Primary;
            public int Column;
            public int Row;
        }

        private sealed class Edge
        {
            public int From;
            public int To;
            public ItemId Item;
            public bool Backward;
            public int FromSlot;
            public int FromSlots;
            public int ToSlot;
            public int ToSlots;
        }

        /// <summary>Lo que dispone el plano: columnas, filas, títulos, cada nodo y cada arista con su estado.</summary>
        public static string Now(FactoryFlowModel model)
        {
            var b = new StringBuilder();
            b.Append("COLUMNAS ").Append(model.ColumnCount).Append(" FILAS ").Append(model.RowCount).Append(" · ").Append(string.Join("|", model.ColumnTitles)).Append('\n');
            foreach (FlowNode n in model.Nodes) b.Append("NODO ").Append(n.Id).Append(' ').Append(n.Column).Append(' ').Append(n.Row).Append('\n');
            foreach (FlowEdge e in model.Edges)
            {
                Slots(b, e.From, e.To, ((ItemId)ItemField.GetValue(e)).Index, e.Backward, e.FromSlot, e.FromSlots, e.ToSlot, e.ToSlots);
                b.Append(" · ").Append(e.ItemKey).Append(' ').Append(e.Abbreviation).Append(' ').Append(e.State).Append(e.Highlighted ? " RESALTADA" : string.Empty).Append('\n');
            }

            return b.ToString();
        }

        /// <summary>Lo mismo, dispuesto con el código de antes a partir de los nodos del plano, y con el estado de sus aristas.</summary>
        public static string Before(FactoryFlowModel model, RecipeGraph graph)
        {
            var nodes = new List<Node>();
            foreach (FlowNode n in model.Nodes)
            {
                nodes.Add(new Node
                {
                    Kind = n.Kind,
                    Id = n.Id,
                    Inputs = new List<ItemId>((List<ItemId>)InputsField.GetValue(n)),
                    Outputs = new List<ItemId>((List<ItemId>)OutputsField.GetValue(n)),
                    Primary = (ItemId)PrimaryField.GetValue(n),
                });
            }

            var titles = new List<string>();
            int columns, rows;
            Layout(nodes, graph, titles, out columns, out rows);
            List<Edge> edges = BuildEdges(nodes);
            var b = new StringBuilder();
            b.Append("COLUMNAS ").Append(columns).Append(" FILAS ").Append(rows).Append(" · ").Append(string.Join("|", titles)).Append('\n');
            foreach (Node n in nodes) b.Append("NODO ").Append(n.Id).Append(' ').Append(n.Column).Append(' ').Append(n.Row).Append('\n');
            for (int i = 0; i < edges.Count; i++)
            {
                Edge e = edges[i];
                Slots(b, e.From, e.To, e.Item.Index, e.Backward, e.FromSlot, e.FromSlots, e.ToSlot, e.ToSlots);
                FlowEdge shown = i < model.Edges.Count ? model.Edges[i] : null;
                if (shown != null) b.Append(" · ").Append(shown.ItemKey).Append(' ').Append(shown.Abbreviation).Append(' ').Append(shown.State).Append(shown.Highlighted ? " RESALTADA" : string.Empty);
                b.Append('\n');
            }

            return b.ToString();
        }

        private static void Slots(StringBuilder b, int from, int to, int item, bool backward, int fromSlot, int fromSlots, int toSlot, int toSlots)
        {
            b.Append("ARISTA ").Append(from).Append('>').Append(to).Append(' ').Append(item).Append(backward ? " RETORNO " : " ")
                .Append(fromSlot).Append('/').Append(fromSlots).Append(' ').Append(toSlot).Append('/').Append(toSlots);
        }

        private static void Layout(List<Node> _nodes, RecipeGraph graph, List<string> titles, out int ColumnCount, out int RowCount)
        {
            var tiers = new List<int>();
            for (int i = 0; i < _nodes.Count; i++)
            {
                int tier = TierOf(_nodes[i], graph);
                if (!tiers.Contains(tier)) tiers.Add(tier);
            }

            tiers.Sort();
            ColumnCount = tiers.Count;
            titles.Clear();
            for (int c = 0; c < tiers.Count; c++) titles.Add("ESCALÓN " + tiers[c].ToString(CultureInfo.InvariantCulture));
            for (int i = 0; i < _nodes.Count; i++)
            {
                _nodes[i].Column = tiers.IndexOf(TierOf(_nodes[i], graph));
                _nodes[i].Row = -1;
            }

            RowCount = 0;
            var column = new List<Node>();
            var keys = new Dictionary<Node, double>();
            for (int c = 0; c < ColumnCount; c++)
            {
                column.Clear();
                keys.Clear();
                for (int i = 0; i < _nodes.Count; i++)
                {
                    if (_nodes[i].Column == c) column.Add(_nodes[i]);
                }

                foreach (Node n in column) keys[n] = Barycenter(_nodes, n);
                column.Sort((a, b) =>
                {
                    int k = keys[a].CompareTo(keys[b]);
                    if (k != 0) return k;
                    k = a.Primary.Index.CompareTo(b.Primary.Index);
                    if (k != 0) return k;
                    return string.CompareOrdinal(a.Id, b.Id);
                });
                for (int r = 0; r < column.Count; r++) column[r].Row = r;
                RowCount = Math.Max(RowCount, column.Count);
            }
        }

        private static int TierOf(Node n, RecipeGraph graph)
        {
            if (n.Kind == FlowNodeKind.Remittance) return 0;
            int tier = 0;
            for (int i = 0; i < n.Outputs.Count; i++) tier = Math.Max(tier, graph.TierOf(n.Outputs[i]));
            return n.Kind == FlowNodeKind.Dock ? tier : graph.TierOf(n.Primary);
        }

        private static double Barycenter(List<Node> _nodes, Node n)
        {
            double sum = 0;
            int hits = 0;
            for (int i = 0; i < _nodes.Count; i++)
            {
                Node p = _nodes[i];
                if (p == n || p.Row < 0) continue;
                for (int k = 0; k < n.Inputs.Count; k++)
                {
                    if (!Has(p.Outputs, n.Inputs[k])) continue;
                    sum += p.Row;
                    hits++;
                    break;
                }
            }

            return hits > 0 ? sum / hits : -1;
        }

        private static bool Has(List<ItemId> list, ItemId item)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Index == item.Index) return true;
            }

            return false;
        }

        private static List<Edge> BuildEdges(List<Node> _nodes)
        {
            var _edges = new List<Edge>();
            for (int c = 0; c < _nodes.Count; c++)
            {
                Node consumer = _nodes[c];
                for (int k = 0; k < consumer.Inputs.Count; k++)
                {
                    ItemId item = consumer.Inputs[k];
                    for (int p = 0; p < _nodes.Count; p++)
                    {
                        if (p == c || !Has(_nodes[p].Outputs, item)) continue;
                        _edges.Add(new Edge
                        {
                            From = p,
                            To = c,
                            Item = item,
                            Backward = _nodes[p].Column >= consumer.Column,
                        });
                    }
                }
            }

            for (int n = 0; n < _nodes.Count; n++)
            {
                AssignSlots(_nodes, _edges, n, true);
                AssignSlots(_nodes, _edges, n, false);
            }

            return _edges;
        }

        private static void AssignSlots(List<Node> _nodes, List<Edge> _edges, int node, bool outgoing)
        {
            var mine = new List<Edge>();
            for (int i = 0; i < _edges.Count; i++)
            {
                if ((outgoing ? _edges[i].From : _edges[i].To) == node) mine.Add(_edges[i]);
            }

            mine.Sort((a, b) =>
            {
                Node x = _nodes[outgoing ? a.To : a.From], y = _nodes[outgoing ? b.To : b.From];
                int k = x.Column.CompareTo(y.Column);
                if (k != 0) return k;
                k = x.Row.CompareTo(y.Row);
                return k != 0 ? k : a.Item.Index.CompareTo(b.Item.Index);
            });
            for (int i = 0; i < mine.Count; i++)
            {
                if (outgoing)
                {
                    mine[i].FromSlot = i;
                    mine[i].FromSlots = mine.Count;
                }
                else
                {
                    mine[i].ToSlot = i;
                    mine[i].ToSlots = mine.Count;
                }
            }
        }
    }
}
