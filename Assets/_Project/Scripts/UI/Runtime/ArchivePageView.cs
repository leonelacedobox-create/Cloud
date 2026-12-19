using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Pestaña ARCHIVO: estado del archivo de campaña y orden de guardado manual.</summary>
    internal sealed class ArchivePageView
    {
        private readonly ArchiveModel _model;
        private readonly VisualElement _table;
        private readonly List<KeyValueView> _rows = new List<KeyValueView>();
        private readonly Label _lastLoad;
        private readonly Label _offline;
        private readonly Button _save;

        public ArchivePageView(ArchiveModel model, Action save)
        {
            _model = model;
            Root = Ui.Box("page-columns");

            VisualElement left = Ui.Box("column");
            left.Add(Ui.Panel("ARCHIVO DE CAMPAÑA", out _table));
            VisualElement actions = Ui.Box("actions");
            _save = Ui.Command("GUARDAR AHORA", save, "cc-button--primary");
            _save.style.marginLeft = 0;
            actions.Add(_save);
            _table.parent.Add(actions);
            Root.Add(left);

            VisualElement right = Ui.Box("column");
            VisualElement body;
            right.Add(Ui.Panel("ÚLTIMO ARRANQUE", out body));
            _lastLoad = Ui.Text(string.Empty, "cc-wrap");
            body.Add(_lastLoad);
            right.Add(Ui.Panel("PARTE DE AUSENCIA", out body));
            _offline = Ui.Text(string.Empty, "cc-wrap");
            body.Add(_offline);
            Root.Add(right);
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
