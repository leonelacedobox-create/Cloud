using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Timing;

namespace Retaguardia.Presentation
{
    /// <summary>Línea de la consola de radio ya formateada.</summary>
    public readonly struct RadioLine
    {
        public RadioLine(long sequence, string text, Precedence precedence, LogChannel channel, int repeat)
            : this(sequence, text, text, precedence, channel, repeat, false, default, string.Empty)
        {
        }

        public RadioLine(long sequence, string text, string display, Precedence precedence, LogChannel channel, int repeat, bool noted,
            CampaignTime time, string origin)
        {
            Sequence = sequence;
            Text = text;
            Display = display ?? text;
            Precedence = precedence;
            Channel = channel;
            Repeat = repeat;
            Noted = noted;
            Time = time;
            Origin = origin ?? string.Empty;
        }

        public long Sequence { get; }

        /// <summary>Texto de radio tal cual (transcripción).</summary>
        public string Text { get; }

        /// <summary>Texto para la pantalla: con las coincidencias de la búsqueda marcadas si procede (0.0.73).</summary>
        public string Display { get; }

        public Precedence Precedence { get; }

        public LogChannel Channel { get; }

        public int Repeat { get; }

        /// <summary>El parte consta en el libro de guardia (0.0.73).</summary>
        public bool Noted { get; }

        public CampaignTime Time { get; }

        public string Origin { get; }
    }

    /// <summary>Filtros rápidos de la consola por precedencia.</summary>
    public enum RadioFilter
    {
        All = 0,
        Priority = 1,
        Critical = 2,
    }

    /// <summary>
    /// Consola de radio: últimas N líneas del registro, de la más antigua a la más reciente.
    /// Solo reconstruye cuando el registro cambia (nuevos partes o consolidaciones), cambia un filtro o cambia el libro.
    /// Desde 0.0.73: filtro por red, búsqueda sin acentos con frases y exclusiones, filtro de origen, parte seleccionado
    /// con su detalle, partes sin leer mientras el operador revisa atrás y modo LIBRO DE GUARDIA. Las líneas ya formateadas
    /// se reutilizan de una reconstrucción a la siguiente.
    /// </summary>
    public sealed class RadioConsoleModel
    {
        public const int DefaultMaxLines = 160;

        /// <summary>Marca de las coincidencias en la pantalla (texto enriquecido de UI Toolkit).</summary>
        public const string MarkOpen = "<mark=#D9A44150>";

        public const string MarkClose = "</mark>";

        private struct Cached
        {
            public int Repeat;
            public string Text;
            public int MarkRevision;
            public string Display;
        }

        /// <summary>Parte del registro que pasa precedencia, búsqueda y origen: el índice no depende de las redes visibles.</summary>
        private struct Hit
        {
            public long Sequence;
            public LogChannel Channel;
        }

        private readonly List<LogEntry> _query = new List<LogEntry>();
        private readonly List<Hit> _index = new List<Hit>();
        private readonly int[] _indexHits = new int[LogLabels.ChannelCount];
        private int _indexHead;
        private long _indexedThrough;
        private int _indexRevision = -1;
        private int _predicateRevision;
        private readonly List<RadioLine> _lines = new List<RadioLine>();
        private readonly List<RadioLine> _book = new List<RadioLine>();
        private readonly List<int> _bookPick = new List<int>();
        private readonly int[] _channelHits = new int[LogLabels.ChannelCount];
        private Dictionary<long, Cached> _cache = new Dictionary<long, Cached>();
        private Dictionary<long, Cached> _nextCache = new Dictionary<long, Cached>();
        private MilitaryLog _log;
        private WatchBook _watch;
        private long _seenPosted = -1;
        private long _seenCoalesced = -1;
        private int _seenBook = -1;
        private long _alertScan;
        private long _newestMatched;
        private long _readThrough;
        private RadioFilter _filter = RadioFilter.All;
        private LogChannelMask _channels = LogChannelMask.All;
        private RadioSearch _search = RadioSearch.None;
        private string _origin = string.Empty;
        private bool _highlight = true;
        private bool _bookMode;
        private bool _dirty = true;
        private int _markRevision;
        private int _filterRevision;
        private int _summaryRevision = -1;
        private string _summary = string.Empty;
        private int _maxLines;
        private long _selected;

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

        /// <summary>Se incrementa cada vez que cambian las líneas, la selección o el libro.</summary>
        public int Revision { get; private set; }

        /// <summary>Parte de mayor precedencia recibido desde la última llamada a <see cref="AcknowledgeAlert"/>, en cualquier red y con cualquier filtro.</summary>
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
                _predicateRevision++;
                Changed();
            }
        }

        // ------------------------------------------------------------------ Redes

        /// <summary>Redes que muestra la consola (0.0.73: ajustes RED DE … de la sección RADIO).</summary>
        public LogChannelMask Channels
        {
            get => _channels;
            set
            {
                LogChannelMask v = value & LogChannelMask.All;
                if (v == LogChannelMask.None) v = LogChannelMask.All;
                if (v == _channels) return;
                _channels = v;
                Changed();
            }
        }

        public bool Shows(LogChannel channel) => (_channels & channel.ToMask()) != 0;

        /// <summary>Muestra u oculta una red. La última red visible no se oculta.</summary>
        public LogChannelMask ToggleChannel(LogChannel channel)
        {
            LogChannelMask next = _channels ^ channel.ToMask();
            if (next != LogChannelMask.None) Channels = next;
            return _channels;
        }

        /// <summary>Solo esa red; si ya era la única, todas.</summary>
        public LogChannelMask SoloChannel(LogChannel channel)
        {
            Channels = _channels == channel.ToMask() ? LogChannelMask.All : channel.ToMask();
            return _channels;
        }

        /// <summary>Partes retenidos de una red que pasan los demás filtros (precedencia, búsqueda, origen).</summary>
        public int ChannelHits(LogChannel channel) => _channelHits[(int)channel];

        // ------------------------------------------------------------------ Búsqueda y origen

        public RadioSearch Query => _search;

        /// <summary>Texto de la búsqueda (vacío sin búsqueda).</summary>
        public string Search
        {
            get => _search.Text;
            set
            {
                RadioSearch next = RadioSearch.Parse(value);
                if (next.Text == _search.Text) return;
                _search = next;
                _markRevision++;
                _predicateRevision++;
                Changed();
            }
        }

        /// <summary>Resalta las coincidencias de la búsqueda (ajuste RESALTAR COINCIDENCIAS).</summary>
        public bool Highlight
        {
            get => _highlight;
            set
            {
                if (_highlight == value) return;
                _highlight = value;
                _markRevision++;
                _dirty = true;
            }
        }

        /// <summary>Solo los partes de este origen (vacío: todos).</summary>
        public string Origin
        {
            get => _origin;
            set
            {
                string v = value ?? string.Empty;
                if (v == _origin) return;
                _origin = v;
                _predicateRevision++;
                Changed();
            }
        }

        /// <summary>Hay algún filtro aparte del reglamento (todas las redes, todos los partes, sin búsqueda ni origen).</summary>
        public bool Filtered => _filter != RadioFilter.All || _channels != LogChannelMask.All || !_search.IsEmpty || _origin.Length > 0;

        /// <summary>Quita búsqueda, origen y filtro de redes; la precedencia queda como esté.</summary>
        public void ClearFilters()
        {
            Search = string.Empty;
            Origin = string.Empty;
            Channels = LogChannelMask.All;
        }

        /// <summary>Resumen de los filtros en vigor ("REDES: COMBATE · BUSCAR: CONVOY"), vacío sin filtros.</summary>
        public string FilterSummary
        {
            get
            {
                if (_summaryRevision == _filterRevision) return _summary;
                _summaryRevision = _filterRevision;
                var parts = new List<string>(4);
                if (_filter == RadioFilter.Priority) parts.Add("PRIORIDAD Y SUPERIOR");
                else if (_filter == RadioFilter.Critical) parts.Add("INMEDIATO Y FLASH");
                if (_channels != LogChannelMask.All)
                {
                    var nets = new List<string>(LogLabels.ChannelCount);
                    for (int c = 0; c < LogLabels.ChannelCount; c++)
                        if (Shows((LogChannel)c)) nets.Add(((LogChannel)c).ToLabel());
                    parts.Add("REDES: " + string.Join(", ", nets));
                }

                if (!_search.IsEmpty) parts.Add("BUSCAR: " + _search.Text.ToUpperInvariant());
                if (_origin.Length > 0) parts.Add("ORIGEN: " + _origin);
                _summary = string.Join(" · ", parts);
                return _summary;
            }
        }

        // ------------------------------------------------------------------ Totales

        /// <summary>Partes en el registro de radio (o en el libro, en modo libro).</summary>
        public int Retained { get; private set; }

        /// <summary>Partes que pasan todos los filtros (la consola muestra los <see cref="MaxLines"/> más recientes).</summary>
        public int Matched { get; private set; }

        /// <summary>Partes que pasan los filtros, llegados después del último que el operador tenía a la vista.</summary>
        public int Unread { get; private set; }

        /// <summary>El operador sigue el último parte: lo que llega queda leído.</summary>
        public void MarkAllRead()
        {
            if (_newestMatched > _readThrough) _readThrough = _newestMatched;
            Unread = 0;
        }

        // ------------------------------------------------------------------ Libro de guardia

        /// <summary>La consola muestra el libro de guardia en vez del tráfico en vivo.</summary>
        public bool BookMode
        {
            get => _bookMode;
            set
            {
                if (_bookMode == value) return;
                _bookMode = value;
                Changed();
            }
        }

        /// <summary>Anotaciones del libro, de la más antigua a la más reciente, sin filtrar.</summary>
        public IReadOnlyList<RadioLine> Book => _book;

        public int BookCount => _book.Count;

        /// <summary>Se incrementa cada vez que se rehacen las anotaciones del libro.</summary>
        public int BookRevision { get; private set; }

        public bool IsNoted(long sequence) => _watch != null && _watch.Contains(sequence);

        // ------------------------------------------------------------------ Selección

        public long Selected => _selected;

        public bool HasSelection => _selected > 0;

        public RadioLine SelectedLine { get; private set; }

        /// <summary>"PARTE 1234 · D+1 06:15:30 · RED DE COMBATE · INMEDIATO · ORIGEN …".</summary>
        public string SelectedDetail { get; private set; } = string.Empty;

        /// <summary>El parte seleccionado sigue en el registro de radio.</summary>
        public bool SelectedInLog { get; private set; }

        /// <summary>Lo que respondería el libro a ANOTAR (AlreadyNoted si ya consta).</summary>
        public WatchResult SelectedNote { get; private set; } = WatchResult.Unknown;

        public void Select(long sequence)
        {
            _selected = sequence > 0 ? sequence : 0;
            UpdateSelection();
            Revision++;
        }

        public void ClearSelection() => Select(0);

        /// <summary>Solo el origen del parte seleccionado; si ya era ese, todos.</summary>
        public void FilterSelectedOrigin()
        {
            if (!HasSelection) return;
            Origin = Origin == SelectedLine.Origin ? string.Empty : SelectedLine.Origin;
        }

        /// <summary>ANOTAR EN LIBRO el parte seleccionado. Devuelve la orden encolada o null si el libro no lo admitiría.</summary>
        public NoteLogEntryCommand NoteSelected(GameManager game)
        {
            if (game == null || !HasSelection || SelectedNote != WatchResult.Ok) return null;
            var command = new NoteLogEntryCommand(_selected);
            game.Enqueue(command);
            NotesIssued++;
            return command;
        }

        /// <summary>Anotaciones cursadas desde esta consola (la instrucción inicial las observa).</summary>
        public int NotesIssued { get; private set; }

        /// <summary>RETIRAR DEL LIBRO el parte seleccionado.</summary>
        public StrikeWatchNoteCommand StrikeSelected(GameManager game)
        {
            if (game == null || !HasSelection || SelectedNote != WatchResult.AlreadyNoted) return null;
            var command = new StrikeWatchNoteCommand(_selected);
            game.Enqueue(command);
            return command;
        }

        /// <summary>CERRAR LIBRO: retira todas las anotaciones.</summary>
        public static ClearWatchBookCommand ClearBook(GameManager game)
        {
            if (game == null || game.Context.WatchBook.Count == 0) return null;
            var command = new ClearWatchBookCommand();
            game.Enqueue(command);
            return command;
        }

        // ------------------------------------------------------------------ Alertas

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

        private static Precedence Floor(RadioFilter filter) =>
            filter == RadioFilter.Critical ? Precedence.Immediate : filter == RadioFilter.Priority ? Precedence.Priority : Precedence.Routine;

        // ------------------------------------------------------------------ Reconstrucción

        /// <summary>Actualiza desde el registro (y el libro de guardia, si se da). Devuelve true si las líneas cambiaron.</summary>
        public bool Refresh(MilitaryLog log, WatchBook book = null)
        {
            if (log == null) return false;
            if (!ReferenceEquals(log, _log))
            {
                // Registro nuevo (campaña nueva tras el repliegue): las secuencias vuelven a empezar.
                _log = log;
                _alertScan = 0;
                _readThrough = 0;
                _newestMatched = 0;
                _selected = 0;
                _cache.Clear();
                _indexRevision = -1;
                _dirty = true;
            }

            bool bookChanged = book != null && (!ReferenceEquals(book, _watch) || book.Revision != _seenBook);
            if (!_dirty && !bookChanged && log.TotalPosted == _seenPosted && log.TotalCoalesced == _seenCoalesced) return false;
            _dirty = false;
            _seenPosted = log.TotalPosted;
            _seenCoalesced = log.TotalCoalesced;
            if (bookChanged)
            {
                _watch = book;
                _seenBook = book.Revision;
                RebuildBook();
            }

            ScanAlerts(log);
            if (_bookMode) BuildFromBook();
            else BuildFromLog(log);
            UpdateSelection();
            Revision++;
            return true;
        }

        private void Changed()
        {
            _dirty = true;
            _filterRevision++;
        }

        private void ScanAlerts(MilitaryLog log)
        {
            long newest = _alertScan;
            for (int i = log.Count - 1; i >= 0; i--)
            {
                LogEntry e = log[i];
                if (e.Sequence <= _alertScan) break;
                if (e.Sequence > newest) newest = e.Sequence;
                if (e.Precedence >= Precedence.Priority && (!HasPendingAlert || e.Precedence > PendingAlert))
                {
                    HasPendingAlert = true;
                    PendingAlert = e.Precedence;
                }
            }

            _alertScan = newest;
        }

        private bool Passes(long sequence, Precedence precedence, string origin, string message, Precedence floor)
        {
            if (precedence < floor) return false;
            if (_origin.Length > 0 && !string.Equals(origin, _origin, StringComparison.Ordinal)) return false;
            return _search.IsEmpty || _search.Matches(sequence, origin, message);
        }

        /// <summary>
        /// Recorre el índice de lo más reciente a lo más antiguo: cuentas por red, partes sin leer y las últimas
        /// <see cref="MaxLines"/> líneas de las redes visibles. Un parte nuevo cuesta su propia línea, no un barrido del registro.
        /// </summary>
        private void BuildFromLog(MilitaryLog log)
        {
            SyncIndex(log);
            Array.Copy(_indexHits, _channelHits, _channelHits.Length);
            int matched = 0, unread = 0;
            for (int c = 0; c < _channelHits.Length; c++)
                if (Shows((LogChannel)c)) matched += _channelHits[c];
            long newest = 0;
            _query.Clear();
            for (int i = _index.Count - 1; i >= _indexHead; i--)
            {
                Hit h = _index[i];
                if (!Shows(h.Channel)) continue;
                if (newest == 0) newest = h.Sequence;
                bool fresh = h.Sequence > _readThrough;
                if (fresh) unread++;
                if (_query.Count < _maxLines)
                {
                    if (log.TryFind(h.Sequence, out LogEntry e)) _query.Add(e);
                }
                else if (!fresh)
                {
                    break;
                }
            }

            Retained = log.Count;
            Matched = matched;
            Unread = unread;
            _newestMatched = newest;
            _lines.Clear();
            for (int i = _query.Count - 1; i >= 0; i--)
            {
                LogEntry e = _query[i];
                _lines.Add(Line(e, IsNoted(e.Sequence)));
            }

            SwapCache();
        }

        /// <summary>
        /// Pone el índice al día: se rehace entero solo al cambiar precedencia, búsqueda u origen; si no, descuenta los partes
        /// que salieron del registro circular y examina solo los llegados. Agrupar un parte repetido no cambia su texto.
        /// </summary>
        private void SyncIndex(MilitaryLog log)
        {
            if (_indexRevision != _predicateRevision)
            {
                _indexRevision = _predicateRevision;
                _index.Clear();
                _indexHead = 0;
                _indexedThrough = 0;
                Array.Clear(_indexHits, 0, _indexHits.Length);
            }

            long oldest = log.Count > 0 ? log[0].Sequence : long.MaxValue;
            while (_indexHead < _index.Count && _index[_indexHead].Sequence < oldest)
            {
                _indexHits[(int)_index[_indexHead].Channel]--;
                _indexHead++;
            }

            if (_indexHead == _index.Count)
            {
                _index.Clear();
                _indexHead = 0;
            }
            else if (_indexHead >= 256 && _indexHead * 2 >= _index.Count)
            {
                _index.RemoveRange(0, _indexHead);
                _indexHead = 0;
            }

            int start = log.Count;
            while (start > 0 && log[start - 1].Sequence > _indexedThrough) start--;
            Precedence floor = Floor(_filter);
            for (int i = start; i < log.Count; i++)
            {
                LogEntry e = log[i];
                if (!Passes(e.Sequence, e.Precedence, e.Origin, e.Message, floor)) continue;
                _index.Add(new Hit { Sequence = e.Sequence, Channel = e.Channel });
                _indexHits[(int)e.Channel]++;
            }

            if (log.Count > 0 && log.Latest.Sequence > _indexedThrough) _indexedThrough = log.Latest.Sequence;
        }

        private void BuildFromBook()
        {
            Array.Clear(_channelHits, 0, _channelHits.Length);
            _bookPick.Clear();
            Precedence floor = Floor(_filter);
            IReadOnlyList<WatchNote> notes = _watch != null ? _watch.Notes : Array.Empty<WatchNote>();
            int matched = 0;
            // _book y las notas del libro se rehacen juntas: el índice de una es el de la otra.
            for (int i = Math.Min(notes.Count, _book.Count) - 1; i >= 0; i--)
            {
                WatchNote n = notes[i];
                if (!Passes(n.Sequence, n.Precedence, n.Origin, n.Message, floor)) continue;
                _channelHits[(int)n.Channel]++;
                if (!Shows(n.Channel)) continue;
                matched++;
                if (_bookPick.Count < _maxLines) _bookPick.Add(i);
            }

            _lines.Clear();
            for (int k = _bookPick.Count - 1; k >= 0; k--)
            {
                RadioLine l = _book[_bookPick[k]];
                _lines.Add(new RadioLine(l.Sequence, l.Text, Display(l.Sequence, l.Repeat, l.Text), l.Precedence, l.Channel, l.Repeat, true,
                    l.Time, l.Origin));
            }

            Retained = _book.Count;
            Matched = matched;
            Unread = 0;
            SwapCache();
        }

        private void RebuildBook()
        {
            BookRevision++;
            _book.Clear();
            IReadOnlyList<WatchNote> notes = _watch.Notes;
            for (int i = 0; i < notes.Count; i++)
            {
                WatchNote n = notes[i];
                string text = RadioFormatter.Format(n.ToEntry());
                _book.Add(new RadioLine(n.Sequence, text, text, n.Precedence, n.Channel, n.Repeat, true, n.Time, n.Origin));
            }
        }

        private RadioLine Line(in LogEntry e, bool noted)
        {
            string text = _cache.TryGetValue(e.Sequence, out Cached c) && c.Repeat == e.Repeat ? c.Text : RadioFormatter.Format(e);
            return new RadioLine(e.Sequence, text, Display(e.Sequence, e.Repeat, text), e.Precedence, e.Channel, e.Repeat, noted, e.Time, e.Origin);
        }

        /// <summary>Texto de pantalla con las coincidencias marcadas, reutilizado mientras no cambien el parte ni la búsqueda.</summary>
        private string Display(long sequence, int repeat, string text)
        {
            if (!_cache.TryGetValue(sequence, out Cached c) || c.Repeat != repeat || !string.Equals(c.Text, text, StringComparison.Ordinal))
                c = new Cached { Repeat = repeat, Text = text, MarkRevision = -1 };
            bool mark = _highlight && _search.Include.Count > 0 && c.Text.IndexOf('<') < 0;
            if (mark && c.MarkRevision != _markRevision)
            {
                c.MarkRevision = _markRevision;
                c.Display = _search.Mark(c.Text, MarkOpen, MarkClose);
            }

            _nextCache[sequence] = c;
            return mark ? c.Display : c.Text;
        }

        private void SwapCache()
        {
            Dictionary<long, Cached> old = _cache;
            _cache = _nextCache;
            _nextCache = old;
            _nextCache.Clear();
        }

        private void UpdateSelection()
        {
            if (_selected <= 0)
            {
                SelectedLine = default;
                SelectedDetail = string.Empty;
                SelectedInLog = false;
                SelectedNote = WatchResult.Unknown;
                return;
            }

            LogEntry e = default;
            bool inLog = _log != null && _log.TryFind(_selected, out e);
            WatchNote note = default;
            bool noted = _watch != null && _watch.TryGet(_selected, out note);
            if (!inLog && !noted)
            {
                _selected = 0;
                UpdateSelection();
                return;
            }

            if (inLog)
            {
                SelectedLine = new RadioLine(e.Sequence, RadioFormatter.Format(e), null, e.Precedence, e.Channel, e.Repeat, noted, e.Time, e.Origin);
            }
            else
            {
                SelectedLine = new RadioLine(note.Sequence, RadioFormatter.Format(note.ToEntry()), null, note.Precedence, note.Channel, note.Repeat,
                    true, note.Time, note.Origin);
            }

            SelectedInLog = inLog;
            SelectedNote = _watch == null ? WatchResult.Unknown : noted ? WatchResult.AlreadyNoted : _watch.CanNote(_selected);
            RadioLine l = SelectedLine;
            var sb = new StringBuilder(160);
            sb.Append("PARTE ").Append(l.Sequence).Append(" · ").Append(l.Time.ToString()).Append(" · RED DE ").Append(l.Channel.ToLabel())
                .Append(" · ").Append(l.Precedence.ToLabel()).Append(" · ORIGEN ").Append(l.Origin);
            if (l.Repeat > 1) sb.Append(" · RECIBIDO ").Append(l.Repeat).Append(" VECES");
            if (noted) sb.Append(" · ANOTADO A LAS ").Append(note.NotedAt.ToString());
            if (!inLog) sb.Append(" · FUERA DEL REGISTRO DE RADIO");
            SelectedDetail = sb.ToString();
        }
    }
}
