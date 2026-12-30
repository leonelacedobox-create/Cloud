using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes del panel de la Jefatura de Estado Mayor.</summary>
    internal sealed class HqStaffActions
    {
        public Action<StaffArea> Toggle;
        public Action<int> Approve;
        public Action<int> Decline;
    }

    /// <summary>
    /// Panel JEFATURA DE ESTADO MAYOR de la pestaña MANDO (0.0.70): cabecera con las delegadas y las propuestas abiertas;
    /// una fila por competencia con DELEGAR o REASUMIR; propuestas abiertas con su motivo y APROBAR o DENEGAR; último
    /// parte de Estado Mayor, serie de valoración y asesoría de repliegue (ámbar cuando lo aconseja); diario y totales.
    /// Solo lee <see cref="HqStaffModel"/>.
    /// </summary>
    internal sealed class HqStaffPanelView
    {
        private readonly HqStaffModel _model;
        private readonly HintLine _hints;
        private readonly HqStaffActions _actions;
        private readonly Label _header;
        private readonly Label _feedback;
        private readonly VisualElement _areas;
        private readonly Label _emptyProposals;
        private readonly VisualElement _proposalList;
        private readonly Label _reportTitle;
        private readonly Lines _report;
        private readonly Label _series;
        private readonly Label _advice;
        private readonly Lines _journal;
        private readonly Label _legacy;
        private readonly Label _totals;
        private readonly List<AreaLine> _areaLines = new List<AreaLine>();
        private readonly List<ProposalLine> _proposalLines = new List<ProposalLine>();

        public HqStaffPanelView(HqStaffModel model, HintLine hints, HqStaffActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions;
            VisualElement body;
            Root = Ui.Panel("JEFATURA DE ESTADO MAYOR", out body, "staff");
            _header = Ui.Text(string.Empty, "front__heading", "cc-wrap");
            body.Add(_header);
            _feedback = Ui.Text(string.Empty, "front__note", "cc-wrap");
            body.Add(_feedback);
            body.Add(Ui.Text("COMPETENCIAS", "front__heading"));
            _areas = Ui.Box("front__rows");
            body.Add(_areas);
            body.Add(Ui.Text("PROPUESTAS AL MANDO", "front__heading"));
            _emptyProposals = Ui.Text(string.Empty, "front__note", "cc-wrap");
            body.Add(_emptyProposals);
            _proposalList = Ui.Box("front__rows");
            body.Add(_proposalList);
            _reportTitle = Ui.Text(string.Empty, "front__heading", "cc-wrap");
            body.Add(_reportTitle);
            _report = new Lines(body, "front__line");
            _series = Ui.Text(string.Empty, "front__note", "cc-wrap");
            body.Add(_series);
            _advice = Ui.Text(string.Empty, "front__line", "cc-wrap");
            body.Add(_advice);
            body.Add(Ui.Text("DIARIO DE LA JEFATURA", "front__heading"));
            _journal = new Lines(body, "front__note");
            _legacy = Ui.Text(string.Empty, "front__note", "cc-wrap");
            body.Add(_legacy);
            _totals = Ui.Text(string.Empty, "front__note", "cc-wrap");
            body.Add(_totals);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Visible) return;
            Ui.SetText(_header, _model.HeaderText);
            Ui.SetText(_feedback, _model.Feedback);
            _feedback.style.display = _model.Feedback.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            while (_areaLines.Count < _model.Delegations.Count)
            {
                int index = _areaLines.Count;
                var line = new AreaLine(this, () => index < _model.Delegations.Count ? _model.Delegations[index] : null);
                _areaLines.Add(line);
                _areas.Add(line.Root);
                _hints.Attach(line.Root, () => index < _model.Delegations.Count ? _model.Delegations[index].Description : string.Empty);
            }

            for (int i = 0; i < _areaLines.Count; i++) _areaLines[i].Bind();
            Ui.SetText(_emptyProposals, _model.EmptyProposals);
            _emptyProposals.style.display = _model.Proposals.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            while (_proposalLines.Count < _model.Proposals.Count)
            {
                int index = _proposalLines.Count;
                var line = new ProposalLine(this, () => index < _model.Proposals.Count ? _model.Proposals[index] : null);
                _proposalLines.Add(line);
                _proposalList.Add(line.Root);
            }

            for (int i = 0; i < _proposalLines.Count; i++) _proposalLines[i].Bind();
            Ui.SetText(_reportTitle, _model.ReportTitle);
            _report.Bind(_model.ReportLines);
            Ui.SetText(_series, _model.SeriesText);
            _series.style.display = _model.SeriesText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_advice, _model.AdviceText);
            Ui.Toggle(_advice, "front__sts--amber", _model.AdviceRegroup);
            _journal.Bind(_model.Journal);
            Ui.SetText(_legacy, _model.LegacyText);
            _legacy.style.display = _model.LegacyText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_totals, _model.TotalsText);
        }

        private sealed class Lines
        {
            private readonly VisualElement _box;
            private readonly string _style;
            private readonly List<Label> _labels = new List<Label>();

            public Lines(VisualElement parent, string style)
            {
                _box = Ui.Box("front__rows");
                _style = style;
                parent.Add(_box);
            }

            public void Bind(IReadOnlyList<string> lines)
            {
                while (_labels.Count < lines.Count)
                {
                    Label l = Ui.Text(string.Empty, _style, "cc-wrap");
                    _labels.Add(l);
                    _box.Add(l);
                }

                for (int i = 0; i < _labels.Count; i++)
                {
                    bool visible = i < lines.Count;
                    _labels[i].style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                    if (visible) Ui.SetText(_labels[i], lines[i]);
                }
            }
        }

        private sealed class AreaLine
        {
            private readonly Func<HqDelegationRow> _current;
            private readonly Label _title;
            private readonly Label _status;
            private readonly Button _toggle;

            public AreaLine(HqStaffPanelView view, Func<HqDelegationRow> current)
            {
                _current = current;
                Root = Ui.Box("front__row", "staff__area");
                _title = Ui.Text(string.Empty, "front__title");
                Root.Add(_title);
                _status = Ui.Text(string.Empty, "front__line");
                Root.Add(_status);
                VisualElement buttons = Ui.Box("front__postures");
                _toggle = Ui.Command("DELEGAR", () =>
                {
                    HqDelegationRow r = _current();
                    if (r != null) view._actions?.Toggle?.Invoke(r.Area);
                }, "front__button");
                view._hints.Attach(_toggle, () =>
                {
                    HqDelegationRow r = _current();
                    if (r == null) return string.Empty;
                    return r.Delegated
                        ? "EL MANDO REASUME LA COMPETENCIA: LA JEFATURA DEJA DE ACTUAR Y ELEVA PROPUESTAS EN SU LUGAR."
                        : "DELEGA LA COMPETENCIA: LA JEFATURA ACTÚA EN CADA REVISIÓN CON LAS MISMAS ÓRDENES DEL MANDO.";
                });
                buttons.Add(_toggle);
                Root.Add(buttons);
            }

            public VisualElement Root { get; }

            public void Bind()
            {
                HqDelegationRow r = _current();
                Root.style.display = r != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (r == null) return;
                Ui.SetText(_title, r.Abbr + " · " + r.Name);
                Ui.SetText(_status, r.StatusText);
                Ui.Toggle(_status, "front__sts--green", r.Delegated);
                _toggle.text = r.ActionLabel;
            }
        }

        private sealed class ProposalLine
        {
            private readonly Func<HqProposalRow> _current;
            private readonly Label _title;
            private readonly Label _text;
            private readonly Label _reason;

            public ProposalLine(HqStaffPanelView view, Func<HqProposalRow> current)
            {
                _current = current;
                Root = Ui.Box("front__row", "staff__proposal");
                _title = Ui.Text(string.Empty, "front__title");
                Root.Add(_title);
                _text = Ui.Text(string.Empty, "front__line", "cc-wrap");
                Root.Add(_text);
                _reason = Ui.Text(string.Empty, "front__note", "cc-wrap");
                Root.Add(_reason);
                VisualElement buttons = Ui.Box("front__postures");
                Button approve = Ui.Command("APROBAR", () =>
                {
                    HqProposalRow r = _current();
                    if (r != null) view._actions?.Approve?.Invoke(r.Number);
                }, "front__button");
                view._hints.Attach(approve, () => "CURSA LA ORDEN PROPUESTA EN EL ACTO; LA OFICINA CORRESPONDIENTE LA COMPRUEBA.");
                buttons.Add(approve);
                Button decline = Ui.Command("DENEGAR", () =>
                {
                    HqProposalRow r = _current();
                    if (r != null) view._actions?.Decline?.Invoke(r.Number);
                }, "front__button");
                view._hints.Attach(decline, () => "DENIEGA LA PROPUESTA: LA JEFATURA NO LA REPITE DURANTE " + view._model.DeclineHours + " H.");
                buttons.Add(decline);
                Root.Add(buttons);
            }

            public VisualElement Root { get; }

            public void Bind()
            {
                HqProposalRow r = _current();
                Root.style.display = r != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (r == null) return;
                Ui.SetText(_title, r.Title);
                Ui.SetText(_text, r.Text);
                Ui.SetText(_reason, r.Reason);
            }
        }
    }
}
