using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Manual;
using Retaguardia.Industry.Planning;
using Retaguardia.Industry.Recycling;
using Retaguardia.Logistics.Dock;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        /// <summary>
        /// 0.0.20: 96 h del plan de la fase 2 (colas, reciclaje y muelle) con convoy de requisa
        /// horario. Cada hora de campaña se refresca el PLANO DE FÁBRICA y se audita contra la
        /// simulación: un nodo por línea, muelle y remesas según autorización, flujos exactos
        /// según las recetas montadas y semáforo coherente con el estado de cada línea. Al cierre
        /// imprime el plano por escalones y el balance de materiales; después, sobre una copia
        /// guardada, corta el latón (fundición parada y existencias a cero) y comprueba que el
        /// rojo aparece donde debe. Mide también el filtro de cadena y el coste del refresco.
        /// </summary>
        private static void FactoryPlan(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            game.Start();
            var ops = new IndustryOperator(IndustryOperator.PlanUpTo(19))
            {
                MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true, Recycle = true, Palletize = true,
            };
            var model = new FactoryFlowModel();
            int tps = game.Config.TicksPerSecond;
            int audits = 0, completenessFaults = 0, edgeFaults = 0, stateFaults = 0, hoursWithStops = 0, hoursWithLimiting = 0, maxNodes = 0, maxEdges = 0;
            var limitingSeen = new SortedSet<string>(StringComparer.Ordinal);
            var faults = new List<string>();

            for (int minute = 1; minute <= 96 * 60; minute++)
            {
                ops.Decide(game);
                if (minute % 60 == 0) Requisition(game);
                game.Step(tps);
                if (minute % 60 != 0) continue;
                model.Refresh(game);
                audits++;
                completenessFaults += AuditNodes(game, model, faults);
                edgeFaults += AuditEdges(game, model, faults);
                stateFaults += AuditStates(game, model, faults);
                maxNodes = Math.Max(maxNodes, model.Nodes.Count);
                maxEdges = Math.Max(maxEdges, model.Edges.Count);
                if (model.Stopped > 0) hoursWithStops++;
                if (model.LimitingCount > 0) hoursWithLimiting++;
                foreach (FlowNode n in model.Nodes)
                {
                    if (n.Limiting) limitingSeen.Add(n.Code + " (" + n.Title + ")");
                }
            }

            model.Refresh(game);
            PrintPlan(model);
            Line("AUDITORÍA HORARIA: " + audits + " REFRESCOS · " + completenessFaults + " FALTAS DE NODO · " + edgeFaults + " FALTAS DE FLUJO · "
                + stateFaults + " FALTAS DE SEMÁFORO · MÁX. " + maxNodes + " NODOS Y " + maxEdges + " FLUJOS · " + hoursWithStops + " H CON UNIDADES DETENIDAS · "
                + hoursWithLimiting + " H CON LIMITANTE");
            Line("LIMITANTES OBSERVADOS: " + (limitingSeen.Count > 0 ? string.Join(", ", limitingSeen) : "NINGUNO"));
            foreach (string f in faults.Take(6)) Line("  FALTA: " + f);

            // Filtro de cadena: cajas de 9 mm.
            model.SelectChain(ItemKeys.Box9);
            model.Refresh(game);
            HashSet<int> upstream = Upstream(game, ItemKeys.Box9);
            int highlighted = model.Nodes.Count(n => n.Highlighted);
            bool chainOk = model.Nodes.All(n => n.Highlighted == Outputs(game, n).Any(o => upstream.Contains(o.Index)))
                && model.Nodes.Any(n => n.Highlighted) && model.Nodes.Any(n => !n.Highlighted);
            Line("CADENA CAJAS 9MM: " + highlighted + " DE " + model.Nodes.Count + " NODOS RESALTADOS · "
                + model.Materials.Count(m => m.Highlighted) + " DE " + model.Materials.Count + " MATERIALES");
            model.SelectChain(null);

            // Ficha de una línea de prensa.
            FlowNode pressNode = model.Nodes.FirstOrDefault(n => n.Kind == FlowNodeKind.Line && n.Code.StartsWith("PRN", StringComparison.Ordinal));
            if (pressNode != null) model.Select(pressNode.Id);
            model.Refresh(game);
            Line("FICHA: " + model.InspectTitle);
            foreach (FlowInspectRow row in model.Inspect) Line("  " + Mark(row.State) + " " + row.Text);
            bool inspectOk = pressNode != null && model.InspectIsLine && model.Inspect.Any(r => r.Text.StartsWith("ÚLTIMA HORA: CARGA ", StringComparison.Ordinal))
                && model.Inspect.Any(r => r.Text.StartsWith("ENTRA ", StringComparison.Ordinal)) && model.Inspect.Any(r => r.Text.StartsWith("ABASTECE A: ", StringComparison.Ordinal));
            model.Select(null);

            // Coste del refresco y neutralidad.
            ulong hashBefore = game.ComputeStateHash();
            model.Refresh(game);
            const int Refreshes = 2000;
            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < Refreshes; i++) model.Refresh(game);
            sw.Stop();
            double us = sw.Elapsed.TotalMilliseconds * 1000.0 / Refreshes;
            double bytes = (GC.GetAllocatedBytesForCurrentThread() - allocBefore) / (double)Refreshes;
            bool neutral = game.ComputeStateHash() == hashBefore;
            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(game);
            Line("PANEL DE PRODUCCIÓN: " + dashboard.FactoryText);
            Line(string.Format(CultureInfo.InvariantCulture, "REFRESCO DEL PLANO: {0:0.0} µS · {1:0} B POR REFRESCO ({2} NODOS, {3} FLUJOS, {4} MATERIALES)",
                us, bytes, model.Nodes.Count, model.Edges.Count, model.Materials.Count));

            // Simulacro: corte de latón sobre una copia guardada.
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            saves.Save(game, SaveReason.Manual);
            LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), game.Config);
            GameManager drill = load.Game;
            EconomyState drillEco = drill.Context.Services.Get<EconomyState>();
            ItemId brass = drillEco.Catalog.Require(ItemKeys.Brass);
            int cut = 0;
            var stopped = new HashSet<string>(StringComparer.Ordinal);
            foreach (ProductionLine line in drill.Context.Services.Get<LineState>().Lines)
            {
                // 0.0.86: también las que dan latón como subproducto (recuperación de chatarra), que con la red de rutas temprana ya trabajan el día 2.
                if (line.Recipe.Outputs.AmountOf(brass) <= 0) continue;
                drill.Enqueue(new ToggleLineCommand(line.Key, false));
                stopped.Add(line.Key);
                cut++;
            }

            drill.Step(1);
            drillEco.Base.SetAmount(brass, 0);
            for (int minute = 0; minute < 30; minute++)
            {
                drillEco.Base.SetAmount(brass, 0);
                drill.Step(tps);
            }

            var drillModel = new FactoryFlowModel();
            drillModel.Refresh(drill);
            FlowMaterialRow brassRow = drillModel.Materials.FirstOrDefault(m => m.ItemKey == ItemKeys.Brass);
            var starvedOnBrass = new List<FlowNode>();
            foreach (FlowNode n in drillModel.Nodes)
            {
                if (n.Kind != FlowNodeKind.Line) continue;
                ProductionLine line;
                drill.Context.Services.Get<LineState>().TryGet(n.Id, out line);
                if (line.Status == LineStatus.Starved && line.Recipe.Inputs.AmountOf(brass) > 0 && drillEco.Base.Get(brass) + 1e-9 < line.Recipe.Inputs.AmountOf(brass)) starvedOnBrass.Add(n);
            }

            bool brassEdgesRed = drillModel.Edges.Where(e => e.ItemKey == ItemKeys.Brass && starvedOnBrass.Contains(drillModel.Nodes[e.To])).All(e => e.State == FlowState.Critical);
            bool victimsRed = starvedOnBrass.Count > 0 && starvedOnBrass.All(n => n.State == FlowState.Critical && n.StatusText.Contains("LAT"));
            bool foundryGrey = drillModel.Nodes.Where(n => stopped.Contains(n.Id)).All(n => n.State == FlowState.Idle && !n.Limiting && n.StatusText == "PARADA POR ORDEN");
            Line("SIMULACRO SIN LATÓN (30 MIN, " + Lines(cut) + " DE FUNDICIÓN " + (cut == 1 ? "PARADA" : "PARADAS") + "): "
                + Lines(starvedOnBrass.Count) + " SIN LATÓN · " + drillModel.SummaryText);
            if (brassRow != null) Line("  BALANCE LAT: " + brassRow.StockText + " · " + brassRow.InText + " · " + brassRow.OutText + " · " + brassRow.CoverageText + " · " + brassRow.ReasonText);
            foreach (FlowNode n in starvedOnBrass.Take(4)) Line("  " + Mark(n.State) + " " + n.Code + " " + n.Title + " · " + n.StatusText);

            report.Check("PLANO: un nodo por línea, muelle y remesas según autorización, puestos manuales solo en uso (auditoría horaria)", audits == 96 && completenessFaults == 0);
            report.Check("PLANO: flujos exactos según las recetas montadas, sin flujos a sí mismo", edgeFaults == 0 && maxEdges > 0);
            report.Check("PLANO: semáforo coherente con el estado de cada línea durante 96 h", stateFaults == 0);
            report.Check("PLANO: filtro de cadena resalta exactamente lo que está aguas arriba de las cajas de 9 mm", chainOk);
            report.Check("PLANO: ficha de inspección con carga de la última hora, entradas y destinos", inspectOk);
            report.Check("PLANO: corte de latón en rojo (líneas sin latón, flujos y balance) y fundición parada en gris",
                cut > 0 && victimsRed && brassEdgesRed && foundryGrey && brassRow != null && brassRow.State == FlowState.Critical && brassRow.ReasonText.StartsWith("FALTA EN ", StringComparison.Ordinal));
            report.Check("PLANO: el refresco no altera la simulación y alimenta el panel de producción", neutral && dashboard.FactoryText.StartsWith("PLANO: ", StringComparison.Ordinal));
            report.Check("PLANO: refresco < 150 µs y < 16 KB por refresco", us < 150 && bytes < 16384);
            drill.Dispose();
            game.Dispose();
        }

        private static string Mark(FlowState state)
        {
            switch (state)
            {
                case FlowState.Normal: return "[V]";
                case FlowState.Warning: return "[A]";
                case FlowState.Critical: return "[R]";
                default: return "[ ]";
            }
        }

        private static void PrintPlan(FactoryFlowModel model)
        {
            Line(model.SummaryText);
            for (int c = 0; c < model.ColumnCount; c++)
            {
                var sb = new StringBuilder(model.ColumnTitles[c] + ":");
                foreach (FlowNode n in model.Nodes.Where(x => x.Column == c).OrderBy(x => x.Row))
                {
                    sb.Append("  ").Append(Mark(n.State)).Append(' ').Append(n.Code).Append(' ').Append(n.Title);
                    if (n.Limiting) sb.Append(" ◄LIMITANTE");
                }

                Line(sb.ToString());
            }

            var states = new int[4];
            foreach (FlowEdge e in model.Edges) states[(int)e.State]++;
            Line("FLUJOS: " + model.Edges.Count + " · VERDES " + states[1] + " · ÁMBAR " + states[2] + " · ROJOS " + states[3] + " · GRISES " + states[0]
                + " · RETORNOS " + model.Edges.Count(e => e.Backward));
            foreach (FlowEdge e in model.Edges.Where(x => x.State >= FlowState.Warning).Take(6))
            {
                Line("  " + Mark(e.State) + " " + model.Nodes[e.From].Code + " —" + e.Abbreviation + "→ " + model.Nodes[e.To].Code);
            }

            Line("BALANCE DE MATERIALES (" + model.Materials.Count + "):");
            foreach (FlowMaterialRow m in model.Materials.Where(x => x.State != FlowState.Idle).OrderByDescending(x => x.State).Take(10))
            {
                Line(string.Format(CultureInfo.InvariantCulture, "  {0} {1,-4} {2,-26} {3,-16} {4,-10} {5,-10} {6,-18} {7}",
                    Mark(m.State), m.Abbreviation, m.Name, m.StockText, m.InText, m.OutText, m.CoverageText, m.ReasonText));
            }
        }

        private static List<ItemId> ItemsOf(ItemBundle bundle)
        {
            var list = new List<ItemId>(bundle.Count);
            for (int i = 0; i < bundle.Count; i++) list.Add(bundle[i].Item);
            return list;
        }

        /// <summary>Lo que entrega una unidad del plano, leído de la simulación.</summary>
        private static List<ItemId> Outputs(GameManager game, FlowNode n)
        {
            var list = new List<ItemId>();
            switch (n.Kind)
            {
                case FlowNodeKind.Line:
                {
                    ProductionLine line;
                    if (game.Context.Services.Get<LineState>().TryGet(n.Id, out line)) list.AddRange(ItemsOf(line.Recipe.Outputs));
                    break;
                }

                case FlowNodeKind.Manual:
                {
                    ManualStation st;
                    if (game.Context.Services.Get<ManualProductionState>().TryGet(n.Id, out st)) list.AddRange(ItemsOf(st.Recipe.Outputs));
                    break;
                }

                case FlowNodeKind.Dock:
                    list.AddRange(game.Context.Services.Get<DockState>().Rules.Select(r => r.Pallet));
                    break;
                default:
                {
                    RecyclingState r = game.Context.Services.Get<RecyclingState>();
                    for (int i = 0; i < r.SpentCount; i++) list.Add(r.SpentItem(i));
                    break;
                }
            }

            return list;
        }

        /// <summary>Lo que consume una unidad del plano, leído de la simulación.</summary>
        private static List<ItemId> Inputs(GameManager game, FlowNode n)
        {
            var list = new List<ItemId>();
            switch (n.Kind)
            {
                case FlowNodeKind.Line:
                {
                    ProductionLine line;
                    if (game.Context.Services.Get<LineState>().TryGet(n.Id, out line)) list.AddRange(ItemsOf(line.Recipe.Inputs));
                    break;
                }

                case FlowNodeKind.Manual:
                {
                    ManualStation st;
                    if (game.Context.Services.Get<ManualProductionState>().TryGet(n.Id, out st)) list.AddRange(ItemsOf(st.Recipe.Inputs));
                    break;
                }

                case FlowNodeKind.Dock:
                {
                    DockState dock = game.Context.Services.Get<DockState>();
                    list.AddRange(dock.Rules.Select(r => r.Box));
                    if (dock.HasFrames) list.AddRange(ItemsOf(dock.FrameRecipe.Inputs));
                    break;
                }
            }

            return list.Distinct().ToList();
        }

        private static int AuditNodes(GameManager game, FactoryFlowModel model, List<string> faults)
        {
            int bad = 0;
            LineState lines = game.Context.Services.Get<LineState>();
            foreach (ProductionLine line in lines.Lines)
            {
                if (model.Nodes.Count(n => n.Id == line.Key && n.Kind == FlowNodeKind.Line) == 1) continue;
                bad++;
                faults.Add("LÍNEA SIN NODO " + line.Key);
            }

            var unlocks = new UnlockProbe(game);
            bool dock = DockSystem.IsUnlocked(game.Context);
            if (dock != (model.Find(FactoryFlowModel.DockId) != null))
            {
                bad++;
                faults.Add("MUELLE");
            }

            if (unlocks.Has(RecyclingState.Unlock) != (model.Find(FactoryFlowModel.RemittanceId) != null))
            {
                bad++;
                faults.Add("REMESAS");
            }

            ManualProductionState manual = game.Context.Services.Get<ManualProductionState>();
            long now = game.Context.Clock.CurrentTick;
            foreach (FlowNode n in model.Nodes.Where(x => x.Kind == FlowNodeKind.Manual))
            {
                ManualStation st;
                bool inUse = manual.TryGet(n.Id, out st) && (st.Pending > 0 || st.Status == StationStatus.Blocked
                    || (st.LastCompletedTick >= 0 && now - st.LastCompletedTick <= 60L * game.Config.TicksPerSecond));
                if (inUse) continue;
                bad++;
                faults.Add("PUESTO SIN USO EN EL PLANO " + n.Id);
            }

            if (model.Nodes.Select(n => n.Id).Distinct().Count() != model.Nodes.Count)
            {
                bad++;
                faults.Add("NODO DUPLICADO");
            }

            return bad;
        }

        private static int AuditEdges(GameManager game, FactoryFlowModel model, List<string> faults)
        {
            int expected = 0;
            var outputs = model.Nodes.Select(n => Outputs(game, n)).ToList();
            var inputs = model.Nodes.Select(n => Inputs(game, n)).ToList();
            for (int c = 0; c < model.Nodes.Count; c++)
            {
                foreach (ItemId item in inputs[c])
                {
                    for (int p = 0; p < model.Nodes.Count; p++)
                    {
                        if (p != c && outputs[p].Contains(item)) expected++;
                    }
                }
            }

            int bad = 0;
            if (expected != model.Edges.Count)
            {
                bad++;
                faults.Add("FLUJOS " + model.Edges.Count + " FRENTE A " + expected + " ESPERADOS");
            }

            EconomyState eco = game.Context.Services.Get<EconomyState>();
            foreach (FlowEdge e in model.Edges)
            {
                ItemId item = eco.Catalog.Require(e.ItemKey);
                if (e.From != e.To && outputs[e.From].Contains(item) && inputs[e.To].Contains(item)) continue;
                bad++;
                faults.Add("FLUJO INVÁLIDO " + model.Nodes[e.From].Code + "→" + model.Nodes[e.To].Code + " " + e.ItemKey);
            }

            return bad;
        }

        private static int AuditStates(GameManager game, FactoryFlowModel model, List<string> faults)
        {
            int bad = 0;
            LineState lines = game.Context.Services.Get<LineState>();
            foreach (FlowNode n in model.Nodes.Where(x => x.Kind == FlowNodeKind.Line))
            {
                ProductionLine line;
                lines.TryGet(n.Id, out line);
                FlowState expected;
                switch (line.Status)
                {
                    case LineStatus.Starved:
                    case LineStatus.OutputBlocked:
                    case LineStatus.NoPower:
                    case LineStatus.Broken:
                    case LineStatus.SafetyHold:
                    case LineStatus.Locked:
                        expected = FlowState.Critical;
                        break;
                    case LineStatus.AtTarget:
                    case LineStatus.Off:
                        expected = FlowState.Idle;
                        break;
                    case LineStatus.Running:
                        expected = n.Limiting || (line.Definition.HasWear && line.Wear + 1e-9 >= LineDefinition.BreakdownWearStart + 0.3) ? FlowState.Warning : FlowState.Normal;
                        break;
                    default:
                        expected = FlowState.Warning;
                        break;
                }

                if (n.Limiting && n.Load + 1e-9 < FactoryFlowModel.FullLoad) expected = (FlowState)(-1);
                if (n.State == expected) continue;
                bad++;
                faults.Add("SEMÁFORO " + n.Code + " " + line.Status + " → " + n.State);
            }

            return bad;
        }

        /// <summary>Cierre aguas arriba de una caja calculado aparte del modelo.</summary>
        private static HashSet<int> Upstream(GameManager game, string boxKey)
        {
            RecipeGraph graph = game.Context.Services.Get<ProductionPlanning>().Graph;
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            var seen = new HashSet<int>();
            var stack = new Stack<ItemId>();
            stack.Push(eco.Catalog.Require(boxKey));
            while (stack.Count > 0)
            {
                ItemId item = stack.Pop();
                if (!seen.Add(item.Index)) continue;
                foreach (RecipeDefinition r in graph.ProducersOf(item))
                {
                    if (r.Station == RecipeStation.Dock && r.Outputs[0].Item != item) continue;
                    for (int i = 0; i < r.Inputs.Count; i++) stack.Push(r.Inputs[i].Item);
                }
            }

            return seen;
        }

        private static string Lines(int count) => count + (count == 1 ? " LÍNEA" : " LÍNEAS");

        private sealed class UnlockProbe
        {
            private readonly UnlockState _state;

            public UnlockProbe(GameManager game)
            {
                game.Context.Services.TryGet(out _state);
            }

            public bool Has(string id) => _state != null && _state.IsUnlocked(id);
        }
    }
}
