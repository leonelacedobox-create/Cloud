namespace Retaguardia.Core.Logging
{
    /// <summary>Criterio de selección de partes por red y precedencia mínima.</summary>
    public readonly struct LogFilter
    {
        public static readonly LogFilter All = new LogFilter(LogChannelMask.All, Precedence.Routine);

        /// <summary>Solo tráfico INMEDIATO y FLASH, en cualquier red.</summary>
        public static readonly LogFilter Critical = new LogFilter(LogChannelMask.All, Precedence.Immediate);

        public LogFilter(LogChannelMask channels, Precedence minimumPrecedence)
        {
            Channels = channels;
            MinimumPrecedence = minimumPrecedence;
        }

        public LogChannelMask Channels { get; }

        public Precedence MinimumPrecedence { get; }

        public static LogFilter ForChannel(LogChannel channel, Precedence minimumPrecedence = Precedence.Routine)
        {
            return new LogFilter(channel.ToMask(), minimumPrecedence);
        }

        public bool Matches(in LogEntry entry)
        {
            return entry.Precedence >= MinimumPrecedence && (Channels & entry.Channel.ToMask()) != 0;
        }
    }
}
