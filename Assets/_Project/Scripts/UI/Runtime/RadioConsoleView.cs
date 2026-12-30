using System;
using System.Collections.Generic;
using Retaguardia.Core.Logging;
using Retaguardia.Presentation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Consola de radio inferior. Recicla etiquetas, colorea por precedencia y sigue al
    /// último parte salvo que el operador se haya desplazado hacia arriba.
    /// </summary>
    internal sealed class RadioConsoleView
    {
        private static readonly RadioFilter[] Filters = { RadioFilter.All, RadioFilter.Priority, RadioFilter.Critical };
        private static readonly string[] FilterLabels = { "TODO", "PRIORITARIOS", "CRÍTICOS" };

        private readonly RadioConsoleModel _model;
        private readonly ScrollView _scroll;
        private readonly List<Label> _labels = new List<Label>();
        private readonly Button[] _filterButtons = new Button[Filters.Length];
        private readonly Label _counter;
        private int _seenRevision = -1;
        private bool _follow = true;
        private readonly Action<RadioFilter> _onFilter;
        private RadioFilter _shownFilter;

        /// <param name="onFilter">0.0.71: el filtro elegido pasa al ajuste PARTES EN CONSOLA.</param>
        public RadioConsoleView(RadioConsoleModel model, Action<RadioFilter> onFilter = null)
        {
            _model = model;
            _onFilter = onFilter;
            Root = Ui.Box("radio");
            VisualElement head = Ui.Box("radio__head");
            head.Add(Ui.Text("CONSOLA DE RADIO · RED DE MANDO", "radio__title"));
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

            Root.Add(head);
            _scroll = Ui.Scroll("radio__scroll");
            _scroll.verticalScroller.valueChanged += OnScrolled;
            Root.Add(_scroll);
            Root.RegisterCallback<PointerDownEvent>(_ => _model.AcknowledgeAlert());
            UpdateFilterButtons();
        }

        public VisualElement Root { get; }

        /// <summary>Etiqueta de ayuda contextual alojada en la cabecera.</summary>
        public Label Hint { get; }

        public void Refresh()
        {
            Ui.Toggle(Root, "radio--alert", _model.HasPendingAlert && _model.PendingAlert >= Precedence.Immediate);
            Ui.Toggle(Root, "radio--quiet", _model.QuietRoutine);
            if (_shownFilter != _model.Filter) UpdateFilterButtons();
            if (_seenRevision == _model.Revision) return;
            _seenRevision = _model.Revision;
            IReadOnlyList<RadioLine> lines = _model.Lines;
            while (_labels.Count < lines.Count)
            {
                Label label = Ui.Text(string.Empty, "radio__line");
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
                Ui.SetText(label, line.Text);
                Ui.Toggle(label, "radio__line--priority", line.Precedence == Precedence.Priority);
                Ui.Toggle(label, "radio__line--immediate", line.Precedence == Precedence.Immediate);
                Ui.Toggle(label, "radio__line--flash", line.Precedence == Precedence.Flash);
            }

            Ui.SetText(_counter, lines.Count + " PARTES");
            if (_follow) _scroll.schedule.Execute(ScrollToEnd);
        }

        private void SetFilter(RadioFilter filter)
        {
            _model.Filter = filter;
            _onFilter?.Invoke(filter);
            _follow = true;
            UpdateFilterButtons();
        }

        private void UpdateFilterButtons()
        {
            _shownFilter = _model.Filter;
            for (int i = 0; i < Filters.Length; i++)
            {
                Ui.Toggle(_filterButtons[i], "cc-button--selected", _model.Filter == Filters[i]);
            }
        }

        private void ScrollToEnd()
        {
            Scroller s = _scroll.verticalScroller;
            s.value = s.highValue;
        }

        private void OnScrolled(float value)
        {
            Scroller s = _scroll.verticalScroller;
            _follow = s.highValue - value <= 2f || s.highValue <= 0f;
        }
    }
}
