using System;

namespace Retaguardia.Core.Diagnostics
{
    /// <summary>
    /// Validaciones de argumentos compartidas por todos los módulos. Lanzan las
    /// excepciones estándar de .NET para que los errores de programación se detecten
    /// en el punto de origen y no como estado corrupto varios ciclos después.
    /// </summary>
    public static class Guard
    {
        public static T NotNull<T>(T value, string paramName) where T : class
        {
            if (value == null)
            {
                throw new ArgumentNullException(paramName);
            }

            return value;
        }

        public static string NotNullOrWhiteSpace(string value, string paramName)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException("El valor no puede ser nulo ni vacío.", paramName);
            }

            return value;
        }

        public static int InRange(int value, int minInclusive, int maxInclusive, string paramName)
        {
            if (value < minInclusive || value > maxInclusive)
            {
                throw new ArgumentOutOfRangeException(paramName, value,
                    "Fuera de rango [" + minInclusive + ", " + maxInclusive + "].");
            }

            return value;
        }

        public static long NonNegative(long value, string paramName)
        {
            if (value < 0)
            {
                throw new ArgumentOutOfRangeException(paramName, value, "No puede ser negativo.");
            }

            return value;
        }

        public static double Finite(double value, string paramName)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(paramName, value, "Debe ser un número finito.");
            }

            return value;
        }
    }
}
