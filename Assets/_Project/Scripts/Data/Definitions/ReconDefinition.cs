using Retaguardia.Data.Catalog;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de entrada de recon.json (0.0.67).</summary>
    public enum ReconKind
    {
        /// <summary>Sección de Reconocimiento: equipos, vigencia de la información y efectos.</summary>
        Section = 0,

        /// <summary>Clase de misión de reconocimiento.</summary>
        Mission = 1,
    }

    /// <summary>Horas del día en que puede salir una misión.</summary>
    public enum ReconWindow
    {
        /// <summary>A cualquier hora.</summary>
        Any = 0,

        /// <summary>Solo con luz: sale entre las 0600 y las 1700.</summary>
        Day = 1,

        /// <summary>Solo de noche: sale entre las 1800 y las 0359.</summary>
        Night = 2,
    }

    /// <summary>Alcance de la observación de una misión.</summary>
    public enum ReconCoverage
    {
        /// <summary>El sector de la misión.</summary>
        Sector = 0,

        /// <summary>El sector y, con una parte de la calidad, sus dos vecinos.</summary>
        Wide = 1,

        /// <summary>Todos los sectores no caídos; la misión no lleva sector.</summary>
        All = 2,
    }

    /// <summary>
    /// Entrada de recon.json (0.0.67): la Sección de Reconocimiento del perímetro o una clase de misión.
    /// La sección fija los equipos y sus hombres, el mínimo para salir, las horas de enfermería y de
    /// reemplazo, la vigencia de la información, sus efectos sobre el preaviso de horda y la vigilancia del
    /// sector, la hora del parte diario de inteligencia y el umbral del plan de reconocimiento. Cada misión
    /// fija su autorización, duración, coste, calidad de la información, alcance, riesgo de contacto, bajas
    /// por contacto, si lleva equipo, sus horas de salida, si detecta una horda en formación, si observa sin
    /// interrupción y su enfriamiento.
    /// </summary>
    public sealed class ReconDefinition : IDefinition
    {
        public string Id { get; internal set; } = string.Empty;

        public ReconKind Kind { get; internal set; }

        public string Name { get; internal set; } = string.Empty;

        /// <summary>Abreviatura de la misión en los partes ("PAP"); en la sección, su indicativo.</summary>
        public string Abbr { get; internal set; } = string.Empty;

        /// <summary>Autorización del Alto Mando que la habilita (vacía: siempre).</summary>
        public string Unlock { get; internal set; } = string.Empty;

        // ---------------------------------------------------------------- Sección

        /// <summary>Equipos de reconocimiento de plantilla (las mejoras añaden más).</summary>
        public int Teams { get; internal set; }

        /// <summary>Hombres por equipo.</summary>
        public int Men { get; internal set; }

        /// <summary>Hombres aptos que necesita un equipo para salir.</summary>
        public int MinMen { get; internal set; }

        /// <summary>Horas hasta que un herido se reincorpora a su equipo.</summary>
        public int WoundHours { get; internal set; }

        /// <summary>Horas hasta que la reserva cubre la vacante de un muerto.</summary>
        public int ReplaceHours { get; internal set; }

        /// <summary>Horas de vigencia de la información: su valor cae en línea recta hasta cero.</summary>
        public int Validity { get; internal set; }

        /// <summary>Horas de preaviso de horda sobre el sector con la información al máximo.</summary>
        public double HordeHours { get; internal set; }

        /// <summary>Vigilancia de los accesos del sector con la información al máximo (+0,15 = +15 %).</summary>
        public double Watch { get; internal set; }

        /// <summary>Hora del parte diario de inteligencia.</summary>
        public int ReportHour { get; internal set; }

        /// <summary>El plan de reconocimiento sale cuando el valor de la información baja de este umbral.</summary>
        public double AutoBelow { get; internal set; }

        // ---------------------------------------------------------------- Misión

        /// <summary>Duración de la misión (h).</summary>
        public int Hours { get; internal set; }

        public ItemBundle Cost { get; internal set; } = ItemBundle.Empty;

        /// <summary>Calidad de la información al cumplirse (0–1).</summary>
        public double Quality { get; internal set; }

        public ReconCoverage Coverage { get; internal set; }

        /// <summary>Parte de la calidad que llega a los vecinos con alcance amplio.</summary>
        public double Spill { get; internal set; }

        /// <summary>Probabilidad de contacto por hora con la amenaza básica del sector.</summary>
        public double Risk { get; internal set; }

        /// <summary>Bajas por contacto: entre el mínimo y el máximo, sin pasar de los hombres de la patrulla.</summary>
        public int WoundsMin { get; internal set; }

        public int WoundsMax { get; internal set; }

        /// <summary>Parte de las bajas que muere (la escala <c>combat.lethality</c>).</summary>
        public double Lethality { get; internal set; }

        /// <summary>La misión la cumple un equipo de la sección.</summary>
        public bool Team { get; internal set; }

        public ReconWindow Window { get; internal set; }

        /// <summary>Descubre una horda en formación sobre su sector mientras dura.</summary>
        public bool Detect { get; internal set; }

        /// <summary>Observa sin interrupción: renueva la información de su sector cada hora.</summary>
        public bool Continuous { get; internal set; }

        /// <summary>Horas entre dos misiones de esta clase (0: sin enfriamiento).</summary>
        public int Cooldown { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; } = string.Empty;

        /// <summary>La hora del día (0–23) permite la salida.</summary>
        public bool Allows(int hour)
        {
            switch (Window)
            {
                case ReconWindow.Day: return hour >= 6 && hour < 17;
                case ReconWindow.Night: return hour >= 18 || hour < 4;
                default: return true;
            }
        }

        /// <summary>"DE 0600 A 1700", "DE 1800 A 0400" o vacío.</summary>
        public string WindowText => Window == ReconWindow.Day ? "SALIDA DE 0600 A 1700" : Window == ReconWindow.Night ? "SALIDA DE 1800 A 0400" : string.Empty;
    }
}
