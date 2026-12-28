using Retaguardia.Data.Catalog;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Definitions
{
    /// <summary>
    /// Plan de recaptura de un sector caído (recovery.json, 0.0.47). La fuerza de recaptura son
    /// escuadras de tiro directo formadas con hombres de la reserva: se alistan en Base Central
    /// (<see cref="PrepHours"/>), marchan al sector y asaltan durante <see cref="AssaultHours"/>. Su
    /// potencia de asalto es la suma, por escuadra, de hombres × veteranía × (fuego + fuego contra
    /// masas); la relación de fuerzas R es esa potencia por los infectados que bate cada punto
    /// (<see cref="Power"/>) entre la infestación del sector. El asalto tiene éxito si R × F ≥ 1, con
    /// la fortuna del combate F repartida por igual en 1 ± <see cref="Spread"/>: seguro con R ≥ 1 / (1 −
    /// dispersión), imposible con R ≤ 1 / (1 + dispersión). Con éxito el sector vuelve en rojo con el control de
    /// <see cref="Control"/>, la fuerza queda de guarnición y el interior se consolida durante
    /// <see cref="ConsolidateHours"/>; si el asalto es rechazado, la fuerza se repliega y la infestación
    /// baja en proporción a R (<see cref="Repulse"/>, como mucho <see cref="MaxRepulse"/>).
    /// </summary>
    public sealed class RecoveryPlanDefinition : IDefinition
    {
        public string Id { get; internal set; }

        /// <summary>"ASALTO INMEDIATO", "ASALTO DELIBERADO".</summary>
        public string Name { get; internal set; }

        /// <summary>Nombre corto en los partes ("INMEDIATO").</summary>
        public string Short { get; internal set; }

        /// <summary>Escuadras mínimas de la fuerza.</summary>
        public int MinSquads { get; internal set; }

        /// <summary>Escuadras máximas de la fuerza (y nunca más que las plazas del sector).</summary>
        public int MaxSquads { get; internal set; }

        /// <summary>Horas de alistamiento en Base Central (sustituyen a la instrucción de una escuadra corriente).</summary>
        public double PrepHours { get; internal set; }

        /// <summary>Horas de asalto en el sector hasta la resolución.</summary>
        public double AssaultHours { get; internal set; }

        /// <summary>Infectados que bate cada punto de potencia de asalto.</summary>
        public double Power { get; internal set; }

        /// <summary>Material del plan, de Base Central, además del de las escuadras (combustible, explosivo…).</summary>
        public ItemBundle Cost { get; internal set; }

        /// <summary>Parte de la dotación de munición de cada escuadra que se gasta en el asalto.</summary>
        public double AmmoShare { get; internal set; }

        /// <summary>Probabilidad de baja por hombre si el asalto tiene éxito (con R = 1).</summary>
        public double SuccessLoss { get; internal set; }

        /// <summary>Probabilidad de baja por hombre si el asalto es rechazado (con R = 1).</summary>
        public double FailLoss { get; internal set; }

        /// <summary>Dispersión de la fortuna del combate: lo que el resultado puede apartarse de la relación de fuerzas.</summary>
        public double Spread { get; internal set; }

        /// <summary>Control del interior con el que vuelve el sector recuperado.</summary>
        public double Control { get; internal set; }

        /// <summary>Horas de limpieza y consolidación del interior tras la recaptura.</summary>
        public double ConsolidateHours { get; internal set; }

        /// <summary>Puntos de control por hora que añade la consolidación, con o sin infiltraciones recientes.</summary>
        public double ConsolidatePerHour { get; internal set; }

        /// <summary>
        /// Contención durante la consolidación: parte del control que no se pierde por cada infiltración
        /// mientras la fuerza de recaptura barre el interior (0 sin contención).
        /// </summary>
        public double Shield { get; internal set; }

        /// <summary>
        /// Acondicionamiento de las ruinas: integridad (parte de la máxima) con la que la fuerza deja
        /// en servicio las posiciones arrasadas o dañadas por debajo de ese nivel (0 sin acondicionar).
        /// </summary>
        public double Restore { get; internal set; }

        /// <summary>Asalto rechazado: parte de la infestación batida por cada unidad de R.</summary>
        public double Repulse { get; internal set; }

        /// <summary>Asalto rechazado: parte máxima de la infestación batida.</summary>
        public double MaxRepulse { get; internal set; }

        /// <summary>Autorización necesaria (vacía si no requiere).</summary>
        public string Unlock { get; internal set; }

        public int Order { get; internal set; }

        public int Index { get; internal set; }

        public string Description { get; internal set; }

        public override string ToString() => Name;
    }
}
