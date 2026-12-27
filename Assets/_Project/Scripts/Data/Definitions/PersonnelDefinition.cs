using System.Collections.Generic;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>
    /// Empleo de tropa o suboficial (ranks.json, 0.0.43): nombre, abreviatura de radio, grado
    /// (orden jerárquico), experiencia mínima para ascender a él en campaña y si puede asumir el mando
    /// accidental de una escuadra.
    /// </summary>
    public sealed class RankDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        /// <summary>Abreviatura delante del nombre ("SGTO.", "CBO. 1.º").</summary>
        public string Short { get; internal set; }

        /// <summary>Grado jerárquico: mayor manda sobre menor.</summary>
        public int Grade { get; internal set; }

        /// <summary>Experiencia de combate mínima para el ascenso en campaña a este empleo.</summary>
        public double Experience { get; internal set; }

        /// <summary>Puede asumir el mando accidental de la escuadra si cae su jefe.</summary>
        public bool Command { get; internal set; }

        public int Order { get; internal set; }

        /// <summary>Posición en la escala (0 el empleo más bajo).</summary>
        public int Index { get; internal set; }

        public override string ToString() => Name;
    }

    /// <summary>Clase de relación de nombres.</summary>
    public enum NamePoolKind : byte
    {
        Given = 0,
        Surname = 1,
    }

    /// <summary>Relación de nombres de pila o de apellidos para la filiación de la tropa (names.json, 0.0.43).</summary>
    public sealed class NamePoolDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public NamePoolKind Kind { get; internal set; }

        public IReadOnlyList<string> Names { get; internal set; }

        public int Order { get; internal set; }
    }
}
