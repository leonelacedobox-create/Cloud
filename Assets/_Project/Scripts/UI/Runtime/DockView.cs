using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// MUELLE DE EXPEDICIÓN en la pestaña LOGÍSTICA (0.0.19): situación, ocupación del muelle en
    /// posiciones, equipos de carga con barra de ciclo, palés vacíos con objetivo −/+, reglas de
    /// paletizado por caja (PALETIZAR / RETENER y reserva suelta −/+) y manifiesto de carga con
    /// los vehículos que harían falta para expedirla.
    /// </summary>
    internal sealed class DockView
    {
        private readonly DockModel _model;
        private readonly HintLine _hints;
        private readonly Action<PalletRuleRow> _toggleRule;
        private readonly Action<PalletRuleRow, int> _stepReserve;
        private readonly Label _status;
        private readonly Label _positions;
        private readonly VisualElement _positionsFill;
        private readonly Label _empty;
        private readonly Label _manifest;
        private readonly Label _vehicles;
        private readonly Label _summary;
        private readonly Button _toggle;
        private readonly VisualElement _crewsHost;
        private readonly VisualElement _rulesHost;
        private readonly List<CrewView> _crews = new List<CrewView>();
        private readonly List<RuleView> _rules = new List<RuleView>();

        public DockView(DockModel model, HintLine hints, Action toggle, Action<int> stepEmpty, Action<PalletRuleRow> toggleRule, Action<PalletRuleRow, int> stepReserve)
        {
            _model = model;
            _hints = hints;
            _toggleRule = toggleRule;
            _stepReserve = stepReserve;
            VisualElement body;
            Root = Ui.Panel("MUELLE DE EXPEDICIÓN", out body, "dock");
            _status = Ui.Text(string.Empty, "dock__status");
            body.Add(_status);
            VisualElement bar = Ui.Box("dock__bar");
            _positionsFill = Ui.Box("dock__fill");
            bar.Add(_positionsFill);
            body.Add(bar);
            _positions = Ui.Text(string.Empty, "dock__positions");
            body.Add(_positions);
            _manifest = Ui.Text(string.Empty, "dock__manifest");
            body.Add(_manifest);
            _vehicles = Ui.Text(string.Empty, "dock__vehicles");
            body.Add(_vehicles);
            _crewsHost = Ui.Box("dock__crews");
            body.Add(_crewsHost);

            VisualElement emptyLine = Ui.Box("dock__empty");
            _empty = Ui.Text(string.Empty, "dock__empty-text");
            emptyLine.Add(_empty);
            emptyLine.Add(Ui.Command("−", () => stepEmpty(-1), "stored__step"));
            emptyLine.Add(Ui.Command("+", () => stepEmpty(+1), "stored__step"));
            hints.Attach(emptyLine, () => "PALÉS VACÍOS: EL MUELLE ARMA PALÉS CON CHATARRA DEL PATIO HASTA EL OBJETIVO. SIN VACÍOS NO SE PALETIZA.");
            body.Add(emptyLine);

            _rulesHost = Ui.Box("dock__rules");
            body.Add(_rulesHost);
            _summary = Ui.Text(string.Empty, "dock__summary");
            body.Add(_summary);
            VisualElement actions = Ui.Box("actions");
            _toggle = Ui.Command(string.Empty, () => toggle(), "dock__toggle");
            _toggle.style.marginLeft = 0;
            actions.Add(_toggle);
            body.Add(actions);
            hints.Attach(_toggle, () => _model.Active
                ? "SUSPENDER: LOS EQUIPOS TERMINAN EL PALÉ EN CURSO Y LAS CAJAS CERRADAS QUEDAN EN EL POLVORÍN."
                : "REANUDAR: LOS EQUIPOS PALETIZAN LAS CAJAS CERRADAS Y LAS SACAN DEL POLVORÍN AL MUELLE.");
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Visible) return;
            Ui.SetText(_status, _model.StatusText);
            Ui.SetText(_positions, _model.PositionsText);
            Ui.SetWidthPercent(_positionsFill, _model.PositionsFill);
            Ui.SetText(_manifest, _model.ManifestText);
            Ui.SetText(_vehicles, _model.VehiclesText);
            _vehicles.style.display = string.IsNullOrEmpty(_model.VehiclesText) ? DisplayStyle.None : DisplayStyle.Flex;
            Ui.SetText(_empty, _model.EmptyText);
            Ui.SetText(_summary, _model.SummaryText);
            _toggle.text = _model.Active ? "SUSPENDER PALETIZADO" : "REANUDAR PALETIZADO";
            Ui.Toggle(Root, "dock--alert", _model.Alert);
            Ui.Toggle(Root, "dock--suspended", !_model.Active);
            Ui.Toggle(Root, "dock--full", _model.PositionsFill >= 0.999);

            IReadOnlyList<DockCrewRow> crews = _model.Crews;
            while (_crews.Count < crews.Count)
            {
                var view = new CrewView();
                _crews.Add(view);
                _crewsHost.Add(view.Root);
            }

            for (int i = 0; i < _crews.Count; i++)
            {
                bool visible = i < crews.Count;
                _crews[i].Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible) _crews[i].Bind(crews[i]);
            }

            IReadOnlyList<PalletRuleRow> rules = _model.Rules;
            while (_rules.Count < rules.Count)
            {
                int index = _rules.Count;
                Func<PalletRuleRow> row = () => index < _model.Rules.Count ? _model.Rules[index] : null;
                var view = new RuleView(row, _toggleRule, _stepReserve, _hints);
                _rules.Add(view);
                _rulesHost.Add(view.Root);
            }

            for (int i = 0; i < _rules.Count; i++)
            {
                bool visible = i < rules.Count;
                _rules[i].Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible) _rules[i].Bind(rules[i]);
            }
        }

        private sealed class CrewView
        {
            private readonly Label _name;
            private readonly Label _text;
            private readonly VisualElement _fill;

            public CrewView()
            {
                Root = Ui.Box("dock__crew");
                _name = Ui.Text(string.Empty, "dock__crew-name");
                Root.Add(_name);
                VisualElement bar = Ui.Box("dock__crew-bar");
                _fill = Ui.Box("dock__crew-fill");
                bar.Add(_fill);
                Root.Add(bar);
                _text = Ui.Text(string.Empty, "dock__crew-text");
                Root.Add(_text);
            }

            public VisualElement Root { get; }

            public void Bind(DockCrewRow row)
            {
                Ui.SetText(_name, row.Name);
                Ui.SetText(_text, row.Text);
                Ui.SetWidthPercent(_fill, row.Fraction);
                Ui.Toggle(Root, "dock__crew--idle", !row.Busy);
                Ui.Toggle(Root, "dock__crew--holding", row.Holding);
            }
        }

        private sealed class RuleView
        {
            private readonly Label _name;
            private readonly Label _stock;
            private readonly Label _reserve;
            private readonly Button _toggle;

            public RuleView(Func<PalletRuleRow> row, Action<PalletRuleRow> toggleRule, Action<PalletRuleRow, int> stepReserve, HintLine hints)
            {
                Root = Ui.Box("dock__rule");
                VisualElement main = Ui.Box("dock__rule-main");
                _name = Ui.Text(string.Empty, "dock__rule-name");
                main.Add(_name);
                _stock = Ui.Text(string.Empty, "dock__rule-stock");
                main.Add(_stock);
                Root.Add(main);
                VisualElement controls = Ui.Box("actions", "dock__rule-controls");
                _toggle = Ui.Command(string.Empty, () =>
                {
                    PalletRuleRow r = row();
                    if (r != null) toggleRule(r);
                }, "dock__rule-toggle");
                _toggle.style.marginLeft = 0;
                controls.Add(_toggle);
                controls.Add(Ui.Command("−", () =>
                {
                    PalletRuleRow r = row();
                    if (r != null) stepReserve(r, -1);
                }, "stored__step"));
                _reserve = Ui.Text(string.Empty, "dock__rule-reserve");
                controls.Add(_reserve);
                controls.Add(Ui.Command("+", () =>
                {
                    PalletRuleRow r = row();
                    if (r != null) stepReserve(r, +1);
                }, "stored__step"));
                Root.Add(controls);
                hints.Attach(Root, () => "RESERVA SUELTA: CAJAS QUE SE DEJAN SIN PALETIZAR EN EL POLVORÍN. EL MUELLE PALETIZA PRIMERO LA CAJA QUE MÁS MASA LIBERA.");
            }

            public VisualElement Root { get; }

            public void Bind(PalletRuleRow row)
            {
                Ui.SetText(_name, row.Name);
                Ui.SetText(_stock, row.StockText);
                Ui.SetText(_reserve, row.ReserveText);
                _toggle.text = row.Enabled ? "PALETIZAR" : "RETENER";
                Ui.Toggle(Root, "dock__rule--off", !row.Enabled);
                Ui.Toggle(Root, "dock__rule--ready", row.Ready);
            }
        }
    }
}
