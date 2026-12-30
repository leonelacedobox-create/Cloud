using System.Collections.Generic;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de entrada de incidents.json (0.0.66).</summary>
    public enum IncidentKind
    {
        /// <summary>Centro de Operaciones Tácticas: cadencia de los incidentes.</summary>
        Board = 0,

        /// <summary>Clase de incidente táctico con sus opciones.</summary>
        Incident = 1,
    }

    /// <summary>Área de la base a la que afecta un incidente, para su presentación.</summary>
    public enum IncidentBranch
    {
        Industry = 0,
        Logistics = 1,
        Front = 2,
        Personnel = 3,
    }

    /// <summary>Pérdida de una parte de las existencias de un artículo en Base Central.</summary>
    public struct IncidentLoss
    {
        public ItemId Item;

        /// <summary>Parte de lo que hay (0–1).</summary>
        public double Share;
    }

    /// <summary>Consecuencias de una opción, en éxito o en fracaso.</summary>
    public sealed class IncidentOutcome
    {
        /// <summary>Texto del parte ("LA BRIGADA EXTINGUE EL FUEGO EN 40 MINUTOS.").</summary>
        public string Text { get; internal set; } = string.Empty;

        /// <summary>Material que entra en Base Central (lo que no cabe se pierde).</summary>
        public ItemBundle Gain { get; internal set; } = ItemBundle.Empty;

        /// <summary>Partes de existencias que se pierden.</summary>
        public IReadOnlyList<IncidentLoss> Losses { get; internal set; } = new IncidentLoss[0];

        /// <summary>Efectos temporales en el registro de modificadores.</summary>
        public IReadOnlyList<StatModifier> Effects { get; internal set; } = new StatModifier[0];

        /// <summary>Duración de los efectos (h).</summary>
        public int Hours { get; internal set; }

        /// <summary>Leyenda de los efectos ("CADENCIA DE LAS LÍNEAS −20 %").</summary>
        public string Legend { get; internal set; } = string.Empty;

        /// <summary>Hombres de retaguardia en servicio que pasan a enfermería.</summary>
        public int Injured { get; internal set; }

        /// <summary>Horas de enfermería.</summary>
        public int InjuredHours { get; internal set; }

        public bool IsEmpty => Gain.IsEmpty && Losses.Count == 0 && Effects.Count == 0 && Injured == 0;
    }

    /// <summary>Opción del mando ante un incidente: coste al ordenarla, probabilidad de éxito y consecuencias.</summary>
    public sealed class IncidentOption
    {
        /// <summary>"EXTINCIÓN CON LA BRIGADA DE LA BASE".</summary>
        public string Label { get; internal set; } = string.Empty;

        public ItemBundle Cost { get; internal set; } = ItemBundle.Empty;

        /// <summary>Probabilidad de éxito (1 = sin riesgo).</summary>
        public double Chance { get; internal set; } = 1;

        public IncidentOutcome Success { get; internal set; } = new IncidentOutcome();

        /// <summary>Consecuencias si fracasa (solo con <see cref="Chance"/> menor que 1).</summary>
        public IncidentOutcome Failure { get; internal set; }

        public bool Risky => Chance < 1 && Failure != null;
    }

    /// <summary>
    /// Entrada de incidents.json (0.0.66): el Centro de Operaciones Tácticas (horas de calma al abrir la campaña,
    /// media de horas entre incidentes, separación mínima e incidentes abiertos a la vez) o una clase de incidente
    /// (rama, autorización que la habilita, peso en el sorteo, horas antes de repetirse, plazo de respuesta, condición
    /// de existencias, parte, opciones y la que se aplica si vence el plazo sin orden del mando).
    /// </summary>
    public sealed class IncidentDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public IncidentKind Kind { get; internal set; }

        public string Name { get; internal set; }

        public string Abbr { get; internal set; } = string.Empty;

        public IncidentBranch Branch { get; internal set; }

        // ---------------------------------------------------------------- Centro

        /// <summary>Horas de calma desde que abre la campaña hasta el primer incidente posible.</summary>
        public int Quiet { get; internal set; }

        /// <summary>Media de horas entre incidentes.</summary>
        public double Mean { get; internal set; }

        /// <summary>Horas mínimas entre dos incidentes.</summary>
        public int Gap { get; internal set; }

        /// <summary>Incidentes abiertos a la vez.</summary>
        public int MaxOpen { get; internal set; }

        // ---------------------------------------------------------------- Incidente

        public string Unlock { get; internal set; } = string.Empty;

        /// <summary>Peso en el sorteo entre las clases posibles.</summary>
        public int Weight { get; internal set; }

        /// <summary>Horas desde que se abre antes de que pueda repetirse.</summary>
        public int Cooldown { get; internal set; }

        /// <summary>Minutos para la orden del mando.</summary>
        public int Deadline { get; internal set; }

        /// <summary>Artículo que debe haber en Base Central para que el incidente sea posible (vacío si ninguno).</summary>
        public string RequireItem { get; internal set; } = string.Empty;

        public double RequireAmount { get; internal set; }

        /// <summary>Parte de radio al abrirse.</summary>
        public string Report { get; internal set; } = string.Empty;

        public IReadOnlyList<IncidentOption> Options { get; internal set; } = new IncidentOption[0];

        /// <summary>Opción que se aplica si vence el plazo sin orden.</summary>
        public int Default { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; } = string.Empty;
    }
}
