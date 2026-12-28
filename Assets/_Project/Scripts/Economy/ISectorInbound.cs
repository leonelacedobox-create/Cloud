using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Economy
{
    /// <summary>Lote en camino al puesto avanzado de un sector (0.0.48): artículo tal como entra en el depósito, cantidad y llegada.</summary>
    public struct InboundLot
    {
        public InboundLot(ItemId item, double units, double etaMinutes, bool air, int number)
        {
            Item = item;
            Units = units;
            EtaMinutes = etaMinutes;
            Air = air;
            Number = number;
        }

        /// <summary>Artículo que entra en el depósito (la caja, no el palé).</summary>
        public ItemId Item;

        /// <summary>Unidades del artículo (cajas, litros, lotes).</summary>
        public double Units;

        /// <summary>Minutos estimados hasta la entrega, con la carga o la descarga pendiente.</summary>
        public double EtaMinutes;

        /// <summary>Viaja en un vuelo del puente aéreo (si no, en un convoy).</summary>
        public bool Air;

        /// <summary>Número del convoy o del vuelo.</summary>
        public int Number;
    }

    /// <summary>
    /// Contrato de lo que va en camino a los sectores del frente (0.0.48). Lo publica quien mueve los
    /// convoyes y los vuelos (Logística) y lo consulta el frente (Combate) para el tiempo restante de
    /// combate sin depender de él.
    /// </summary>
    public interface ISectorInbound
    {
        /// <summary>
        /// Añade a <paramref name="into"/> los lotes en camino al puesto del sector (convoyes en carga,
        /// en marcha o descargando y vuelos en carga, en vuelo o sobre el puesto), con su llegada
        /// estimada. Devuelve cuántos añadió.
        /// </summary>
        int InboundTo(SectorDefinition sector, List<InboundLot> into);
    }
}
