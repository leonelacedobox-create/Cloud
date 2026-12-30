using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes del panel de contratos hacia la cola del juego.</summary>
    internal sealed class ContractActions
    {
        public Action<string> Accept;
        public Action<string> Refuse;
        public Action<string> Deliver;
        public Action<string> Abandon;
    }

    /// <summary>
    /// Panel CONTRATOS DEL ALTO MANDO de la pestaña ARCHIVO (0.0.69): crédito con su barra y lo que abre, plazas y
    /// próximo pliego; ofertas del pliego en vigor con su objetivo, recompensa, penalización y ACEPTAR o REHUSAR;
    /// contratos en curso con barra de avance (ámbar en los límites, rojo con menos de 12 h), plazo, ENTREGAR en los de
    /// entrega y RESCINDIR; medidas en vigor, libro de contratos, diario y totales. Solo lee <see cref="ContractModel"/>.
    /// </summary>
    internal sealed class ContractPanelView
    {
        private readonly ContractModel _model;
        private readonly HintLine _hints;
        private readonly ContractActions _actions;
        private readonly Label _credit;
        private readonly VisualElement _creditFill;
        private readonly Label _creditDetail;
        private readonly Label _slots;
        private readonly Label _feedback;
        private readonly Label _offersTitle;
        private readonly Label _emptyOffers;
        private readonly VisualElement _offerList;
        private readonly Label _runsTitle;
        private readonly VisualElement _runList;
        private readonly TextList _measures;
        private readonly TextList _book;
        private readonly TextList _journal;
        private readonly Label _legacy;
        private readonly Label _totals;
        private readonly List<OfferLine> _offerLines = new List<OfferLine>();
        private readonly List<RunLine> _runLines = new List<RunLine>();
        private readonly List<string> _measureText = new List<string>();
        private static readonly string[] NoMeasures = { "NINGUNA" };
        private static readonly string[] NoBook = { "SIN CONTRATOS CERRADOS EN ESTA CAMPAÑA" };

        public ContractPanelView(ContractModel model, HintLine hints, ContractActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions;
            VisualElement body;
            Root = Ui.Panel("CONTRATOS DEL ALTO MANDO", out body, "contracts");
            _credit = Ui.Text(string.Empty, "front__heading");
            body.Add(_credit);
            VisualElement bar = Ui.Box("front__bar");
            _creditFill = Ui.Box("front__fill", "doctrine__fill");
            bar.Add(_creditFill);
            body.Add(bar);
            _creditDetail = Ui.Text(string.Empty, "front__line", "cc-wrap");
            body.Add(_creditDetail);
            _slots = Ui.Text(string.Empty, "front__note", "cc-wrap");
            body.Add(_slots);
            _feedback = Ui.Text(string.Empty, "front__note", "cc-wrap");
            body.Add(_feedback);

            _offersTitle = Ui.Text(string.Empty, "front__heading");
            body.Add(_offersTitle);
            _emptyOffers = Ui.Text(string.Empty, "front__note", "cc-wrap");
            body.Add(_emptyOffers);
            _offerList = Ui.Box("front__rows");
            body.Add(_offerList);

            _runsTitle = Ui.Text("CONTRATOS EN CURSO", "front__heading");
            body.Add(_runsTitle);
            _runList = Ui.Box("front__rows");
            body.Add(_runList);

            body.Add(Ui.Text("MEDIDAS EN VIGOR POR CONTRATOS", "front__heading"));
            _measures = new TextList(body, "front__note");
            body.Add(Ui.Text("LIBRO DE CONTRATOS", "front__heading"));
            _book = new TextList(body, "front__note");
            body.Add(Ui.Text("DIARIO DEL ENLACE", "front__heading"));
            _journal = new TextList(body, "front__note");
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
            Ui.SetText(_credit, _model.CreditText);
            Ui.SetWidthPercent(_creditFill, _model.CreditFill);
            Ui.SetText(_creditDetail, _model.CreditDetail);
            Ui.SetText(_slots, _model.SlotsText + " · " + _model.PliegoText);
            Ui.SetText(_feedback, _model.Feedback);
            _feedback.style.display = _model.Feedback.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_offersTitle, _model.OffersTitle);
            Ui.SetText(_emptyOffers, _model.EmptyOffers);
            _emptyOffers.style.display = _model.Offers.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;

            while (_offerLines.Count < _model.Offers.Count)
            {
                int index = _offerLines.Count;
                var line = new OfferLine(this, () => index < _model.Offers.Count ? _model.Offers[index] : null);
                _offerLines.Add(line);
                _offerList.Add(line.Root);
                _hints.Attach(line.Root, () => index < _model.Offers.Count ? _model.Offers[index].Description : string.Empty);
            }

            for (int i = 0; i < _offerLines.Count; i++) _offerLines[i].Bind();
            _runsTitle.style.display = _model.Runs.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            while (_runLines.Count < _model.Runs.Count)
            {
                int index = _runLines.Count;
                var line = new RunLine(this, () => index < _model.Runs.Count ? _model.Runs[index] : null);
                _runLines.Add(line);
                _runList.Add(line.Root);
            }

            for (int i = 0; i < _runLines.Count; i++) _runLines[i].Bind();
            _measureText.Clear();
            for (int i = 0; i < _model.Measures.Count; i++) _measureText.Add(_model.Measures[i].Text);
            _measures.Bind(_measureText.Count > 0 ? _measureText : (IReadOnlyList<string>)NoMeasures);
            _book.Bind(_model.Book.Count > 0 ? _model.Book : NoBook);
            _journal.Bind(_model.Journal);
            Ui.SetText(_legacy, _model.LegacyText);
            Ui.SetText(_totals, _model.TotalsText);
        }

        /// <summary>Lista de líneas de texto reutilizadas.</summary>
        private sealed class TextList
        {
            private readonly VisualElement _box;
            private readonly string _style;
            private readonly List<Label> _labels = new List<Label>();

            public TextList(VisualElement parent, string style)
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

        private sealed class OfferLine
        {
            private readonly Func<ContractOfferRow> _current;
            private readonly Label _title;
            private readonly Label _goal;
            private readonly Label _reward;
            private readonly Label _penalty;
            private readonly Label _expires;
            private readonly Button _accept;
            private readonly Button _refuse;

            public OfferLine(ContractPanelView view, Func<ContractOfferRow> current)
            {
                _current = current;
                Root = Ui.Box("front__row", "research__file");
                _title = Ui.Text(string.Empty, "front__title");
                Root.Add(_title);
                _goal = Ui.Text(string.Empty, "front__line", "cc-wrap");
                Root.Add(_goal);
                _reward = Ui.Text(string.Empty, "front__note", "cc-wrap");
                Root.Add(_reward);
                _penalty = Ui.Text(string.Empty, "front__note", "cc-wrap");
                Root.Add(_penalty);
                _expires = Ui.Text(string.Empty, "front__note");
                Root.Add(_expires);
                VisualElement buttons = Ui.Box("front__postures");
                _accept = Ui.Command("ACEPTAR", () =>
                {
                    ContractOfferRow r = _current();
                    if (r != null && r.CanAccept) view._actions.Accept?.Invoke(r.Id);
                }, "front__button");
                view._hints.Attach(_accept, () =>
                {
                    ContractOfferRow r = _current();
                    if (r == null) return string.Empty;
                    return r.CanAccept ? "ACEPTA EL CONTRATO: OCUPA UNA PLAZA Y EL PLAZO EMPIEZA AHORA. LO QUE YA SE HABÍA HECHO NO CUENTA." : r.Reason + ".";
                });
                buttons.Add(_accept);
                _refuse = Ui.Command("REHUSAR", () =>
                {
                    ContractOfferRow r = _current();
                    if (r != null) view._actions.Refuse?.Invoke(r.Id);
                }, "front__button");
                view._hints.Attach(_refuse, () => "REHÚSA LA OFERTA SIN COSTE DE CRÉDITO; NO VOLVERÁ A OFRECERSE DURANTE SU ENFRIAMIENTO.");
                buttons.Add(_refuse);
                Root.Add(buttons);
            }

            public VisualElement Root { get; }

            public void Bind()
            {
                ContractOfferRow r = _current();
                Root.style.display = r != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (r == null) return;
                Ui.SetText(_title, r.Title + " · " + r.BranchText);
                Ui.SetText(_goal, r.GoalText);
                Ui.SetText(_reward, r.RewardText);
                Ui.SetText(_penalty, r.PenaltyText);
                Ui.SetText(_expires, r.ExpiresText + (r.Reason.Length > 0 ? " · " + r.Reason : string.Empty));
                _accept.SetEnabled(r.CanAccept);
            }
        }

        private sealed class RunLine
        {
            private readonly Func<ContractRunRow> _current;
            private readonly Label _title;
            private readonly Label _progress;
            private readonly VisualElement _fill;
            private readonly Label _deadline;
            private readonly Label _terms;
            private readonly Button _deliver;
            private readonly Button _abandon;

            public RunLine(ContractPanelView view, Func<ContractRunRow> current)
            {
                _current = current;
                Root = Ui.Box("front__row", "research__file");
                _title = Ui.Text(string.Empty, "front__title");
                Root.Add(_title);
                _progress = Ui.Text(string.Empty, "front__line", "cc-wrap");
                Root.Add(_progress);
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill", "doctrine__fill");
                bar.Add(_fill);
                Root.Add(bar);
                _deadline = Ui.Text(string.Empty, "front__line");
                Root.Add(_deadline);
                _terms = Ui.Text(string.Empty, "front__note", "cc-wrap");
                Root.Add(_terms);
                VisualElement buttons = Ui.Box("front__postures");
                _deliver = Ui.Command("ENTREGAR", () =>
                {
                    ContractRunRow r = _current();
                    if (r != null && r.CanDeliver) view._actions.Deliver?.Invoke(r.Id);
                }, "front__button");
                view._hints.Attach(_deliver, () => "ENTREGA DE BASE CENTRAL LO QUE FALTA O LO QUE HAYA; SE ADMITEN ENTREGAS PARCIALES HASTA EL PLAZO.");
                buttons.Add(_deliver);
                _abandon = Ui.Command("RESCINDIR", () =>
                {
                    ContractRunRow r = _current();
                    if (r != null) view._actions.Abandon?.Invoke(r.Id);
                }, "front__button");
                view._hints.Attach(_abandon, () =>
                {
                    ContractRunRow r = _current();
                    return r == null ? string.Empty : "RESCINDE EL CONTRATO: CUENTA COMO INCUMPLIDO. " + r.PenaltyText + ".";
                });
                buttons.Add(_abandon);
                Root.Add(buttons);
            }

            public VisualElement Root { get; }

            public void Bind()
            {
                ContractRunRow r = _current();
                Root.style.display = r != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (r == null) return;
                Ui.SetText(_title, r.Title);
                Ui.SetText(_progress, r.ProgressText);
                Ui.SetWidthPercent(_fill, r.Fill);
                Ui.Toggle(_fill, "contracts__fill--limit", r.Limit);
                Ui.Toggle(_fill, "contracts__fill--urgent", r.Urgent);
                Ui.SetText(_deadline, r.DeadlineText);
                Ui.Toggle(_deadline, "front__sts--amber", r.Urgent);
                Ui.SetText(_terms, r.RewardText + " · " + r.PenaltyText);
                _deliver.style.display = r.Delivery ? DisplayStyle.Flex : DisplayStyle.None;
                _deliver.text = r.Delivery ? r.DeliverLabel : "ENTREGAR";
                _deliver.SetEnabled(r.CanDeliver);
            }
        }
    }
}
