using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;

namespace Retaguardia.Simulation.Records
{
    /// <summary>
    /// Registro de campaña (0.0.80): una pasada por minuto de campaña al final del ciclo (fase de informes), después del
    /// registrador de tendencias. Abre el registro en su primer ciclo (no al inicializar: una partida antigua cargada no
    /// cuenta como jornada lo ya acumulado) y, al abrirse una jornada, cierra la anterior y emite el PARTE DE CAMPAÑA.
    /// </summary>
    public sealed class RecordSystem : SimulationSystemBase
    {
        public const string SystemId = "sim.records";

        private RecordState _state;

        public override string Id => SystemId;

        public override string DisplayName => "REGISTRO DE CAMPAÑA";

        public override SimulationPhase Phase => SimulationPhase.Reporting;

        /// <summary>Después de los partes y de las tendencias: cierra la jornada con todo lo del minuto ya contado.</summary>
        public override int Order => 910;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<RecordState>();
            _state.Resolve();
        }

        public override void Tick(in TickContext tick)
        {
            bool onMinute = tick.Tick % Context.Clock.TicksPerSecond == 0;
            if (_state.Armed && !onMinute) return;
            string report = _state.Advance(tick.CampaignTime.TotalSeconds / 60, tick.CampaignTime.Day, onMinute);
            if (report.Length > 0) Report(LogChannel.Command, Precedence.Routine, report);
        }
    }
}
