using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// PROGRAMA DE RECUPERACIÓN DE VAINAS en la pestaña INDUSTRIA: siguiente remesa, ocupación
    /// del patio de acopio, existencias por tipo de vaina, balance de recalibrado y la orden de
    /// aceptar o suspender remesas del frente.
    /// </summary>
    internal sealed class RecyclingView
    {
        private readonly RecyclingModel _model;
        private readonly Label _next;
        private readonly Label _summary;
        private readonly Label _yard;
        private readonly Label _yield;
        private readonly VisualElement _yardFill;
        private readonly VisualElement _spentFill;
        private readonly VisualElement _rowsHost;
        private readonly List<SpentRowView> _rows = new List<SpentRowView>();
        private readonly Button _toggle;

        public RecyclingView(RecyclingModel model, HintLine hints, Action toggle)
        {
            _model = model;
            VisualElement body;
            Root = Ui.Panel("PROGRAMA DE RECUPERACIÓN DE VAINAS", out body, "recycling");
            _next = Ui.Text(string.Empty, "recycling__next");
            body.Add(_next);
            _summary = Ui.Text(string.Empty, "recycling__summary");
            body.Add(_summary);
            VisualElement bar = Ui.Box("recycling__bar");
            _yardFill = Ui.Box("recycling__fill");
            _spentFill = Ui.Box("recycling__fill", "recycling__fill--spent");
            bar.Add(_yardFill);
            bar.Add(_spentFill);
            body.Add(bar);
            _yard = Ui.Text(string.Empty, "recycling__yard");
            body.Add(_yard);
            _rowsHost = Ui.Box("recycling__rows");
            body.Add(_rowsHost);
            _yield = Ui.Text(string.Empty, "recycling__yield");
            body.Add(_yield);
            VisualElement actions = Ui.Box("actions");
            _toggle = Ui.Command(string.Empty, () => toggle(), "recycling__toggle");
            _toggle.style.marginLeft = 0;
            actions.Add(_toggle);
            body.Add(actions);
            hints.Attach(_toggle, () => _model.Accepting
                ? "SUSPENDER: EL FRENTE RETIENE LAS REMESAS Y LA RECOGIDA SE PIERDE. LIBERA EL PATIO DE ACOPIO PARA CHATARRA Y LATÓN."
                : "ACEPTAR: CADA 8 H LLEGA UNA REMESA DE VAINAS SERVIDAS AL PATIO DE ACOPIO.");
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Visible) return;
            Ui.SetText(_next, _model.NextText);
            Ui.SetText(_summary, _model.SummaryText);
            Ui.SetText(_yard, _model.YardText);
            Ui.SetText(_yield, _model.YieldText);
            Ui.SetWidthPercent(_yardFill, _model.YardFill);
            Ui.SetWidthPercent(_spentFill, _model.SpentShare);
            _toggle.text = _model.Accepting ? "SUSPENDER REMESAS" : "ACEPTAR REMESAS";
            Ui.Toggle(Root, "recycling--alert", _model.Alert);
            Ui.Toggle(Root, "recycling--suspended", !_model.Accepting);

            IReadOnlyList<SpentRow> rows = _model.Rows;
            while (_rows.Count < rows.Count)
            {
                var row = new SpentRowView();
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

        private sealed class SpentRowView
        {
            private readonly Label _name;
            private readonly Label _stock;
            private readonly Label _flow;
            private readonly VisualElement _fill;

            public SpentRowView()
            {
                Root = Ui.Box("recycling__row");
                _name = Ui.Text(string.Empty, "recycling__row-name");
                Root.Add(_name);
                VisualElement bar = Ui.Box("recycling__row-bar");
                _fill = Ui.Box("recycling__row-fill");
                bar.Add(_fill);
                Root.Add(bar);
                _stock = Ui.Text(string.Empty, "recycling__row-stock");
                Root.Add(_stock);
                _flow = Ui.Text(string.Empty, "recycling__row-flow");
                Root.Add(_flow);
            }

            public VisualElement Root { get; }

            public void Bind(SpentRow row)
            {
                Ui.SetText(_name, row.Name);
                Ui.SetText(_stock, row.StockText);
                Ui.SetText(_flow, row.FlowText);
                Ui.SetWidthPercent(_fill, Math.Min(1, row.Fill));
                Ui.Toggle(Root, "recycling__row--alert", row.Alert);
            }
        }
    }
}
