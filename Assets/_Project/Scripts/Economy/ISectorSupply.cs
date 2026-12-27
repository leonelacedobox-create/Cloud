using Retaguardia.Data.Definitions;

namespace Retaguardia.Economy
{
    /// <summary>
    /// Contrato del abastecimiento de los sectores del frente (0.0.41). Lo publica quien mantiene los
    /// depósitos de los puestos avanzados (Logística) y lo consulta el frente (Combate) sin depender
    /// de él: existencias del depósito del sector y autonomía al consumo vigente.
    /// </summary>
    public interface ISectorSupply
    {
        /// <summary>Los puestos avanzados tienen su dotación y su sostenimiento en marcha.</summary>
        bool SupplyActive { get; }

        /// <summary>Depósito del puesto avanzado del sector (null si no tiene).</summary>
        Stockpile DepotOf(SectorDefinition sector);

        /// <summary>Días de existencias del artículo que antes se agota, al consumo vigente (infinito sin consumo).</summary>
        double AutonomyOf(SectorDefinition sector);

        /// <summary>Nombre del artículo que antes se agota (vacío sin consumo).</summary>
        string CriticalOf(SectorDefinition sector);
    }
}
