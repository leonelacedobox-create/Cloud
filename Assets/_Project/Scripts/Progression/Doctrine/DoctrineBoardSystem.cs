using System.Globalization;
using System.Text;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Economy.Personnel;

namespace Retaguardia.Progression.Doctrine
{
    /// <summary>
    /// CUADRO DE MANDO DOCTRINAL (0.0.68, Reporting, orden 30: al cierre del ciclo, con todas las fuentes de
    /// modificadores del minuto ya puestas por los sistemas de juego). Con la oficina abierta y constituida, cada minuto
    /// de campaña:
    /// <list type="bullet">
    /// <item>La primera vez en la campaña: corte de referencia, recomendación y parte de entrada en servicio.</item>
    /// <item>Cada hora en punto: corte de los modificadores en vigor (anota los cambios con su causa) y recomendación.</item>
    /// <item>Entre horas, si cambia el número de medidas doctrinales en vigor (expediente codificado o rango adoptado):
    /// corte en ese minuto, con la medida como causa, y recomendación nueva.</item>
    /// <item>A la hora del parte: asiento de la serie y parte doctrinal con índice, áreas, permanencia, cambios,
    /// área más débil y recomendación.</item>
    /// </list>
    /// La recomendación la atiende <see cref="FollowBoardRecommendationCommand"/>.
    /// </summary>
    public sealed class DoctrineBoardSystem : SimulationSystemBase
    {
        public const string SystemId = "prog.board";

        public const string ChangesCounter = "prog.board.changes";

        public const string AdoptedCounter = "prog.board.adopted";

        public const string ReportsCounter = "prog.board.reports";

        private DoctrineBoardState _state;
        private long _last = -1;

        public override string Id => SystemId;

        public override string DisplayName => "CUADRO DE MANDO DOCTRINAL";

        public override SimulationPhase Phase => SimulationPhase.Reporting;

        public override int Order => 30;

        protected override string Callsign => DoctrineBoardState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<DoctrineBoardState>();
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!_state.Configured) return;
            long now = tick.CampaignTime.TotalSeconds / 60;
            if (now == _last) return;
            _last = now;
            if (!_state.Open) return;
            if (!_state.Started)
            {
                Start(now);
                return;
            }

            if (now % 60 == 0 || _state.MeasureCount() != _state.Measures)
            {
                int changes = _state.Cut(now, true);
                if (changes > 0) Context.Counters.Add(ChangesCounter, changes);
                _state.Recommend();
            }

            int day = (int)(now / 1440);
            if (now % 1440 == _state.Board.ReportHour * 60L && _state.LastReportDay != day) Daily(now, day);
        }

        private void Start(long now)
        {
            _state.Started = true;
            _state.Cut(now, false);
            _state.Recommend();
            _state.LastReportDay = now % 1440 >= _state.Board.ReportHour * 60L ? (int)(now / 1440) : (int)(now / 1440) - 1;
            string reco = _state.RecommendationTitle();
            Report(LogChannel.Command, Precedence.Routine, "CUADRO DE MANDO DOCTRINAL EN SERVICIO EN LA OFICINA DE DOCTRINA: " + _state.Indicators.Count + " INDICADORES EN "
                + _state.Areas.Count + " ÁREAS, " + _state.SourceTotal + " FUENTES DE MODIFICADORES EN " + _state.Origins.Count + " ORÍGENES. ÍNDICE DOCTRINAL "
                + DoctrineBoardState.Points(_state.Index) + " (" + _state.AreasText() + "). " + (reco.Length > 0 ? "RECOMENDACIÓN: " + reco + ". " : string.Empty)
                + "PARTE DOCTRINAL DIARIO A LAS " + RearPersonnelState.Clock(_state.Board.ReportHour * 60) + ".");
            _state.Touch();
        }

        private void Daily(long now, int day)
        {
            _state.LastReportDay = day;
            double previous = _state.Series.Count > 0 ? _state.Series[_state.Series.Count - 1].Index : -1;
            _state.AddDay(now);
            var sb = new StringBuilder(400);
            sb.Append("PARTE DEL CUADRO DE MANDO DOCTRINAL ").Append(RearPersonnelState.When(now)).Append(": ÍNDICE DOCTRINAL ").Append(DoctrineBoardState.Points(_state.Index));
            if (previous >= 0)
            {
                double delta = _state.Index - previous;
                sb.Append(" (").Append(delta >= 0 ? "+" : "−").Append(System.Math.Abs(delta).ToString("0.0", CultureInfo.InvariantCulture)).Append(" EN 24 H)");
            }

            sb.Append(" · ").Append(_state.AreasText()).Append(". GANANCIA PERMANENTE ").Append(DoctrineBoardState.Percent(_state.PermanentShare)).Append(" · DE CAMPAÑA ")
                .Append(DoctrineBoardState.Percent(_state.CampaignShare)).Append(" · TRANSITORIA ").Append(DoctrineBoardState.Percent(_state.Dependence)).Append('.');
            if (_state.Burdened > 0) sb.Append(' ').Append(_state.Burdened).Append(_state.Burdened == 1 ? " INDICADOR EN PÉRDIDA." : " INDICADORES EN PÉRDIDA.");
            sb.Append(' ').Append(_state.DayChanges).Append(_state.DayChanges == 1 ? " CAMBIO EN 24 H." : " CAMBIOS EN 24 H.");
            BoardArea weakest = _state.Weakest();
            if (weakest != null) sb.Append(" ÁREA MÁS DÉBIL: ").Append(weakest.Name).Append(' ').Append(DoctrineBoardState.Points(weakest.Score)).Append('.');
            string reco = _state.RecommendationTitle();
            if (reco.Length > 0) sb.Append(" RECOMENDACIÓN: ").Append(reco).Append(" (").Append(_state.RecommendationReason()).Append(").");
            else sb.Append(" SIN MEDIDA DOCTRINAL AL ALCANCE QUE MEJORE LOS INDICADORES.");
            _state.DayChanges = 0;
            _state.Reports++;
            _state.LastReport = sb.ToString();
            Context.Counters.Increment(ReportsCounter);
            Report(LogChannel.Command, reco.Length > 0 ? Precedence.Priority : Precedence.Routine, _state.LastReport);
            _state.Touch();
        }
    }
}
