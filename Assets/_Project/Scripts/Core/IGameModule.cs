namespace Retaguardia.Core
{
    /// <summary>
    /// Módulo de juego (Simulación, Economía, Logística, Combate...). Registra sus
    /// subsistemas en el núcleo antes del arranque. El núcleo no conoce ningún módulo
    /// concreto: la composición se hace en <c>Retaguardia.Composition</c>.
    /// </summary>
    public interface IGameModule
    {
        /// <summary>Nombre operativo del módulo (p. ej. "SIMULACIÓN").</summary>
        string Name { get; }

        void Install(GameManager game);
    }
}
