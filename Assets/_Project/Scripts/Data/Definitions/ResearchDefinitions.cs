using System.Collections.Generic;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de entrada del documento de investigación (research.json, 0.0.59).</summary>
    public enum ResearchKind : byte
    {
        /// <summary>Sección Técnica de Investigación: analistas, ritmo de estudio, cola, reembolso y hora del parte.</summary>
        Office = 0,

        /// <summary>Rama de estudio: agrupa expedientes por materia.</summary>
        Branch = 1,

        /// <summary>Expediente de investigación: horas de estudio, material, requisitos, pruebas y medidas.</summary>
        File = 2,
    }

    /// <summary>Pruebas que exige un expediente: un contador de la campaña y la cifra desde la que se puede abrir.</summary>
    public sealed class ResearchEvidence
    {
        public string Counter { get; internal set; }

        public double Amount { get; internal set; }

        public string Label { get; internal set; }
    }

    /// <summary>
    /// Entrada de research.json (0.0.59). La sección fija cuántos analistas estudian y a qué ritmo; las ramas
    /// agrupan los expedientes; cada expediente pide horas de estudio, material de Base Central al abrirlo,
    /// expedientes previos cerrados y pruebas reunidas en la campaña, y al cerrarse deja sus medidas en vigor
    /// como modificadores permanentes.
    /// </summary>
    public sealed class ResearchDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        public string Abbr { get; internal set; } = string.Empty;

        public ResearchKind Kind { get; internal set; }

        /// <summary>Sección: analistas de plantilla.</summary>
        public int Analysts { get; internal set; }

        /// <summary>Sección: tope de analistas con las salas de análisis.</summary>
        public int MaxAnalysts { get; internal set; }

        /// <summary>Sección: horas de estudio por analista y hora.</summary>
        public double HoursPerAnalyst { get; internal set; }

        /// <summary>Sección: expedientes en cola, además del que está en estudio.</summary>
        public int Queue { get; internal set; }

        /// <summary>Sección: parte del material que se recupera al anular un expediente empezado.</summary>
        public double Refund { get; internal set; }

        /// <summary>Sección: minuto del día del parte de la sección técnica.</summary>
        public int ReportMinute { get; internal set; }

        /// <summary>Expediente: rama.</summary>
        public string Branch { get; internal set; } = string.Empty;

        /// <summary>Expediente: signatura, p. ej. INF-01.</summary>
        public string Code { get; internal set; } = string.Empty;

        /// <summary>Expediente: escalón dentro de su rama (1 sin requisitos).</summary>
        public int Tier { get; internal set; }

        /// <summary>Expediente: horas de estudio.</summary>
        public double Hours { get; internal set; }

        /// <summary>Expediente: material que se retira de Base Central al abrirlo.</summary>
        public ItemBundle Cost { get; internal set; } = ItemBundle.Empty;

        /// <summary>Expediente: expedientes que deben estar cerrados para abrirlo.</summary>
        public IReadOnlyList<string> Requires { get; internal set; } = new string[0];

        /// <summary>Expediente: pruebas reunidas en la campaña (null si no las pide).</summary>
        public ResearchEvidence Evidence { get; internal set; }

        /// <summary>Expediente: medidas en vigor al cerrarlo.</summary>
        public IReadOnlyList<StatModifier> Effects { get; internal set; } = new StatModifier[0];

        /// <summary>Expediente: medidas en vigor en texto de parte, p. ej. "VIGILANCIA +6 %".</summary>
        public string Measures { get; internal set; } = string.Empty;

        /// <summary>Expediente: conclusiones que se dan por radio al cerrarlo.</summary>
        public string Findings { get; internal set; } = string.Empty;

        public int Order { get; internal set; }

        public string Description { get; internal set; } = string.Empty;

        public override string ToString() => Id;
    }
}
