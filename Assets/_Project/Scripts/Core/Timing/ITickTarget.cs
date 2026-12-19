namespace Retaguardia.Core.Timing
{
    /// <summary>
    /// Receptor de ciclos del <see cref="TickEngine"/>. El núcleo (<c>GameManager</c>)
    /// es el único receptor en producción; las pruebas usan receptores propios.
    /// </summary>
    public interface ITickTarget
    {
        /// <summary>Ejecuta el ciclo <paramref name="tick"/> (numeración desde 1).</summary>
        void ExecuteTick(long tick);
    }

    /// <summary>
    /// Vista de solo lectura del reloj de simulación para subsistemas, registro de
    /// radio y presentación.
    /// </summary>
    public interface ISimulationClock
    {
        /// <summary>
        /// Ciclo de referencia temporal: el ciclo en ejecución si hay uno en curso,
        /// o el último ciclo completado en caso contrario.
        /// </summary>
        long CurrentTick { get; }

        int TicksPerSecond { get; }

        /// <summary>Segundos de simulación al cierre de <see cref="CurrentTick"/>.</summary>
        double SimulationSeconds { get; }

        CampaignTime CurrentTime { get; }

        DayPhase CurrentPhase { get; }
    }
}
