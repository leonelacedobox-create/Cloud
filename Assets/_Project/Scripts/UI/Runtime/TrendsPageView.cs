using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Pestaña TENDENCIAS (0.0.74). Columna izquierda: series del registrador por área con su último valor, variación,
    /// sentido y traza corta; las filas en alarma van en rojo y las que se acercan a su umbral en ámbar. Pulsar una fila
    /// la lleva a la gráfica; con el botón derecho (o Mayús) se superpone como comparación. Columna derecha: resolución,
    /// gráfica con escala, umbral, recta de ajuste y cursor, cifras de la ventana, ritmo y pronóstico de umbral. Solo lee
    /// y ordena <see cref="TrendModel"/>: no cursa órdenes a la simulación.
    /// </summary>
    internal sealed class TrendsPageView
    {
        private readonly TrendModel _model;
        private readonly HintLine _hints;
        private readonly Action _changed;
        private readonly Label _status;
        private readonly Label _alarms;
        private readonly VisualElement _blockHost;
        private readonly List<RowView> _rows = new List<RowView>();
        private readonly Label _title;
        private readonly Label _header;
        private readonly Label _span;
        private readonly VisualElement _resolutionHost;
        private readonly List<Button> _resolutions = new List<Button>();
        private readonly Button _compare;
        private readonly VisualElement _frame;
        private readonly TrendCanvas _canvas;
        private readonly List<Label> _valueTicks = new List<Label>();
        private readonly List<Label> _timeTicks = new List<Label>();
        private readonly Label _hover;
        private readonly Label _stats;
        private readonly Label _slope;
        private readonly Label _forecast;
        private readonly Label _description;
        private IReadOnlyList<TrendRow> _boundRows;
        private int _boundCount = -1;
        private int _shownRevision = -1;

        public TrendsPageView(TrendModel model, HintLine hints, Action changed)
        {
            _model = model;
            _hints = hints;
            _changed = changed;
            Root = Ui.Box("page-columns", "trends");

            ScrollView left = Ui.Scroll("trends__left");
            Root.Add(left);
            VisualElement host = left.contentContainer;
            _status = Ui.Text(string.Empty, "map__status");
            hints.Attach(_status, () => "EL REGISTRADOR MIDE CADA SERIE AL CERRAR EL MINUTO QUE LE TOCA SEGÚN SU RESOLUCIÓN Y GUARDA LA VENTANA COMPLETA CON LA PARTIDA.");
            host.Add(_status);
            _alarms = Ui.Text(string.Empty, "trends__alarms");
            host.Add(_alarms);
            _blockHost = Ui.Box("trends__blocks");
            host.Add(_blockHost);

            VisualElement right = Ui.Box("trends__right");
            Root.Add(right);
            _title = Ui.Text(string.Empty, "trends__title");
            right.Add(_title);
            _header = Ui.Text(string.Empty, "map__clock");
            right.Add(_header);
            VisualElement bar = Ui.Box("map__layers");
            right.Add(bar);
            _resolutionHost = Ui.Box("trends__resolutions");
            bar.Add(_resolutionHost);
            _compare = Ui.Command("SIN COMPARACIÓN", () =>
            {
                _model.SetCompare(null);
                Changed();
            }, "map__layer");
            hints.Attach(_compare, () => "PULSA CON EL BOTÓN DERECHO (O CON MAYÚS) UNA SERIE DE LA IZQUIERDA PARA SUPERPONERLA EN AZUL, CON SU PROPIA ESCALA. ESTE MANDO LA RETIRA.");
            bar.Add(_compare);
            _span = Ui.Text(string.Empty, "map__clock");
            right.Add(_span);

            _frame = Ui.Box("map__frame", "trends__frame");
            right.Add(_frame);
            _canvas = new TrendCanvas(model);
            _frame.Add(_canvas);
            _frame.RegisterCallback<PointerMoveEvent>(evt =>
            {
                Rect plot = _canvas.Plot();
                Vector2 local = _frame.WorldToLocal(evt.position);
                float x = plot.width > 1 ? (local.x - plot.x) / plot.width : -1f;
                _model.HoverAt(x < -0.02f || x > 1.02f ? -1f : Mathf.Clamp01(x));
                Repaint();
            });
            _frame.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                _model.HoverAt(-1f);
                Repaint();
            });
            _frame.RegisterCallback<GeometryChangedEvent>(_ => Layout());

            _hover = Ui.Text(string.Empty, "trends__hover");
            right.Add(_hover);
            _stats = Ui.Text(string.Empty, "front__line");
            right.Add(_stats);
            _slope = Ui.Text(string.Empty, "front__line");
            hints.Attach(_slope, () => "RITMO POR MÍNIMOS CUADRADOS SOBRE LAS ÚLTIMAS MUESTRAS DE LA RESOLUCIÓN ELEGIDA. LA RECTA DISCONTINUA DE LA GRÁFICA ES ESE AJUSTE.");
            right.Add(_slope);
            _forecast = Ui.Text(string.Empty, "trends__forecast");
            hints.Attach(_forecast, () => "PRONÓSTICO: INSTANTE EN QUE EL AJUSTE CRUZA EL UMBRAL DE REGLAMENTO DE LA SERIE, DENTRO DE UN HORIZONTE DE SIETE JORNADAS.");
            right.Add(_forecast);
            _description = Ui.Text(string.Empty, "front__note");
            right.Add(_description);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            if (!ReferenceEquals(_boundRows, _model.Rows) || _boundCount != _model.Rows.Count) BuildRows();
            if (_resolutions.Count != _model.Resolutions.Count) BuildResolutions();
            if (_shownRevision == _model.Revision) return;
            Repaint();
        }

        private void Changed()
        {
            _changed?.Invoke();
        }

        private void BuildRows()
        {
            _boundRows = _model.Rows;
            _boundCount = _model.Rows.Count;
            _blockHost.Clear();
            _rows.Clear();
            for (int b = 0; b < _model.Blocks.Count; b++)
            {
                TrendBlock block = _model.Blocks[b];
                _blockHost.Add(Ui.Panel(block.Label, out VisualElement body, "front__panel", "trends__block"));
                for (int r = 0; r < block.Rows.Count; r++)
                {
                    var view = new RowView(this, block.Rows[r]);
                    _rows.Add(view);
                    body.Add(view.Root);
                }
            }

            _shownRevision = -1;
        }

        private void BuildResolutions()
        {
            _resolutionHost.Clear();
            _resolutions.Clear();
            for (int i = 0; i < _model.Resolutions.Count; i++)
            {
                int index = i;
                Button b = Ui.Command(_model.Resolutions[i].Abbreviation, () =>
                {
                    _model.SelectResolution(index);
                    Changed();
                }, "map__layer");
                string hint = _model.Resolutions[i].Name + ": " + _model.Resolutions[i].Description;
                _hints.Attach(b, () => hint);
                _resolutions.Add(b);
                _resolutionHost.Add(b);
            }

            _shownRevision = -1;
        }

        private void Repaint()
        {
            _shownRevision = _model.Revision;
            TrendModel m = _model;
            Ui.SetText(_status, m.Status);
            Ui.SetText(_alarms, m.Available ? m.AlarmText : string.Empty);
            Ui.Toggle(_alarms, "trends__alarms--on", m.Alarms > 0);
            for (int i = 0; i < _rows.Count; i++) _rows[i].Refresh();
            for (int i = 0; i < _resolutions.Count; i++) Ui.Toggle(_resolutions[i], "map__layer--on", i == m.ResolutionIndex);

            TrendRow s = m.Selected;
            Ui.SetText(_title, s != null ? s.Abbr + " · " + s.Name + (s.Definition.Unit.Length > 0 ? " (" + s.Definition.Unit + ")" : string.Empty) : "SIN SERIE ELEGIDA");
            Ui.SetText(_header, m.Available ? m.HeaderText : string.Empty);
            Ui.SetText(_span, m.Available ? m.SpanText : string.Empty);
            _compare.text = m.Compare != null ? "COMPARACIÓN: " + m.Compare.Abbr + " · RETIRAR" : "SIN COMPARACIÓN";
            Ui.Toggle(_compare, "map__layer--on", m.Compare != null);
            Ui.SetText(_hover, m.HoverText.Length > 0 ? m.HoverText : "CURSOR SOBRE LA GRÁFICA PARA LEER UNA MUESTRA");
            Ui.SetText(_stats, m.StatsText);
            Ui.SetText(_slope, m.SlopeText);
            Ui.SetText(_forecast, m.ForecastText);
            Ui.Toggle(_forecast, "trends__forecast--breached", m.Forecast == TrendForecast.Breached);
            Ui.Toggle(_forecast, "trends__forecast--approaching", m.Forecast == TrendForecast.Approaching);
            Ui.SetText(_description, s != null ? s.Definition.Description : string.Empty);
            Layout();
            _canvas.MarkDirtyRepaint();
        }

        /// <summary>Rótulos de las escalas, colocados sobre el lienzo.</summary>
        private void Layout()
        {
            Rect plot = _canvas.Plot();
            TrendChart c = _model.Chart;
            Place(_valueTicks, c.ValueTicks, "trends__tick", (label, tick) =>
            {
                label.style.left = 2;
                label.style.width = plot.x - 6;
                label.style.top = plot.y + (1 - tick.At) * plot.height - 7;
            });
            Place(_timeTicks, c.TimeTicks, "trends__tick--time", (label, tick) =>
            {
                label.style.left = plot.x + tick.At * plot.width - 24;
                label.style.width = 48;
                label.style.top = plot.yMax + 3;
            });
        }

        private void Place(List<Label> pool, List<TrendTick> ticks, string cls, Action<Label, TrendTick> position)
        {
            while (pool.Count < ticks.Count)
            {
                Label label = Ui.Text(string.Empty, "trends__tick", cls);
                label.pickingMode = PickingMode.Ignore;
                label.style.position = Position.Absolute;
                pool.Add(label);
                _frame.Add(label);
            }

            for (int i = 0; i < pool.Count; i++)
            {
                bool on = i < ticks.Count;
                pool[i].style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
                if (!on) continue;
                Ui.SetText(pool[i], ticks[i].Label);
                position(pool[i], ticks[i]);
            }
        }

        private sealed class RowView
        {
            private readonly TrendRow _row;
            private readonly Label _value;
            private readonly Label _delta;
            private readonly Label _direction;
            private readonly SparkLine _spark;

            public RowView(TrendsPageView view, TrendRow row)
            {
                _row = row;
                Root = Ui.Box("trends__row");
                Root.Add(Ui.Text(row.Abbr, "trends__abbr"));
                Root.Add(Ui.Text(row.Name, "trends__name"));
                _spark = new SparkLine(row);
                Root.Add(_spark);
                _value = Ui.Text(string.Empty, "trends__value");
                Root.Add(_value);
                _delta = Ui.Text(string.Empty, "trends__delta");
                Root.Add(_delta);
                _direction = Ui.Text(string.Empty, "trends__dir");
                Root.Add(_direction);
                view._hints.Attach(Root, () => row.Name + ": " + row.Definition.Description + (row.Definition.HasThreshold
                    ? " UMBRAL DE REGLAMENTO " + (row.Definition.HasWarnBelow ? "POR DEBAJO DE " : "POR ENCIMA DE ") + TrendFormat.Value(row.Definition, row.Definition.Threshold, true) + "."
                    : string.Empty));
                Root.RegisterCallback<PointerDownEvent>(evt =>
                {
                    Ui.Pressed?.Invoke();
                    if (evt.button == 1 || evt.shiftKey) view._model.SetCompare(view._model.Compare == row ? null : row.Id);
                    else view._model.Select(row.Id);
                    view.Changed();
                });
            }

            public VisualElement Root { get; }

            public void Refresh()
            {
                Ui.SetText(_value, _row.ValueText);
                Ui.SetText(_delta, _row.DeltaText);
                Ui.SetText(_direction, double.IsNaN(_row.Latest) ? string.Empty : _row.DirectionText);
                Ui.Toggle(Root, "trends__row--selected", _row.Selected);
                Ui.Toggle(Root, "trends__row--alarm", _row.Alarm);
                Ui.Toggle(Root, "trends__row--worsening", _row.Worsening);
                _spark.MarkDirtyRepaint();
            }
        }

        /// <summary>Traza corta de una fila.</summary>
        private sealed class SparkLine : VisualElement
        {
            private static readonly Color32 Green = new Color32(0x8F, 0xB3, 0x5A, 0xFF);
            private static readonly Color32 Red = new Color32(0xD0, 0x45, 0x3A, 0xFF);
            private readonly TrendRow _row;
            private readonly Mesh2D _mesh = new Mesh2D(2048);

            public SparkLine(TrendRow row)
            {
                _row = row;
                pickingMode = PickingMode.Ignore;
                AddToClassList("trends__spark");
                generateVisualContent += Generate;
            }

            private void Generate(MeshGenerationContext context)
            {
                Rect r = contentRect;
                if (r.width <= 2 || r.height <= 2) return;
                _mesh.Clear();
                float[] p = _row.Spark;
                Color32 color = _row.Alarm ? Red : Green;
                for (int i = 1; i < p.Length; i++)
                {
                    if (float.IsNaN(p[i - 1]) || float.IsNaN(p[i])) continue;
                    var a = new Vector2(r.x + (i - 1) * r.width / (p.Length - 1), r.yMax - 1 - p[i - 1] * (r.height - 2));
                    var b = new Vector2(r.x + i * r.width / (p.Length - 1), r.yMax - 1 - p[i] * (r.height - 2));
                    _mesh.Segment(a, b, 0.6f, color);
                }

                _mesh.Flush(context);
            }
        }
    }

    /// <summary>Lienzo de la gráfica de tendencia: rejilla, umbral, serie, ajuste, comparación y cursor.</summary>
    internal sealed class TrendCanvas : VisualElement
    {
        private const float Left = 58f;
        private const float Right = 12f;
        private const float Top = 10f;
        private const float Bottom = 22f;

        private static readonly Color32 Green = new Color32(0x8F, 0xB3, 0x5A, 0xFF);
        private static readonly Color32 Amber = new Color32(0xE0, 0xA6, 0x3A, 0xFF);
        private static readonly Color32 Red = new Color32(0xD0, 0x45, 0x3A, 0xFF);
        private static readonly Color32 Pale = new Color32(0xD8, 0xDC, 0xC8, 0xFF);
        private static readonly Color32 Sky = new Color32(0x8C, 0xB4, 0xC8, 0xFF);
        private static readonly Color32 Dim = new Color32(0x2A, 0x33, 0x22, 0xFF);
        private static readonly Color32 Frame = new Color32(0x56, 0x65, 0x4A, 0xFF);

        private readonly TrendModel _model;
        private readonly Mesh2D _mesh = new Mesh2D(30000);

        public TrendCanvas(TrendModel model)
        {
            _model = model;
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0;
            style.top = 0;
            style.right = 0;
            style.bottom = 0;
            generateVisualContent += Generate;
        }

        /// <summary>Rectángulo de trazado dentro del lienzo (deja sitio a las escalas).</summary>
        public Rect Plot()
        {
            Rect r = contentRect;
            return new Rect(r.x + Left, r.y + Top, Mathf.Max(1f, r.width - Left - Right), Mathf.Max(1f, r.height - Top - Bottom));
        }

        private Vector2 At(Rect plot, float x, float y) => new Vector2(plot.x + x * plot.width, plot.yMax - y * plot.height);

        private void Generate(MeshGenerationContext context)
        {
            if (!_model.Available) return;
            Rect plot = Plot();
            if (plot.width <= 2 || plot.height <= 2) return;
            _mesh.Clear();
            TrendChart c = _model.Chart;
            for (int i = 0; i < c.ValueTicks.Count; i++)
            {
                float y = c.ValueTicks[i].At;
                _mesh.Segment(At(plot, 0, y), At(plot, 1, y), 0.5f, Dim);
            }

            for (int i = 0; i < c.TimeTicks.Count; i++)
            {
                float x = c.TimeTicks[i].At;
                _mesh.Segment(At(plot, x, 0), At(plot, x, 1), 0.5f, Dim);
            }

            _mesh.Segment(At(plot, 0, 0), At(plot, 1, 0), 0.6f, Frame);
            _mesh.Segment(At(plot, 0, 0), At(plot, 0, 1), 0.6f, Frame);

            bool below = _model.Selected != null && _model.Selected.Definition.HasWarnBelow;
            if (c.HasThreshold && !float.IsNaN(c.ThresholdY))
            {
                _mesh.Dashed(At(plot, 0, c.ThresholdY), At(plot, 1, c.ThresholdY), 0.7f, Amber);
                // Franja de alarma: lado del umbral donde la serie está fuera de reglamento.
                float y0 = below ? 0 : c.ThresholdY, y1 = below ? c.ThresholdY : 1;
                _mesh.Fill(At(plot, 0, y1), At(plot, 1, y0), new Color32(0xD0, 0x45, 0x3A, 0x18));
            }

            if (c.HasOverlay) Polyline(plot, c, true, Sky);
            Polyline(plot, c, false, Green);

            if (c.HasFit) _mesh.Dashed(At(plot, c.FitX0, c.FitY0), At(plot, c.FitX1, c.FitY1), 0.6f, Pale);

            int h = _model.Hover;
            if (h >= 0 && h < c.Count)
            {
                float x = c.X(h);
                _mesh.Segment(At(plot, x, 0), At(plot, x, 1), 0.5f, Pale);
                if (!float.IsNaN(c.Y(h))) _mesh.Dot(At(plot, x, c.Y(h)), 3f, Pale);
                if (c.HasOverlay && !float.IsNaN(c.OverlayY(h))) _mesh.Dot(At(plot, x, c.OverlayY(h)), 2.5f, Sky);
            }

            _mesh.Flush(context);
        }

        private void Polyline(Rect plot, TrendChart c, bool overlay, Color32 color)
        {
            TrendRow row = _model.Selected;
            for (int i = 1; i < c.Count; i++)
            {
                float y0 = overlay ? c.OverlayY(i - 1) : c.Y(i - 1);
                float y1 = overlay ? c.OverlayY(i) : c.Y(i);
                if (float.IsNaN(y0) || float.IsNaN(y1)) continue;
                Color32 tint = color;
                if (!overlay && row != null && c.HasThreshold)
                {
                    bool out0 = row.Definition.HasWarnBelow ? y0 < c.ThresholdY : y0 > c.ThresholdY;
                    bool out1 = row.Definition.HasWarnBelow ? y1 < c.ThresholdY : y1 > c.ThresholdY;
                    if (out0 && out1) tint = Red;
                }

                _mesh.Segment(At(plot, c.X(i - 1), y0), At(plot, c.X(i), y1), overlay ? 0.7f : 1f, tint);
            }

            // Una sola muestra: se marca como punto.
            if (c.Count == 1)
            {
                float y = overlay ? c.OverlayY(0) : c.Y(0);
                if (!float.IsNaN(y)) _mesh.Dot(At(plot, c.X(0), y), 2.5f, color);
            }
        }
    }

    /// <summary>Malla 2D de trazos y rellenos para los lienzos de la consola (0.0.74).</summary>
    internal sealed class Mesh2D
    {
        private const float Dash = 6f;
        private const float Gap = 4f;
        private readonly int _max;
        private readonly List<Vector2> _points = new List<Vector2>();
        private readonly List<Color32> _tints = new List<Color32>();
        private readonly List<ushort> _indices = new List<ushort>();

        public Mesh2D(int maxVertices)
        {
            _max = Math.Min(maxVertices, ushort.MaxValue);
        }

        public void Clear()
        {
            _points.Clear();
            _tints.Clear();
            _indices.Clear();
        }

        public void Segment(Vector2 a, Vector2 b, float half, Color32 color)
        {
            Vector2 d = b - a;
            if (d.sqrMagnitude < 1e-6f) return;
            Vector2 n = new Vector2(-d.y, d.x).normalized * half;
            Quad(a + n, a - n, b - n, b + n, color);
        }

        public void Dashed(Vector2 a, Vector2 b, float half, Color32 color)
        {
            float length = Vector2.Distance(a, b);
            if (length < 1e-3f) return;
            Vector2 dir = (b - a) / length;
            for (float s = 0; s < length; s += Dash + Gap) Segment(a + dir * s, a + dir * Mathf.Min(length, s + Dash), half, color);
        }

        /// <summary>Rectángulo entre dos esquinas opuestas.</summary>
        public void Fill(Vector2 a, Vector2 b, Color32 color)
        {
            Quad(new Vector2(a.x, a.y), new Vector2(b.x, a.y), new Vector2(b.x, b.y), new Vector2(a.x, b.y), color);
        }

        public void Dot(Vector2 c, float radius, Color32 color)
        {
            const int Segments = 10;
            for (int k = 0; k < Segments; k++)
            {
                float t0 = Mathf.PI * 2 * k / Segments, t1 = Mathf.PI * 2 * (k + 1) / Segments;
                Tri(c, c + new Vector2(Mathf.Cos(t0), Mathf.Sin(t0)) * radius, c + new Vector2(Mathf.Cos(t1), Mathf.Sin(t1)) * radius, color);
            }
        }

        public void Tri(Vector2 a, Vector2 b, Vector2 c, Color32 color)
        {
            if (_points.Count + 3 > _max) return;
            var v = (ushort)_points.Count;
            _points.Add(a);
            _points.Add(b);
            _points.Add(c);
            _tints.Add(color);
            _tints.Add(color);
            _tints.Add(color);
            _indices.Add(v);
            _indices.Add((ushort)(v + 1));
            _indices.Add((ushort)(v + 2));
        }

        public void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 color)
        {
            if (_points.Count + 4 > _max) return;
            var v = (ushort)_points.Count;
            _points.Add(a);
            _points.Add(b);
            _points.Add(c);
            _points.Add(d);
            for (int k = 0; k < 4; k++) _tints.Add(color);
            _indices.Add(v);
            _indices.Add((ushort)(v + 1));
            _indices.Add((ushort)(v + 2));
            _indices.Add(v);
            _indices.Add((ushort)(v + 2));
            _indices.Add((ushort)(v + 3));
        }

        public void Flush(MeshGenerationContext context)
        {
            if (_points.Count == 0) return;
            MeshWriteData mesh = context.Allocate(_points.Count, _indices.Count);
            for (int i = 0; i < _points.Count; i++)
            {
                mesh.SetNextVertex(new Vertex { position = new Vector3(_points[i].x, _points[i].y, Vertex.nearZ), tint = _tints[i] });
            }

            for (int i = 0; i < _indices.Count; i++) mesh.SetNextIndex(_indices[i]);
        }
    }
}
