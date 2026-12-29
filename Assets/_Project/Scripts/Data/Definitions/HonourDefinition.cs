using System.Collections.Generic;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de entrada de honours.json (0.0.64).</summary>
    public enum HonourKind
    {
        /// <summary>Junta de Recompensas: hora de la junta, artículo de los hitos y topes de moral.</summary>
        Board = 0,

        /// <summary>Condecoración individual a un hombre del frente o de retaguardia.</summary>
        Medal = 1,

        /// <summary>Hito del mando: una cifra de servicio o de campaña que el Alto Mando reconoce.</summary>
        Milestone = 2,
    }

    /// <summary>A quién se concede una condecoración.</summary>
    public enum HonourSide
    {
        /// <summary>Hombres de la guarnición.</summary>
        Front = 0,

        /// <summary>Personal de retaguardia.</summary>
        Rear = 1,
    }

    /// <summary>Hecho que motiva la propuesta de una condecoración.</summary>
    public enum HonourDeed
    {
        /// <summary>Combates en línea del hombre (de toda su hoja de servicio) desde el umbral.</summary>
        Engagements = 0,

        /// <summary>Horda rechazada en su sector: se propone al jefe de cada escuadra en posición.</summary>
        Horde = 1,

        /// <summary>Herido en combate que vuelve al servicio: se concede por derecho, sin cupo ni junta.</summary>
        Wounded = 2,

        /// <summary>Días en su oficio de un efectivo de retaguardia desde el umbral.</summary>
        Service = 3,
    }

    /// <summary>Alcance de la cifra de un hito.</summary>
    public enum MilestoneScope
    {
        /// <summary>Suma de todas las campañas: los grados se alcanzan una sola vez en el servicio.</summary>
        Service = 0,

        /// <summary>Cifra de la campaña en curso: se gana de nuevo en cada campaña que la cumple.</summary>
        Campaign = 1,
    }

    /// <summary>Grado de un hito: cifra que lo alcanza y expedientes de doctrina que ingresa.</summary>
    public sealed class HonourTier
    {
        public double At { get; internal set; }

        public double Reward { get; internal set; }
    }

    /// <summary>
    /// Entrada de honours.json (0.0.64): la Junta de Recompensas, una condecoración (hecho, umbral, cupo por campaña y
    /// moral que da a la escuadra o a la retaguardia mientras su titular sirve) o un hito del mando (contador, alcance,
    /// grados con su ingreso de expedientes, efectos por grado y, en los de campaña, una condición que no debe pasarse).
    /// </summary>
    public sealed class HonourDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public HonourKind Kind { get; internal set; }

        public string Name { get; internal set; }

        public string Abbr { get; internal set; } = string.Empty;

        /// <summary>Junta: artículo que ingresan los hitos (expedientes de doctrina).</summary>
        public string Item { get; internal set; } = string.Empty;

        /// <summary>Junta: minuto del día en que se reúne.</summary>
        public int Minute { get; internal set; }

        /// <summary>Junta: tope de moral que dan los condecorados a una escuadra.</summary>
        public double SquadCap { get; internal set; }

        /// <summary>Junta: tope de moral que dan los condecorados a la retaguardia.</summary>
        public double RearCap { get; internal set; }

        /// <summary>Junta: entradas del libro de honor que se conservan entre campañas.</summary>
        public int Roll { get; internal set; }

        public HonourSide Side { get; internal set; }

        public HonourDeed Deed { get; internal set; }

        /// <summary>Condecoración: combates o días desde los que se propone.</summary>
        public double Threshold { get; internal set; }

        /// <summary>Condecoración: concesiones por campaña (0 en las que se conceden por derecho).</summary>
        public int Quota { get; internal set; }

        /// <summary>Condecoración: moral que da su titular a la escuadra o a la retaguardia.</summary>
        public double Morale { get; internal set; }

        /// <summary>Se concede por derecho, sin propuesta ni cupo.</summary>
        public bool Automatic => Kind == HonourKind.Medal && Deed == HonourDeed.Wounded;

        /// <summary>Hito: contador de campaña que se mide.</summary>
        public string Counter { get; internal set; } = string.Empty;

        /// <summary>Hito: lo que mide, para los partes.</summary>
        public string Label { get; internal set; } = string.Empty;

        public MilestoneScope Scope { get; internal set; }

        public IReadOnlyList<HonourTier> Tiers { get; internal set; } = new HonourTier[0];

        /// <summary>Hito: efectos por grado alcanzado.</summary>
        public IReadOnlyList<StatModifier> Effects { get; internal set; } = new StatModifier[0];

        /// <summary>Hito: leyenda de los efectos.</summary>
        public string Legend { get; internal set; } = string.Empty;

        /// <summary>Hito de campaña: contador que no debe pasar de <see cref="GuardMax"/> (vacío si no hay condición).</summary>
        public string Guard { get; internal set; } = string.Empty;

        public double GuardMax { get; internal set; }

        /// <summary>Hito de campaña: leyenda de la condición.</summary>
        public string GuardLabel { get; internal set; } = string.Empty;

        public int Order { get; internal set; }

        public string Description { get; internal set; } = string.Empty;
    }
}
