using System;
using System.Collections.Generic;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// MAPA TÁCTICO DE RUTAS en la pestaña LOGÍSTICA (0.0.26): situación de la red, criterio de
    /// ruta (RÁPIDA / EQUILIBRADA / SEGURA), zapadores, plano con las rutas coloreadas por riesgo
    /// (trazo grueso: itinerario elegido a algún sector; discontinuo: firme dañado; rojo
    /// discontinuo: bloqueada; gris discontinuo: cerrada por el mando) y los nodos con su
    /// indicativo, itinerario a cada sector y lista de rutas con CERRAR / REABRIR y PRIORIZAR
    /// DESPEJE.
    /// </summary>
    internal sealed class RouteMapView
    {
        private const float Padding = 26f;
        private const float MarkerWidth = 40f;
        private const float MarkerHeight = 18f;

        private readonly RouteMapModel _model;
        private readonly HintLine _hints;
        private readonly Action<RouteEdgeView> _toggleClosed;
        private readonly Action<RouteEdgeView> _prioritize;
        private readonly Label _status;
        private readonly Label _reference;
        private readonly Label _engineers;
        private readonly Label _summary;
        private readonly Button[] _criteria = new Button[3];
        private readonly VisualElement _map;
        private readonly RouteEdgeLayer _layer;
        private readonly VisualElement _sectorsHost;
        private readonly VisualElement _edgesHost;
        private readonly List<Label> _markers = new List<Label>();
        private readonly List<SectorLine> _sectors = new List<SectorLine>();
        private readonly List<EdgeLine> _edges = new List<EdgeLine>();
        private int _structure = -1;
        private string _painted = string.Empty;

        public RouteMapView(RouteMapModel model, HintLine hints, Action<RouteEdgeView> toggleClosed, Action<RouteEdgeView> prioritize, Action<RouteCriterion> criterion)
        {
            _model = model;
            _hints = hints;
            _toggleClosed = toggleClosed;
            _prioritize = prioritize;
            VisualElement body;
            Root = Ui.Panel("MAPA TÁCTICO DE RUTAS", out body, "routes");
            _status = Ui.Text(string.Empty, "routes__status");
            body.Add(_status);

            VisualElement criteria = Ui.Box("routes__criteria");
            criteria.Add(Ui.Text("CRITERIO DE RUTA", "routes__criteria-label"));
            RouteCriterion[] values = { RouteCriterion.Fastest, RouteCriterion.Balanced, RouteCriterion.Safest };
            for (int i = 0; i < values.Length; i++)
            {
                RouteCriterion value = values[i];
                _criteria[i] = Ui.Command(RoutePlanner.Label(value), () => criterion(value), "routes__criterion");
                criteria.Add(_criteria[i]);
            }

            hints.Attach(criteria, () => "CRITERIO DE RUTA: RÁPIDA BUSCA EL MENOR TIEMPO; SEGURA, EL MENOR RIESGO ACUMULADO; EQUILIBRADA PONDERA AMBOS. SE APLICA A TODOS LOS ITINERARIOS.");
            body.Add(criteria);
            _reference = Ui.Text(string.Empty, "routes__reference");
            body.Add(_reference);
            _engineers = Ui.Text(string.Empty, "routes__engineers");
            hints.Attach(_engineers, () => "ZAPADORES: CADA SECCIÓN DESPEJA UN BLOQUEO A LA VEZ, PRIMERO EL PRIORIZADO POR EL MANDO Y DESPUÉS EL MÁS ANTIGUO.");
            body.Add(_engineers);

            _map = Ui.Box("routes__map");
            _layer = new RouteEdgeLayer(model, Padding);
            _map.Add(_layer);
            _map.RegisterCallback<GeometryChangedEvent>(evt => PlaceMarkers(true));
            body.Add(_map);

            body.Add(Ui.Text("ITINERARIOS DESDE BASE CENTRAL", "routes__heading"));
            _sectorsHost = Ui.Box("routes__sectors");
            body.Add(_sectorsHost);
            body.Add(Ui.Text("RUTAS DEL PERÍMETRO", "routes__heading"));
            _edgesHost = Ui.Box("routes__edges");
            body.Add(_edgesHost);
            _summary = Ui.Text(string.Empty, "routes__summary");
            body.Add(_summary);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Visible) return;
            Ui.SetText(_status, _model.StatusText);
            Ui.SetText(_reference, _model.ReferenceText);
            Ui.SetText(_engineers, _model.EngineersText);
            Ui.SetText(_summary, _model.SummaryText);
            Ui.Toggle(Root, "routes--alert", _model.Alert);
            for (int i = 0; i < _criteria.Length; i++) Ui.Toggle(_criteria[i], "routes__criterion--on", (int)_model.Criterion == i);
            if (_structure != _model.StructureRevision) Rebuild();
            PlaceMarkers(false);
            if (!string.Equals(_painted, _model.Signature, StringComparison.Ordinal))
            {
                _painted = _model.Signature;
                _layer.MarkDirtyRepaint();
            }

            IReadOnlyList<SectorRouteRow> sectors = _model.Sectors;
            for (int i = 0; i < _sectors.Count && i < sectors.Count; i++) _sectors[i].Bind(sectors[i]);
            IReadOnlyList<RouteEdgeView> edges = _model.Edges;
            for (int i = 0; i < _edges.Count && i < edges.Count; i++) _edges[i].Bind(edges[i]);
        }

        private void Rebuild()
        {
            _structure = _model.StructureRevision;
            foreach (Label marker in _markers) marker.RemoveFromHierarchy();
            _markers.Clear();
            IReadOnlyList<RouteNodeView> nodes = _model.Nodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                int index = i;
                Label marker = Ui.Text(nodes[i].Callsign, "routes__node", "routes__node--" + nodes[i].Kind.ToString().ToLowerInvariant());
                marker.style.position = Position.Absolute;
                marker.style.width = MarkerWidth;
                marker.style.height = MarkerHeight;
                _hints.Attach(marker, () => index < _model.Nodes.Count ? _model.Nodes[index].Hint : string.Empty);
                _markers.Add(marker);
                _map.Add(marker);
            }

            _sectorsHost.Clear();
            _sectors.Clear();
            for (int i = 0; i < _model.Sectors.Count; i++)
            {
                var line = new SectorLine();
                _sectors.Add(line);
                _sectorsHost.Add(line.Root);
            }

            _edgesHost.Clear();
            _edges.Clear();
            for (int i = 0; i < _model.Edges.Count; i++)
            {
                int index = i;
                Func<RouteEdgeView> current = () => index < _model.Edges.Count ? _model.Edges[index] : null;
                var line = new EdgeLine(current, _toggleClosed, _prioritize, _hints);
                _edges.Add(line);
                _edgesHost.Add(line.Root);
            }

            _painted = string.Empty;
        }

        private void PlaceMarkers(bool geometry)
        {
            Rect rect = _map.contentRect;
            if (rect.width <= 1 || rect.height <= 1) return;
            IReadOnlyList<RouteNodeView> nodes = _model.Nodes;
            for (int i = 0; i < _markers.Count && i < nodes.Count; i++)
            {
                Vector2 p = RouteEdgeLayer.Point(nodes[i], rect, Padding);
                Label marker = _markers[i];
                marker.style.left = p.x - MarkerWidth / 2;
                marker.style.top = p.y - MarkerHeight / 2;
                Ui.Toggle(marker, "routes__node--isolated", nodes[i].Isolated);
            }

            if (geometry) _layer.MarkDirtyRepaint();
        }

        private sealed class SectorLine
        {
            private readonly Label _name;
            private readonly Label _path;
            private readonly Label _text;

            public SectorLine()
            {
                Root = Ui.Box("routes__sector");
                _name = Ui.Text(string.Empty, "routes__sector-name");
                _path = Ui.Text(string.Empty, "routes__sector-path");
                _text = Ui.Text(string.Empty, "routes__sector-text");
                Root.Add(_name);
                Root.Add(_path);
                Root.Add(_text);
            }

            public VisualElement Root { get; }

            public void Bind(SectorRouteRow row)
            {
                Ui.SetText(_name, row.Callsign + " " + row.Name);
                Ui.SetText(_path, row.Path);
                Ui.SetText(_text, row.Text);
                Ui.Toggle(Root, "routes__sector--cut", row.Band == RiskBand.Cut);
                Ui.Toggle(Root, "routes__sector--high", row.Band == RiskBand.High);
                Ui.Toggle(Root, "routes__sector--medium", row.Band == RiskBand.Medium);
            }
        }

        private sealed class EdgeLine
        {
            private readonly Func<RouteEdgeView> _current;
            private readonly Label _name;
            private readonly Label _road;
            private readonly Label _status;
            private readonly Label _risk;
            private readonly Button _close;
            private readonly Button _priority;

            public EdgeLine(Func<RouteEdgeView> current, Action<RouteEdgeView> toggleClosed, Action<RouteEdgeView> prioritize, HintLine hints)
            {
                _current = current;
                Root = Ui.Box("routes__edge");
                VisualElement head = Ui.Box("routes__edge-head");
                _name = Ui.Text(string.Empty, "routes__edge-name");
                _road = Ui.Text(string.Empty, "routes__edge-road");
                _risk = Ui.Text(string.Empty, "routes__edge-risk");
                head.Add(_name);
                head.Add(_road);
                head.Add(_risk);
                Root.Add(head);
                VisualElement foot = Ui.Box("routes__edge-foot");
                _status = Ui.Text(string.Empty, "routes__edge-status");
                foot.Add(_status);
                _close = Ui.Command(string.Empty, () =>
                {
                    RouteEdgeView e = _current();
                    if (e != null) toggleClosed(e);
                }, "routes__edge-button");
                _priority = Ui.Command(string.Empty, () =>
                {
                    RouteEdgeView e = _current();
                    if (e != null && e.Blocked) prioritize(e);
                }, "routes__edge-button");
                foot.Add(_priority);
                foot.Add(_close);
                Root.Add(foot);
                hints.Attach(_close, () =>
                {
                    RouteEdgeView e = _current();
                    if (e == null) return string.Empty;
                    return e.Closed
                        ? "REABRIR: LA RUTA VUELVE A CONTAR PARA LOS ITINERARIOS SI SU FIRME LO PERMITE."
                        : "CERRAR: EL MANDO RETIRA LA RUTA DEL TRÁFICO. LOS ITINERARIOS SE CALCULAN SIN ELLA; SI ERA LA ÚNICA, EL SECTOR QUEDA SIN RUTA.";
                });
                hints.Attach(_priority, () => "PRIORIZAR DESPEJE: UNA SECCIÓN DE ZAPADORES PASA A ESTE BLOQUEO ANTES QUE A LOS DEMÁS.");
            }

            public VisualElement Root { get; }

            public void Bind(RouteEdgeView e)
            {
                Ui.SetText(_name, e.Name + " (" + e.Ends + ")");
                Ui.SetText(_road, e.RoadText);
                Ui.SetText(_risk, e.RiskText);
                Ui.SetText(_status, e.StatusText);
                _close.text = e.Closed ? "REABRIR" : "CERRAR";
                _priority.text = e.Prioritized ? "QUITAR PRIORIDAD" : "PRIORIZAR DESPEJE";
                _priority.style.display = e.Blocked ? DisplayStyle.Flex : DisplayStyle.None;
                _close.style.display = e.Unopened ? DisplayStyle.None : DisplayStyle.Flex;
                Ui.Toggle(Root, "routes__edge--unopened", e.Unopened);
                Ui.Toggle(Root, "routes__edge--cut", e.Band == RiskBand.Cut);
                Ui.Toggle(Root, "routes__edge--high", e.Band == RiskBand.High);
                Ui.Toggle(Root, "routes__edge--medium", e.Band == RiskBand.Medium);
                Ui.Toggle(Root, "routes__edge--degraded", e.Degraded);
                Ui.Toggle(Root, "routes__edge--route", e.OnRoute);
                Ui.Toggle(Root, "routes__edge--hostile", e.Hostile);
            }
        }
    }

    /// <summary>
    /// Trazado de las rutas del mapa táctico con una malla propia: un cuadrilátero por tramo o por
    /// guion, color por banda de riesgo. Solo se repinta cuando cambia la firma del modelo o el
    /// tamaño del plano.
    /// </summary>
    internal sealed class RouteEdgeLayer : VisualElement
    {
        private const float Dash = 7f;
        private const float Gap = 5f;

        private static readonly Color32 Green = new Color32(0x7D, 0xD8, 0x7A, 0xFF);
        private static readonly Color32 Amber = new Color32(0xF0, 0xB4, 0x3C, 0xFF);
        private static readonly Color32 Red = new Color32(0xF2, 0x5A, 0x4E, 0xFF);
        private static readonly Color32 Grey = new Color32(0x3B, 0x58, 0x70, 0xFF);
        private static readonly Color32 Dim = new Color32(0x26, 0x39, 0x4A, 0xFF);

        private readonly RouteMapModel _model;
        private readonly float _padding;
        private readonly List<Vector2> _quads = new List<Vector2>();
        private readonly List<Color32> _colors = new List<Color32>();

        public RouteEdgeLayer(RouteMapModel model, float padding)
        {
            _model = model;
            _padding = padding;
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0;
            style.top = 0;
            style.right = 0;
            style.bottom = 0;
            generateVisualContent += Generate;
        }

        /// <summary>Punto del plano de un nodo dentro de <paramref name="rect"/> con margen.</summary>
        public static Vector2 Point(RouteNodeView node, Rect rect, float padding)
        {
            float w = Mathf.Max(1f, rect.width - 2 * padding);
            float h = Mathf.Max(1f, rect.height - 2 * padding);
            return new Vector2(padding + (float)node.X * w, padding + (float)node.Y * h);
        }

        private void Generate(MeshGenerationContext context)
        {
            IReadOnlyList<RouteEdgeView> edges = _model.Edges;
            IReadOnlyList<RouteNodeView> nodes = _model.Nodes;
            Rect rect = contentRect;
            if (edges.Count == 0 || rect.width <= 1 || rect.height <= 1) return;
            _quads.Clear();
            _colors.Clear();
            for (int i = 0; i < edges.Count; i++)
            {
                RouteEdgeView e = edges[i];
                if (e.From >= nodes.Count || e.To >= nodes.Count) continue;
                Vector2 a = Point(nodes[e.From], rect, _padding);
                Vector2 b = Point(nodes[e.To], rect, _padding);
                Color32 color = ColorOf(e);
                float half = e.OnRoute ? 2.0f : e.Unopened ? 0.6f : 1.0f;
                bool dashed = e.Band == RiskBand.Cut || e.Degraded;
                if (!dashed)
                {
                    AddQuad(a, b, half, color);
                    continue;
                }

                float length = Vector2.Distance(a, b);
                Vector2 dir = length > 0 ? (b - a) / length : Vector2.zero;
                // Vía secundaria sin abrir (0.0.37): punteado corto y tenue.
                float dash = e.Unopened ? 3f : Dash;
                float gap = e.Unopened ? 6f : Gap;
                for (float s = 0; s < length; s += dash + gap)
                {
                    AddQuad(a + dir * s, a + dir * Mathf.Min(length, s + dash), half, color);
                }
            }

            int quads = _colors.Count;
            if (quads == 0) return;
            int limit = Math.Min(quads, 60000 / 4);
            MeshWriteData mesh = context.Allocate(limit * 4, limit * 6);
            ushort v = 0;
            for (int q = 0; q < limit; q++)
            {
                for (int k = 0; k < 4; k++)
                {
                    Vector2 p = _quads[q * 4 + k];
                    mesh.SetNextVertex(new Vertex { position = new Vector3(p.x, p.y, Vertex.nearZ), tint = _colors[q] });
                }

                mesh.SetNextIndex(v);
                mesh.SetNextIndex((ushort)(v + 1));
                mesh.SetNextIndex((ushort)(v + 2));
                mesh.SetNextIndex(v);
                mesh.SetNextIndex((ushort)(v + 2));
                mesh.SetNextIndex((ushort)(v + 3));
                v += 4;
            }
        }

        private void AddQuad(Vector2 a, Vector2 b, float half, Color32 color)
        {
            Vector2 d = b - a;
            if (d.sqrMagnitude < 1e-6f) return;
            Vector2 n = new Vector2(-d.y, d.x).normalized * half;
            _quads.Add(a + n);
            _quads.Add(a - n);
            _quads.Add(b - n);
            _quads.Add(b + n);
            _colors.Add(color);
        }

        private static Color32 ColorOf(RouteEdgeView e)
        {
            if (e.Unopened) return Dim;
            if (e.Band == RiskBand.Cut) return e.Blocked ? Red : Grey;
            switch (e.Band)
            {
                case RiskBand.High: return Red;
                case RiskBand.Medium: return Amber;
                default: return Green;
            }
        }
    }
}
