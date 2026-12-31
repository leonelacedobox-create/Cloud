using System;
using System.Collections.Generic;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Consola de radio inferior. Recicla etiquetas, colorea por precedencia y sigue al último parte salvo que el operador se
    /// haya desplazado hacia arriba. Desde 0.0.73: fichas de red con su cuenta, campo BUSCAR, filtro de origen, franja del
    /// libro de guardia, modo LIBRO, barra de detalle del parte seleccionado (ANOTAR, RETIRAR, SOLO ESTE ORIGEN, SOLO ESTA
    /// RED) y aviso de partes nuevos mientras se revisa atrás. Desde 0.0.75 la barra de detalle muestra los términos del
    /// glosario que nombra el parte; cada uno abre su ficha en AYUDA Y GLOSARIO.
    /// </summary>
    internal sealed class RadioConsoleView
    {
        private static readonly RadioFilter[] Filters = { RadioFilter.All, RadioFilter.Priority, RadioFilter.Critical };
        private static readonly string[] FilterLabels = { "TODO", "PRIORITARIOS", "CRÍTICOS" };
        private static readonly string[] NetLabels = { "SIS", "MDO", "IND", "LOG", "CMB", "INT", "DOC" };

        /// <summary>Anotaciones del libro a la vista sobre el tráfico en vivo.</summary>
        private const int PinnedShown = 3;

        /// <summary>Términos del glosario a la vista en la barra de detalle (0.0.75).</summary>
        private const int TermsShown = 5;

        private readonly RadioConsoleModel _model;
        private readonly ScrollView _scroll;
        private readonly List<Label> _labels = new List<Label>();
        private readonly Button[] _filterButtons = new Button[Filters.Length];
        private readonly Button[] _netButtons = new Button[LogLabels.ChannelCount];
        private readonly Label[] _pins = new Label[PinnedShown];
        private readonly long[] _pinSequence = new long[PinnedShown];
        private readonly Label _title;
        private readonly Label _counter;
        private readonly Button _bookButton;
        private readonly TextField _search;
        private readonly Button _clearSearch;
        private readonly Button _origin;
        private readonly Button _allNets;
        private readonly VisualElement _pinStrip;
        private readonly VisualElement _detail;
        private readonly Label _detailText;
        private readonly Label _detailFull;
        private readonly Button _note;
        private readonly Button _strike;
        private readonly Button _soloOrigin;
        private readonly Button _soloNet;
        private readonly Button _closeBook;
        private readonly Button _jump;
        private readonly Action<RadioFilter> _onFilter;
        private readonly Action<LogChannelMask> _onChannels;
        private readonly Func<GameManager> _game;
        private readonly HelpModel _help;
        private readonly Action<GlossaryEntry> _onTerm;
        private readonly VisualElement _termStrip;
        private readonly Button[] _termChips = new Button[TermsShown];
        private readonly List<GlossaryEntry> _terms = new List<GlossaryEntry>(TermsShown);
        private long _termsFor = -1;
        private GlossaryMatcher _termsMatcher;
        private int _seenRevision = -1;
        private int _seenBook = -1;
        private bool _follow = true;
        private bool _typing;
        private RadioFilter _shownFilter;
        private readonly VisualElement _edge;
        private float _shownX;
        private float _shownY;
        private bool _shaken;

        /// <param name="onFilter">0.0.71: el filtro elegido pasa al ajuste PARTES EN CONSOLA.</param>
        /// <param name="onChannels">0.0.73: las fichas de red pasan a los ajustes RED DE ….</param>
        /// <param name="game">0.0.73: campaña en curso, para las órdenes del libro de guardia.</param>
        /// <param name="help">0.0.75: glosario para reconocer los términos del parte seleccionado.</param>
        /// <param name="onTerm">0.0.75: abre la ficha de un término en AYUDA Y GLOSARIO.</param>
        public RadioConsoleView(RadioConsoleModel model, Action<RadioFilter> onFilter = null, Action<LogChannelMask> onChannels = null,
            Func<GameManager> game = null, HelpModel help = null, Action<GlossaryEntry> onTerm = null)
        {
            _model = model;
            _onFilter = onFilter;
            _onChannels = onChannels;
            _game = game;
            _help = help;
            _onTerm = onTerm;
            Root = Ui.Box("radio");
            _edge = EmergencyCue.Overlay("radio__edge");

            VisualElement head = Ui.Box("radio__head");
            _title = Ui.Text("CONSOLA DE RADIO · RED DE MANDO", "radio__title");
            head.Add(_title);
            Hint = Ui.Text(string.Empty, "radio__hint");
            head.Add(Hint);
            _counter = Ui.Text(string.Empty, "radio__counter");
            head.Add(_counter);
            for (int i = 0; i < Filters.Length; i++)
            {
                RadioFilter filter = Filters[i];
                Button b = Ui.Command(FilterLabels[i], () => SetFilter(filter));
                _filterButtons[i] = b;
                head.Add(b);
            }

            _bookButton = Ui.Command("LIBRO", ToggleBook, "radio__book");
            head.Add(_bookButton);
            Root.Add(head);

            VisualElement tools = Ui.Box("radio__tools");
            for (int c = 0; c < LogLabels.ChannelCount; c++)
            {
                LogChannel channel = (LogChannel)c;
                Button b = Ui.Command(NetLabels[c], () => SetChannels(_model.ToggleChannel(channel)), "radio__net");
                b.tooltip = "RED DE " + channel.ToLabel();
                _netButtons[c] = b;
                tools.Add(b);
            }

            _allNets = Ui.Command("TODAS", () => SetChannels(LogChannelMask.All), "radio__net");
            tools.Add(_allNets);
            tools.Add(Ui.Text("BUSCAR", "radio__search-label"));
            _search = new TextField { maxLength = RadioSearch.MaxLength, isDelayed = false };
            _search.AddToClassList("radio__search");
            _search.RegisterValueChangedCallback(evt =>
            {
                _model.Search = evt.newValue;
                _follow = true;
            });
            _search.RegisterCallback<FocusInEvent>(_ => _typing = true);
            _search.RegisterCallback<FocusOutEvent>(_ => _typing = false);
            _search.RegisterCallback<KeyDownEvent>(OnSearchKey, TrickleDown.TrickleDown);
            tools.Add(_search);
            _clearSearch = Ui.Command("BORRAR", ClearSearch, "radio__net");
            tools.Add(_clearSearch);
            _origin = Ui.Command(string.Empty, () => _model.Origin = string.Empty, "radio__origin");
            tools.Add(_origin);
            Root.Add(tools);

            _pinStrip = Ui.Box("radio__pins");
            for (int i = 0; i < PinnedShown; i++)
            {
                int slot = i;
                Label pin = Ui.Text(string.Empty, "radio__pin");
                pin.RegisterCallback<PointerDownEvent>(_ => _model.Select(_pinSequence[slot]));
                _pins[i] = pin;
                _pinStrip.Add(pin);
            }

            Root.Add(_pinStrip);

            _scroll = Ui.Scroll("radio__scroll");
            _scroll.verticalScroller.valueChanged += OnScrolled;
            Root.Add(_scroll);

            _jump = Ui.Command(string.Empty, JumpToEnd, "radio__jump");
            Root.Add(_jump);

            _detail = Ui.Box("radio__detail");
            VisualElement texts = Ui.Box("radio__detail-texts");
            _detailText = Ui.Text(string.Empty, "radio__detail-text");
            _detailFull = Ui.Text(string.Empty, "radio__detail-full");
            texts.Add(_detailText);
            texts.Add(_detailFull);
            _termStrip = Ui.Box("radio__terms");
            _termStrip.Add(Ui.Text("GLOSARIO", "radio__terms-label"));
            for (int i = 0; i < TermsShown; i++)
            {
                int slot = i;
                Button chip = Ui.Command(string.Empty, () =>
                {
                    if (slot < _terms.Count) _onTerm?.Invoke(_terms[slot]);
                }, "radio__term");
                _termChips[i] = chip;
                _termStrip.Add(chip);
            }

            texts.Add(_termStrip);
            _detail.Add(texts);
            _note = Ui.Command("ANOTAR EN LIBRO", () => _model.NoteSelected(_game?.Invoke()));
            _strike = Ui.Command("RETIRAR DEL LIBRO", () => _model.StrikeSelected(_game?.Invoke()));
            _soloOrigin = Ui.Command("SOLO ESTE ORIGEN", () =>
            {
                _model.FilterSelectedOrigin();
                _follow = true;
            });
            _soloNet = Ui.Command("SOLO ESTA RED", () => SetChannels(_model.SoloChannel(_model.SelectedLine.Channel)));
            _closeBook = Ui.Command("CERRAR LIBRO", () => RadioConsoleModel.ClearBook(_game?.Invoke()));
            _detail.Add(_note);
            _detail.Add(_strike);
            _detail.Add(_soloOrigin);
            _detail.Add(_soloNet);
            _detail.Add(_closeBook);
            _detail.Add(Ui.Command("CERRAR", _model.ClearSelection));
            Root.Add(_detail);

            Root.RegisterCallback<PointerDownEvent>(_ => _model.AcknowledgeAlert());
            UpdateFilterButtons();
        }

        public VisualElement Root { get; }

        /// <summary>Etiqueta de ayuda contextual alojada en la cabecera.</summary>
        public Label Hint { get; }

        /// <summary>
        /// Respuesta de emergencia en el cuadro (0.0.82): desplazamiento breve del panel con el tráfico O y Z (en
        /// píxeles enteros de medio punto, sin tocar el estilo si no cambia) y filo de aviso que se apaga en algo más de
        /// un segundo. Sin sacudida en curso el panel vuelve exactamente a su sitio.
        /// </summary>
        public void Animate(EmergencyFeedback e)
        {
            if (e == null) return;
            if (_edge.parent == null) Root.Add(_edge);
            float x = (float)Math.Round(e.ShakeX * 2) / 2, y = (float)Math.Round(e.ShakeY * 2) / 2;
            if (x != _shownX || y != _shownY || (_shaken && x == 0 && y == 0))
            {
                _shownX = x;
                _shownY = y;
                if (x == 0 && y == 0)
                {
                    Root.style.translate = StyleKeyword.Null;
                    _shaken = false;
                }
                else
                {
                    Root.style.translate = new Translate(new Length(x), new Length(y), 0);
                    _shaken = true;
                }
            }

            EmergencyCue.EdgeClass(_edge, e.EdgePrecedence);
            EmergencyCue.Apply(_edge, e.Edge);
        }

        /// <summary>El operador escribe en el campo BUSCAR: los atajos de la consola no deben actuar.</summary>
        public bool Typing => _typing;

        /// <summary>Atajo BUSCAR EN LA RADIO.</summary>
        public void FocusSearch()
        {
            _search.Focus();
            _search.SelectAll();
        }

        /// <summary>Atajo LIBRO DE GUARDIA.</summary>
        public void ToggleBook()
        {
            _model.BookMode = !_model.BookMode;
            _follow = true;
        }

        public void Refresh()
        {
            Ui.Toggle(Root, "radio--alert", _model.HasPendingAlert && _model.PendingAlert >= Precedence.Immediate);
            Ui.Toggle(Root, "radio--quiet", _model.QuietRoutine);
            Ui.Toggle(Root, "radio--book", _model.BookMode);
            if (_shownFilter != _model.Filter) UpdateFilterButtons();
            if (_seenRevision == _model.Revision) return;
            _seenRevision = _model.Revision;

            IReadOnlyList<RadioLine> lines = _model.Lines;
            while (_labels.Count < lines.Count)
            {
                int index = _labels.Count;
                Label label = Ui.Text(string.Empty, "radio__line");
                label.RegisterCallback<PointerDownEvent>(_ => SelectIndex(index));
                _labels.Add(label);
                _scroll.Add(label);
            }

            for (int i = 0; i < _labels.Count; i++)
            {
                Label label = _labels[i];
                if (i >= lines.Count)
                {
                    label.style.display = DisplayStyle.None;
                    continue;
                }

                RadioLine line = lines[i];
                label.style.display = DisplayStyle.Flex;
                Ui.SetText(label, line.Display);
                Ui.Toggle(label, "radio__line--priority", line.Precedence == Precedence.Priority);
                Ui.Toggle(label, "radio__line--immediate", line.Precedence == Precedence.Immediate);
                Ui.Toggle(label, "radio__line--flash", line.Precedence == Precedence.Flash);
                Ui.Toggle(label, "radio__line--noted", line.Noted);
                Ui.Toggle(label, "radio__line--selected", line.Sequence == _model.Selected);
            }

            Ui.SetText(_title, _model.BookMode ? "LIBRO DE GUARDIA · " + _model.BookCount + "/" + WatchBook.Capacity : "CONSOLA DE RADIO · RED DE MANDO");
            Ui.SetText(_counter, _model.Filtered || _model.BookMode
                ? lines.Count + " DE " + _model.Matched + " · " + _model.Retained + (_model.BookMode ? " ANOTADOS" : " EN REGISTRO")
                : lines.Count + " PARTES");
            SetButton(_bookButton, _model.BookMode ? "EN VIVO" : "LIBRO " + _model.BookCount);
            Ui.Toggle(_bookButton, "cc-button--selected", _model.BookMode);
            for (int c = 0; c < _netButtons.Length; c++)
            {
                LogChannel channel = (LogChannel)c;
                SetButton(_netButtons[c], NetLabels[c] + " " + _model.ChannelHits(channel));
                Ui.Toggle(_netButtons[c], "cc-button--selected", _model.Shows(channel));
            }

            Ui.Toggle(_allNets, "cc-button--selected", _model.Channels == LogChannelMask.All);
            _clearSearch.style.display = _model.Query.IsEmpty ? DisplayStyle.None : DisplayStyle.Flex;
            _origin.style.display = _model.Origin.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (_model.Origin.Length > 0) _origin.text = "ORIGEN: " + _model.Origin + " ✕";
            if (!_typing && _search.value != _model.Search) _search.SetValueWithoutNotify(_model.Search);
            RefreshPins();
            RefreshDetail();
            RefreshJump();
            if (_follow)
            {
                _model.MarkAllRead();
                _scroll.schedule.Execute(ScrollToEnd);
            }
        }

        private void RefreshPins()
        {
            IReadOnlyList<RadioLine> book = _model.Book;
            bool show = !_model.BookMode && book.Count > 0;
            _pinStrip.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show) return;
            bool rebuilt = _seenBook != _model.BookRevision;
            _seenBook = _model.BookRevision;
            for (int i = 0; i < PinnedShown; i++)
            {
                int at = book.Count - PinnedShown + i;
                Label pin = _pins[i];
                if (at < 0)
                {
                    pin.style.display = DisplayStyle.None;
                    _pinSequence[i] = 0;
                    continue;
                }

                RadioLine l = book[at];
                pin.style.display = DisplayStyle.Flex;
                _pinSequence[i] = l.Sequence;
                if (rebuilt) Ui.SetText(pin, "■ " + l.Text);
                Ui.Toggle(pin, "radio__pin--critical", l.Precedence >= Precedence.Immediate);
                Ui.Toggle(pin, "radio__line--selected", l.Sequence == _model.Selected);
            }
        }

        private void RefreshDetail()
        {
            _detail.style.display = _model.HasSelection ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.HasSelection) return;
            WatchResult note = _model.SelectedNote;
            string why = note == WatchResult.Full || note == WatchResult.Unknown ? " · " + WatchBook.Describe(note, _model.Selected) : string.Empty;
            Ui.SetText(_detailText, _model.SelectedDetail + why);
            Ui.SetText(_detailFull, _model.SelectedLine.Text);
            _note.style.display = note == WatchResult.AlreadyNoted ? DisplayStyle.None : DisplayStyle.Flex;
            _note.SetEnabled(note == WatchResult.Ok);
            _strike.style.display = note == WatchResult.AlreadyNoted ? DisplayStyle.Flex : DisplayStyle.None;
            SetButton(_soloOrigin, _model.Origin.Length > 0 && _model.Origin == _model.SelectedLine.Origin ? "TODOS LOS ORÍGENES" : "SOLO ESTE ORIGEN");
            _closeBook.style.display = _model.BookMode && _model.BookCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            RefreshTerms();
        }

        /// <summary>Términos del parte seleccionado: se leen al cambiar de parte o al enlazarse el glosario.</summary>
        private void RefreshTerms()
        {
            GlossaryMatcher matcher = _help != null ? _help.Matcher : null;
            if (_termsFor == _model.Selected && ReferenceEquals(matcher, _termsMatcher)) return;
            _termsFor = _model.Selected;
            _termsMatcher = matcher;
            _terms.Clear();
            if (matcher != null) matcher.Terms(_model.SelectedLine.Text, _terms, TermsShown);
            _termStrip.style.display = _terms.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < TermsShown; i++)
            {
                bool shown = i < _terms.Count;
                _termChips[i].style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                if (shown) SetButton(_termChips[i], _terms[i].Headword);
                if (shown) _termChips[i].tooltip = _terms[i].Title.Length > 0 ? _terms[i].Title : _terms[i].Section.Name;
            }
        }

        private static void SetButton(Button b, string text)
        {
            if (!string.Equals(b.text, text, StringComparison.Ordinal)) b.text = text;
        }

        private void RefreshJump()
        {
            bool show = !_follow && _model.Unread > 0;
            _jump.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (show) _jump.text = "▼ " + _model.Unread + (_model.Unread == 1 ? " PARTE NUEVO" : " PARTES NUEVOS");
        }

        private void SelectIndex(int index)
        {
            IReadOnlyList<RadioLine> lines = _model.Lines;
            if (index < 0 || index >= lines.Count) return;
            long seq = lines[index].Sequence;
            if (seq == _model.Selected) _model.ClearSelection();
            else _model.Select(seq);
        }

        private void SetFilter(RadioFilter filter)
        {
            _model.Filter = filter;
            _onFilter?.Invoke(filter);
            _follow = true;
            UpdateFilterButtons();
        }

        private void SetChannels(LogChannelMask mask)
        {
            _model.Channels = mask;
            _onChannels?.Invoke(_model.Channels);
            _follow = true;
        }

        private void ClearSearch()
        {
            _search.SetValueWithoutNotify(string.Empty);
            _model.Search = string.Empty;
            _follow = true;
        }

        private void OnSearchKey(KeyDownEvent evt)
        {
            if (evt.keyCode == KeyCode.Escape)
            {
                // ESC sale del campo; con el campo ya vacío, quita además el filtro de origen.
                if (_search.value.Length == 0) _model.Origin = string.Empty;
                _search.Blur();
                evt.StopPropagation();
            }
            else if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
            {
                _search.Blur();
                evt.StopPropagation();
            }
        }

        private void UpdateFilterButtons()
        {
            _shownFilter = _model.Filter;
            for (int i = 0; i < Filters.Length; i++)
            {
                Ui.Toggle(_filterButtons[i], "cc-button--selected", _model.Filter == Filters[i]);
            }
        }

        private void JumpToEnd()
        {
            _follow = true;
            _model.MarkAllRead();
            _jump.style.display = DisplayStyle.None;
            _scroll.schedule.Execute(ScrollToEnd);
        }

        private void ScrollToEnd()
        {
            Scroller s = _scroll.verticalScroller;
            s.value = s.highValue;
        }

        private void OnScrolled(float value)
        {
            Scroller s = _scroll.verticalScroller;
            bool follow = s.highValue - value <= 2f || s.highValue <= 0f;
            if (follow && !_follow) _model.MarkAllRead();
            _follow = follow;
            RefreshJump();
        }
    }
}
