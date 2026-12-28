using Retaguardia.Data.Definitions;

namespace Retaguardia.Economy
{
    /// <summary>
    /// Contrato del tiempo restante de combate de los sectores (0.0.48). Lo publica el frente (Combate)
    /// y lo consulta la logística (las órdenes permanentes que disparan por tiempo de fuego) sin
    /// depender de él.
    /// </summary>
    public interface ISectorEndurance
    {
        /// <summary>El tiempo restante de combate está en seguimiento.</summary>
        bool EnduranceActive { get; }

        /// <summary>
        /// Horas de fuego que le quedan al sector al consumo actual con la munición a mano, en el
        /// depósito de su puesto y en camino: las del calibre que antes se agota. Infinito sin consumo
        /// o con la munición a cargo del Alto Mando; NaN si el sector no tiene escuadras en posición.
        /// </summary>
        double HoursOf(SectorDefinition sector);

        /// <summary>Calibre que limita el tiempo restante ("7.62"; vacío sin consumo).</summary>
        string CriticalOf(SectorDefinition sector);
    }
}
