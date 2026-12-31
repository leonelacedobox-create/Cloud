using System;
using Retaguardia.Combat.Alerts;
using Retaguardia.Combat.Integrity;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Presentation
{
    /// <summary>Motivo de la última sacudida del panel de radio (0.0.82).</summary>
    public enum JoltCause : byte
    {
        None = 0,

        /// <summary>Parte nuevo de precedencia INMEDIATA (O) o FLASH (Z) en una red a la escucha.</summary>
        Report = 1,

        /// <summary>Señal nueva de alerta del frente de precedencia O o Z (alta, elevación o repetición).</summary>
        Alert = 2,

        /// <summary>Caída de un sector.</summary>
        Fall = 3,
    }

    /// <summary>Destaque de un sector rojo (0.0.82).</summary>
    public enum SectorCue : byte
    {
        /// <summary>Sector fuera de rojo: sin destaque.</summary>
        None = 0,

        /// <summary>Rojo con sus alertas acusadas, o con el parpadeo de alertas desactivado: destaque fijo.</summary>
        Steady = 1,

        /// <summary>Rojo con alguna alerta sin acuse: destaque intermitente.</summary>
        Pulsing = 2,
    }

    /// <summary>
    /// Respuesta de emergencia de la consola (0.0.82, C# puro): sacudida breve y amortiguada del panel de radio con
    /// el tráfico O y Z, filo de aviso de la radio y destaque de los sectores rojos, intermitente mientras tengan
    /// alertas sin acuse y fijo después. Todo el pulso va en fase con un reloj único, a 0,5 Hz, entre un fondo y un
    /// máximo suaves: lejos del umbral de tres destellos por segundo. <see cref="Observe"/> lee el núcleo en cada
    /// cuadro (solo lo nuevo: partes por número de secuencia, señales de alerta por contador, caídas por estado);
    /// <see cref="Step"/> avanza el tiempo real. Ni una ni otra reservan memoria una vez dimensionadas.
    /// </summary>
    public sealed class EmergencyFeedback
    {
        /// <summary>Duración de una sacudida, en segundos.</summary>
        public const double JoltSeconds = 0.42;

        /// <summary>Constante de la envolvente exponencial de la sacudida.</summary>
        public const double JoltDecay = 0.12;

        /// <summary>Oscilación de la sacudida (hercios).</summary>
        public const double JoltHertz = 9;

        /// <summary>Amplitud horizontal con un parte o alerta O (píxeles).</summary>
        public const float ImmediateAmplitude = 1.5f;

        /// <summary>Amplitud horizontal con un parte o alerta Z o una caída (píxeles); techo de cualquier sacudida.</summary>
        public const float FlashAmplitude = 3f;

        /// <summary>Parte vertical de la sacudida frente a la horizontal.</summary>
        public const float VerticalShare = 0.35f;

        /// <summary>Tras una sacudida, otra de igual o menor precedencia espera este tiempo; solo se aviva el filo.</summary>
        public const double CooldownSeconds = 6;

        /// <summary>Tiempo en que el filo de aviso de la radio se apaga.</summary>
        public const double EdgeSeconds = 1.2;

        /// <summary>Periodo del destaque intermitente (2 s: 0,5 Hz).</summary>
        public const double PulsePeriod = 2.0;

        /// <summary>Fondo del destaque intermitente.</summary>
        public const float PulseLow = 0.25f;

        /// <summary>Máximo del destaque intermitente.</summary>
        public const float PulseHigh = 1f;

        /// <summary>Destaque fijo de un sector rojo con sus alertas acusadas.</summary>
        public const float SteadyLevel = 0.6f;

        /// <summary>Un salto de más ciclos entre dos lecturas es una puesta al día (carga, ausencia): no sacude.</summary>
        public const long CatchUpTicks = 600;

        /// <summary>Partes nuevos que se leen como mucho por cuadro (los más recientes).</summary>
        public const int ScanLimit = 256;

        /// <summary>Paso máximo de tiempo real por cuadro: una pausa del cuadro no hace saltar la sacudida.</summary>
        public const double MaxStep = 0.25;

        private string[] _ids = new string[8];
        private SectorCue[] _cues = new SectorCue[8];
        private bool[] _fallen = new bool[8];
        private int _sectors;
        private GameManager _game;
        private long _seenSequence;
        private long _seenSignals;
        private long _seenTicks;
        private double _clock;
        private double _joltAge = JoltSeconds;
        private float _amplitude;
        private double _lastJoltAt = double.NegativeInfinity;
        private Precedence _lastJolt = Precedence.Routine;
        private double _edgeAge = EdgeSeconds;

        /// <summary>Sacudida del panel de radio con el tráfico O y Z (ajuste VIBRACIÓN DE LA RADIO).</summary>
        public bool ShakeEnabled { get; set; } = true;

        /// <summary>Destaque intermitente de los sectores rojos (ajuste PARPADEO DE ALERTAS); sin él, fijo.</summary>
        public bool BlinkEnabled { get; set; } = true;

        /// <summary>Segundos de tiempo real acumulados por <see cref="Step"/>.</summary>
        public double Clock => _clock;

        /// <summary>Desplazamiento horizontal del panel de radio en este cuadro (píxeles).</summary>
        public float ShakeX { get; private set; }

        /// <summary>Desplazamiento vertical del panel de radio en este cuadro (píxeles).</summary>
        public float ShakeY { get; private set; }

        /// <summary>Sacudida en curso.</summary>
        public bool Shaking => _joltAge < JoltSeconds;

        /// <summary>Filo de aviso de la radio (1 al entrar el tráfico, 0 apagado).</summary>
        public float Edge { get; private set; }

        /// <summary>Precedencia del último tráfico de emergencia, para el color del filo.</summary>
        public Precedence EdgePrecedence { get; private set; } = Precedence.Routine;

        /// <summary>Nivel común del destaque intermitente en este cuadro, entre <see cref="PulseLow"/> y <see cref="PulseHigh"/>.</summary>
        public float Pulse { get; private set; } = PulseLow;

        /// <summary>Sectores en rojo en la última lectura.</summary>
        public int RedCount { get; private set; }

        /// <summary>Sectores con destaque intermitente en la última lectura.</summary>
        public int PulsingCount { get; private set; }

        /// <summary>Hay algo que mover o repintar en este cuadro.</summary>
        public bool Animating => Shaking || Edge > 0 || PulsingCount > 0;

        /// <summary>Cambia con el juego de sectores destacados o su modo.</summary>
        public int Revision { get; private set; }

        /// <summary>Sacudidas dadas.</summary>
        public int Jolts { get; private set; }

        /// <summary>Sacudidas Z (o de caída).</summary>
        public int FlashJolts { get; private set; }

        /// <summary>Tráfico de emergencia que no sacudió por llegar dentro de la espera tras otra sacudida.</summary>
        public int Held { get; private set; }

        /// <summary>Tráfico de emergencia que no sacudió con la vibración desactivada.</summary>
        public int Muted { get; private set; }

        /// <summary>Lecturas con salto de puesta al día, sin sacudida.</summary>
        public int CatchUps { get; private set; }

        /// <summary>Motivo de la última sacudida.</summary>
        public JoltCause LastCause { get; private set; }

        /// <summary>Precedencia de la última sacudida.</summary>
        public Precedence LastPrecedence { get; private set; } = Precedence.Routine;

        /// <summary>Lecturas hechas.</summary>
        public int Observations { get; private set; }

        /// <summary>Destaque del sector en la última lectura.</summary>
        public SectorCue CueOf(string sectorId)
        {
            if (string.IsNullOrEmpty(sectorId)) return SectorCue.None;
            for (int i = 0; i < _sectors; i++)
            {
                if (string.Equals(_ids[i], sectorId, StringComparison.Ordinal)) return _cues[i];
            }

            return SectorCue.None;
        }

        /// <summary>Intensidad del destaque del sector en este cuadro: 0 sin destaque, fijo o el pulso común.</summary>
        public float LevelOf(string sectorId) => Level(CueOf(sectorId));

        public float Level(SectorCue cue) => cue == SectorCue.Pulsing ? Pulse : cue == SectorCue.Steady ? SteadyLevel : 0f;

        /// <summary>Olvida la campaña: la próxima lectura toma de nuevo la referencia sin sacudir.</summary>
        public void Reset()
        {
            _game = null;
            _sectors = 0;
            RedCount = 0;
            PulsingCount = 0;
            _joltAge = JoltSeconds;
            _edgeAge = EdgeSeconds;
            ShakeX = ShakeY = 0;
            Edge = 0;
            Revision++;
        }

        /// <summary>
        /// Lee lo nuevo del núcleo: partes O y Z de las redes a la escucha, señales de alerta y caídas, y el estado de
        /// los sectores. La primera lectura de una campaña, y cualquiera tras un salto de puesta al día, solo toma la
        /// referencia.
        /// </summary>
        public void Observe(GameManager game, LogChannelMask channels)
        {
            if (game == null) return;
            Observations++;
            MilitaryLog log = game.Log;
            long latest = log.Count > 0 ? log.Latest.Sequence : 0;
            long ticks = game.Engine.CompletedTicks;
            FrontAlertState alerts;
            game.Context.Services.TryGet(out alerts);
            SectorIntegrityState integrity;
            game.Context.Services.TryGet(out integrity);
            long signals = alerts != null ? alerts.Signals : 0;
            bool fresh = !ReferenceEquals(game, _game);
            bool catchUp = !fresh && (ticks < _seenTicks || ticks - _seenTicks > CatchUpTicks);
            if (fresh || catchUp)
            {
                if (catchUp) CatchUps++;
                _game = game;
                _seenSequence = latest;
                _seenSignals = signals;
                _seenTicks = ticks;
                Sectors(integrity, alerts, true);
                return;
            }

            _seenTicks = ticks;
            Precedence top = Precedence.Routine;
            JoltCause cause = JoltCause.None;
            if (latest > _seenSequence)
            {
                int scanned = 0;
                for (int i = log.Count - 1; i >= 0 && scanned < ScanLimit; i--, scanned++)
                {
                    LogEntry e = log[i];
                    if (e.Sequence <= _seenSequence) break;
                    if ((channels & e.Channel.ToMask()) == 0 || e.Precedence < Precedence.Immediate || e.Precedence <= top) continue;
                    top = e.Precedence;
                    cause = JoltCause.Report;
                }

                _seenSequence = latest;
            }

            if (alerts != null && signals != _seenSignals)
            {
                if (signals > _seenSignals && alerts.SignalPrecedence >= Precedence.Immediate && alerts.SignalPrecedence > top)
                {
                    top = alerts.SignalPrecedence;
                    cause = JoltCause.Alert;
                }

                _seenSignals = signals;
            }

            if (Sectors(integrity, alerts, false))
            {
                top = Precedence.Flash;
                cause = JoltCause.Fall;
            }

            if (cause != JoltCause.None) Emergency(top, cause);
        }

        /// <summary>Avanza el tiempo real del cuadro: sacudida, filo y pulso.</summary>
        public void Step(double seconds)
        {
            if (double.IsNaN(seconds) || seconds <= 0) seconds = 0;
            if (seconds > MaxStep) seconds = MaxStep;
            _clock += seconds;
            if (_joltAge < JoltSeconds)
            {
                _joltAge = Math.Min(JoltSeconds, _joltAge + seconds);
                double t = _joltAge;
                double envelope = Math.Exp(-t / JoltDecay) * (1 - t / JoltSeconds);
                double w = 2 * Math.PI * JoltHertz * t;
                ShakeX = (float)(_amplitude * envelope * Math.Sin(w));
                ShakeY = (float)(_amplitude * VerticalShare * envelope * Math.Sin(w * 1.3 + 1.1));
            }
            else
            {
                ShakeX = 0;
                ShakeY = 0;
            }

            if (_edgeAge < EdgeSeconds)
            {
                _edgeAge = Math.Min(EdgeSeconds, _edgeAge + seconds);
                Edge = (float)(1 - _edgeAge / EdgeSeconds);
            }
            else
            {
                Edge = 0;
            }

            double phase = _clock % PulsePeriod / PulsePeriod;
            Pulse = (float)(PulseLow + (PulseHigh - PulseLow) * (0.5 - 0.5 * Math.Cos(2 * Math.PI * phase)));
        }

        private void Emergency(Precedence p, JoltCause cause)
        {
            EdgePrecedence = p;
            _edgeAge = 0;
            Edge = 1;
            if (!ShakeEnabled)
            {
                Muted++;
                return;
            }

            if (_clock - _lastJoltAt < CooldownSeconds && p <= _lastJolt)
            {
                Held++;
                return;
            }

            _lastJoltAt = _clock;
            _lastJolt = p;
            _joltAge = 0;
            _amplitude = p >= Precedence.Flash ? FlashAmplitude : ImmediateAmplitude;
            Jolts++;
            if (p >= Precedence.Flash) FlashJolts++;
            LastCause = cause;
            LastPrecedence = p;
        }

        /// <summary>Recompone los destaques; devuelve si algún sector acaba de caer (sin contar la referencia).</summary>
        private bool Sectors(SectorIntegrityState integrity, FrontAlertState alerts, bool reference)
        {
            int count = integrity != null ? integrity.Sectors.Count : 0;
            if (_ids.Length < count)
            {
                Array.Resize(ref _ids, count);
                Array.Resize(ref _cues, count);
                Array.Resize(ref _fallen, count);
            }

            bool changed = count != _sectors, fell = false;
            int red = 0, pulsing = 0;
            for (int i = 0; i < count; i++)
            {
                SectorIntegrity s = integrity.Sectors[i];
                string id = s.Sector.Id;
                bool sameId = i < _sectors && ReferenceEquals(_ids[i], id);
                if (!sameId) changed = true;
                bool wasFallen = sameId && _fallen[i];
                if (s.Fallen && !wasFallen && !reference && sameId) fell = true;
                SectorCue cue = SectorCue.None;
                if (s.Status == SectorStatus.Red)
                {
                    red++;
                    bool unacknowledged = alerts == null || !alerts.Configured || alerts.WorstOn(s.Front, true) > Precedence.Routine;
                    cue = BlinkEnabled && unacknowledged ? SectorCue.Pulsing : SectorCue.Steady;
                    if (cue == SectorCue.Pulsing) pulsing++;
                }

                if (!sameId || _cues[i] != cue) changed = true;
                _ids[i] = id;
                _cues[i] = cue;
                _fallen[i] = s.Fallen;
            }

            _sectors = count;
            RedCount = red;
            PulsingCount = pulsing;
            if (changed) Revision++;
            return fell;
        }
    }
}
