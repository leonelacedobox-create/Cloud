using System;
using System.Collections.Generic;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de entrada de opening.json (0.0.86).</summary>
    public enum OpeningKind
    {
        /// <summary>El plan de apertura: autorización que lo pone en vigor y antelación del aviso de cada fase.</summary>
        Plan = 0,

        /// <summary>Fase del plan: minutos desde el enlace, condiciones y apoyo del Alto Mando mientras dura.</summary>
        Stage = 1,

        /// <summary>Hito de apertura: condición cuyo primer cumplimiento se anota, con su ventana de referencia.</summary>
        Milestone = 2,
    }

    /// <summary>
    /// Entrada de opening.json (0.0.86): el PLAN DE APERTURA con el que el Alto Mando entrega a la retaguardia el
    /// sostenimiento del perímetro. Al enlazar con los sectores su reserva cubre parte del consumo de los puestos y de la
    /// presión sobre el frente y la retira por fases; los hitos de apertura anotan cuándo se alcanza cada primer paso.
    /// </summary>
    public sealed class OpeningDefinition : IDefinition
    {
        public string Id { get; set; } = string.Empty;

        public OpeningKind Kind { get; set; }

        public string Name { get; set; } = string.Empty;

        /// <summary>Rótulo corto ("RESERVA", "1.ª CAJA").</summary>
        public string Abbreviation { get; set; } = string.Empty;

        public int Order { get; set; }

        public string Description { get; set; } = string.Empty;

        // ── Plan ──

        /// <summary>Autorización cuya concesión en campaña pone el plan en vigor (enlace con los sectores).</summary>
        public string Link { get; set; } = string.Empty;

        /// <summary>Minutos de antelación con que el Alto Mando avisa de la fase siguiente.</summary>
        public int Notice { get; set; }

        // ── Fase ──

        /// <summary>Minutos de campaña desde el enlace a partir de los que la fase puede entrar en vigor.</summary>
        public int After { get; set; }

        /// <summary>Condiciones adicionales (todas) para entrar en vigor; sin cumplirlas la fase espera.</summary>
        public IReadOnlyList<Condition> Conditions { get; set; } = Array.Empty<Condition>();

        /// <summary>Requisito de las condiciones, para el parte y el panel ("TRES CONVOYES ENTREGADOS EN LOS PUESTOS").</summary>
        public string Requirement { get; set; } = string.Empty;

        /// <summary>Apoyo del Alto Mando mientras rige la fase (vacío en la de responsabilidad plena).</summary>
        public IReadOnlyList<StatModifier> Effects { get; set; } = Array.Empty<StatModifier>();

        /// <summary>Leyenda del apoyo ("CONSUMO DE LOS PUESTOS −60 %, PRESIÓN ENEMIGA −35 %").</summary>
        public string Legend { get; set; } = string.Empty;

        /// <summary>Parte del Alto Mando al entrar en vigor.</summary>
        public string Message { get; set; } = string.Empty;

        // ── Hito ──

        /// <summary>Condición del hito (la primera vez que se cumple se anota el minuto).</summary>
        public Condition Goal { get; set; }

        /// <summary>Ventana de referencia del hito, en minutos de campaña desde el inicio (a x1, segundos reales): desde.</summary>
        public int From { get; set; }

        /// <summary>Ventana de referencia del hito: hasta.</summary>
        public int To { get; set; }
    }

    /// <summary>Lectura de opening.json: el plan, sus fases por minutos desde el enlace y los hitos de apertura.</summary>
    public sealed class OpeningCatalog
    {
        public static readonly OpeningCatalog Empty = new OpeningCatalog(Array.Empty<OpeningDefinition>());

        public OpeningCatalog(IEnumerable<OpeningDefinition> definitions)
        {
            var all = new List<OpeningDefinition>();
            var stages = new List<OpeningDefinition>();
            var milestones = new List<OpeningDefinition>();
            foreach (OpeningDefinition d in definitions)
            {
                all.Add(d);
                if (d.Kind == OpeningKind.Plan && Plan == null) Plan = d;
                else if (d.Kind == OpeningKind.Stage) stages.Add(d);
                else if (d.Kind == OpeningKind.Milestone) milestones.Add(d);
            }

            stages.Sort((a, b) => a.After != b.After ? a.After.CompareTo(b.After) : a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            milestones.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            All = all;
            Stages = stages;
            Milestones = milestones;
        }

        public IReadOnlyList<OpeningDefinition> All { get; }

        public OpeningDefinition Plan { get; }

        /// <summary>Fases por minutos desde el enlace; la última es la de responsabilidad plena (sin apoyo).</summary>
        public IReadOnlyList<OpeningDefinition> Stages { get; }

        public IReadOnlyList<OpeningDefinition> Milestones { get; }

        public bool IsEmpty => Plan == null || Stages.Count == 0;

        /// <summary>Valor del apoyo de una fase sobre una estadística (0 si no la toca).</summary>
        public static double EffectOn(OpeningDefinition stage, string stat)
        {
            if (stage == null) return 0;
            double v = 0;
            for (int i = 0; i < stage.Effects.Count; i++)
            {
                if (stage.Effects[i].Stat == stat) v += stage.Effects[i].Value;
            }

            return v;
        }
    }
}
