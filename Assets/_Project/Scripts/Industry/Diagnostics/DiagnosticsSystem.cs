using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Economy;
using Retaguardia.Industry.Lines;

namespace Retaguardia.Industry.Diagnostics
{
    /// <summary>
    /// Diagnóstico de producción (0.0.24), en la fase de informes tras la telemetría: anota en
    /// cada ciclo dónde se va la capacidad de cada línea; en cada minuto de campaña pliega las
    /// medias, rehace el análisis y gestiona los partes de radio: un cuello de botella que es el
    /// principal durante media hora y cuesta al menos media línea se notifica una vez; se da por
    /// resuelto cuando pasa media hora costando menos de una quinta parte de línea.
    /// </summary>
    public sealed class DiagnosticsSystem : SimulationSystemBase, IRestoreFinalizer
    {
        public const string SystemId = "ind.diagnostics";

        private DiagnosticsState _state;
        private LineState _lines;
        private EconomyState _economy;

        public override string Id => SystemId;

        public override string DisplayName => "DIAGNÓSTICO DE PRODUCCIÓN";

        public override SimulationPhase Phase => SimulationPhase.Reporting;

        /// <summary>Después de la telemetría (20).</summary>
        public override int Order => 21;

        protected override string Callsign => DiagnosticsState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<DiagnosticsState>();
            _lines = Context.Services.Get<LineState>();
            _economy = Context.Services.Get<EconomyState>();
            _state.Sync(_lines);
        }

        public void OnRestoreCompleted(RestoreContext context)
        {
            _state.Relink(_lines, context);
            DiagnosisEngine.Analyze(_state, Context);
        }

        public override void Tick(in TickContext tick)
        {
            if (_state.HasPending) _state.Relink(_lines, null);
            _state.Sync(_lines);
            if (_state.Lines.Count == 0) return;
            _state.Sample();
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            _state.Fold();
            DiagnosisEngine.Analyze(_state, Context);
            Report();
        }

        private void Report()
        {
            ResourceBrake primary = _state.Primary;
            int key = primary != null ? primary.Key : -1;
            if (key == _state.CandidateKey)
            {
                _state.CandidateMinutes++;
            }
            else
            {
                _state.CandidateKey = key;
                _state.CandidateMinutes = 1;
            }

            if (_state.ReportedKey >= 0)
            {
                _state.ReportedMinutes++;
                ResourceBrake reported = _state.FindResource(_state.ReportedKey);
                double lost = reported != null ? reported.Lost : 0;
                _state.ClearMinutes = lost + 1e-9 < DiagnosticsState.ClearLost ? _state.ClearMinutes + 1 : 0;
                if (_state.ClearMinutes >= DiagnosticsState.AlertMinutes)
                {
                    Context.Log.Routine(LogChannel.Industry, Callsign, "CUELLO DE BOTELLA RESUELTO: "
                        + DiagnosisText.ResourceOfKey(_state.ReportedKey, _economy.Catalog) + " YA NO FRENA LA PRODUCCIÓN");
                    _state.Resolved++;
                    Context.Counters.Increment(ProductionCounters.DiagnosisResolved);
                    _state.ReportedKey = -1;
                    _state.ReportedMinutes = 0;
                    _state.ClearMinutes = 0;
                }
            }

            if (primary == null || key == _state.ReportedKey || _state.CandidateMinutes < DiagnosticsState.AlertMinutes
                || primary.Lost + 1e-9 < DiagnosticsState.AlertLost)
            {
                return;
            }

            Context.Log.Priority(LogChannel.Industry, Callsign, DiagnosisText.Alert(_state, primary, _economy.Catalog));
            _state.Alerts++;
            Context.Counters.Increment(ProductionCounters.DiagnosisAlerts);
            _state.ReportedKey = key;
            _state.ReportedMinutes = 0;
            _state.ClearMinutes = 0;
        }
    }
}
