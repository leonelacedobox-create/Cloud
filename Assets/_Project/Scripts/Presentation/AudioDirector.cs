using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Core.Logging;
using Retaguardia.Data.Definitions;
using Retaguardia.SaveSystem.Settings;

namespace Retaguardia.Presentation
{
    /// <summary>Señal que el reproductor ha de sonar en este cuadro.</summary>
    public readonly struct AudioPlay
    {
        public AudioPlay(int cue, int bus, int trigger)
        {
            Cue = cue;
            Bus = bus;
            Trigger = trigger;
        }

        /// <summary>Índice en <see cref="AudioCatalog.Cues"/>.</summary>
        public int Cue { get; }

        /// <summary>Índice en <see cref="AudioCatalog.Buses"/>.</summary>
        public int Bus { get; }

        /// <summary>Disparador que la dio (índice en <see cref="AudioCatalog.Triggers"/>); −1 si vino del tablero o del puesto.</summary>
        public int Trigger { get; }
    }

    /// <summary>
    /// Director de la red de audio táctica (0.0.72), en C# puro. Cada cuadro lee los partes nuevos del registro de radio
    /// y la señal del tablero de alertas, decide qué suena (prioridad entre disparadores, espera de cada disparador,
    /// voces por canal), atenúa los canales de menor rango mientras suena uno de más rango, sigue la intensidad de los
    /// lechos de ambiente con el tráfico de la última hora de campaña y da a cada canal su ganancia con el ajuste de
    /// mando de su volumen. No toca la simulación ni asigna memoria en régimen: el reproductor solo copia sus valores.
    /// Al enlazar con un registro (campaña abierta o nueva tras el repliegue) los partes anteriores no suenan.
    /// </summary>
    public sealed class AudioDirector
    {
        /// <summary>Segundos reales en que un lecho alcanza su nueva intensidad.</summary>
        public const double AmbientSmoothing = 2.5;

        /// <summary>Segundos reales en que un canal baja a su atenuación.</summary>
        public const double DuckAttack = 0.05;

        private readonly AudioCatalog _catalog;
        private readonly double[] _duck;
        private readonly double[] _duckRelease;
        private readonly double[] _sounding;
        private readonly double[] _busGain;
        private readonly int[] _voiceStart;
        private readonly double[] _voiceEnd;
        private readonly int[] _busSetting;
        private readonly double[] _cueDuration;
        private readonly double[] _triggerLast;
        private readonly bool[] _triggerPending;
        private readonly double[] _ambientLevel;
        private readonly double[] _ambientTarget;
        private readonly long[] _playedOn;
        private readonly long[] _firedBy;
        private readonly List<AudioPlay> _plays = new List<AudioPlay>(16);
        private MilitaryLog _log;
        private CommandSettings _settingsBound;
        private int _settingsRevision = -1;
        private long _lastSequence;
        private long _lastMinute = long.MinValue;
        private double _nextReminder;

        public AudioDirector(AudioCatalog catalog)
        {
            _catalog = catalog ?? new AudioCatalog(null);
            int buses = _catalog.Buses.Count;
            _duck = new double[buses];
            _duckRelease = new double[buses];
            _sounding = new double[buses];
            _busGain = new double[buses];
            _busSetting = new int[buses];
            _voiceStart = new int[buses + 1];
            _playedOn = new long[buses];
            for (int b = 0; b < buses; b++)
            {
                _duck[b] = 1;
                _duckRelease[b] = 0.5;
                _sounding[b] = double.NegativeInfinity;
                _busSetting[b] = -1;
                _voiceStart[b + 1] = _voiceStart[b] + Math.Max(1, _catalog.Buses[b].Voices);
            }

            _voiceEnd = new double[_voiceStart[buses]];
            for (int i = 0; i < _voiceEnd.Length; i++) _voiceEnd[i] = double.NegativeInfinity;
            _cueDuration = new double[_catalog.Cues.Count];
            for (int c = 0; c < _cueDuration.Length; c++) _cueDuration[c] = _catalog.Cues[c].Duration;
            _triggerLast = new double[_catalog.Triggers.Count];
            _triggerPending = new bool[_catalog.Triggers.Count];
            _firedBy = new long[_catalog.Triggers.Count];
            for (int t = 0; t < _triggerLast.Length; t++) _triggerLast[t] = double.NegativeInfinity;
            _ambientLevel = new double[_catalog.Ambients.Count];
            _ambientTarget = new double[_catalog.Ambients.Count];
            for (int b = 0; b < buses; b++) _busGain[b] = 1;
            _nextReminder = 0;
        }

        public AudioCatalog Catalog => _catalog;

        /// <summary>Reloj real del director (suma de los intervalos de <see cref="Update"/>).</summary>
        public double Now { get; private set; }

        /// <summary>Señales que han de sonar en este cuadro.</summary>
        public IReadOnlyList<AudioPlay> Plays => _plays;

        public long Played { get; private set; }

        public long AlertsPlayed { get; private set; }

        public long Reminders { get; private set; }

        /// <summary>Disparos descartados por la espera de su disparador.</summary>
        public long HeldByCooldown { get; private set; }

        /// <summary>Disparos descartados porque otro de más prioridad sonaba en el mismo canal y cuadro.</summary>
        public long HeldByPriority { get; private set; }

        /// <summary>Señales descartadas por no quedar voz libre en su canal.</summary>
        public long HeldByVoices { get; private set; }

        /// <summary>Partes leídos del registro desde el último enlace.</summary>
        public long EntriesHeard { get; private set; }

        /// <summary>Enlaces con un registro (campaña nueva o abierta).</summary>
        public int Binds { get; private set; }

        public AudioDefinition LastCue { get; private set; }

        public long PlayedOn(int bus) => bus >= 0 && bus < _playedOn.Length ? _playedOn[bus] : 0;

        public long FiredBy(int trigger) => trigger >= 0 && trigger < _firedBy.Length ? _firedBy[trigger] : 0;

        /// <summary>Ganancia del canal: volumen de su ajuste por su atenuación (0–1).</summary>
        public float BusGain(int bus) => bus >= 0 && bus < _busGain.Length ? (float)(_busGain[bus] * _duck[bus]) : 0f;

        /// <summary>Atenuación actual del canal (1 = sin atenuar).</summary>
        public float Duck(int bus) => bus >= 0 && bus < _duck.Length ? (float)_duck[bus] : 1f;

        /// <summary>Intensidad del lecho (0–1), antes del volumen del canal.</summary>
        public float AmbientLevel(int ambient) => ambient >= 0 && ambient < _ambientLevel.Length ? (float)_ambientLevel[ambient] : 0f;

        /// <summary>Volumen final del lecho: su intensidad por la ganancia de su canal.</summary>
        public float AmbientGain(int ambient)
        {
            if (ambient < 0 || ambient >= _ambientLevel.Length) return 0f;
            return (float)_ambientLevel[ambient] * BusGain(_catalog.Ambients[ambient].BusIndex);
        }

        /// <summary>
        /// Un cuadro: <paramref name="dt"/> segundos reales, el registro de la campaña en curso, su instante y, si los
        /// hay, el tablero de alertas y los ajustes de mando.
        /// </summary>
        public void Update(double dt, MilitaryLog log, long campaignSeconds, AlertBoardModel alerts, CommandSettings settings)
        {
            _plays.Clear();
            if (dt > 0) Now += dt;
            if (!ReferenceEquals(log, _log)) Bind(log);
            ApplySettings(settings);

            if (alerts != null)
            {
                if (alerts.TryTakeCue(out AlertCue cue))
                {
                    AudioDefinition d = _catalog.AlertCue(cue.Tone);
                    if (d != null && Play(d.KindIndex, -1)) AlertsPlayed++;
                    _nextReminder = Now + AlertBoardModel.FlashReminderSeconds;
                }
                else if (alerts.FlashPending && !alerts.Muted && Now >= _nextReminder)
                {
                    AudioDefinition d = _catalog.AlertCue(AlertTone.Triple);
                    if (d != null && Play(d.KindIndex, -1)) Reminders++;
                    _nextReminder = Now + AlertBoardModel.FlashReminderSeconds;
                }
            }

            if (_log != null) Listen();
            long minute = campaignSeconds / 60;
            if (minute != _lastMinute)
            {
                _lastMinute = minute;
                Measure(campaignSeconds);
            }

            Smooth(dt);
        }

        /// <summary>Señal pedida por el puesto (pulsación de un mando). Devuelve si suena.</summary>
        public bool Request(int cue)
        {
            if (cue < 0 || cue >= _catalog.Cues.Count || _catalog.Cues[cue].Loop) return false;
            return Play(cue, -1);
        }

        /// <summary>"RED DE AUDIO: 4 CANALES · 12 SEÑALES · 214 SONADAS (…) · ÚLTIMA: APERTURA DE CANAL". Asigna: no por cuadro.</summary>
        public string Summary()
        {
            var sb = new StringBuilder("RED DE AUDIO: ");
            sb.Append(_catalog.Buses.Count).Append(" CANALES · ").Append(_catalog.Cues.Count).Append(" SEÑALES · ")
                .Append(Played).Append(Played == 1 ? " SONADA" : " SONADAS");
            if (Played > 0)
            {
                sb.Append(" (");
                bool first = true;
                for (int b = 0; b < _playedOn.Length; b++)
                {
                    if (_playedOn[b] == 0) continue;
                    if (!first) sb.Append(", ");
                    first = false;
                    sb.Append(_catalog.Buses[b].Name).Append(' ').Append(_playedOn[b]);
                }

                sb.Append(')');
            }

            long held = HeldByCooldown + HeldByPriority + HeldByVoices;
            if (held > 0) sb.Append(" · ").Append(held).Append(" CONTENIDAS");
            if (LastCue != null) sb.Append(" · ÚLTIMA: ").Append(LastCue.Name);
            return sb.Append('.').ToString();
        }

        /// <summary>
        /// Da por oídos los partes emitidos hasta ahora sin hacerlos sonar (0.0.92: los del cómputo de la ausencia, que el
        /// mando recibe por escrito en el parte y no como una ráfaga de señales al volver).
        /// </summary>
        public void Skip(MilitaryLog log)
        {
            if (!ReferenceEquals(log, _log))
            {
                Bind(log);
                return;
            }

            if (log != null && log.Count > 0) _lastSequence = log.Latest.Sequence;
            _lastMinute = long.MinValue;
        }

        private void Bind(MilitaryLog log)
        {
            _log = log;
            _lastSequence = log != null && log.Count > 0 ? log.Latest.Sequence : 0;
            _lastMinute = long.MinValue;
            EntriesHeard = 0;
            Binds++;
        }

        private void ApplySettings(CommandSettings settings)
        {
            if (settings == null)
            {
                if (_settingsBound == null) return;
                _settingsBound = null;
                _settingsRevision = -1;
                for (int b = 0; b < _busGain.Length; b++) _busGain[b] = 1;
                return;
            }

            if (ReferenceEquals(settings, _settingsBound) && settings.Revision == _settingsRevision) return;
            if (!ReferenceEquals(settings, _settingsBound))
            {
                _settingsBound = settings;
                for (int b = 0; b < _busSetting.Length; b++) _busSetting[b] = settings.IndexOf(_catalog.Buses[b].Setting);
            }

            _settingsRevision = settings.Revision;
            for (int b = 0; b < _busGain.Length; b++)
            {
                int i = _busSetting[b];
                _busGain[b] = i >= 0 ? settings.Fraction(_catalog.Buses[b].Setting) : 1;
            }
        }

        private void Listen()
        {
            int count = _log.Count;
            if (count == 0) return;
            long latest = _log.Latest.Sequence;
            if (latest < _lastSequence) _lastSequence = 0;
            if (latest == _lastSequence) return;
            int first = count;
            while (first > 0 && _log[first - 1].Sequence > _lastSequence) first--;
            IReadOnlyList<AudioDefinition> triggers = _catalog.Triggers;
            for (int i = first; i < count; i++)
            {
                LogEntry e = _log[i];
                EntriesHeard++;
                for (int t = 0; t < triggers.Count; t++)
                {
                    AudioDefinition d = triggers[t];
                    if (!Matches(d, e)) continue;
                    _triggerPending[t] = true;
                    break;
                }
            }

            _lastSequence = latest;
            for (int t = 0; t < triggers.Count; t++)
            {
                if (!_triggerPending[t]) continue;
                _triggerPending[t] = false;
                AudioDefinition d = triggers[t];
                if (Now - _triggerLast[t] < d.Cooldown)
                {
                    HeldByCooldown++;
                    continue;
                }

                int bus = d.CueIndex >= 0 ? _catalog.Cues[d.CueIndex].BusIndex : -1;
                if (bus < 0) continue;
                if (BusTakenThisFrame(bus))
                {
                    HeldByPriority++;
                    continue;
                }

                if (!Play(d.CueIndex, t)) continue;
                _triggerLast[t] = Now;
                _firedBy[t]++;
            }
        }

        private static bool Matches(AudioDefinition d, in LogEntry e)
        {
            if (((int)d.Channels & (1 << (int)e.Channel)) == 0) return false;
            if (e.Precedence < d.MinPrecedence || e.Precedence > d.MaxPrecedence) return false;
            return d.Keyword.Length == 0 || (e.Message != null && e.Message.IndexOf(d.Keyword, StringComparison.Ordinal) >= 0);
        }

        private bool BusTakenThisFrame(int bus)
        {
            for (int i = 0; i < _plays.Count; i++)
            {
                if (_plays[i].Bus == bus && _plays[i].Trigger >= 0) return true;
            }

            return false;
        }

        private bool Play(int cue, int trigger)
        {
            if (cue < 0 || cue >= _catalog.Cues.Count) return false;
            AudioDefinition d = _catalog.Cues[cue];
            int bus = d.BusIndex;
            if (bus < 0) return false;
            int slot = -1;
            for (int v = _voiceStart[bus]; v < _voiceStart[bus + 1]; v++)
            {
                if (_voiceEnd[v] <= Now)
                {
                    slot = v;
                    break;
                }
            }

            if (slot < 0)
            {
                HeldByVoices++;
                return false;
            }

            double end = Now + _cueDuration[cue];
            _voiceEnd[slot] = end;
            if (end > _sounding[bus]) _sounding[bus] = end;
            _plays.Add(new AudioPlay(cue, bus, trigger));
            Played++;
            _playedOn[bus]++;
            LastCue = d;
            return true;
        }

        private void Measure(long campaignSeconds)
        {
            IReadOnlyList<AudioDefinition> ambients = _catalog.Ambients;
            for (int a = 0; a < ambients.Count; a++)
            {
                AudioDefinition d = ambients[a];
                if (d.Source == AudioSourceKind.Constant || _log == null)
                {
                    _ambientTarget[a] = d.Base;
                    continue;
                }

                long since = campaignSeconds - d.WindowMinutes * 60L;
                int heard = 0;
                for (int i = _log.Count - 1; i >= 0; i--)
                {
                    LogEntry e = _log[i];
                    if (e.Time.TotalSeconds < since) break;
                    if (e.Channel == d.Channel) heard++;
                }

                double traffic = Math.Min(1.0, heard / (double)Math.Max(1, d.FullAt));
                _ambientTarget[a] = d.Base + d.Span * traffic;
            }
        }

        private void Smooth(double dt)
        {
            double step = dt > 0 ? dt : 0;
            double k = Math.Min(1.0, step / AmbientSmoothing);
            for (int a = 0; a < _ambientLevel.Length; a++) _ambientLevel[a] += (_ambientTarget[a] - _ambientLevel[a]) * k;

            IReadOnlyList<AudioDefinition> buses = _catalog.Buses;
            for (int b = 0; b < buses.Count; b++)
            {
                double target = 1, release = _duckRelease[b];
                for (int o = 0; o < b; o++)
                {
                    if (_sounding[o] <= Now || buses[o].Duck >= target) continue;
                    target = buses[o].Duck;
                    release = buses[o].DuckRelease;
                }

                _duckRelease[b] = release;
                if (target < _duck[b]) _duck[b] = Math.Max(target, _duck[b] - step / DuckAttack);
                else if (target > _duck[b]) _duck[b] = Math.Min(target, _duck[b] + step / Math.Max(1e-3, release));
            }
        }
    }
}
