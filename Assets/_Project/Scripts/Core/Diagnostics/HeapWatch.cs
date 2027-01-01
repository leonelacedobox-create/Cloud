using System;

namespace Retaguardia.Core.Diagnostics
{
    /// <summary>Veredicto de la vigilancia de memoria retenida (0.0.90).</summary>
    public enum HeapTrend : byte
    {
        /// <summary>Menos de <see cref="HeapWatch.MinBuckets"/> tramos con muestra: aún sin veredicto.</summary>
        Measuring = 0,
        Stable = 1,
        Rising = 2,
        Falling = 3,
    }

    /// <summary>
    /// Vigilancia de la memoria retenida (0.0.90): la memoria ocupada leída justo después de una recolección se acerca a la
    /// que la partida retiene; el suelo de cada tramo (la menor lectura tras recolección en <see cref="BucketSeconds"/>) se
    /// guarda en un anillo de <see cref="Buckets"/> tramos y la recta de mínimos cuadrados sobre esos suelos da la tendencia.
    /// Una deriva sostenida es memoria que no se libera; el diente de sierra de una campaña que crece y se cierra con el
    /// repliegue no lo es, y la ventana lo refleja como crecimiento primero y descenso después. C# puro, sin asignaciones.
    /// </summary>
    public sealed class HeapWatch
    {
        public const int Buckets = 30;

        /// <summary>Tramos con muestra necesarios para dar veredicto.</summary>
        public const int MinBuckets = 5;

        /// <summary>Variación mínima en la ventana para no darla por estable (y el 5 % del suelo medio si es mayor).</summary>
        public const long StableBytes = 512 * 1024;

        private readonly long[] _floor = new long[Buckets];
        private readonly long[] _index = new long[Buckets];
        private int _next;
        private int _count;
        private double _bucketSeconds = 60;

        /// <summary>Duración de un tramo en segundos reales (60 por defecto; la prueba de estrés usa una hora de juego).</summary>
        public double BucketSeconds
        {
            get => _bucketSeconds;
            set
            {
                double v = double.IsNaN(value) || value < 1 ? 1 : value;
                if (Math.Abs(v - _bucketSeconds) < 1e-9) return;
                _bucketSeconds = v;
                Reset();
            }
        }

        /// <summary>Segundos reales de medición: los adelanta <see cref="Advance"/>, no los vacía <see cref="Reset"/>.</summary>
        public double Clock { get; private set; }

        /// <summary>Lecturas tras recolección anotadas desde el último <see cref="Reset"/>.</summary>
        public long Samples { get; private set; }

        /// <summary>Última lectura anotada (bytes).</summary>
        public long Last { get; private set; }

        /// <summary>Suelo más alto de la ventana y suelo más bajo (bytes).</summary>
        public long HighFloor { get; private set; }

        public long LowFloor { get; private set; }

        /// <summary>Tramos con muestra en la ventana.</summary>
        public int Count => _count;

        /// <summary>Suelo del tramo más reciente (bytes); 0 sin muestras.</summary>
        public long Floor => _count > 0 ? _floor[(_next - 1 + Buckets) % Buckets] : 0;

        /// <summary>Pendiente de los suelos en bytes por minuto real (0 sin al menos dos tramos).</summary>
        public double SlopePerMinute { get; private set; }

        /// <summary>Minutos reales que abarca la ventana, del primer tramo al último.</summary>
        public double SpanMinutes { get; private set; }

        /// <summary>Variación que la recta atribuye a la ventana completa (bytes).</summary>
        public double Change => SlopePerMinute * SpanMinutes;

        public HeapTrend Trend { get; private set; }

        /// <summary>Adelanta el reloj de medición (segundos reales del cuadro; se ignoran los negativos o no finitos).</summary>
        public void Advance(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds <= 0) return;
            Clock += seconds;
        }

        /// <summary>
        /// Anota la memoria ocupada leída justo después de una recolección, en el instante actual del reloj. Las lecturas
        /// negativas se ignoran.
        /// </summary>
        public void Observe(long bytes)
        {
            if (bytes < 0) return;
            long index = (long)Math.Floor(Clock / _bucketSeconds);
            Samples++;
            Last = bytes;
            int lastSlot = (_next - 1 + Buckets) % Buckets;
            if (_count > 0 && index <= _index[lastSlot])
            {
                if (bytes < _floor[lastSlot]) _floor[lastSlot] = bytes;
            }
            else
            {
                _index[_next] = index;
                _floor[_next] = bytes;
                _next = (_next + 1) % Buckets;
                if (_count < Buckets) _count++;
            }

            Fit();
        }

        public void Reset()
        {
            _next = 0;
            _count = 0;
            Samples = 0;
            Last = 0;
            HighFloor = 0;
            LowFloor = 0;
            SlopePerMinute = 0;
            SpanMinutes = 0;
            Trend = HeapTrend.Measuring;
        }

        /// <summary>Recta de mínimos cuadrados sobre los suelos de la ventana y su veredicto.</summary>
        private void Fit()
        {
            int first = (_next - _count + Buckets) % Buckets;
            double n = _count, sx = 0, sy = 0, sxx = 0, sxy = 0;
            long high = long.MinValue, low = long.MaxValue;
            double x0 = _index[first] * _bucketSeconds / 60.0;
            for (int i = 0; i < _count; i++)
            {
                int k = (first + i) % Buckets;
                double x = _index[k] * _bucketSeconds / 60.0 - x0;
                double y = _floor[k];
                sx += x;
                sy += y;
                sxx += x * x;
                sxy += x * y;
                if (_floor[k] > high) high = _floor[k];
                if (_floor[k] < low) low = _floor[k];
            }

            HighFloor = high;
            LowFloor = low;
            int lastSlot = (_next - 1 + Buckets) % Buckets;
            SpanMinutes = (_index[lastSlot] - _index[first]) * _bucketSeconds / 60.0;
            double den = n * sxx - sx * sx;
            SlopePerMinute = _count >= 2 && den > 1e-12 ? (n * sxy - sx * sy) / den : 0;
            if (_count < MinBuckets)
            {
                Trend = HeapTrend.Measuring;
                return;
            }

            double tolerance = Math.Max(StableBytes, 0.05 * (sy / n));
            double change = Change;
            Trend = Math.Abs(change) <= tolerance ? HeapTrend.Stable : change > 0 ? HeapTrend.Rising : HeapTrend.Falling;
        }
    }
}
