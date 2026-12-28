using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Economy
{
    /// <summary>
    /// Contrato del gasto de munición del frente (0.0.45). Lo publica quien lleva la munición de las
    /// guarniciones (Combate) y lo consulta el sostenimiento de los puestos (Logística) sin depender
    /// de él: con el enlace, las escuadras retiran del depósito del puesto de su sector las cajas que
    /// disparan (<see cref="ISectorSupply.Draw"/>), a cuenta de su asignación diaria, y el sostenimiento
    /// estima autonomía y demanda con lo mayor entre esa asignación y el gasto medido.
    /// </summary>
    public interface ISectorExpenditure
    {
        /// <summary>Las guarniciones están enlazadas y su munición sale de los depósitos de los puestos.</summary>
        bool ExpenditureActive { get; }

        /// <summary>Consumo estimado del artículo en el sector, en unidades del artículo por día (gasto medido de las últimas 24 h).</summary>
        double PerDayOf(SectorDefinition sector, ItemId item);
    }
}
