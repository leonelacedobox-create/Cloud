using Retaguardia.Data.Catalog;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Escuadras que repliega un plan de evacuación (0.0.54).</summary>
    public enum EvacuationScope : byte
    {
        /// <summary>Ninguna: la guarnición sigue en sus posiciones.</summary>
        None = 0,

        /// <summary>Las de armas de dotación (morteros, anticarros, ametralladoras pesadas y medias).</summary>
        Heavy = 1,

        /// <summary>Toda la guarnición, con la retaguardia de fusileros al final.</summary>
        All = 2,
    }

    /// <summary>
    /// Plan de evacuación de un sector (evacuation.json, 0.0.54). La sección de transporte del puesto
    /// saca el depósito a Base Central a razón de <see cref="LiftKgPerHour"/>: primero la munición por
    /// encima de la reserva de combate (<see cref="AmmoReserve"/> de las cajas que había al ordenar),
    /// luego los repuestos, el combustible y el resto. Las escuadras del alcance salen por escalones,
    /// una cada <see cref="EchelonMinutes"/>, las armas pesadas primero, con sus armas de dotación, que
    /// vuelven al parque; cada hombre de un escalón que sale con el sector en rojo cae con la
    /// probabilidad <see cref="PressureLoss"/> (la mitad en ámbar, nada en verde). Con
    /// <see cref="Cede"/>, cuando sale la retaguardia el sector se cede: cae sin repliegue bajo presión,
    /// sin armas abandonadas y con las posiciones intactas.
    /// </summary>
    public sealed class EvacuationPlanDefinition : IDefinition
    {
        public string Id { get; internal set; }

        /// <summary>"REPLIEGUE DEL DEPÓSITO", "EVACUACIÓN TOTAL".</summary>
        public string Name { get; internal set; }

        /// <summary>Nombre corto en los partes ("DEPÓSITO").</summary>
        public string Short { get; internal set; }

        /// <summary>El plan saca el depósito del puesto.</summary>
        public bool Depot { get; internal set; }

        /// <summary>Kilos por hora que la sección de transporte del puesto saca a Base Central.</summary>
        public double LiftKgPerHour { get; internal set; }

        /// <summary>Parte de las cajas de munición del depósito al ordenar que se deja a la guarnición.</summary>
        public double AmmoReserve { get; internal set; }

        /// <summary>Escuadras que repliega.</summary>
        public EvacuationScope Withdraw { get; internal set; }

        /// <summary>Minutos entre escalones (el primero sale a los mismos minutos de la orden).</summary>
        public double EchelonMinutes { get; internal set; }

        /// <summary>Escuadras de fusileros que cubren la salida y salen las últimas, con el depósito fuera.</summary>
        public int Rearguard { get; internal set; }

        /// <summary>Probabilidad de baja por hombre de un escalón que sale con el sector en rojo.</summary>
        public double PressureLoss { get; internal set; }

        /// <summary>Con la retaguardia fuera, el sector se cede.</summary>
        public bool Cede { get; internal set; }

        /// <summary>Estado mínimo del sector para ordenarlo (verde, ámbar o rojo).</summary>
        public SectorStatus MinStatus { get; internal set; }

        /// <summary>Material de Base Central que consume la operación (combustible de la sección de transporte).</summary>
        public ItemBundle Cost { get; internal set; } = ItemBundle.Empty;

        /// <summary>Autorización que exige (vacía si ninguna).</summary>
        public string Unlock { get; internal set; } = string.Empty;

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        /// <summary>Posición en la tabla del catálogo.</summary>
        public int Index { get; internal set; }
    }
}
