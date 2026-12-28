using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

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

        /// <summary>
        /// Retira unidades enteras del depósito del puesto del sector para las escuadras (0.0.45) y las
        /// asienta como consumo del puesto. Devuelve las retiradas (menos si no hay existencias). Lo que
        /// falta se anota como demanda no atendida, salvo las <paramref name="counted"/> unidades de una
        /// petición anterior sin servir que ya se anotaron.
        /// </summary>
        int Draw(SectorDefinition sector, ItemId item, int units, int counted = 0);

        /// <summary>
        /// Caída del sector (0.0.46): el depósito de su puesto se pierde y el puesto deja de consumir y
        /// de recibir: los convoyes y vuelos que lleguen vuelven con la carga. Devuelve lo perdido.
        /// </summary>
        ItemBundle Abandon(SectorDefinition sector);

        /// <summary>El puesto del sector se perdió con la caída del sector.</summary>
        bool IsAbandoned(SectorDefinition sector);

        /// <summary>
        /// Recaptura del sector (0.0.47): el puesto abandonado se reabre con el depósito vacío y vuelve
        /// a consumir y a recibir convoyes y vuelos. Devuelve si estaba abandonado.
        /// </summary>
        bool Reopen(SectorDefinition sector);

        /// <summary>
        /// Evacuación del sector (0.0.54): retira del depósito del puesto hasta <paramref name="amount"/>
        /// del artículo para sacarlo a Base Central y lo asienta como evacuado. Devuelve lo retirado.
        /// </summary>
        double Evacuate(SectorDefinition sector, ItemId item, double amount);
    }
}
