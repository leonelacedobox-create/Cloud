using System;
using System.Collections.Generic;
using Retaguardia.Industry.Diagnostics;
using Retaguardia.Industry.Lines;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Acciones del mando sobre las líneas automáticas.</summary>
    internal sealed class LineActions
    {
        public Action<string> Build;

        /// <summary>Encarga la línea a la dirección de producción (0.0.25).</summary>
        public Action<string> Commission;
        public Action<string> Expand;

        /// <summary>FICHA TÉCNICA de la línea (0.0.85).</summary>
        public Action<string> Inspect;
        public Action<string, string> Retool;
        public Action<string> Toggle;
        public Action<string, int> StepTarget;
        public Action<string> ClearTarget;
        public Action<string, PowerPriority> SetPriority;
        public Action<string> Maintain;
        public Action<string> CyclePolicy;
        public Action<string, string, QueueMode, double> Enqueue;
        public Action<string, int> Dequeue;
        public Action<string, int, int> MoveQueue;
        public Action<string, int, int> StepQueue;
        public Action<string> ClearQueue;
    }

    /// <summary>
    /// LÍNEAS AUTOMÁTICAS en la pestaña INDUSTRIA: obras disponibles y una tarjeta por línea con
    /// barra de ciclo, utillaje, máquinas, tope y parada/marcha.
    /// </summary>
    internal sealed class LinesView
    {
        private const long FlashMs = 350;

        private readonly LinesModel _model;
        private readonly HintLine _hints;
        private readonly LineActions _actions;
        private readonly Label _summary;
        private readonly VisualElement _buildHost;
        private readonly List<BuildButton> _buildButtons = new List<BuildButton>();
        private readonly VisualElement _grid;
        private readonly List<LineView> _cards = new List<LineView>();

        public LinesView(LinesModel model, HintLine hints, LineActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions;
            VisualElement body;
            Root = Ui.Panel("LÍNEAS AUTOMÁTICAS", out body, "lines");
            _summary = Ui.Text(string.Empty, "lines__summary");
            body.Add(_summary);
            _buildHost = Ui.Box("lines__build");
            body.Add(_buildHost);
            _grid = Ui.Box("station-grid", "lines__grid");
            body.Add(_grid);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Visible) return;
            Ui.SetText(_summary, _model.SummaryText);

            IReadOnlyList<LineBuildOption> options = _model.BuildOptions;
            while (_buildButtons.Count < options.Count)
            {
                int index = _buildButtons.Count;
                var bb = new BuildButton(() => index < _model.BuildOptions.Count ? _model.BuildOptions[index] : null, _actions.Build, _actions.Commission);
                _buildButtons.Add(bb);
                _buildHost.Add(bb.Root);
                _hints.Attach(bb.Root, () => index < _model.BuildOptions.Count ? _model.BuildOptions[index].Name + ": " + _model.BuildOptions[index].Description : string.Empty);
            }

            for (int i = 0; i < _buildButtons.Count; i++)
            {
                bool visible = i < options.Count;
                _buildButtons[i].Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible) _buildButtons[i].Bind(options[i]);
            }

            IReadOnlyList<LineCard> cards = _model.Cards;
            while (_cards.Count < cards.Count)
            {
                int index = _cards.Count;
                var view = new LineView(() => index < _model.Cards.Count ? _model.Cards[index].Key : null, _actions);
                _cards.Add(view);
                _grid.Add(view.Root);
            }

            for (int i = 0; i < _cards.Count; i++)
            {
                bool visible = i < cards.Count;
                _cards[i].Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible) _cards[i].Bind(cards[i]);
            }
        }

        public void RefreshBars()
        {
            if (!_model.Visible) return;
            IReadOnlyList<LineCard> cards = _model.Cards;
            for (int i = 0; i < _cards.Count && i < cards.Count; i++) _cards[i].BindBar(cards[i]);
        }

        private sealed class BuildButton
        {
            private readonly Button _button;
            private readonly Label _status;

            public BuildButton(Func<LineBuildOption> option, Action<string> build, Action<string> commission)
            {
                Root = Ui.Box("lines__option");
                _button = Ui.Command(string.Empty, () =>
                {
                    LineBuildOption o = option();
                    if (o == null) return;
                    if (o.CanBuild) build(o.TypeId);
                    else if (o.CanCommission && commission != null) commission(o.TypeId);
                }, "lines__build-button");
                _status = Ui.Text(string.Empty, "lines__option-status");
                Root.Add(_button);
                Root.Add(_status);
            }

            public VisualElement Root { get; }

            public void Bind(LineBuildOption o)
            {
                _button.text = (o.CanBuild || !o.CanCommission ? "CONSTRUIR " : "ENCARGAR A LA DIRECCIÓN: ") + o.Name + " · " + o.CostText;
                _button.SetEnabled(o.CanBuild || o.CanCommission);
                Ui.SetText(_status, o.StatusText);
            }
        }

        private sealed class LineView
        {
            private readonly Func<string> _key;
            private readonly LineActions _actions;
            private readonly Label _name;
            private readonly Label _machines;
            private readonly Label _plant;
            private readonly Label _recipe;
            private readonly Label _inputs;
            private readonly Label _outputs;
            private readonly Label _status;
            private readonly Label _rate;
            private readonly Label _heat;
            private readonly Label _quality;
            private readonly Label _safety;
            private readonly Label _power;
            private readonly VisualElement _priorityRow;
            private readonly Label _wear;
            private readonly VisualElement _wearFill;
            private readonly VisualElement _maintRow;
            private readonly Button _maintain;
            private readonly Button _policy;
            private readonly Button[] _priority = new Button[3];
            private readonly Label _target;
            private readonly VisualElement _fill;
            private readonly VisualElement _tooling;
            private readonly List<Button> _toolButtons = new List<Button>();
            private readonly List<string> _toolIds = new List<string>();
            private readonly Button _toggle;
            private readonly Button _expand;
            private readonly Button _targetDown;
            private readonly Button _targetUp;
            private readonly Button _targetClear;
            private readonly QueueView _queue;
            private readonly Label _diagnosis;
            private long _seenSerial = -1;
            private string _inputSource;
            private string _inputBrake;
            private string _inputText;

            public LineView(Func<string> key, LineActions actions)
            {
                _key = key;
                _actions = actions;
                Root = Ui.Box("station", "line-card");
                VisualElement head = Ui.Box("station__head");
                _name = Ui.Text(string.Empty, "station__name");
                _machines = Ui.Text(string.Empty, "station__queue");
                _plant = Ui.Text(string.Empty, "station__queue", "line-card__plant");
                head.Add(_name);
                head.Add(_plant);
                head.Add(_machines);
                Root.Add(head);
                _recipe = Ui.Text(string.Empty, "line-card__recipe");
                Root.Add(_recipe);
                _inputs = Ui.Text(string.Empty, "station__io");
                _outputs = Ui.Text(string.Empty, "station__io", "station__io--out");
                Root.Add(_inputs);
                Root.Add(_outputs);
                VisualElement bar = Ui.Box("station__bar");
                _fill = Ui.Box("station__fill");
                bar.Add(_fill);
                Root.Add(bar);
                _status = Ui.Text(string.Empty, "station__status");
                Root.Add(_status);
                _diagnosis = Ui.Text(string.Empty, "station__cycle", "line-card__diag");
                Root.Add(_diagnosis);
                _rate = Ui.Text(string.Empty, "station__cycle", "line-card__rate");
                Root.Add(_rate);
                _heat = Ui.Text(string.Empty, "station__cycle", "line-card__heat");
                Root.Add(_heat);
                _quality = Ui.Text(string.Empty, "station__cycle", "line-card__rate");
                Root.Add(_quality);
                _safety = Ui.Text(string.Empty, "station__cycle", "line-card__safety");
                Root.Add(_safety);
                _power = Ui.Text(string.Empty, "station__cycle", "line-card__power");
                Root.Add(_power);
                _priorityRow = Ui.Box("actions", "line-card__priority");
                _priorityRow.Add(Ui.Text("PRIORIDAD", "line-card__label"));
                for (int p = 0; p < _priority.Length; p++)
                {
                    PowerPriority level = (PowerPriority)p;
                    _priority[p] = Ui.Command(level == PowerPriority.High ? "ALTA" : level == PowerPriority.Low ? "BAJA" : "NORMAL",
                        () => Do(k => _actions.SetPriority(k, level)));
                    _priorityRow.Add(_priority[p]);
                }

                Root.Add(_priorityRow);
                _wear = Ui.Text(string.Empty, "station__cycle", "line-card__wear");
                Root.Add(_wear);
                VisualElement wearBar = Ui.Box("line-card__wear-bar");
                _wearFill = Ui.Box("line-card__wear-fill");
                wearBar.Add(_wearFill);
                Root.Add(wearBar);
                _maintRow = Ui.Box("actions", "line-card__maint");
                _maintain = Ui.Command(string.Empty, () => Do(k => _actions.Maintain(k)), "line-card__maint-button");
                _policy = Ui.Command(string.Empty, () => Do(k => _actions.CyclePolicy(k)));
                _maintRow.Add(_maintain);
                _maintRow.Add(_policy);
                Root.Add(_maintRow);

                _tooling = Ui.Box("actions", "line-card__tooling");
                _tooling.Add(Ui.Text("UTILLAJE", "line-card__label"));
                Root.Add(_tooling);

                _queue = new QueueView(key, actions);
                Root.Add(_queue.Root);

                VisualElement target = Ui.Box("actions", "line-card__target");
                _targetDown = Ui.Command("−", () => Do(k => _actions.StepTarget(k, -1)));
                _targetUp = Ui.Command("+", () => Do(k => _actions.StepTarget(k, +1)));
                _targetClear = Ui.Command("SIN TOPE", () => Do(_actions.ClearTarget));
                _target = Ui.Text(string.Empty, "line-card__target-text");
                _targetDown.style.marginLeft = 0;
                target.Add(_targetDown);
                target.Add(_targetUp);
                target.Add(_targetClear);
                target.Add(_target);
                Root.Add(target);

                VisualElement orders = Ui.Box("actions");
                _toggle = Ui.Command(string.Empty, () => Do(_actions.Toggle));
                _toggle.style.marginLeft = 0;
                _expand = Ui.Command(string.Empty, () => Do(_actions.Expand), "line-card__expand");
                orders.Add(_toggle);
                orders.Add(_expand);
                if (_actions.Inspect != null) orders.Add(Ui.Command("FICHA", () => Do(_actions.Inspect), "line-card__inspect"));
                Root.Add(orders);
            }

            public VisualElement Root { get; }

            /// <summary>Entradas por ciclo con el material que frena la línea resaltado (0.0.24); se recompone solo si cambia.</summary>
            private string InputText(LineCard c)
            {
                if (ReferenceEquals(c.InputText, _inputSource) && ReferenceEquals(c.BrakeItemName, _inputBrake) && _inputText != null) return _inputText;
                _inputSource = c.InputText;
                _inputBrake = c.BrakeItemName;
                string text = "ENTRADA/CICLO: " + c.InputText;
                int at = string.IsNullOrEmpty(c.BrakeItemName) ? -1 : text.IndexOf(c.BrakeItemName, StringComparison.Ordinal);
                _inputText = at < 0 ? text
                    : text.Substring(0, at) + "<b><color=#E0A030>" + c.BrakeItemName + "</color></b>" + text.Substring(at + c.BrakeItemName.Length);
                return _inputText;
            }

            private void Do(Action<string> action)
            {
                string k = _key();
                if (k != null) action(k);
            }

            public void Bind(LineCard c)
            {
                Ui.SetText(_name, c.Callsign + " · " + c.TypeName);
                Ui.SetText(_machines, c.MachinesText);
                Ui.SetText(_plant, c.PlantText);
                Ui.Toggle(_plant, "line-card__plant--due", c.PlantText.Length > 0 && c.PlantText.IndexOf("REFORMA", System.StringComparison.Ordinal) >= 0);
                Ui.SetText(_recipe, c.RecipeName);
                Ui.SetText(_inputs, InputText(c));
                Ui.SetText(_outputs, "SALIDA/CICLO: " + c.OutputText);
                Ui.SetText(_status, c.StatusText);
                Ui.SetText(_diagnosis, c.DiagnosisText);
                _diagnosis.style.display = string.IsNullOrEmpty(c.DiagnosisText) ? DisplayStyle.None : DisplayStyle.Flex;
                _diagnosis.EnableInClassList("line-card__diag--warning", c.DiagnosisSeverity == DiagnosisSeverity.Warning);
                _diagnosis.EnableInClassList("line-card__diag--critical", c.DiagnosisSeverity == DiagnosisSeverity.Critical);
                _diagnosis.EnableInClassList("line-card__diag--constraint", c.Constraint);
                Ui.SetText(_rate, c.RateText);
                Ui.SetText(_heat, c.HeatLine);
                _heat.style.display = string.IsNullOrEmpty(c.HeatLine) ? DisplayStyle.None : DisplayStyle.Flex;
                Ui.SetText(_quality, c.QualityLine);
                _quality.style.display = string.IsNullOrEmpty(c.QualityLine) ? DisplayStyle.None : DisplayStyle.Flex;
                Ui.SetText(_safety, c.SafetyLine);
                _safety.style.display = string.IsNullOrEmpty(c.SafetyLine) ? DisplayStyle.None : DisplayStyle.Flex;
                _safety.EnableInClassList("line-card__safety--alert", c.Status == LineStatus.SafetyHold);
                bool powered = !string.IsNullOrEmpty(c.PowerLine);
                Ui.SetText(_power, c.PowerLine);
                _power.style.display = powered ? DisplayStyle.Flex : DisplayStyle.None;
                _power.EnableInClassList("line-card__power--cut", c.PowerCut);
                _priorityRow.style.display = powered ? DisplayStyle.Flex : DisplayStyle.None;
                bool wears = !string.IsNullOrEmpty(c.WearLine);
                Ui.SetText(_wear, c.WearLine);
                _wear.style.display = wears ? DisplayStyle.Flex : DisplayStyle.None;
                _wear.EnableInClassList("line-card__wear--alert", c.WearAlert);
                _wearFill.parent.style.display = wears ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.SetWidthPercent(_wearFill, c.Wear);
                _wearFill.EnableInClassList("line-card__wear-fill--alert", c.WearAlert);
                _maintRow.style.display = wears ? DisplayStyle.Flex : DisplayStyle.None;
                if (_maintain.text != c.MaintainText) _maintain.text = c.MaintainText;
                _maintain.SetEnabled(c.CanMaintain);
                if (_policy.text != c.PolicyText) _policy.text = c.PolicyText;
                for (int p = 0; p < _priority.Length; p++) Ui.Toggle(_priority[p], "cc-button--selected", (int)c.Priority == p);
                Ui.SetText(_target, c.TargetText);
                _targetClear.SetEnabled(c.HasTarget);
                _toggle.text = c.Enabled ? "PARAR LÍNEA" : "PONER EN MARCHA";
                _expand.text = c.ExpandText;
                _expand.SetEnabled(c.CanExpand);

                IReadOnlyList<ToolingOption> tooling = c.Tooling;
                while (_toolButtons.Count < tooling.Count)
                {
                    int index = _toolButtons.Count;
                    _toolIds.Add(null);
                    Button b = Ui.Command(string.Empty, () =>
                    {
                        string k = _key();
                        string recipe = index < _toolIds.Count ? _toolIds[index] : null;
                        if (k != null && recipe != null) _actions.Retool(k, recipe);
                    });
                    _toolButtons.Add(b);
                    _tooling.Add(b);
                }

                for (int i = 0; i < _toolButtons.Count; i++)
                {
                    bool visible = i < tooling.Count;
                    _toolButtons[i].style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                    if (!visible) continue;
                    _toolIds[i] = tooling[i].RecipeId;
                    _toolButtons[i].text = tooling[i].Label;
                    _toolButtons[i].SetEnabled(tooling[i].Available);
                    Ui.Toggle(_toolButtons[i], "cc-button--selected", tooling[i].Current);
                }

                _queue.Bind(c);
                Ui.Toggle(Root, "station--running", c.Status == LineStatus.Running || c.Status == LineStatus.Partial);
                Ui.Toggle(Root, "station--blocked", c.Status == LineStatus.Starved || c.Status == LineStatus.OutputBlocked || c.Status == LineStatus.Locked
                    || c.Status == LineStatus.NoPower || c.Status == LineStatus.Broken);
                Ui.Toggle(Root, "line-card--held", c.Status == LineStatus.AtTarget || c.Status == LineStatus.Retooling || c.Status == LineStatus.Maintenance || c.Status == LineStatus.Refit);
                Ui.Toggle(Root, "station--locked", c.Status == LineStatus.Off);
                BindBar(c);
            }

            public void BindBar(LineCard c)
            {
                Ui.SetWidthPercent(_fill, c.DisplayProgress);
                if (_seenSerial >= 0 && c.CompletedSerial != _seenSerial)
                {
                    Root.AddToClassList("station--flash");
                    Root.schedule.Execute(() => Root.RemoveFromClassList("station--flash")).StartingIn(FlashMs);
                }

                _seenSerial = c.CompletedSerial;
            }
        }

        /// <summary>
        /// COLA DE FABRICACIÓN de una tarjeta: órdenes por prioridad con estado, SUBIR/BAJAR,
        /// −/+ de cantidad y QUITAR; fila de alta con utillaje, modalidad y cantidad en borrador.
        /// </summary>
        private sealed class QueueView
        {
            private readonly Func<string> _key;
            private readonly LineActions _actions;
            private readonly Label _header;
            private readonly VisualElement _rows;
            private readonly List<RowView> _rowViews = new List<RowView>();
            private readonly Button _recipe;
            private readonly Button _mode;
            private readonly Label _amount;
            private readonly Button _add;
            private readonly Button _clear;
            private readonly Button _less;
            private readonly Button _more;
            private IReadOnlyList<ToolingOption> _options;
            private int _draftRecipe;
            private QueueMode _draftMode = QueueMode.Lot;
            private double _draftAmount;

            public QueueView(Func<string> key, LineActions actions)
            {
                _key = key;
                _actions = actions;
                Root = Ui.Box("line-card__queue");
                _header = Ui.Text(string.Empty, "line-card__queue-head");
                Root.Add(_header);
                _rows = Ui.Box("line-card__queue-rows");
                Root.Add(_rows);
                VisualElement draft = Ui.Box("actions", "line-card__queue-add");
                _recipe = Ui.Command(string.Empty, () =>
                {
                    if (_options == null || _options.Count == 0) return;
                    _draftRecipe = (_draftRecipe + 1) % _options.Count;
                    _draftAmount = 0;
                    Refresh();
                });
                _recipe.style.marginLeft = 0;
                _mode = Ui.Command(string.Empty, () =>
                {
                    _draftMode = LineQueue.NextMode(_draftMode);
                    Refresh();
                });
                _less = Ui.Command("−", () => StepDraft(-1));
                _amount = Ui.Text(string.Empty, "line-card__queue-amount");
                _more = Ui.Command("+", () => StepDraft(+1));
                _add = Ui.Command("AÑADIR A COLA", Add, "line-card__queue-button");
                _clear = Ui.Command("ANULAR COLA", () =>
                {
                    string k = _key();
                    if (k != null) _actions.ClearQueue(k);
                });
                draft.Add(_recipe);
                draft.Add(_mode);
                draft.Add(_less);
                draft.Add(_amount);
                draft.Add(_more);
                draft.Add(_add);
                draft.Add(_clear);
                Root.Add(draft);
            }

            public VisualElement Root { get; }

            public void Bind(LineCard c)
            {
                _options = c.Tooling;
                if (_draftRecipe >= _options.Count) _draftRecipe = 0;
                Ui.SetText(_header, c.QueueLine);
                IReadOnlyList<QueueRow> rows = c.QueueRows;
                while (_rowViews.Count < rows.Count)
                {
                    var view = new RowView(_rowViews.Count, _key, _actions);
                    _rowViews.Add(view);
                    _rows.Add(view.Root);
                }

                for (int i = 0; i < _rowViews.Count; i++)
                {
                    bool visible = i < rows.Count;
                    _rowViews[i].Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                    if (visible) _rowViews[i].Bind(rows[i]);
                }

                _rows.style.display = rows.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                _add.SetEnabled(c.CanQueue && _options.Count > 0 && _options[_draftRecipe].Unlocked);
                _clear.SetEnabled(c.HasQueue);
                Refresh();
            }

            private double Step => _options != null && _options.Count > 0 ? _options[_draftRecipe].Step : 1;

            private double Amount => _draftAmount > 0 ? _draftAmount : Step * 2;

            private void StepDraft(int direction)
            {
                _draftAmount = Math.Max(Step, Amount + direction * Step);
                Refresh();
            }

            private void Refresh()
            {
                bool any = _options != null && _options.Count > 0;
                string label = any ? _options[_draftRecipe].Label : "SIN UTILLAJE";
                if (_recipe.text != label) _recipe.text = label;
                string mode = LineQueue.ModeLabel(_draftMode);
                if (_mode.text != mode) _mode.text = mode;
                bool sized = _draftMode != QueueMode.Continuous;
                Ui.SetText(_amount, sized ? LineTargets.Format(Amount) : "SIN CANTIDAD");
                _less.SetEnabled(sized);
                _more.SetEnabled(sized);
            }

            private void Add()
            {
                string k = _key();
                if (k == null || _options == null || _options.Count == 0) return;
                _actions.Enqueue(k, _options[_draftRecipe].RecipeId, _draftMode, _draftMode == QueueMode.Continuous ? 0 : Amount);
            }

            private sealed class RowView
            {
                private readonly Label _text;
                private readonly Label _state;
                private readonly VisualElement _fill;
                private readonly Button _up;
                private readonly Button _down;
                private readonly Button _less;
                private readonly Button _more;

                public RowView(int index, Func<string> key, LineActions actions)
                {
                    Root = Ui.Box("line-card__queue-row");
                    VisualElement head = Ui.Box("line-card__queue-line");
                    _text = Ui.Text(string.Empty, "line-card__queue-text");
                    _state = Ui.Text(string.Empty, "line-card__queue-state");
                    head.Add(_text);
                    head.Add(_state);
                    Root.Add(head);
                    VisualElement bar = Ui.Box("line-card__queue-bar");
                    _fill = Ui.Box("line-card__queue-fill");
                    bar.Add(_fill);
                    Root.Add(bar);
                    VisualElement orders = Ui.Box("actions", "line-card__queue-orders");
                    _up = Ui.Command("SUBIR", () => Do(key, k => actions.MoveQueue(k, index, -1)));
                    _up.style.marginLeft = 0;
                    _down = Ui.Command("BAJAR", () => Do(key, k => actions.MoveQueue(k, index, +1)));
                    _less = Ui.Command("−", () => Do(key, k => actions.StepQueue(k, index, -1)));
                    _more = Ui.Command("+", () => Do(key, k => actions.StepQueue(k, index, +1)));
                    Button remove = Ui.Command("QUITAR", () => Do(key, k => actions.Dequeue(k, index)));
                    orders.Add(_up);
                    orders.Add(_down);
                    orders.Add(_less);
                    orders.Add(_more);
                    orders.Add(remove);
                    Root.Add(orders);
                }

                public VisualElement Root { get; }

                private static void Do(Func<string> key, Action<string> action)
                {
                    string k = key();
                    if (k != null) action(k);
                }

                public void Bind(QueueRow row)
                {
                    Ui.SetText(_text, row.Text);
                    Ui.SetText(_state, row.StateText);
                    Ui.SetWidthPercent(_fill, row.Fill);
                    _up.SetEnabled(row.CanUp);
                    _down.SetEnabled(row.CanDown);
                    _less.SetEnabled(row.Sized);
                    _more.SetEnabled(row.Sized);
                    Ui.Toggle(Root, "line-card__queue-row--active", row.Active);
                    Ui.Toggle(Root, "line-card__queue-row--alert", row.Alert);
                }
            }
        }
    }
}
