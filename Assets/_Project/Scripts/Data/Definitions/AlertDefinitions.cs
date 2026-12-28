using Retaguardia.Core.Logging;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Magnitud de un sector que vigila una regla de alerta (0.0.53).</summary>
    public enum AlertKind : byte
    {
        /// <summary>Nivel del tiempo restante de combate (0 SOSTENIDO … 4 AGOTÁNDOSE).</summary>
        Endurance = 0,

        /// <summary>Estado del sector (0 VERDE, 1 ÁMBAR, 2 ROJO, 3 CAÍDO).</summary>
        Integrity = 1,

        /// <summary>Escalón de amenaza del monitor (0 BAJA … 4 HORDA).</summary>
        Threat = 2,

        /// <summary>Escuadras en posición sin munición para una ráfaga.</summary>
        DrySquads = 3,

        /// <summary>Escuadras agotadas o peor.</summary>
        ExhaustedSquads = 4,
    }

    /// <summary>Señal sonora de una alerta (0.0.53): pulsos secos de tono fijo.</summary>
    public enum AlertTone : byte
    {
        /// <summary>Un pulso.</summary>
        Single = 0,

        /// <summary>Dos pulsos.</summary>
        Double = 1,

        /// <summary>Tres pulsos agudos.</summary>
        Triple = 2,
    }

    /// <summary>
    /// Regla de alerta crítica (alerts.json, 0.0.53): la magnitud que vigila en cada sector y el umbral
    /// desde el que salta, la precedencia del parte, los minutos sin acuse de recibo tras los que se eleva
    /// un grado, la repetición del parte mientras no se acusa, la permanencia mínima antes de remitir o
    /// cerrarse y la señal sonora.
    /// </summary>
    public sealed class AlertRuleDefinition : IDefinition
    {
        public string Id { get; internal set; }

        /// <summary>Título de la alerta ("TRC CRÍTICO").</summary>
        public string Name { get; internal set; }

        public AlertKind Kind { get; internal set; }

        /// <summary>Valor de la magnitud desde el que rige la regla.</summary>
        public int Threshold { get; internal set; }

        public Precedence Precedence { get; internal set; }

        /// <summary>Minutos sin acuse de recibo tras los que la alerta sube un grado de precedencia (0: nunca).</summary>
        public int EscalateMinutes { get; internal set; }

        /// <summary>Minutos entre repeticiones del parte mientras no se acusa (0: sin repetición).</summary>
        public int RepeatMinutes { get; internal set; }

        /// <summary>Minutos que la condición tiene que quedar por debajo del umbral antes de remitir o cerrarse.</summary>
        public int HoldMinutes { get; internal set; }

        public AlertTone Tone { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        public override string ToString() => Id;
    }
}
