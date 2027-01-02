using System;
using System.Collections.Generic;
using Retaguardia.Core;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy.Personnel;
using Retaguardia.Progression.Doctrine;

namespace Retaguardia.Presentation
{
    /// <summary>Un indicador del cuadro de mando doctrinal (0.0.68).</summary>
    public sealed class BoardIndicatorRow
    {
        public string Id { get; internal set; } = string.Empty;

        public string Name { get; internal set; } = string.Empty;

        /// <summary>Ganancia total: "+8.0 %", "−4.0 %", "+2 PUNTOS".</summary>
        public string TotalText { get; internal set; } = string.Empty;

        /// <summary>"PERMANENTE +5.0 % · CAMPAÑA +3.0 % · TRANSITORIO 0.0 %".</summary>
        public string TiersText { get; internal set; } = string.Empty;

        /// <summary>Los tres orígenes de mayor peso: "DOC +5.0 % · MEJ +3.0 %"; "SIN MODIFICADORES".</summary>
        public string OriginsText { get; internal set; } = string.Empty;

        /// <summary>Nota del indicador por su ganancia permanente (0–1).</summary>
        public double Fill { get; internal set; }

        /// <summary>"NOTA 42 · OBJETIVO +12.0 %".</summary>
        public string ScoreText { get; internal set; } = string.Empty;

        /// <summary>La ganancia total es negativa.</summary>
        public bool Negative { get; internal set; }

        /// <summary>Lo transitorio da más que lo permanente y lo de campaña juntos.</summary>
        public bool Dependent { get; internal set; }
    }

    /// <summary>Un área doctrinal con su índice, su serie y sus indicadores.</summary>
    public sealed class BoardAreaRow
    {
        internal readonly List<BoardIndicatorRow> IndicatorList = new List<BoardIndicatorRow>();
        internal readonly List<double> SeriesList = new List<double>();

        public string Id { get; internal set; } = string.Empty;

        public string Name { get; internal set; } = string.Empty;

        public string Abbr { get; internal set; } = string.Empty;

        /// <summary>"ÍNDICE 40 / 100".</summary>
        public string ScoreText { get; internal set; } = string.Empty;

        public double Fill { get; internal set; }

        public bool Weakest { get; internal set; }

        /// <summary>La recomendación corrige esta área.</summary>
        public bool Recommended { get; internal set; }

        /// <summary>Índice del área en cada día de la serie (0–1), del más antiguo al último.</summary>
        public IReadOnlyList<double> Series => SeriesList;

        /// <summary>"SERIE: 18 · 20 · 26" o "SIN SERIE TODAVÍA".</summary>
        public string SeriesText { get; internal set; } = string.Empty;

        public IReadOnlyList<BoardIndicatorRow> Indicators => IndicatorList;
    }

    /// <summary>Un origen de modificadores en el último corte.</summary>
    public sealed class BoardOriginRow
    {
        public string Id { get; internal set; } = string.Empty;

        /// <summary>"EXPEDIENTES DE DOCTRINA (DOC)".</summary>
        public string Name { get; internal set; } = string.Empty;

        /// <summary>"PERMANENTE" · "DE CAMPAÑA" · "TRANSITORIO".</summary>
        public string TierText { get; internal set; } = string.Empty;

        public BoardTier Tier { get; internal set; }

        /// <summary>"4 FUENTES · 3 INDICADORES".</summary>
        public string SourcesText { get; internal set; } = string.Empty;

        public bool Active { get; internal set; }
    }

    /// <summary>
    /// Modo CUADRO DE MANDO de la pestaña DOCTRINA (0.0.68): índice doctrinal con su variación, reparto de la ganancia por
    /// permanencia, recomendación con su motivo y la orden de atenderla, una ficha por área con su índice, su serie y sus
    /// indicadores desglosados por origen, los orígenes del último corte, los cambios con su causa y el último parte. Solo
    /// lee <see cref="DoctrineBoardState"/>; la orden la cursa <see cref="FollowBoardRecommendationCommand"/>.
    /// </summary>
    public sealed class DoctrineBoardModel
    {
        private readonly List<BoardAreaRow> _areas = new List<BoardAreaRow>();
        private readonly List<BoardOriginRow> _origins = new List<BoardOriginRow>();
        private readonly List<string> _changes = new List<string>();
        private readonly List<double> _series = new List<double>();
        private readonly int[] _top = new int[3];
        private readonly RefreshGate _gate = new RefreshGate();
        private readonly TextComposer _text = new TextComposer(256);
        private string _shape, _shapeLast;

        public bool Visible { get; private set; }

        public bool Open { get; private set; }

        /// <summary>"CUADRO DE MANDO DOCTRINAL · CORTE D+3 09:00 · 19 INDICADORES · 64 FUENTES".</summary>
        public string HeaderText { get; private set; } = string.Empty;

        /// <summary>"ÍNDICE DOCTRINAL 34 / 100 · +6.0 EN 24 H".</summary>
        public string IndexText { get; private set; } = string.Empty;

        public double IndexFill { get; private set; }

        /// <summary>"GANANCIA PERMANENTE 45 % · DE CAMPAÑA 30 % · TRANSITORIA 25 %".</summary>
        public string SharesText { get; private set; } = string.Empty;

        public double PermanentShare { get; private set; }

        public double CampaignShare { get; private set; }

        public double TransientShare { get; private set; }

        /// <summary>"DEPENDENCIA ALTA DE MEDIDAS TRANSITORIAS" o vacío; "2 INDICADORES EN PÉRDIDA".</summary>
        public string WarningText { get; private set; } = string.Empty;

        /// <summary>La dependencia de lo transitorio supera la mitad de la ganancia o hay indicadores en pérdida.</summary>
        public bool Warning { get; private set; }

        /// <summary>Serie del índice doctrinal (0–1), del día más antiguo al último.</summary>
        public IReadOnlyList<double> Series => _series;

        public string SeriesText { get; private set; } = string.Empty;

        /// <summary>"REDACTAR DOC-FRE-1 INSTRUCCIÓN DE DEFENSA NOCTURNA" o "SIN MEDIDA AL ALCANCE".</summary>
        public string RecommendationTitle { get; private set; } = string.Empty;

        public string RecommendationReason { get; private set; } = string.Empty;

        public string RecommendationId { get; private set; } = string.Empty;

        public bool CanFollow { get; private set; }

        /// <summary>"REDACTAR" · "REANUDAR" · "ADOPTAR".</summary>
        public string FollowLabel { get; private set; } = "ATENDER";

        public IReadOnlyList<BoardAreaRow> Areas => _areas;

        public IReadOnlyList<BoardOriginRow> Origins => _origins;

        /// <summary>"D+3 09:00 · CADENCIA DE LÍNEAS +3.0 % → +8.0 %: EXPEDIENTES DE DOCTRINA +5.0 %".</summary>
        public IReadOnlyList<string> Changes => _changes;

        public string ReportTitle { get; private set; } = string.Empty;

        public string ReportText { get; private set; } = string.Empty;

        /// <summary>"CIERRES: CAMPAÑA 1 · 24 · CAMPAÑA 2 · 38" o vacío.</summary>
        public string ClosesText { get; private set; } = string.Empty;

        /// <summary>"PARTES 3 · CAMBIOS 14 · RECOMENDACIONES ATENDIDAS 2".</summary>
        public string Totals { get; private set; } = string.Empty;

        public string Feedback { get; set; } = string.Empty;

        /// <summary>Forma del panel para la vista; se guarda hasta que el panel recompone (0.0.93).</summary>
        public string Shape()
        {
            if (_shape != null) return _shape;
            int indicators = 0;
            for (int i = 0; i < _areas.Count; i++) indicators += _areas[i].IndicatorList.Count;
            _text.Begin().Add(Visible ? "True" : "False").Add(':').Add(_areas.Count).Add(':').Add(indicators).Add(':').Add(_origins.Count).Add(':').Add(_changes.Count)
                .Add(':').Add(_series.Count);
            return _shape = _shapeLast = _text.Text(_shapeLast);
        }

        /// <summary>Veces que el panel ha recompuesto sus textos tras pasar la puerta (0.0.93).</summary>
        public int Compositions { get; private set; }

        public void Refresh(GameManager game)
        {
            DoctrineBoardState s;
            if (game == null || !game.Context.Services.TryGet(out s) || !s.Configured)
            {
                if (Visible) _shape = null;
                Visible = false;
                _areas.Clear();
                _origins.Clear();
                _changes.Clear();
                _series.Clear();
                _gate.Reset();
                return;
            }

            Visible = true;
            // Puerta de refresco (0.0.93): la firma común de investigación y doctrina.
            _gate.Begin(game);
            DoctrineSignature.Add(_gate, game.Context);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            Compositions++;
            _shape = null;
            Open = s.Open;

            // Cada texto se compone en el búfer y conserva su cadena si dice lo mismo (0.0.93).
            TextComposer t = _text;
            t.Begin().Add(s.Board.Name).Add(" · ");
            if (s.CutMinute >= 0) RearPersonnelState.AddWhen(t.Add("CORTE "), s.CutMinute);
            else t.Add("SIN CORTE");
            HeaderText = t.Add(" · ").Add(s.Indicators.Count).Add(" INDICADORES · ").Add(s.SourceTotal).Add(" FUENTES").Text(HeaderText);
            if (!s.Started)
            {
                IndexText = s.Open ? "EL CUADRO HACE SU PRIMER CORTE EN EL MINUTO EN CURSO." : "EL CUADRO ENTRA EN SERVICIO CON LA OFICINA DE DOCTRINA CONSTITUIDA.";
                IndexFill = 0;
            }
            else
            {
                double prev = s.PreviousIndex;
                DoctrineBoardState.AddPoints(t.Begin().Add("ÍNDICE DOCTRINAL "), s.Index).Add(" / 100");
                if (s.Series.Count >= 2) AddSigned(t.Add(" · "), s.Series[s.Series.Count - 1].Index - prev).Add(" EN 24 H");
                IndexText = t.Text(IndexText);
                IndexFill = Math.Max(0, Math.Min(1, s.Index / 100));
            }

            PermanentShare = s.PermanentShare;
            CampaignShare = s.CampaignShare;
            TransientShare = s.Dependence;
            DoctrineBoardState.AddPercent(t.Begin().Add("GANANCIA PERMANENTE "), s.PermanentShare).Add(" · DE CAMPAÑA ");
            DoctrineBoardState.AddPercent(t, s.CampaignShare).Add(" · TRANSITORIA ");
            SharesText = DoctrineBoardState.AddPercent(t, s.Dependence).Text(SharesText);
            t.Begin();
            if (s.Dependence > 0.5) t.Add("DEPENDENCIA ALTA DE MEDIDAS TRANSITORIAS: LO GANADO SE PIERDE AL VENCER.");
            if (s.Burdened > 0)
            {
                if (t.Length > 0) t.Add(' ');
                t.Add(s.Burdened).Add(s.Burdened == 1 ? " INDICADOR EN PÉRDIDA." : " INDICADORES EN PÉRDIDA.");
            }

            WarningText = t.Length > 0 ? t.Text(WarningText) : string.Empty;
            Warning = WarningText.Length > 0;

            _series.Clear();
            if (s.Series.Count > 0) t.Begin().Add("SERIE ").Add(s.Series.Count).Add(s.Series.Count == 1 ? " DÍA: " : " DÍAS: ");
            for (int i = 0; i < s.Series.Count; i++)
            {
                _series.Add(Math.Max(0, Math.Min(1, s.Series[i].Index / 100)));
                DoctrineBoardState.AddPoints(i == 0 ? t : t.Add(" · "), s.Series[i].Index);
            }

            SeriesText = s.Series.Count > 0
                ? t.Text(SeriesText)
                : RearPersonnelState.AddClock(t.Begin().Add("SIN SERIE TODAVÍA: PRIMER ASIENTO CON EL PARTE DE LAS "), s.Board.ReportHour * 60).Add('.').Text(SeriesText);

            RecommendationId = s.RecommendationId;
            bool recommended = s.AddRecommendationTitle(t.Begin()).Length > 0;
            RecommendationTitle = recommended ? t.Text(RecommendationTitle) : s.Open ? "SIN MEDIDA DOCTRINAL AL ALCANCE QUE MEJORE LOS INDICADORES" : "SIN RECOMENDACIÓN";
            RecommendationReason = s.AddRecommendationReason(t.Begin()).Text(RecommendationReason);
            CanFollow = s.Open && recommended;
            FollowLabel = s.RecommendationKind == BoardRecommendationKind.Node ? "ADOPTAR"
                : recommended && RecommendationTitle.StartsWith("REANUDAR", StringComparison.Ordinal) ? "REANUDAR" : "REDACTAR";

            BuildAreas(s, t);
            BuildOrigins(s, t);

            for (int i = 0; i < s.Changes.Count; i++) Set(_changes, i, RearPersonnelState.AddWhen(t.Begin(), s.Changes[i].Minute).Add(" · ").Add(s.Changes[i].Text));
            Trim(_changes, s.Changes.Count);

            ReportTitle = s.Reports > 0 ? "ÚLTIMO PARTE DOCTRINAL" : "SIN PARTE TODAVÍA";
            ReportText = s.LastReport.Length > 0
                ? s.LastReport
                : RearPersonnelState.AddClock(t.Begin().Add("PRIMER PARTE A LAS "), s.Board.ReportHour * 60).Add(" TRAS LA ENTRADA EN SERVICIO.").Text(ReportText);
            t.Begin();
            for (int i = 0; i < s.Closes.Count; i++)
            {
                t.Add(i == 0 ? "CIERRE DE CAMPAÑAS ANTERIORES: " : " · ").Add("CAMPAÑA ").Add(s.Closes[i].Campaign).Add(' ');
                DoctrineBoardState.AddPoints(t, s.Closes[i].Index);
            }

            ClosesText = t.Text(ClosesText);
            Totals = t.Begin().Add("PARTES ").Add(s.Reports).Add(" · CAMBIOS ANOTADOS ").Add(s.TotalChanges).Add(" · RECOMENDACIONES ATENDIDAS ").Add(s.Adopted).Text(Totals);
        }

        private void BuildAreas(DoctrineBoardState s, TextComposer t)
        {
            if (_areas.Count != s.Areas.Count)
            {
                _areas.Clear();
                for (int i = 0; i < s.Areas.Count; i++) _areas.Add(new BoardAreaRow());
            }

            BoardArea weakest = s.Started ? s.Weakest() : null;
            for (int a = 0; a < s.Areas.Count; a++)
            {
                BoardArea area = s.Areas[a];
                BoardAreaRow row = _areas[a];
                row.Id = area.Id;
                row.Name = area.Name;
                row.Abbr = area.Definition.Abbr;
                row.ScoreText = DoctrineBoardState.AddPoints(t.Begin().Add("ÍNDICE "), area.Score).Add(" / 100").Text(row.ScoreText);
                row.Fill = Math.Max(0, Math.Min(1, area.Score / 100));
                row.Weakest = weakest == area;
                row.Recommended = s.RecommendationArea == a;
                row.SeriesList.Clear();
                t.Begin().Add("SERIE: ");
                for (int i = 0; i < s.Series.Count; i++)
                {
                    double v = a < s.Series[i].Areas.Length ? s.Series[i].Areas[a] : 0;
                    row.SeriesList.Add(Math.Max(0, Math.Min(1, v / 100)));
                    DoctrineBoardState.AddPoints(i == 0 ? t : t.Add(" · "), v);
                }

                row.SeriesText = s.Series.Count > 0 ? t.Text(row.SeriesText) : "SIN SERIE TODAVÍA";
                if (row.IndicatorList.Count != area.Indicators.Count)
                {
                    row.IndicatorList.Clear();
                    for (int i = 0; i < area.Indicators.Count; i++) row.IndicatorList.Add(new BoardIndicatorRow());
                }

                for (int i = 0; i < area.Indicators.Count; i++) Indicator(s, area.Indicators[i], row.IndicatorList[i], t);
            }
        }

        private void Indicator(DoctrineBoardState s, BoardIndicator ind, BoardIndicatorRow row, TextComposer t)
        {
            DoctrineBoardDefinition d = ind.Definition;
            row.Id = ind.Id;
            row.Name = ind.Name;
            row.TotalText = DoctrineBoardState.AddGain(t.Begin(), d, ind.Total).Text(row.TotalText);
            DoctrineBoardState.AddGain(t.Begin().Add("PERMANENTE "), d, ind.Permanent).Add(" · CAMPAÑA ");
            DoctrineBoardState.AddGain(t, d, ind.Campaign).Add(" · TRANSITORIO ");
            row.TiersText = DoctrineBoardState.AddGain(t, d, ind.Transient).Text(row.TiersText);
            row.Fill = ind.Score;
            DoctrineBoardState.AddPoints(t.Begin().Add("NOTA "), ind.Score * 100).Add(" · OBJETIVO PERMANENTE ");
            row.ScoreText = DoctrineBoardState.AddGain(t, d, d.Target).Text(row.ScoreText);
            row.Negative = ind.Total < -1e-9;
            row.Dependent = ind.Transient > 1e-9 && ind.Transient > Math.Max(0, ind.Permanent) + Math.Max(0, ind.Campaign);
            int found = 0;
            for (int k = 0; k < _top.Length; k++) _top[k] = -1;
            for (int o = 0; o < s.Origins.Count; o++)
            {
                double g = Math.Abs(ind.ByOrigin[o]);
                if (g <= 1e-9) continue;
                for (int k = 0; k < _top.Length; k++)
                {
                    if (_top[k] >= 0 && Math.Abs(ind.ByOrigin[_top[k]]) >= g) continue;
                    for (int u = _top.Length - 1; u > k; u--) _top[u] = _top[u - 1];
                    _top[k] = o;
                    found++;
                    break;
                }
            }

            if (found == 0)
            {
                row.OriginsText = "SIN MODIFICADORES EN VIGOR";
                return;
            }

            t.Begin();
            for (int k = 0; k < _top.Length; k++)
            {
                if (_top[k] < 0) continue;
                if (t.Length > 0) t.Add(" · ");
                DoctrineBoardState.AddGain(t.Add(s.Origins[_top[k]].Abbr).Add(' '), d, ind.ByOrigin[_top[k]]);
            }

            row.OriginsText = t.Text(row.OriginsText);
        }

        private void BuildOrigins(DoctrineBoardState s, TextComposer t)
        {
            if (_origins.Count != s.Origins.Count)
            {
                _origins.Clear();
                for (int i = 0; i < s.Origins.Count; i++) _origins.Add(new BoardOriginRow());
            }

            for (int o = 0; o < s.Origins.Count; o++)
            {
                BoardOrigin origin = s.Origins[o];
                BoardOriginRow row = _origins[o];
                int touched = 0;
                for (int k = 0; k < s.Indicators.Count; k++)
                {
                    if (Math.Abs(s.Indicators[k].ByOrigin[o]) > 1e-9) touched++;
                }

                row.Id = origin.Id;
                row.Name = t.Begin().Add(origin.Definition.Name).Add(" (").Add(origin.Abbr).Add(')').Text(row.Name);
                row.Tier = origin.Tier;
                row.TierText = TierName(origin.Tier);
                row.SourcesText = t.Begin().Add(origin.Sources).Add(origin.Sources == 1 ? " FUENTE · " : " FUENTES · ").Add(touched).Add(touched == 1 ? " INDICADOR" : " INDICADORES")
                    .Text(row.SourcesText);
                row.Active = origin.Sources > 0;
            }
        }

        public static string TierName(BoardTier t)
        {
            switch (t)
            {
                case BoardTier.Permanent: return "PERMANENTE";
                case BoardTier.Campaign: return "DE CAMPAÑA";
                default: return "TRANSITORIO";
            }
        }

        private static TextComposer AddSigned(TextComposer into, double v) => into.Add(v < 0 ? "−" : "+").Add(Math.Abs(v), "0.0");

        private static void Set(List<string> list, int i, TextComposer t)
        {
            if (i < list.Count) list[i] = t.Text(list[i]);
            else list.Add(t.ToString());
        }

        private static void Trim<T>(List<T> list, int n)
        {
            if (list.Count > n) list.RemoveRange(n, list.Count - n);
        }

        /// <summary>Cursa la orden de atender la recomendación que el mando tiene a la vista.</summary>
        public static FollowBoardRecommendationCommand Follow(GameManager game, DoctrineBoardModel model)
        {
            if (game == null || model == null || !model.CanFollow) return null;
            var c = new FollowBoardRecommendationCommand(model.RecommendationId);
            game.Enqueue(c);
            return c;
        }
    }
}
