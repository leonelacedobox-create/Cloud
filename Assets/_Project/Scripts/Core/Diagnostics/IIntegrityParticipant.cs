namespace Retaguardia.Core.Diagnostics
{
    /// <summary>
    /// Servicio con estado que se somete a la inspección de integridad (0.0.89): comprueba sus propios invariantes
    /// (cantidades finitas y no negativas, topes, carga en custodia que cuadra) y anota cada falta en la inspección.
    /// La inspección solo lee: un participante no corrige nada al inspeccionarse.
    /// </summary>
    public interface IIntegrityParticipant
    {
        /// <summary>Clave estable del participante en las faltas (p. ej. "eco.stock").</summary>
        string IntegrityKey { get; }

        void Inspect(IntegrityInspection inspection);
    }
}
