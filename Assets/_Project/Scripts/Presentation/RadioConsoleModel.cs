using System.Collections.Generic;
using Retaguardia.Core.Logging;

namespace Retaguardia.Presentation
{
    /// <summary>Línea de la consola de radio ya formateada.</summary>
    public readonly struct RadioLine
    {
        public RadioLine(long sequence, string text, Precedence precedence, LogChannel channel, int repeat)
        {
            Sequence = sequence;
            Text = text;
            Precedence = precedence;
            Channel = channel;
            Repeat = repeat;
        }

        public long Sequence { get; }

        public string Text { get; }

        public Precedence Precedence { get; }

        public LogChannel Channel { get; }

        public int Repeat { get; }
    }

    /// <summary>Filtros rápidos de la consola (ampliados en 0.0.75).</summary>
    public enum RadioFilter
    {
        All = 0,
        Priority = 1,
        Critical = 2,
    }

    /// <summary>
    /// Consola de radio: últimas N líneas del registro, de la más antigua a la más reciente.
    /// Solo reconstruye cuando el registro cambia (nuevos partes o consolidaciones) o cambia el filtro.
    /// </summary>
    public sealed class RadioConsoleModel
    {
        public const int DefaultMaxLines = 160;

        private readonly List<LogEntry> _query = new List<LogEntry>();
        private readonly List<RadioLine> _lines = new List<RadioLine>();
        private long _seenPosted = -1;
        private long _seenCoalesced = -1;
        private RadioFilter _filter = RadioFilter.All;
        private bool _dirty = true;

        private int _maxLines;

        public RadioConsoleModel(int maxLines = DefaultMaxLines)
        {
            _maxLines = maxLines < 1 ? DefaultMaxLines : maxLines;
        }

        /// <summary>Partes que retiene la consola (0.0.71: ajuste LÍNEAS EN CONSOLA, de 1 a 2000).</summary>
        public int MaxLines
        {
            get => _maxLines;
            set
            {
                int v = value < 1 ? 1 : value > 2000 ? 2000 : value;
                if (v == _maxLines) return;
                _maxLines = v;
                _dirty = true;
            }
        }

        public IReadOnlyList<RadioLine> Lines => _lines;

        /// <summary>Se incrementa cada vez que cambian las líneas.</summary>
        public int Revision { get; private set; }

        /// <summary>Parte de mayor precedencia recibido desde la última llamada a <see cref="AcknowledgeAlert"/>.</summary>
        public Precedence PendingAlert { get; private set; }

        public bool HasPendingAlert { get; private set; }

        /// <summary>Disciplina de radio (0.0.53): con alertas O o Z sin acuse, la consola atenúa el tráfico de rutina.</summary>
        public bool QuietRoutine { get; set; }

        public RadioFilter Filter
        {
            get => _filter;
            set
            {
                if (_filter == value) return;
                _filter = value;
                _dirty = true;
            }
        }

        public void AcknowledgeAlert()
        {
            HasPendingAlert = false;
            PendingAlert = Precedence.Routine;
        }

        public static LogFilter ToLogFilter(RadioFilter filter)
        {
            switch (filter)
            {
                case RadioFilter.Priority: return new LogFilter(LogChannelMask.All, Precedence.Priority);
                case RadioFilter.Critical: return LogFilter.Critical;
                default: return LogFilter.All;
            }
        }

        /// <summary>Actualiza desde el registro. Devuelve true si las líneas cambiaron.</summary>
        public bool Refresh(MilitaryLog log)
        {
            if (!_dirty && log.TotalPosted == _seenPosted && log.TotalCoalesced == _seenCoalesced)
            {
                return false;
            }

            long newestBefore = _lines.Count > 0 ? _lines[_lines.Count - 1].Sequence : 0;
            _dirty = false;
            _seenPosted = log.TotalPosted;
            _seenCoalesced = log.TotalCoalesced;
            _query.Clear();
            log.Query(ToLogFilter(_filter), _query, MaxLines);
            _lines.Clear();
            for (int i = _query.Count - 1; i >= 0; i--)
            {
                LogEntry e = _query[i];
                _lines.Add(new RadioLine(e.Sequence, RadioFormatter.Format(e), e.Precedence, e.Channel, e.Repeat));
                if (e.Sequence > newestBefore && e.Precedence >= Precedence.Priority && (!HasPendingAlert || e.Precedence > PendingAlert))
                {
                    HasPendingAlert = true;
                    PendingAlert = e.Precedence;
                }
            }

            Revision++;
            return true;
        }
    }
}
