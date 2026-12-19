using System;

namespace Retaguardia.Core.Numerics
{
    /// <summary>
    /// Protección numérica para cantidades de juego en <c>double</c>: sin NaN, sin infinitos
    /// y con saturación en <see cref="MaxAmount"/>. Toda cantidad persistida o mostrada pasa
    /// por aquí, lo que impide que un desbordamiento corrompa una partida larga.
    /// </summary>
    public static class SafeNumber
    {
        /// <summary>Techo absoluto de cualquier cantidad (deja margen hasta double.MaxValue).</summary>
        public const double MaxAmount = 1e300;

        /// <summary>Por debajo de este valor una cantidad se considera cero (ruido de redondeo).</summary>
        public const double Epsilon = 1e-9;

        /// <summary>NaN → 0, +∞ → MaxAmount, −∞ → −MaxAmount, y saturación al rango.</summary>
        public static double Sanitize(double value)
        {
            if (double.IsNaN(value))
            {
                return 0;
            }

            if (value > MaxAmount)
            {
                return MaxAmount;
            }

            if (value < -MaxAmount)
            {
                return -MaxAmount;
            }

            return value;
        }

        /// <summary>Como <see cref="Sanitize"/> pero sin negativos (existencias, capacidades).</summary>
        public static double SanitizeNonNegative(double value)
        {
            double v = Sanitize(value);
            return v < Epsilon ? 0 : v;
        }

        public static double SaturatingAdd(double a, double b)
        {
            return Sanitize(a + b);
        }

        public static double SaturatingMultiply(double a, double b)
        {
            return Sanitize(a * b);
        }

        public static bool IsUsable(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        public static double Clamp(double value, double min, double max)
        {
            if (value < min) return min;
            return value > max ? max : value;
        }

        public static double Clamp01(double value)
        {
            if (double.IsNaN(value) || value < 0) return 0;
            return value > 1 ? 1 : value;
        }

        /// <summary>División protegida: devuelve <paramref name="fallback"/> si el divisor es 0 o no finito.</summary>
        public static double SafeDivide(double numerator, double denominator, double fallback = 0)
        {
            if (Math.Abs(denominator) < Epsilon || !IsUsable(denominator) || !IsUsable(numerator))
            {
                return fallback;
            }

            return Sanitize(numerator / denominator);
        }
    }
}
