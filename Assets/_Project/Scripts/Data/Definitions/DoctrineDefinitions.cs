using System.Collections.Generic;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de entrada del documento de doctrina (doctrine.json, 0.0.61).</summary>
    public enum DoctrineKind : byte
    {
        /// <summary>Oficina de Doctrina: oficiales, ritmo de redacción, hora del parte y artículo que se ingresa al codificar.</summary>
        Office = 0,

        /// <summary>Rama de doctrina: agrupa expedientes por materia.</summary>
        Branch = 1,

        /// <summary>Expediente de doctrina: horas de redacción, requisitos, pruebas de campaña, normas y expedientes que ingresa.</summary>
        Document = 2,
    }

    /// <summary>
    /// Entrada de doctrine.json (0.0.61). La oficina fija cuántos oficiales redactan y a qué ritmo; las ramas agrupan
    /// los expedientes; cada expediente pide expedientes previos codificados, pruebas reunidas en la campaña en curso y
    /// horas de redacción. Al codificarlo, sus normas rigen como modificadores en todas las campañas y su redacción
    /// ingresa expedientes de doctrina en el archivo.
    /// </summary>
    public sealed class DoctrineDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        public string Abbr { get; internal set; } = string.Empty;

        public DoctrineKind Kind { get; internal set; }

        /// <summary>Oficina: oficiales de plantilla.</summary>
        public int Officers { get; internal set; }

        /// <summary>Oficina: tope de oficiales.</summary>
        public int MaxOfficers { get; internal set; }

        /// <summary>Oficina: horas de redacción por oficial y hora.</summary>
        public double HoursPerOfficer { get; internal set; }

        /// <summary>Oficina: minuto del día del parte de la oficina.</summary>
        public int ReportMinute { get; internal set; }

        /// <summary>Oficina: artículo que se ingresa en Base Central al codificar (expedientes de doctrina).</summary>
        public string Item { get; internal set; } = string.Empty;

        /// <summary>Expediente: rama.</summary>
        public string Branch { get; internal set; } = string.Empty;

        /// <summary>Expediente: signatura, p. ej. DOC-IND-1.</summary>
        public string Code { get; internal set; } = string.Empty;

        /// <summary>Expediente: escalón dentro de su rama (1 sin requisitos).</summary>
        public int Tier { get; internal set; }

        /// <summary>Expediente: horas de redacción.</summary>
        public double Hours { get; internal set; }

        /// <summary>Expediente: expedientes de doctrina que ingresa en el archivo al codificarse.</summary>
        public double Reward { get; internal set; }

        /// <summary>Expediente: expedientes que deben estar codificados para redactarlo.</summary>
        public IReadOnlyList<string> Requires { get; internal set; } = new string[0];

        /// <summary>Expediente: pruebas que pide en la campaña en curso (mismo formato que la investigación).</summary>
        public ResearchEvidence Evidence { get; internal set; }

        /// <summary>Expediente: normas en vigor al codificarlo, en todas las campañas.</summary>
        public IReadOnlyList<StatModifier> Effects { get; internal set; } = new StatModifier[0];

        /// <summary>Expediente: normas en texto de parte, p. ej. "VIGILANCIA +4 %".</summary>
        public string Measures { get; internal set; } = string.Empty;

        /// <summary>Expediente: tesis que se da por radio al codificarlo.</summary>
        public string Thesis { get; internal set; } = string.Empty;

        public int Order { get; internal set; }

        public string Description { get; internal set; } = string.Empty;

        public override string ToString() => Id;
    }
}
