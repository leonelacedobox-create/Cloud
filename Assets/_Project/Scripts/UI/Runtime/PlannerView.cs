using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Planificador de cadena en la pestaña INDUSTRIA: selector de producto, cantidad ×1/×5/×10,
    /// lista de materiales sangrada por escalón y ORDENAR CADENA.
    /// </summary>
    internal sealed class PlannerView
    {
        private const float IndentPx = 18f;

        private readonly PlannerModel _model;
        private readonly Action<string> _select;
        private readonly Action<int> _multiplier;
        private readonly Action _order;
        private readonly Action<int> _cancelChain;
        private readonly VisualElement _chainsHost;
        private readonly List<ChainLine> _chainLines = new List<ChainLine>();
        private readonly VisualElement _targets;
        private readonly List<Button> _targetButtons = new List<Button>();
        private readonly List<Button> _multiplierButtons = new List<Button>();
        private readonly Label _title;
        private readonly Label _summary;
        private readonly Label _status;
        private readonly VisualElement _rowsHost;
        private readonly List<RowLine> _rows = new List<RowLine>();
        private readonly Button _orderButton;
        private int _targetsRevision = -1;

        public PlannerView(PlannerModel model, Action<string> select, Action<int> multiplier, Action order, Action<int> cancelChain)
        {
            _model = model;
            _select = select;
            _multiplier = multiplier;
            _order = order;
            _cancelChain = cancelChain;
            VisualElement body;
            Root = Ui.Panel("PLANIFICADOR DE CADENA", out body, "planner");
            _targets = Ui.Box("planner__targets");
            body.Add(_targets);

            VisualElement controls = Ui.Box("actions", "planner__controls");
            foreach (int m in PlannerModel.Multipliers)
            {
                int value = m;
                Button b = Ui.Command("×" + m, () => _multiplier(value));
                if (_multiplierButtons.Count == 0) b.style.marginLeft = 0;
                _multiplierButtons.Add(b);
                controls.Add(b);
            }

            _title = Ui.Text(string.Empty, "planner__title");
            controls.Add(_title);
            _orderButton = Ui.Command("ORDENAR CADENA", () => _order(), "planner__order");
            controls.Add(_orderButton);
            body.Add(controls);

            _summary = Ui.Text(string.Empty, "planner__summary");
            _status = Ui.Text(string.Empty, "planner__status");
            body.Add(_summary);
            body.Add(_status);
            _rowsHost = Ui.Box("planner__rows");
            body.Add(_rowsHost);
            _chainsHost = Ui.Box("planner__chains");
            body.Add(_chainsHost);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            if (_targetsRevision != _model.TargetsRevision) RebuildTargets();
            for (int i = 0; i < _targetButtons.Count && i < _model.Targets.Count; i++)
            {
                Ui.Toggle(_targetButtons[i], "planner__target--selected", _model.Targets[i].ItemKey == _model.SelectedKey);
            }

            for (int i = 0; i < _multiplierButtons.Count; i++)
            {
                Ui.Toggle(_multiplierButtons[i], "planner__target--selected", PlannerModel.Multipliers[i] == _model.Multiplier);
            }

            Ui.SetText(_title, _model.TitleText);
            Ui.SetText(_summary, _model.SummaryText);
            Ui.SetText(_status, _model.StatusText);
            Ui.Toggle(_status, "planner__status--bad", !_model.Feasible);
            _orderButton.SetEnabled(_model.CanOrder);

            IReadOnlyList<ChainRow> chains = _model.Chains;
            while (_chainLines.Count < chains.Count)
            {
                int index = _chainLines.Count;
                var line = new ChainLine(() =>
                {
                    if (index < _model.Chains.Count) _cancelChain(_model.Chains[index].Serial);
                });
                _chainLines.Add(line);
                _chainsHost.Add(line.Root);
            }

            for (int i = 0; i < _chainLines.Count; i++)
            {
                bool visible = i < chains.Count;
                _chainLines[i].Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible) _chainLines[i].Bind(chains[i]);
            }

            IReadOnlyList<PlanRow> rows = _model.Rows;
            while (_rows.Count < rows.Count)
            {
                var line = new RowLine();
                _rows.Add(line);
                _rowsHost.Add(line.Root);
            }

            for (int i = 0; i < _rows.Count; i++)
            {
                bool visible = i < rows.Count;
                _rows[i].Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible) _rows[i].Bind(rows[i]);
            }
        }

        private void RebuildTargets()
        {
            _targetsRevision = _model.TargetsRevision;
            _targets.Clear();
            _targetButtons.Clear();
            for (int i = 0; i < _model.Targets.Count; i++)
            {
                string key = _model.Targets[i].ItemKey;
                Button b = Ui.Command(_model.Targets[i].Name, () => _select(key), "planner__target");
                _targetButtons.Add(b);
                _targets.Add(b);
            }
        }

        private sealed class ChainLine
        {
            private readonly Label _text;
            private readonly VisualElement _fill;

            public ChainLine(Action cancel)
            {
                Root = Ui.Box("chain");
                VisualElement main = Ui.Box("chain__main");
                _text = Ui.Text(string.Empty, "chain__text");
                main.Add(_text);
                VisualElement bar = Ui.Box("stored__bar");
                _fill = Ui.Box("stored__barfill");
                bar.Add(_fill);
                main.Add(bar);
                Root.Add(main);
                Root.Add(Ui.Command("ANULAR ESPERA", cancel));
            }

            public VisualElement Root { get; }

            public void Bind(ChainRow row)
            {
                Ui.SetText(_text, row.Text);
                Ui.SetWidthPercent(_fill, row.Progress);
            }
        }

        private sealed class RowLine
        {
            private readonly Label _name;
            private readonly Label _need;
            private readonly Label _action;

            public RowLine()
            {
                Root = Ui.Box("plan-row");
                _name = Ui.Text(string.Empty, "plan-row__name");
                _need = Ui.Text(string.Empty, "plan-row__need");
                _action = Ui.Text(string.Empty, "plan-row__action");
                Root.Add(_name);
                Root.Add(_need);
                Root.Add(_action);
            }

            public VisualElement Root { get; }

            public void Bind(PlanRow row)
            {
                Root.style.paddingLeft = 6 + row.Depth * IndentPx;
                Ui.SetText(_name, (row.Depth > 0 ? "└ " : string.Empty) + row.Name);
                Ui.SetText(_need, row.NeedText);
                Ui.SetText(_action, row.ActionText);
                Ui.Toggle(Root, "plan-row--produce", row.State == PlanRowState.Produce);
                Ui.Toggle(Root, "plan-row--missing", row.State == PlanRowState.Missing);
            }
        }
    }
}
