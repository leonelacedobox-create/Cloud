using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Pestaña LOGÍSTICA (0.0.8): árbol de depósitos de Base Central. Cada depósito muestra su
    /// ocupación compartida y sus artículos con prioridad de llenado (ciclo NORMAL → ALTA → BAJA)
    /// y límite de stock ajustable en pasos del 10 % de la cubeta. Desde 0.0.19 encabeza la
    /// pestaña el MUELLE DE EXPEDICIÓN y cada artículo admite una SECCIÓN de su depósito en
    /// pasos del 5 %. Desde 0.0.26 le sigue el MAPA TÁCTICO DE RUTAS, desde 0.0.27 el PARQUE MÓVIL, desde
    /// 0.0.28 el CENTRO DE CONVOYES, desde 0.0.32 los DEPÓSITOS AVANZADOS y desde 0.0.33 el
    /// SOSTENIMIENTO Y ÓRDENES PERMANENTES desde 0.0.34 el PUENTE AÉREO y desde 0.0.35 el TALLER DEL PARQUE MÓVIL, tras el parque.
    /// Desde 0.0.37 las OBRAS DE VÍAS siguen al mapa táctico de rutas.
    /// </summary>
    internal sealed class LogisticsPageView
    {
        private readonly WarehouseModel _model;
        private readonly HintLine _hints;
        private readonly Action<StoredItemRow> _cyclePriority;
        private readonly Action<StoredItemRow, int> _stepLimit;
        private readonly Action<StoredItemRow> _clearLimit;
        private readonly Action<StoredItemRow, int> _stepSection;
        private readonly DockView _dock;
        private readonly RouteMapView _routes;
        private readonly FleetView _fleet;
        private readonly ConvoyView _convoys;
        private readonly DepotView _depots;
        private readonly RouteOrderView _orders;
        private readonly AirliftView _air;
        private readonly RepairView _repair;
        private readonly RoadWorksView _works;
        private readonly SalvageView _salvage;
        private readonly TransitRadioView _transit;
        private readonly SupplyChainView _chain;
        private readonly Label _summary;
        private readonly ScrollView _scroll;
        private readonly List<FacilityBlock> _blocks = new List<FacilityBlock>();
        private int _structure = -1;

        public LogisticsPageView(
            WarehouseModel model,
            HintLine hints,
            Action<StoredItemRow> cyclePriority,
            Action<StoredItemRow, int> stepLimit,
            Action<StoredItemRow> clearLimit,
            Action<StoredItemRow, int> stepSection,
            DockView dock,
            RouteMapView routes,
            FleetView fleet,
            ConvoyView convoys,
            DepotView depots,
            RouteOrderView orders,
            AirliftView air,
            RepairView repair,
            RoadWorksView works,
            SalvageView salvage,
            TransitRadioView transit,
            SupplyChainView chain)
        {
            _model = model;
            _hints = hints;
            _cyclePriority = cyclePriority;
            _stepLimit = stepLimit;
            _clearLimit = clearLimit;
            _stepSection = stepSection;
            _dock = dock;
            _routes = routes;
            _fleet = fleet;
            _convoys = convoys;
            _depots = depots;
            _orders = orders;
            _air = air;
            _repair = repair;
            _works = works;
            _salvage = salvage;
            _transit = transit;
            _chain = chain;
            Root = Ui.Box("logistics");
            _summary = Ui.Text(string.Empty, "industry__summary");
            Root.Add(_summary);
            _scroll = Ui.Scroll("list");
            Root.Add(_scroll);
            _scroll.Add(_chain.Root);
            _scroll.Add(_dock.Root);
            _scroll.Add(_routes.Root);
            _scroll.Add(_works.Root);
            _scroll.Add(_convoys.Root);
            _scroll.Add(_salvage.Root);
            _scroll.Add(_transit.Root);
            _scroll.Add(_orders.Root);
            _scroll.Add(_air.Root);
            _scroll.Add(_depots.Root);
            _scroll.Add(_fleet.Root);
            _scroll.Add(_repair.Root);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            _chain.Refresh();
            _dock.Refresh();
            _routes.Refresh();
            _fleet.Refresh();
            _convoys.Refresh();
            _depots.Refresh();
            _orders.Refresh();
            _air.Refresh();
            _repair.Refresh();
            _works.Refresh();
            _salvage.Refresh();
            _transit.Refresh();
            Ui.SetText(_summary, _model.SummaryText);
            if (_structure != _model.StructureRevision) Rebuild();
            IReadOnlyList<FacilityPanel> facilities = _model.Facilities;
            for (int i = 0; i < _blocks.Count && i < facilities.Count; i++) _blocks[i].Bind(facilities[i]);
        }

        private void Rebuild()
        {
            _structure = _model.StructureRevision;
            _scroll.Clear();
            _scroll.Add(_chain.Root);
            _scroll.Add(_dock.Root);
            _scroll.Add(_routes.Root);
            _scroll.Add(_works.Root);
            _scroll.Add(_convoys.Root);
            _scroll.Add(_salvage.Root);
            _scroll.Add(_transit.Root);
            _scroll.Add(_orders.Root);
            _scroll.Add(_air.Root);
            _scroll.Add(_depots.Root);
            _scroll.Add(_fleet.Root);
            _scroll.Add(_repair.Root);
            _blocks.Clear();
            IReadOnlyList<FacilityPanel> facilities = _model.Facilities;
            for (int f = 0; f < facilities.Count; f++)
            {
                int facilityIndex = f;
                var block = new FacilityBlock(facilities[f], _hints, () => Facility(facilityIndex), _cyclePriority, _stepLimit, _clearLimit, _stepSection);
                _blocks.Add(block);
                _scroll.Add(block.Root);
            }
        }

        private FacilityPanel Facility(int index) => index < _model.Facilities.Count ? _model.Facilities[index] : null;

        private static void SetFillState(VisualElement e, FillState state)
        {
            Ui.Toggle(e, "fill--warning", state == FillState.Warning);
            Ui.Toggle(e, "fill--full", state == FillState.Full);
            Ui.Toggle(e, "fill--empty", state == FillState.Empty);
        }

        private sealed class FacilityBlock
        {
            private readonly Label _fillText;
            private readonly Label _status;
            private readonly Label _sections;
            private readonly VisualElement _fill;
            private readonly VisualElement _reserved;
            private readonly List<ItemLine> _lines = new List<ItemLine>();

            public FacilityBlock(
                FacilityPanel panel,
                HintLine hints,
                Func<FacilityPanel> current,
                Action<StoredItemRow> cyclePriority,
                Action<StoredItemRow, int> stepLimit,
                Action<StoredItemRow> clearLimit,
                Action<StoredItemRow, int> stepSection)
            {
                VisualElement body;
                Root = Ui.Panel(panel.Name + " (" + panel.Abbreviation + ")", out body, "facility");
                hints.Attach(Root, () =>
                {
                    FacilityPanel p = current();
                    return p != null ? p.Name + ": " + p.Description : string.Empty;
                });
                VisualElement head = Ui.Box("facility__head");
                _fillText = Ui.Text(string.Empty, "facility__fill-text");
                _status = Ui.Text(string.Empty, "facility__status");
                head.Add(_fillText);
                head.Add(_status);
                body.Add(head);
                VisualElement bar = Ui.Box("facility__bar");
                bar.style.display = panel.Unlimited ? DisplayStyle.None : DisplayStyle.Flex;
                _fill = Ui.Box("facility__barfill");
                bar.Add(_fill);
                body.Add(bar);
                VisualElement reserved = Ui.Box("facility__resbar");
                reserved.style.display = panel.Unlimited ? DisplayStyle.None : DisplayStyle.Flex;
                _reserved = Ui.Box("facility__resfill");
                reserved.Add(_reserved);
                body.Add(reserved);
                _sections = Ui.Text(string.Empty, "facility__sections");
                body.Add(_sections);
                for (int i = 0; i < panel.Items.Count; i++)
                {
                    int itemIndex = i;
                    Func<StoredItemRow> row = () =>
                    {
                        FacilityPanel p = current();
                        return p != null && itemIndex < p.Items.Count ? p.Items[itemIndex] : null;
                    };
                    var line = new ItemLine(row, cyclePriority, stepLimit, clearLimit, stepSection, hints);
                    hints.Attach(line.Root, () =>
                    {
                        StoredItemRow r = row();
                        return r != null ? r.Name + ": " + r.Description : string.Empty;
                    });
                    _lines.Add(line);
                    body.Add(line.Root);
                }
            }

            public VisualElement Root { get; }

            public void Bind(FacilityPanel panel)
            {
                Ui.SetText(_fillText, panel.FillText);
                Ui.SetText(_status, panel.StatusText);
                Ui.SetWidthPercent(_fill, panel.Fill);
                Ui.SetWidthPercent(_reserved, panel.Reserved);
                Ui.SetText(_sections, panel.SectionsText);
                _sections.style.display = string.IsNullOrEmpty(panel.SectionsText) ? DisplayStyle.None : DisplayStyle.Flex;
                Ui.Toggle(_sections, "facility__sections--warn", panel.CommonState == FillState.Warning);
                Ui.Toggle(_sections, "facility__sections--full", panel.CommonState == FillState.Full);
                SetFillState(Root, panel.State);
                for (int i = 0; i < _lines.Count && i < panel.Items.Count; i++) _lines[i].Bind(panel.Items[i]);
            }
        }

        private sealed class ItemLine
        {
            private readonly Label _name;
            private readonly Label _amount;
            private readonly Label _rate;
            private readonly Label _block;
            private readonly VisualElement _fill;
            private readonly Button _priority;
            private readonly Label _limit;
            private readonly Button _clear;
            private readonly Label _section;
            private readonly VisualElement _sectionControls;
            private readonly VisualElement _sectionFill;

            public ItemLine(
                Func<StoredItemRow> row,
                Action<StoredItemRow> cyclePriority,
                Action<StoredItemRow, int> stepLimit,
                Action<StoredItemRow> clearLimit,
                Action<StoredItemRow, int> stepSection,
                HintLine hints)
            {
                Root = Ui.Box("stored");
                VisualElement left = Ui.Box("stored__main");
                VisualElement line = Ui.Box("stored__line");
                _name = Ui.Text(string.Empty, "stored__name");
                _amount = Ui.Text(string.Empty, "stored__amount");
                _rate = Ui.Text(string.Empty, "stored__rate");
                line.Add(_name);
                line.Add(_amount);
                line.Add(_rate);
                left.Add(line);
                VisualElement bar = Ui.Box("stored__bar");
                _fill = Ui.Box("stored__barfill");
                bar.Add(_fill);
                left.Add(bar);
                _block = Ui.Text(string.Empty, "stored__block");
                left.Add(_block);
                Root.Add(left);

                VisualElement controls = Ui.Box("actions", "stored__controls");
                _priority = Ui.Command(string.Empty, () => Invoke(row, cyclePriority), "stored__priority");
                _priority.style.marginLeft = 0;
                controls.Add(_priority);
                controls.Add(Ui.Command("−", () =>
                {
                    StoredItemRow r = row();
                    if (r != null) stepLimit(r, -1);
                }, "stored__step"));
                _limit = Ui.Text(string.Empty, "stored__limit");
                controls.Add(_limit);
                controls.Add(Ui.Command("+", () =>
                {
                    StoredItemRow r = row();
                    if (r != null) stepLimit(r, +1);
                }, "stored__step"));
                _clear = Ui.Command("SIN LÍMITE", () => Invoke(row, clearLimit));
                controls.Add(_clear);
                _sectionControls = Ui.Box("stored__section");
                _sectionControls.Add(Ui.Command("−", () =>
                {
                    StoredItemRow r = row();
                    if (r != null) stepSection(r, -1);
                }, "stored__step"));
                VisualElement sectionInfo = Ui.Box("stored__section-info");
                _section = Ui.Text(string.Empty, "stored__section-text");
                sectionInfo.Add(_section);
                VisualElement sectionBar = Ui.Box("stored__section-bar");
                _sectionFill = Ui.Box("stored__section-fill");
                sectionBar.Add(_sectionFill);
                sectionInfo.Add(sectionBar);
                _sectionControls.Add(sectionInfo);
                _sectionControls.Add(Ui.Command("+", () =>
                {
                    StoredItemRow r = row();
                    if (r != null) stepSection(r, +1);
                }, "stored__step"));
                hints.Attach(_sectionControls, () => "SECCIÓN: PARTE DEL DEPÓSITO RESERVADA A ESTE ARTÍCULO (PASOS DEL 5 %, HASTA EL 90 % ENTRE TODAS). LO QUE OCUPA DENTRO NO COMPITE CON LA ZONA COMÚN.");
                controls.Add(_sectionControls);
                Root.Add(controls);
            }

            public VisualElement Root { get; }

            public void Bind(StoredItemRow row)
            {
                Ui.SetText(_name, row.Name);
                Ui.SetText(_amount, row.AmountText + " / " + row.CeilingText + " " + row.Unit);
                Ui.SetText(_rate, row.RateText);
                Ui.Toggle(_rate, "rate--up", row.RateSign > 0);
                Ui.Toggle(_rate, "rate--down", row.RateSign < 0);
                Ui.SetText(_block, row.BlockText);
                _block.style.display = string.IsNullOrEmpty(row.BlockText) ? DisplayStyle.None : DisplayStyle.Flex;
                Ui.SetWidthPercent(_fill, row.Fill);
                SetFillState(Root, row.State);
                _priority.text = row.PriorityText;
                Ui.Toggle(_priority, "stored__priority--high", row.Priority == Economy.Storage.FillPriority.High);
                Ui.Toggle(_priority, "stored__priority--low", row.Priority == Economy.Storage.FillPriority.Low);
                Ui.SetText(_limit, row.LimitText);
                _clear.SetEnabled(row.HasLimit);
                _sectionControls.style.display = row.CanSection ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.SetText(_section, row.SectionText);
                Ui.SetWidthPercent(_sectionFill, row.SectionFill);
                Ui.Toggle(_sectionControls, "stored__section--set", row.Section > 0);
            }

            private static void Invoke(Func<StoredItemRow> row, Action<StoredItemRow> action)
            {
                StoredItemRow r = row();
                if (r != null) action(r);
            }
        }
    }
}
