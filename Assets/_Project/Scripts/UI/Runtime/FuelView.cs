using System;
using System.Collections.Generic;
using Retaguardia.Industry.Fuel;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes del panel de combustible.</summary>
    internal sealed class FuelActions
    {
        /// <summary>Reserva de flota ±20 L (dirección −1 / +1).</summary>
        public Action<int> StepReserve;

        /// <summary>Régimen de los grupos: (régimen, automático).</summary>
        public Action<FuelRegime, bool> SetRegime;
    }

    /// <summary>
    /// COMBUSTIBLE Y RACIONAMIENTO en la pestaña INDUSTRIA (0.0.22): parque de combustibles con la
    /// marca de reserva, balance de la última hora, autonomía, régimen de los grupos, refinería
    /// de diésel y servicios del parque móvil.
    /// </summary>
    internal sealed class FuelView
    {
        private static readonly FuelRegime[] Regimes = { FuelRegime.Free, FuelRegime.Rationed, FuelRegime.Minimum };

        private readonly FuelModel _model;
        private readonly Label _stock;
        private readonly VisualElement _fuelFill;
        private readonly VisualElement _reserveMark;
        private readonly Label _balance;
        private readonly Label _autonomy;
        private readonly Label _regime;
        private readonly Label _reserve;
        private readonly Label _refinery;
        private readonly Label _perimeter;
        private readonly VisualElement _orders;
        private readonly Button _auto;
        private readonly Button[] _regimeButtons = new Button[3];
        private readonly VisualElement _rowsHost;
        private readonly List<DutyRowView> _rows = new List<DutyRowView>();

        public FuelView(FuelModel model, HintLine hints, FuelActions actions)
        {
            _model = model;
            VisualElement body;
            Root = Ui.Panel("COMBUSTIBLE Y RACIONAMIENTO", out body, "fuel");
            _stock = Ui.Text(string.Empty, "fuel__stock");
            body.Add(_stock);
            VisualElement bar = Ui.Box("fuel__bar");
            _fuelFill = Ui.Box("fuel__fill");
            _reserveMark = Ui.Box("fuel__reserve-mark");
            bar.Add(_fuelFill);
            bar.Add(_reserveMark);
            body.Add(bar);
            _balance = Ui.Text(string.Empty, "fuel__balance");
            body.Add(_balance);
            _autonomy = Ui.Text(string.Empty, "fuel__autonomy");
            body.Add(_autonomy);
            _regime = Ui.Text(string.Empty, "fuel__regime");
            body.Add(_regime);
            _reserve = Ui.Text(string.Empty, "fuel__reserve");
            body.Add(_reserve);

            _orders = Ui.Box("actions", "fuel__orders");
            _auto = Ui.Command("AUTO", () => actions.SetRegime(_model.Regime, true), "fuel__regime-button");
            _auto.style.marginLeft = 0;
            _orders.Add(_auto);
            hints.Attach(_auto, () => "AUTOMÁTICO: EL JEFE DE COMBUSTIBLES RACIONA BAJO 8 H DE AUTONOMÍA Y PASA A MÍNIMO BAJO 3 H; LEVANTA EL RACIONAMIENTO AL RECUPERAR 16 H Y 6 H.");
            for (int i = 0; i < Regimes.Length; i++)
            {
                FuelRegime regime = Regimes[i];
                Button b = Ui.Command(FuelState.Label(regime), () => actions.SetRegime(regime, false), "fuel__regime-button");
                _regimeButtons[i] = b;
                _orders.Add(b);
                hints.Attach(b, () => "RÉGIMEN " + FuelState.Label(regime) + " POR ORDEN: " + FuelState.Scope(regime) + ". DESACTIVA EL MODO AUTOMÁTICO.");
            }

            Button less = Ui.Command("RESERVA −20 L", () => actions.StepReserve(-1), "fuel__reserve-button");
            Button more = Ui.Command("RESERVA +20 L", () => actions.StepReserve(1), "fuel__reserve-button");
            _orders.Add(less);
            _orders.Add(more);
            hints.Attach(less, () => "RESERVA DE FLOTA: GASÓLEO QUE LOS GRUPOS NO PUEDEN QUEMAR. ASEGURA LAS SALIDAS DE ENLACE Y DE RECOGIDA DE VAINAS.");
            hints.Attach(more, () => "RESERVA DE FLOTA: GASÓLEO QUE LOS GRUPOS NO PUEDEN QUEMAR. ASEGURA LAS SALIDAS DE ENLACE Y DE RECOGIDA DE VAINAS.");
            body.Add(_orders);

            _refinery = Ui.Text(string.Empty, "fuel__refinery");
            body.Add(_refinery);
            _perimeter = Ui.Text(string.Empty, "fuel__perimeter");
            body.Add(_perimeter);
            hints.Attach(_perimeter, () => "TRASVASE: LAS CUADRILLAS RECUPERAN GASÓLEO DE VEHÍCULOS ABANDONADOS. A PARTIR DE 600 L EL PERÍMETRO SE AGOTA Y EL RENDIMIENTO CAE HASTA EL 20 %.");
            _rowsHost = Ui.Box("fuel__duties");
            body.Add(_rowsHost);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Visible) return;
            Ui.SetText(_stock, _model.StockText);
            Ui.SetWidthPercent(_fuelFill, _model.FuelFill);
            Ui.SetWidthPercent(_reserveMark, _model.ReserveFill);
            _reserveMark.style.display = _model.Active && _model.ReserveFill > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_balance, _model.BalanceText);
            Ui.Toggle(_balance, "fuel__balance--draining", _model.Draining);
            Ui.SetText(_autonomy, _model.AutonomyText);
            Ui.SetText(_regime, _model.RegimeText);
            Ui.SetText(_reserve, _model.ReserveText);
            Ui.SetText(_refinery, _model.RefineryText);
            Ui.SetText(_perimeter, _model.PerimeterText);
            Ui.Toggle(_perimeter, "fuel__perimeter--low", _model.PerimeterLow);
            _orders.style.display = _model.Active ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.Toggle(_auto, "fuel__regime-button--on", _model.Auto);
            for (int i = 0; i < Regimes.Length; i++)
            {
                Ui.Toggle(_regimeButtons[i], "fuel__regime-button--on", !_model.Auto && _model.Regime == Regimes[i]);
                Ui.Toggle(_regimeButtons[i], "fuel__regime-button--current", _model.Auto && _model.Regime == Regimes[i]);
            }

            Ui.Toggle(Root, "fuel--alert", _model.Alert);
            Ui.Toggle(Root, "fuel--rationed", _model.Active && _model.Regime != FuelRegime.Free);

            IReadOnlyList<DutyRow> rows = _model.Duties;
            while (_rows.Count < rows.Count)
            {
                var row = new DutyRowView();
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

        private sealed class DutyRowView
        {
            private readonly Label _name;
            private readonly Label _vehicle;
            private readonly Label _next;
            private readonly Label _stats;

            public DutyRowView()
            {
                Root = Ui.Box("fuel__duty");
                _name = Ui.Text(string.Empty, "fuel__duty-name");
                Root.Add(_name);
                _vehicle = Ui.Text(string.Empty, "fuel__duty-vehicle");
                Root.Add(_vehicle);
                _next = Ui.Text(string.Empty, "fuel__duty-next");
                Root.Add(_next);
                _stats = Ui.Text(string.Empty, "fuel__duty-stats");
                Root.Add(_stats);
            }

            public VisualElement Root { get; }

            public void Bind(DutyRow row)
            {
                Ui.SetText(_name, row.Name);
                Ui.SetText(_vehicle, row.VehicleText);
                Ui.SetText(_next, row.NextText);
                Ui.SetText(_stats, row.StatsText);
                Ui.Toggle(Root, "fuel__duty--alert", row.Alert);
            }
        }
    }
}
