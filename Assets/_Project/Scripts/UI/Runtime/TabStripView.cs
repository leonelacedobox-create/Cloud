using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Columna de pestañas. Las bloqueadas quedan inertes y explican el motivo.</summary>
    internal sealed class TabStripView
    {
        private readonly List<Button> _buttons = new List<Button>();
        private readonly TabsModel _model;
        private readonly Label _title;
        private int _seenRevision = -1;
        private bool _compact;

        public TabStripView(TabsModel model, HintLine hints, Action<CommandTab> onSelect)
        {
            _model = model;
            Root = Ui.Box("tab-strip");
            _title = Ui.Text("SECCIONES", "cc-title");
            Root.Add(_title);
            foreach (TabInfo info in model.Tabs)
            {
                CommandTab tab = info.Tab;
                Button b = Ui.Command(string.Empty, () => onSelect(tab), "tab");
                _buttons.Add(b);
                Root.Add(b);
                hints.Attach(b, () =>
                {
                    TabInfo t = _model.Get(tab);
                    return t.Available ? t.Label + " [" + t.Hotkey + "]" : t.Label + ": " + t.LockedReason + ".";
                });
            }
        }

        public VisualElement Root { get; }

        public bool Compact => _compact;

        /// <summary>Columna compacta (0.0.84): atajo y rótulo corto, filas más bajas; la ayuda sigue dando el nombre entero.</summary>
        public void SetCompact(bool compact)
        {
            if (_compact == compact) return;
            _compact = compact;
            Ui.Toggle(Root, "tab-strip--compact", compact);
            _title.text = compact ? "SECC." : "SECCIONES";
            _seenRevision = -1;
            Refresh();
        }

        public void Refresh()
        {
            if (_seenRevision == _model.Revision) return;
            _seenRevision = _model.Revision;
            for (int i = 0; i < _buttons.Count; i++)
            {
                TabInfo info = _model.Tabs[i];
                Button b = _buttons[i];
                b.text = _compact
                    ? info.Hotkey + " " + (string.IsNullOrEmpty(info.Short) ? info.Label : info.Short)
                    : info.Hotkey + "  " + info.Label + (info.Available ? string.Empty : "  [—]");
                Ui.Toggle(b, "tab--locked", !info.Available);
                Ui.Toggle(b, "cc-button--selected", info.Available && _model.Selected == info.Tab);
                Ui.Toggle(b, "tab--instruction", info.Available && _model.Marked == info.Tab && _model.Selected != info.Tab);
            }
        }
    }
}
