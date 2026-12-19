namespace Retaguardia.Core.Systems
{
    /// <summary>Resultado de una orden de obra de mejora dada desde otro módulo.</summary>
    public enum WorksOrderResult
    {
        Done = 0,
        InsufficientResources = 1,
        Refused = 2,
    }

    /// <summary>
    /// Obras de mejora para módulos que no dependen de Progresión (0.0.25: el diagnóstico de la
    /// industria recomienda obras de almacén y la dirección de producción las ordena). La
    /// implementa el estado de mejoras y se publica con <see cref="ServiceRegistry.Alias{TAlias}"/>.
    /// El coste de cada nivel sale del catálogo de mejoras.
    /// </summary>
    public interface IUpgradeWorks
    {
        /// <summary>Nivel adquirido de la mejora (0 si no consta).</summary>
        int LevelOf(string upgradeId);

        /// <summary>Autorizada, por debajo de su nivel máximo y con sus requisitos cumplidos (sin mirar existencias).</summary>
        bool CanOrder(string upgradeId);

        /// <summary>Ejecuta la obra del siguiente nivel con sus reglas, coste y partes de siempre.</summary>
        WorksOrderResult Order(SimulationContext context, in TickContext tick, string upgradeId);
    }
}
