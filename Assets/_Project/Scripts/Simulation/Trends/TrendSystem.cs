using Retaguardia.Core.Systems;

namespace Retaguardia.Simulation.Trends
{
    /// <summary>Registrador de tendencias (0.0.74): una pasada por minuto de campaña al final del ciclo (fase de informes).</summary>
    public sealed class TrendSystem : SimulationSystemBase
    {
        public const string SystemId = "sim.trends";

        private TrendState _state;

        public override string Id => SystemId;

        public override string DisplayName => "REGISTRADOR DE TENDENCIAS";

        public override SimulationPhase Phase => SimulationPhase.Reporting;

        /// <summary>Después de la telemetría y de los partes: mide el minuto ya cerrado.</summary>
        public override int Order => 900;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<TrendState>();
            _state.Resolve();
            _state.Sample(Context.Calendar.TimeAtTick(Context.Clock.CurrentTick).TotalSeconds / 60);
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            _state.Sample(tick.CampaignTime.TotalSeconds / 60);
        }
    }
}
