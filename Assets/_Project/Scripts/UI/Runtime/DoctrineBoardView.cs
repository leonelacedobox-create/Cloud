using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Modo CUADRO DE MANDO de la columna derecha de la pestaña DOCTRINA (0.0.68): índice doctrinal con su barra y su
    /// serie diaria en columnas, reparto de la ganancia por permanencia en una barra de tres tramos, aviso de dependencia
    /// o de pérdida, recomendación con su motivo y el botón para atenderla, una ficha por área con su índice, su serie y
    /// sus indicadores (ganancia total, tramos por permanencia, orígenes de mayor peso y nota), los orígenes del último
    /// corte, los cambios con su causa y el último parte doctrinal. Solo lee <see cref="DoctrineBoardModel"/>.
    /// </summary>
    internal sealed class DoctrineBoardView
    {
        private readonly DoctrineBoardModel _model;
        private readonly HintLine _hints;
        private readonly Action _follow;
        private readonly Label _header;
        private readonly Label _index;
        private readonly VisualElement _indexFill;
        private readonly VisualElement _seriesHost;
        private readonly List<VisualElement> _seriesBars = new List<VisualElement>();
        private readonly Label _seriesText;
        private readonly VisualElement _permanent;
        private readonly VisualElement _campaign;
        private readonly VisualElement _transient;
        private readonly Label _shares;
        private readonly Label _warning;
        private readonly Label _recoTitle;
        private readonly Label _recoReason;
        private readonly Button _followButton;
        private readonly Label _feedback;
        private readonly VisualElement _areaHost;
        private readonly List<AreaBlock> _areas = new List<AreaBlock>();
        private readonly VisualElement _originHost;
        private readonly List<Label> _origins = new List<Label>();
        private readonly Label _noChanges;
        private readonly VisualElement _changeHost;
        private readonly List<Label> _changes = new List<Label>();
        private readonly Label _reportTitle;
        private readonly Label _reportText;
        private readonly Label _closes;
        private readonly Label _totals;
        private string _shape = string.Empty;

        public DoctrineBoardView(DoctrineBoardModel model, HintLine hints, Action follow)
        {
            _model = model;
            _hints = hints;
            _follow = follow;
            Root = Ui.Box("research__documents", "doctrine__board");

            VisualElement body;
            Root.Add(Ui.Panel("CUADRO DE MANDO DOCTRINAL", out body, "front__panel", "research__panel"));
            _header = Ui.Text(string.Empty, "front__note");
            body.Add(_header);
            _index = Ui.Text(string.Empty, "front__title");
            hints.Attach(_index, () => "NOTA MEDIA DE LAS ÁREAS. CADA INDICADOR PUNTÚA SOLO SU GANANCIA PERMANENTE (DOCTRINA, ÁRBOL, CONDECORACIONES, ARCHIVO) FRENTE A SU OBJETIVO.");
            body.Add(_index);
            VisualElement bar = Ui.Box("front__bar");
            _indexFill = Ui.Box("front__fill", "doctrine__fill");
            bar.Add(_indexFill);
            body.Add(bar);
            _seriesHost = Ui.Box("board__series");
            body.Add(_seriesHost);
            _seriesText = Ui.Text(string.Empty, "front__note");
            body.Add(_seriesText);
            VisualElement tiers = Ui.Box("front__bar", "board__tiers");
            _permanent = Ui.Box("board__tier", "board__tier--permanent");
            _campaign = Ui.Box("board__tier", "board__tier--campaign");
            _transient = Ui.Box("board__tier", "board__tier--transient");
            tiers.Add(_permanent);
            tiers.Add(_campaign);
            tiers.Add(_transient);
            body.Add(tiers);
            _shares = Ui.Text(string.Empty, "front__line");
            hints.Attach(_shares, () => "REPARTO DE LA GANANCIA POSITIVA DE TODOS LOS INDICADORES, PONDERADA POR SU OBJETIVO: LO PERMANENTE PASA DE CAMPAÑA EN CAMPAÑA; LO DE CAMPAÑA SE PIERDE CON EL REPLIEGUE; LO TRANSITORIO VENCE EN HORAS O DÍAS.");
            body.Add(_shares);
            _warning = Ui.Text(string.Empty, "front__line", "front__sts--amber");
            body.Add(_warning);

            Root.Add(Ui.Panel("RECOMENDACIÓN DEL CUADRO", out body, "front__panel", "board__reco"));
            _recoTitle = Ui.Text(string.Empty, "front__title");
            body.Add(_recoTitle);
            _recoReason = Ui.Text(string.Empty, "front__line");
            body.Add(_recoReason);
            VisualElement buttons = Ui.Box("front__postures");
            _followButton = Ui.Command("ATENDER", () =>
            {
                if (_model.CanFollow) _follow?.Invoke();
            }, "front__button");
            hints.Attach(_followButton, () => "PONE EL EXPEDIENTE EN LA MESA DE REDACCIÓN O ADOPTA EL RANGO DE LA NORMA RECOMENDADA. EMPIEZA POR EL ÁREA DE MENOR ÍNDICE.");
            buttons.Add(_followButton);
            body.Add(buttons);
            _feedback = Ui.Text(string.Empty, "front__note");
            body.Add(_feedback);

            _areaHost = Ui.Box("research__branches");
            Root.Add(_areaHost);

            Root.Add(Ui.Panel("ORÍGENES DEL ÚLTIMO CORTE", out body, "front__panel"));
            _originHost = Ui.Box("front__contacts");
            body.Add(_originHost);

            Root.Add(Ui.Panel("CAMBIOS CON CAUSA", out body, "front__panel"));
            _noChanges = Ui.Text("NINGÚN CAMBIO ANOTADO DESDE LA ENTRADA EN SERVICIO.", "front__note");
            body.Add(_noChanges);
            _changeHost = Ui.Box("front__contacts");
            body.Add(_changeHost);

            Root.Add(Ui.Panel("PARTE DOCTRINAL", out body, "front__panel"));
            _reportTitle = Ui.Text(string.Empty, "front__heading");
            body.Add(_reportTitle);
            _reportText = Ui.Text(string.Empty, "front__line");
            body.Add(_reportText);
            _closes = Ui.Text(string.Empty, "front__note");
            body.Add(_closes);
            _totals = Ui.Text(string.Empty, "front__note");
            body.Add(_totals);
        }

        public VisualElement Root { get; }

        private void Rebuild(DoctrineBoardModel m)
        {
            _areaHost.Clear();
            _areas.Clear();
            for (int i = 0; i < m.Areas.Count; i++)
            {
                var block = new AreaBlock(this, m.Areas[i].Name, m.Areas[i].Indicators.Count, m.Areas[i].Series.Count);
                _areas.Add(block);
                _areaHost.Add(block.Root);
            }

            Bars(_seriesHost, _seriesBars, m.Series.Count);
            Lines(_originHost, _origins, m.Origins.Count);
            Lines(_changeHost, _changes, m.Changes.Count);
        }

        private static void Bars(VisualElement host, List<VisualElement> bars, int count)
        {
            host.Clear();
            bars.Clear();
            for (int i = 0; i < count; i++)
            {
                VisualElement slot = Ui.Box("board__slot");
                VisualElement fill = Ui.Box("board__column");
                slot.Add(fill);
                bars.Add(fill);
                host.Add(slot);
            }

            host.style.display = count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private static void Lines(VisualElement host, List<Label> lines, int count)
        {
            host.Clear();
            lines.Clear();
            for (int i = 0; i < count; i++)
            {
                Label line = Ui.Text(string.Empty, "front__contact");
                lines.Add(line);
                host.Add(line);
            }
        }

        public void Refresh()
        {
            DoctrineBoardModel m = _model;
            if (!m.Visible) return;
            string shape = m.Shape();
            if (shape != _shape)
            {
                _shape = shape;
                Rebuild(m);
            }

            Ui.SetText(_header, m.HeaderText);
            Ui.SetText(_index, m.IndexText);
            Ui.SetWidthPercent(_indexFill, m.IndexFill);
            for (int i = 0; i < _seriesBars.Count && i < m.Series.Count; i++) Ui.SetHeightPercent(_seriesBars[i], Math.Max(0.02, m.Series[i]));
            Ui.SetText(_seriesText, m.SeriesText);
            Ui.SetWidthPercent(_permanent, m.PermanentShare);
            Ui.SetWidthPercent(_campaign, m.CampaignShare);
            Ui.SetWidthPercent(_transient, m.TransientShare);
            Ui.SetText(_shares, m.SharesText);
            Ui.SetText(_warning, m.WarningText);
            _warning.style.display = m.Warning ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_recoTitle, m.RecommendationTitle);
            Ui.SetText(_recoReason, m.RecommendationReason);
            _recoReason.style.display = m.RecommendationReason.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.Toggle(_recoTitle, "front__sts--amber", !m.CanFollow);
            _followButton.text = m.FollowLabel;
            _followButton.style.display = m.CanFollow ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_feedback, m.Feedback);
            _feedback.style.display = m.Feedback.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _areas.Count && i < m.Areas.Count; i++) _areas[i].Bind(m.Areas[i]);
            for (int i = 0; i < _origins.Count && i < m.Origins.Count; i++)
            {
                BoardOriginRow o = m.Origins[i];
                Ui.SetText(_origins[i], o.Name + " · " + o.TierText + " · " + o.SourcesText);
                Ui.Toggle(_origins[i], "board__origin--idle", !o.Active);
                Ui.Toggle(_origins[i], "board__origin--permanent", o.Active && o.Tier == Data.Definitions.BoardTier.Permanent);
                Ui.Toggle(_origins[i], "board__origin--transient", o.Active && o.Tier == Data.Definitions.BoardTier.Transient);
            }

            _noChanges.style.display = m.Changes.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _changes.Count && i < m.Changes.Count; i++) Ui.SetText(_changes[i], m.Changes[i]);
            Ui.SetText(_reportTitle, m.ReportTitle);
            Ui.SetText(_reportText, m.ReportText);
            Ui.SetText(_closes, m.ClosesText);
            _closes.style.display = m.ClosesText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_totals, m.Totals);
        }

        /// <summary>Ficha de un área: índice con barra, serie en columnas e indicadores.</summary>
        private sealed class AreaBlock
        {
            private readonly Label _score;
            private readonly VisualElement _fill;
            private readonly VisualElement _series;
            private readonly List<VisualElement> _bars = new List<VisualElement>();
            private readonly Label _seriesText;
            private readonly List<IndicatorLine> _lines = new List<IndicatorLine>();

            public AreaBlock(DoctrineBoardView owner, string name, int indicators, int days)
            {
                VisualElement body;
                Root = Ui.Panel(name, out body, "front__panel", "research__branch", "board__area");
                _score = Ui.Text(string.Empty, "front__title");
                body.Add(_score);
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill", "doctrine__fill");
                bar.Add(_fill);
                body.Add(bar);
                _series = Ui.Box("board__series", "board__series--area");
                body.Add(_series);
                Bars(_series, _bars, days);
                _seriesText = Ui.Text(string.Empty, "front__note");
                body.Add(_seriesText);
                for (int i = 0; i < indicators; i++)
                {
                    var line = new IndicatorLine(owner);
                    _lines.Add(line);
                    body.Add(line.Root);
                }
            }

            public VisualElement Root { get; }

            public void Bind(BoardAreaRow a)
            {
                Ui.SetText(_score, a.ScoreText + (a.Weakest ? " · ÁREA MÁS DÉBIL" : string.Empty) + (a.Recommended ? " · RECOMENDACIÓN EN CURSO" : string.Empty));
                Ui.Toggle(_score, "front__sts--amber", a.Weakest);
                Ui.SetWidthPercent(_fill, a.Fill);
                Ui.Toggle(Root, "board__area--weakest", a.Weakest);
                for (int i = 0; i < _bars.Count && i < a.Series.Count; i++) Ui.SetHeightPercent(_bars[i], Math.Max(0.02, a.Series[i]));
                Ui.SetText(_seriesText, a.SeriesText);
                for (int i = 0; i < _lines.Count && i < a.Indicators.Count; i++) _lines[i].Bind(a.Indicators[i]);
            }
        }

        /// <summary>Indicador: nombre y ganancia, tramos, orígenes y nota con su barra.</summary>
        private sealed class IndicatorLine
        {
            private readonly Label _title;
            private readonly Label _tiers;
            private readonly Label _origins;
            private readonly VisualElement _fill;
            private readonly Label _score;

            public IndicatorLine(DoctrineBoardView owner)
            {
                Root = Ui.Box("board__indicator");
                _title = Ui.Text(string.Empty, "front__line");
                Root.Add(_title);
                _tiers = Ui.Text(string.Empty, "front__note");
                Root.Add(_tiers);
                _origins = Ui.Text(string.Empty, "front__note");
                owner._hints.Attach(_origins, () => "ORÍGENES DE MAYOR PESO EN EL ÚLTIMO CORTE, CON SU GANANCIA EN EL SENTIDO EN QUE MEJORA EL INDICADOR.");
                Root.Add(_origins);
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill", "doctrine__fill");
                bar.Add(_fill);
                Root.Add(bar);
                _score = Ui.Text(string.Empty, "front__note");
                Root.Add(_score);
            }

            public VisualElement Root { get; }

            public void Bind(BoardIndicatorRow r)
            {
                Ui.SetText(_title, r.Name + " " + r.TotalText + (r.Dependent ? " · DEPENDE DE LO TRANSITORIO" : string.Empty));
                Ui.Toggle(_title, "front__sts--red", r.Negative);
                Ui.Toggle(_title, "front__sts--amber", !r.Negative && r.Dependent);
                Ui.SetText(_tiers, r.TiersText);
                Ui.SetText(_origins, r.OriginsText);
                Ui.SetWidthPercent(_fill, r.Fill);
                Ui.SetText(_score, r.ScoreText);
            }
        }
    }
}
