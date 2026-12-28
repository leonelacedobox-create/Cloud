using Retaguardia.Data.Definitions;

namespace Retaguardia.Economy
{
    /// <summary>
    /// Contrato de las evacuaciones de los sectores (0.0.54). Lo publica el frente (Combate) y lo
    /// consulta la logística sin depender de él: un puesto cuyo depósito se está sacando a Base Central
    /// no se repone con las órdenes permanentes.
    /// </summary>
    public interface ISectorEvacuation
    {
        /// <summary>El sector tiene una evacuación en curso que saca el depósito de su puesto.</summary>
        bool IsLiftingDepot(SectorDefinition sector);
    }
}
