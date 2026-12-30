using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de entrada de staff.json (0.0.70).</summary>
    public enum StaffKind
    {
        /// <summary>Jefatura de Estado Mayor: cadencia de revisión, parte, propuestas y asesoría de repliegue.</summary>
        Office = 0,

        /// <summary>Competencia que el mando puede delegar en la Jefatura.</summary>
        Delegation = 1,
    }

    /// <summary>Competencia delegable de la Jefatura de Estado Mayor.</summary>
    public enum StaffArea
    {
        /// <summary>ESTUDIOS: mantener la cola de la Sección Técnica de Investigación con el expediente más corto al alcance.</summary>
        Research = 0,

        /// <summary>DOCTRINA: atender la recomendación del cuadro de mando doctrinal.</summary>
        Doctrine = 1,

        /// <summary>CONTRATOS: aceptar en el pliego lo que el ritmo de 24 h permite cumplir y entregar cada hora.</summary>
        Contracts = 2,

        /// <summary>REPLIEGUE: solicitar el repliegue estratégico cuando la asesoría lo aconseja; la confirmación es del mando.</summary>
        Regroup = 3,
    }

    /// <summary>
    /// Entrada de staff.json (0.0.70): la Jefatura de Estado Mayor de Base Central y sus competencias delegables.
    /// </summary>
    public sealed class StaffDefinition : IDefinition
    {
        public string Id { get; set; } = string.Empty;

        public StaffKind Kind { get; set; }

        public string Name { get; set; } = string.Empty;

        public string Abbr { get; set; } = string.Empty;

        /// <summary>Competencia (Delegation).</summary>
        public StaffArea Area { get; set; }

        /// <summary>Delegada al empezar la primera campaña (Delegation).</summary>
        public bool Default { get; set; }

        /// <summary>Minuto de la jornada del parte de Estado Mayor (Office).</summary>
        public int ReportMinute { get; set; }

        /// <summary>Minuto de cada hora en que la Jefatura revisa (Office).</summary>
        public int ReviewMinute { get; set; }

        /// <summary>Horas sin repetir una propuesta denegada (Office).</summary>
        public int DeclineHours { get; set; }

        /// <summary>Margen sobre la cifra pedida que exige el ritmo de 24 h para aceptar un contrato de cifra (Office).</summary>
        public double ContractMargin { get; set; } = 1;

        /// <summary>Se aconseja el repliegue si lo ganado en 24 h baja de esta parte de la media diaria (Office).</summary>
        public double RegroupRatio { get; set; }

        /// <summary>Días de serie del parte (Office).</summary>
        public int SeriesDays { get; set; }

        public int Order { get; set; }

        public string Description { get; set; } = string.Empty;
    }
}
