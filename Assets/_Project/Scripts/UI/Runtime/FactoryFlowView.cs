using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes que la vista del plano envía al puesto de mando.</summary>
    internal sealed class FlowActions
    {
        public Action<string> Select;
        public Action<string> Chain;
        public Action Toggle;
        public Action Expand;
        public Action Maintain;
    }

    /// <summary>
    /// PLANO DE FÁBRICA dentro de INDUSTRIA (0.0.20): unidades de producción en columnas por
    /// escalón de la cadena, flujos de material dibujados como curvas con semáforo, filtro por
    /// cadena, ficha de inspección del nodo seleccionado con sus órdenes y balance de
    /// materiales. La estructura solo se rehace cuando cambia la revisión del modelo; en cada
    /// refresco se copian textos y clases y los flujos se repintan solo si cambia su estado.
    /// </summary>
    internal sealed class FactoryFlowView
    {
        public const float NodeWidth = 196f;
        public const float NodeHeight = 70f;
        public const float GapX = 74f;
        public const float GapY = 12f;
        public const float Pad = 12f;
        public const float HeaderHeight = 24f;

        private readonly FactoryFlowModel _model;
        private readonly HintLine _hints;
        private readonly FlowActions _actions;
        private readonly Label _summary;
        private ScrollView _scroll;
        private float _height = -1f;
        private readonly VisualElement _chainsHost;
        private readonly List<Button> _chainButtons = new List<Button>();
        private readonly VisualElement _canvas;
        private readonly FlowEdgeLayer _edges;
        private readonly List<NodeView> _nodes = new List<NodeView>();
        private readonly List<Label> _columns = new List<Label>();
        private readonly Label _inspectTitle;
        private readonly VisualElement _inspectRows;
        private readonly List<Label> _inspectLabels = new List<Label>();
        private readonly VisualElement _inspectActions;
        private readonly Button _toggle;
        private readonly Button _expand;
        private readonly Button _maintain;
        private readonly VisualElement _materialsBody;
        private readonly List<MaterialView> _materials = new List<MaterialView>();
        private int _builtRevision = -1;
        private int _edgeSignature = int.MinValue;

        public FactoryFlowView(FactoryFlowModel model, HintLine hints, FlowActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions;
            Root = Ui.Box("flow");

            VisualElement body;
            VisualElement plan = Ui.Panel("PLANO DE FÁBRICA", out body, "flow__plan");
            _summary = Ui.Text(string.Empty, "flow__summary");
            body.Add(_summary);
            VisualElement bar = Ui.Box("flow__bar");
            bar.Add(Ui.Text("CADENA:", "flow__bar-label"));
            _chainsHost = Ui.Box("flow__chains");
            bar.Add(_chainsHost);
            bar.Add(Ui.Text(FactoryFlowModel.LegendText, "flow__legend"));
            body.Add(bar);

            VisualElement main = Ui.Box("flow__main");
            var scroll = new ScrollView(ScrollViewMode.VerticalAndHorizontal)
            {
                horizontalScrollerVisibility = ScrollerVisibility.Auto,
                verticalScrollerVisibility = ScrollerVisibility.Auto,
            };
            scroll.AddToClassList("flow__scroll");
            _scroll = scroll;
            _canvas = Ui.Box("flow__canvas");
            _edges = new FlowEdgeLayer(model);
            _canvas.Add(_edges);
            scroll.Add(_canvas);
            main.Add(scroll);

            VisualElement inspect = Ui.Box("flow__inspect");
            inspect.Add(Ui.Text("FICHA DE INSPECCIÓN", "cc-title"));
            _inspectTitle = Ui.Text(string.Empty, "flow__inspect-title");
            inspect.Add(_inspectTitle);
            _inspectRows = Ui.Box("flow__inspect-rows");
            inspect.Add(_inspectRows);
            _inspectActions = Ui.Box("actions");
            _toggle = Ui.Command(string.Empty, () => _actions.Toggle());
            _toggle.style.marginLeft = 0;
            _expand = Ui.Command(string.Empty, () => _actions.Expand());
            _maintain = Ui.Command("MANTENIMIENTO", () => _actions.Maintain());
            _inspectActions.Add(_toggle);
            _inspectActions.Add(_expand);
            _inspectActions.Add(_maintain);
            inspect.Add(_inspectActions);
            main.Add(inspect);
            body.Add(main);
            Root.Add(plan);

            VisualElement materials = Ui.Panel("BALANCE DE MATERIALES · ÚLTIMA HORA DE CAMPAÑA", out _materialsBody, "flow__materials");
            _materialsBody.Add(new MaterialView(true).Root);
            Root.Add(materials);
        }

        public VisualElement Root { get; }

        /// <summary>Alto del lienzo del plano según la pantalla (0.0.84, <c>ScreenArrangement.FrameHeight</c>).</summary>
        public void SetHeight(float height)
        {
            if (_scroll == null || height == _height) return;
            _height = height;
            _scroll.style.height = height;
        }

        public static float X(int column) => Pad + column * (NodeWidth + GapX);

        public static float Y(int row) => HeaderHeight + Pad + row * (NodeHeight + GapY);

        public void Refresh()
        {
            Ui.SetText(_summary, _model.SummaryText);
            BindChains();
            if (_builtRevision != _model.Revision) Rebuild();
            IReadOnlyList<FlowNode> nodes = _model.Nodes;
            for (int i = 0; i < _nodes.Count && i < nodes.Count; i++) _nodes[i].Bind(nodes[i]);

            int signature = EdgeSignature();
            if (signature != _edgeSignature)
            {
                _edgeSignature = signature;
                _edges.MarkDirtyRepaint();
            }

            BindInspect();
            BindMaterials();
        }

        private void Rebuild()
        {
            _builtRevision = _model.Revision;
            _edgeSignature = int.MinValue;
            IReadOnlyList<FlowNode> nodes = _model.Nodes;
            while (_nodes.Count < nodes.Count)
            {
                int index = _nodes.Count;
                var view = new NodeView(() => index < _model.Nodes.Count ? _model.Nodes[index].Id : null, id => _actions.Select(id));
                _nodes.Add(view);
                _canvas.Add(view.Root);
                _hints.Attach(view.Root, () => index < _model.Nodes.Count
                    ? _model.Nodes[index].Code + " · " + _model.Nodes[index].Title + ": " + _model.Nodes[index].StatusText + " · " + _model.Nodes[index].MetricText
                    : string.Empty);
            }

            for (int i = 0; i < _nodes.Count; i++)
            {
                bool visible = i < nodes.Count;
                _nodes[i].Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (!visible) continue;
                _nodes[i].Root.style.left = X(nodes[i].Column);
                _nodes[i].Root.style.top = Y(nodes[i].Row);
            }

            IReadOnlyList<string> titles = _model.ColumnTitles;
            while (_columns.Count < titles.Count)
            {
                Label label = Ui.Text(string.Empty, "flow__column");
                _columns.Add(label);
                _canvas.Add(label);
            }

            for (int c = 0; c < _columns.Count; c++)
            {
                bool visible = c < titles.Count;
                _columns[c].style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (!visible) continue;
                Ui.SetText(_columns[c], titles[c]);
                _columns[c].style.left = X(c);
                _columns[c].style.top = 4;
            }

            float width = Pad * 2 + Math.Max(1, _model.ColumnCount) * (NodeWidth + GapX) - GapX;
            float height = HeaderHeight + Pad * 2 + Math.Max(1, _model.RowCount) * (NodeHeight + GapY);
            _canvas.style.width = width;
            _canvas.style.height = height;
            _edges.style.width = width;
            _edges.style.height = height;
        }

        private int EdgeSignature()
        {
            unchecked
            {
                int h = _model.Revision * 397;
                IReadOnlyList<FlowEdge> edges = _model.Edges;
                for (int i = 0; i < edges.Count; i++) h = h * 31 + (int)edges[i].State * 2 + (edges[i].Highlighted ? 1 : 0);
                return h;
            }
        }

        private void BindChains()
        {
            IReadOnlyList<FlowChainOption> chains = _model.Chains;
            while (_chainButtons.Count < chains.Count)
            {
                int index = _chainButtons.Count;
                Button b = Ui.Command(string.Empty, () =>
                {
                    if (index < _model.Chains.Count) _actions.Chain(_model.Chains[index].ItemKey);
                }, "flow__chain");
                if (index == 0) b.style.marginLeft = 0;
                _chainButtons.Add(b);
                _chainsHost.Add(b);
            }

            for (int i = 0; i < _chainButtons.Count; i++)
            {
                bool visible = i < chains.Count;
                _chainButtons[i].style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (!visible) continue;
                if (_chainButtons[i].text != chains[i].Label) _chainButtons[i].text = chains[i].Label;
                Ui.Toggle(_chainButtons[i], "flow__chain--on", chains[i].Selected);
            }
        }

        private void BindInspect()
        {
            Ui.SetText(_inspectTitle, _model.InspectTitle);
            IReadOnlyList<FlowInspectRow> rows = _model.Inspect;
            while (_inspectLabels.Count < rows.Count)
            {
                Label label = Ui.Text(string.Empty, "flow__inspect-row");
                _inspectLabels.Add(label);
                _inspectRows.Add(label);
            }

            for (int i = 0; i < _inspectLabels.Count; i++)
            {
                bool visible = i < rows.Count;
                _inspectLabels[i].style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (!visible) continue;
                Ui.SetText(_inspectLabels[i], rows[i].Text);
                StateClasses(_inspectLabels[i], "flow-state", rows[i].State);
            }

            _inspectActions.style.display = _model.InspectIsLine ? DisplayStyle.Flex : DisplayStyle.None;
            if (_toggle.text != _model.ToggleText) _toggle.text = _model.ToggleText;
            if (_expand.text != _model.ExpandText) _expand.text = _model.ExpandText;
            _expand.SetEnabled(_model.CanExpand);
            _maintain.SetEnabled(_model.CanMaintain);
        }

        private void BindMaterials()
        {
            IReadOnlyList<FlowMaterialRow> rows = _model.Materials;
            while (_materials.Count < rows.Count)
            {
                var view = new MaterialView(false);
                _materials.Add(view);
                _materialsBody.Add(view.Root);
            }

            for (int i = 0; i < _materials.Count; i++)
            {
                bool visible = i < rows.Count;
                _materials[i].Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible) _materials[i].Bind(rows[i]);
            }
        }

        internal static void StateClasses(VisualElement e, string prefix, FlowState state)
        {
            Ui.Toggle(e, prefix + "--normal", state == FlowState.Normal);
            Ui.Toggle(e, prefix + "--warning", state == FlowState.Warning);
            Ui.Toggle(e, prefix + "--critical", state == FlowState.Critical);
            Ui.Toggle(e, prefix + "--idle", state == FlowState.Idle);
        }

        private sealed class NodeView
        {
            private readonly Label _code;
            private readonly Label _title;
            private readonly Label _status;
            private readonly Label _metric;
            private readonly VisualElement _fill;

            public NodeView(Func<string> id, Action<string> select)
            {
                Root = Ui.Box("flow-node");
                Root.style.position = Position.Absolute;
                Root.style.width = NodeWidth;
                Root.style.height = NodeHeight;
                VisualElement head = Ui.Box("flow-node__head");
                _code = Ui.Text(string.Empty, "flow-node__code");
                _title = Ui.Text(string.Empty, "flow-node__title");
                head.Add(_code);
                head.Add(_title);
                Root.Add(head);
                _status = Ui.Text(string.Empty, "flow-node__status");
                Root.Add(_status);
                _metric = Ui.Text(string.Empty, "flow-node__metric");
                Root.Add(_metric);
                VisualElement bar = Ui.Box("flow-node__bar");
                _fill = Ui.Box("flow-node__fill");
                bar.Add(_fill);
                Root.Add(bar);
                Root.RegisterCallback<ClickEvent>(e =>
                {
                    string target = id();
                    if (target != null) select(target);
                });
            }

            public VisualElement Root { get; }

            public void Bind(FlowNode node)
            {
                Ui.SetText(_code, node.Code);
                Ui.SetText(_title, node.Title);
                Ui.SetText(_status, node.StatusText);
                Ui.SetText(_metric, node.MetricText);
                Ui.SetWidthPercent(_fill, node.Load);
                StateClasses(Root, "flow-node", node.State);
                Ui.Toggle(Root, "flow-node--dim", !node.Highlighted);
                Ui.Toggle(Root, "flow-node--selected", node.Selected);
                Ui.Toggle(Root, "flow-node--limiting", node.Limiting);
                Ui.Toggle(Root, "flow-node--bottleneck", node.Bottleneck);
            }
        }

        private sealed class MaterialView
        {
            private readonly Label _abbr;
            private readonly Label _name;
            private readonly Label _stock;
            private readonly Label _in;
            private readonly Label _out;
            private readonly Label _coverage;
            private readonly Label _reason;
            private readonly Label _brake;

            public MaterialView(bool header)
            {
                Root = Ui.Box("flow-mat", header ? "flow-mat--head" : null);
                _abbr = Ui.Text(header ? "ART." : string.Empty, "flow-mat__abbr");
                _name = Ui.Text(header ? "MATERIAL" : string.Empty, "flow-mat__name");
                _stock = Ui.Text(header ? "EN BASE / TECHO" : string.Empty, "flow-mat__stock");
                _in = Ui.Text(header ? "ENTRA" : string.Empty, "flow-mat__rate");
                _out = Ui.Text(header ? "SALE" : string.Empty, "flow-mat__rate");
                _coverage = Ui.Text(header ? "COBERTURA" : string.Empty, "flow-mat__coverage");
                _reason = Ui.Text(header ? "SITUACIÓN" : string.Empty, "flow-mat__reason");
                _brake = Ui.Text(header ? "DIAGNÓSTICO 1H" : string.Empty, "flow-mat__brake");
                Root.Add(_abbr);
                Root.Add(_name);
                Root.Add(_stock);
                Root.Add(_in);
                Root.Add(_out);
                Root.Add(_coverage);
                Root.Add(_reason);
                Root.Add(_brake);
            }

            public VisualElement Root { get; }

            public void Bind(FlowMaterialRow row)
            {
                Ui.SetText(_abbr, row.Abbreviation);
                Ui.SetText(_name, row.Name);
                Ui.SetText(_stock, row.StockText);
                Ui.SetText(_in, row.InText);
                Ui.SetText(_out, row.OutText);
                Ui.SetText(_coverage, row.CoverageText);
                Ui.SetText(_reason, row.ReasonText);
                Ui.SetText(_brake, row.BrakeText);
                Ui.Toggle(Root, "flow-mat--brake", row.Brake);
                StateClasses(Root, "flow-mat", row.State);
                Ui.Toggle(Root, "flow-mat--dim", !row.Highlighted);
            }
        }
    }

    /// <summary>
    /// Flujos del plano: una curva por arista, de la salida del productor a la entrada del
    /// consumidor, con punta de flecha. Se dibuja con una malla propia (cuadriláteros por
    /// tramo, color por vértice) sin texturas ni elementos por segmento.
    /// </summary>
    internal sealed class FlowEdgeLayer : VisualElement
    {
        private const int Segments = 14;
        private const float Arrow = 6f;

        private static readonly Color32 Green = new Color32(0x7D, 0xD8, 0x7A, 0xFF);
        private static readonly Color32 Amber = new Color32(0xF0, 0xB4, 0x3C, 0xFF);
        private static readonly Color32 Red = new Color32(0xF2, 0x5A, 0x4E, 0xFF);
        private static readonly Color32 Grey = new Color32(0x3B, 0x58, 0x70, 0xFF);

        private readonly FactoryFlowModel _model;

        public FlowEdgeLayer(FactoryFlowModel model)
        {
            _model = model;
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0;
            style.top = 0;
            generateVisualContent += Generate;
        }

        private void Generate(MeshGenerationContext context)
        {
            IReadOnlyList<FlowEdge> edges = _model.Edges;
            IReadOnlyList<FlowNode> nodes = _model.Nodes;
            int count = Math.Min(edges.Count, 1000);
            if (count == 0) return;
            int vertices = count * (Segments * 4 + 3);
            int indices = count * (Segments * 6 + 3);
            MeshWriteData mesh = context.Allocate(vertices, indices);
            ushort v = 0;
            for (int i = 0; i < count; i++)
            {
                FlowEdge e = edges[i];
                FlowNode from = nodes[e.From];
                FlowNode to = nodes[e.To];
                var p0 = new Vector2(FactoryFlowView.X(from.Column) + FactoryFlowView.NodeWidth,
                    FactoryFlowView.Y(from.Row) + FactoryFlowView.NodeHeight * (e.FromSlot + 1) / (e.FromSlots + 1));
                var p3 = new Vector2(FactoryFlowView.X(to.Column) - Arrow,
                    FactoryFlowView.Y(to.Row) + FactoryFlowView.NodeHeight * (e.ToSlot + 1) / (e.ToSlots + 1));
                float reach = Mathf.Max(36f, Mathf.Abs(p3.x - p0.x) * 0.5f);
                Vector2 c1 = p0 + new Vector2(reach, e.Backward ? FactoryFlowView.NodeHeight : 0);
                Vector2 c2 = p3 - new Vector2(reach, e.Backward ? -FactoryFlowView.NodeHeight : 0);
                Color32 color = ColorOf(e.State);
                if (!e.Highlighted) color.a = 0x38;
                float half = e.State == FlowState.Critical ? 1.6f : e.State == FlowState.Idle ? 0.8f : 1.1f;

                Vector2 a = p0;
                for (int s = 1; s <= Segments; s++)
                {
                    Vector2 b = Bezier(p0, c1, c2, p3, s / (float)Segments);
                    Vector2 dir = (b - a).normalized;
                    var normal = new Vector2(-dir.y, dir.x) * half;
                    mesh.SetNextVertex(V(a + normal, color));
                    mesh.SetNextVertex(V(a - normal, color));
                    mesh.SetNextVertex(V(b - normal, color));
                    mesh.SetNextVertex(V(b + normal, color));
                    mesh.SetNextIndex(v);
                    mesh.SetNextIndex((ushort)(v + 1));
                    mesh.SetNextIndex((ushort)(v + 2));
                    mesh.SetNextIndex(v);
                    mesh.SetNextIndex((ushort)(v + 2));
                    mesh.SetNextIndex((ushort)(v + 3));
                    v += 4;
                    a = b;
                }

                // Punta de flecha hacia el consumidor.
                mesh.SetNextVertex(V(p3 + new Vector2(0, -Arrow * 0.6f), color));
                mesh.SetNextVertex(V(p3 + new Vector2(Arrow, 0), color));
                mesh.SetNextVertex(V(p3 + new Vector2(0, Arrow * 0.6f), color));
                mesh.SetNextIndex(v);
                mesh.SetNextIndex((ushort)(v + 1));
                mesh.SetNextIndex((ushort)(v + 2));
                v += 3;
            }
        }

        private static Color32 ColorOf(FlowState state)
        {
            switch (state)
            {
                case FlowState.Normal: return Green;
                case FlowState.Warning: return Amber;
                case FlowState.Critical: return Red;
                default: return Grey;
            }
        }

        private static Vector2 Bezier(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            float u = 1 - t;
            return u * u * u * p0 + 3 * u * u * t * p1 + 3 * u * t * t * p2 + t * t * t * p3;
        }

        private static Vertex V(Vector2 p, Color32 color)
        {
            return new Vertex { position = new Vector3(p.x, p.y, Vertex.nearZ), tint = color };
        }
    }
}
