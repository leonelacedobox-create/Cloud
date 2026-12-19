using System;
using System.Collections.Generic;
using Retaguardia.Industry.Diagnostics;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// DIAGNÓSTICO DE PRODUCCIÓN en la pestaña INDUSTRIA (0.0.24): utilización de la última hora,
    /// cuello de botella principal con causa raíz y orden directa, clasificación de recursos que
    /// frenan líneas con su balance, y por línea una barra de capacidad (trabajo y frenos por
    /// color) con el recurso que la frena resaltado, su causa raíz y la recomendación.
    /// </summary>
    internal sealed class DiagnosticsView
    {
        private readonly DiagnosticsModel _model;
        private readonly Action<string> _apply;
        private readonly HintLine _hints;
        private readonly Label _summary;
        private readonly VisualElement _primary;
        private readonly Label _primaryText;
        private readonly Button _primaryApply;
        private readonly Label _alerts;
        private readonly Label _resourcesTitle;
        private readonly VisualElement _resourcesHost;
        private readonly VisualElement _linesHost;
        private readonly List<ResourceRowView> _resources = new List<ResourceRowView>();
        private readonly List<LineRowView> _lines = new List<LineRowView>();

        public DiagnosticsView(DiagnosticsModel model, HintLine hints, Action<string> apply)
        {
            _model = model;
            _apply = apply;
            _hints = hints;
            VisualElement body;
            Root = Ui.Panel("DIAGNÓSTICO DE PRODUCCIÓN", out body, "diag");
            _summary = Ui.Text(string.Empty, "diag__summary");
            body.Add(_summary);
            hints.Attach(_summary, () => "UTILIZACIÓN: CAPACIDAD INSTALADA CONVERTIDA EN PRODUCCIÓN EN LA ÚLTIMA HORA DE CAMPAÑA. EL RESTO SE REPARTE ENTRE LOS FRENOS DE CADA LÍNEA.");
            _primary = Ui.Box("actions", "diag__primary");
            _primaryText = Ui.Text(string.Empty, "diag__primary-text");
            _primary.Add(_primaryText);
            _primaryApply = Ui.Command("EJECUTAR", () =>
            {
                if (_model.PrimaryLineKey != null) _apply(_model.PrimaryLineKey);
            }, "diag__apply");
            _primary.Add(_primaryApply);
            hints.Attach(_primaryApply, () => "ORDEN DERIVADA DEL DIAGNÓSTICO: SE EJECUTA LA RECOMENDACIÓN CON SUS COSTES Y REGLAS HABITUALES.");
            body.Add(_primary);
            _alerts = Ui.Text(string.Empty, "diag__alerts");
            body.Add(_alerts);
            _resourcesTitle = Ui.Text("RECURSOS QUE FRENAN LA PRODUCCIÓN", "diag__section");
            body.Add(_resourcesTitle);
            hints.Attach(_resourcesTitle, () => "CADA LÍNEA CUENTA EN EL RECURSO DE SU FRENO DOMINANTE. LÍNEAS EQUIVALENTES: SUMA DE LA CAPACIDAD PERDIDA POR ESE RECURSO.");
            _resourcesHost = Ui.Box("diag__resources");
            body.Add(_resourcesHost);
            body.Add(Ui.Text("LÍNEAS: CAPACIDAD DE LA ÚLTIMA HORA", "diag__section"));
            _linesHost = Ui.Box("diag__lines");
            body.Add(_linesHost);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Visible) return;
            Ui.SetText(_summary, _model.SummaryText);
            Ui.SetText(_primaryText, _model.PrimaryText);
            Ui.Toggle(_primary, "diag__primary--alert", _model.PrimaryAlert);
            _primaryApply.style.display = _model.PrimaryCanApply ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_alerts, _model.AlertText);
            Ui.Toggle(Root, "diag--alert", _model.PrimaryAlert);

            IReadOnlyList<ResourceRow> resources = _model.Resources;
            _resourcesTitle.style.display = resources.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            while (_resources.Count < resources.Count)
            {
                var view = new ResourceRowView(_apply, _hints);
                _resources.Add(view);
                _resourcesHost.Add(view.Root);
            }

            for (int i = 0; i < _resources.Count; i++)
            {
                bool visible = i < resources.Count;
                _resources[i].Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible) _resources[i].Bind(resources[i]);
            }

            IReadOnlyList<LineDiagnosisRow> rows = _model.Rows;
            while (_lines.Count < rows.Count)
            {
                var view = new LineRowView(_apply, _hints);
                _lines.Add(view);
                _linesHost.Add(view.Root);
            }

            for (int i = 0; i < _lines.Count; i++)
            {
                bool visible = i < rows.Count;
                _lines[i].Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible) _lines[i].Bind(rows[i]);
            }
        }

        private static readonly string[] ResourceSeverity = { "diag__resource--info", "diag__resource--warning", "diag__resource--critical" };
        private static readonly string[] BrakeSeverity = { "diag__brake--info", "diag__brake--warning", "diag__brake--critical" };
        private static readonly string[] LineSeverity = { "diag__line--info", "diag__line--warning", "diag__line--critical" };

        /// <summary>Clases de gravedad precompuestas: sin basura por refresco.</summary>
        private static void Severity(VisualElement e, string[] classes, DiagnosisSeverity severity)
        {
            Ui.Toggle(e, classes[0], severity == DiagnosisSeverity.Info);
            Ui.Toggle(e, classes[1], severity == DiagnosisSeverity.Warning);
            Ui.Toggle(e, classes[2], severity == DiagnosisSeverity.Critical);
        }

        private sealed class ResourceRowView
        {
            private readonly Label _name;
            private readonly Label _lost;
            private readonly Label _lines;
            private readonly Label _balance;
            private readonly Label _root;
            private readonly Label _remedy;
            private readonly Button _execute;
            private ResourceRow _row;

            public ResourceRowView(Action<string> apply, HintLine hints)
            {
                Root = Ui.Box("diag__resource");
                VisualElement head = Ui.Box("diag__resource-head");
                _name = Ui.Text(string.Empty, "diag__resource-name");
                head.Add(_name);
                _lost = Ui.Text(string.Empty, "diag__resource-lost");
                head.Add(_lost);
                Root.Add(head);
                _lines = Ui.Text(string.Empty, "diag__resource-lines");
                Root.Add(_lines);
                _balance = Ui.Text(string.Empty, "diag__resource-balance");
                Root.Add(_balance);
                hints.Attach(_balance, () => "FABRICACIÓN Y CONSUMO: CAPACIDAD NOMINAL POR HORA DE LAS LÍNEAS EN SERVICIO. FALTAN: MATERIAL QUE HABRÍAN CONSUMIDO LAS LÍNEAS FRENADAS.");
                _root = Ui.Text(string.Empty, "diag__root");
                Root.Add(_root);
                VisualElement foot = Ui.Box("actions", "diag__foot");
                _remedy = Ui.Text(string.Empty, "diag__remedy");
                foot.Add(_remedy);
                _execute = Ui.Command("EJECUTAR", () =>
                {
                    if (_row != null && _row.LineKey != null) apply(_row.LineKey);
                }, "diag__apply");
                foot.Add(_execute);
                hints.Attach(_execute, () => _row == null ? string.Empty : "EJECUTA: " + _row.RemedyText);
                Root.Add(foot);
            }

            public VisualElement Root { get; }

            public void Bind(ResourceRow row)
            {
                _row = row;
                Ui.SetText(_name, row.Name);
                Ui.SetText(_lost, row.LostText);
                Ui.SetText(_lines, row.LinesText);
                Ui.SetText(_balance, row.BalanceText);
                _balance.style.display = string.IsNullOrEmpty(row.BalanceText) ? DisplayStyle.None : DisplayStyle.Flex;
                Ui.SetText(_root, row.RootText);
                Ui.SetText(_remedy, row.RemedyText);
                _execute.style.display = row.CanApply ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.Toggle(Root, "diag__resource--primary", row.Primary);
                Severity(Root, ResourceSeverity, row.Severity);
            }
        }

        private sealed class LineRowView
        {
            private readonly Label _callsign;
            private readonly Label _recipe;
            private readonly Label _utilization;
            private readonly VisualElement[] _segments = new VisualElement[LineDiagnosisRow.Segments];
            private readonly string[] _kinds = new string[LineDiagnosisRow.Segments];
            private readonly Label _brake;
            private readonly Label _constraint;
            private readonly Label _root;
            private readonly Label _remedy;
            private readonly Button _execute;
            private readonly VisualElement _foot;
            private LineDiagnosisRow _row;

            public LineRowView(Action<string> apply, HintLine hints)
            {
                Root = Ui.Box("diag__line");
                VisualElement head = Ui.Box("diag__line-head");
                _callsign = Ui.Text(string.Empty, "diag__line-callsign");
                head.Add(_callsign);
                _recipe = Ui.Text(string.Empty, "diag__line-recipe");
                head.Add(_recipe);
                _utilization = Ui.Text(string.Empty, "diag__line-util");
                head.Add(_utilization);
                _constraint = Ui.Text(string.Empty, "diag__constraint");
                head.Add(_constraint);
                Root.Add(head);
                VisualElement bar = Ui.Box("diag__bar");
                for (int i = 0; i < _segments.Length; i++)
                {
                    int index = i;
                    VisualElement seg = Ui.Box("diag__seg");
                    _segments[i] = seg;
                    bar.Add(seg);
                    hints.Attach(seg, () => _row == null ? string.Empty : _row.SegmentList[index].Label);
                }

                Root.Add(bar);
                hints.Attach(bar, () => "BARRA DE CAPACIDAD: VERDE TRABAJO · ÁMBAR MATERIAL · AZUL HUECO · ROJO ENERGÍA · GRIS MANTENIMIENTO Y AVERÍAS · PIZARRA TOPE U ORDEN.");
                _brake = Ui.Text(string.Empty, "diag__brake");
                Root.Add(_brake);
                _root = Ui.Text(string.Empty, "diag__root");
                Root.Add(_root);
                _foot = Ui.Box("actions", "diag__foot");
                _remedy = Ui.Text(string.Empty, "diag__remedy");
                _foot.Add(_remedy);
                _execute = Ui.Command("EJECUTAR", () =>
                {
                    if (_row != null) apply(_row.Key);
                }, "diag__apply");
                _foot.Add(_execute);
                hints.Attach(_execute, () => _row == null ? string.Empty : "EJECUTA: " + _row.RemedyText);
                Root.Add(_foot);
            }

            public VisualElement Root { get; }

            public void Bind(LineDiagnosisRow row)
            {
                _row = row;
                Ui.SetText(_callsign, row.Callsign);
                Ui.SetText(_recipe, row.RecipeText);
                Ui.SetText(_utilization, row.UtilizationText);
                Ui.SetText(_constraint, row.ConstraintText);
                _constraint.style.display = row.Constraint ? DisplayStyle.Flex : DisplayStyle.None;
                IReadOnlyList<BrakeSegment> segments = row.SegmentList;
                for (int i = 0; i < _segments.Length; i++)
                {
                    BrakeSegment s = segments[i];
                    VisualElement e = _segments[i];
                    e.style.display = s.Share > 0.005 ? DisplayStyle.Flex : DisplayStyle.None;
                    Ui.SetWidthPercent(e, s.Share);
                    if (_kinds[i] != s.Kind)
                    {
                        if (_kinds[i] != null) e.RemoveFromClassList("diag__seg--" + _kinds[i]);
                        _kinds[i] = s.Kind;
                        e.AddToClassList("diag__seg--" + s.Kind);
                    }
                }

                Ui.SetText(_brake, row.BrakeText);
                Severity(_brake, BrakeSeverity, row.Severity);
                Ui.SetText(_root, row.RootText);
                _root.style.display = string.IsNullOrEmpty(row.RootText) ? DisplayStyle.None : DisplayStyle.Flex;
                Ui.SetText(_remedy, row.RemedyText);
                _foot.style.display = string.IsNullOrEmpty(row.RemedyText) ? DisplayStyle.None : DisplayStyle.Flex;
                _execute.style.display = row.CanApply ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.Toggle(Root, "diag__line--constraint", row.Constraint);
                Severity(Root, LineSeverity, row.Severity);
            }
        }
    }
}
