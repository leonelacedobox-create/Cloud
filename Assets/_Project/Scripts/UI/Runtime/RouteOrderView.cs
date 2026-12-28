using System;
using System.Collections.Generic;
using Retaguardia.Logistics.Orders;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes del panel SOSTENIMIENTO Y ÓRDENES PERMANENTES (las conecta el anfitrión).</summary>
    internal sealed class RouteOrderActions
    {
        public Action Create;

        public Action<RouteOrderRow, RouteOrderSetting, int> Configure;

        public Action<RouteOrderRow> Delete;

        public Action<int> CycleOrigin;

        public Action<int> CycleTarget;

        public Action ToggleKind;

        public Action ToggleTrigger;
    }

    /// <summary>
    /// Panel SOSTENIMIENTO Y ÓRDENES PERMANENTES de la pestaña LOGÍSTICA (0.0.33): autonomía, existencias
    /// y consumo diario de cada puesto avanzado con su demanda desatendida; órdenes permanentes de
    /// ruta con su disparo, lectura del destino, condiciones, motivo de espera y registro, cada una
    /// ajustable (SUSPENDER, DISPARO, MÍNIMO o INTERVALO, RIESGO, DE DÍA, ESCOLTA, EN MARCHA, RESERVA,
    /// PRIORIDAD, ANULAR); y el alta de órdenes eligiendo origen, destino, carga y disparo.
    /// </summary>
    internal sealed class RouteOrderView
    {
        private readonly RouteOrderModel _model;
        private readonly HintLine _hints;
        private readonly RouteOrderActions _actions;
        private readonly Label _status;
        private readonly VisualElement _outpostHost;
        private readonly Label _sustainSummary;
        private readonly Label _locked;
        private readonly VisualElement _ordersBox;
        private readonly Label _ordersStatus;
        private readonly VisualElement _orderHost;
        private readonly Label _draftOrigin;
        private readonly Label _draftTarget;
        private readonly Button _draftKind;
        private readonly Button _draftTrigger;
        private readonly Button _create;
        private readonly Label _createBlock;
        private readonly List<OutpostBlock> _outposts = new List<OutpostBlock>();
        private readonly List<OrderBlock> _orders = new List<OrderBlock>();
        private int _structure = -1;

        public RouteOrderView(RouteOrderModel model, HintLine hints, RouteOrderActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions ?? new RouteOrderActions();
            VisualElement body;
            Root = Ui.Panel("SOSTENIMIENTO Y ÓRDENES PERMANENTES", out body, "orders");
            _status = Ui.Text(string.Empty, "orders__status");
            hints.Attach(_status, () => "CADA PUESTO AVANZADO CONSUME A DIARIO MUNICIÓN, COMBUSTIBLE Y REPUESTOS DE SU DEPÓSITO. LA AUTONOMÍA ES LO QUE "
                + "DURA EL ARTÍCULO QUE ANTES SE AGOTA; SIN EXISTENCIAS, EL CONSUMO QUEDA DESATENDIDO.");
            body.Add(_status);
            _outpostHost = Ui.Box("orders__outposts");
            body.Add(_outpostHost);
            _sustainSummary = Ui.Text(string.Empty, "orders__summary");
            body.Add(_sustainSummary);

            body.Add(Ui.Text("ÓRDENES PERMANENTES DE RUTA", "orders__heading"));
            _locked = Ui.Text(string.Empty, "orders__block");
            body.Add(_locked);
            _ordersBox = Ui.Box("orders__box");
            _ordersStatus = Ui.Text(string.Empty, "orders__line");
            hints.Attach(_ordersStatus, () => "LA MESA DE MOVIMIENTOS EVALÚA CADA MINUTO LAS ÓRDENES POR PRIORIDAD Y DESPACHA LA ORDEN RÁPIDA DESDE SU ORIGEN "
                + "CUANDO VENCE Y SE CUMPLEN SUS CONDICIONES. UNA ORDEN VENCIDA 6 H SIN CUMPLIRSE DA AVISO PRIORITARIO.");
            _ordersBox.Add(_ordersStatus);
            _orderHost = Ui.Box("orders__list");
            _ordersBox.Add(_orderHost);

            VisualElement draft = Ui.Box("orders__draft");
            draft.Add(Ui.Text("NUEVA ORDEN", "orders__heading"));
            VisualElement originRow = Ui.Box("orders__row");
            originRow.Add(Ui.Command("◄", () => _actions.CycleOrigin?.Invoke(-1), "orders__step"));
            _draftOrigin = Ui.Text(string.Empty, "orders__draft-node");
            originRow.Add(_draftOrigin);
            originRow.Add(Ui.Command("►", () => _actions.CycleOrigin?.Invoke(+1), "orders__step"));
            draft.Add(originRow);
            hints.Attach(originRow, () => "ORIGEN: BASE CENTRAL O UN DEPÓSITO AVANZADO. DESDE UN DEPÓSITO SALEN SUS EXISTENCIAS Y LOS VEHÍCULOS DE SU GUARNICIÓN.");
            VisualElement targetRow = Ui.Box("orders__row");
            targetRow.Add(Ui.Command("◄", () => _actions.CycleTarget?.Invoke(-1), "orders__step"));
            _draftTarget = Ui.Text(string.Empty, "orders__draft-node");
            targetRow.Add(_draftTarget);
            targetRow.Add(Ui.Command("►", () => _actions.CycleTarget?.Invoke(+1), "orders__step"));
            draft.Add(targetRow);
            hints.Attach(targetRow, () => "DESTINO: UN PUESTO AVANZADO O UN DEPÓSITO AVANZADO DISTINTO DEL ORIGEN.");
            VisualElement kindRow = Ui.Box("orders__row");
            _draftKind = Ui.Command(string.Empty, () => _actions.ToggleKind?.Invoke(), "orders__button", "orders__button--wide");
            _draftTrigger = Ui.Command(string.Empty, () => _actions.ToggleTrigger?.Invoke(), "orders__button", "orders__button--wide");
            _create = Ui.Command("REGISTRAR ORDEN", () =>
            {
                if (_model.CanCreate) _actions.Create?.Invoke();
            }, "orders__button", "orders__button--wide");
            kindRow.Add(_draftKind);
            kindRow.Add(_draftTrigger);
            kindRow.Add(_create);
            draft.Add(kindRow);
            hints.Attach(_draftKind, () => "CARGA: PALÉS (AL PUESTO, SOLO LOS CALIBRES QUE CONSUME Y LO QUE CABE, MÁS REPUESTOS PARA 7 DÍAS) O GASÓLEO (HASTA LLENAR, SIN BAJAR DE LA RESERVA DEL ORIGEN).");
            hints.Attach(_draftTrigger, () => "DISPARO: POR EXISTENCIAS DEL DESTINO, CONTANDO LO QUE VA EN CAMINO, BAJO UN MÍNIMO (O REPUESTOS DEL PUESTO PARA MENOS DE 1 DÍA); POR SERVICIO A INTERVALO FIJO;"
                + " O, CON PALÉS A UN PUESTO, POR TIEMPO RESTANTE DE COMBATE DEL SECTOR BAJO UN MÍNIMO DE HORAS.");
            hints.Attach(_create, () => _model.CanCreate
                ? "REGISTRA LA ORDEN CON MÍNIMO DEL 40 % O SERVICIO CADA 6 H, SIN LÍMITE DE RIESGO Y UN CONVOY EN MARCHA. SE AJUSTA DESPUÉS."
                : "ALTA NO DISPONIBLE: " + _model.CreateBlock + ".");
            _createBlock = Ui.Text(string.Empty, "orders__block");
            draft.Add(_createBlock);
            _ordersBox.Add(draft);
            body.Add(_ordersBox);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Visible) return;
            Ui.SetText(_status, _model.StatusText);
            Ui.SetText(_sustainSummary, _model.SustainmentSummary);
            Ui.Toggle(Root, "orders--alert", _model.Alert);
            if (_structure != _model.StructureRevision) Rebuild();
            for (int i = 0; i < _outposts.Count && i < _model.Outposts.Count; i++) _outposts[i].Bind(_model.Outposts[i]);
            Ui.SetText(_locked, _model.LockedText);
            _locked.style.display = _model.OrdersUnlocked ? DisplayStyle.None : DisplayStyle.Flex;
            _ordersBox.style.display = _model.OrdersUnlocked ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.OrdersUnlocked) return;
            Ui.SetText(_ordersStatus, _model.OrdersStatusText);
            for (int i = 0; i < _orders.Count && i < _model.Orders.Count; i++) _orders[i].Bind(_model.Orders[i]);
            Ui.SetText(_draftOrigin, _model.DraftOriginText);
            Ui.SetText(_draftTarget, _model.DraftTargetText);
            _draftKind.text = _model.DraftKindText;
            _draftTrigger.text = _model.DraftTriggerText;
            _create.SetEnabled(_model.CanCreate);
            Ui.SetText(_createBlock, _model.CreateBlock);
            _createBlock.style.display = _model.CanCreate ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private void Rebuild()
        {
            _structure = _model.StructureRevision;
            _outpostHost.Clear();
            _outposts.Clear();
            for (int i = 0; i < _model.Outposts.Count; i++)
            {
                var block = new OutpostBlock();
                _outposts.Add(block);
                _outpostHost.Add(block.Root);
            }

            _orderHost.Clear();
            _orders.Clear();
            for (int i = 0; i < _model.Orders.Count; i++)
            {
                int index = i;
                var block = new OrderBlock(() => index < _model.Orders.Count ? _model.Orders[index] : null, _actions, _hints);
                _orders.Add(block);
                _orderHost.Add(block.Root);
            }
        }

        private sealed class OutpostBlock
        {
            private readonly Label _name;
            private readonly Label _autonomy;
            private readonly VisualElement _fill;
            private readonly Label _lines;
            private readonly Label _daily;
            private readonly Label _unmet;
            private readonly Label _orders;

            public OutpostBlock()
            {
                Root = Ui.Box("orders__outpost");
                VisualElement head = Ui.Box("orders__row");
                _name = Ui.Text(string.Empty, "orders__name");
                _autonomy = Ui.Text(string.Empty, "orders__autonomy");
                head.Add(_name);
                head.Add(_autonomy);
                Root.Add(head);
                VisualElement bar = Ui.Box("orders__bar");
                _fill = Ui.Box("orders__fill");
                bar.Add(_fill);
                Root.Add(bar);
                _lines = Ui.Text(string.Empty, "orders__spec");
                _daily = Ui.Text(string.Empty, "orders__record");
                _unmet = Ui.Text(string.Empty, "orders__block");
                _orders = Ui.Text(string.Empty, "orders__record");
                Root.Add(_lines);
                Root.Add(_daily);
                Root.Add(_unmet);
                Root.Add(_orders);
            }

            public VisualElement Root { get; }

            public void Bind(SustainmentRow row)
            {
                Ui.SetText(_name, row.Name);
                Ui.SetText(_autonomy, row.AutonomyText);
                Ui.SetWidthPercent(_fill, row.Fill);
                Ui.SetText(_lines, row.LinesText);
                Ui.SetText(_daily, row.DailyText);
                Ui.SetText(_unmet, row.UnmetText);
                _unmet.style.display = row.UnmetText.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
                Ui.SetText(_orders, row.OrdersText);
                Ui.Toggle(Root, "orders__outpost--low", row.Low && !row.Dry);
                Ui.Toggle(Root, "orders__outpost--dry", row.Dry);
            }
        }

        private sealed class OrderBlock
        {
            private readonly Label _title;
            private readonly Label _route;
            private readonly Label _hold;
            private readonly Button _active;
            private readonly Button _up;
            private readonly Button _down;
            private readonly Label _trigger;
            private readonly Button _triggerKind;
            private readonly VisualElement _fill;
            private readonly VisualElement _mark;
            private readonly Label _gauge;
            private readonly Label _conditions;
            private readonly Button _day;
            private readonly Button _escort;
            private readonly Label _load;
            private readonly VisualElement _reserve;
            private readonly Label _record;

            public OrderBlock(Func<RouteOrderRow> current, RouteOrderActions actions, HintLine hints)
            {
                Action<RouteOrderSetting, int> configure = (setting, steps) =>
                {
                    RouteOrderRow row = current();
                    if (row != null && actions.Configure != null) actions.Configure(row, setting, steps);
                };

                Root = Ui.Box("orders__order");
                VisualElement head = Ui.Box("orders__row");
                _title = Ui.Text(string.Empty, "orders__title");
                _route = Ui.Text(string.Empty, "orders__route");
                _hold = Ui.Text(string.Empty, "orders__hold");
                head.Add(_title);
                head.Add(_route);
                head.Add(_hold);
                _active = Ui.Command(string.Empty, () => configure(RouteOrderSetting.Active, 1), "orders__button");
                _up = Ui.Command("▲", () => configure(RouteOrderSetting.Priority, 1), "orders__step");
                _down = Ui.Command("▼", () => configure(RouteOrderSetting.Priority, -1), "orders__step");
                head.Add(_active);
                head.Add(_up);
                head.Add(_down);
                head.Add(Ui.Command("ANULAR", () =>
                {
                    RouteOrderRow row = current();
                    if (row != null && actions.Delete != null) actions.Delete(row);
                }, "orders__button"));
                Root.Add(head);
                hints.Attach(_up, () => "PRIORIDAD: LAS ÓRDENES SE EVALÚAN EN ORDEN; LA PRIMERA TOMA ANTES LOS VEHÍCULOS Y LAS EXISTENCIAS DEL ORIGEN.");

                VisualElement trigger = Ui.Box("orders__row");
                _triggerKind = Ui.Command("DISPARO", () => configure(RouteOrderSetting.Trigger, 1), "orders__button");
                trigger.Add(_triggerKind);
                trigger.Add(Ui.Command("−", () =>
                {
                    RouteOrderRow row = current();
                    if (row != null) configure(row.IsInterval ? RouteOrderSetting.Interval : row.IsCombat ? RouteOrderSetting.CombatHours : RouteOrderSetting.Threshold, -1);
                }, "orders__step"));
                trigger.Add(Ui.Command("+", () =>
                {
                    RouteOrderRow row = current();
                    if (row != null) configure(row.IsInterval ? RouteOrderSetting.Interval : row.IsCombat ? RouteOrderSetting.CombatHours : RouteOrderSetting.Threshold, +1);
                }, "orders__step"));
                _trigger = Ui.Text(string.Empty, "orders__trigger");
                trigger.Add(_trigger);
                Root.Add(trigger);
                hints.Attach(_triggerKind, () => "DISPARO: ALTERNA ENTRE EXISTENCIAS BAJO MÍNIMO (PASOS DEL 10 %), SERVICIO A INTERVALO (1 A 48 H) Y, CON PALÉS A UN PUESTO, TIEMPO RESTANTE DE COMBATE"
                    + " DEL SECTOR (6 A 72 H, PASOS DE 6 H).");

                VisualElement bar = Ui.Box("orders__bar");
                _fill = Ui.Box("orders__fill");
                _mark = Ui.Box("orders__mark");
                bar.Add(_fill);
                bar.Add(_mark);
                Root.Add(bar);
                _gauge = Ui.Text(string.Empty, "orders__spec");
                Root.Add(_gauge);

                VisualElement conditions = Ui.Box("orders__row");
                conditions.Add(Ui.Text("RIESGO", "orders__label"));
                conditions.Add(Ui.Command("−", () => configure(RouteOrderSetting.MaxRisk, -1), "orders__step"));
                conditions.Add(Ui.Command("+", () => configure(RouteOrderSetting.MaxRisk, +1), "orders__step"));
                conditions.Add(Ui.Text("EN MARCHA", "orders__label"));
                conditions.Add(Ui.Command("−", () => configure(RouteOrderSetting.MaxInFlight, -1), "orders__step"));
                conditions.Add(Ui.Command("+", () => configure(RouteOrderSetting.MaxInFlight, +1), "orders__step"));
                _day = Ui.Command("SOLO DE DÍA", () => configure(RouteOrderSetting.DaylightOnly, 1), "orders__button");
                _escort = Ui.Command("CON ESCOLTA", () => configure(RouteOrderSetting.RequireEscort, 1), "orders__button");
                conditions.Add(_day);
                conditions.Add(_escort);
                Root.Add(conditions);
                hints.Attach(conditions, () => "CONDICIONES: RIESGO DE CONTACTO MÁXIMO DE IDA Y VUELTA (PASOS DEL 5 %, 0 SIN LÍMITE), CONVOYES DE LA ORDEN EN MARCHA A LA VEZ, "
                    + "SALIDA SOLO DE DÍA Y SALIDA SOLO CON UNA ESCOLTA LISTA EN EL ORIGEN.");
                _conditions = Ui.Text(string.Empty, "orders__spec");
                Root.Add(_conditions);

                VisualElement load = Ui.Box("orders__row");
                _load = Ui.Text(string.Empty, "orders__load");
                load.Add(_load);
                _reserve = Ui.Box("orders__row");
                _reserve.Add(Ui.Text("RESERVA", "orders__label"));
                _reserve.Add(Ui.Command("−", () => configure(RouteOrderSetting.Reserve, -1), "orders__step"));
                _reserve.Add(Ui.Command("+", () => configure(RouteOrderSetting.Reserve, +1), "orders__step"));
                load.Add(_reserve);
                Root.Add(load);
                hints.Attach(_reserve, () => "RESERVA: LITROS QUE LA CISTERNA DEJA EN EL ORIGEN (PASOS DE 250 L). UN DEPÓSITO GUARDA ADEMÁS LOS TANQUES DE SU GUARNICIÓN.");
                _record = Ui.Text(string.Empty, "orders__record");
                Root.Add(_record);
            }

            public VisualElement Root { get; }

            public void Bind(RouteOrderRow row)
            {
                if (row == null) return;
                Ui.SetText(_title, row.Title);
                Ui.SetText(_route, row.RouteText + " · " + row.PriorityText);
                Ui.SetText(_hold, row.HoldText);
                _active.text = row.Active ? "SUSPENDER" : "REANUDAR";
                _up.SetEnabled(row.CanRaise);
                _down.SetEnabled(row.CanLower);
                Ui.SetText(_trigger, row.TriggerText);
                Ui.SetWidthPercent(_fill, row.Fill);
                _mark.style.display = row.IsInterval || row.IsCombat ? DisplayStyle.None : DisplayStyle.Flex;
                _mark.style.left = new Length((float)(Math.Max(0, Math.Min(1, row.Threshold)) * 100), LengthUnit.Percent);
                Ui.SetText(_gauge, row.GaugeText);
                Ui.SetText(_conditions, row.ConditionsText);
                Ui.Toggle(_day, "orders__button--on", row.DaylightOnly);
                Ui.Toggle(_escort, "orders__button--on", row.RequireEscort);
                Ui.SetText(_load, row.LoadText);
                _reserve.style.display = row.IsFuel ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.SetText(_record, row.RecordText);
                Ui.Toggle(Root, "orders__order--off", !row.Active);
                Ui.Toggle(Root, "orders__order--blocked", row.Blocked && !row.Escalated);
                Ui.Toggle(Root, "orders__order--escalated", row.Escalated);
            }
        }
    }
}
