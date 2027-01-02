using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Economy;
using Retaguardia.Industry.Diagnostics;
using Retaguardia.Industry.Lines;

namespace Retaguardia.Industry.Directorate
{
    /// <summary>
    /// Dirección de producción (0.0.25), en la fase de informes tras el diagnóstico: con la
    /// dirección constituida y alguna competencia delegada, cada minuto de campaña atiende el
    /// acopio en curso y cada 10 minutos fija los topes de equilibrio, da las órdenes del
    /// diagnóstico, mantiene la reserva de repuestos con cuadrillas (0.0.95) y
    /// ordena la obra del cuello de botella principal.
    /// </summary>
    public sealed class DirectorateSystem : SimulationSystemBase, IRestoreFinalizer
    {
        public const string SystemId = "ind.directorate";

        private DirectorateState _state;
        private DiagnosticsState _diag;
        private LineState _lines;
        private EconomyState _economy;
        private bool _announced;

        public override string Id => SystemId;

        public override string DisplayName => "DIRECCIÓN DE PRODUCCIÓN";

        public override SimulationPhase Phase => SimulationPhase.Reporting;

        /// <summary>Después del diagnóstico (21).</summary>
        public override int Order => 22;

        protected override string Callsign => DirectorateState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<DirectorateState>();
            _diag = Context.Services.Get<DiagnosticsState>();
            _lines = Context.Services.Get<LineState>();
            _economy = Context.Services.Get<EconomyState>();
            _state.EnsureItems(_economy.Catalog.Count);
        }

        public void OnRestoreCompleted(RestoreContext context)
        {
            _state.EnsureItems(_economy.Catalog.Count);
            _announced = _state.Minute > 0 || _state.AnyDelegated;
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!_state.AnyDelegated && !_state.AcopioActive) return;
            if (!DirectorateState.IsActive(Context)) return;
            if (!_announced)
            {
                _announced = true;
                Context.Log.Routine(LogChannel.Industry, Callsign, "LA DIRECCIÓN DE PRODUCCIÓN ASUME LAS COMPETENCIAS DELEGADAS POR EL MANDO");
            }

            _state.Minute++;
            if (_state.AcopioActive) DirectorateOperations.StepAcopio(Context, tick, _state, _economy, _lines);
            if (_state.Minute % DirectorateState.EvaluationMinutes != 0) return;
            if (_diag.Lines.Count == 0) return;
            if (_state.IsDelegated(Delegation.Balance) && !_state.AcopioActive) DirectorateOperations.Balance(Context, _state, _diag, _economy, _lines);
            if (_state.IsDelegated(Delegation.Orders))
            {
                DirectorateOperations.Orders(Context, tick, _state, _diag, _economy.Catalog);
                DirectorateOperations.SpareParts(Context, _state, _economy, _lines);
            }

            if (_state.IsDelegated(Delegation.Works) && !_state.AcopioActive) DirectorateOperations.Works(Context, tick, _state, _diag, _economy, _lines);
            _state.DecayCoverage();
        }
    }
}
