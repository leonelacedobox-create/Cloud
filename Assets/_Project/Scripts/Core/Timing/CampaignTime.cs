using System;
using System.Globalization;

namespace Retaguardia.Core.Timing
{
    /// <summary>
    /// Instante del calendario de campaña, en segundos enteros desde D+0 00:00.
    /// Es un valor derivado del ciclo de simulación (ver <see cref="CampaignCalendar"/>);
    /// nunca se acumula por separado, de modo que no deriva con el tiempo.
    /// </summary>
    public readonly struct CampaignTime : IEquatable<CampaignTime>, IComparable<CampaignTime>
    {
        public const int SecondsPerMinute = 60;
        public const int SecondsPerHour = 3600;
        public const int SecondsPerDay = 86400;

        public CampaignTime(long totalSeconds)
        {
            if (totalSeconds < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(totalSeconds), totalSeconds, "El tiempo de campaña no puede ser negativo.");
            }

            TotalSeconds = totalSeconds;
        }

        /// <summary>Segundos de campaña transcurridos desde D+0 00:00.</summary>
        public long TotalSeconds { get; }

        /// <summary>Día de campaña (D+0, D+1, ...).</summary>
        public int Day => (int)(TotalSeconds / SecondsPerDay);

        public int SecondOfDay => (int)(TotalSeconds % SecondsPerDay);

        public int Hour => SecondOfDay / SecondsPerHour;

        public int Minute => SecondOfDay % SecondsPerHour / SecondsPerMinute;

        public int Second => SecondOfDay % SecondsPerMinute;

        /// <summary>Hora del día en fracción (0.0 a 24.0).</summary>
        public double HourOfDay => SecondOfDay / (double)SecondsPerHour;

        public double TotalHours => TotalSeconds / (double)SecondsPerHour;

        public static CampaignTime FromComponents(int day, int hour, int minute, int second = 0)
        {
            if (day < 0) throw new ArgumentOutOfRangeException(nameof(day));
            if (hour < 0 || hour > 23) throw new ArgumentOutOfRangeException(nameof(hour));
            if (minute < 0 || minute > 59) throw new ArgumentOutOfRangeException(nameof(minute));
            if (second < 0 || second > 59) throw new ArgumentOutOfRangeException(nameof(second));

            return new CampaignTime(day * (long)SecondsPerDay + hour * (long)SecondsPerHour + minute * (long)SecondsPerMinute + second);
        }

        public CampaignTime AddSeconds(long seconds)
        {
            return new CampaignTime(TotalSeconds + seconds);
        }

        /// <summary>Formato de radio: "D+0 06:00".</summary>
        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "D+{0} {1:00}:{2:00}", Day, Hour, Minute);
        }

        /// <summary>El mismo texto que <see cref="ToString"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.93).</summary>
        public Text.TextComposer AddTo(Text.TextComposer into) => into.Add("D+").Add(Day).Add(' ').Add(Hour, "00").Add(':').Add(Minute, "00");

        /// <summary>
        /// El mismo texto que <see cref="ToString"/>, escrito al final de <paramref name="sb"/> sin crear cadenas (0.0.93):
        /// la radio lo escribía con <c>string.Format</c>, que en cada parte asignaba la hora y encajonaba sus tres cifras.
        /// </summary>
        public System.Text.StringBuilder AppendTo(System.Text.StringBuilder sb)
        {
            Text.TextCompose.AppendInt(sb.Append("D+"), Day).Append(' ');
            Text.TextCompose.AppendPadded(sb, Hour, 2).Append(':');
            return Text.TextCompose.AppendPadded(sb, Minute, 2);
        }

        /// <summary>Formato compacto de grupo fecha-hora: "D+0/0600".</summary>
        public string ToCompactString()
        {
            return string.Format(CultureInfo.InvariantCulture, "D+{0}/{1:00}{2:00}", Day, Hour, Minute);
        }

        public bool Equals(CampaignTime other) => TotalSeconds == other.TotalSeconds;

        public override bool Equals(object obj) => obj is CampaignTime other && Equals(other);

        public override int GetHashCode() => TotalSeconds.GetHashCode();

        public int CompareTo(CampaignTime other) => TotalSeconds.CompareTo(other.TotalSeconds);

        public static bool operator ==(CampaignTime a, CampaignTime b) => a.TotalSeconds == b.TotalSeconds;

        public static bool operator !=(CampaignTime a, CampaignTime b) => a.TotalSeconds != b.TotalSeconds;

        public static bool operator <(CampaignTime a, CampaignTime b) => a.TotalSeconds < b.TotalSeconds;

        public static bool operator >(CampaignTime a, CampaignTime b) => a.TotalSeconds > b.TotalSeconds;

        public static bool operator <=(CampaignTime a, CampaignTime b) => a.TotalSeconds <= b.TotalSeconds;

        public static bool operator >=(CampaignTime a, CampaignTime b) => a.TotalSeconds >= b.TotalSeconds;
    }
}
