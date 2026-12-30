using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using Retaguardia.Progression.Executive;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Panel GABINETE DEL MANDO de la pestaña MANDO (0.0.65): plazas en uso, órdenes en vigor y secuelas, una fila por
    /// orden ejecutiva con su situación, su barra de vigencia o de enfriamiento, sus medidas, su secuela y sus
    /// condiciones, con CURSAR o REVOCAR, el resultado de la última orden y el diario del gabinete.
    /// </summary>
    internal sealed class ExecutivePanelView
    {
        private readonly ExecutiveModel _model;
        private readonly HintLine _hints;
        private readonly Action<ExecutiveOrderRow> _order;
        private readonly Label _header;
        private readonly Label _active;
        private readonly Label _feedback;
        private readonly Label _totals;
        private readonly VisualElement _list;
        private readonly VisualElement _journal;
        private readonly List<OrderLine> _lines = new List<OrderLine>();
        private readonly List<Label> _journalLines = new List<Label>();

        public ExecutivePanelView(ExecutiveModel model, HintLine hints, Action<ExecutiveOrderRow> order)
        {
            _model = model;
            _hints = hints;
            _order = order;
            VisualElement body;
            Root = Ui.Panel("GABINETE DEL MANDO · ÓRDENES EJECUTIVAS", out body, "panel--grow");
            _header = Ui.Text(string.Empty, "front__heading");
            body.Add(_header);
            _active = Ui.Text(string.Empty, "front__line", "cc-wrap");
            body.Add(_active);
            _feedback = Ui.Text(string.Empty, "front__note", "cc-wrap");
            body.Add(_feedback);
            ScrollView scroll = Ui.Scroll("list");
            _list = scroll;
            body.Add(scroll);
            _journal = Ui.Box("front__rows");
            body.Add(Ui.Text("DIARIO DEL GABINETE", "front__heading"));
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
            Ui.SetText(_active, _model.ActiveText);
            Ui.SetText(_feedback, _model.Feedback);
            _feedback.style.display = _model.Feedback.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_totals, _model.TotalsText);
            IReadOnlyList<ExecutiveOrderRow> rows = _model.Rows;
            while (_lines.Count < rows.Count)
            {
                int index = _lines.Count;
                var line = new OrderLine(this, () => index < _model.Rows.Count ? _model.Rows[index] : null);
                _lines.Add(line);
                _list.Add(line.Root);
                _hints.Attach(line.Root, () => index < _model.Rows.Count ? _model.Rows[index].Description : string.Empty);
            }

            for (int i = 0; i < _lines.Count; i++) _lines[i].Bind();
            IReadOnlyList<string> journal = _model.Journal;
            while (_journalLines.Count < journal.Count)
            {
                Label l = Ui.Text(string.Empty, "front__note");
                _journalLines.Add(l);
                _journal.Add(l);
            }

            for (int i = 0; i < _journalLines.Count; i++)
            {
                bool visible = i < journal.Count;
                _journalLines[i].style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible) Ui.SetText(_journalLines[i], journal[i]);
            }
        }

        private sealed class OrderLine
        {
            private readonly Func<ExecutiveOrderRow> _current;
            private readonly Label _title;
            private readonly Label _status;
            private readonly VisualElement _fill;
            private readonly Label _legend;
            private readonly Label _after;
            private readonly Label _terms;
            private readonly Button _action;

            public OrderLine(ExecutivePanelView view, Func<ExecutiveOrderRow> current)
            {
                _current = current;
                Root = Ui.Box("front__row", "research__file");
                _title = Ui.Text(string.Empty, "front__title");
                Root.Add(_title);
                _status = Ui.Text(string.Empty, "front__line");
                Root.Add(_status);
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill", "doctrine__fill");
                bar.Add(_fill);
                Root.Add(bar);
                _legend = Ui.Text(string.Empty, "front__line");
                Root.Add(_legend);
                _after = Ui.Text(string.Empty, "front__note");
                Root.Add(_after);
                _terms = Ui.Text(string.Empty, "front__note");
                Root.Add(_terms);
                VisualElement buttons = Ui.Box("front__postures");
                _action = Ui.Command("CURSAR", () =>
                {
                    ExecutiveOrderRow r = _current();
                    if (r == null || (!r.CanIssue && !r.CanRevoke)) return;
                    view._order?.Invoke(r);
                }, "front__button");
                view._hints.Attach(_action, () =>
                {
                    ExecutiveOrderRow r = _current();
                    if (r == null) return string.Empty;
                    if (r.CanRevoke) return "CESA LA ORDEN AHORA: LAS MEDIDAS DEJAN DE REGIR, EMPIEZA LA SECUELA Y EL ENFRIAMIENTO COMPLETO.";
                    return r.CanIssue ? "CURSA LA ORDEN: SE COBRA EL COSTE EN BASE CENTRAL Y LAS MEDIDAS RIGEN EN EL ACTO." : r.Reason + ".";
                });
                buttons.Add(_action);
                Root.Add(buttons);
            }

            public VisualElement Root { get; }

            public void Bind()
            {
                ExecutiveOrderRow r = _current();
                Root.style.display = r != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (r == null) return;
                Ui.SetText(_title, r.Abbr + " · " + r.Name + " · " + r.BranchText);
                Ui.SetText(_status, r.StatusText);
                Ui.Toggle(_status, "front__sts--green", r.Status == ExecutiveStatus.Active);
                Ui.Toggle(_status, "front__sts--amber", r.Status == ExecutiveStatus.Aftermath || r.Status == ExecutiveStatus.Cooldown);
                Ui.SetWidthPercent(_fill, r.Fill);
                Ui.SetText(_legend, r.LegendText);
                Ui.SetText(_after, r.AfterText);
                _after.style.display = r.AfterText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.SetText(_terms, r.TermsText);
                Ui.Toggle(Root, "research__file--locked", r.Status == ExecutiveStatus.Locked);
                Ui.Toggle(Root, "research__file--closed", r.Status == ExecutiveStatus.Active);
                _action.text = r.ActionLabel;
                _action.SetEnabled(r.CanIssue || r.CanRevoke);
            }
        }
    }
}
