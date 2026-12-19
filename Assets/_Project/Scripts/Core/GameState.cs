namespace Retaguardia.Core
{
    /// <summary>Estado de ciclo de vida del núcleo.</summary>
    public enum GameState
    {
        /// <summary>Construido; admite instalación de módulos.</summary>
        Created = 0,

        /// <summary>Operaciones en curso (la pausa es una cadencia, no un estado).</summary>
        Running = 1,

        /// <summary>Falla crítica: reloj detenido, estado no fiable. Solo admite cierre.</summary>
        Faulted = 2,

        /// <summary>Núcleo detenido. Terminal.</summary>
        Shutdown = 3,
    }
}
