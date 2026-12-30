using System.Collections.Generic;
using Retaguardia.Core.Logging;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de entrada de audio.json (0.0.72).</summary>
    public enum AudioKind
    {
        /// <summary>Canal de mezcla con su ajuste de volumen, sus voces y la atenuación que impone a los de menor rango.</summary>
        Bus = 0,

        /// <summary>Señal sintetizada: segmentos de onda con envolvente, banda y ganancia de pico.</summary>
        Cue = 1,

        /// <summary>Disparador: tráfico de radio (canal y precedencia) que hace sonar una señal.</summary>
        Trigger = 2,

        /// <summary>Lecho de ambiente en bucle cuya intensidad sigue al tráfico de radio de un canal.</summary>
        Ambient = 3,
    }

    /// <summary>Forma de onda de un segmento.</summary>
    public enum AudioWave
    {
        Sine = 0,
        Square = 1,
        Triangle = 2,
        Saw = 3,

        /// <summary>Ruido blanco determinista (semilla por señal).</summary>
        Noise = 4,
    }

    /// <summary>Banda de paso de una señal.</summary>
    public enum AudioBand
    {
        /// <summary>Sin filtro.</summary>
        Full = 0,

        /// <summary>Banda de radio de campaña, 300–3400 Hz.</summary>
        Radio = 1,

        /// <summary>Graves, por debajo de 220 Hz (fuego lejano, maquinaria).</summary>
        Low = 2,
    }

    /// <summary>Origen de la intensidad de un lecho de ambiente.</summary>
    public enum AudioSourceKind
    {
        /// <summary>Intensidad fija.</summary>
        Constant = 0,

        /// <summary>Partes del canal dado en la ventana de campaña.</summary>
        Channel = 1,
    }

    /// <summary>Segmento de una señal: un tramo de onda con frecuencia (con barrido), envolvente y repeticiones.</summary>
    public sealed class AudioSegment
    {
        public AudioWave Wave { get; set; }

        /// <summary>Frecuencia inicial en Hz (sin efecto en el ruido).</summary>
        public double Frequency { get; set; }

        /// <summary>Frecuencia final en Hz: barrido exponencial a lo largo del tramo.</summary>
        public double FrequencyEnd { get; set; }

        /// <summary>Parte del tercer armónico sumada a la onda (0–1).</summary>
        public double Overtone { get; set; }

        public double Seconds { get; set; }

        public double Gain { get; set; }

        public double Attack { get; set; }

        public double Release { get; set; }

        public int Repeat { get; set; } = 1;

        /// <summary>Silencio tras cada repetición.</summary>
        public double Gap { get; set; }

        /// <summary>Inicio en segundos desde el principio de la señal; negativo, a continuación del tramo anterior.</summary>
        public double At { get; set; } = -1;

        /// <summary>Duración del tramo con sus repeticiones y silencios.</summary>
        public double Span => Repeat * (Seconds + Gap);
    }

    /// <summary>
    /// Entrada de audio.json (0.0.72): canal, señal, disparador o lecho de ambiente de la red de audio táctica. La red
    /// es solo presentación: lee el registro de radio y el tablero de alertas, nunca el estado de simulación.
    /// </summary>
    public sealed class AudioDefinition : IDefinition
    {
        public string Id { get; set; } = string.Empty;

        public AudioKind Kind { get; set; }

        public string Name { get; set; } = string.Empty;

        public int Order { get; set; }

        public string Description { get; set; } = string.Empty;

        // ------------------------------------------------------------ Canal

        /// <summary>Ajuste de mando que da el volumen del canal (set.audio.*).</summary>
        public string Setting { get; set; } = string.Empty;

        /// <summary>Señales simultáneas como máximo en el canal.</summary>
        public int Voices { get; set; } = 1;

        /// <summary>Nivel al que bajan los canales de menor rango mientras este suena (1 = sin atenuar).</summary>
        public double Duck { get; set; } = 1;

        /// <summary>Segundos en que los canales atenuados recuperan su nivel.</summary>
        public double DuckRelease { get; set; } = 0.6;

        // ------------------------------------------------------------ Señal y lecho

        /// <summary>Canal de la señal o del lecho.</summary>
        public string Bus { get; set; } = string.Empty;

        /// <summary>Ganancia de pico de la señal ya sintetizada (0–1).</summary>
        public double Gain { get; set; }

        public AudioBand Band { get; set; }

        /// <summary>La señal se sintetiza para sonar en bucle (lechos de ambiente).</summary>
        public bool Loop { get; set; }

        /// <summary>Duración del bucle; 0 en las señales sueltas, que duran lo que sus tramos.</summary>
        public double LoopSeconds { get; set; }

        /// <summary>Tono de alerta que esta señal da (0.0.53), o sin tono.</summary>
        public bool HasAlertTone { get; set; }

        public AlertTone AlertTone { get; set; }

        public IReadOnlyList<AudioSegment> Segments { get; set; } = new AudioSegment[0];

        // ------------------------------------------------------------ Disparador y lecho

        /// <summary>Señal que suena (disparador) o que hace de lecho (ambiente).</summary>
        public string Cue { get; set; } = string.Empty;

        /// <summary>Canales del registro que la disparan; vacío, todos.</summary>
        public LogChannelMask Channels { get; set; } = LogChannelMask.All;

        public Precedence MinPrecedence { get; set; }

        public Precedence MaxPrecedence { get; set; } = Precedence.Flash;

        /// <summary>Fragmento que ha de figurar en el parte; vacío, cualquiera.</summary>
        public string Keyword { get; set; } = string.Empty;

        /// <summary>Segundos reales mínimos entre dos disparos.</summary>
        public double Cooldown { get; set; }

        /// <summary>Ante varios disparadores en un mismo parte o cuadro, gana el de más prioridad.</summary>
        public int Priority { get; set; }

        // ------------------------------------------------------------ Ambiente

        public AudioSourceKind Source { get; set; }

        public LogChannel Channel { get; set; }

        /// <summary>Intensidad sin tráfico (0–1).</summary>
        public double Base { get; set; }

        /// <summary>Intensidad que añade el tráfico pleno (0–1).</summary>
        public double Span { get; set; }

        /// <summary>Ventana de campaña en minutos en que se cuentan los partes.</summary>
        public int WindowMinutes { get; set; } = 60;

        /// <summary>Partes en la ventana con los que el tráfico es pleno.</summary>
        public int FullAt { get; set; } = 1;

        // ------------------------------------------------------------ Índices resueltos por el cargador

        /// <summary>Posición en el catálogo de audio.</summary>
        public int Index { get; internal set; }

        /// <summary>Canal (índice en <see cref="AudioCatalog.Buses"/>) de la señal o del lecho.</summary>
        public int BusIndex { get; internal set; } = -1;

        /// <summary>Señal (índice en <see cref="AudioCatalog.Cues"/>) del disparador o del lecho.</summary>
        public int CueIndex { get; internal set; } = -1;

        /// <summary>Posición dentro de su clase.</summary>
        public int KindIndex { get; internal set; } = -1;

        /// <summary>Duración de la señal en segundos (el bucle en los lechos).</summary>
        public double Duration
        {
            get
            {
                if (Loop) return LoopSeconds;
                double end = 0, cursor = 0;
                for (int i = 0; i < Segments.Count; i++)
                {
                    AudioSegment s = Segments[i];
                    double start = s.At >= 0 ? s.At : cursor;
                    cursor = start + s.Span;
                    if (cursor > end) end = cursor;
                }

                return end;
            }
        }
    }

    /// <summary>La red de audio por clases, con referencias resueltas (0.0.72).</summary>
    public sealed class AudioCatalog
    {
        private readonly AudioDefinition[] _alertTones = new AudioDefinition[3];

        public AudioCatalog(IReadOnlyList<AudioDefinition> all)
        {
            All = all ?? new AudioDefinition[0];
            var buses = new List<AudioDefinition>();
            var cues = new List<AudioDefinition>();
            var triggers = new List<AudioDefinition>();
            var ambients = new List<AudioDefinition>();
            for (int i = 0; i < All.Count; i++)
            {
                AudioDefinition d = All[i];
                d.Index = i;
                switch (d.Kind)
                {
                    case AudioKind.Bus: d.KindIndex = buses.Count; buses.Add(d); break;
                    case AudioKind.Cue: d.KindIndex = cues.Count; cues.Add(d); break;
                    case AudioKind.Trigger: d.KindIndex = triggers.Count; triggers.Add(d); break;
                    default: d.KindIndex = ambients.Count; ambients.Add(d); break;
                }
            }

            Buses = buses;
            Cues = cues;
            Triggers = triggers;
            Ambients = ambients;
            for (int i = 0; i < All.Count; i++)
            {
                AudioDefinition d = All[i];
                d.BusIndex = d.Kind == AudioKind.Cue || d.Kind == AudioKind.Ambient ? IndexIn(buses, d.Kind == AudioKind.Ambient ? CueBus(cues, d.Cue) : d.Bus) : -1;
                d.CueIndex = d.Kind == AudioKind.Trigger || d.Kind == AudioKind.Ambient ? IndexIn(cues, d.Cue) : -1;
                if (d.Kind == AudioKind.Cue && d.HasAlertTone && (int)d.AlertTone < _alertTones.Length && _alertTones[(int)d.AlertTone] == null)
                    _alertTones[(int)d.AlertTone] = d;
            }
        }

        public IReadOnlyList<AudioDefinition> All { get; }

        /// <summary>Canales por orden: el primero es el de más rango (atenúa a los demás).</summary>
        public IReadOnlyList<AudioDefinition> Buses { get; }

        public IReadOnlyList<AudioDefinition> Cues { get; }

        /// <summary>Disparadores por prioridad descendente.</summary>
        public IReadOnlyList<AudioDefinition> Triggers { get; }

        public IReadOnlyList<AudioDefinition> Ambients { get; }

        public bool IsEmpty => Buses.Count == 0;

        /// <summary>Señal de un tono de alerta, o null.</summary>
        public AudioDefinition AlertCue(AlertTone tone) => (int)tone < _alertTones.Length ? _alertTones[(int)tone] : null;

        public int CueIndexOf(string id) => IndexIn(Cues, id);

        public int BusIndexOf(string id) => IndexIn(Buses, id);

        private static string CueBus(IReadOnlyList<AudioDefinition> cues, string cue)
        {
            int i = IndexIn(cues, cue);
            return i >= 0 ? cues[i].Bus : string.Empty;
        }

        private static int IndexIn(IReadOnlyList<AudioDefinition> list, string id)
        {
            if (string.IsNullOrEmpty(id)) return -1;
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Id, id, System.StringComparison.Ordinal)) return i;
            }

            return -1;
        }
    }
}
