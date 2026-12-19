namespace Retaguardia.Core.Systems
{
    /// <summary>
    /// Fases de un ciclo de simulación, ejecutadas en orden ascendente. Dentro de cada
    /// fase, los subsistemas se ordenan por <see cref="ISimulationSystem.Order"/> y luego
    /// por <see cref="ISimulationSystem.Id"/> (orden ordinal), lo que hace el orden de
    /// ejecución independiente del orden de registro.
    ///
    /// Antes de la primera fase, el núcleo aplica las órdenes encoladas del jugador.
    /// </summary>
    public enum SimulationPhase
    {
        /// <summary>Calendario, clima, eventos globales.</summary>
        Environment = 100,

        /// <summary>Recolección, prensas, fundición, refinería, energía.</summary>
        Production = 200,

        /// <summary>Almacenes, paletización, convoyes, rutas.</summary>
        Logistics = 300,

        /// <summary>Sectores, guarniciones, oleadas, consumo de munición.</summary>
        Frontline = 400,

        /// <summary>Resolución de daños, caídas de sector, recompensas.</summary>
        Resolution = 500,

        /// <summary>Telemetría, alertas, partes periódicos. No debe alterar el estado de juego.</summary>
        Reporting = 900,
    }

    public static class SimulationPhaseExtensions
    {
        public static bool IsDefined(this SimulationPhase phase)
        {
            switch (phase)
            {
                case SimulationPhase.Environment:
                case SimulationPhase.Production:
                case SimulationPhase.Logistics:
                case SimulationPhase.Frontline:
                case SimulationPhase.Resolution:
                case SimulationPhase.Reporting:
                    return true;
                default:
                    return false;
            }
        }
    }
}
