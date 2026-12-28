using System.Collections.Generic;
using Retaguardia.Core.Logging;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Oficio del personal de retaguardia (0.0.56). El valor es el índice de su plantilla.</summary>
    public enum RearTrade : byte
    {
        /// <summary>Armeros: puestos manuales y prensas.</summary>
        Armorers = 0,

        /// <summary>Ingenieros: obras de vías, fortificación y secciones de zapadores.</summary>
        Engineers = 1,

        /// <summary>Conductores: velocidad de los convoyes, averías y primer escalón de mantenimiento.</summary>
        Drivers = 2,

        /// <summary>Operadores de radio: puestos de la red de tránsito y su alcance.</summary>
        RadioOperators = 3,

        /// <summary>Equipos de salvamento: carga y cuadrillas del salvamento en ruta.</summary>
        Salvage = 4,
    }

    /// <summary>Cómo actúa la plantilla de un oficio sobre una estadística.</summary>
    public enum TradeEffectKind : byte
    {
        /// <summary>
        /// Factor multiplicativo: <see cref="TradeEffect.AtZero"/> sin nadie, 1 con la plantilla justa y
        /// <see cref="TradeEffect.AtMax"/> con el tope cubierto; lineal entre medias.
        /// </summary>
        Factor = 0,

        /// <summary>Suma un puesto por cada <see cref="TradeEffect.Per"/> efectivos por encima de la plantilla.</summary>
        Surplus = 1,
    }

    /// <summary>Efecto de un oficio sobre una estadística del juego.</summary>
    public sealed class TradeEffect
    {
        public string Stat { get; internal set; }

        public TradeEffectKind Kind { get; internal set; }

        public double AtZero { get; internal set; } = 1;

        public double AtMax { get; internal set; } = 1;

        public int Per { get; internal set; } = 1;
    }

    /// <summary>
    /// Oficio de retaguardia (trades.json, 0.0.56): dotación inicial, plantilla, tope, ración diaria por
    /// cabeza (su haber en especie), demora de incorporación desde el Alto Mando, horas de reconversión
    /// y efectos sobre las estadísticas. Con la plantilla justa y ración completa los efectos son neutros.
    /// </summary>
    public sealed class TradeDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        /// <summary>"ARMERO".</summary>
        public string Singular { get; internal set; }

        /// <summary>"ARM".</summary>
        public string Abbr { get; internal set; }

        public RearTrade Trade { get; internal set; }

        public int Initial { get; internal set; }

        public int Establishment { get; internal set; }

        public int Max { get; internal set; }

        /// <summary>Raciones por cabeza y día con ración normal.</summary>
        public double Rations { get; internal set; }

        public int ArrivalHours { get; internal set; }

        public int RetrainHours { get; internal set; }

        public IReadOnlyList<TradeEffect> Effects { get; internal set; } = new TradeEffect[0];

        /// <summary>
        /// Efectos de la pericia del oficio (0.0.57), siempre factores: <see cref="TradeEffect.AtZero"/> con
        /// todos bisoños, 1 con todos titulares y <see cref="TradeEffect.AtMax"/> con todos decanos. Recogen
        /// el desperdicio de material, el consumo y el desgaste que depende de la mano del oficio.
        /// </summary>
        public IReadOnlyList<TradeEffect> Proficiency { get; internal set; } = new TradeEffect[0];

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        public override string ToString() => Id;
    }

    /// <summary>Clase de entrada del documento de racionamiento.</summary>
    public enum RationingKind : byte
    {
        /// <summary>Orden de racionamiento del mando: qué parte de la ración se reparte.</summary>
        Order = 0,

        /// <summary>Estado de ración del personal según lo que ha comido en las tres últimas comidas.</summary>
        State = 1,

        /// <summary>Intendencia de la base: cupo diario, cupo de peticiones y horas de comida.</summary>
        Commissary = 2,
    }

    /// <summary>
    /// Entrada de rationing.json (0.0.56): órdenes de racionamiento (parte de la ración), estados de ración
    /// (umbral y eficiencia) y la intendencia (cupo diario del Alto Mando, cupo de incorporaciones y comidas).
    /// </summary>
    public sealed class RationingDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        public RationingKind Kind { get; internal set; }

        /// <summary>Escalón: 0 el mejor.</summary>
        public int Level { get; internal set; }

        /// <summary>Orden: parte de la ración repartida (1 = completa).</summary>
        public double Share { get; internal set; } = 1;

        /// <summary>Estado: fracción de ración media de las tres últimas comidas desde la que rige.</summary>
        public double From { get; internal set; }

        /// <summary>Estado: rendimiento del personal (1 = pleno).</summary>
        public double Efficiency { get; internal set; } = 1;

        public Precedence Precedence { get; internal set; } = Precedence.Routine;

        /// <summary>Intendencia: raciones del cupo diario del Alto Mando.</summary>
        public int Allotment { get; internal set; }

        /// <summary>Intendencia: minuto del día en que llega el cupo.</summary>
        public int AllotmentMinute { get; internal set; }

        /// <summary>Intendencia: incorporaciones que el Alto Mando atiende al día.</summary>
        public int Quota { get; internal set; }

        /// <summary>Intendencia: minutos del día de cada comida.</summary>
        public IReadOnlyList<int> Meals { get; internal set; } = new int[0];

        /// <summary>Intendencia: horas seguidas sin ración tras las que el Alto Mando retira a un efectivo cada día.</summary>
        public int WithdrawHours { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        public override string ToString() => Id;
    }

    /// <summary>Clase de entrada del documento de veteranía (experience.json, 0.0.57).</summary>
    public enum ExperienceKind : byte
    {
        /// <summary>Grado de veteranía en el oficio: días desde los que rige, rendimiento y riesgo de accidente.</summary>
        Grade = 0,

        /// <summary>Instrucción intensiva de los bisoños por los titulares del oficio.</summary>
        Instruction = 1,

        /// <summary>Accidentes de servicio: horas de enfermería, gravedad y efecto del hambre.</summary>
        Accidents = 2,

        /// <summary>Servicio: antigüedad de la dotación inicial, traslados de titulares y reconversiones.</summary>
        Service = 3,
    }

    /// <summary>
    /// Entrada de experience.json (0.0.57). Los grados (BISOÑO, TITULAR, VETERANO, DECANO) rigen desde unos días
    /// de experiencia en el oficio; cada uno da un rendimiento por cabeza (el titular rinde 1) y un riesgo de
    /// accidente al día que, dentro del grado, baja linealmente hasta el del grado siguiente. La instrucción
    /// intensiva acelera el aprendizaje de los bisoños a costa del rendimiento de quien los instruye. Los
    /// accidentes llevan a enfermería unas horas y, a veces, a la evacuación. El servicio fija la antigüedad de
    /// la dotación inicial, cómo llegan los titulares trasladados y qué parte de su experiencia conserva un
    /// reconvertido.
    /// </summary>
    public sealed class ExperienceDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        /// <summary>Grado: "BISOÑOS".</summary>
        public string Plural { get; internal set; }

        /// <summary>Grado: "BIS".</summary>
        public string Abbr { get; internal set; }

        public ExperienceKind Kind { get; internal set; }

        /// <summary>Grado: escalón, 0 el menos experto.</summary>
        public int Level { get; internal set; }

        /// <summary>Grado: días de experiencia en el oficio desde los que rige.</summary>
        public double FromDays { get; internal set; }

        /// <summary>Grado: rendimiento por cabeza (el titular, 1).</summary>
        public double Efficiency { get; internal set; } = 1;

        /// <summary>Grado: probabilidad de accidente de servicio al día al entrar en el grado.</summary>
        public double Accidents { get; internal set; }

        /// <summary>Instrucción: multiplicador del aprendizaje de los bisoños.</summary>
        public double LearnRate { get; internal set; } = 1;

        /// <summary>Instrucción: rendimiento que pierden los instructores mientras dura.</summary>
        public double TutorCost { get; internal set; }

        /// <summary>Instrucción: factor del riesgo de accidente de los bisoños instruidos.</summary>
        public double AccidentFactor { get; internal set; } = 1;

        /// <summary>Instrucción: titulares o más en servicio necesarios por cada tres bisoños para instruirlos a pleno ritmo.</summary>
        public int TutorsPerThree { get; internal set; } = 1;

        /// <summary>Accidentes: horas mínimas de enfermería.</summary>
        public int InjuryHoursMin { get; internal set; }

        /// <summary>Accidentes: horas máximas de enfermería.</summary>
        public int InjuryHoursMax { get; internal set; }

        /// <summary>Accidentes: parte de los accidentes que evacúan al herido fuera de la base.</summary>
        public double Severe { get; internal set; }

        /// <summary>Accidentes: aumento del riesgo por cada punto de rendimiento perdido por el hambre (2 = el doble a media ración perdida).</summary>
        public double Hunger { get; internal set; }

        /// <summary>Servicio: experiencia mínima de la dotación inicial, en días.</summary>
        public double InitialMinDays { get; internal set; }

        /// <summary>Servicio: experiencia máxima de la dotación inicial, en días.</summary>
        public double InitialMaxDays { get; internal set; }

        /// <summary>Servicio: experiencia con la que llega un titular trasladado, en días.</summary>
        public double TransferDays { get; internal set; }

        /// <summary>Servicio: multiplicador de la demora de llegada de un titular trasladado.</summary>
        public int TransferDelay { get; internal set; } = 1;

        /// <summary>Servicio: plazas del cupo diario de incorporaciones que consume cada titular trasladado.</summary>
        public int TransferQuota { get; internal set; } = 1;

        /// <summary>Servicio: parte de la experiencia que conserva un reconvertido en su nuevo oficio.</summary>
        public double RetainShare { get; internal set; }

        public Precedence Precedence { get; internal set; } = Precedence.Routine;

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        public override string ToString() => Id;
    }
}
