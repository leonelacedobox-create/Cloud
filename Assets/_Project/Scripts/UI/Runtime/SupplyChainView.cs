using System;
using System.Collections.Generic;
using Retaguardia.Logistics.Chain;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes del panel CADENA DE SUMINISTRO (las conecta el anfitrión).</summary>
    internal sealed class SupplyChainActions
    {
        public Action<StaffDelegationRow> ToggleDelegation;

        public Action RequestReport;
    }

    /// <summary>
    /// Panel CADENA DE SUMINISTRO de la pestaña LOGÍSTICA (0.0.40): estado logístico de conjunto con
    /// PARTE INMEDIATO; por artículo, caudal diario de fábrica, muelle, entrega y consumo con la
    /// cobertura de cada eslabón y las existencias a lo largo de la cadena; últimos partes; Jefatura
    /// de Logística con DELEGAR/RETIRAR por competencia, vetos del mando y diario.
    /// </summary>
    internal sealed class SupplyChainView
    {
        private static readonly string[] StageNames = { "FAB", "MUE", "CNV", "SEC" };

        private readonly SupplyChainModel _model;
        private readonly HintLine _hints;
        private readonly SupplyChainActions _actions;
        private readonly Label _status;
        private readonly Label _share;
        private readonly Label _worst;
        private readonly Label _critical;
        private readonly Button _report;
        private readonly VisualElement _itemHost;
        private readonly VisualElement _reportHost;
        private readonly Label _noReports;
        private readonly VisualElement _staff;
        private readonly Label _staffText;
        private readonly Label _staffTotals;
        private readonly Label _veto;
        private readonly VisualElement _delegationHost;
        private readonly VisualElement _diaryHost;
        private readonly Label _noDiary;
        private readonly List<ItemBlock> _items = new List<ItemBlock>();
        private readonly List<ReportBlock> _reports = new List<ReportBlock>();
        private readonly List<DelegationBlock> _delegations = new List<DelegationBlock>();
        private readonly List<Label> _diary = new List<Label>();
        private int _structure = -1;

        public SupplyChainView(SupplyChainModel model, HintLine hints, SupplyChainActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions ?? new SupplyChainActions();
            VisualElement body;
            Root = Ui.Panel("CADENA DE SUMINISTRO", out body, "chain");
            VisualElement head = Ui.Box("chain__head");
            _status = Ui.Text(string.Empty, "chain__status");
            hints.Attach(_status, () => "VERDE: TODOS LOS PUESTOS CON MÁS DE 2 DÍAS EN CADENA DE AVANCE Y NINGÚN ESLABÓN CRÍTICO. ÁMBAR: ALGÚN PUESTO CORTO O UN ESLABÓN CRÍTICO. ROJO: UN PUESTO DESABASTECIDO O POR DEBAJO DE MEDIO DÍA.");
            head.Add(_status);
            _report = Ui.Command("PARTE INMEDIATO", () => _actions.RequestReport?.Invoke(), "chain__button");
            hints.Attach(_report, () => _model.CanRequestReport
                ? "EL CENTRO LOGÍSTICO REDACTA EL BALANCE DEL DÍA EN CURSO SIN CERRARLO. EL PARTE DIARIO SALE CADA 24 H."
                : _model.RequestBlock + ".");
            head.Add(_report);
            body.Add(head);
            _share = Ui.Text(string.Empty, "chain__line");
            body.Add(_share);
            _worst = Ui.Text(string.Empty, "chain__line");
            body.Add(_worst);
            _critical = Ui.Text(string.Empty, "chain__line");
            hints.Attach(_critical, () => "ESLABÓN CON MENOR CAUDAL FRENTE A LA DEMANDA DEL ARTÍCULO MÁS COMPROMETIDO. CRÍTICO: POR DEBAJO DEL 90 % Y CON MENOS DE 2 DÍAS EN LOS PUESTOS Y EN RUTA.");
            body.Add(_critical);
            body.Add(Ui.Text("ARTÍCULOS: BASE → FÁBRICA → PALETIZACIÓN → CONVOY → SECTOR", "chain__heading"));
            _itemHost = Ui.Box("chain__rows");
            body.Add(_itemHost);
            body.Add(Ui.Text("PARTES LOGÍSTICOS", "chain__heading"));
            _noReports = Ui.Text("SIN PARTES: EL PRIMERO SALE A LAS 24 H DE CADENA", "chain__note");
            body.Add(_noReports);
            _reportHost = Ui.Box("chain__rows");
            body.Add(_reportHost);

            _staff = Ui.Box("chain__staff");
            _staff.Add(Ui.Text("JEFATURA DE LOGÍSTICA", "chain__heading"));
            _staffText = Ui.Text(string.Empty, "chain__line");
            hints.Attach(_staffText, () => "LA JEFATURA SOLO ACTÚA EN LO DELEGADO. NO TOCA LAS ÓRDENES DEL MANDO, NI REACTIVA LAS SUSPENDIDAS, NI REPONE LAS DADAS DE BAJA.");
            _staff.Add(_staffText);
            _delegationHost = Ui.Box("chain__rows");
            _staff.Add(_delegationHost);
            _veto = Ui.Text(string.Empty, "chain__note");
            hints.Attach(_veto, () => "UNA ORDEN DE LA JEFATURA DADA DE BAJA POR EL MANDO NO SE REPONE. DELEGAR DE NUEVO EL SOSTENIMIENTO LEVANTA LOS VETOS.");
            _staff.Add(_veto);
            _staff.Add(Ui.Text("DIARIO DE LA JEFATURA", "chain__subheading"));
            _noDiary = Ui.Text("SIN ANOTACIONES", "chain__note");
            _staff.Add(_noDiary);
            _diaryHost = Ui.Box("chain__diary");
            _staff.Add(_diaryHost);
            _staffTotals = Ui.Text(string.Empty, "chain__summary");
            _staff.Add(_staffTotals);
            body.Add(_staff);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Visible) return;
            Ui.SetText(_status, _model.StatusText);
            Ui.SetText(_share, _model.ShareText);
            Ui.SetText(_worst, _model.WorstText);
            Ui.SetText(_critical, _model.CriticalText);
            Ui.Toggle(Root, "chain--amber", _model.Readiness == LogisticsReadiness.Amber);
            Ui.Toggle(Root, "chain--red", _model.Readiness == LogisticsReadiness.Red);
            _report.SetEnabled(_model.CanRequestReport);
            _noReports.style.display = _model.Reports.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _staff.style.display = _model.StaffVisible ? DisplayStyle.Flex : DisplayStyle.None;
            if (_structure != _model.StructureRevision) Rebuild();
            for (int i = 0; i < _items.Count && i < _model.Items.Count; i++) _items[i].Bind(_model.Items[i]);
            for (int i = 0; i < _reports.Count && i < _model.Reports.Count; i++) _reports[i].Bind(_model.Reports[i]);
            if (!_model.StaffVisible) return;
            Ui.SetText(_staffText, _model.StaffText);
            Ui.SetText(_staffTotals, _model.StaffTotalsText);
            Ui.SetText(_veto, _model.VetoText);
            _noDiary.style.display = _model.Diary.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _delegations.Count && i < _model.Delegations.Count; i++) _delegations[i].Bind(_model.Delegations[i]);
            for (int i = 0; i < _diary.Count && i < _model.Diary.Count; i++)
            {
                StaffDiaryRow row = _model.Diary[i];
                Ui.SetText(_diary[i], row.Text);
                Ui.Toggle(_diary[i], "chain__entry--mando", row.Kind == StaffEntryKind.Delegation || row.Kind == StaffEntryKind.Veto);
                Ui.Toggle(_diary[i], "chain__entry--refused", row.Kind == StaffEntryKind.Refused);
            }
        }

        private void Rebuild()
        {
            _structure = _model.StructureRevision;
            _itemHost.Clear();
            _items.Clear();
            for (int i = 0; i < _model.Items.Count; i++)
            {
                var block = new ItemBlock();
                _items.Add(block);
                _itemHost.Add(block.Root);
            }

            _reportHost.Clear();
            _reports.Clear();
            for (int i = 0; i < _model.Reports.Count; i++)
            {
                var block = new ReportBlock();
                _reports.Add(block);
                _reportHost.Add(block.Root);
            }

            _delegationHost.Clear();
            _delegations.Clear();
            for (int i = 0; i < _model.Delegations.Count; i++)
            {
                int index = i;
                var block = new DelegationBlock(() => index < _model.Delegations.Count ? _model.Delegations[index] : null, _actions, _hints);
                _delegations.Add(block);
                _delegationHost.Add(block.Root);
            }

            _diaryHost.Clear();
            _diary.Clear();
            for (int i = 0; i < _model.Diary.Count; i++)
            {
                Label line = Ui.Text(string.Empty, "chain__entry");
                _diary.Add(line);
                _diaryHost.Add(line);
            }
        }

        private sealed class ItemBlock
        {
            private readonly Label _name;
            private readonly Label _demand;
            private readonly Label _flow;
            private readonly Label _stock;
            private readonly Label _weak;
            private readonly VisualElement[] _fill = new VisualElement[4];
            private readonly VisualElement[] _stage = new VisualElement[4];

            public ItemBlock()
            {
                Root = Ui.Box("chain__row");
                VisualElement head = Ui.Box("chain__rowhead");
                _name = Ui.Text(string.Empty, "chain__name");
                head.Add(_name);
                _demand = Ui.Text(string.Empty, "chain__demand");
                head.Add(_demand);
                Root.Add(head);
                VisualElement stages = Ui.Box("chain__stages");
                for (int s = 0; s < _fill.Length; s++)
                {
                    VisualElement stage = Ui.Box("chain__stage");
                    stage.Add(Ui.Text(StageNames[s], "chain__stagename"));
                    VisualElement bar = Ui.Box("chain__bar");
                    _fill[s] = Ui.Box("chain__fill");
                    bar.Add(_fill[s]);
                    stage.Add(bar);
                    _stage[s] = stage;
                    stages.Add(stage);
                }

                Root.Add(stages);
                _flow = Ui.Text(string.Empty, "chain__spec");
                _stock = Ui.Text(string.Empty, "chain__spec");
                _weak = Ui.Text(string.Empty, "chain__weak");
                Root.Add(_flow);
                Root.Add(_stock);
                Root.Add(_weak);
            }

            public VisualElement Root { get; }

            public void Bind(ChainItemRow row)
            {
                Ui.SetText(_name, row.Label);
                Ui.SetText(_demand, row.DemandText);
                Ui.SetText(_flow, row.FlowText);
                Ui.SetText(_stock, row.StockText);
                Ui.SetText(_weak, row.WeakText);
                Ui.Toggle(Root, "chain__row--weak", row.Weak && !row.Critical);
                Ui.Toggle(Root, "chain__row--critical", row.Critical);
                Ui.Toggle(Root, "chain__row--hq", !row.Charged);
                for (int s = 0; s < _fill.Length; s++)
                {
                    bool shown = row.Charged && (s != (int)ChainStage.Dock || row.Palletized);
                    _stage[s].style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                    Ui.SetWidthPercent(_fill[s], row.Coverage[s]);
                    Ui.Toggle(_fill[s], "chain__fill--low", row.Coverage[s] < SupplyChainState.WeakCoverage);
                }
            }
        }

        private sealed class ReportBlock
        {
            private readonly Label _title;
            private readonly Label _text;

            public ReportBlock()
            {
                Root = Ui.Box("chain__report");
                _title = Ui.Text(string.Empty, "chain__reporttitle");
                _text = Ui.Text(string.Empty, "chain__reporttext");
                Root.Add(_title);
                Root.Add(_text);
            }

            public VisualElement Root { get; }

            public void Bind(ChainReportRow row)
            {
                Ui.SetText(_title, row.Title);
                Ui.SetText(_text, row.Text);
                Ui.Toggle(Root, "chain__report--amber", row.Readiness == LogisticsReadiness.Amber);
                Ui.Toggle(Root, "chain__report--red", row.Readiness == LogisticsReadiness.Red);
                Ui.Toggle(Root, "chain__report--immediate", row.Immediate);
            }
        }

        private sealed class DelegationBlock
        {
            private readonly Label _name;
            private readonly Label _scope;
            private readonly Button _toggle;

            public DelegationBlock(Func<StaffDelegationRow> current, SupplyChainActions actions, HintLine hints)
            {
                Root = Ui.Box("chain__delegation");
                VisualElement head = Ui.Box("chain__rowhead");
                _name = Ui.Text(string.Empty, "chain__name");
                head.Add(_name);
                _toggle = Ui.Command(string.Empty, () =>
                {
                    StaffDelegationRow row = current();
                    if (row != null && row.CanToggle) actions.ToggleDelegation?.Invoke(row);
                }, "chain__button");
                hints.Attach(_toggle, () =>
                {
                    StaffDelegationRow row = current();
                    if (row == null) return string.Empty;
                    return row.Delegated
                        ? "EL MANDO RETIRA LA COMPETENCIA. LAS ÓRDENES Y POLÍTICAS VIGENTES SE MANTIENEN; LA JEFATURA DEJA DE TOCARLAS."
                        : "LA JEFATURA ACTÚA CADA 30 MIN EN ESTA COMPETENCIA Y ANOTA CADA DECISIÓN EN SU DIARIO.";
                });
                head.Add(_toggle);
                Root.Add(head);
                _scope = Ui.Text(string.Empty, "chain__spec");
                Root.Add(_scope);
            }

            public VisualElement Root { get; }

            public void Bind(StaffDelegationRow row)
            {
                Ui.SetText(_name, row.Label + (row.Delegated ? " · DELEGADO" : " · EN EL MANDO"));
                Ui.SetText(_scope, row.Scope);
                if (_toggle.text != row.ActionText) _toggle.text = row.ActionText;
                _toggle.SetEnabled(row.CanToggle);
                Ui.Toggle(Root, "chain__delegation--on", row.Delegated);
            }
        }
    }
}
