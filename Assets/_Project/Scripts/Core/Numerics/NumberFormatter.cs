using System;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Text;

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

        // Formatos de punto fijo de 0 a 6 decimales, para no componer "F" + n en cada número.
        private static readonly string[] Fixed = { "F0", "F1", "F2", "F3", "F4", "F5", "F6" };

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

        /// <summary>El mismo texto que <see cref="FormatDuration"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.95).</summary>
        public static TextComposer AddDuration(TextComposer into, double seconds)
        {
            if (!SafeNumber.IsUsable(seconds) || seconds >= 99 * 3600 + 3599)
            {
                return into.Add(">99H");
            }

            if (seconds < 0)
            {
                seconds = 0;
            }

            long total = (long)Math.Floor(seconds);
            long hours = total / 3600;
            long minutes = total % 3600 / 60;
            long secs = total % 60;
            if (hours > 0) return into.Add(hours, "D").Add("H ").Add(minutes, "00").Add('M');
            if (minutes > 0) return into.Add(minutes, "D").Add("M ").Add(secs, "00").Add('S');
            return into.Add(secs, "D").Add('S');
        }

        /// <summary>
        /// El mismo texto que <see cref="Format"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.95).
        /// </summary>
        public static TextComposer AddFormat(TextComposer into, double value, NotationStyle style = NotationStyle.SiPrefix, int decimals = 2)
        {
            if (double.IsNaN(value)) return into.Add("---");
            if (double.IsInfinity(value)) return into.Add(value > 0 ? "MÁX." : "−MÁX.");
            decimals = decimals < 0 ? 0 : (decimals > 6 ? 6 : decimals);
            double abs = Math.Abs(value);
            if (value < 0) into.Add('-');
            switch (style)
            {
                case NotationStyle.Scientific:
                    return abs < 10000 ? AddSmall(into, abs, decimals) : AddScientific(into, abs, decimals);
                case NotationStyle.Full:
                    if (!(abs < 1e15)) return AddScientific(into, abs, decimals);
                    int start = into.Length;
                    return into.Add(Math.Floor(abs), "#,0").Replace(start, ',', ' ');
                default:
                    if (abs < 1000) return AddSmall(into, abs, decimals);
                    int exponent = (int)Math.Floor(Math.Log10(abs) / 3);
                    if (exponent >= SiPrefixes.Length) return AddScientific(into, abs, decimals);
                    double scaled = abs / Math.Pow(1000, exponent);
                    if (Math.Round(scaled, decimals) >= 1000 && exponent + 1 < SiPrefixes.Length)
                    {
                        exponent++;
                        scaled = abs / Math.Pow(1000, exponent);
                    }

                    return into.Add(scaled, Fixed[decimals]).Add(' ').Add(SiPrefixes[exponent]);
            }
        }

        /// <summary>
        /// Lo que escribe <see cref="AddFormat"/> con prefijos, como una cifra que cambia cuando cambia el texto (0.0.95):
        /// para las firmas de los paneles, que antes anotaban tres cifras significativas redondeadas al par y se quedaban
        /// atrás en los puntos medios y con los miles («12.34 K» y «12.35 K» firmaban igual). Cada tramo (entero, décimas,
        /// centésimas, cada prefijo) ocupa su propio intervalo, de modo que «12» y «12.00» no se confunden; el signo,
        /// también. Lo que no sigue esos tramos (NaN, infinitos, notación científica) devuelve el valor mismo: la firma
        /// cambia con él y el texto se recompone, sin quedarse atrasado.
        /// </summary>
        public static double Printed(double value, int decimals = 2)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return value;
            decimals = decimals < 0 ? 0 : (decimals > 6 ? 6 : decimals);
            double abs = Math.Abs(value);
            double code;
            if (abs < 1000)
            {
                if (abs >= 100 || Math.Abs(abs - Math.Round(abs)) < 1e-9)
                {
                    code = Math.Round(abs); // Un entero: el "0" lo escribe tal cual.
                }
                else
                {
                    int d = Math.Min(decimals, abs >= 10 ? 1 : decimals);
                    code = (1 + d) * 1e4 + TextComposer.Printed(abs, Fixed[d]);
                }
            }
            else
            {
                int exponent = (int)Math.Floor(Math.Log10(abs) / 3);
                if (exponent >= SiPrefixes.Length) return value;
                double scaled = abs / Math.Pow(1000, exponent);
                if (Math.Round(scaled, decimals) >= 1000 && exponent + 1 < SiPrefixes.Length)
                {
                    exponent++;
                    scaled = abs / Math.Pow(1000, exponent);
                }

                code = (10 + exponent) * 1e4 + TextComposer.Printed(scaled, Fixed[decimals]);
            }

            return value < 0 ? -code - 0.5 : code;
        }

        /// <summary>
        /// El mismo texto que <see cref="FormatRate"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.95).
        /// </summary>
        public static TextComposer AddRate(TextComposer into, double perSecond, NotationStyle style = NotationStyle.SiPrefix)
        {
            if (Math.Abs(perSecond) < 0.005) return into.Add("0/s");
            into.Add(perSecond > 0 ? '+' : '-');
            return AddFormat(into, Math.Abs(perSecond), style, 2).Add("/s");
        }

        /// <summary>
        /// El mismo texto que <see cref="FormatPercent"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.95).
        /// </summary>
        public static TextComposer AddPercent(TextComposer into, double fraction, int decimals = 0)
        {
            if (!SafeNumber.IsUsable(fraction)) return into.Add("--- %");
            return into.Add(fraction * 100, decimals >= 0 && decimals < Fixed.Length ? Fixed[decimals] : "F" + decimals).Add(" %");
        }

        private static TextComposer AddSmall(TextComposer into, double abs, int decimals)
        {
            if (abs >= 100 || Math.Abs(abs - Math.Round(abs)) < 1e-9) return into.Add(Math.Round(abs), "0");
            return into.Add(abs, Fixed[Math.Min(decimals, abs >= 10 ? 1 : decimals)]);
        }

        private static TextComposer AddScientific(TextComposer into, double abs, int decimals)
        {
            int exponent = (int)Math.Floor(Math.Log10(abs));
            double mantissa = abs / Math.Pow(10, exponent);
            if (Math.Round(mantissa, decimals) >= 10)
            {
                mantissa /= 10;
                exponent++;
            }

            return into.Add(mantissa, Fixed[decimals]).Add('E').Add((double)exponent, "0");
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
