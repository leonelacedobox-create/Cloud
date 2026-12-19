namespace Retaguardia.Core.Systems
{
    /// <summary>
    /// Consulta de autorizaciones del Alto Mando para módulos que no dependen de Progresión
    /// (industria, logística, frente). La implementa el estado de autorizaciones y se publica
    /// con <see cref="ServiceRegistry.Alias{TAlias}"/>.
    /// </summary>
    public interface IUnlockQuery
    {
        /// <summary>Verdadero si la autorización está concedida. Null o vacío cuenta como concedida.</summary>
        bool IsUnlocked(string unlockId);
    }
}
