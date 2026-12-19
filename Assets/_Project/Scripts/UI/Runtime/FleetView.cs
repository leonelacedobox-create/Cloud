using System;
using System.Collections.Generic;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Panel PARQUE MÓVIL de la pestaña LOGÍSTICA (0.0.27): plazas, naves y surtidor; repostaje y
    /// capacidad lista; unidades con depósito, chasis y orden de BAJA; tipos de vehículo con su
    /// orden de ALTA (o el motivo del bloqueo); cola de altas con progreso y CANCELAR. Desde la
    /// 0.0.31, dotación de munición de las unidades con perfil de escolta.
    /// </summary>
    internal sealed class FleetView
    {
        private readonly FleetModel _model;
        private readonly HintLine _hints;
        private readonly Action<FleetTypeRow> _order;
        private readonly Action<FleetOrderRow> _cancel;
        private readonly Action<FleetUnitRow> _decommission;
        private readonly Label _status;
        private readonly Label _fuel;
        private readonly Label _lift;
        private readonly Label _attached;
        private readonly Label _summary;
        private readonly Label _ordersHeading;
        private readonly VisualElement _unitsHost;
        private readonly VisualElement _ordersHost;
        private readonly VisualElement _typesHost;
        private readonly List<UnitLine> _units = new List<UnitLine>();
        private readonly List<OrderLine> _orders = new List<OrderLine>();
        private readonly List<TypeLine> _types = new List<TypeLine>();
        private int _structure = -1;

        public FleetView(FleetModel model, HintLine hints, Action<FleetTypeRow> order, Action<FleetOrderRow> cancel, Action<FleetUnitRow> decommission)
        {
            _model = model;
            _hints = hints;
            _order = order;
            _cancel = cancel;
            _decommission = decommission;
            VisualElement body;
            Root = Ui.Panel("PARQUE MÓVIL", out body, "fleet");
            _status = Ui.Text(string.Empty, "fleet__status");
            hints.Attach(_status, () => "PLAZAS: VEHÍCULOS EN SERVICIO MÁS ALTAS EN PREPARACIÓN. CADA NAVE MONTA UN ALTA A LA VEZ, POR ORDEN DE LLEGADA.");
            body.Add(_status);
            _fuel = Ui.Text(string.Empty, "fleet__line");
            hints.Attach(_fuel, () => "EL SURTIDOR REPOSTA PRIMERO A LAS UNIDADES CON EL DEPÓSITO MÁS BAJO. UNA UNIDAD SALE CON EL DEPÓSITO AL 50 % O MÁS.");
            body.Add(_fuel);
            _lift = Ui.Text(string.Empty, "fleet__line");
            body.Add(_lift);

            body.Add(Ui.Text("UNIDADES", "fleet__heading"));
            _unitsHost = Ui.Box("fleet__units");
            body.Add(_unitsHost);
            _ordersHeading = Ui.Text("ALTAS EN PREPARACIÓN", "fleet__heading");
            body.Add(_ordersHeading);
            _ordersHost = Ui.Box("fleet__orders");
            body.Add(_ordersHost);
            body.Add(Ui.Text("ALTA DE VEHÍCULOS", "fleet__heading"));
            _typesHost = Ui.Box("fleet__types");
            body.Add(_typesHost);
            _attached = Ui.Text(string.Empty, "fleet__attached");
            body.Add(_attached);
            _summary = Ui.Text(string.Empty, "fleet__summary");
            body.Add(_summary);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Visible) return;
            Ui.SetText(_status, _model.StatusText);
            Ui.SetText(_fuel, _model.FuelText);
            Ui.SetText(_lift, _model.LiftText);
            Ui.SetText(_attached, _model.AttachedText);
            _attached.style.display = string.IsNullOrEmpty(_model.AttachedText) ? DisplayStyle.None : DisplayStyle.Flex;
            Ui.SetText(_summary, _model.SummaryText);
            Ui.Toggle(Root, "fleet--alert", _model.Alert);
            if (_structure != _model.StructureRevision) Rebuild();
            bool anyOrder = _model.Orders.Count > 0;
            _ordersHeading.style.display = anyOrder ? DisplayStyle.Flex : DisplayStyle.None;
            _ordersHost.style.display = anyOrder ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _units.Count && i < _model.Units.Count; i++) _units[i].Bind(_model.Units[i]);
            for (int i = 0; i < _orders.Count && i < _model.Orders.Count; i++) _orders[i].Bind(_model.Orders[i]);
            for (int i = 0; i < _types.Count && i < _model.Types.Count; i++) _types[i].Bind(_model.Types[i]);
        }

        private void Rebuild()
        {
            _structure = _model.StructureRevision;
            _unitsHost.Clear();
            _units.Clear();
            for (int i = 0; i < _model.Units.Count; i++)
            {
                int index = i;
                var line = new UnitLine(() => index < _model.Units.Count ? _model.Units[index] : null, _decommission, _hints);
                _units.Add(line);
                _unitsHost.Add(line.Root);
            }

            _ordersHost.Clear();
            _orders.Clear();
            for (int i = 0; i < _model.Orders.Count; i++)
            {
                int index = i;
                var line = new OrderLine(() => index < _model.Orders.Count ? _model.Orders[index] : null, _cancel, _hints);
                _orders.Add(line);
                _ordersHost.Add(line.Root);
            }

            _typesHost.Clear();
            _types.Clear();
            for (int i = 0; i < _model.Types.Count; i++)
            {
                int index = i;
                var line = new TypeLine(() => index < _model.Types.Count ? _model.Types[index] : null, _order, _hints);
                _types.Add(line);
                _typesHost.Add(line.Root);
            }
        }

        private sealed class UnitLine
        {
            private readonly Label _callsign;
            private readonly Label _type;
            private readonly Label _status;
            private readonly VisualElement _fuelFill;
            private readonly Label _fuel;
            private readonly Label _record;
            private readonly VisualElement _ammoRow;
            private readonly VisualElement _ammoFill;
            private readonly Label _ammo;
            private readonly Button _decommission;

            public UnitLine(Func<FleetUnitRow> current, Action<FleetUnitRow> decommission, HintLine hints)
            {
                Root = Ui.Box("fleet__unit");
                VisualElement head = Ui.Box("fleet__unit-head");
                _callsign = Ui.Text(string.Empty, "fleet__unit-callsign");
                _type = Ui.Text(string.Empty, "fleet__unit-type");
                _status = Ui.Text(string.Empty, "fleet__unit-status");
                head.Add(_callsign);
                head.Add(_type);
                head.Add(_status);
                _decommission = Ui.Command("BAJA", () =>
                {
                    FleetUnitRow row = current();
                    if (row != null && row.CanDecommission) decommission(row);
                }, "fleet__button");
                head.Add(_decommission);
                Root.Add(head);
                VisualElement foot = Ui.Box("fleet__unit-foot");
                VisualElement bar = Ui.Box("fleet__bar");
                _fuelFill = Ui.Box("fleet__fill");
                bar.Add(_fuelFill);
                foot.Add(bar);
                _fuel = Ui.Text(string.Empty, "fleet__unit-fuel");
                _record = Ui.Text(string.Empty, "fleet__unit-record");
                foot.Add(_fuel);
                foot.Add(_record);
                Root.Add(foot);
                _ammoRow = Ui.Box("fleet__unit-foot", "fleet__unit-ammo-row");
                VisualElement ammoBar = Ui.Box("fleet__bar");
                _ammoFill = Ui.Box("fleet__fill", "fleet__fill--ammo");
                ammoBar.Add(_ammoFill);
                _ammoRow.Add(ammoBar);
                _ammo = Ui.Text(string.Empty, "fleet__unit-ammo");
                _ammoRow.Add(_ammo);
                Root.Add(_ammoRow);
                hints.Attach(_ammo, () => "LA ESCOLTA SALE CON AL MENOS EL " + (FleetState.ReadyAmmoFraction * 100).ToString("0") + " % DE SU DOTACIÓN. EN EL PARQUE CARGA "
                    + FleetState.RearmBoxesPerMinute.ToString("0") + " CAJAS POR MINUTO DE LAS EXISTENCIAS DE BASE CENTRAL; EN CADA COMBATE GASTA SEGÚN LA INTENSIDAD DEL ATAQUE.");
                hints.Attach(_decommission, () =>
                {
                    FleetUnitRow row = current();
                    if (row == null) return string.Empty;
                    return row.CanDecommission
                        ? "BAJA: LA UNIDAD SE DESGUAZA Y LIBERA SU PLAZA. " + row.SalvageText + "."
                        : "BAJA NO DISPONIBLE: LA UNIDAD NO ESTÁ EN EL PARQUE.";
                });
            }

            public VisualElement Root { get; }

            public void Bind(FleetUnitRow row)
            {
                Ui.SetText(_callsign, row.Callsign);
                Ui.SetText(_type, row.TypeName);
                Ui.SetText(_status, row.StatusText);
                Ui.SetText(_fuel, row.FuelText);
                Ui.SetText(_record, row.RecordText);
                Ui.SetWidthPercent(_fuelFill, row.FuelFill);
                _ammoRow.style.display = row.Escort ? DisplayStyle.Flex : DisplayStyle.None;
                if (row.Escort)
                {
                    Ui.SetText(_ammo, row.AmmoText);
                    Ui.SetWidthPercent(_ammoFill, row.AmmoFill);
                    Ui.Toggle(_ammoRow, "fleet__unit-ammo-row--low", row.AmmoLow);
                }
                _decommission.SetEnabled(row.CanDecommission);
                Ui.Toggle(Root, "fleet__unit--ready", row.Ready && !row.Refueling);
                Ui.Toggle(Root, "fleet__unit--refueling", row.Refueling);
                Ui.Toggle(Root, "fleet__unit--assigned", row.Assigned);
                Ui.Toggle(Root, "fleet__unit--unserviceable", row.Unserviceable);
            }
        }

        private sealed class OrderLine
        {
            private readonly Label _name;
            private readonly VisualElement _fill;
            private readonly Label _text;

            public OrderLine(Func<FleetOrderRow> current, Action<FleetOrderRow> cancel, HintLine hints)
            {
                Root = Ui.Box("fleet__order");
                _name = Ui.Text(string.Empty, "fleet__order-name");
                Root.Add(_name);
                VisualElement bar = Ui.Box("fleet__bar");
                _fill = Ui.Box("fleet__fill");
                bar.Add(_fill);
                Root.Add(bar);
                _text = Ui.Text(string.Empty, "fleet__order-text");
                Root.Add(_text);
                Button button = Ui.Command("CANCELAR", () =>
                {
                    FleetOrderRow row = current();
                    if (row != null) cancel(row);
                }, "fleet__button");
                Root.Add(button);
                hints.Attach(button, () =>
                {
                    FleetOrderRow row = current();
                    return row == null ? string.Empty : "CANCELAR ALTA: LIBERA LA PLAZA. " + row.RefundText + ".";
                });
            }

            public VisualElement Root { get; }

            public void Bind(FleetOrderRow row)
            {
                Ui.SetText(_name, "N.º " + row.Ticket + " " + row.Name);
                Ui.SetText(_text, row.Text);
                Ui.SetWidthPercent(_fill, row.Progress);
                Ui.Toggle(Root, "fleet__order--waiting", !row.InBay);
            }
        }

        private sealed class TypeLine
        {
            private readonly Label _name;
            private readonly Label _count;
            private readonly Label _spec;
            private readonly Label _cost;
            private readonly Label _block;
            private readonly Button _order;

            public TypeLine(Func<FleetTypeRow> current, Action<FleetTypeRow> order, HintLine hints)
            {
                Root = Ui.Box("fleet__type");
                VisualElement head = Ui.Box("fleet__type-head");
                _name = Ui.Text(string.Empty, "fleet__type-name");
                _count = Ui.Text(string.Empty, "fleet__type-count");
                head.Add(_name);
                head.Add(_count);
                _order = Ui.Command("ALTA", () =>
                {
                    FleetTypeRow row = current();
                    if (row != null && row.CanOrder) order(row);
                }, "fleet__button");
                head.Add(_order);
                Root.Add(head);
                _spec = Ui.Text(string.Empty, "fleet__type-spec");
                _cost = Ui.Text(string.Empty, "fleet__type-cost");
                _block = Ui.Text(string.Empty, "fleet__type-block");
                Root.Add(_spec);
                Root.Add(_cost);
                Root.Add(_block);
                hints.Attach(Root, () =>
                {
                    FleetTypeRow row = current();
                    return row == null ? string.Empty : row.Name + ": " + row.Description.ToUpperInvariant();
                });
            }

            public VisualElement Root { get; }

            public void Bind(FleetTypeRow row)
            {
                Ui.SetText(_name, row.Code + " · " + row.Name);
                Ui.SetText(_count, row.CountText);
                Ui.SetText(_spec, row.SpecText);
                Ui.SetText(_cost, row.CostText);
                Ui.SetText(_block, row.BlockText);
                _block.style.display = row.BlockText.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
                _order.SetEnabled(row.CanOrder);
                Ui.Toggle(Root, "fleet__type--locked", !row.Authorized);
            }
        }
    }
}
