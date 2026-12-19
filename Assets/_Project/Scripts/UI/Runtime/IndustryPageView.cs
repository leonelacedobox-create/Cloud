using System;
using System.Collections.Generic;
using Retaguardia.Industry.Manual;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Pestaña INDUSTRIA: modo LÍNEAS Y PUESTOS o PLANO DE FÁBRICA (0.0.20); red eléctrica, líneas automáticas, reciclaje de vainas, planificador de cadena y puestos manuales agrupados (recuperación, ensamblaje, prensa,
    /// empaquetado) con barra de ciclo fluida, cola y órdenes ×1/×5/×10. Cada entrega
    /// produce un destello breve en la tarjeta.
    /// </summary>
    internal sealed class IndustryPageView
    {
        private const long FlashMs = 350;

        private readonly IndustryPanelModel _model;
        private readonly HintLine _hints;
        private readonly Action<string, int> _order;
        private readonly Action<string> _cancel;
        private readonly Label _summary;
        private readonly ScrollView _scroll;
        private readonly ScrollView _flowScroll;
        private readonly Dictionary<string, VisualElement> _groups = new Dictionary<string, VisualElement>(StringComparer.Ordinal);
        private readonly List<StationCard> _cards = new List<StationCard>();

        private readonly PlannerView _planner;
        private readonly LinesView _lines;
        private readonly PowerView _power;
        private readonly FuelView _fuel;
        private readonly WorkshopView _workshop;
        private readonly DiagnosticsView _diagnostics;
        private readonly DirectorateView _directorate;
        private readonly RecyclingView _recycling;
        private readonly PlantsView _plants;
        private readonly FactoryFlowView _factory;
        private readonly Func<bool> _factoryShown;
        private readonly Button _linesMode;
        private readonly Button _planMode;

        public IndustryPageView(IndustryPanelModel model, HintLine hints, Action<string, int> order, Action<string> cancel, PlannerView planner, LinesView lines,
            PowerView power, FuelView fuel, WorkshopView workshop, RecyclingView recycling, PlantsView plants, FactoryFlowView factory, Func<bool> factoryShown, Action<bool> showFactory,
            DiagnosticsView diagnostics, DirectorateView directorate)
        {
            _model = model;
            _hints = hints;
            _order = order;
            _cancel = cancel;
            _planner = planner;
            _lines = lines;
            _power = power;
            _fuel = fuel;
            _workshop = workshop;
            _diagnostics = diagnostics;
            _directorate = directorate;
            _recycling = recycling;
            _plants = plants;
            _factory = factory;
            _factoryShown = factoryShown;
            Root = Ui.Box("industry");
            VisualElement head = Ui.Box("industry__head");
            _summary = Ui.Text(string.Empty, "industry__summary");
            head.Add(_summary);
            VisualElement modes = Ui.Box("industry__modes");
            _linesMode = Ui.Command("LÍNEAS Y PUESTOS", () => showFactory(false), "industry__mode");
            _planMode = Ui.Command("PLANO DE FÁBRICA [P]", () => showFactory(true), "industry__mode");
            modes.Add(_linesMode);
            modes.Add(_planMode);
            head.Add(modes);
            Root.Add(head);
            hints.Attach(_planMode, () => "PLANO DE FÁBRICA: unidades por escalón, flujos de material con semáforo, limitantes y balance de materiales.");
            _scroll = Ui.Scroll("list");
            Root.Add(_scroll);
            ScrollView flowScroll = Ui.Scroll("list", "industry__plan");
            flowScroll.Add(factory.Root);
            Root.Add(flowScroll);
            _flowScroll = flowScroll;
            _scroll.Add(diagnostics.Root);
            _scroll.Add(directorate.Root);
            _scroll.Add(power.Root);
            _scroll.Add(fuel.Root);
            _scroll.Add(workshop.Root);
            _scroll.Add(lines.Root);
            _scroll.Add(plants.Root);
            _scroll.Add(recycling.Root);
            _scroll.Add(planner.Root);
        }

        public VisualElement Root { get; }

        /// <summary>Refresco lento: estructura, textos y estados.</summary>
        public void Refresh()
        {
            Ui.SetText(_summary, _model.SummaryText);
            bool plan = _factoryShown();
            _scroll.style.display = plan ? DisplayStyle.None : DisplayStyle.Flex;
            _flowScroll.style.display = plan ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.Toggle(_planMode, "industry__mode--on", plan);
            Ui.Toggle(_linesMode, "industry__mode--on", !plan);
            if (plan)
            {
                _factory.Refresh();
                return;
            }

            _diagnostics.Refresh();
            _directorate.Refresh();
            _power.Refresh();
            _fuel.Refresh();
            _workshop.Refresh();
            _recycling.Refresh();
            _lines.Refresh();
            _plants.Refresh();
            _planner.Refresh();
            IReadOnlyList<StationRow> rows = _model.Rows;
            while (_cards.Count < rows.Count)
            {
                int index = _cards.Count;
                StationRow row = rows[index];
                var card = new StationCard(() => index < _model.Rows.Count ? _model.Rows[index].Id : null, _order, _cancel);
                _cards.Add(card);
                GroupFor(row.Group).Add(card.Root);
                _hints.Attach(card.Root, () => index < _model.Rows.Count ? _model.Rows[index].Name + ": " + _model.Rows[index].Description : string.Empty);
            }

            for (int i = 0; i < _cards.Count; i++)
            {
                bool visible = i < rows.Count;
                _cards[i].Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible) _cards[i].Bind(rows[i]);
            }
        }

        /// <summary>Refresco por cuadro: solo barras de ciclo.</summary>
        public void RefreshBars()
        {
            if (_factoryShown()) return;
            _lines.RefreshBars();
            IReadOnlyList<StationRow> rows = _model.Rows;
            for (int i = 0; i < _cards.Count && i < rows.Count; i++) _cards[i].BindBar(rows[i]);
        }

        private VisualElement GroupFor(string group)
        {
            VisualElement body;
            if (_groups.TryGetValue(group ?? string.Empty, out body)) return body;
            VisualElement panel = Ui.Panel(group ?? "PUESTOS", out body);
            body.AddToClassList("station-grid");
            _scroll.Add(panel);
            _groups.Add(group ?? string.Empty, body);
            return body;
        }

        private sealed class StationCard
        {
            private readonly Label _name;
            private readonly Label _status;
            private readonly Label _inputs;
            private readonly Label _outputs;
            private readonly Label _cycle;
            private readonly Label _queue;
            private readonly VisualElement _fill;
            private readonly List<Button> _orderButtons = new List<Button>();
            private readonly Button _cancelButton;
            private long _seenSerial = -1;

            public StationCard(Func<string> id, Action<string, int> order, Action<string> cancel)
            {
                Root = Ui.Box("station");
                VisualElement head = Ui.Box("station__head");
                _name = Ui.Text(string.Empty, "station__name");
                _queue = Ui.Text(string.Empty, "station__queue");
                head.Add(_name);
                head.Add(_queue);
                Root.Add(head);
                _inputs = Ui.Text(string.Empty, "station__io");
                _outputs = Ui.Text(string.Empty, "station__io", "station__io--out");
                Root.Add(_inputs);
                Root.Add(_outputs);
                VisualElement bar = Ui.Box("station__bar");
                _fill = Ui.Box("station__fill");
                bar.Add(_fill);
                Root.Add(bar);
                VisualElement foot = Ui.Box("station__foot");
                _status = Ui.Text(string.Empty, "station__status");
                _cycle = Ui.Text(string.Empty, "station__cycle");
                foot.Add(_status);
                foot.Add(_cycle);
                Root.Add(foot);
                VisualElement actions = Ui.Box("actions");
                foreach (int size in IndustryPanelModel.OrderSizes)
                {
                    int cycles = size;
                    Button b = Ui.Command("×" + size, () =>
                    {
                        string target = id();
                        if (target != null) order(target, cycles);
                    });
                    if (_orderButtons.Count == 0) b.style.marginLeft = 0;
                    _orderButtons.Add(b);
                    actions.Add(b);
                }

                _cancelButton = Ui.Command("ANULAR COLA", () =>
                {
                    string target = id();
                    if (target != null) cancel(target);
                });
                actions.Add(_cancelButton);
                Root.Add(actions);
            }

            public VisualElement Root { get; }

            public void Bind(StationRow row)
            {
                Ui.SetText(_name, row.Name);
                Ui.SetText(_queue, row.QueueText);
                Ui.SetText(_inputs, "ENTRADA: " + row.InputText);
                Ui.SetText(_outputs, "SALIDA: " + row.OutputText);
                Ui.SetText(_status, row.StatusText);
                Ui.SetText(_cycle, row.CycleText);
                for (int i = 0; i < _orderButtons.Count; i++) _orderButtons[i].SetEnabled(row.CanOrder);
                _cancelButton.SetEnabled(row.CanCancel);
                Ui.Toggle(Root, "station--running", row.Status == StationStatus.Running);
                Ui.Toggle(Root, "station--blocked", row.Status == StationStatus.Blocked);
                Ui.Toggle(Root, "station--locked", row.Status == StationStatus.Locked);
                BindBar(row);
            }

            public void BindBar(StationRow row)
            {
                Ui.SetWidthPercent(_fill, row.DisplayProgress);
                if (_seenSerial >= 0 && row.CompletedSerial != _seenSerial)
                {
                    Root.AddToClassList("station--flash");
                    Root.schedule.Execute(() => Root.RemoveFromClassList("station--flash")).StartingIn(FlashMs);
                }

                _seenSerial = row.CompletedSerial;
            }
        }
    }
}
