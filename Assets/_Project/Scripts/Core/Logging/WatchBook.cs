using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Timing;

namespace Retaguardia.Core.Logging
{
    /// <summary>Respuesta del libro de guardia a una anotación o retirada.</summary>
    public enum WatchResult
    {
        Ok = 0,

        /// <summary>El parte ya no está en el registro de radio (o nunca existió).</summary>
        Unknown = 1,

        AlreadyNoted = 2,

        /// <summary>El libro tiene sus <see cref="WatchBook.Capacity"/> anotaciones.</summary>
        Full = 3,

        NotNoted = 4,

        Empty = 5,
    }

    /// <summary>Copia de un parte anotada en el libro de guardia: no depende de que siga en el registro.</summary>
    public readonly struct WatchNote
    {
        public WatchNote(in LogEntry entry, CampaignTime notedAt)
            : this(entry.Sequence, entry.Time, entry.Channel, entry.Precedence, entry.Origin, entry.Message, entry.Repeat, notedAt)
        {
        }

        public WatchNote(long sequence, CampaignTime time, LogChannel channel, Precedence precedence, string origin, string message,
            int repeat, CampaignTime notedAt)
        {
            Sequence = sequence;
            Time = time;
            Channel = channel;
            Precedence = precedence;
            Origin = origin ?? string.Empty;
            Message = message ?? string.Empty;
            Repeat = repeat < 1 ? 1 : repeat;
            NotedAt = notedAt;
        }

        public long Sequence { get; }

        public CampaignTime Time { get; }

        public LogChannel Channel { get; }

        public Precedence Precedence { get; }

        public string Origin { get; }

        public string Message { get; }

        public int Repeat { get; }

        /// <summary>Hora de campaña en que el oficial de guardia lo anotó.</summary>
        public CampaignTime NotedAt { get; }

        /// <summary>El parte tal como se anotó, para darle formato de radio.</summary>
        public LogEntry ToEntry() => new LogEntry(Sequence, 0, Time, Channel, Precedence, Origin, Message, Repeat);
    }

    /// <summary>
    /// Libro de guardia (0.0.73): partes de radio que el oficial de guardia anota para tenerlos a mano. Guarda una copia de
    /// cada parte, de modo que la anotación sobrevive a la salida del parte del registro circular; viaja con la campaña
    /// (guardado y huella) y solo cambia por órdenes de la consola.
    /// </summary>
    public sealed class WatchBook : ISaveParticipant, IStateHashContributor
    {
        public const int Capacity = 24;

        public const string Callsign = "OFICIAL DE GUARDIA";

        private readonly MilitaryLog _log;
        private readonly List<WatchNote> _notes = new List<WatchNote>(Capacity);

        public WatchBook(MilitaryLog log)
        {
            _log = log ?? throw new ArgumentNullException(nameof(log));
        }

        /// <summary>Anotaciones por número de parte, de la más antigua a la más reciente.</summary>
        public IReadOnlyList<WatchNote> Notes => _notes;

        public int Count => _notes.Count;

        /// <summary>Se incrementa con cada cambio del libro.</summary>
        public int Revision { get; private set; }

        public long TotalNoted { get; private set; }

        public long TotalStruck { get; private set; }

        public bool Contains(long sequence) => IndexOf(sequence) >= 0;

        public bool TryGet(long sequence, out WatchNote note)
        {
            int i = IndexOf(sequence);
            note = i >= 0 ? _notes[i] : default;
            return i >= 0;
        }

        /// <summary>Lo que respondería <see cref="Note"/> sin anotar nada.</summary>
        public WatchResult CanNote(long sequence)
        {
            if (IndexOf(sequence) >= 0) return WatchResult.AlreadyNoted;
            if (!_log.TryFind(sequence, out LogEntry _)) return WatchResult.Unknown;
            return _notes.Count >= Capacity ? WatchResult.Full : WatchResult.Ok;
        }

        public WatchResult Note(long sequence, CampaignTime now)
        {
            WatchResult r = CanNote(sequence);
            if (r != WatchResult.Ok) return r;
            _log.TryFind(sequence, out LogEntry entry);
            Insert(new WatchNote(entry, now));
            TotalNoted++;
            Revision++;
            return WatchResult.Ok;
        }

        public WatchResult Strike(long sequence)
        {
            int i = IndexOf(sequence);
            if (i < 0) return WatchResult.NotNoted;
            _notes.RemoveAt(i);
            TotalStruck++;
            Revision++;
            return WatchResult.Ok;
        }

        /// <summary>Retira todas las anotaciones. Devuelve cuántas había.</summary>
        public int Clear()
        {
            int n = _notes.Count;
            if (n == 0) return 0;
            _notes.Clear();
            TotalStruck += n;
            Revision++;
            return n;
        }

        public static string Describe(WatchResult result, long sequence)
        {
            switch (result)
            {
                case WatchResult.Ok: return "ANOTADO";
                case WatchResult.Unknown: return "PARTE " + sequence + " FUERA DEL REGISTRO DE RADIO";
                case WatchResult.AlreadyNoted: return "PARTE " + sequence + " YA ANOTADO";
                case WatchResult.Full: return "LIBRO COMPLETO: " + Capacity + " ANOTACIONES. RETIRE UNA ANTES DE ANOTAR";
                case WatchResult.NotNoted: return "PARTE " + sequence + " NO CONSTA EN EL LIBRO";
                case WatchResult.Empty: return "LIBRO SIN ANOTACIONES";
                default: return result.ToString().ToUpperInvariant();
            }
        }

        private int IndexOf(long sequence)
        {
            int lo = 0, hi = _notes.Count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                long s = _notes[mid].Sequence;
                if (s == sequence) return mid;
                if (s < sequence) lo = mid + 1;
                else hi = mid - 1;
            }

            return -1;
        }

        private void Insert(in WatchNote note)
        {
            int i = _notes.Count;
            while (i > 0 && _notes[i - 1].Sequence > note.Sequence) i--;
            _notes.Insert(i, note);
        }

        // ------------------------------------------------------------------ Guardado y huella

        public string SaveKey => "core.watchbook";

        public JsonObject CaptureState()
        {
            var notes = new JsonArray();
            for (int i = 0; i < _notes.Count; i++)
            {
                WatchNote n = _notes[i];
                notes.Add(new JsonObject()
                    .Set("q", n.Sequence).Set("s", n.Time.TotalSeconds).Set("c", (int)n.Channel).Set("p", (int)n.Precedence)
                    .Set("o", n.Origin).Set("m", n.Message).Set("r", n.Repeat).Set("n", n.NotedAt.TotalSeconds));
            }

            return new JsonObject().Set("notes", notes).Set("noted", TotalNoted).Set("struck", TotalStruck);
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            _notes.Clear();
            int dropped = 0;
            foreach (JsonValue v in state.GetArray("notes", true).Items)
            {
                JsonObject o = v.AsObject();
                long q = o.GetLong("q", 0);
                int c = o.GetInt("c", -1), p = o.GetInt("p", -1);
                if (q <= 0 || c < 0 || c >= LogLabels.ChannelCount || p < 0 || p >= LogLabels.PrecedenceCount || IndexOf(q) >= 0
                    || _notes.Count >= Capacity)
                {
                    dropped++;
                    continue;
                }

                Insert(new WatchNote(q, new CampaignTime(Math.Max(0, o.GetLong("s", 0))), (LogChannel)c, (Precedence)p,
                    o.GetString("o", string.Empty), o.GetString("m", string.Empty), o.GetInt("r", 1),
                    new CampaignTime(Math.Max(0, o.GetLong("n", 0)))));
            }

            TotalNoted = Math.Max(_notes.Count, state.GetLong("noted", _notes.Count));
            TotalStruck = Math.Max(0, state.GetLong("struck", 0));
            if (dropped > 0) context?.Warn("LIBRO DE GUARDIA: " + dropped + " ANOTACIONES ILEGIBLES O REPETIDAS DESCARTADAS");
            Revision++;
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(_notes.Count);
            for (int i = 0; i < _notes.Count; i++)
            {
                WatchNote n = _notes[i];
                hasher.Add(n.Sequence).Add(n.Time.TotalSeconds).Add((int)n.Channel).Add((int)n.Precedence).Add(n.Origin).Add(n.Message)
                    .Add(n.Repeat).Add(n.NotedAt.TotalSeconds);
            }

            hasher.Add(TotalNoted).Add(TotalStruck);
        }
    }
}
