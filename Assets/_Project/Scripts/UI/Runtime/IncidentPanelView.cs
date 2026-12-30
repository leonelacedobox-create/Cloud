using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Panel CENTRO DE OPERACIONES TÁCTICAS de la pestaña MANDO (0.0.66): cadencia de incidentes, una tarjeta por
    /// incidente abierto con el parte del puesto, la barra de plazo (en rojo los últimos 30 minutos) y un botón por
    /// opción con su coste, su riesgo y sus consecuencias; efectos de incidentes en vigor, resultado de la última orden,
    /// diario y totales.
    /// </summary>
    internal sealed class IncidentPanelView
    {
        private readonly IncidentModel _model;
        private readonly HintLine _hints;
        private readonly Action<IncidentRow, int> _order;
        private readonly Label _header;
        private readonly Label _cadence;
        private readonly Label _feedback;
        private readonly Label _totals;
        private readonly Label _empty;
        private readonly VisualElement _list;
        private readonly VisualElement _effects;
        private readonly Label _effectsHeading;
        private readonly VisualElement _journal;
        private readonly List<IncidentCard> _cards = new List<IncidentCard>();
        private readonly List<Label> _effectLines = new List<Label>();
        private readonly List<Label> _journalLines = new List<Label>();

        public IncidentPanelView(IncidentModel model, HintLine hints, Action<IncidentRow, int> order)
        {
            _model = model;
            _hints = hints;
            _order = order;
            VisualElement body;
            Root = Ui.Panel("CENTRO DE OPERACIONES TÁCTICAS · INCIDENTES", out body);
            _header = Ui.Text(string.Empty, "front__heading");
            body.Add(_header);
            _cadence = Ui.Text(string.Empty, "front__note", "cc-wrap");
            body.Add(_cadence);
            _feedback = Ui.Text(string.Empty, "front__note", "cc-wrap");
            body.Add(_feedback);
            _empty = Ui.Text("SIN INCIDENTES PENDIENTES DE ORDEN DEL MANDO.", "cc-dim", "cc-wrap");
            body.Add(_empty);
            _list = Ui.Box("front__rows");
            body.Add(_list);
            _effectsHeading = Ui.Text("EFECTOS EN VIGOR", "front__heading");
            body.Add(_effectsHeading);
            _effects = Ui.Box("front__rows");
            body.Add(_effects);
            body.Add(Ui.Text("DIARIO DEL CENTRO", "front__heading"));
            _journal = Ui.Box("front__rows");
            body.Add(_journal);
            _totals = Ui.Text(string.Empty, "front__note");
            body.Add(_totals);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Visible) return;
            Ui.SetText(_header, _model.HeaderText);
            Ui.Toggle(_header, "front__sts--red", _model.Urgent);
            Ui.SetText(_cadence, _model.CadenceText);
            Ui.SetText(_feedback, _model.Feedback);
            _feedback.style.display = _model.Feedback.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_totals, _model.TotalsText);
            IReadOnlyList<IncidentRow> rows = _model.Rows;
            _empty.style.display = rows.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            while (_cards.Count < rows.Count)
            {
                int index = _cards.Count;
                var card = new IncidentCard(this, () => index < _model.Rows.Count ? _model.Rows[index] : null);
                _cards.Add(card);
                _list.Add(card.Root);
            }

            for (int i = 0; i < _cards.Count; i++) _cards[i].Bind();
            Lines(_effects, _effectLines, _model.Effects);
            bool effects = _model.Effects.Count > 0;
            _effectsHeading.style.display = effects ? DisplayStyle.Flex : DisplayStyle.None;
            _effects.style.display = effects ? DisplayStyle.Flex : DisplayStyle.None;
            Lines(_journal, _journalLines, _model.Journal);
        }

        private static void Lines(VisualElement host, List<Label> labels, IReadOnlyList<string> text)
        {
            while (labels.Count < text.Count)
            {
                Label l = Ui.Text(string.Empty, "front__note", "cc-wrap");
                labels.Add(l);
                host.Add(l);
            }

            for (int i = 0; i < labels.Count; i++)
            {
                bool visible = i < text.Count;
                labels[i].style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible) Ui.SetText(labels[i], text[i]);
            }
        }

        private sealed class IncidentCard
        {
            private readonly IncidentPanelView _view;
            private readonly Func<IncidentRow> _current;
            private readonly Label _title;
            private readonly Label _report;
            private readonly Label _deadline;
            private readonly VisualElement _fill;
            private readonly VisualElement _options;
            private readonly List<OptionLine> _lines = new List<OptionLine>();

            public IncidentCard(IncidentPanelView view, Func<IncidentRow> current)
            {
                _view = view;
                _current = current;
                Root = Ui.Box("front__row", "research__file");
                _title = Ui.Text(string.Empty, "front__title");
                Root.Add(_title);
                _report = Ui.Text(string.Empty, "front__line", "cc-wrap");
                Root.Add(_report);
                _deadline = Ui.Text(string.Empty, "front__line");
                Root.Add(_deadline);
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill", "doctrine__fill");
                bar.Add(_fill);
                Root.Add(bar);
                _options = Ui.Box("front__rows");
                Root.Add(_options);
            }

            public VisualElement Root { get; }

            public void Bind()
            {
                IncidentRow r = _current();
                Root.style.display = r != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (r == null) return;
                Ui.SetText(_title, r.Code + " · " + r.Name + " · " + r.BranchText);
                Ui.SetText(_report, r.Report);
                Ui.SetText(_deadline, r.DeadlineText);
                Ui.Toggle(_deadline, "front__sts--red", r.Urgent);
                Ui.Toggle(_deadline, "front__sts--amber", !r.Urgent);
                Ui.SetWidthPercent(_fill, r.Fill);
                while (_lines.Count < r.Options.Count)
                {
                    int index = _lines.Count;
                    var line = new OptionLine(_view, _current, index);
                    _lines.Add(line);
                    _options.Add(line.Root);
                }

                for (int i = 0; i < _lines.Count; i++) _lines[i].Bind();
            }
        }

        private sealed class OptionLine
        {
            private readonly Func<IncidentRow> _current;
            private readonly int _index;
            private readonly Label _terms;
            private readonly Label _outcome;
            private readonly Button _action;

            public OptionLine(IncidentPanelView view, Func<IncidentRow> current, int index)
            {
                _current = current;
                _index = index;
                Root = Ui.Box("front__row");
                VisualElement buttons = Ui.Box("front__postures");
                _action = Ui.Command(string.Empty, () =>
                {
                    IncidentOptionRow o = Option();
                    if (o == null || !o.CanChoose) return;
                    view._order?.Invoke(_current(), _index);
                }, "front__button");
                view._hints.Attach(_action, () =>
                {
                    IncidentOptionRow o = Option();
                    if (o == null) return string.Empty;
                    return o.CanChoose ? "ORDENA ESTA OPCIÓN: SE COBRA EL COSTE EN BASE CENTRAL Y LAS CONSECUENCIAS SE APLICAN EN EL ACTO." : o.Reason + ".";
                });
                buttons.Add(_action);
                Root.Add(buttons);
                _terms = Ui.Text(string.Empty, "front__note");
                Root.Add(_terms);
                _outcome = Ui.Text(string.Empty, "front__note", "cc-wrap");
                Root.Add(_outcome);
            }

            public VisualElement Root { get; }

            private IncidentOptionRow Option()
            {
                IncidentRow r = _current();
                return r != null && _index < r.Options.Count ? r.Options[_index] : null;
            }

            public void Bind()
            {
                IncidentOptionRow o = Option();
                Root.style.display = o != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (o == null) return;
                _action.text = o.Label;
                _action.SetEnabled(o.CanChoose);
                Ui.SetText(_terms, o.CanChoose ? o.TermsText : o.TermsText + " · " + o.Reason);
                Ui.Toggle(_terms, "front__sts--amber", o.IsDefault);
                Ui.SetText(_outcome, o.OutcomeText);
            }
        }
    }
}
