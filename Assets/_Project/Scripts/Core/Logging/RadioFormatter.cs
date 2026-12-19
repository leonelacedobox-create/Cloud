using System.Globalization;
using System.Text;

namespace Retaguardia.Core.Logging
{
    /// <summary>
    /// Formato de teletipo para partes de radio, en columnas fijas:
    /// <code>D+0 06:00 R RUTINA      MANDO        MANDO RETAGUARDIA: INICIO DE OPERACIONES.</code>
    /// Las repeticiones consolidadas se anotan al final como " [x3]".
    /// </summary>
    public static class RadioFormatter
    {
        [System.ThreadStatic]
        private static StringBuilder _cachedBuilder;

        public static string Format(in LogEntry entry)
        {
            StringBuilder sb = _cachedBuilder ?? (_cachedBuilder = new StringBuilder(160));
            sb.Clear();
            Append(entry, sb);
            return sb.ToString();
        }

        public static void Append(in LogEntry entry, StringBuilder sb)
        {
            sb.Append(entry.Time.ToString());
            sb.Append(' ');
            sb.Append(entry.Precedence.ToProsign());
            sb.Append(' ');
            AppendPadded(sb, entry.Precedence.ToLabel(), LogLabels.PrecedenceLabelWidth);
            sb.Append(' ');
            AppendPadded(sb, entry.Channel.ToLabel(), LogLabels.ChannelLabelWidth);
            sb.Append(' ');
            sb.Append(entry.Origin);
            sb.Append(": ");
            sb.Append(entry.Message);
            if (entry.Repeat > 1)
            {
                sb.Append(" [x");
                sb.Append(entry.Repeat.ToString(CultureInfo.InvariantCulture));
                sb.Append(']');
            }
        }

        /// <summary>Cabecera de transcripción con versión y columnas.</summary>
        public static string TranscriptHeader(string sessionLabel)
        {
            return "== " + GameVersion.Label + " // TRANSCRIPCIÓN DE RADIO // " + sessionLabel + " ==";
        }

        private static void AppendPadded(StringBuilder sb, string text, int width)
        {
            sb.Append(text);
            for (int i = text.Length; i < width; i++)
            {
                sb.Append(' ');
            }
        }
    }
}
