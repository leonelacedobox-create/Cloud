using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Nivel del tiempo restante de combate de un sector (0.0.48), de mejor a peor.</summary>
    public enum EnduranceLevel : byte
    {
        /// <summary>Munición para dos días de fuego o más.</summary>
        Sustained = 0,

        /// <summary>Munición para un día de fuego: hay que mover la siguiente reposición.</summary>
        Tight = 1,

        /// <summary>Menos de un turno largo de fuego.</summary>
        Low = 2,

        /// <summary>Horas de fuego contadas.</summary>
        Critical = 3,

        /// <summary>La munición se acaba en minutos.</summary>
        Exhausted = 4,
    }

    /// <summary>
    /// Nivel del tiempo restante de combate (endurance.json, 0.0.48): horas de fuego que le quedan a un
    /// sector con la munición a mano y en el depósito de su puesto, más lo que va en camino, al consumo
    /// actual. Rige el peor nivel cuyo suelo (<see cref="FloorHours"/>) supera el tiempo restante; para
    /// volver a un nivel mejor el tiempo tiene que pasar su suelo más el margen (<see cref="MarginHours"/>).
    /// Al empeorar, el parte sale con la precedencia del nivel.
    /// </summary>
    public sealed class EnduranceLevelDefinition : IDefinition
    {
        public string Id { get; internal set; }

        /// <summary>"SOSTENIDO", "AJUSTADO", "BAJO", "CRÍTICO", "AGOTÁNDOSE".</summary>
        public string Name { get; internal set; }

        public EnduranceLevel Level { get; internal set; }

        /// <summary>Horas de fuego mínimas del nivel (0 en el peor).</summary>
        public double FloorHours { get; internal set; }

        /// <summary>Histéresis: para volver a este nivel desde uno peor, el tiempo pasa de suelo + margen.</summary>
        public double MarginHours { get; internal set; }

        /// <summary>Precedencia del parte al entrar en el nivel (0 rutina, 1 prioridad, 2 inmediata, 3 flash).</summary>
        public int Precedence { get; internal set; }

        public int Order { get; internal set; }

        public int Index { get; internal set; }

        public string Description { get; internal set; }

        public override string ToString() => Name;
    }
}
