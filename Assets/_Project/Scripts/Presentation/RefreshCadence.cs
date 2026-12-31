using System;

namespace Retaguardia.Presentation
{
    /// <summary>
    /// 0.0.79: cadencia del refresco lento de la consola (barra de recursos, pestañas y página abierta), desacoplada de los
    /// cuadros y atada al avance de la simulación:
    /// <list type="bullet">
    /// <item>Con el reloj en marcha, como mucho <see cref="Hz"/> refrescos por segundo real, y solo si la simulación ha
    /// completado algún ciclo desde el último.</item>
    /// <item>Sin ciclos nuevos (pausa, falla) no se refresca, salvo un latido cada <see cref="IdleSeconds"/> s.</item>
    /// <item>Una orden, un cambio de pestaña o de ajustes lo pide al momento (<see cref="Force"/>): al cuadro siguiente,
    /// una sola vez por cuadro.</item>
    /// </list>
    /// Una consulta por cuadro, sin asignar memoria. No influye en la simulación.
    /// </summary>
    public sealed class RefreshCadence
    {
        public const double MinHz = 1;
        public const double MaxHz = 30;
        public const double DefaultHz = 4;

        /// <summary>Latido de refresco sin ciclos nuevos, en segundos reales.</summary>
        public const double IdleSeconds = 2;

        private double _hz = DefaultHz;
        private double _next = double.NegativeInfinity;
        private double _last = double.NegativeInfinity;
        private long _lastTick = long.MinValue;
        private bool _forced = true;

        /// <summary>Refrescos por segundo real con el reloj en marcha, en [1, 30].</summary>
        public double Hz
        {
            get => _hz;
            set => _hz = double.IsNaN(value) ? DefaultHz : Math.Max(MinHz, Math.Min(MaxHz, value));
        }

        public double IntervalSeconds => 1.0 / _hz;

        /// <summary>Refrescos concedidos.</summary>
        public long Refreshes { get; private set; }

        /// <summary>Refrescos concedidos por petición (orden, pestaña, ajustes).</summary>
        public long Forced { get; private set; }

        /// <summary>Refrescos concedidos por latido sin ciclos nuevos.</summary>
        public long Heartbeats { get; private set; }

        /// <summary>Plazos vencidos sin refresco por no haber ciclos nuevos.</summary>
        public long Skipped { get; private set; }

        /// <summary>Consultas hechas (una por cuadro).</summary>
        public long Queries { get; private set; }

        /// <summary>Pide un refresco al cuadro siguiente.</summary>
        public void Force() => _forced = true;

        /// <summary>Hay un refresco pedido pendiente.</summary>
        public bool Pending => _forced;

        /// <summary>
        /// Consulta del cuadro: <paramref name="now"/> en segundos reales y <paramref name="completedTicks"/> los ciclos
        /// completados por la simulación. Devuelve si toca refrescar y, en ese caso, lo anota.
        /// </summary>
        public bool Due(double now, long completedTicks)
        {
            Queries++;
            if (_forced)
            {
                _forced = false;
                Forced++;
                Mark(now, completedTicks);
                return true;
            }

            if (now < _next) return false;
            if (completedTicks == _lastTick)
            {
                if (now - _last >= IdleSeconds)
                {
                    Heartbeats++;
                    Mark(now, completedTicks);
                    return true;
                }

                Skipped++;
                _next = now + IntervalSeconds;
                return false;
            }

            Mark(now, completedTicks);
            return true;
        }

        /// <summary>Vuelve al estado inicial (consola rehecha sobre otra campaña).</summary>
        public void Reset()
        {
            _next = double.NegativeInfinity;
            _last = double.NegativeInfinity;
            _lastTick = long.MinValue;
            _forced = true;
        }

        private void Mark(double now, long completedTicks)
        {
            Refreshes++;
            _last = now;
            _lastTick = completedTicks;
            _next = now + IntervalSeconds;
        }
    }
}
