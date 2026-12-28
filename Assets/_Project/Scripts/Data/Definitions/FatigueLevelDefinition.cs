using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Nivel de fatiga de una escuadra del frente (0.0.50), de mejor a peor.</summary>
    public enum FatigueLevel : byte
    {
        /// <summary>Tras un descanso completo: lista para relevar.</summary>
        Rested = 0,

        /// <summary>El desgaste normal del servicio en posición con turnos de descanso.</summary>
        Fit = 1,

        /// <summary>Falta de sueño y tensión acumulada: el fuego pierde precisión.</summary>
        Tired = 2,

        /// <summary>Necesita relevo: falla mucho y gasta más munición para el mismo efecto.</summary>
        Exhausted = 3,

        /// <summary>Al límite: hombres que caen por agotamiento.</summary>
        Spent = 4,
    }

    /// <summary>
    /// Nivel de fatiga (fatigue.json, 0.0.50): puntos de fatiga de 0 a 100 de una escuadra y sus efectos
    /// en el combate. Rige el peor nivel cuyo suelo (<see cref="Floor"/>) alcanza la fatiga; para volver
    /// al nivel mejor la fatiga tiene que bajar del suelo menos el margen (<see cref="Margin"/>). Cada
    /// nivel fija el fuego que conserva la escuadra, el consumo de munición por el mismo efecto, el riesgo
    /// de bajas en contacto y la probabilidad por hora de que un hombre caiga por agotamiento.
    /// </summary>
    public sealed class FatigueLevelDefinition : IDefinition
    {
        public string Id { get; internal set; }

        /// <summary>"DESCANSADA", "OPERATIVA", "CANSADA", "AGOTADA", "EXTENUADA".</summary>
        public string Name { get; internal set; }

        public FatigueLevel Level { get; internal set; }

        /// <summary>Puntos de fatiga desde los que rige el nivel (0 en el mejor).</summary>
        public double Floor { get; internal set; }

        /// <summary>Histéresis: para dejar este nivel por el mejor, la fatiga baja de suelo − margen.</summary>
        public double Margin { get; internal set; }

        /// <summary>Fuego que conserva la escuadra (1 sin efecto).</summary>
        public double Fire { get; internal set; } = 1;

        /// <summary>Munición gastada por el mismo fuego (1 sin efecto).</summary>
        public double Ammo { get; internal set; } = 1;

        /// <summary>Multiplicador de las bajas en contacto de los accesos que guarnece.</summary>
        public double Risk { get; internal set; } = 1;

        /// <summary>Probabilidad por hora de que cada hombre en posición caiga por agotamiento.</summary>
        public double Collapse { get; internal set; }

        /// <summary>Precedencia del parte al entrar en el nivel (0 rutina, 1 prioridad, 2 inmediata, 3 flash).</summary>
        public int Precedence { get; internal set; }

        public int Order { get; internal set; }

        public int Index { get; internal set; }

        public string Description { get; internal set; }

        public override string ToString() => Name;
    }
}
