using System;
using System.Collections.Generic;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Manifiesto de carga del CENTRO DE CONVOYES (0.0.29): artículos transportables con existencias,
    /// cantidad en el manifiesto con su masa y posiciones, ajuste por pasos de embalaje; totales del
    /// manifiesto y reparto entre los vehículos listos que lo llevarían con barras de carga útil y
    /// de posiciones. El despacho sale con el botón MANIFIESTO de cada puesto avanzado.
    /// </summary>
    internal sealed class ManifestView
    {
        private readonly ConvoyModel _model;
        private readonly HintLine _hints;
        private readonly Action<ManifestRow, int> _step;
        private readonly Action<ManifestRow> _all;
        private readonly Label _text;
        private readonly Label _fit;
        private readonly Button _clear;
        private readonly VisualElement _rowsHost;
        private readonly VisualElement _unitsHost;
        private readonly List<ItemLine> _rows = new List<ItemLine>();
        private readonly List<UnitLine> _units = new List<UnitLine>();
        private int _structure = -1;

        public ManifestView(ConvoyModel model, HintLine hints, Action<ManifestRow, int> step, Action<ManifestRow> all, Action clear)
        {
            _model = model;
            _hints = hints;
            _step = step;
            _all = all;
            Root = Ui.Box("manifest");
            Root.Add(Ui.Text("MANIFIESTO DE CARGA", "convoys__heading"));
            VisualElement head = Ui.Box("manifest__head");
            _text = Ui.Text(string.Empty, "manifest__text");
            head.Add(_text);
            _clear = Ui.Command("EN BLANCO", clear, "convoys__step");
            head.Add(_clear);
            Root.Add(head);
            hints.Attach(head, () => "CARGA MIXTA: CADA POSICIÓN DE UN VEHÍCULO LLEVA UN SOLO ARTÍCULO. PALÉ 1 POR POSICIÓN, CAJAS SUELTAS 20, REPUESTOS 50, BIDONES 600 L. "
                + "EL GASÓLEO VA A GRANEL EN CISTERNA Y, SIN CISTERNA, EN BIDONES. MÁXIMO " + ConvoyState.MaxManifestLines + " LÍNEAS.");
            _rowsHost = Ui.Box("manifest__rows");
            Root.Add(_rowsHost);
            _fit = Ui.Text(string.Empty, "manifest__fit");
            Root.Add(_fit);
            _unitsHost = Ui.Box("manifest__units");
            Root.Add(_unitsHost);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Ui.SetText(_text, _model.ManifestText);
            Ui.SetText(_fit, _model.ManifestFitText);
            _fit.style.display = string.IsNullOrEmpty(_model.ManifestFitText) ? DisplayStyle.None : DisplayStyle.Flex;
            Ui.Toggle(_fit, "manifest__fit--alert", _model.ManifestAlert);
            Ui.Toggle(_fit, "manifest__fit--ready", _model.ManifestReady);
            _clear.SetEnabled(_model.ManifestLines > 0);
            if (_structure != _model.StructureRevision) Rebuild();
            for (int i = 0; i < _rows.Count && i < _model.Manifest.Count; i++) _rows[i].Bind(_model.Manifest[i]);
            for (int i = 0; i < _units.Count && i < _model.ManifestUnits.Count; i++) _units[i].Bind(_model.ManifestUnits[i]);
            _unitsHost.style.display = _model.ManifestUnits.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void Rebuild()
        {
            _structure = _model.StructureRevision;
            _rowsHost.Clear();
            _rows.Clear();
            for (int i = 0; i < _model.Manifest.Count; i++)
            {
                int index = i;
                var line = new ItemLine(() => index < _model.Manifest.Count ? _model.Manifest[index] : null, _step, _all, _hints);
                _rows.Add(line);
                _rowsHost.Add(line.Root);
            }

            _unitsHost.Clear();
            _units.Clear();
            for (int i = 0; i < _model.ManifestUnits.Count; i++)
            {
                var line = new UnitLine();
                _units.Add(line);
                _unitsHost.Add(line.Root);
            }
        }

        private sealed class ItemLine
        {
            private readonly Label _name;
            private readonly Label _amount;
            private readonly Label _stock;
            private readonly Button _less;

            public ItemLine(Func<ManifestRow> current, Action<ManifestRow, int> step, Action<ManifestRow> all, HintLine hints)
            {
                Root = Ui.Box("manifest__row");
                _name = Ui.Text(string.Empty, "manifest__name");
                _amount = Ui.Text(string.Empty, "manifest__amount");
                _stock = Ui.Text(string.Empty, "manifest__stock");
                Root.Add(_name);
                Root.Add(_amount);
                Root.Add(_stock);
                _less = Ui.Command("−", () =>
                {
                    ManifestRow row = current();
                    if (row != null) step(row, -1);
                }, "manifest__button");
                Root.Add(_less);
                Root.Add(Ui.Command("+", () =>
                {
                    ManifestRow row = current();
                    if (row != null) step(row, 1);
                }, "manifest__button"));
                Root.Add(Ui.Command("TODO", () =>
                {
                    ManifestRow row = current();
                    if (row != null) all(row);
                }, "manifest__button"));
                hints.Attach(Root, () =>
                {
                    ManifestRow row = current();
                    return row == null ? string.Empty : row.Name + ": " + row.PackingText + ". PASO " + row.Step.ToString("0") + ".";
                });
            }

            public VisualElement Root { get; }

            public void Bind(ManifestRow row)
            {
                Ui.SetText(_name, row.Name);
                Ui.SetText(_amount, row.AmountText);
                Ui.SetText(_stock, row.StockText);
                _less.SetEnabled(row.InManifest);
                Ui.Toggle(Root, "manifest__row--on", row.InManifest);
                Ui.Toggle(Root, "manifest__row--short", row.Short);
            }
        }

        private sealed class UnitLine
        {
            private readonly Label _title;
            private readonly Label _fill;
            private readonly Label _load;
            private readonly VisualElement _mass;
            private readonly VisualElement _positions;

            public UnitLine()
            {
                Root = Ui.Box("manifest__unit");
                VisualElement head = Ui.Box("manifest__unit-head");
                _title = Ui.Text(string.Empty, "manifest__unit-title");
                _fill = Ui.Text(string.Empty, "manifest__unit-fill");
                head.Add(_title);
                head.Add(_fill);
                Root.Add(head);
                VisualElement massBar = Ui.Box("manifest__bar");
                _mass = Ui.Box("manifest__bar-mass");
                massBar.Add(_mass);
                Root.Add(massBar);
                VisualElement posBar = Ui.Box("manifest__bar");
                _positions = Ui.Box("manifest__bar-positions");
                posBar.Add(_positions);
                Root.Add(posBar);
                _load = Ui.Text(string.Empty, "manifest__unit-load");
                Root.Add(_load);
            }

            public VisualElement Root { get; }

            public void Bind(ManifestUnitRow row)
            {
                Ui.SetText(_title, row.Title);
                Ui.SetText(_fill, row.FillText);
                Ui.SetText(_load, row.LoadText);
                Ui.SetWidthPercent(_mass, row.Mass);
                Ui.SetWidthPercent(_positions, row.Positions);
                Ui.Toggle(Root, "manifest__unit--tanker", row.Tanker);
                Ui.Toggle(Root, "manifest__unit--full", row.Mass > 0.999 || row.Positions > 0.999);
            }
        }
    }
}
