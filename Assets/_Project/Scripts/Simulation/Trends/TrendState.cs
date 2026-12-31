using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Trends;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Simulation.Trends
{
    /// <summary>
    /// Anillo de una resolución del registrador (0.0.74): una muestra de todas las series cada
    /// <see cref="TrendDefinition.IntervalMinutes"/> minutos de campaña, las <see cref="Capacity"/> más recientes.
    /// Los índices de <see cref="Value"/> son cronológicos: 0 es la muestra más antigua retenida.
    /// </summary>
    public sealed class TrendTrack
    {
        internal readonly float[] Values;
        internal readonly double[] Previous;
        internal int Head = -1;

        internal TrendTrack(TrendDefinition resolution, int series)
        {
            Resolution = resolution;
            SeriesCount = series;
            Values = new float[series * resolution.Samples];
            Previous = new double[series];
            for (int i = 0; i < Values.Length; i++) Values[i] = float.NaN;
            for (int i = 0; i < Previous.Length; i++) Previous[i] = double.NaN;
        }

        public TrendDefinition Resolution { get; }

        public int Capacity => Resolution.Samples;

        public int IntervalMinutes => Resolution.IntervalMinutes;

        public int SeriesCount { get; }

        /// <summary>Muestras retenidas (como máximo <see cref="Capacity"/>).</summary>
        public int Count { get; internal set; }

        /// <summary>Minuto de campaña de la muestra más reciente (−1 sin muestras).</summary>
        public long LastMinute { get; internal set; } = -1;

        /// <summary>Minuto de campaña de la muestra cronológica <paramref name="i"/>.</summary>
        public long MinuteAt(int i) => LastMinute - (long)(Count - 1 - i) * IntervalMinutes;

        /// <summary>Valor de la serie en la muestra cronológica <paramref name="i"/> (NaN: sin dato).</summary>
        public float Value(int series, int i)
        {
            if ((uint)i >= (uint)Count || (uint)series >= (uint)SeriesCount) return float.NaN;
            return Values[series * Capacity + Slot(i)];
        }

        /// <summary>Último valor de la serie (NaN sin muestras).</summary>
        public float Latest(int series) => Count > 0 && (uint)series < (uint)SeriesCount ? Values[series * Capacity + Head] : float.NaN;

        /// <summary>Lectura acumulada de la muestra anterior, para los ritmos (NaN si no hay).</summary>
        public double PreviousRaw(int series) => (uint)series < (uint)SeriesCount ? Previous[series] : double.NaN;

        private int Slot(int i)
        {
            int s = Head - (Count - 1 - i);
            return s < 0 ? s + Capacity : s;
        }

        /// <summary>Abre la casilla siguiente del anillo y la deja en NaN para todas las series.</summary>
        internal int Advance(long minute)
        {
            Head = Head + 1 >= Capacity ? 0 : Head + 1;
            if (Count < Capacity) Count++;
            LastMinute = minute;
            for (int s = 0; s < SeriesCount; s++) Values[s * Capacity + Head] = float.NaN;
            return Head;
        }

        internal void Clear()
        {
            Head = -1;
            Count = 0;
            LastMinute = -1;
            for (int i = 0; i < Values.Length; i++) Values[i] = float.NaN;
            for (int i = 0; i < Previous.Length; i++) Previous[i] = double.NaN;
        }
    }

    /// <summary>
    /// Registrador de tendencias de la campaña (0.0.74): muestrea cada serie de trends.json en cada resolución sobre los
    /// indicadores que registran los módulos. Los ritmos son la diferencia entre dos muestras de un acumulado. Viaja con la
    /// partida guardada (la historia no se puede reconstruir) y entra en la huella. Solo lee la partida: no la cambia.
    /// </summary>
    public sealed class TrendState : ISaveParticipant, IStateHashContributor
    {
        public const string Key = "sim.trends";

        private readonly GaugeRegistry _gauges;
        private readonly Func<double>[] _read;
        private readonly List<TrendTrack> _tracks = new List<TrendTrack>();
        private readonly List<string> _unresolved = new List<string>();

        public TrendState(TrendCatalog catalog, GaugeRegistry gauges)
        {
            Catalog = Guard.NotNull(catalog, nameof(catalog));
            _gauges = Guard.NotNull(gauges, nameof(gauges));
            _read = new Func<double>[catalog.Series.Count];
            for (int i = 0; i < catalog.Resolutions.Count; i++) _tracks.Add(new TrendTrack(catalog.Resolutions[i], catalog.Series.Count));
        }

        public TrendCatalog Catalog { get; }

        public IReadOnlyList<TrendDefinition> Series => Catalog.Series;

        /// <summary>Resoluciones, de la más fina a la más gruesa.</summary>
        public IReadOnlyList<TrendTrack> Tracks => _tracks;

        public bool Resolved { get; private set; }

        /// <summary>Series cuyo indicador no registró ningún módulo: quedan en blanco.</summary>
        public IReadOnlyList<string> Unresolved => _unresolved;

        /// <summary>Sube con cada muestra tomada o estado restaurado (firma de refresco de la pestaña).</summary>
        public int Revision { get; private set; }

        public long TotalSamples { get; private set; }

        public TrendTrack TrackOf(string resolutionId)
        {
            for (int i = 0; i < _tracks.Count; i++)
                if (_tracks[i].Resolution.Id == resolutionId) return _tracks[i];
            return null;
        }

        public int IndexOf(string seriesId)
        {
            TrendDefinition d = Catalog.SeriesOf(seriesId);
            return d != null ? d.KindIndex : -1;
        }

        /// <summary>Enlaza cada serie con su indicador. Se llama una vez, con todos los módulos instalados.</summary>
        public void Resolve()
        {
            if (Resolved) return;
            Resolved = true;
            for (int i = 0; i < Series.Count; i++)
            {
                if (_gauges.TryResolve(Series[i].Gauge, out Func<double> read)) _read[i] = read;
                else _unresolved.Add(Series[i].Id);
            }
        }

        /// <summary>
        /// Toma la muestra de las resoluciones cuyo intervalo divide a <paramref name="minute"/> y que no la tengan ya.
        /// Devuelve si tomó alguna. No asigna memoria.
        /// </summary>
        public bool Sample(long minute)
        {
            if (!Resolved) Resolve();
            bool any = false;
            for (int t = 0; t < _tracks.Count; t++)
            {
                TrendTrack track = _tracks[t];
                if (minute < 0 || minute % track.IntervalMinutes != 0 || minute <= track.LastMinute) continue;
                long elapsed = track.LastMinute < 0 ? 0 : minute - track.LastMinute;
                // Huecos (partida cargada de un catálogo con otro intervalo): casillas en blanco, sin ritmo a través del hueco.
                if (elapsed > track.IntervalMinutes)
                {
                    long missing = Math.Min(track.Capacity, elapsed / track.IntervalMinutes - 1);
                    for (long k = missing; k >= 1; k--) track.Advance(minute - k * track.IntervalMinutes);
                    for (int s = 0; s < track.SeriesCount; s++) track.Previous[s] = double.NaN;
                    elapsed = track.IntervalMinutes;
                }

                int slot = track.Advance(minute);
                for (int s = 0; s < Series.Count; s++)
                {
                    Func<double> read = _read[s];
                    double raw = read != null ? read() : double.NaN;
                    track.Values[s * track.Capacity + slot] = (float)Value(Series[s], raw, track.Previous[s], elapsed);
                    if (Series[s].Mode == TrendMode.Rate) track.Previous[s] = double.IsNaN(raw) || double.IsInfinity(raw) ? double.NaN : raw;
                }

                TotalSamples++;
                any = true;
            }

            if (any) Revision++;
            return any;
        }

        /// <summary>Valor de la serie a partir de la lectura: nivel escalado o ritmo por su unidad de tiempo, con tope.</summary>
        public static double Value(TrendDefinition d, double raw, double previous, long elapsedMinutes)
        {
            double v;
            if (d.Mode == TrendMode.Rate)
            {
                if (double.IsNaN(raw) || double.IsNaN(previous) || elapsedMinutes <= 0) return double.NaN;
                v = (raw - previous) * (d.PerHours * 60.0 / elapsedMinutes);
            }
            else
            {
                v = raw;
            }

            if (double.IsNaN(v)) return double.NaN;
            v *= d.Scale;
            if (d.Cap > 0 && v > d.Cap) v = d.Cap;
            if (double.IsInfinity(v)) return double.NaN;
            return v;
        }

        // ------------------------------------------------------------ Guardado

        public string SaveKey => Key;

        public JsonObject CaptureState()
        {
            var tracks = new JsonArray();
            var text = new StringBuilder();
            for (int t = 0; t < _tracks.Count; t++)
            {
                TrendTrack track = _tracks[t];
                var series = new JsonArray();
                for (int s = 0; s < Series.Count; s++)
                {
                    text.Clear();
                    for (int i = 0; i < track.Count; i++)
                    {
                        if (i > 0) text.Append(',');
                        float v = track.Value(s, i);
                        if (!float.IsNaN(v)) text.Append(v.ToString("R", CultureInfo.InvariantCulture));
                    }

                    var o = new JsonObject().Set("id", Series[s].Id).Set("v", text.ToString());
                    if (!double.IsNaN(track.Previous[s])) o.Set("prev", track.Previous[s]);
                    series.Add(o);
                }

                tracks.Add(new JsonObject()
                    .Set("id", track.Resolution.Id)
                    .Set("interval", track.IntervalMinutes)
                    .Set("last", track.LastMinute)
                    .Set("count", track.Count)
                    .Set("series", series));
            }

            return new JsonObject().Set("tracks", tracks).Set("samples", TotalSamples);
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            for (int t = 0; t < _tracks.Count; t++) _tracks[t].Clear();
            TotalSamples = Math.Max(0, state.GetLong("samples", 0));
            JsonArray tracks = state.GetArray("tracks", true);
            int unreadable = 0;
            var retired = new SortedSet<string>(StringComparer.Ordinal);
            if (tracks != null)
            {
                for (int k = 0; k < tracks.Count; k++)
                {
                    JsonObject o = tracks[k].AsObject();
                    string id = o.GetString("id", string.Empty);
                    TrendTrack track = TrackOf(id);
                    if (track == null)
                    {
                        context.Warn("TENDENCIAS: RESOLUCIÓN " + id + " RETIRADA DEL CATÁLOGO: HISTORIA DESCARTADA");
                        continue;
                    }

                    if (o.GetInt("interval", track.IntervalMinutes) != track.IntervalMinutes)
                    {
                        context.Warn("TENDENCIAS: LA RESOLUCIÓN " + track.Resolution.Name + " CAMBIÓ DE INTERVALO: HISTORIA DESCARTADA");
                        continue;
                    }

                    long last = o.GetLong("last", -1);
                    int count = Math.Max(0, o.GetInt("count", 0));
                    if (last < 0 || count == 0) continue;
                    int keep = Math.Min(count, track.Capacity);
                    for (int i = keep - 1; i >= 0; i--) track.Advance(last - (long)i * track.IntervalMinutes);
                    JsonArray series = o.GetArray("series", true);
                    if (series == null) continue;
                    for (int j = 0; j < series.Count; j++)
                    {
                        JsonObject so = series[j].AsObject();
                        string sid = so.GetString("id", string.Empty);
                        int s = IndexOf(sid);
                        if (s < 0)
                        {
                            retired.Add(sid);
                            continue;
                        }

                        if (so.Has("prev")) track.Previous[s] = so.GetDouble("prev");
                        string[] parts = so.GetString("v", string.Empty).Split(',');
                        if (parts.Length != count && !(count > 0 && parts.Length == 1 && parts[0].Length == 0 && count == 1))
                        {
                            unreadable++;
                            continue;
                        }

                        // Las muestras guardadas de más (catálogo con menos muestras) se descartan por el lado antiguo.
                        int skip = count - keep;
                        for (int i = 0; i < keep; i++)
                        {
                            string p = parts[skip + i];
                            if (p.Length == 0) continue;
                            if (float.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && !float.IsInfinity(v))
                                track.Values[s * track.Capacity + Physical(track, i)] = v;
                            else unreadable++;
                        }
                    }
                }
            }

            foreach (string sid in retired) context.Warn("TENDENCIAS: SERIE " + sid + " RETIRADA DEL CATÁLOGO: DESCARTADA");
            if (unreadable > 0) context.Warn("TENDENCIAS: " + unreadable + " MUESTRAS ILEGIBLES: QUEDAN EN BLANCO");
            Revision++;
        }

        /// <summary>Un solo NaN para la huella: los huecos calculados y los restaurados pesan igual.</summary>
        private static double Canon(double v) => double.IsNaN(v) ? double.NaN : v;

        private static int Physical(TrendTrack track, int i)
        {
            int s = track.Head - (track.Count - 1 - i);
            return s < 0 ? s + track.Capacity : s;
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Key).Add(TotalSamples);
            for (int t = 0; t < _tracks.Count; t++)
            {
                TrendTrack track = _tracks[t];
                hasher.Add(track.Resolution.Id).Add(track.LastMinute).Add(track.Count);
                for (int s = 0; s < track.SeriesCount; s++)
                {
                    hasher.Add(Canon(track.Previous[s]));
                    for (int i = 0; i < track.Count; i++) hasher.Add(Canon(track.Value(s, i)));
                }
            }
        }
    }
}
