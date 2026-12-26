using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes del panel TALLER DEL PARQUE MÓVIL (las conecta el anfitrión).</summary>
    internal sealed class RepairActions
    {
        public Action<RepairUnitRow> Send;

        public Action<RepairJobRow> Withdraw;

        public Action<RepairJobRow> Promote;

        public Action CyclePolicy;

        public Action ToggleServices;
    }

    /// <summary>
    /// Panel TALLER DEL PARQUE MÓVIL de la pestaña LOGÍSTICA (0.0.35): estado del taller, fosos y
    /// ritmo, política automática (umbral de chasis y revisiones vencidas), trabajos en el foso y en
    /// cola con su avance, espera, material, PRIORIDAD y RETIRAR, y las unidades del parque con
    /// barras de chasis y de intervalo de revisión, efectos del desgaste y AL TALLER con su trabajo
    /// y coste o el motivo del bloqueo.
    /// </summary>
    internal sealed class RepairView
    {
        private readonly RepairModel _model;
        private readonly HintLine _hints;
        private readonly RepairActions _actions;
        private readonly Label _status;
        private readonly Label _bays;
        private readonly Button _policy;
        private readonly Button _services;
        private readonly Label _empty;
        private readonly VisualElement _jobHost;
        private readonly VisualElement _unitHost;
        private readonly Label _summary;
        private readonly List<JobBlock> _jobs = new List<JobBlock>();
        private readonly List<UnitBlock> _units = new List<UnitBlock>();
        private int _structure = -1;

        public RepairView(RepairModel model, HintLine hints, RepairActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions ?? new RepairActions();
            VisualElement body;
            Root = Ui.Panel("TALLER DEL PARQUE MÓVIL", out body, "repair");
            _status = Ui.Text(string.Empty, "repair__status");
            hints.Attach(_status, () => "EL CHASIS SE DESGASTA CON LOS KILÓMETROS, EL FIRME Y LOS COMBATES. UN CHASIS DESGASTADO MARCHA MÁS DESPACIO, CONSUME MÁS Y SE "
                + "AVERÍA MÁS; POR DEBAJO DEL 25 % NO SALE. FUERA DE REVISIÓN, DESGASTE Y AVERÍAS ×1.5.");
            body.Add(_status);
            VisualElement controls = Ui.Box("repair__row");
            _bays = Ui.Text(string.Empty, "repair__line");
            hints.Attach(_bays, () => "CADA FOSO REPARA UN VEHÍCULO A LA VEZ. FOSO DE REPARACIÓN ADICIONAL Y UTILLAJE DE TALLER (OBRAS) AÑADEN FOSOS Y RITMO.");
            _policy = Ui.Command(string.Empty, () => _actions.CyclePolicy?.Invoke(), "repair__button", "repair__button--wide");
            hints.Attach(_policy, () => "REPARACIÓN AUTOMÁTICA: LLAMA AL TALLER A LAS UNIDADES DEL PARQUE BAJO EL UMBRAL DE CHASIS O FUERA DE SERVICIO, SIN RETIRAR LA ÚLTIMA "
                + "UNIDAD LISTA DE CADA TIPO.");
            _services = Ui.Command(string.Empty, () => _actions.ToggleServices?.Invoke(), "repair__button", "repair__button--wide");
            hints.Attach(_services, () => "REVISIONES VENCIDAS AUTOMÁTICAS: LA UNIDAD QUE SUPERA SU INTERVALO DE REVISIÓN PASA AL TALLER EN CUANTO VUELVE AL PARQUE. "
                + "LA REVISIÓN CONSUME REPUESTOS, RODAMIENTOS Y FILTROS.");
            controls.Add(_bays);
            controls.Add(_policy);
            controls.Add(_services);
            body.Add(controls);
            body.Add(Ui.Text("TRABAJOS", "repair__heading"));
            _empty = Ui.Text(string.Empty, "repair__record");
            body.Add(_empty);
            _jobHost = Ui.Box("repair__jobs");
            body.Add(_jobHost);
            body.Add(Ui.Text("UNIDADES DEL PARQUE", "repair__heading"));
            _unitHost = Ui.Box("repair__units");
            body.Add(_unitHost);
            _summary = Ui.Text(string.Empty, "repair__summary");
            body.Add(_summary);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Visible) return;
            Ui.SetText(_status, _model.StatusText);
            Ui.SetText(_bays, _model.BaysText);
            _policy.text = _model.PolicyText;
            _services.text = _model.ServicesText;
            Ui.Toggle(_policy, "repair__button--on", _model.Policy != Retaguardia.Logistics.Repair.RepairPolicy.Off);
            Ui.Toggle(_services, "repair__button--on", _model.Services);
            Ui.SetText(_empty, _model.EmptyText);
            _empty.style.display = _model.EmptyText.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            Ui.SetText(_summary, _model.SummaryText);
            Ui.Toggle(Root, "repair--alert", _model.Alert);
            if (_structure != _model.StructureRevision) Rebuild();
            for (int i = 0; i < _jobs.Count && i < _model.Jobs.Count; i++) _jobs[i].Bind(_model.Jobs[i]);
            for (int i = 0; i < _units.Count && i < _model.Units.Count; i++) _units[i].Bind(_model.Units[i]);
        }

        private void Rebuild()
        {
            _structure = _model.StructureRevision;
            _jobHost.Clear();
            _jobs.Clear();
            for (int i = 0; i < _model.Jobs.Count; i++)
            {
                int index = i;
                var block = new JobBlock(() => index < _model.Jobs.Count ? _model.Jobs[index] : null, _actions, _hints);
                _jobs.Add(block);
                _jobHost.Add(block.Root);
            }

            _unitHost.Clear();
            _units.Clear();
            for (int i = 0; i < _model.Units.Count; i++)
            {
                int index = i;
                var block = new UnitBlock(() => index < _model.Units.Count ? _model.Units[index] : null, _actions, _hints);
                _units.Add(block);
                _unitHost.Add(block.Root);
            }
        }

        private sealed class JobBlock
        {
            private readonly Label _title;
            private readonly Label _work;
            private readonly Label _state;
            private readonly VisualElement _fill;
            private readonly Label _cost;
            private readonly Button _promote;

            public JobBlock(Func<RepairJobRow> current, RepairActions actions, HintLine hints)
            {
                Root = Ui.Box("repair__job");
                VisualElement head = Ui.Box("repair__row");
                _title = Ui.Text(string.Empty, "repair__name");
                head.Add(_title);
                _promote = Ui.Command("▲ PRIORIDAD", () =>
                {
                    RepairJobRow row = current();
                    if (row != null && row.CanPromote) actions.Promote?.Invoke(row);
                }, "repair__button");
                Button withdraw = Ui.Command("RETIRAR", () =>
                {
                    RepairJobRow row = current();
                    if (row != null) actions.Withdraw?.Invoke(row);
                }, "repair__button");
                head.Add(_promote);
                head.Add(withdraw);
                Root.Add(head);
                hints.Attach(_promote, () => "PASA EL TRABAJO AL PRIMER PUESTO DE LA COLA: TOMA EL PRÓXIMO FOSO LIBRE.");
                hints.Attach(withdraw, () => "DEVUELVE LA UNIDAD AL PARQUE. EN COLA, SIN COSTE; EN EL FOSO CONSERVA EL CHASIS YA RECUPERADO, LA REVISIÓN QUEDA SIN HACER Y EL "
                    + "MATERIAL CONSUMIDO NO SE RECUPERA.");
                _work = Ui.Text(string.Empty, "repair__spec");
                _state = Ui.Text(string.Empty, "repair__spec");
                Root.Add(_work);
                Root.Add(_state);
                VisualElement bar = Ui.Box("repair__bar");
                _fill = Ui.Box("repair__fill");
                bar.Add(_fill);
                Root.Add(bar);
                _cost = Ui.Text(string.Empty, "repair__record");
                Root.Add(_cost);
            }

            public VisualElement Root { get; }

            public void Bind(RepairJobRow row)
            {
                Ui.SetText(_title, row.Title);
                Ui.SetText(_work, row.WorkText);
                Ui.SetText(_state, row.StateText);
                Ui.SetWidthPercent(_fill, row.Progress);
                Ui.SetText(_cost, row.CostText);
                _promote.SetEnabled(row.CanPromote);
                Ui.Toggle(Root, "repair__job--working", row.Working);
                Ui.Toggle(Root, "repair__job--short", row.Short);
            }
        }

        private sealed class UnitBlock
        {
            private readonly Label _title;
            private readonly Label _state;
            private readonly VisualElement _condition;
            private readonly VisualElement _service;
            private readonly Label _wear;
            private readonly Label _estimate;
            private readonly Button _send;

            public UnitBlock(Func<RepairUnitRow> current, RepairActions actions, HintLine hints)
            {
                Root = Ui.Box("repair__unit");
                VisualElement head = Ui.Box("repair__row");
                _title = Ui.Text(string.Empty, "repair__name");
                _state = Ui.Text(string.Empty, "repair__state");
                _send = Ui.Command("AL TALLER", () =>
                {
                    RepairUnitRow row = current();
                    if (row != null && row.CanSend) actions.Send?.Invoke(row);
                }, "repair__button");
                head.Add(_title);
                head.Add(_state);
                head.Add(_send);
                Root.Add(head);
                hints.Attach(_send, () =>
                {
                    RepairUnitRow row = current();
                    if (row == null) return string.Empty;
                    return row.CanSend
                        ? "AL TALLER: " + row.EstimateText + ". EL MATERIAL SE CONSUME AL PASAR AL FOSO."
                        : row.EstimateText + ".";
                });
                VisualElement conditionBar = Ui.Box("repair__bar");
                _condition = Ui.Box("repair__fill", "repair__fill--chassis");
                conditionBar.Add(_condition);
                Root.Add(conditionBar);
                VisualElement serviceBar = Ui.Box("repair__bar");
                _service = Ui.Box("repair__fill", "repair__fill--service");
                serviceBar.Add(_service);
                Root.Add(serviceBar);
                _wear = Ui.Text(string.Empty, "repair__spec");
                _estimate = Ui.Text(string.Empty, "repair__record");
                Root.Add(_wear);
                Root.Add(_estimate);
            }

            public VisualElement Root { get; }

            public void Bind(RepairUnitRow row)
            {
                Ui.SetText(_title, row.Title);
                Ui.SetText(_state, row.StateText);
                Ui.SetWidthPercent(_condition, row.Condition);
                Ui.SetWidthPercent(_service, row.ServiceFraction);
                Ui.SetText(_wear, row.WearText);
                Ui.SetText(_estimate, row.EstimateText);
                _send.SetEnabled(row.CanSend);
                Ui.Toggle(Root, "repair__unit--worn", row.Worn);
                Ui.Toggle(Root, "repair__unit--down", row.Down);
                Ui.Toggle(Root, "repair__unit--overdue", row.Overdue);
            }
        }
    }
}
