using Retaguardia.Core.Timing;

namespace Retaguardia.Core.Systems
{
    /// <summary>
    /// Datos inmutables del ciclo en ejecución. El ciclo N simula el intervalo
    /// ((N-1)·dt, N·dt]; las horas indicadas corresponden al cierre del intervalo.
    /// </summary>
    public readonly struct TickContext
    {
        public TickContext(long tick, double deltaSeconds, double simulationSeconds, CampaignTime campaignTime, DayPhase dayPhase)
        {
            Tick = tick;
            DeltaSeconds = deltaSeconds;
            SimulationSeconds = simulationSeconds;
            CampaignTime = campaignTime;
            DayPhase = dayPhase;
        }

        /// <summary>Índice del ciclo (desde 1).</summary>
        public long Tick { get; }

        /// <summary>Segundos de simulación por ciclo. Constante durante toda la partida.</summary>
        public double DeltaSeconds { get; }

        /// <summary>Segundos de simulación al cierre del ciclo.</summary>
        public double SimulationSeconds { get; }

        public CampaignTime CampaignTime { get; }

        public DayPhase DayPhase { get; }
    }
}
