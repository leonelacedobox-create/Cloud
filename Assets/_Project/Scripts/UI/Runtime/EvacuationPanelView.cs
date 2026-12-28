using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Panel "EVACUACIÓN DEL SECTOR" de la pestaña FRENTE (0.0.54): estado y riesgo de caída del sector
    /// seleccionado, los planes de evacuación con su previsión, lo que exigen y ORDENAR; con una
    /// evacuación en curso, la barra de la saca del depósito, los escalones en marcha, el siguiente en
    /// salir, las bajas y SUSPENDER; registro y totales. Solo lee <see cref="EvacuationPanel"/> y entrega
    /// las órdenes a <see cref="FrontActions"/>.
    /// </summary>
    internal sealed class EvacuationPanelView
    {
        private readonly PerimeterModel _model;
        private readonly HintLine _hints;
        private readonly FrontActions _actions;
        private readonly Label _status;
        private readonly VisualElement _planning;
        private readonly VisualElement _planHost;
        private readonly List<PlanBlock> _plans = new List<PlanBlock>();
        private readonly VisualElement _operation;
        private readonly Label _opTitle;
        private readonly Label _depot;
        private readonly VisualElement _depotBar;
        private readonly VisualElement _depotFill;
        private readonly Label _squads;
        private readonly Label _next;
        private readonly Label _losses;
        private readonly Button _suspend;
        private readonly Label _noHistory;
        private readonly VisualElement _historyHost;
        private readonly List<Label> _history = new List<Label>();
        private readonly Label _totals;

        public EvacuationPanelView(PerimeterModel model, HintLine hints, FrontActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions;
            VisualElement body;
            Root = Ui.Panel("EVACUACIÓN DEL SECTOR", out body, "front__panel", "front__panel--evacuation");
            _status = Ui.Text(string.Empty, "front__title");
            hints.Attach(_status, () => "ANTES DE QUE UN SECTOR SE PIERDA SE PUEDE SACAR SU DEPÓSITO A BASE CENTRAL, REPLEGAR SUS ARMAS PESADAS O EVACUARLO ENTERO Y CEDERLO."
                + " CON LA GUARNICIÓN EN ÁMBAR O ROJO CADA ESCALÓN QUE SALE SUFRE BAJAS; UN SECTOR CEDIDO CONSERVA SUS POSICIONES PARA LA RECAPTURA Y NO DEJA ARMAS ATRÁS.");
            body.Add(_status);

            _planning = Ui.Box("front__rows");
            _planning.Add(Ui.Text("PLANES DE EVACUACIÓN", "front__heading"));
            _planHost = Ui.Box("front__rows");
            _planning.Add(_planHost);
            body.Add(_planning);

            _operation = Ui.Box("front__rows");
            _opTitle = Ui.Text(string.Empty, "front__heading");
            _operation.Add(_opTitle);
            _depot = Ui.Text(string.Empty, "front__line");
            _operation.Add(_depot);
            _depotBar = Ui.Box("front__bar");
            _depotFill = Ui.Box("front__fill", "front__fill--evacuation");
            _depotBar.Add(_depotFill);
            _operation.Add(_depotBar);
            _squads = Ui.Text(string.Empty, "front__line");
            _operation.Add(_squads);
            _next = Ui.Text(string.Empty, "front__note");
            _operation.Add(_next);
            _losses = Ui.Text(string.Empty, "front__note");
            _operation.Add(_losses);
            _suspend = Ui.Command("SUSPENDER LA EVACUACIÓN", () =>
            {
                if (_model.Evacuation.CanSuspend) _actions.SuspendEvacuation?.Invoke();
            }, "front__button", "front__button--warning");
            hints.Attach(_suspend, () => _model.Evacuation.CanSuspend
                ? "NO SALEN MÁS ESCALONES NI MÁS CARGA DEL DEPÓSITO. LO QUE YA VA EN MARCHA LLEGA A BASE CENTRAL; EL COMBUSTIBLE DEL PLAN NO SE RECUPERA."
                : _model.Evacuation.SuspendBlock);
            _operation.Add(_suspend);
            body.Add(_operation);

            body.Add(Ui.Text("REGISTRO DE EVACUACIONES", "front__heading"));
            _noHistory = Ui.Text("SIN EVACUACIONES DESDE EL ENLACE", "front__note");
            body.Add(_noHistory);
            _historyHost = Ui.Box("front__contacts");
            body.Add(_historyHost);
            _totals = Ui.Text(string.Empty, "front__note");
            body.Add(_totals);
        }

        public VisualElement Root { get; }

        public void Rebuild()
        {
            EvacuationPanel p = _model.Evacuation;
            _planHost.Clear();
            _plans.Clear();
            for (int i = 0; i < p.Plans.Count; i++)
            {
                int index = i;
                var block = new PlanBlock(() => index < _model.Evacuation.Plans.Count ? _model.Evacuation.Plans[index] : null, _actions, _hints);
                _plans.Add(block);
                _planHost.Add(block.Root);
            }

            _historyHost.Clear();
            _history.Clear();
            for (int i = 0; i < p.History.Count; i++)
            {
                Label line = Ui.Text(string.Empty, "front__contact");
                _history.Add(line);
                _historyHost.Add(line);
            }
        }

        public void Bind()
        {
            EvacuationPanel p = _model.Evacuation;
            Root.style.display = p.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!p.Visible) return;
            Ui.Toggle(Root, "front__panel--alert", p.Alert);
            Ui.SetText(_status, p.Callsign + " · " + p.StatusText);
            Ui.Toggle(_status, "front__sts--green", p.Mode != EvacuationMode.Closed && p.Status == SectorStatus.Green);
            Ui.Toggle(_status, "front__sts--amber", p.Mode != EvacuationMode.Closed && p.Status == SectorStatus.Amber);
            Ui.Toggle(_status, "front__sts--red", p.Mode == EvacuationMode.Closed || p.Status >= SectorStatus.Red);

            _planning.style.display = p.Mode == EvacuationMode.Planning ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _plans.Count && i < p.Plans.Count; i++) _plans[i].Bind(p.Plans[i]);

            _operation.style.display = p.Mode == EvacuationMode.Operation ? DisplayStyle.Flex : DisplayStyle.None;
            if (p.Mode == EvacuationMode.Operation)
            {
                Ui.SetText(_opTitle, p.OperationText);
                Show(_depot, p.DepotText);
                _depotBar.style.display = p.DepotText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.SetWidthPercent(_depotFill, p.DepotProgress);
                Show(_squads, p.SquadText);
                Show(_next, p.NextText);
                Show(_losses, p.LossText);
                Ui.Toggle(_losses, "front__sts--red", p.LossText.StartsWith("BAJAS", System.StringComparison.Ordinal));
                _suspend.SetEnabled(p.CanSuspend);
            }

            _noHistory.style.display = p.History.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _history.Count && i < p.History.Count; i++) Ui.SetText(_history[i], p.History[i]);
            Ui.SetText(_totals, p.TotalsText);
        }

        private static void Show(Label label, string text)
        {
            Ui.SetText(label, text);
            label.style.display = text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private sealed class PlanBlock
        {
            private readonly System.Func<EvacuationPlanRow> _current;
            private readonly Label _text;
            private readonly Label _requirement;
            private readonly Button _button;

            public PlanBlock(System.Func<EvacuationPlanRow> current, FrontActions actions, HintLine hints)
            {
                _current = current;
                Root = Ui.Box("front__evac-plan");
                _text = Ui.Text(string.Empty, "front__line");
                Root.Add(_text);
                _requirement = Ui.Text(string.Empty, "front__note");
                Root.Add(_requirement);
                _button = Ui.Command(string.Empty, () =>
                {
                    EvacuationPlanRow row = _current();
                    if (row != null && row.CanOrder) actions.OrderEvacuation?.Invoke(row);
                }, "front__button");
                hints.Attach(_button, () =>
                {
                    EvacuationPlanRow row = _current();
                    if (row == null) return string.Empty;
                    return row.Name + ": " + row.Description + (row.Block.Length > 0 ? " · " + row.Block : string.Empty);
                });
                Root.Add(_button);
            }

            public VisualElement Root { get; }

            public void Bind(EvacuationPlanRow row)
            {
                Ui.SetText(_text, row.Name + " · " + row.Text);
                Ui.SetText(_requirement, row.Requirement + (row.Block.Length > 0 ? " · " + row.Block : string.Empty));
                string label = "ORDENAR " + row.Name;
                if (_button.text != label) _button.text = label;
                _button.SetEnabled(row.CanOrder);
                Ui.Toggle(_button, "front__button--danger", row.Cede);
                Ui.Toggle(Root, "front__evac-plan--cede", row.Cede);
                Ui.Toggle(Root, "front__evac-plan--blocked", !row.CanOrder);
            }
        }
    }
}
