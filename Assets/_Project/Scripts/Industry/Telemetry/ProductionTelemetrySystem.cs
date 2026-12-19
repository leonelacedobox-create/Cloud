using Retaguardia.Core.Systems;
using Retaguardia.Industry.Lines;

namespace Retaguardia.Industry.Telemetry
{
    /// <summary>Toma una muestra de telemetría por minuto de campaña (fase de informes).</summary>
    public sealed class ProductionTelemetrySystem : SimulationSystemBase
    {
        public const string SystemId = "ind.telemetry";

        private ProductionTelemetry _telemetry;
        private LineState _lines;

        public override string Id => SystemId;

        public override string DisplayName => "TELEMETRÍA DE PRODUCCIÓN";

        public override SimulationPhase Phase => SimulationPhase.Reporting;

        public override int Order => 20;

        protected override void OnInitialize()
        {
            _telemetry = Context.Services.Get<ProductionTelemetry>();
            Context.Services.TryGet(out _lines);
            _telemetry.Record(Context.Clock.CurrentTick, Context.Counters);
            if (_lines != null) _telemetry.RecordLines(_lines.Lines);
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            _telemetry.Record(tick.Tick, Context.Counters);
            if (_lines != null) _telemetry.RecordLines(_lines.Lines);
        }
    }
}
