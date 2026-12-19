using System;
using Retaguardia.Core.Diagnostics;

namespace Retaguardia.Core.Timing
{
    /// <summary>
    /// Motor de ciclos de paso fijo. Convierte el tiempo real que entrega el host
    /// (Unity, consola sin cabeza, pruebas) en ciclos discretos de duración constante.
    ///
    /// Garantías:
    /// <list type="bullet">
    /// <item>Cada ciclo simula exactamente <see cref="TickDuration"/> segundos; la cadencia
    /// (pausa, x1, x2, x4) solo cambia cuántos ciclos se ejecutan por segundo real.</item>
    /// <item>El tiempo de simulación se deriva del contador entero de ciclos: no hay deriva
    /// acumulada de coma flotante en el estado.</item>
    /// <item>Un cuadro anómalo (pausa del depurador, carga, ventana minimizada) se recorta a
    /// <see cref="MaxRealDeltaSeconds"/>; la recuperación de ausencias largas corresponde
    /// al progreso offline (0.0.4).</item>
    /// <item>Nunca se ejecutan más de <see cref="MaxTicksPerAdvance"/> ciclos por llamada:
    /// el exceso se descarta y se contabiliza en <see cref="DroppedTicks"/> (protección contra
    /// la espiral de recuperación).</item>
    /// </list>
    /// No es seguro para hilos: se usa siempre desde el hilo principal.
    /// </summary>
    public sealed class TickEngine
    {
        public const int MinTicksPerSecond = 1;
        public const int MaxTicksPerSecond = 120;

        /// <summary>
        /// Tolerancia de redondeo al decidir si un ciclo ha vencido. Sin ella, cuadros de
        /// 1/60 s suman 0.99999... ciclos y el ciclo se retrasa un cuadro.
        /// </summary>
        private const double DueTolerance = 1e-9;

        private readonly ITickTarget _target;
        private readonly int _ticksPerSecond;
        private readonly double _tickDuration;
        private double _pendingTicks;
        private long _completedTicks;
        private SimSpeed _speed;
        private bool _executing;

        public TickEngine(ITickTarget target, int ticksPerSecond, int maxTicksPerAdvance, double maxRealDeltaSeconds)
        {
            _target = Guard.NotNull(target, nameof(target));
            _ticksPerSecond = Guard.InRange(ticksPerSecond, MinTicksPerSecond, MaxTicksPerSecond, nameof(ticksPerSecond));
            MaxTicksPerAdvance = Guard.InRange(maxTicksPerAdvance, 1, 100000, nameof(maxTicksPerAdvance));
            Guard.Finite(maxRealDeltaSeconds, nameof(maxRealDeltaSeconds));
            if (maxRealDeltaSeconds <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxRealDeltaSeconds), maxRealDeltaSeconds, "Debe ser mayor que cero.");
            }

            MaxRealDeltaSeconds = maxRealDeltaSeconds;
            _tickDuration = 1.0 / ticksPerSecond;
            _speed = SimSpeed.Paused;
        }

        /// <summary>Se emite tras cada cambio efectivo de cadencia (anterior, nueva).</summary>
        public event Action<SimSpeed, SimSpeed> SpeedChanged;

        public int TicksPerSecond => _ticksPerSecond;

        /// <summary>Segundos de simulación que cubre cada ciclo.</summary>
        public double TickDuration => _tickDuration;

        /// <summary>Ciclos completados desde el inicio.</summary>
        public long CompletedTicks => _completedTicks;

        /// <summary>Ciclo en ejecución si lo hay; si no, el último completado.</summary>
        public long ActiveTick => _executing ? _completedTicks + 1 : _completedTicks;

        public bool IsExecuting => _executing;

        /// <summary>Segundos de simulación al cierre del último ciclo completado.</summary>
        public double SimulationSeconds => _completedTicks / (double)_ticksPerSecond;

        public SimSpeed Speed => _speed;

        public bool IsPaused => _speed == SimSpeed.Paused;

        public int MaxTicksPerAdvance { get; }

        public double MaxRealDeltaSeconds { get; }

        /// <summary>Ciclos descartados por exceder <see cref="MaxTicksPerAdvance"/>.</summary>
        public long DroppedTicks { get; private set; }

        /// <summary>Segundos reales descartados por recorte de cuadros anómalos.</summary>
        public double ClampedRealSeconds { get; private set; }

        /// <summary>Segundos reales consumidos con el reloj en marcha (no incluye pausa).</summary>
        public double ActiveRealSeconds { get; private set; }

        /// <summary>
        /// Fracción [0, 1) del siguiente ciclo ya acumulada. Solo para interpolación visual;
        /// nunca debe influir en el estado de simulación.
        /// </summary>
        public double Alpha => _pendingTicks;

        public void SetSpeed(SimSpeed speed)
        {
            if (!speed.IsDefined())
            {
                throw new ArgumentOutOfRangeException(nameof(speed), speed, "Cadencia no definida.");
            }

            if (speed == _speed)
            {
                return;
            }

            SimSpeed previous = _speed;
            _speed = speed;
            if (speed == SimSpeed.Paused)
            {
                // La pausa es limpia: la fracción pendiente se descarta para que la
                // reanudación no produzca una ráfaga de ciclos atrasados.
                _pendingTicks = 0;
            }

            SpeedChanged?.Invoke(previous, speed);
        }

        /// <summary>
        /// Avanza el reloj con el tiempo real transcurrido desde el cuadro anterior y
        /// ejecuta los ciclos vencidos. Devuelve el número de ciclos ejecutados.
        /// </summary>
        public int Advance(double realDeltaSeconds)
        {
            ThrowIfReentrant();

            if (_speed == SimSpeed.Paused || double.IsNaN(realDeltaSeconds) || realDeltaSeconds <= 0)
            {
                return 0;
            }

            if (double.IsInfinity(realDeltaSeconds) || realDeltaSeconds > MaxRealDeltaSeconds)
            {
                ClampedRealSeconds += double.IsInfinity(realDeltaSeconds) ? MaxRealDeltaSeconds : realDeltaSeconds - MaxRealDeltaSeconds;
                realDeltaSeconds = MaxRealDeltaSeconds;
            }

            ActiveRealSeconds += realDeltaSeconds;
            _pendingTicks += realDeltaSeconds * _speed.Multiplier() * _ticksPerSecond;

            int executed = 0;
            while (_pendingTicks >= 1.0 - DueTolerance)
            {
                if (executed >= MaxTicksPerAdvance)
                {
                    long excess = (long)Math.Floor(_pendingTicks + DueTolerance);
                    DroppedTicks += excess;
                    _pendingTicks = Math.Max(0.0, _pendingTicks - excess);
                    break;
                }

                _pendingTicks = Math.Max(0.0, _pendingTicks - 1.0);
                ExecuteOne();
                executed++;

                // Un subsistema u orden puede pausar el reloj durante el ciclo.
                if (_speed == SimSpeed.Paused)
                {
                    break;
                }
            }

            return executed;
        }

        /// <summary>
        /// Ejecuta exactamente <paramref name="ticks"/> ciclos, con independencia de la
        /// cadencia (incluida la pausa). Uso: simulación sin cabeza, pruebas, avance
        /// manual de un ciclo y recuperación offline.
        /// </summary>
        /// <summary>
        /// Restaura el contador de ciclos completados (carga de partida). Descarta la fracción
        /// pendiente. No permitido durante la ejecución de un ciclo.
        /// </summary>
        public void RestoreCompletedTicks(long completedTicks)
        {
            ThrowIfReentrant();
            Guard.NonNegative(completedTicks, nameof(completedTicks));
            _completedTicks = completedTicks;
            _pendingTicks = 0;
        }

        public long Step(long ticks)
        {
            ThrowIfReentrant();
            Guard.NonNegative(ticks, nameof(ticks));

            for (long i = 0; i < ticks; i++)
            {
                ExecuteOne();
            }

            return ticks;
        }

        private void ExecuteOne()
        {
            long tick = _completedTicks + 1;
            _executing = true;
            try
            {
                _target.ExecuteTick(tick);
            }
            finally
            {
                _executing = false;
            }

            // Solo un ciclo terminado sin excepción cuenta como completado.
            _completedTicks = tick;
        }

        private void ThrowIfReentrant()
        {
            if (_executing)
            {
                throw new InvalidOperationException("TickEngine: avance reentrante solicitado desde dentro de un ciclo.");
            }
        }
    }
}
