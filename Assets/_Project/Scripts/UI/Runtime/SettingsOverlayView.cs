using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes del panel de ajustes hacia el anfitrión.</summary>
    internal sealed class SettingsActions
    {
        public Action Close;
        public Action<SettingSection> Select;
        public Action<string, int> Step;
        public Action<string> Capture;
        public Action<string> Reset;
        public Action ResetSection;
        public Action ResetAll;
    }

    /// <summary>
    /// AJUSTES DE MANDO (0.0.71): panel por encima de toda la consola, con las cinco secciones, una fila por ajuste
    /// (valor, barra en las cifras, reglamento, explicación y sus botones) y el pie con la respuesta, el estado del
    /// archivo y los restablecimientos. Las filas se reutilizan; solo se rehace texto al cambiar la revisión del modelo.
    /// </summary>
    internal sealed class SettingsOverlayView
    {
        private readonly SettingsModel _model;
        private readonly SettingsActions _actions;
        private readonly Label _header;
        private readonly Button[] _sectionButtons;
        private readonly VisualElement _rowsBox;
        private readonly Label _note;
        private readonly List<Row> _rows = new List<Row>();
        private readonly Label _feedback;
        private readonly Label _status;
        private readonly Label _footer;
        private readonly Button _resetSection;
        private readonly Button _resetAll;
        private int _seen = -1;

        public SettingsOverlayView(SettingsModel model, SettingsActions actions)
        {
            _model = model;
            _actions = actions;
            Root = Ui.Box("settings-overlay");
            Root.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.target == Root) _actions.Close?.Invoke();
            });
            VisualElement panel = Ui.Box("settings");
            Root.Add(panel);

            VisualElement head = Ui.Box("settings__head");
            head.Add(Ui.Text(model.Title, "cc-title", "settings__title"));
            _header = Ui.Text(string.Empty, "settings__header");
            head.Add(_header);
            head.Add(Ui.Command("CERRAR", () => _actions.Close?.Invoke(), "settings__close"));
            panel.Add(head);

            VisualElement strip = Ui.Box("settings__sections");
            IReadOnlyList<SettingSectionTab> sections = model.Sections;
            _sectionButtons = new Button[sections.Count];
            for (int i = 0; i < sections.Count; i++)
            {
                SettingSection s = sections[i].Section;
                Button b = Ui.Command(sections[i].Label, () => _actions.Select?.Invoke(s), "settings__section");
                _sectionButtons[i] = b;
                strip.Add(b);
            }

            panel.Add(strip);
            _note = Ui.Text(string.Empty, "settings__note");
            panel.Add(_note);
            ScrollView scroll = Ui.Scroll("settings__scroll");
            _rowsBox = scroll.contentContainer;
            panel.Add(scroll);

            VisualElement foot = Ui.Box("settings__foot");
            _feedback = Ui.Text(string.Empty, "settings__feedback");
            _status = Ui.Text(string.Empty, "settings__status");
            _footer = Ui.Text(string.Empty, "settings__footer");
            VisualElement buttons = Ui.Box("settings__resets");
            _resetSection = Ui.Command(string.Empty, () => _actions.ResetSection?.Invoke());
            _resetAll = Ui.Command(string.Empty, () => _actions.ResetAll?.Invoke(), "settings__reset-all");
            buttons.Add(_resetSection);
            buttons.Add(_resetAll);
            foot.Add(_feedback);
            foot.Add(_status);
            foot.Add(buttons);
            foot.Add(_footer);
            panel.Add(foot);
            Root.style.display = DisplayStyle.None;
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Open ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Open || _seen == _model.Revision) return;
            _seen = _model.Revision;
            Ui.SetText(_header, _model.HeaderText);
            IReadOnlyList<SettingSectionTab> sections = _model.Sections;
            for (int i = 0; i < sections.Count && i < _sectionButtons.Length; i++)
            {
                if (_sectionButtons[i].text != sections[i].Text) _sectionButtons[i].text = sections[i].Text;
                Ui.Toggle(_sectionButtons[i], "cc-button--selected", sections[i].Selected);
                Ui.Toggle(_sectionButtons[i], "settings__section--changed", sections[i].Changed > 0);
            }

            IReadOnlyList<SettingRow> rows = _model.Rows;
            while (_rows.Count < rows.Count)
            {
                var r = new Row(_actions);
                _rows.Add(r);
                _rowsBox.Add(r.Root);
            }

            for (int i = 0; i < _rows.Count; i++)
            {
                if (i < rows.Count) _rows[i].Show(rows[i]);
                else _rows[i].Root.style.display = DisplayStyle.None;
            }

            Ui.SetText(_note, _model.SectionNote);
            _note.style.display = _model.SectionNote.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_feedback, _model.Feedback);
            Ui.SetText(_status, _model.StatusText);
            Ui.SetText(_footer, _model.FooterText);
            if (_resetSection.text != _model.ResetSectionLabel) _resetSection.text = _model.ResetSectionLabel;
            if (_resetAll.text != _model.ResetAllLabel) _resetAll.text = _model.ResetAllLabel;
            Ui.Toggle(_resetAll, "settings__reset-all--armed", _model.ConfirmResetAll);
        }

        private sealed class Row
        {
            private readonly SettingsActions _actions;
            private readonly Label _name;
            private readonly Label _value;
            private readonly Label _status;
            private readonly Label _description;
            private readonly VisualElement _bar;
            private readonly VisualElement _fill;
            private readonly Button _less;
            private readonly Button _more;
            private readonly Button _action;
            private readonly Button _reset;
            private string _id = string.Empty;
            private SettingKind _kind;

            public Row(SettingsActions actions)
            {
                _actions = actions;
                Root = Ui.Box("settings__row");
                VisualElement line = Ui.Box("settings__line");
                _name = Ui.Text(string.Empty, "settings__name");
                _less = Ui.Command("−", () => _actions.Step?.Invoke(_id, -1), "settings__step");
                _value = Ui.Text(string.Empty, "settings__value");
                _more = Ui.Command("+", () => _actions.Step?.Invoke(_id, 1), "settings__step");
                _action = Ui.Command(string.Empty, OnAction, "settings__action");
                _reset = Ui.Command("REGLAMENTO", () => _actions.Reset?.Invoke(_id), "settings__default");
                line.Add(_name);
                line.Add(_less);
                line.Add(_value);
                line.Add(_more);
                line.Add(_action);
                line.Add(_reset);
                Root.Add(line);
                _bar = Ui.Box("settings__bar");
                _fill = Ui.Box("settings__fill");
                _bar.Add(_fill);
                Root.Add(_bar);
                _description = Ui.Text(string.Empty, "settings__description");
                _status = Ui.Text(string.Empty, "settings__rule");
                Root.Add(_description);
                Root.Add(_status);
            }

            public VisualElement Root { get; }

            public void Show(SettingRow r)
            {
                _id = r.Id;
                _kind = r.Kind;
                Root.style.display = DisplayStyle.Flex;
                Ui.SetText(_name, r.Name);
                Ui.SetText(_value, r.Value);
                Ui.SetText(_description, r.Description);
                Ui.SetText(_status, r.Status);
                bool steps = r.Kind == SettingKind.Range || r.Kind == SettingKind.Choice;
                _less.style.display = steps ? DisplayStyle.Flex : DisplayStyle.None;
                _more.style.display = steps ? DisplayStyle.Flex : DisplayStyle.None;
                if (steps)
                {
                    if (_less.text != r.Less) _less.text = r.Less;
                    if (_more.text != r.More) _more.text = r.More;
                    _less.SetEnabled(!r.AtMin);
                    _more.SetEnabled(!r.AtMax);
                }

                _action.style.display = steps ? DisplayStyle.None : DisplayStyle.Flex;
                if (!steps && _action.text != r.Action) _action.text = r.Action;
                _bar.style.display = r.Fill >= 0 ? DisplayStyle.Flex : DisplayStyle.None;
                if (r.Fill >= 0) Ui.SetWidthPercent(_fill, r.Fill);
                _reset.SetEnabled(!r.IsDefault);
                Ui.Toggle(Root, "settings__row--changed", !r.IsDefault);
                Ui.Toggle(Root, "settings__row--capturing", r.Capturing);
            }

            private void OnAction()
            {
                if (_kind == SettingKind.Key) _actions.Capture?.Invoke(_id);
                else _actions.Step?.Invoke(_id, 1);
            }
        }
    }
}
