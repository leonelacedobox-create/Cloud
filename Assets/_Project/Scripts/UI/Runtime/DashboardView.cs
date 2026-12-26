using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// PANEL DE PRODUCCIÓN en MANDO: indicadores de ritmo, cajas listas por calibre con orden
    /// rápida de una caja, estado de puestos, cuello de botella, almacenes y cadenas.
    /// </summary>
    internal sealed class DashboardView
    {
        private readonly ProductionDashboardModel _model;
        private readonly Action<string> _orderBox;
        private readonly List<Label> _kpiValues = new List<Label>();
        private readonly Label _window;
        private readonly VisualElement _supplyHost;
        private readonly List<SupplyCell> _supply = new List<SupplyCell>();
        private readonly Label _readiness;
        private readonly Label _stations;
        private readonly Label _lines;
        private readonly Label _power;
        private readonly Label _fuel;
        private readonly Label _workshop;
        private readonly Label _recycling;
        private readonly Label _dock;
        private readonly Label _routes;
        private readonly Label _fleet;
        private readonly Label _convoys;
        private readonly Label _depots;
        private readonly Label _orders;
        private readonly Label _air;
        private readonly Label _repair;
        private readonly Label _factory;
        private readonly Label _plants;
        private readonly Label _bottleneck;
        private readonly Label _diagnosis;
        private readonly Label _directorate;
        private readonly Label _storage;
        private readonly Label _chains;

        public DashboardView(ProductionDashboardModel model, Action<string> orderBox)
        {
            _model = model;
            _orderBox = orderBox;
            VisualElement body;
            Root = Ui.Panel("PANEL DE PRODUCCIÓN", out body, "dashboard");
            VisualElement kpis = Ui.Box("kpis");
            foreach (KpiTile tile in model.Kpis)
            {
                VisualElement cell = Ui.Box("kpi");
                Label value = Ui.Text("0", "kpi__value");
                cell.Add(value);
                cell.Add(Ui.Text(tile.Label + " " + tile.UnitText, "kpi__label"));
                _kpiValues.Add(value);
                kpis.Add(cell);
            }

            body.Add(kpis);
            _window = Ui.Text(string.Empty, "dashboard__note");
            body.Add(_window);
            _readiness = Ui.Text(string.Empty, "dashboard__line");
            body.Add(_readiness);
            _supplyHost = Ui.Box("supply");
            body.Add(_supplyHost);
            _stations = Ui.Text(string.Empty, "dashboard__line");
            _lines = Ui.Text(string.Empty, "dashboard__line");
            _power = Ui.Text(string.Empty, "dashboard__line");
            _fuel = Ui.Text(string.Empty, "dashboard__line");
            _workshop = Ui.Text(string.Empty, "dashboard__line");
            _recycling = Ui.Text(string.Empty, "dashboard__line");
            _dock = Ui.Text(string.Empty, "dashboard__line");
            _routes = Ui.Text(string.Empty, "dashboard__line");
            _fleet = Ui.Text(string.Empty, "dashboard__line");
            _convoys = Ui.Text(string.Empty, "dashboard__line");
            _depots = Ui.Text(string.Empty, "dashboard__line");
            _orders = Ui.Text(string.Empty, "dashboard__line");
            _air = Ui.Text(string.Empty, "dashboard__line");
            _repair = Ui.Text(string.Empty, "dashboard__line");
            _factory = Ui.Text(string.Empty, "dashboard__line");
            _plants = Ui.Text(string.Empty, "dashboard__line");
            _bottleneck = Ui.Text(string.Empty, "dashboard__line");
            _diagnosis = Ui.Text(string.Empty, "dashboard__line");
            _directorate = Ui.Text(string.Empty, "dashboard__line");
            _storage = Ui.Text(string.Empty, "dashboard__line");
            _chains = Ui.Text(string.Empty, "dashboard__line");
            body.Add(_stations);
            body.Add(_lines);
            body.Add(_power);
            body.Add(_fuel);
            body.Add(_workshop);
            body.Add(_recycling);
            body.Add(_dock);
            body.Add(_routes);
            body.Add(_fleet);
            body.Add(_convoys);
            body.Add(_depots);
            body.Add(_orders);
            body.Add(_air);
            body.Add(_repair);
            body.Add(_factory);
            body.Add(_plants);
            body.Add(_bottleneck);
            body.Add(_diagnosis);
            body.Add(_directorate);
            body.Add(_storage);
            body.Add(_chains);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            for (int i = 0; i < _kpiValues.Count && i < _model.Kpis.Count; i++) Ui.SetText(_kpiValues[i], _model.Kpis[i].ValueText);
            Ui.SetText(_window, _model.WindowText);
            Ui.SetText(_readiness, _model.ReadinessText);
            IReadOnlyList<SupplyRow> supply = _model.Supply;
            while (_supply.Count < supply.Count)
            {
                int index = _supply.Count;
                var cell = new SupplyCell(() =>
                {
                    if (index < _model.Supply.Count) _orderBox(_model.Supply[index].BoxKey);
                });
                _supply.Add(cell);
                _supplyHost.Add(cell.Root);
            }

            for (int i = 0; i < _supply.Count && i < supply.Count; i++) _supply[i].Bind(supply[i]);
            Ui.SetText(_stations, _model.StationsText);
            Ui.SetText(_lines, _model.LinesText);
            _lines.style.display = string.IsNullOrEmpty(_model.LinesText) ? DisplayStyle.None : DisplayStyle.Flex;
            Ui.SetText(_power, _model.PowerText);
            _power.style.display = string.IsNullOrEmpty(_model.PowerText) ? DisplayStyle.None : DisplayStyle.Flex;
            Ui.Toggle(_power, "dashboard__line--warn", _model.PowerAlert);
            Ui.SetText(_fuel, _model.FuelText);
            _fuel.style.display = string.IsNullOrEmpty(_model.FuelText) ? DisplayStyle.None : DisplayStyle.Flex;
            Ui.Toggle(_fuel, "dashboard__line--warn", _model.FuelAlert);
            Ui.SetText(_workshop, _model.WorkshopText);
            _workshop.style.display = string.IsNullOrEmpty(_model.WorkshopText) ? DisplayStyle.None : DisplayStyle.Flex;
            Ui.Toggle(_workshop, "dashboard__line--warn", _model.WorkshopAlert);
            Ui.SetText(_recycling, _model.RecyclingText);
            _recycling.style.display = string.IsNullOrEmpty(_model.RecyclingText) ? DisplayStyle.None : DisplayStyle.Flex;
            Ui.Toggle(_recycling, "dashboard__line--warn", _model.RecyclingAlert);
            Ui.SetText(_dock, _model.DockText);
            _dock.style.display = string.IsNullOrEmpty(_model.DockText) ? DisplayStyle.None : DisplayStyle.Flex;
            Ui.Toggle(_dock, "dashboard__line--warn", _model.DockAlert);
            Ui.SetText(_routes, _model.RoutesText);
            _routes.style.display = string.IsNullOrEmpty(_model.RoutesText) ? DisplayStyle.None : DisplayStyle.Flex;
            Ui.Toggle(_routes, "dashboard__line--warn", _model.RoutesAlert);
            Ui.SetText(_fleet, _model.FleetText);
            _fleet.style.display = string.IsNullOrEmpty(_model.FleetText) ? DisplayStyle.None : DisplayStyle.Flex;
            Ui.Toggle(_fleet, "dashboard__line--warn", _model.FleetAlert);
            Ui.SetText(_convoys, _model.ConvoyText);
            _convoys.style.display = string.IsNullOrEmpty(_model.ConvoyText) ? DisplayStyle.None : DisplayStyle.Flex;
            Ui.Toggle(_convoys, "dashboard__line--warn", _model.ConvoyAlert);
            Ui.SetText(_depots, _model.DepotText);
            _depots.style.display = string.IsNullOrEmpty(_model.DepotText) ? DisplayStyle.None : DisplayStyle.Flex;
            Ui.Toggle(_depots, "dashboard__line--warn", _model.DepotAlert);
            Ui.SetText(_orders, _model.OrdersText);
            _orders.style.display = string.IsNullOrEmpty(_model.OrdersText) ? DisplayStyle.None : DisplayStyle.Flex;
            Ui.Toggle(_orders, "dashboard__line--warn", _model.OrdersAlert);
            Ui.SetText(_air, _model.AirText);
            _air.style.display = string.IsNullOrEmpty(_model.AirText) ? DisplayStyle.None : DisplayStyle.Flex;
            Ui.Toggle(_air, "dashboard__line--warn", _model.AirAlert);
            Ui.SetText(_repair, _model.RepairText);
            _repair.style.display = string.IsNullOrEmpty(_model.RepairText) ? DisplayStyle.None : DisplayStyle.Flex;
            Ui.Toggle(_repair, "dashboard__line--warn", _model.RepairAlert);
            Ui.SetText(_factory, _model.FactoryText);
            _factory.style.display = string.IsNullOrEmpty(_model.FactoryText) ? DisplayStyle.None : DisplayStyle.Flex;
            Ui.Toggle(_factory, "dashboard__line--warn", _model.FactoryAlert);
            Ui.SetText(_plants, _model.PlantsText);
            _plants.style.display = string.IsNullOrEmpty(_model.PlantsText) ? DisplayStyle.None : DisplayStyle.Flex;
            Ui.Toggle(_plants, "dashboard__line--warn", _model.PlantsAlert);
            Ui.SetText(_bottleneck, _model.BottleneckText);
            Ui.Toggle(_bottleneck, "dashboard__line--warn", _model.HasBottleneck);
            Ui.SetText(_diagnosis, _model.DiagnosisText);
            _diagnosis.style.display = string.IsNullOrEmpty(_model.DiagnosisText) ? DisplayStyle.None : DisplayStyle.Flex;
            Ui.Toggle(_diagnosis, "dashboard__line--warn", _model.DiagnosisAlert);
            Ui.SetText(_directorate, _model.DirectorateText);
            _directorate.style.display = string.IsNullOrEmpty(_model.DirectorateText) ? DisplayStyle.None : DisplayStyle.Flex;
            Ui.Toggle(_directorate, "dashboard__line--warn", _model.DirectorateAlert);
            Ui.SetText(_storage, _model.StorageText);
            Ui.Toggle(_storage, "dashboard__line--warn", _model.StorageAlert);
            Ui.SetText(_chains, _model.ChainsText);
        }

        private sealed class SupplyCell
        {
            private readonly Label _label;
            private readonly Label _stock;
            private readonly Button _order;

            public SupplyCell(Action order)
            {
                Root = Ui.Box("supply__cell");
                _label = Ui.Text(string.Empty, "supply__label");
                _stock = Ui.Text(string.Empty, "supply__stock");
                _order = Ui.Command("+1 CAJA", order, "supply__order");
                Root.Add(_label);
                Root.Add(_stock);
                Root.Add(_order);
            }

            public VisualElement Root { get; }

            public void Bind(SupplyRow row)
            {
                Ui.SetText(_label, row.Label);
                Ui.SetText(_stock, row.StockText);
                _order.SetEnabled(row.CanOrder);
                Ui.Toggle(Root, "supply__cell--empty", row.Stock <= 0);
            }
        }
    }
}
