using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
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
        private string _shape;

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

        /// <summary>Forma del panel para la vista; se guarda hasta que el panel recompone (0.0.82).</summary>
        public string Shape()
        {
            if (_shape != null) return _shape;
            int indicators = 0;
            for (int i = 0; i < _areas.Count; i++) indicators += _areas[i].IndicatorList.Count;
            return _shape = Visible + ":" + _areas.Count + ":" + indicators + ":" + _origins.Count + ":" + _changes.Count + ":" + _series.Count;
        }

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
            // Puerta de refresco (0.0.82): la firma común de investigación y doctrina.
            _gate.Begin(game);
            DoctrineSignature.Add(_gate, game.Context);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            _shape = null;
            Open = s.Open;
            HeaderText = s.Board.Name + " · " + (s.CutMinute >= 0 ? "CORTE " + RearPersonnelState.When(s.CutMinute) : "SIN CORTE") + " · " + s.Indicators.Count + " INDICADORES · "
                         + s.SourceTotal + " FUENTES";
            if (!s.Started)
            {
                IndexText = s.Open ? "EL CUADRO HACE SU PRIMER CORTE EN EL MINUTO EN CURSO." : "EL CUADRO ENTRA EN SERVICIO CON LA OFICINA DE DOCTRINA CONSTITUIDA.";
                IndexFill = 0;
            }
            else
            {
                double prev = s.PreviousIndex;
                IndexText = "ÍNDICE DOCTRINAL " + DoctrineBoardState.Points(s.Index) + " / 100"
                            + (s.Series.Count >= 2 ? " · " + Signed(s.Series[s.Series.Count - 1].Index - prev) + " EN 24 H" : string.Empty);
                IndexFill = Math.Max(0, Math.Min(1, s.Index / 100));
            }

            PermanentShare = s.PermanentShare;
            CampaignShare = s.CampaignShare;
            TransientShare = s.Dependence;
            SharesText = "GANANCIA PERMANENTE " + DoctrineBoardState.Percent(s.PermanentShare) + " · DE CAMPAÑA " + DoctrineBoardState.Percent(s.CampaignShare)
                         + " · TRANSITORIA " + DoctrineBoardState.Percent(s.Dependence);
            string warning = s.Dependence > 0.5 ? "DEPENDENCIA ALTA DE MEDIDAS TRANSITORIAS: LO GANADO SE PIERDE AL VENCER." : string.Empty;
            if (s.Burdened > 0) warning += (warning.Length > 0 ? " " : string.Empty) + s.Burdened + (s.Burdened == 1 ? " INDICADOR EN PÉRDIDA." : " INDICADORES EN PÉRDIDA.");
            WarningText = warning;
            Warning = warning.Length > 0;

            _series.Clear();
            var st = new StringBuilder(48);
            for (int i = 0; i < s.Series.Count; i++)
            {
                _series.Add(Math.Max(0, Math.Min(1, s.Series[i].Index / 100)));
                st.Append(i == 0 ? string.Empty : " · ").Append(DoctrineBoardState.Points(s.Series[i].Index));
            }

            SeriesText = s.Series.Count > 0 ? "SERIE " + s.Series.Count + (s.Series.Count == 1 ? " DÍA: " : " DÍAS: ") + st : "SIN SERIE TODAVÍA: PRIMER ASIENTO CON EL PARTE DE LAS " + RearPersonnelState.Clock(s.Board.ReportHour * 60) + ".";

            RecommendationId = s.RecommendationId;
            string title = s.RecommendationTitle();
            RecommendationTitle = title.Length > 0 ? title : s.Open ? "SIN MEDIDA DOCTRINAL AL ALCANCE QUE MEJORE LOS INDICADORES" : "SIN RECOMENDACIÓN";
            RecommendationReason = s.RecommendationReason();
            CanFollow = s.Open && title.Length > 0;
            FollowLabel = s.RecommendationKind == BoardRecommendationKind.Node ? "ADOPTAR" : title.StartsWith("REANUDAR", StringComparison.Ordinal) ? "REANUDAR" : "REDACTAR";

            BuildAreas(s);
            BuildOrigins(s);

            _changes.Clear();
            for (int i = 0; i < s.Changes.Count; i++) _changes.Add(RearPersonnelState.When(s.Changes[i].Minute) + " · " + s.Changes[i].Text);

            ReportTitle = s.Reports > 0 ? "ÚLTIMO PARTE DOCTRINAL" : "SIN PARTE TODAVÍA";
            ReportText = s.LastReport.Length > 0 ? s.LastReport : "PRIMER PARTE A LAS " + RearPersonnelState.Clock(s.Board.ReportHour * 60) + " TRAS LA ENTRADA EN SERVICIO.";
            var closes = new StringBuilder(48);
            for (int i = 0; i < s.Closes.Count; i++)
            {
                closes.Append(i == 0 ? "CIERRE DE CAMPAÑAS ANTERIORES: " : " · ").Append("CAMPAÑA ").Append(s.Closes[i].Campaign).Append(' ').Append(DoctrineBoardState.Points(s.Closes[i].Index));
            }

            ClosesText = closes.ToString();
            Totals = "PARTES " + s.Reports + " · CAMBIOS ANOTADOS " + s.TotalChanges + " · RECOMENDACIONES ATENDIDAS " + s.Adopted;
        }

        private void BuildAreas(DoctrineBoardState s)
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
                row.ScoreText = "ÍNDICE " + DoctrineBoardState.Points(area.Score) + " / 100";
                row.Fill = Math.Max(0, Math.Min(1, area.Score / 100));
                row.Weakest = weakest == area;
                row.Recommended = s.RecommendationArea == a;
                row.SeriesList.Clear();
                var st = new StringBuilder(32);
                for (int i = 0; i < s.Series.Count; i++)
                {
                    double v = a < s.Series[i].Areas.Length ? s.Series[i].Areas[a] : 0;
                    row.SeriesList.Add(Math.Max(0, Math.Min(1, v / 100)));
                    st.Append(i == 0 ? string.Empty : " · ").Append(DoctrineBoardState.Points(v));
                }

                row.SeriesText = s.Series.Count > 0 ? "SERIE: " + st : "SIN SERIE TODAVÍA";
                if (row.IndicatorList.Count != area.Indicators.Count)
                {
                    row.IndicatorList.Clear();
                    for (int i = 0; i < area.Indicators.Count; i++) row.IndicatorList.Add(new BoardIndicatorRow());
                }

                for (int i = 0; i < area.Indicators.Count; i++) Indicator(s, area.Indicators[i], row.IndicatorList[i]);
            }
        }

        private void Indicator(DoctrineBoardState s, BoardIndicator ind, BoardIndicatorRow row)
        {
            DoctrineBoardDefinition d = ind.Definition;
            row.Id = ind.Id;
            row.Name = ind.Name;
            row.TotalText = DoctrineBoardState.Gain(d, ind.Total);
            row.TiersText = "PERMANENTE " + DoctrineBoardState.Gain(d, ind.Permanent) + " · CAMPAÑA " + DoctrineBoardState.Gain(d, ind.Campaign) + " · TRANSITORIO "
                            + DoctrineBoardState.Gain(d, ind.Transient);
            row.Fill = ind.Score;
            row.ScoreText = "NOTA " + DoctrineBoardState.Points(ind.Score * 100) + " · OBJETIVO PERMANENTE " + DoctrineBoardState.Gain(d, d.Target);
            row.Negative = ind.Total < -1e-9;
            row.Dependent = ind.Transient > 1e-9 && ind.Transient > Math.Max(0, ind.Permanent) + Math.Max(0, ind.Campaign);
            int found = 0;
            for (int t = 0; t < _top.Length; t++) _top[t] = -1;
            for (int o = 0; o < s.Origins.Count; o++)
            {
                double g = Math.Abs(ind.ByOrigin[o]);
                if (g <= 1e-9) continue;
                for (int t = 0; t < _top.Length; t++)
                {
                    if (_top[t] >= 0 && Math.Abs(ind.ByOrigin[_top[t]]) >= g) continue;
                    for (int u = _top.Length - 1; u > t; u--) _top[u] = _top[u - 1];
                    _top[t] = o;
                    found++;
                    break;
                }
            }

            if (found == 0)
            {
                row.OriginsText = "SIN MODIFICADORES EN VIGOR";
                return;
            }

            var sb = new StringBuilder(64);
            for (int t = 0; t < _top.Length; t++)
            {
                if (_top[t] < 0) continue;
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(s.Origins[_top[t]].Abbr).Append(' ').Append(DoctrineBoardState.Gain(d, ind.ByOrigin[_top[t]]));
            }

            row.OriginsText = sb.ToString();
        }

        private void BuildOrigins(DoctrineBoardState s)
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
                row.Name = origin.Definition.Name + " (" + origin.Abbr + ")";
                row.Tier = origin.Tier;
                row.TierText = TierName(origin.Tier);
                row.SourcesText = origin.Sources + (origin.Sources == 1 ? " FUENTE · " : " FUENTES · ") + touched + (touched == 1 ? " INDICADOR" : " INDICADORES");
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

        private static string Signed(double v) => (v < 0 ? "−" : "+") + Math.Abs(v).ToString("0.0", CultureInfo.InvariantCulture);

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
