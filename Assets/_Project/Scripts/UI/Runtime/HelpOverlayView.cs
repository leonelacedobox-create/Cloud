using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes del panel de ayuda hacia el anfitrión.</summary>
    internal sealed class HelpActions
    {
        public Action Close;

        /// <summary>Lleva la serie de la ficha a la pestaña TENDENCIAS.</summary>
        public Action<string> OpenTrend;

        /// <summary>Selecciona en la consola de radio el último parte que nombra la ficha.</summary>
        public Action<long> OpenRadio;
    }

    /// <summary>
    /// AYUDA Y GLOSARIO (0.0.75): panel por encima de la consola con los términos del parte en contexto, las secciones del
    /// glosario, la búsqueda, la lista de fichas y la ficha elegida (definición, formas que se reconocen en los partes,
    /// lecturas en vivo, serie de TENDENCIAS, remisiones y menciones en la radio). Filas y fichas se reutilizan; el texto
    /// solo se rehace al cambiar la revisión del modelo.
    /// </summary>
    internal sealed class HelpOverlayView
    {
        private const int LinkSlots = 12;

        private readonly HelpModel _model;
        private readonly HelpActions _actions;
        private readonly Label _header;
        private readonly Button _back;
        private readonly VisualElement _contextStrip;
        private readonly Label _contextLabel;
        private readonly Button[] _contextChips = new Button[HelpModel.MaxContext];
        private readonly VisualElement _sectionStrip;
        private readonly List<Button> _sectionButtons = new List<Button>();
        private readonly TextField _search;
        private readonly Label _listHeader;
        private readonly ScrollView _listScroll;
        private readonly List<Button> _rows = new List<Button>();
        private readonly List<GlossaryEntry> _rowEntries = new List<GlossaryEntry>();
        private readonly Label _headword;
        private readonly Label _title;
        private readonly Label _kind;
        private readonly Label _text;
        private readonly Label _forms;
        private readonly VisualElement _readingsBox;
        private readonly List<Label> _readings = new List<Label>();
        private readonly VisualElement _trendBox;
        private readonly Label _trendLine;
        private readonly VisualElement _linksBox;
        private readonly Button[] _links = new Button[LinkSlots];
        private readonly Label _radioLine;
        private readonly Button _radioButton;
        private GlossarySection[] _shownSections = Array.Empty<GlossarySection>();
        private int _seen = -1;
        private bool _typing;
        private bool _wasOpen;

        public HelpOverlayView(HelpModel model, HelpActions actions)
        {
            _model = model;
            _actions = actions;
            Root = Ui.Box("help-overlay");
            Root.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.target == Root) _actions.Close?.Invoke();
            });
            VisualElement panel = Ui.Box("help");
            Root.Add(panel);

            VisualElement head = Ui.Box("help__head");
            head.Add(Ui.Text(HelpModel.Title, "cc-title", "help__title"));
            _header = Ui.Text(string.Empty, "help__header");
            head.Add(_header);
            _back = Ui.Command("ATRÁS", () => _model.Back(), "help__back");
            head.Add(_back);
            head.Add(Ui.Command("CERRAR", () => _actions.Close?.Invoke(), "help__close"));
            panel.Add(head);

            _contextStrip = Ui.Box("help__context");
            _contextLabel = Ui.Text(string.Empty, "help__context-label");
            _contextStrip.Add(_contextLabel);
            for (int i = 0; i < _contextChips.Length; i++)
            {
                int slot = i;
                Button chip = Ui.Command(string.Empty, () => FollowContext(slot), "help__chip");
                _contextChips[i] = chip;
                _contextStrip.Add(chip);
            }

            panel.Add(_contextStrip);
            _sectionStrip = Ui.Box("help__sections");
            panel.Add(_sectionStrip);

            VisualElement body = Ui.Box("help__body");
            VisualElement left = Ui.Box("help__left");
            VisualElement searchLine = Ui.Box("help__search-line");
            searchLine.Add(Ui.Text("BUSCAR", "help__search-label"));
            _search = new TextField { maxLength = 48, isDelayed = false };
            _search.AddToClassList("help__search");
            _search.RegisterValueChangedCallback(evt => _model.SetQuery(evt.newValue));
            _search.RegisterCallback<FocusInEvent>(_ => _typing = true);
            _search.RegisterCallback<FocusOutEvent>(_ => _typing = false);
            _search.RegisterCallback<KeyDownEvent>(OnSearchKey, TrickleDown.TrickleDown);
            searchLine.Add(_search);
            searchLine.Add(Ui.Command("BORRAR", ClearSearch, "help__clear"));
            left.Add(searchLine);
            _listHeader = Ui.Text(string.Empty, "help__list-header");
            left.Add(_listHeader);
            _listScroll = Ui.Scroll("help__list");
            left.Add(_listScroll);
            body.Add(left);

            ScrollView detailScroll = Ui.Scroll("help__detail");
            VisualElement detail = detailScroll.contentContainer;
            _kind = Ui.Text(string.Empty, "help__kind");
            _headword = Ui.Text(string.Empty, "help__headword");
            _title = Ui.Text(string.Empty, "help__entry-title");
            _text = Ui.Text(string.Empty, "help__text");
            _forms = Ui.Text(string.Empty, "help__forms");
            detail.Add(_kind);
            detail.Add(_headword);
            detail.Add(_title);
            detail.Add(_text);
            detail.Add(_forms);

            _readingsBox = Ui.Box("help__readings");
            _readingsBox.Add(Ui.Text("LECTURA EN CURSO", "help__block-title"));
            detail.Add(_readingsBox);

            _trendBox = Ui.Box("help__trend");
            _trendLine = Ui.Text(string.Empty, "help__trend-line");
            _trendBox.Add(_trendLine);
            _trendBox.Add(Ui.Command("VER EN TENDENCIAS", () =>
            {
                if (_model.HasTrend) _actions.OpenTrend?.Invoke(_model.Selected.Trend.Id);
            }, "help__go"));
            detail.Add(_trendBox);

            _linksBox = Ui.Box("help__links");
            _linksBox.Add(Ui.Text("VÉASE", "help__block-title"));
            VisualElement chips = Ui.Box("help__link-chips");
            for (int i = 0; i < _links.Length; i++)
            {
                int slot = i;
                Button link = Ui.Command(string.Empty, () => FollowLink(slot), "help__chip");
                _links[i] = link;
                chips.Add(link);
            }

            _linksBox.Add(chips);
            detail.Add(_linksBox);

            VisualElement radio = Ui.Box("help__radio");
            _radioLine = Ui.Text(string.Empty, "help__radio-line");
            _radioButton = Ui.Command("VER EL ÚLTIMO PARTE", () =>
            {
                if (_model.RadioLast > 0) _actions.OpenRadio?.Invoke(_model.RadioLast);
            }, "help__go");
            radio.Add(_radioLine);
            radio.Add(_radioButton);
            detail.Add(radio);
            body.Add(detailScroll);
            panel.Add(body);
            panel.Add(Ui.Text("ESC BORRA LA BÚSQUEDA Y CIERRA · RETROCESO VUELVE A LA FICHA ANTERIOR · LOS TÉRMINOS SE RECONOCEN SIN MAYÚSCULAS NI ACENTOS", "help__foot"));
            Root.style.display = DisplayStyle.None;
        }

        public VisualElement Root { get; }

        /// <summary>El operador escribe en BUSCAR: los atajos de la consola no deben actuar.</summary>
        public bool Typing => _typing && _model.Open;

        public void Refresh()
        {
            bool open = _model.Open;
            Root.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            if (!open)
            {
                if (_wasOpen && _typing) _search.Blur();
                _wasOpen = false;
                return;
            }

            if (!_wasOpen)
            {
                _wasOpen = true;
                _search.SetValueWithoutNotify(_model.Query);
            }

            if (_seen == _model.Revision) return;
            _seen = _model.Revision;
            if (!_typing && _search.value != _model.Query) _search.SetValueWithoutNotify(_model.Query);
            Ui.SetText(_header, _model.Header);
            _back.SetEnabled(_model.CanBack);
            RefreshContext();
            RefreshSections();
            RefreshList();
            RefreshDetail();
        }

        private void RefreshContext()
        {
            IReadOnlyList<GlossaryEntry> context = _model.Context;
            _contextStrip.style.display = context.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_contextLabel, _model.ContextLabel);
            for (int i = 0; i < _contextChips.Length; i++)
            {
                bool shown = i < context.Count;
                _contextChips[i].style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                if (!shown) continue;
                if (_contextChips[i].text != context[i].Headword) _contextChips[i].text = context[i].Headword;
                Ui.Toggle(_contextChips[i], "cc-button--selected", context[i] == _model.Selected);
            }
        }

        private void RefreshSections()
        {
            IReadOnlyList<GlossarySection> sections = _model.Sections;
            if (_shownSections.Length != sections.Count || (sections.Count > 0 && _shownSections[0] != sections[0]))
            {
                _sectionStrip.Clear();
                _sectionButtons.Clear();
                _shownSections = new GlossarySection[sections.Count];
                for (int i = 0; i < sections.Count; i++)
                {
                    int index = i;
                    _shownSections[i] = sections[i];
                    Button b = Ui.Command(sections[i].Name, () => _model.SelectSection(index), "help__section");
                    _sectionButtons.Add(b);
                    _sectionStrip.Add(b);
                }
            }

            for (int i = 0; i < _sectionButtons.Count; i++)
            {
                Ui.Toggle(_sectionButtons[i], "cc-button--selected", _model.List == HelpList.Section && i == _model.SectionIndex);
                Ui.Toggle(_sectionButtons[i], "help__section--tab", i == _model.TabSection);
            }
        }

        private void RefreshList()
        {
            Ui.SetText(_listHeader, _model.ListHeader);
            IReadOnlyList<HelpRow> rows = _model.Rows;
            while (_rows.Count < rows.Count)
            {
                int slot = _rows.Count;
                Button b = Ui.Command(string.Empty, () => SelectRow(slot), "help__row");
                _rows.Add(b);
                _rowEntries.Add(null);
                _listScroll.Add(b);
            }

            for (int i = 0; i < _rows.Count; i++)
            {
                Button b = _rows[i];
                if (i >= rows.Count)
                {
                    b.style.display = DisplayStyle.None;
                    _rowEntries[i] = null;
                    continue;
                }

                HelpRow r = rows[i];
                _rowEntries[i] = r.Entry;
                b.style.display = DisplayStyle.Flex;
                string text = r.Sub.Length > 0 ? r.Label + " · " + r.Sub : r.Label;
                if (b.text != text) b.text = text;
                Ui.Toggle(b, "cc-button--selected", r.Selected);
                Ui.Toggle(b, "help__row--derived", r.Derived);
                Ui.Toggle(b, "help__row--context", r.InContext);
            }
        }

        private void RefreshDetail()
        {
            Ui.SetText(_kind, _model.DetailKind);
            Ui.SetText(_headword, _model.DetailHeadword);
            Ui.SetText(_title, _model.DetailTitle);
            _title.style.display = _model.DetailTitle.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_text, _model.DetailText);
            Ui.SetText(_forms, _model.DetailForms);
            _forms.style.display = _model.DetailForms.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;

            IReadOnlyList<HelpReading> readings = _model.Readings;
            _readingsBox.style.display = readings.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            while (_readings.Count < readings.Count)
            {
                Label l = Ui.Text(string.Empty, "help__reading");
                _readings.Add(l);
                _readingsBox.Add(l);
            }

            for (int i = 0; i < _readings.Count; i++)
            {
                bool shown = i < readings.Count;
                _readings[i].style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                if (shown) Ui.SetText(_readings[i], readings[i].Label + ": " + readings[i].Value);
            }

            _trendBox.style.display = _model.HasTrend ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_trendLine, _model.TrendLine);

            IReadOnlyList<GlossaryEntry> links = _model.Links;
            _linksBox.style.display = links.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _links.Length; i++)
            {
                bool shown = i < links.Count;
                _links[i].style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                if (shown && _links[i].text != links[i].Headword) _links[i].text = links[i].Headword;
            }

            bool entry = _model.Selected != null;
            _radioLine.parent.style.display = entry ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_radioLine, _model.RadioLine);
            _radioButton.SetEnabled(_model.RadioLast > 0);
        }

        private void SelectRow(int slot)
        {
            if (slot < _rowEntries.Count && _rowEntries[slot] != null) _model.Select(_rowEntries[slot]);
        }

        private void FollowContext(int slot)
        {
            if (slot < _model.Context.Count) _model.Follow(_model.Context[slot]);
        }

        private void FollowLink(int slot)
        {
            if (slot < _model.Links.Count) _model.Follow(_model.Links[slot]);
        }

        private void ClearSearch()
        {
            _search.SetValueWithoutNotify(string.Empty);
            _model.SetQuery(string.Empty);
        }

        /// <summary>Cursor al campo BUSCAR del panel.</summary>
        public void FocusSearch()
        {
            _search.Focus();
            _search.SelectAll();
        }

        private void OnSearchKey(KeyDownEvent evt)
        {
            if (evt.keyCode == KeyCode.Escape)
            {
                // ESC sale del campo; con el campo ya vacío, cierra además el panel.
                if (_search.value.Length == 0) _actions.Close?.Invoke();
                _search.Blur();
                evt.StopPropagation();
            }
            else if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
            {
                // INTRO elige el primer resultado.
                if (_model.Rows.Count > 0) _model.Select(_model.Rows[0].Entry);
                _search.Blur();
                evt.StopPropagation();
            }
        }
    }
}
