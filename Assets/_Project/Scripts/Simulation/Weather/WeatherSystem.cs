using System;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;

namespace Retaguardia.Simulation.Weather
{
    /// <summary>
    /// Tiempo en el teatro de operaciones (0.0.81): fase de entorno, una pasada por minuto de campaña, antes de la
    /// producción y la logística, para que los efectos del minuto rijan ya ese mismo ciclo. Empieza en su primer ciclo
    /// (una partida anterior a la 0.0.81 cargada abre el tiempo en ese momento). Partes por la red de mando.
    /// </summary>
    public sealed class WeatherSystem : SimulationSystemBase
    {
        public const string SystemId = "sim.weather";

        private WeatherState _state;
        private Func<long, DayPhase> _phaseAt;

        public override string Id => SystemId;

        public override string DisplayName => "SECCIÓN METEOROLÓGICA";

        public override SimulationPhase Phase => SimulationPhase.Environment;

        /// <summary>Después del calendario de campaña.</summary>
        public override int Order => 20;

        protected override string Callsign => Callsigns.Operations;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<WeatherState>();
            _phaseAt = minute => Context.Calendar.PhaseAt(new CampaignTime(minute * CampaignTime.SecondsPerMinute));
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            long minute = tick.CampaignTime.TotalSeconds / 60;
            string report = _state.Advance(minute, tick.DayPhase, Context.GetRandomStream(WeatherState.RandomStream), _phaseAt);
            if (report.Length == 0) return;
            bool severe = _state.Current != null && _state.Current.Severity >= 3 && report.StartsWith("PARTE", StringComparison.Ordinal)
                || report.StartsWith("AVISO", StringComparison.Ordinal) && _state.Next != null && _state.Next.Severity >= 3;
            Report(LogChannel.Command, severe ? Precedence.Priority : Precedence.Routine, report);
        }
    }
}
