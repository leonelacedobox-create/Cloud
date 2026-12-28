using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Grado de sostenimiento de un sector (0.0.51), de menos a más horas sostenido.</summary>
    public enum HoldGrade : byte
    {
        /// <summary>Recién enlazado o recuperado: la explotación del sector apenas empieza.</summary>
        Initial = 0,

        /// <summary>Sostenido unas horas: servicios y accesos del sector en marcha.</summary>
        Established = 1,

        /// <summary>Sostenido de forma continuada: el sector rinde todo lo que puede dar.</summary>
        Consolidated = 2,
    }

    /// <summary>
    /// Grado de sostenimiento (holdgrades.json, 0.0.51): desde cuántas horas sostenido sin caer rige el
    /// grado y qué parte de la bonificación estratégica del sector da. Las horas cuentan mientras el
    /// sector no está en ROJO; con la caída vuelven a cero.
    /// </summary>
    public sealed class HoldGradeDefinition : IDefinition
    {
        public string Id { get; internal set; }

        /// <summary>Nombre en los partes y paneles ("CONSOLIDADO").</summary>
        public string Name { get; internal set; }

        public HoldGrade Grade { get; internal set; }

        /// <summary>Horas sostenido a partir de las que rige el grado.</summary>
        public double Hours { get; internal set; }

        /// <summary>Parte de la bonificación del sector que da el grado (0–1).</summary>
        public double Factor { get; internal set; }

        /// <summary>Precedencia del parte al alcanzar el grado (0 rutina … 3 flash).</summary>
        public int Precedence { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        public override string ToString() => Id;
    }

    /// <summary>Intensidad con que se explota un sector sostenido (0.0.51).</summary>
    public enum ExploitationLevel : byte
    {
        /// <summary>Lo imprescindible: menos actividad, menos ruido, menos rendimiento.</summary>
        Restricted = 0,

        /// <summary>Explotación ordinaria del sector.</summary>
        Normal = 1,

        /// <summary>Turnos dobles y tráfico continuo: más rendimiento, más infectados atraídos.</summary>
        Intensive = 2,
    }

    /// <summary>
    /// Nivel de explotación (exploitation.json, 0.0.51): cuánto multiplica la bonificación del sector y
    /// cuánto atrae a los infectados (multiplica la presión del sector: contactos y peso en el sorteo de
    /// picos y hordas). Un nivel que exige un estado mínimo (<see cref="WorstStatus"/>) se suspende, y rige
    /// el ordinario, mientras el sector esté peor.
    /// </summary>
    public sealed class ExploitationDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        public ExploitationLevel Level { get; internal set; }

        /// <summary>Multiplicador de la bonificación del sector.</summary>
        public double Bonus { get; internal set; }

        /// <summary>Multiplicador de la presión enemiga sobre el sector.</summary>
        public double Attraction { get; internal set; }

        /// <summary>Peor estado del sector en el que el nivel sigue en vigor.</summary>
        public SectorStatus WorstStatus { get; internal set; } = SectorStatus.Red;

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        public override string ToString() => Id;
    }
}
