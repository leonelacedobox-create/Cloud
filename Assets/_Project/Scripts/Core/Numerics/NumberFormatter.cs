using System;
using System.Globalization;
using System.Text;

namespace Retaguardia.Core.Numerics
{
    /// <summary>Notación numérica de la interfaz (ajustable en 0.0.78).</summary>
    public enum NotationStyle
    {
        /// <summary>Prefijos SI: 1.25 k, 3.40 M, 7.10 G ... y científica a partir de 1E21.</summary>
        SiPrefix = 0,

        /// <summary>Científica a partir de 10 000: 1.25E4.</summary>
        Scientific = 1,

        /// <summary>Entera con separador de miles hasta 1E15; después científica.</summary>
        Full = 2,
    }

    /// <summary>
    /// Formato de cantidades, tasas, porcentajes y duraciones para radio y paneles. Sin
    /// dependencias de motor; cultura invariante (punto decimal) para coherencia de teletipo.
    /// </summary>
    public static class NumberFormatter
    {
        private static readonly string[] SiPrefixes = { "", "k", "M", "G", "T", "P", "E" };

        public static string Format(double value, NotationStyle style = NotationStyle.SiPrefix, int decimals = 2)
        {
            if (double.IsNaN(value))
            {
                return "---";
            }

            if (double.IsInfinity(value))
            {
                return value > 0 ? "MÁX." : "−MÁX.";
            }

            decimals = decimals < 0 ? 0 : (decimals > 6 ? 6 : decimals);
            double abs = Math.Abs(value);
            string sign = value < 0 ? "-" : string.Empty;

            switch (style)
            {
                case NotationStyle.Scientific:
                    return abs < 10000 ? sign + FormatSmall(abs, decimals) : sign + Scientific(abs, decimals);
                case NotationStyle.Full:
                    return abs < 1e15
                        ? sign + Math.Floor(abs).ToString("#,0", CultureInfo.InvariantCulture).Replace(',', ' ')
                        : sign + Scientific(abs, decimals);
                default:
                    if (abs < 1000)
                    {
                        return sign + FormatSmall(abs, decimals);
                    }

                    int exponent = (int)Math.Floor(Math.Log10(abs) / 3);
                    if (exponent >= SiPrefixes.Length)
                    {
                        return sign + Scientific(abs, decimals);
                    }

                    double scaled = abs / Math.Pow(1000, exponent);
                    if (Math.Round(scaled, decimals) >= 1000 && exponent + 1 < SiPrefixes.Length)
                    {
                        exponent++;
                        scaled = abs / Math.Pow(1000, exponent);
                    }

                    return sign + scaled.ToString("F" + decimals, CultureInfo.InvariantCulture) + " " + SiPrefixes[exponent];
            }
        }

        /// <summary>Tasa con signo explícito: "+1.50/s", "-0.20/s", "0/s".</summary>
        public static string FormatRate(double perSecond, NotationStyle style = NotationStyle.SiPrefix)
        {
            if (Math.Abs(perSecond) < 0.005)
            {
                return "0/s";
            }

            string body = Format(Math.Abs(perSecond), style, 2);
            return (perSecond > 0 ? "+" : "-") + body + "/s";
        }

        /// <summary>Fracción [0,1] como porcentaje entero: "35 %".</summary>
        public static string FormatPercent(double fraction, int decimals = 0)
        {
            if (!SafeNumber.IsUsable(fraction))
            {
                return "--- %";
            }

            return (fraction * 100).ToString("F" + decimals, CultureInfo.InvariantCulture) + " %";
        }

        /// <summary>Duración en segundos como "2H 05M", "4M 30S", "12S" o "&gt;99H".</summary>
        public static string FormatDuration(double seconds)
        {
            if (!SafeNumber.IsUsable(seconds) || seconds >= 99 * 3600 + 3599)
            {
                return ">99H";
            }

            if (seconds < 0)
            {
                seconds = 0;
            }

            long total = (long)Math.Floor(seconds);
            long hours = total / 3600;
            long minutes = total % 3600 / 60;
            long secs = total % 60;
            if (hours > 0)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0}H {1:00}M", hours, minutes);
            }

            if (minutes > 0)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0}M {1:00}S", minutes, secs);
            }

            return string.Format(CultureInfo.InvariantCulture, "{0}S", secs);
        }

        private static string FormatSmall(double abs, int decimals)
        {
            if (abs >= 100 || Math.Abs(abs - Math.Round(abs)) < 1e-9)
            {
                return Math.Round(abs).ToString("0", CultureInfo.InvariantCulture);
            }

            return abs.ToString("F" + Math.Min(decimals, abs >= 10 ? 1 : decimals), CultureInfo.InvariantCulture);
        }

        private static string Scientific(double abs, int decimals)
        {
            int exponent = (int)Math.Floor(Math.Log10(abs));
            double mantissa = abs / Math.Pow(10, exponent);
            if (Math.Round(mantissa, decimals) >= 10)
            {
                mantissa /= 10;
                exponent++;
            }

            var sb = new StringBuilder(16);
            sb.Append(mantissa.ToString("F" + decimals, CultureInfo.InvariantCulture));
            sb.Append('E');
            sb.Append(exponent.ToString(CultureInfo.InvariantCulture));
            return sb.ToString();
        }
    }
}
