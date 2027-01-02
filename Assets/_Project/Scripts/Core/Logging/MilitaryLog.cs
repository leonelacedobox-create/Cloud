using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Text;
using Retaguardia.Core.Timing;

namespace Retaguardia.Core.Logging
{
    /// <summary>
    /// Registro militar de eventos: memoria circular de partes de radio con sello de
    /// ciclo y hora de campaña, consolidación de repeticiones, filtrado por red y
    /// precedencia, estadísticas y difusión a destinos (<see cref="ILogSink"/>).
    ///
    /// Normas de redacción aplicadas automáticamente: una sola línea, mayúsculas, sin
    /// signos de exclamación y con punto final. La memoria es acotada (no crece en
    /// sesiones largas); los partes más antiguos se descartan al llenarse.
    ///
    /// No es seguro para hilos: se usa siempre desde el hilo principal.
    /// </summary>
    public sealed class MilitaryLog
    {
        public const int MinCapacity = 16;
        public const int MaxCapacity = 1000000;

        private readonly LogEntry[] _buffer;
        private readonly List<ILogSink> _sinks = new List<ILogSink>();
        private readonly Queue<LogEntry> _pendingDispatch = new Queue<LogEntry>();
        private readonly long[] _postedByPrecedence = new long[LogLabels.PrecedenceCount];
        private readonly long[] _postedByChannel = new long[LogLabels.ChannelCount];
        private readonly StringBuilder _normalizeBuilder = new StringBuilder(128);
        private ISimulationClock _clock;
        private int _head;
        private int _count;
        private long _nextSequence = 1;
        private bool _dispatching;

        public MilitaryLog(int capacity, long coalesceWindowTicks)
        {
            Guard.InRange(capacity, MinCapacity, MaxCapacity, nameof(capacity));
            Guard.NonNegative(coalesceWindowTicks, nameof(coalesceWindowTicks));
            _buffer = new LogEntry[capacity];
            CoalesceWindowTicks = coalesceWindowTicks;
        }

        /// <summary>Partes retenidos actualmente (como máximo <see cref="Capacity"/>).</summary>
        public int Count => _count;

        public int Capacity => _buffer.Length;

        /// <summary>
        /// Ventana en ciclos para consolidar un parte idéntico al último registrado.
        /// 0 desactiva la consolidación.
        /// </summary>
        public long CoalesceWindowTicks { get; }

        /// <summary>Emisiones aceptadas en total (incluidas las consolidadas).</summary>
        public long TotalPosted { get; private set; }

        /// <summary>Emisiones absorbidas por consolidación.</summary>
        public long TotalCoalesced { get; private set; }

        /// <summary>Partes expulsados de la memoria circular por falta de capacidad.</summary>
        public long TotalEvicted { get; private set; }

        /// <summary>Excepciones lanzadas por destinos (ignoradas para no detener la simulación).</summary>
        public long SinkFailures { get; private set; }

        public Exception LastSinkException { get; private set; }

        /// <summary>Último parte registrado (o un valor no válido si el registro está vacío).</summary>
        public LogEntry Latest => _count == 0 ? default : _buffer[PhysicalIndex(_count - 1)];

        /// <summary>Parte por posición lógica: 0 es el más antiguo retenido.</summary>
        public LogEntry this[int index]
        {
            get
            {
                if (index < 0 || index >= _count)
                {
                    throw new ArgumentOutOfRangeException(nameof(index));
                }

                return _buffer[PhysicalIndex(index)];
            }
        }

        /// <summary>Asocia el reloj que sella los partes. Sin reloj, se sella con ciclo 0 y D+0 00:00.</summary>
        /// <summary>
        /// Parte retenido con ese número de secuencia (búsqueda binaria: la secuencia crece con el índice).
        /// Falso si nunca existió o ya salió del registro.
        /// </summary>
        public bool TryFind(long sequence, out LogEntry entry)
        {
            int lo = 0, hi = _count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                LogEntry e = _buffer[PhysicalIndex(mid)];
                if (e.Sequence == sequence)
                {
                    entry = e;
                    return true;
                }

                if (e.Sequence < sequence) lo = mid + 1;
                else hi = mid - 1;
            }

            entry = default;
            return false;
        }

        public void AttachClock(ISimulationClock clock)
        {
            _clock = clock;
        }

        public void AddSink(ILogSink sink)
        {
            Guard.NotNull(sink, nameof(sink));
            if (!_sinks.Contains(sink))
            {
                _sinks.Add(sink);
            }
        }

        public bool RemoveSink(ILogSink sink)
        {
            return _sinks.Remove(sink);
        }

        public int SinkCount => _sinks.Count;

        public LogEntry Post(LogChannel channel, Precedence precedence, string origin, string message)
        {
            if (!channel.IsDefined())
            {
                throw new ArgumentOutOfRangeException(nameof(channel), channel, "Red no definida.");
            }

            if (!precedence.IsDefined())
            {
                throw new ArgumentOutOfRangeException(nameof(precedence), precedence, "Precedencia no definida.");
            }

            string normalizedMessage = NormalizeMessage(message);
            string normalizedOrigin = NormalizeOrigin(origin);
            long tick = _clock != null ? _clock.CurrentTick : 0;
            CampaignTime time = _clock != null ? _clock.CurrentTime : default;

            TotalPosted++;
            _postedByPrecedence[(int)precedence]++;
            _postedByChannel[(int)channel]++;

            LogEntry entry;
            if (TryCoalesce(channel, precedence, normalizedOrigin, normalizedMessage, tick, time, out entry))
            {
                TotalCoalesced++;
            }
            else
            {
                entry = new LogEntry(_nextSequence++, tick, time, channel, precedence, normalizedOrigin, normalizedMessage, 1);
                Append(entry);
            }

            Dispatch(entry);
            return entry;
        }

        /// <summary>
        /// Da el parte compuesto en <paramref name="message"/> (0.0.95). Si ya está en estilo de radio, se le pone aquí el
        /// punto final que le pondría la normalización, y el parte se publica con una sola cadena, la suya; si no, sigue el
        /// camino de siempre. El parte es el mismo que con el texto como cadena. El búfer se queda con el punto.
        /// </summary>
        public LogEntry Post(LogChannel channel, Precedence precedence, string origin, TextComposer message)
        {
            Guard.NotNull(message, nameof(message));
            if (message.Length > 0 && IsNormalized(message.AsSpan()))
            {
                char last = message[message.Length - 1];
                if (last != '.' && last != '?' && last != ':') message.Add('.');
            }

            return Post(channel, precedence, origin, message.ToString());
        }

        public LogEntry Routine(LogChannel channel, string origin, string message)
        {
            return Post(channel, Precedence.Routine, origin, message);
        }

        public LogEntry Priority(LogChannel channel, string origin, string message)
        {
            return Post(channel, Precedence.Priority, origin, message);
        }

        public LogEntry Immediate(LogChannel channel, string origin, string message)
        {
            return Post(channel, Precedence.Immediate, origin, message);
        }

        public LogEntry Flash(LogChannel channel, string origin, string message)
        {
            return Post(channel, Precedence.Flash, origin, message);
        }

        /// <summary>
        /// Copia en <paramref name="results"/> los partes que cumplen el filtro, del más
        /// reciente al más antiguo, hasta <paramref name="maxResults"/>. Devuelve cuántos copió.
        /// </summary>
        public int Query(in LogFilter filter, List<LogEntry> results, int maxResults = int.MaxValue)
        {
            Guard.NotNull(results, nameof(results));
            int added = 0;
            for (int i = _count - 1; i >= 0 && added < maxResults; i--)
            {
                LogEntry entry = _buffer[PhysicalIndex(i)];
                if (filter.Matches(entry))
                {
                    results.Add(entry);
                    added++;
                }
            }

            return added;
        }

        /// <summary>Número de partes retenidos que cumplen el filtro.</summary>
        /// <summary>
        /// Parte más reciente cuyo texto contiene el fragmento (comparación ordinal tras normalizar
        /// a mayúsculas). Devuelve un parte no válido si no hay coincidencia.
        /// </summary>
        public LogEntry FindLatestContaining(string fragment)
        {
            if (string.IsNullOrEmpty(fragment) || _count == 0)
            {
                return default;
            }

            string needle = fragment.ToUpperInvariant();
            for (int i = _count - 1; i >= 0; i--)
            {
                LogEntry entry = _buffer[PhysicalIndex(i)];
                if (entry.Message != null && entry.Message.IndexOf(needle, StringComparison.Ordinal) >= 0)
                {
                    return entry;
                }
            }

            return default;
        }

        /// <summary>
        /// Restaura partes históricos (carga de partida) conservando sello, secuencia y repeticiones.
        /// No se envían a los destinos. Los partes deben venir en orden cronológico.
        /// </summary>
        public void RestoreHistory(IReadOnlyList<LogEntry> entries)
        {
            Guard.NotNull(entries, nameof(entries));
            for (int i = 0; i < entries.Count; i++)
            {
                Append(entries[i]);
                if (entries[i].Sequence >= _nextSequence)
                {
                    _nextSequence = entries[i].Sequence + 1;
                }
            }
        }

        /// <summary>Copia los últimos <paramref name="max"/> partes retenidos, del más antiguo al más reciente.</summary>
        public List<LogEntry> ExportHistory(int max)
        {
            int take = Math.Min(Math.Max(0, max), _count);
            var list = new List<LogEntry>(take);
            for (int i = _count - take; i < _count; i++)
            {
                list.Add(_buffer[PhysicalIndex(i)]);
            }

            return list;
        }

        /// <summary>
        /// Umbral mínimo de precedencia para despachar a destinos (consola, transcripción). Por
        /// debajo, los partes quedan solo en memoria. Se usa al recuperar progreso fuera de línea.
        /// </summary>
        public Precedence SinkThreshold { get; set; } = Precedence.Routine;

        public int CountMatching(in LogFilter filter)
        {
            int matches = 0;
            for (int i = 0; i < _count; i++)
            {
                if (filter.Matches(_buffer[PhysicalIndex(i)]))
                {
                    matches++;
                }
            }

            return matches;
        }

        /// <summary>Emisiones totales con la precedencia indicada (no se ve afectado por la memoria circular).</summary>
        public long PostedWith(Precedence precedence)
        {
            return _postedByPrecedence[(int)precedence];
        }

        /// <summary>Emisiones totales por la red indicada.</summary>
        public long PostedOn(LogChannel channel)
        {
            return _postedByChannel[(int)channel];
        }

        /// <summary>Vacía la memoria de partes. Las estadísticas acumuladas se conservan.</summary>
        public void Clear()
        {
            Array.Clear(_buffer, 0, _buffer.Length);
            _head = 0;
            _count = 0;
        }

        private bool TryCoalesce(LogChannel channel, Precedence precedence, string origin, string message,
            long tick, CampaignTime time, out LogEntry entry)
        {
            entry = default;
            if (CoalesceWindowTicks <= 0 || _count == 0)
            {
                return false;
            }

            int lastIndex = PhysicalIndex(_count - 1);
            LogEntry last = _buffer[lastIndex];
            if (last.Channel != channel
                || last.Precedence != precedence
                || tick - last.Tick > CoalesceWindowTicks
                || !string.Equals(last.Message, message, StringComparison.Ordinal)
                || !string.Equals(last.Origin, origin, StringComparison.Ordinal))
            {
                return false;
            }

            entry = last.WithRepeat(last.Repeat + 1, tick, time);
            _buffer[lastIndex] = entry;
            return true;
        }

        private void Append(in LogEntry entry)
        {
            _buffer[_head] = entry;
            _head = (_head + 1) % _buffer.Length;
            if (_count < _buffer.Length)
            {
                _count++;
            }
            else
            {
                TotalEvicted++;
            }
        }

        private void Dispatch(in LogEntry entry)
        {
            if (_sinks.Count == 0 || entry.Precedence < SinkThreshold)
            {
                return;
            }

            // Un destino que emite partes mientras se le notifica no provoca recursión:
            // la emisión anidada se encola y se difunde al terminar la actual.
            _pendingDispatch.Enqueue(entry);
            if (_dispatching)
            {
                return;
            }

            _dispatching = true;
            try
            {
                while (_pendingDispatch.Count > 0)
                {
                    LogEntry next = _pendingDispatch.Dequeue();
                    for (int i = 0; i < _sinks.Count; i++)
                    {
                        try
                        {
                            _sinks[i].Write(next);
                        }
                        catch (Exception ex)
                        {
                            SinkFailures++;
                            LastSinkException = ex;
                        }
                    }
                }
            }
            finally
            {
                _dispatching = false;
            }
        }

        private int PhysicalIndex(int logicalIndex)
        {
            int start = _count < _buffer.Length ? 0 : _head;
            return (start + logicalIndex) % _buffer.Length;
        }

        private string NormalizeMessage(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                throw new ArgumentException("Un parte de radio no puede estar vacío.", nameof(message));
            }

            // 0.0.95: el parte ya redactado en estilo de radio queda igual al normalizarlo; se usa sin copiarlo.
            string text = IsNormalized(message) ? message : Collapse(message, stripExclamations: true).ToUpperInvariant();
            if (text.Length == 0)
            {
                throw new ArgumentException("Un parte de radio no puede estar vacío.", nameof(message));
            }

            char last = text[text.Length - 1];
            if (last != '.' && last != '?' && last != ':')
            {
                text += ".";
            }

            return text;
        }

        private string NormalizeOrigin(string origin)
        {
            if (string.IsNullOrWhiteSpace(origin))
            {
                return Callsigns.Command;
            }

            if (IsNormalized(origin)) return origin;
            string text = Collapse(origin, stripExclamations: true).ToUpperInvariant();
            return text.Length == 0 ? Callsigns.Command : text;
        }

        /// <summary>
        /// Texto que <see cref="Collapse"/> (sin '!' ni '¡') y <c>ToUpperInvariant</c> dejarían igual (0.0.95): una línea
        /// sin espacios en los extremos ni seguidos, cuyos blancos son espacios, sin '!' ni '¡' y en mayúsculas. Ante un par
        /// sustituto responde que no: esos caracteres siguen el camino completo.
        /// </summary>
        private static bool IsNormalized(ReadOnlySpan<char> text)
        {
            bool space = true;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '!' || c == '¡' || char.IsSurrogate(c)) return false;
                if (char.IsWhiteSpace(c) || char.IsControl(c))
                {
                    if (c != ' ' || space) return false;
                    space = true;
                    continue;
                }

                if (char.ToUpperInvariant(c) != c) return false;
                space = false;
            }

            return !space;
        }

        /// <summary>Una sola línea: espacios y saltos colapsados; sin '!' ni '¡' si se indica.</summary>
        private string Collapse(string text, bool stripExclamations)
        {
            StringBuilder sb = _normalizeBuilder;
            sb.Clear();
            bool pendingSpace = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (stripExclamations && (c == '!' || c == '¡'))
                {
                    continue;
                }

                if (char.IsWhiteSpace(c) || char.IsControl(c))
                {
                    pendingSpace = sb.Length > 0;
                    continue;
                }

                if (pendingSpace)
                {
                    sb.Append(' ');
                    pendingSpace = false;
                }

                sb.Append(c);
            }

            return sb.ToString();
        }
    }
}
