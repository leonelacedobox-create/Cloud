using System;
using System.Collections.Generic;
using Retaguardia.Industry.Directorate;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes del mando sobre la dirección de producción.</summary>
    internal sealed class DirectorateActions
    {
        public Action<Delegation, bool> SetDelegation;
        public Action CycleCoverage;
        public Action CancelAcopio;
        public Action CancelCommission;
    }

    /// <summary>
    /// DIRECCIÓN DE PRODUCCIÓN en la pestaña INDUSTRIA (0.0.25): competencias delegadas con su
    /// orden de delegar o retirar, cobertura de los topes de equilibrio, acopio en curso con su
    /// barra de material reunido y las líneas paradas, estado de la próxima obra, líneas con tope
    /// de equilibrio, encargo de obra del mando y diario de órdenes de la dirección.
    /// </summary>
    internal sealed class DirectorateView
    {
        private readonly DirectorateModel _model;
        private readonly Label _summary;
        private readonly DelegationView[] _delegations = new DelegationView[3];
        private readonly Button _coverage;
        private readonly Label _coverageText;
        private readonly VisualElement _acopio;
        private readonly Label _acopioText;
        private readonly VisualElement _acopioFill;
        private readonly Label _paused;
        private readonly Label _works;
        private readonly VisualElement _commission;
        private readonly Label _commissionText;
        private readonly Label _balanceTitle;
        private readonly VisualElement _balanceHost;
        private readonly Label _journalTitle;
        private readonly VisualElement _journalHost;
        private readonly List<BalanceRowView> _balance = new List<BalanceRowView>();
        private readonly List<JournalRowView> _journal = new List<JournalRowView>();

        public DirectorateView(DirectorateModel model, HintLine hints, DirectorateActions actions)
        {
            _model = model;
            VisualElement body;
            Root = Ui.Panel("DIRECCIÓN DE PRODUCCIÓN", out body, "dir");
            _summary = Ui.Text(string.Empty, "dir__summary");
            body.Add(_summary);
            hints.Attach(_summary, () => "EL MANDO DELEGA COMPETENCIAS Y LA DIRECCIÓN LAS EJERCE CADA 10 MIN DE CAMPAÑA SOBRE EL DIAGNÓSTICO DE PRODUCCIÓN.");
            VisualElement delegations = Ui.Box("dir__delegations");
            for (int i = 0; i < _delegations.Length; i++)
            {
                int index = i;
                var view = new DelegationView(() =>
                {
                    DelegationRow row = _model.Delegations[index];
                    actions.SetDelegation(row.Delegation, !row.On);
                });
                hints.Attach(view.Root, () => _model.Delegations[index].Name + ": " + _model.Delegations[index].Description);
                _delegations[i] = view;
                delegations.Add(view.Root);
            }

            body.Add(delegations);
            VisualElement coverage = Ui.Box("actions", "dir__coverage");
            _coverageText = Ui.Text(string.Empty, "dir__coverage-text");
            coverage.Add(_coverageText);
            _coverage = Ui.Command("COBERTURA", actions.CycleCoverage, "dir__button");
            coverage.Add(_coverage);
            hints.Attach(_coverage, () => "HORAS DEL CONSUMO NOMINAL QUE CUBRE CADA TOPE DE EQUILIBRIO: 1 → 2 → 4 → 8 H. MÁS COBERTURA, MÁS MATERIAL INMOVILIZADO EN DEPÓSITO.");
            body.Add(coverage);

            _acopio = Ui.Box("dir__acopio");
            VisualElement acopioHead = Ui.Box("actions", "dir__acopio-head");
            _acopioText = Ui.Text(string.Empty, "dir__acopio-text");
            acopioHead.Add(_acopioText);
            Button cancel = Ui.Command("ANULAR ACOPIO", actions.CancelAcopio, "dir__button");
            acopioHead.Add(cancel);
            hints.Attach(cancel, () => "ANULA EL ACOPIO: LAS LÍNEAS PARADAS POR LA DIRECCIÓN VUELVEN A LA MARCHA Y LA OBRA QUEDA PENDIENTE.");
            _acopio.Add(acopioHead);
            VisualElement bar = Ui.Box("dir__acopio-bar");
            _acopioFill = Ui.Box("dir__acopio-fill");
            bar.Add(_acopioFill);
            _acopio.Add(bar);
            _paused = Ui.Text(string.Empty, "dir__paused");
            _acopio.Add(_paused);
            body.Add(_acopio);

            _commission = Ui.Box("actions", "dir__commission");
            _commissionText = Ui.Text(string.Empty, "dir__commission-text");
            _commission.Add(_commissionText);
            Button withdraw = Ui.Command("RETIRAR ENCARGO", actions.CancelCommission, "dir__button");
            _commission.Add(withdraw);
            hints.Attach(withdraw, () => "RETIRA EL ENCARGO DE OBRA: SU ACOPIO SE ANULA Y LA DIRECCIÓN VUELVE A SUS OBRAS PROPIAS.");
            hints.Attach(_commissionText, () => "ENCARGO DEL MANDO: LÍNEA NUEVA ENCARGADA DESDE LÍNEAS AUTOMÁTICAS. VA ANTES QUE LAS OBRAS PROPIAS DE LA DIRECCIÓN, CON ACOPIO DE HASTA 12 H.");
            body.Add(_commission);

            _works = Ui.Text(string.Empty, "dir__works");
            body.Add(_works);
            hints.Attach(_works, () => "OBRAS: LA DEL CUELLO DE BOTELLA PRINCIPAL SOSTENIDO 30 MIN, UNA POR HORA COMO MUCHO.");
            _balanceTitle = Ui.Text("TOPES DE EQUILIBRIO", "dir__section");
            body.Add(_balanceTitle);
            _balanceHost = Ui.Box("dir__balance");
            body.Add(_balanceHost);
            _journalTitle = Ui.Text("DIARIO DE LA DIRECCIÓN", "dir__section");
            body.Add(_journalTitle);
            _journalHost = Ui.Box("dir__journal");
            body.Add(_journalHost);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Visible) return;
            Ui.SetText(_summary, _model.SummaryText);
            for (int i = 0; i < _delegations.Length; i++) _delegations[i].Bind(_model.Delegations[i]);
            Ui.SetText(_coverageText, _model.CoverageText);
            _acopio.style.display = _model.AcopioActive ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.Toggle(Root, "dir--acopio", _model.AcopioActive);
            if (_model.AcopioActive)
            {
                Ui.SetText(_acopioText, _model.AcopioText);
                Ui.SetWidthPercent(_acopioFill, _model.AcopioProgress);
                Ui.SetText(_paused, _model.PausedText);
            }

            _commission.style.display = _model.CommissionActive ? DisplayStyle.Flex : DisplayStyle.None;
            if (_model.CommissionActive) Ui.SetText(_commissionText, _model.CommissionText);
            Ui.SetText(_works, _model.WorksText);

            IReadOnlyList<BalanceRow> balance = _model.Balance;
            _balanceTitle.style.display = balance.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            while (_balance.Count < balance.Count)
            {
                var view = new BalanceRowView();
                _balance.Add(view);
                _balanceHost.Add(view.Root);
            }

            for (int i = 0; i < _balance.Count; i++)
            {
                bool visible = i < balance.Count;
                _balance[i].Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible) _balance[i].Bind(balance[i]);
            }

            IReadOnlyList<JournalRow> journal = _model.Journal;
            _journalTitle.style.display = journal.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            while (_journal.Count < journal.Count)
            {
                var view = new JournalRowView();
                _journal.Add(view);
                _journalHost.Add(view.Root);
            }

            for (int i = 0; i < _journal.Count; i++)
            {
                bool visible = i < journal.Count;
                _journal[i].Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible) _journal[i].Bind(journal[i]);
            }
        }

        private sealed class DelegationView
        {
            private readonly Label _name;
            private readonly Label _state;
            private readonly Button _action;

            public DelegationView(Action toggle)
            {
                Root = Ui.Box("dir__delegation");
                _name = Ui.Text(string.Empty, "dir__delegation-name");
                Root.Add(_name);
                _state = Ui.Text(string.Empty, "dir__delegation-state");
                Root.Add(_state);
                _action = Ui.Command(string.Empty, toggle, "dir__button");
                Root.Add(_action);
            }

            public VisualElement Root { get; }

            public void Bind(DelegationRow row)
            {
                Ui.SetText(_name, row.Name);
                Ui.SetText(_state, row.StateText);
                if (_action.text != row.ActionText) _action.text = row.ActionText;
                Ui.Toggle(Root, "dir__delegation--on", row.On);
            }
        }

        private sealed class BalanceRowView
        {
            private readonly Label _callsign;
            private readonly Label _item;
            private readonly Label _target;
            private readonly VisualElement _fill;
            private readonly Label _stock;
            private readonly Label _flow;

            public BalanceRowView()
            {
                Root = Ui.Box("dir__balance-row");
                VisualElement head = Ui.Box("dir__balance-head");
                _callsign = Ui.Text(string.Empty, "dir__balance-callsign");
                head.Add(_callsign);
                _item = Ui.Text(string.Empty, "dir__balance-item");
                head.Add(_item);
                _target = Ui.Text(string.Empty, "dir__balance-target");
                head.Add(_target);
                Root.Add(head);
                VisualElement bar = Ui.Box("dir__balance-bar");
                _fill = Ui.Box("dir__balance-fill");
                bar.Add(_fill);
                Root.Add(bar);
                VisualElement foot = Ui.Box("dir__balance-foot");
                _stock = Ui.Text(string.Empty, "dir__balance-stock");
                foot.Add(_stock);
                _flow = Ui.Text(string.Empty, "dir__balance-flow");
                foot.Add(_flow);
                Root.Add(foot);
            }

            public VisualElement Root { get; }

            public void Bind(BalanceRow row)
            {
                Ui.SetText(_callsign, row.Callsign);
                Ui.SetText(_item, row.ItemName);
                Ui.SetText(_target, row.TargetText);
                Ui.SetWidthPercent(_fill, row.Fill);
                Ui.SetText(_stock, row.StockText);
                Ui.SetText(_flow, row.FlowText);
                Ui.Toggle(Root, "dir__balance-row--raised", row.Raised);
            }
        }

        private sealed class JournalRowView
        {
            private static readonly string[] Styles = { "order", "work", "acopio", "balance", "refused" };
            private readonly Label _age;
            private readonly Label _text;

            public JournalRowView()
            {
                Root = Ui.Box("dir__entry");
                _age = Ui.Text(string.Empty, "dir__entry-age");
                Root.Add(_age);
                _text = Ui.Text(string.Empty, "dir__entry-text");
                Root.Add(_text);
            }

            public VisualElement Root { get; }

            public void Bind(JournalRow row)
            {
                Ui.SetText(_age, row.AgeText);
                Ui.SetText(_text, row.Text);
                for (int i = 0; i < Styles.Length; i++) Ui.Toggle(Root, StyleClass(i), Styles[i] == row.Style);
            }

            private static readonly string[] Classes = { "dir__entry--order", "dir__entry--work", "dir__entry--acopio", "dir__entry--balance", "dir__entry--refused" };

            private static string StyleClass(int i) => Classes[i];
        }
    }
}
