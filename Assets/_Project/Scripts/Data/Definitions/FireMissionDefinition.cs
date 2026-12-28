using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de misión de fuego indirecto (0.0.49).</summary>
    public enum FireMissionKind : byte
    {
        /// <summary>Fuego sostenido sobre las aproximaciones: menos contactos y grupos más cortos.</summary>
        Harass = 0,

        /// <summary>Concentraciones sobre cada grupo de la horda antes de que alcance los accesos.</summary>
        Barrage = 1,

        /// <summary>Cortina de fuego delante de las posiciones en cada contacto a corta distancia.</summary>
        FinalProtective = 2,
    }

    /// <summary>
    /// Misión de fuego de las secciones de morteros de los sectores (firesupport.json, 0.0.49). Cada
    /// misión la tira la sección de un sector sobre el propio o sobre un vecino, con granadas de su
    /// dotación (que se reponen del depósito del puesto). La cobertura es la parte de las piezas
    /// necesarias (<see cref="Tubes"/>) que hacen fuego; con cobertura completa logra todo su efecto.
    /// </summary>
    public sealed class FireMissionDefinition : IDefinition
    {
        public string Id { get; internal set; }

        /// <summary>"FUEGO DE HOSTIGAMIENTO".</summary>
        public string Name { get; internal set; }

        /// <summary>"HOSTIGAMIENTO".</summary>
        public string Short { get; internal set; }

        public FireMissionKind Kind { get; internal set; }

        /// <summary>Duración de la misión en minutos (la barrera dura, como mucho, esto o la horda).</summary>
        public int Minutes { get; internal set; }

        /// <summary>Granadas por pieza y hora del fuego sostenido (hostigamiento).</summary>
        public double Rate { get; internal set; }

        /// <summary>Granadas por pieza sobre cada grupo batido (barrera y protección final).</summary>
        public int Salvo { get; internal set; }

        /// <summary>Piezas para la cobertura completa.</summary>
        public int Tubes { get; internal set; }

        /// <summary>Parte de los contactos que evita el hostigamiento con cobertura completa.</summary>
        public double Suppression { get; internal set; }

        /// <summary>Parte de cada grupo que el hostigamiento bate antes de llegar, con cobertura completa.</summary>
        public double Attrition { get; internal set; }

        /// <summary>Infectados batidos por granada contra caminantes (barrera y protección final).</summary>
        public double Kill { get; internal set; }

        /// <summary>Desgaste de las posiciones que evita la protección final con cobertura completa.</summary>
        public double WearCut { get; internal set; }

        /// <summary>Granadas por pieza que el plan de fuegos automático no gasta.</summary>
        public int Reserve { get; internal set; }

        public int Order { get; internal set; }

        public int Index { get; internal set; }

        public string Description { get; internal set; }

        public override string ToString() => Name;
    }
}
