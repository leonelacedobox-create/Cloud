using System;
using System.Collections.Generic;
using Retaguardia.Logistics.Works;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes del panel OBRAS DE VÍAS (las conecta el anfitrión).</summary>
    internal sealed class RoadWorksActions
    {
        public Action<RoadWorkRow> Order;

        public Action<RoadWorkRow> Cancel;

        public Action<RoadWorkRow> Prioritize;
    }

    /// <summary>
    /// Panel OBRAS DE VÍAS de la pestaña LOGÍSTICA (0.0.37): estado de la cola, reparto de las
    /// secciones de zapadores entre despeje y obra, puntos únicos de fallo de la red y el catálogo
    /// de obras (apertura de vías secundarias, afirmado y puestos de control) con ruta, efecto,
    /// coste, plazo, impacto sobre los tiempos y la redundancia, barra de avance y ORDENAR,
    /// ▲ PRIORIDAD y CANCELAR.
    /// </summary>
    internal sealed class RoadWorksView
    {
        private readonly RoadWorksModel _model;
        private readonly HintLine _hints;
        private readonly RoadWorksActions _actions;
        private readonly Label _status;
        private readonly Label _engineers;
        private readonly Label _redundancy;
        private readonly VisualElement _weakHost;
        private readonly VisualElement _rowHost;
        private readonly Label _summary;
        private readonly List<Label> _weak = new List<Label>();
        private readonly List<WorkBlock> _rows = new List<WorkBlock>();
        private int _structure = -1;

        public RoadWorksView(RoadWorksModel model, HintLine hints, RoadWorksActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions ?? new RoadWorksActions();
            VisualElement body;
            Root = Ui.Panel("OBRAS DE VÍAS", out body, "works");
            _status = Ui.Text(string.Empty, "works__status");
            hints.Attach(_status, () => "LAS OBRAS SE ORDENAN CON SU MATERIAL Y ESPERAN EN COLA UNA SECCIÓN DE ZAPADORES LIBRE. CADA SECCIÓN TRABAJA EN UNA OBRA A LA VEZ.");
            body.Add(_status);
            _engineers = Ui.Text(string.Empty, "works__line");
            hints.Attach(_engineers, () => "EL DESPEJE DE BLOQUEOS TIENE PRECEDENCIA: UN CORTE DE RUTA RETIRA LA SECCIÓN DE LA OBRA HASTA DESPEJARLO. DE NOCHE SE TRABAJA A "
                + "MEDIO RITMO. SECCIÓN DE ZAPADORES ADICIONAL Y MAQUINARIA DE OBRA PESADA (OBRAS) AÑADEN SECCIONES Y RITMO.");
            body.Add(_engineers);
            body.Add(Ui.Text("REDUNDANCIA DE LA RED", "works__heading"));
            _redundancy = Ui.Text(string.Empty, "works__line");
            hints.Attach(_redundancy, () => "PUNTO ÚNICO DE FALLO: TRAMO CUYO CORTE DEJA SIN RUTA TERRESTRE A UN PUESTO HOY CONECTADO. ABRIR VÍAS SECUNDARIAS LOS ELIMINA.");
            body.Add(_redundancy);
            _weakHost = Ui.Box("works__weak");
            body.Add(_weakHost);
            body.Add(Ui.Text("CATÁLOGO DE OBRAS", "works__heading"));
            _rowHost = Ui.Box("works__rows");
            body.Add(_rowHost);
            _summary = Ui.Text(string.Empty, "works__summary");
            body.Add(_summary);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Visible) return;
            Ui.SetText(_status, _model.StatusText);
            Ui.SetText(_engineers, _model.EngineersText);
            Ui.SetText(_redundancy, _model.RedundancyText);
            Ui.SetText(_summary, _model.SummaryText);
            Ui.Toggle(Root, "works--alert", _model.Alert);
            while (_weak.Count < _model.WeakLines.Count)
            {
                Label line = Ui.Text(string.Empty, "works__weak-line");
                _weak.Add(line);
                _weakHost.Add(line);
            }

            for (int i = 0; i < _weak.Count; i++)
            {
                bool shown = i < _model.WeakLines.Count;
                _weak[i].style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                if (shown) Ui.SetText(_weak[i], _model.WeakLines[i]);
            }

            if (_structure != _model.StructureRevision) Rebuild();
            for (int i = 0; i < _rows.Count && i < _model.Rows.Count; i++) _rows[i].Bind(_model.Rows[i]);
        }

        private void Rebuild()
        {
            _structure = _model.StructureRevision;
            _rowHost.Clear();
            _rows.Clear();
            for (int i = 0; i < _model.Rows.Count; i++)
            {
                int index = i;
                var block = new WorkBlock(() => index < _model.Rows.Count ? _model.Rows[index] : null, _actions, _hints);
                _rows.Add(block);
                _rowHost.Add(block.Root);
            }
        }

        private sealed class WorkBlock
        {
            private readonly Label _title;
            private readonly Label _state;
            private readonly Label _route;
            private readonly Label _effect;
            private readonly Label _impact;
            private readonly Label _cost;
            private readonly VisualElement _bar;
            private readonly VisualElement _fill;
            private readonly Button _order;
            private readonly Button _promote;
            private readonly Button _cancel;

            public WorkBlock(Func<RoadWorkRow> current, RoadWorksActions actions, HintLine hints)
            {
                Root = Ui.Box("works__row");
                hints.Attach(Root, () =>
                {
                    RoadWorkRow row = current();
                    return row != null ? row.Hint : string.Empty;
                });
                VisualElement head = Ui.Box("works__head");
                _title = Ui.Text(string.Empty, "works__name");
                head.Add(_title);
                _order = Ui.Command("ORDENAR", () =>
                {
                    RoadWorkRow row = current();
                    if (row != null && row.CanOrder) actions.Order?.Invoke(row);
                }, "works__button");
                _promote = Ui.Command("▲ PRIORIDAD", () =>
                {
                    RoadWorkRow row = current();
                    if (row != null && row.CanPrioritize) actions.Prioritize?.Invoke(row);
                }, "works__button");
                _cancel = Ui.Command("CANCELAR", () =>
                {
                    RoadWorkRow row = current();
                    if (row != null && row.CanCancel) actions.Cancel?.Invoke(row);
                }, "works__button");
                head.Add(_order);
                head.Add(_promote);
                head.Add(_cancel);
                Root.Add(head);
                hints.Attach(_order, () =>
                {
                    RoadWorkRow row = current();
                    if (row == null) return string.Empty;
                    return row.CanOrder ? "ORDENAR: SE ENTREGA " + row.CostText + " Y LA OBRA PASA AL FINAL DE LA COLA." : row.OrderBlock + ".";
                });
                hints.Attach(_promote, () => "PASA LA OBRA AL PRIMER PUESTO DE LA COLA: TOMA LA PRÓXIMA SECCIÓN DE ZAPADORES LIBRE.");
                hints.Attach(_cancel, () => "SIN EMPEZAR SE DEVUELVE TODO EL MATERIAL; EMPEZADA, SOLO LA MITAD. EL TRABAJO HECHO SE PIERDE.");
                _state = Ui.Text(string.Empty, "works__state");
                _route = Ui.Text(string.Empty, "works__spec");
                _effect = Ui.Text(string.Empty, "works__spec");
                Root.Add(_state);
                Root.Add(_route);
                Root.Add(_effect);
                _bar = Ui.Box("works__bar");
                _fill = Ui.Box("works__fill");
                _bar.Add(_fill);
                Root.Add(_bar);
                _impact = Ui.Text(string.Empty, "works__impact");
                _cost = Ui.Text(string.Empty, "works__record");
                Root.Add(_impact);
                Root.Add(_cost);
            }

            public VisualElement Root { get; }

            public void Bind(RoadWorkRow row)
            {
                Ui.SetText(_title, row.Title);
                Ui.SetText(_state, row.StateText);
                Ui.SetText(_route, row.RouteText);
                Ui.SetText(_effect, row.EffectText);
                Ui.SetText(_impact, row.ImpactText);
                Ui.SetText(_cost, row.Status == RoadWorkStatus.Done ? string.Empty : row.CostText + " · " + row.DurationText);
                Ui.SetWidthPercent(_fill, row.Progress);
                bool planned = row.Status == RoadWorkStatus.Planned;
                _bar.style.display = planned ? DisplayStyle.None : DisplayStyle.Flex;
                _order.style.display = planned ? DisplayStyle.Flex : DisplayStyle.None;
                _order.SetEnabled(row.CanOrder);
                _promote.style.display = row.CanCancel ? DisplayStyle.Flex : DisplayStyle.None;
                _promote.SetEnabled(row.CanPrioritize);
                _cancel.style.display = row.CanCancel ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.Toggle(Root, "works__row--done", row.Status == RoadWorkStatus.Done);
                Ui.Toggle(Root, "works__row--working", row.Working);
                Ui.Toggle(Root, "works__row--held", row.Held);
                Ui.Toggle(Root, "works__row--short", row.Short);
                Ui.Toggle(Root, "works__row--ready", row.CanOrder);
            }
        }
    }
}
