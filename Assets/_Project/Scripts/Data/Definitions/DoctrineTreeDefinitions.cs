using System.Collections.Generic;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de entrada de tree.json (0.0.62).</summary>
    public enum DoctrineTreeKind
    {
        /// <summary>Junta de Doctrina: artículo que se invierte en las normas permanentes.</summary>
        Board = 0,
        /// <summary>Rama del árbol: nombre y abreviatura.</summary>
        Branch = 1,
        /// <summary>Norma permanente con sus rangos, coste, requisitos y efectos.</summary>
        Node = 2,
    }

    /// <summary>Requisito de una norma: otra norma de su rama con el rango mínimo.</summary>
    public sealed class DoctrineTreeRequirement
    {
        public string Node { get; internal set; }
        public int Rank { get; internal set; }
    }

    /// <summary>Entrega al abrir cada campaña por rango adoptado.</summary>
    public sealed class DoctrineTreeStock
    {
        public string Item { get; internal set; }
        public double Amount { get; internal set; }
    }

    /// <summary>
    /// Entrada de tree.json: la Junta de Doctrina, las ramas y las normas permanentes. Una norma tiene uno o varios
    /// rangos; el coste del rango r es <c>Cost × Growth^(r−1)</c> redondeado. Sus efectos son modificadores por rango,
    /// su acopio se entrega en Base Central al abrir cada campaña por rango adoptado y sus autorizaciones se conceden
    /// desde el primer minuto de cada campaña.
    /// </summary>
    public sealed class DoctrineTreeDefinition : IDefinition
    {
        public string Id { get; internal set; }
        public string Name { get; internal set; }
        public string Abbr { get; internal set; }
        public DoctrineTreeKind Kind { get; internal set; }
        /// <summary>Junta: artículo que se invierte (debe conservarse en el repliegue).</summary>
        public string Item { get; internal set; }
        public string Branch { get; internal set; }
        public int Ranks { get; internal set; }
        public double Cost { get; internal set; }
        public double Growth { get; internal set; }
        public IReadOnlyList<DoctrineTreeRequirement> Requires { get; internal set; }
        /// <summary>Modificadores de un rango; el rango n aplica cada uno escalado n veces.</summary>
        public IReadOnlyList<StatModifier> Effects { get; internal set; }
        /// <summary>Leyenda de parte del efecto ("VIGILANCIA").</summary>
        public string Label { get; internal set; }
        public IReadOnlyList<DoctrineTreeStock> Stock { get; internal set; }
        public IReadOnlyList<string> Unlocks { get; internal set; }
        public int Order { get; internal set; }
        public string Description { get; internal set; }

        /// <summary>Coste en artículos del rango dado (1 = primero).</summary>
        public int CostOf(int rank)
        {
            if (rank < 1) return 0;
            return (int)System.Math.Max(1, System.Math.Round(Cost * System.Math.Pow(Growth, rank - 1), System.MidpointRounding.AwayFromZero));
        }
    }
}
