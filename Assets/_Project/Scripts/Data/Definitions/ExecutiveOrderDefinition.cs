using System.Collections.Generic;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de entrada de executive.json (0.0.65).</summary>
    public enum ExecutiveKind
    {
        /// <summary>Gabinete del Mando: plazas de orden simultánea.</summary>
        Cabinet = 0,

        /// <summary>Orden ejecutiva con su vigencia, su secuela y su enfriamiento.</summary>
        Order = 1,
    }

    /// <summary>Área del mando a la que pertenece una orden ejecutiva, para su presentación.</summary>
    public enum ExecutiveBranch
    {
        Industry = 0,
        Logistics = 1,
        Front = 2,
        Personnel = 3,
        Staff = 4,
    }

    /// <summary>
    /// Entrada de executive.json (0.0.65): el Gabinete del Mando (plazas de orden simultánea) o una orden ejecutiva
    /// (vigencia, coste al cursarla, mantenimiento por hora, medidas en vigor, secuela al cesar y enfriamiento hasta que
    /// se puede volver a cursar). Las órdenes de un mismo grupo se excluyen entre sí mientras están en vigor.
    /// </summary>
    public sealed class ExecutiveOrderDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public ExecutiveKind Kind { get; internal set; }

        public string Name { get; internal set; }

        public string Abbr { get; internal set; } = string.Empty;

        public ExecutiveBranch Branch { get; internal set; }

        /// <summary>Gabinete: plazas de orden simultánea de base.</summary>
        public int Slots { get; internal set; }

        /// <summary>Grupo de exclusión (vacío si ninguno): solo una orden del grupo en vigor a la vez.</summary>
        public string Group { get; internal set; } = string.Empty;

        /// <summary>Autorización del Alto Mando que la habilita (vacío si ninguna).</summary>
        public string Unlock { get; internal set; } = string.Empty;

        /// <summary>Vigencia en minutos de campaña.</summary>
        public int Duration { get; internal set; }

        /// <summary>Enfriamiento en minutos desde que cesa hasta que se puede volver a cursar.</summary>
        public int Cooldown { get; internal set; }

        /// <summary>Duración de la secuela en minutos desde que cesa (0 si no tiene).</summary>
        public int Aftermath { get; internal set; }

        /// <summary>Coste en Base Central al cursarla.</summary>
        public ItemBundle Cost { get; internal set; } = ItemBundle.Empty;

        /// <summary>Mantenimiento en Base Central a cada hora de vigencia; si falta, la orden caduca.</summary>
        public ItemBundle Upkeep { get; internal set; } = ItemBundle.Empty;

        public IReadOnlyList<StatModifier> Effects { get; internal set; } = new StatModifier[0];

        public IReadOnlyList<StatModifier> AfterEffects { get; internal set; } = new StatModifier[0];

        /// <summary>Leyenda de las medidas en vigor, para los partes.</summary>
        public string Legend { get; internal set; } = string.Empty;

        /// <summary>Leyenda de la secuela, para los partes.</summary>
        public string AfterLegend { get; internal set; } = string.Empty;

        public int Order { get; internal set; }

        public string Description { get; internal set; } = string.Empty;
    }
}
