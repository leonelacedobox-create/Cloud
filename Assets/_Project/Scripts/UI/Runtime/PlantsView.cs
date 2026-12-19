using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// PLANTAS DE PRODUCCIÓN en la pestaña INDUSTRIA (0.0.21): una tarjeta por planta con nivel,
    /// barra de horas-máquina, pista de hitos 10/25/50/100, reformas vigentes y la ficha de la
    /// siguiente reforma con la orden ORDENAR REFORMA.
    /// </summary>
    internal sealed class PlantsView
    {
        private readonly PlantsModel _model;
        private readonly HintLine _hints;
        private readonly Action<string> _reform;
        private readonly Label _summary;
        private readonly VisualElement _cardsHost;
        private readonly List<CardView> _cards = new List<CardView>();

        public PlantsView(PlantsModel model, HintLine hints, Action<string> reform)
        {
            _model = model;
            _hints = hints;
            _reform = reform;
            VisualElement body;
            Root = Ui.Panel("PLANTAS DE PRODUCCIÓN · NIVELES Y REFORMAS", out body, "plants");
            _summary = Ui.Text(string.Empty, "plants__summary");
            body.Add(_summary);
            _cardsHost = Ui.Box("plants__cards");
            body.Add(_cardsHost);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Visible) return;
            Ui.SetText(_summary, _model.SummaryText);
            Ui.Toggle(Root, "plants--due", _model.DueCount > 0);
            IReadOnlyList<PlantCard> cards = _model.Cards;
            while (_cards.Count < cards.Count)
            {
                int index = _cards.Count;
                var view = new CardView(() => index < _model.Cards.Count ? _model.Cards[index].PlantId : null, _reform);
                _cards.Add(view);
                _cardsHost.Add(view.Root);
                _hints.Attach(view.Root, () => index < _model.Cards.Count ? _model.Cards[index].Title + ": " + _model.Cards[index].ReformDescription : string.Empty);
            }

            for (int i = 0; i < _cards.Count; i++)
            {
                bool visible = i < cards.Count;
                _cards[i].Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible) _cards[i].Bind(cards[i]);
            }
        }

        private sealed class CardView
        {
            private readonly Label _title;
            private readonly Label _level;
            private readonly VisualElement _fill;
            private readonly Label _progress;
            private readonly VisualElement _track;
            private readonly VisualElement _trackFill;
            private readonly List<VisualElement> _marks = new List<VisualElement>();
            private readonly List<Label> _markLabels = new List<Label>();
            private readonly Label _applied;
            private readonly Label _reformTitle;
            private readonly Label _effects;
            private readonly Label _cost;
            private readonly Label _status;
            private readonly VisualElement _reformBar;
            private readonly VisualElement _reformFill;
            private readonly Button _order;

            public CardView(Func<string> plantId, Action<string> reform)
            {
                Root = Ui.Box("plant");
                VisualElement head = Ui.Box("plant__head");
                _title = Ui.Text(string.Empty, "plant__title");
                head.Add(_title);
                _level = Ui.Text(string.Empty, "plant__level");
                head.Add(_level);
                Root.Add(head);

                VisualElement bar = Ui.Box("plant__bar");
                _fill = Ui.Box("plant__fill");
                bar.Add(_fill);
                Root.Add(bar);
                _progress = Ui.Text(string.Empty, "plant__progress");
                Root.Add(_progress);

                _track = Ui.Box("plant__track");
                _trackFill = Ui.Box("plant__track-fill");
                _track.Add(_trackFill);
                Root.Add(_track);

                _applied = Ui.Text(string.Empty, "plant__applied");
                Root.Add(_applied);

                VisualElement reformBox = Ui.Box("plant__reform");
                _reformTitle = Ui.Text(string.Empty, "plant__reform-title");
                reformBox.Add(_reformTitle);
                _effects = Ui.Text(string.Empty, "plant__effects");
                reformBox.Add(_effects);
                _cost = Ui.Text(string.Empty, "plant__cost");
                reformBox.Add(_cost);
                _reformBar = Ui.Box("plant__bar", "plant__bar--reform");
                _reformFill = Ui.Box("plant__fill", "plant__fill--reform");
                _reformBar.Add(_reformFill);
                reformBox.Add(_reformBar);
                VisualElement actions = Ui.Box("actions", "plant__actions");
                _status = Ui.Text(string.Empty, "plant__status");
                actions.Add(_status);
                _order = Ui.Command("ORDENAR REFORMA", () =>
                {
                    string id = plantId();
                    if (id != null) reform(id);
                }, "plant__order");
                actions.Add(_order);
                reformBox.Add(actions);
                Root.Add(reformBox);
            }

            public VisualElement Root { get; }

            public void Bind(PlantCard c)
            {
                Ui.SetText(_title, c.Code + " · " + c.Title);
                Ui.SetText(_level, c.LevelText);
                Ui.SetWidthPercent(_fill, c.Progress);
                Ui.SetText(_progress, c.ProgressText);
                Ui.SetWidthPercent(_trackFill, c.TrackProgress);
                BindMarks(c.Marks);
                Ui.SetText(_applied, c.AppliedText);
                Ui.SetText(_reformTitle, c.ReformTitle);
                Ui.SetText(_effects, c.ReformEffects);
                Ui.SetText(_cost, c.ReformCost);
                Ui.SetText(_status, c.ReformStatus);
                _effects.style.display = c.ReformEffects.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                _cost.style.display = c.ReformCost.Length > 0 && !c.InReform ? DisplayStyle.Flex : DisplayStyle.None;
                _reformBar.style.display = c.InReform ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.SetWidthPercent(_reformFill, c.ReformProgress);
                _order.style.display = c.ReformCost.Length > 0 && !c.InReform ? DisplayStyle.Flex : DisplayStyle.None;
                _order.SetEnabled(c.CanReform);
                Ui.Toggle(Root, "plant--due", c.ReformDue);
                Ui.Toggle(Root, "plant--reform", c.InReform);
            }

            private void BindMarks(IReadOnlyList<MilestoneMarkView> marks)
            {
                while (_marks.Count < marks.Count)
                {
                    VisualElement mark = Ui.Box("plant__mark");
                    var label = Ui.Text(string.Empty, "plant__mark-label");
                    mark.Add(label);
                    _track.Add(mark);
                    _marks.Add(mark);
                    _markLabels.Add(label);
                }

                for (int i = 0; i < _marks.Count; i++)
                {
                    bool visible = i < marks.Count;
                    _marks[i].style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                    if (!visible) continue;
                    MilestoneMarkView m = marks[i];
                    _marks[i].style.left = new Length((float)(m.Position * 100), LengthUnit.Percent);
                    Ui.SetText(_markLabels[i], m.LevelText);
                    Ui.Toggle(_marks[i], "plant__mark--reached", m.Mark == MilestoneMark.Reached);
                    Ui.Toggle(_marks[i], "plant__mark--reform", m.Mark == MilestoneMark.Reforming);
                    Ui.Toggle(_marks[i], "plant__mark--done", m.Mark == MilestoneMark.Done);
                }
            }
        }
    }
}
