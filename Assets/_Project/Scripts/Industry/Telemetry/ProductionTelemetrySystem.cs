using Retaguardia.Core.Systems;

namespace Retaguardia.Industry.Telemetry
{
    /// <summary>Toma una muestra de telemetría por minuto de campaña (fase de informes).</summary>
    public sealed class ProductionTelemetrySystem : SimulationSystemBase
    {
        public const string SystemId = "ind.telemetry";

        private ProductionTelemetry _telemetry;

        public override string Id => SystemId;

        public override string DisplayName => "TELEMETRÍA DE PRODUCCIÓN";

        public override SimulationPhase Phase => SimulationPhase.Reporting;

        public override int Order => 20;

        protected override void OnInitialize()
        {
            _telemetry = Context.Services.Get<ProductionTelemetry>();
            _telemetry.Record(Context.Clock.CurrentTick, Context.Counters);
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            _telemetry.Record(tick.Tick, Context.Counters);
        }
    }
}
