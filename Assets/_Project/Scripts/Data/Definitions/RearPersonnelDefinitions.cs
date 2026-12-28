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
}
