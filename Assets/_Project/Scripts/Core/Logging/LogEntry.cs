using Retaguardia.Core.Timing;

namespace Retaguardia.Core.Logging
{
    /// <summary>
    /// Parte de radio registrado. Valor inmutable; los partes repetidos consecutivos se
    /// consolidan incrementando <see cref="Repeat"/> en lugar de duplicar líneas.
    /// </summary>
    public readonly struct LogEntry
    {
        public LogEntry(long sequence, long tick, CampaignTime time, LogChannel channel, Precedence precedence,
            string origin, string message, int repeat)
        {
            Sequence = sequence;
            Tick = tick;
            Time = time;
            Channel = channel;
            Precedence = precedence;
            Origin = origin;
            Message = message;
            Repeat = repeat;
        }

        /// <summary>Número de serie único y creciente del parte (desde 1).</summary>
        public long Sequence { get; }

        /// <summary>Ciclo de la última emisión.</summary>
        public long Tick { get; }

        /// <summary>Hora de campaña de la última emisión.</summary>
        public CampaignTime Time { get; }

        public LogChannel Channel { get; }

        public Precedence Precedence { get; }

        /// <summary>Indicativo de quien emite (p. ej. "NÚCLEO", "CENTRO DE OPERACIONES").</summary>
        public string Origin { get; }

        /// <summary>Texto normalizado: mayúsculas y punto final.</summary>
        public string Message { get; }

        /// <summary>Número de emisiones consolidadas en este parte (mínimo 1).</summary>
        public int Repeat { get; }

        public bool IsValid => Sequence > 0;

        internal LogEntry WithRepeat(int repeat, long tick, CampaignTime time)
        {
            return new LogEntry(Sequence, tick, time, Channel, Precedence, Origin, Message, repeat);
        }

        public override string ToString()
        {
            return RadioFormatter.Format(this);
        }
    }
}
