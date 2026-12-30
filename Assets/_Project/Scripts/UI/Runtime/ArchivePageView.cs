using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Pestaña ARCHIVO: repliegue estratégico con la valoración del Alto Mando y su orden en dos pasos (0.0.60) en
    /// la columna izquierda; estado del archivo de campaña con el guardado manual, hoja de servicios, diario del
    /// Alto Mando, último arranque y parte de ausencia en la derecha.
    /// </summary>
    internal sealed class ArchivePageView
    {
        private readonly ArchiveModel _model;
        private readonly VisualElement _table;
        private readonly List<KeyValueView> _rows = new List<KeyValueView>();
        private readonly Label _lastLoad;
        private readonly Label _offline;
        private readonly Button _save;
        private readonly PrestigePanelView _prestige;
        private readonly ContractPanelView _contracts;

        public ArchivePageView(ArchiveModel model, PrestigeModel prestige, ContractModel contracts, HintLine hints, Action save, PrestigeActions actions, ContractActions contractActions)
        {
            _model = model;
            Root = Ui.Box("page-columns", "prestige");

            ScrollView left = Ui.Scroll("column", "prestige__column");
            Root.Add(left);
            ScrollView right = Ui.Scroll("column", "prestige__column");
            Root.Add(right);

            VisualElement side = right.contentContainer;
            side.Add(Ui.Panel("ARCHIVO DE CAMPAÑA", out _table));
            VisualElement buttons = Ui.Box("actions");
            _save = Ui.Command("GUARDAR AHORA", save, "cc-button--primary");
            _save.style.marginLeft = 0;
            buttons.Add(_save);
            _table.parent.Add(buttons);

            _prestige = new PrestigePanelView(prestige, hints, actions, left.contentContainer, side);
            _contracts = new ContractPanelView(contracts, hints, contractActions);
            left.contentContainer.Add(_contracts.Root);

            VisualElement body;
            side.Add(Ui.Panel("ÚLTIMO ARRANQUE", out body));
            _lastLoad = Ui.Text(string.Empty, "cc-wrap");
            body.Add(_lastLoad);
            side.Add(Ui.Panel("PARTE DE AUSENCIA", out body));
            _offline = Ui.Text(string.Empty, "cc-wrap");
            body.Add(_offline);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            IReadOnlyList<KeyValuePair<string, string>> rows = _model.Rows;
            while (_rows.Count < rows.Count)
            {
                var view = new KeyValueView();
                _rows.Add(view);
                _table.Add(view.Root);
            }

            for (int i = 0; i < _rows.Count; i++)
            {
                bool visible = i < rows.Count;
                _rows[i].Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible) _rows[i].Bind(rows[i]);
            }

            Ui.SetText(_lastLoad, _model.LastLoadText);
            Ui.SetText(_offline, _model.OfflineText);
            _save.SetEnabled(_model.CanSave);
            _prestige.Refresh();
            _contracts.Refresh();
        }

        private sealed class KeyValueView
        {
            private readonly Label _key;
            private readonly Label _value;

            public KeyValueView()
            {
                Root = Ui.Box("kv");
                _key = Ui.Text(string.Empty, "kv__key");
                _value = Ui.Text(string.Empty, "kv__value");
                Root.Add(_key);
                Root.Add(_value);
            }

            public VisualElement Root { get; }

            public void Bind(KeyValuePair<string, string> row)
            {
                Ui.SetText(_key, row.Key);
                Ui.SetText(_value, row.Value);
            }
        }
    }
}
