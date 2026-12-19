using System;
using System.Collections.Generic;
using Retaguardia.Industry.Workshop;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes del panel de taller.</summary>
    internal sealed class WorkshopActions
    {
        /// <summary>Revisión o reparación de un activo por su clave.</summary>
        public Action<string> Service;

        /// <summary>Programación automática del jefe de taller.</summary>
        public Action<bool> SetAuto;
    }

    /// <summary>
    /// TALLER Y SERVICIO TÉCNICO en la pestaña INDUSTRIA (0.0.23): existencias de componentes,
    /// producción del taller de fabricación frente a la demanda de las revisiones, programación
    /// automática y ficha de cada grupo electrógeno y vehículo con su orden de revisión.
    /// </summary>
    internal sealed class WorkshopView
    {
        private readonly WorkshopModel _model;
        private readonly WorkshopActions _actions;
        private readonly HintLine _hints;
        private readonly Label _stock;
        private readonly Label _lines;
        private readonly Label _demand;
        private readonly Label _summary;
        private readonly Label _autoText;
        private readonly Button _auto;
        private readonly VisualElement _orders;
        private readonly VisualElement _rowsHost;
        private readonly List<ServiceRowView> _rows = new List<ServiceRowView>();

        public WorkshopView(WorkshopModel model, HintLine hints, WorkshopActions actions)
        {
            _model = model;
            _actions = actions;
            _hints = hints;
            VisualElement body;
            Root = Ui.Panel("TALLER Y SERVICIO TÉCNICO", out body, "workshop");
            _stock = Ui.Text(string.Empty, "workshop__stock");
            body.Add(_stock);
            _lines = Ui.Text(string.Empty, "workshop__lines");
            body.Add(_lines);
            _demand = Ui.Text(string.Empty, "workshop__demand");
            body.Add(_demand);
            hints.Attach(_demand, () => "DEMANDA: MATERIAL POR HORA DE LAS REVISIONES CON LOS GRUPOS EN MARCHA Y LAS SALIDAS DE FLOTA CADA 8 H. RODAMIENTOS Y FILTROS SOLO SALEN DEL TALLER DE FABRICACIÓN.");
            _summary = Ui.Text(string.Empty, "workshop__summary");
            body.Add(_summary);

            _orders = Ui.Box("actions", "workshop__orders");
            _auto = Ui.Command("PROGRAMACIÓN AUTOMÁTICA", () => _actions.SetAuto(!_model.Auto), "workshop__auto");
            _auto.style.marginLeft = 0;
            _orders.Add(_auto);
            hints.Attach(_auto, () => "EL JEFE DE TALLER METE EN REVISIÓN CADA ACTIVO AL 90 % DE SU INTERVALO SI HAY MATERIAL, CON UN SOLO GRUPO PARADO CADA VEZ. REVISIÓN VENCIDA: MÁS CONSUMO DE GASÓLEO; A 1.5 INTERVALOS, AVERÍA Y REPARACIÓN CON EL DOBLE DE MATERIAL.");
            _autoText = Ui.Text(string.Empty, "workshop__auto-text");
            _orders.Add(_autoText);
            body.Add(_orders);
            _rowsHost = Ui.Box("workshop__assets");
            body.Add(_rowsHost);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Visible) return;
            Ui.SetText(_stock, _model.StockText);
            Ui.SetText(_lines, _model.LinesText);
            Ui.SetText(_demand, _model.DemandText);
            Ui.Toggle(_demand, "workshop__demand--deficit", _model.Deficit);
            Ui.SetText(_summary, _model.SummaryText);
            Ui.SetText(_autoText, _model.AutoText);
            _auto.style.display = _model.Active ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.Toggle(_auto, "workshop__auto--on", _model.Auto);
            Ui.Toggle(Root, "workshop--alert", _model.Alert);

            IReadOnlyList<ServiceRow> rows = _model.Rows;
            while (_rows.Count < rows.Count)
            {
                var row = new ServiceRowView(_actions, _hints);
                _rows.Add(row);
                _rowsHost.Add(row.Root);
            }

            for (int i = 0; i < _rows.Count; i++)
            {
                bool visible = i < rows.Count;
                _rows[i].Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible) _rows[i].Bind(rows[i]);
            }
        }

        private sealed class ServiceRowView
        {
            private readonly Label _callsign;
            private readonly Label _name;
            private readonly VisualElement _fill;
            private readonly Label _usage;
            private readonly Label _state;
            private readonly Label _cost;
            private readonly Button _service;
            private ServiceRow _row;

            public ServiceRowView(WorkshopActions actions, HintLine hints)
            {
                Root = Ui.Box("workshop__asset");
                VisualElement head = Ui.Box("workshop__asset-head");
                _callsign = Ui.Text(string.Empty, "workshop__asset-callsign");
                head.Add(_callsign);
                _name = Ui.Text(string.Empty, "workshop__asset-name");
                head.Add(_name);
                Root.Add(head);
                VisualElement bar = Ui.Box("workshop__bar");
                _fill = Ui.Box("workshop__fill");
                bar.Add(_fill);
                bar.Add(Ui.Box("workshop__due-mark"));
                Root.Add(bar);
                _usage = Ui.Text(string.Empty, "workshop__asset-usage");
                Root.Add(_usage);
                _state = Ui.Text(string.Empty, "workshop__asset-state");
                Root.Add(_state);
                VisualElement foot = Ui.Box("actions", "workshop__asset-foot");
                _cost = Ui.Text(string.Empty, "workshop__asset-cost");
                foot.Add(_cost);
                _service = Ui.Command("REVISAR", () =>
                {
                    if (_row != null) actions.Service(_row.Key);
                }, "workshop__service");
                foot.Add(_service);
                hints.Attach(_service, () => _row == null ? string.Empty
                    : _row.ActionText + " " + _row.Callsign + " POR ORDEN DEL MANDO: CONSUME EL MATERIAL INDICADO Y PONE EL CONTADOR A CERO."
                      + (_row.Affordable ? string.Empty : " FALTA MATERIAL EN ALMACÉN."));
                Root.Add(foot);
            }

            public VisualElement Root { get; }

            public void Bind(ServiceRow row)
            {
                _row = row;
                Ui.SetText(_callsign, row.Callsign);
                Ui.SetText(_name, row.Name);
                Ui.SetWidthPercent(_fill, row.Wear);
                Ui.SetText(_usage, row.UsageText);
                Ui.SetText(_state, row.StateText);
                Ui.SetText(_cost, row.CostText);
                if (_service.text != row.ActionText) _service.text = row.ActionText;
                _service.style.display = row.CanService ? DisplayStyle.Flex : DisplayStyle.None;
                _service.SetEnabled(row.Affordable);
                Ui.Toggle(Root, "workshop__asset--alert", row.Alert);
                Ui.Toggle(Root, "workshop__asset--due", row.Condition == ServiceCondition.Due);
                Ui.Toggle(Root, "workshop__asset--service", row.Condition == ServiceCondition.InService);
                Ui.Toggle(Root, "workshop__asset--broken", row.Condition == ServiceCondition.Broken);
            }
        }
    }
}
