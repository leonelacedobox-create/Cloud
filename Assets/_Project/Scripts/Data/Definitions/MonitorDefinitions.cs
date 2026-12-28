using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Escalón de amenaza de un sector en el monitor del frente (0.0.52), de menos a más.</summary>
    public enum ThreatBand : byte
    {
        /// <summary>Contactos aislados.</summary>
        Low = 0,

        /// <summary>Actividad ordinaria del frente.</summary>
        Moderate = 1,

        /// <summary>Actividad sostenida o pico de actividad sobre el sector.</summary>
        High = 2,

        /// <summary>Presión continua.</summary>
        Severe = 3,

        /// <summary>Horda anunciada o en curso sobre el sector.</summary>
        Horde = 4,
    }

    /// <summary>
    /// Escalón de amenaza (threatbands.json, 0.0.52): desde cuántos contactos por hora previstos en el
    /// sector, con la fase del día vigente, rige el escalón. El de horda no depende de los contactos: lo
    /// fija la Sección de Inteligencia al anunciar una horda sobre el sector.
    /// </summary>
    public sealed class ThreatBandDefinition : IDefinition
    {
        public string Id { get; internal set; }

        /// <summary>Nombre en el monitor ("ALTA").</summary>
        public string Name { get; internal set; }

        public ThreatBand Band { get; internal set; }

        /// <summary>Contactos por hora a partir de los que rige el escalón (sin uso en el de horda).</summary>
        public double PerHour { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        public override string ToString() => Id;
    }
}
