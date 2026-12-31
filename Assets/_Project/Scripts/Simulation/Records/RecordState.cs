using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Json;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Trends;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Simulation.Records
{
    /// <summary>Una cifra del registro de campaña (0.0.80) con lo que lleva de la campaña en curso.</summary>
    public sealed class RecordLine
    {
        internal readonly Func<double>[] Reads;

        internal RecordLine(RecordDefinition definition)
        {
            Definition = definition;
            Reads = new Func<double>[definition.Gauges.Count];
        }

        public RecordDefinition Definition { get; }

        /// <summary>Lectura vigente ya escalada (acumulado, nivel o contador de la racha; horas en el tiempo sostenido).</summary>
        public double Value { get; internal set; }

        /// <summary>La lectura vigente existe (un nivel puede no existir todavía: frente sin enlazar).</summary>
        public bool HasValue { get; internal set; }

        /// <summary>Lectura al abrir la jornada (acumulados y rachas).</summary>
        public double DayStart { get; internal set; }

        /// <summary>Suma de las cifras de las jornadas cerradas (acumulados), para la media.</summary>
        public double ClosedSum { get; internal set; }

        public bool HasBest { get; internal set; }

        /// <summary>Mayor cifra de una jornada cerrada (en una cifra adversa, la peor jornada).</summary>
        public double Best { get; internal set; }

        public int BestDay { get; internal set; }

        public bool HasExtreme { get; internal set; }

        /// <summary>Máximo o mínimo de la campaña (niveles).</summary>
        public double Extreme { get; internal set; }

        public long ExtremeMinute { get; internal set; }

        public bool HasDayExtreme { get; internal set; }

        /// <summary>Máximo o mínimo de la jornada en curso (niveles).</summary>
        public double DayExtreme { get; internal set; }

        /// <summary>Jornadas cerradas seguidas sin que suba el contador (rachas).</summary>
        public int Streak { get; internal set; }

        public int LongestStreak { get; internal set; }

        /// <summary>Última jornada de la racha más larga.</summary>
        public int LongestEndDay { get; internal set; }

        public bool Resolved { get; internal set; }

        public bool IsLow => Definition.Mode == RecordMode.Low;
    }

    /// <summary>Jornada cerrada del diario del registro: la cifra de cada línea en esa jornada.</summary>
    public sealed class RecordDay
    {
        internal RecordDay(int day, bool partial, double[] values)
        {
            Day = day;
            Partial = partial;
            Values = values;
        }

        /// <summary>Número de la jornada (D+n).</summary>
        public int Day { get; }

        /// <summary>Jornada medida en parte (la del enlace o la de un registro abierto a mitad de jornada).</summary>
        public bool Partial { get; }

        internal double[] Values { get; }

        /// <summary>Cifra de la línea <paramref name="line"/> (NaN: sin dato, como un nivel que no existía).</summary>
        public double Value(int line) => (uint)line < (uint)Values.Length ? Values[line] : double.NaN;
    }

    /// <summary>Línea de la hoja histórica del registro: una campaña cerrada con repliegue.</summary>
    public sealed class RecordCampaign
    {
        private readonly Dictionary<string, double> _totals = new Dictionary<string, double>(StringComparer.Ordinal);

        public int Campaign { get; internal set; }

        /// <summary>Jornadas cerradas.</summary>
        public int Days { get; internal set; }

        /// <summary>Horas sostenidas.</summary>
        public double Hours { get; internal set; }

        /// <summary>Totales de las cifras acumuladas, por id.</summary>
        public IReadOnlyDictionary<string, double> Totals => _totals;

        public double Total(string id) => id != null && _totals.TryGetValue(id, out double v) ? v : double.NaN;

        internal void Set(string id, double value) => _totals[id] = value;
    }

    /// <summary>Mejor jornada de una cifra en todas las campañas cerradas.</summary>
    public struct RecordMark
    {
        public double Value;
        public int Campaign;
        public int Day;
    }

    /// <summary>Marca batida al cerrar una jornada.</summary>
    public struct RecordBroken
    {
        public RecordDefinition Definition;
        public double Value;
        public bool HadPrevious;
        public double Previous;
        public int PreviousDay;

        /// <summary>También supera la mejor jornada de las campañas anteriores.</summary>
        public bool AllTime;
    }

    /// <summary>
    /// Registro de campaña (0.0.80): lleva las cifras de records.json sobre el registro de indicadores del núcleo
    /// (contadores de campaña y niveles). Por cada cifra, la jornada en curso, la media y la mejor jornada (acumulados),
    /// el máximo o el mínimo con su hora (niveles), la racha de jornadas limpias (rachas) y el tiempo sostenido; un
    /// diario de las últimas <see cref="LedgerDays"/> jornadas cerradas; y, con el repliegue estratégico, la hoja
    /// histórica de las campañas cerradas con sus totales y las mejores jornadas de todas ellas. Al cerrar cada jornada
    /// compone el PARTE DE CAMPAÑA. Viaja con la partida guardada y entra en la huella. Solo lee la partida.
    /// </summary>
    public sealed class RecordState : ISaveParticipant, IStateHashContributor, ILegacyParticipant
    {
        public const string Key = "sim.records";

        /// <summary>Jornadas cerradas que guarda el diario.</summary>
        public const int LedgerDays = 30;

        /// <summary>Campañas cerradas que guarda la hoja histórica.</summary>
        public const int HistoryCampaigns = 12;

        /// <summary>Minutos entre dos lecturas de los niveles para máximos y mínimos.</summary>
        public const int ExtremeEveryMinutes = 10;

        private readonly GaugeRegistry _gauges;
        private readonly List<RecordLine> _lines = new List<RecordLine>();
        private readonly List<RecordDay> _ledger = new List<RecordDay>();
        private readonly List<RecordCampaign> _history = new List<RecordCampaign>();
        private readonly Dictionary<string, double> _allTime = new Dictionary<string, double>(StringComparer.Ordinal);
        private readonly Dictionary<string, RecordMark> _marks = new Dictionary<string, RecordMark>(StringComparer.Ordinal);
        private readonly List<RecordBroken> _broken = new List<RecordBroken>();
        private readonly List<string> _unresolved = new List<string>();
        private Func<double> _campaignRead;
        private int _campaign = 1;

        public RecordState(RecordCatalog catalog, GaugeRegistry gauges, long startMinute)
        {
            Catalog = Guard.NotNull(catalog, nameof(catalog));
            _gauges = Guard.NotNull(gauges, nameof(gauges));
            StartMinute = startMinute;
            for (int i = 0; i < catalog.All.Count; i++) _lines.Add(new RecordLine(catalog.All[i]));
        }

        public RecordCatalog Catalog { get; }

        public IReadOnlyList<RecordLine> Lines => _lines;

        /// <summary>Jornadas cerradas del diario, de la más antigua a la más reciente.</summary>
        public IReadOnlyList<RecordDay> Ledger => _ledger;

        /// <summary>Campañas cerradas, de la más reciente a la más antigua.</summary>
        public IReadOnlyList<RecordCampaign> History => _history;

        /// <summary>Marcas batidas en el último cierre de jornada.</summary>
        public IReadOnlyList<RecordBroken> LastBroken => _broken;

        /// <summary>Cifras cuyo indicador no registró ningún módulo: quedan en blanco.</summary>
        public IReadOnlyList<string> Unresolved => _unresolved;

        public bool Resolved { get; private set; }

        /// <summary>El registro tomó sus lecturas de apertura.</summary>
        public bool Armed { get; private set; }

        /// <summary>Minuto de campaña del inicio de operaciones (tiempo sostenido).</summary>
        public long StartMinute { get; private set; }

        /// <summary>Indicador del número de campaña que lleva el repliegue estratégico.</summary>
        public const string CampaignGauge = "prog.campaign";

        /// <summary>
        /// Número de la campaña (la primera es la 1; sube con cada repliegue). Lo da el repliegue estratégico si está
        /// instalado; si no, lo lleva el propio registro.
        /// </summary>
        public int Campaign
        {
            get
            {
                if (_campaignRead == null) return _campaign;
                double v = _campaignRead();
                return double.IsNaN(v) || v < 1 ? _campaign : (int)Math.Min(int.MaxValue, Math.Floor(v));
            }
        }

        /// <summary>Jornada en curso (D+n).</summary>
        public int Day { get; private set; }

        /// <summary>Minuto en que se abrió la jornada en curso para el registro.</summary>
        public long DayOpenMinute { get; private set; }

        /// <summary>La jornada en curso se mide en parte.</summary>
        public bool DayPartial { get; private set; }

        /// <summary>Jornadas cerradas por el registro en esta campaña.</summary>
        public int ClosedDays { get; private set; }

        /// <summary>Partes de campaña emitidos.</summary>
        public int Reports { get; private set; }

        /// <summary>Último parte de campaña.</summary>
        public string LastReport { get; private set; } = string.Empty;

        /// <summary>Último minuto leído.</summary>
        public long LastMinute { get; private set; } = -1;

        /// <summary>Sube con cada cambio de las cifras (firma de refresco del panel).</summary>
        public int Revision { get; private set; }

        public RecordLine LineOf(string id)
        {
            RecordDefinition d = Catalog.Get(id);
            return d != null ? _lines[d.Index] : null;
        }

        /// <summary>Total de todas las campañas cerradas (sin la vigente).</summary>
        public double PastTotal(string id) => id != null && _allTime.TryGetValue(id, out double v) ? v : 0;

        /// <summary>Jornadas cerradas de todas las campañas anteriores (también las retiradas de la hoja).</summary>
        public int PastDays { get; private set; }

        /// <summary>Mejor jornada de las campañas cerradas.</summary>
        public bool PastMark(string id, out RecordMark mark) => _marks.TryGetValue(id ?? string.Empty, out mark);

        /// <summary>Cifra de la jornada en curso (acumulados: lo que va de jornada; tiempo sostenido: horas de la jornada).</summary>
        public double Today(RecordLine line)
        {
            if (!Armed) return double.NaN;
            switch (line.Definition.Mode)
            {
                case RecordMode.Total:
                case RecordMode.Streak:
                    return line.Value - line.DayStart;
                case RecordMode.Elapsed:
                    return LastMinute >= DayOpenMinute ? (LastMinute - DayOpenMinute) / 60.0 : 0;
                default:
                    return line.HasDayExtreme ? line.DayExtreme : double.NaN;
            }
        }

        /// <summary>Media por jornada cerrada (acumulados).</summary>
        public double Average(RecordLine line) => ClosedDays > 0 ? line.ClosedSum / ClosedDays : double.NaN;

        /// <summary>Enlaza cada cifra con sus indicadores. Se llama una vez, con todos los módulos instalados.</summary>
        public void Resolve()
        {
            if (Resolved) return;
            Resolved = true;
            _gauges.TryResolve(CampaignGauge, out _campaignRead);
            for (int i = 0; i < _lines.Count; i++)
            {
                RecordLine line = _lines[i];
                bool all = true;
                for (int k = 0; k < line.Reads.Length; k++)
                {
                    if (_gauges.TryResolve(line.Definition.Gauges[k], out Func<double> read)) line.Reads[k] = read;
                    else all = false;
                }

                line.Resolved = all;
                if (!all) _unresolved.Add(line.Definition.Id);
            }
        }

        /// <summary>
        /// Pasada de un minuto de campaña: abre el registro si hace falta, cierra la jornada si cambió (devuelve el parte
        /// de campaña; vacío si no hay cierre), lee las cifras y, cada <see cref="ExtremeEveryMinutes"/>, los niveles.
        /// Con <paramref name="onMinute"/> apagado (la apertura en un ciclo que no cierra minuto) no mide niveles.
        /// </summary>
        public string Advance(long minute, int day, bool onMinute = true)
        {
            if (!Resolved) Resolve();
            string report = string.Empty;
            Read(minute);
            if (!Armed)
            {
                Arm(minute, day);
            }
            else if (day > Day)
            {
                report = CloseDay(minute, day);
            }

            if (onMinute && minute % ExtremeEveryMinutes == 0) SampleExtremes(minute);
            Revision++;
            return report;
        }

        /// <summary>Relee las cifras sin cambiar el registro (para el legado, fuera del ciclo).</summary>
        public void Read(long minute)
        {
            if (!Resolved) Resolve();
            LastMinute = minute;
            for (int i = 0; i < _lines.Count; i++)
            {
                RecordLine line = _lines[i];
                if (line.Definition.Mode == RecordMode.Elapsed)
                {
                    line.Value = Math.Max(0, minute - StartMinute) / 60.0;
                    line.HasValue = true;
                    continue;
                }

                double sum = 0;
                bool any = false;
                for (int k = 0; k < line.Reads.Length; k++)
                {
                    Func<double> read = line.Reads[k];
                    if (read == null) continue;
                    double v = read();
                    if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                    sum += v;
                    any = true;
                }

                line.HasValue = any;
                line.Value = any ? sum * line.Definition.Scale : 0;
            }
        }

        private void Arm(long minute, int day)
        {
            Armed = true;
            Day = day;
            DayOpenMinute = minute;
            DayPartial = minute != StartMinute && minute % 1440 != 0;
            for (int i = 0; i < _lines.Count; i++) _lines[i].DayStart = _lines[i].Value;
        }

        private void SampleExtremes(long minute)
        {
            for (int i = 0; i < _lines.Count; i++)
            {
                RecordLine line = _lines[i];
                RecordMode mode = line.Definition.Mode;
                if ((mode != RecordMode.Peak && mode != RecordMode.Low) || !line.HasValue) continue;
                double v = line.Value;
                bool low = mode == RecordMode.Low;
                if (!line.HasDayExtreme || (low ? v < line.DayExtreme : v > line.DayExtreme))
                {
                    line.DayExtreme = v;
                    line.HasDayExtreme = true;
                }

                if (!line.HasExtreme || (low ? v < line.Extreme : v > line.Extreme))
                {
                    line.Extreme = v;
                    line.ExtremeMinute = minute;
                    line.HasExtreme = true;
                }
            }
        }

        /// <summary>Cierra la jornada en curso al abrirse <paramref name="day"/>: diario, medias, marcas y rachas.</summary>
        private string CloseDay(long minute, int day)
        {
            SampleExtremes(minute);
            int closed = Day;
            bool partial = DayPartial;
            var values = new double[_lines.Count];
            _broken.Clear();
            for (int i = 0; i < _lines.Count; i++)
            {
                RecordLine line = _lines[i];
                RecordDefinition d = line.Definition;
                switch (d.Mode)
                {
                    case RecordMode.Total:
                    {
                        double v = Math.Max(0, line.Value - line.DayStart);
                        values[i] = v;
                        line.ClosedSum += v;
                        if (v > 0 && (!line.HasBest || v > line.Best + 1e-9))
                        {
                            bool allTime = _marks.TryGetValue(d.Id, out RecordMark mark) ? v > mark.Value + 1e-9 : _history.Count > 0;
                            if (line.HasBest || allTime)
                            {
                                _broken.Add(new RecordBroken
                                {
                                    Definition = d, Value = v, HadPrevious = line.HasBest, Previous = line.Best, PreviousDay = line.BestDay, AllTime = allTime,
                                });
                            }

                            line.Best = v;
                            line.BestDay = closed;
                            line.HasBest = true;
                        }

                        break;
                    }

                    case RecordMode.Streak:
                    {
                        double v = Math.Max(0, line.Value - line.DayStart);
                        values[i] = v;
                        if (v <= 1e-9)
                        {
                            line.Streak++;
                            if (line.Streak > line.LongestStreak)
                            {
                                line.LongestStreak = line.Streak;
                                line.LongestEndDay = closed;
                            }
                        }
                        else
                        {
                            line.Streak = 0;
                        }

                        break;
                    }

                    case RecordMode.Elapsed:
                        values[i] = Math.Max(0, minute - DayOpenMinute) / 60.0;
                        break;
                    default:
                        values[i] = line.HasDayExtreme ? line.DayExtreme : double.NaN;
                        line.HasDayExtreme = false;
                        line.DayExtreme = 0;
                        break;
                }

                line.DayStart = line.Value;
            }

            if (_ledger.Count >= LedgerDays) _ledger.RemoveAt(0);
            _ledger.Add(new RecordDay(closed, partial, values));
            ClosedDays++;
            Day = day;
            DayOpenMinute = minute;
            DayPartial = false;
            Reports++;
            LastReport = ComposeReport(closed, partial, values);
            return LastReport;
        }

        private string ComposeReport(int closed, bool partial, double[] values)
        {
            var sb = new StringBuilder("PARTE DE CAMPAÑA DE LA JORNADA D+").Append(closed.ToString(CultureInfo.InvariantCulture));
            if (partial) sb.Append(" (MEDIDA EN PARTE)");
            sb.Append(": ");
            bool first = true;
            for (int i = 0; i < _lines.Count; i++)
            {
                RecordDefinition d = _lines[i].Definition;
                if (!d.Headline || d.Mode != RecordMode.Total) continue;
                if (!first) sb.Append(" · ");
                first = false;
                sb.Append(d.Name).Append(' ').Append(Text(d, values[i]));
            }

            sb.Append(". EN CAMPAÑA: ");
            first = true;
            for (int i = 0; i < _lines.Count; i++)
            {
                RecordLine line = _lines[i];
                RecordDefinition d = line.Definition;
                if (!d.Headline) continue;
                if (!first) sb.Append(" · ");
                first = false;
                sb.Append(Text(d, line.Value));
                if (d.Mode == RecordMode.Elapsed) sb.Append(" SOSTENIDAS");
            }

            sb.Append('.');
            for (int i = 0; i < _broken.Count; i++)
            {
                RecordBroken b = _broken[i];
                sb.Append(' ').Append(b.Definition.Adverse ? "PEOR JORNADA EN " : "NUEVA MARCA DE UNA JORNADA EN ").Append(b.Definition.Name).Append(": ")
                    .Append(Text(b.Definition, b.Value));
                if (b.HadPrevious) sb.Append(" (ANTES ").Append(Text(b.Definition, b.Previous)).Append(", D+").Append(b.PreviousDay.ToString(CultureInfo.InvariantCulture)).Append(')');
                if (b.AllTime && _history.Count > 0) sb.Append(b.Definition.Adverse ? ", LA PEOR DE TODAS LAS CAMPAÑAS" : ", LA MEJOR DE TODAS LAS CAMPAÑAS");
                sb.Append('.');
            }

            for (int i = 0; i < _lines.Count; i++)
            {
                RecordLine line = _lines[i];
                if (line.Definition.Mode != RecordMode.Streak || line.Streak == 0 || line.Streak != line.LongestStreak || line.Streak % 5 != 0) continue;
                sb.Append(' ').Append(line.Definition.Name).Append(": ").Append(line.Streak.ToString(CultureInfo.InvariantCulture)).Append(" SEGUIDAS, LA RACHA MÁS LARGA DE LA CAMPAÑA.");
            }

            return sb.ToString();
        }

        /// <summary>Cifra con su unidad: enteros hasta 9 999, prefijo k o M desde 10 000; horas en jornadas y horas.</summary>
        public static string Text(RecordDefinition d, double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return "—";
            if (d.Mode == RecordMode.Elapsed) return Hours(value);
            string number = Number(value, d.Decimals);
            return d.Unit == "%" ? number + " %" : number + " " + d.Unit;
        }

        /// <summary>La cifra sin unidad.</summary>
        public static string Number(double value, int decimals)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return "—";
            if (Math.Abs(value) >= 10000) return NumberFormatter.Format(value, NotationStyle.SiPrefix, 1).ToUpperInvariant();
            return value.ToString(decimals <= 0 ? "0" : decimals == 1 ? "0.0" : "0.00", CultureInfo.InvariantCulture);
        }

        /// <summary>Horas sostenidas: "6 H", "3 D 07 H".</summary>
        public static string Hours(double hours)
        {
            if (double.IsNaN(hours) || hours < 0) return "—";
            long h = (long)Math.Floor(hours + 1e-9);
            long days = h / 24, rest = h % 24;
            return days > 0
                ? days.ToString(CultureInfo.InvariantCulture) + " D " + rest.ToString("00", CultureInfo.InvariantCulture) + " H"
                : rest.ToString(CultureInfo.InvariantCulture) + " H";
        }

        // ------------------------------------------------------------ Legado del repliegue

        public string LegacyKey => Key;

        public JsonObject CaptureLegacy()
        {
            if (LastMinute >= 0) Read(LastMinute);
            var closing = new RecordCampaign { Campaign = Campaign, Days = ClosedDays };
            var totals = new Dictionary<string, double>(_allTime, StringComparer.Ordinal);
            var marks = new Dictionary<string, RecordMark>(_marks, StringComparer.Ordinal);
            for (int i = 0; i < _lines.Count; i++)
            {
                RecordLine line = _lines[i];
                RecordDefinition d = line.Definition;
                if (d.Mode == RecordMode.Elapsed) closing.Hours = line.Value;
                if (d.Mode != RecordMode.Total && d.Mode != RecordMode.Elapsed) continue;
                closing.Set(d.Id, line.Value);
                totals[d.Id] = (totals.TryGetValue(d.Id, out double t) ? t : 0) + line.Value;
                if (line.HasBest && (!marks.TryGetValue(d.Id, out RecordMark m) || line.Best > m.Value))
                    marks[d.Id] = new RecordMark { Value = line.Best, Campaign = Campaign, Day = line.BestDay };
            }

            var history = new JsonArray();
            history.Add(CampaignJson(closing));
            for (int i = 0; i < _history.Count && i < HistoryCampaigns - 1; i++) history.Add(CampaignJson(_history[i]));
            return new JsonObject().Set("campaign", Campaign).Set("pastDays", PastDays + ClosedDays).Set("history", history).Set("totals", TotalsJson(totals))
                .Set("marks", MarksJson(marks));
        }

        public void ApplyLegacy(JsonObject legacy)
        {
            if (legacy == null) return;
            _campaign = Math.Max(1, legacy.GetInt("campaign", 0) + 1);
            ReadHistory(legacy);
            Revision++;
        }

        private void ReadHistory(JsonObject o)
        {
            _history.Clear();
            _allTime.Clear();
            _marks.Clear();
            PastDays = Math.Max(0, o.GetInt("pastDays", 0));
            JsonArray history = o.GetArray("history", true);
            for (int i = 0; history != null && i < history.Count && _history.Count < HistoryCampaigns; i++)
            {
                JsonObject h = history[i].AsObject();
                var c = new RecordCampaign
                {
                    Campaign = Math.Max(1, h.GetInt("c", 1)),
                    Days = Math.Max(0, h.GetInt("days", 0)),
                    Hours = Math.Max(0, h.GetDouble("h", 0)),
                };
                JsonObject t = h.Has("t") ? h.GetObject("t") : null;
                if (t != null)
                    foreach (string id in t.Keys)
                        if (Catalog.Get(id) != null) c.Set(id, SafeNumber.Sanitize(t.GetDouble(id)));
                _history.Add(c);
            }

            JsonObject totals = o.Has("totals") ? o.GetObject("totals") : null;
            if (totals != null)
                foreach (string id in totals.Keys)
                    if (Catalog.Get(id) != null) _allTime[id] = SafeNumber.Sanitize(totals.GetDouble(id));
            JsonObject marks = o.Has("marks") ? o.GetObject("marks") : null;
            if (marks != null)
            {
                foreach (string id in marks.Keys)
                {
                    if (Catalog.Get(id) == null) continue;
                    JsonObject m = marks.GetObject(id);
                    _marks[id] = new RecordMark { Value = SafeNumber.Sanitize(m.GetDouble("v", 0)), Campaign = m.GetInt("c", 1), Day = m.GetInt("d", 0) };
                }
            }
        }

        private static JsonObject CampaignJson(RecordCampaign c)
        {
            var t = new JsonObject();
            foreach (var pair in Sorted(c.Totals)) t.Set(pair.Key, pair.Value);
            return new JsonObject().Set("c", c.Campaign).Set("days", c.Days).Set("h", c.Hours).Set("t", t);
        }

        private static JsonObject TotalsJson(Dictionary<string, double> totals)
        {
            var o = new JsonObject();
            foreach (var pair in Sorted(totals)) o.Set(pair.Key, pair.Value);
            return o;
        }

        private static JsonObject MarksJson(Dictionary<string, RecordMark> marks)
        {
            var keys = new List<string>(marks.Keys);
            keys.Sort(string.CompareOrdinal);
            var o = new JsonObject();
            foreach (string id in keys)
            {
                RecordMark m = marks[id];
                o.Set(id, new JsonObject().Set("v", m.Value).Set("c", m.Campaign).Set("d", m.Day));
            }

            return o;
        }

        private static List<KeyValuePair<string, double>> Sorted(IEnumerable<KeyValuePair<string, double>> pairs)
        {
            var list = new List<KeyValuePair<string, double>>(pairs);
            list.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            return list;
        }

        // ------------------------------------------------------------ Guardado

        public string SaveKey => Key;

        public JsonObject CaptureState()
        {
            var lines = new JsonArray();
            for (int i = 0; i < _lines.Count; i++)
            {
                RecordLine l = _lines[i];
                var o = new JsonObject().Set("id", l.Definition.Id).Set("start", l.DayStart).Set("sum", l.ClosedSum);
                if (l.HasBest) o.Set("best", l.Best).Set("bestDay", l.BestDay);
                if (l.HasExtreme) o.Set("ext", l.Extreme).Set("extAt", l.ExtremeMinute);
                if (l.HasDayExtreme) o.Set("dayExt", l.DayExtreme);
                if (l.Definition.Mode == RecordMode.Streak) o.Set("streak", l.Streak).Set("longest", l.LongestStreak).Set("longestEnd", l.LongestEndDay);
                lines.Add(o);
            }

            var ids = new StringBuilder();
            for (int i = 0; i < _lines.Count; i++)
            {
                if (i > 0) ids.Append(',');
                ids.Append(_lines[i].Definition.Id);
            }

            var ledger = new JsonArray();
            var text = new StringBuilder();
            for (int i = 0; i < _ledger.Count; i++)
            {
                RecordDay day = _ledger[i];
                text.Clear();
                for (int k = 0; k < day.Values.Length; k++)
                {
                    if (k > 0) text.Append(',');
                    if (!double.IsNaN(day.Values[k])) text.Append(day.Values[k].ToString("R", CultureInfo.InvariantCulture));
                }

                ledger.Add(new JsonObject().Set("d", day.Day).Set("p", day.Partial).Set("v", text.ToString()));
            }

            var history = new JsonArray();
            for (int i = 0; i < _history.Count; i++) history.Add(CampaignJson(_history[i]));
            return new JsonObject()
                .Set("armed", Armed).Set("start", StartMinute).Set("campaign", Campaign).Set("day", Day).Set("open", DayOpenMinute).Set("partial", DayPartial)
                .Set("closed", ClosedDays).Set("reports", Reports).Set("last", LastReport)
                .Set("lines", lines).Set("ids", ids.ToString()).Set("ledger", ledger)
                .Set("pastDays", PastDays).Set("history", history).Set("totals", TotalsJson(_allTime)).Set("marks", MarksJson(_marks));
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            Armed = state.GetBool("armed", false);
            StartMinute = state.GetLong("start", StartMinute);
            _campaign = Math.Max(1, state.GetInt("campaign", 1));
            Day = state.GetInt("day", 0);
            DayOpenMinute = state.GetLong("open", 0);
            DayPartial = state.GetBool("partial", true);
            ClosedDays = Math.Max(0, state.GetInt("closed", 0));
            Reports = Math.Max(0, state.GetInt("reports", 0));
            LastReport = state.GetString("last", string.Empty);
            _broken.Clear();
            for (int i = 0; i < _lines.Count; i++) Clear(_lines[i]);
            var retired = new SortedSet<string>(StringComparer.Ordinal);
            JsonArray lines = state.GetArray("lines", true);
            for (int i = 0; lines != null && i < lines.Count; i++)
            {
                JsonObject o = lines[i].AsObject();
                string id = o.GetString("id", string.Empty);
                RecordLine l = LineOf(id);
                if (l == null)
                {
                    retired.Add(id);
                    continue;
                }

                l.DayStart = SafeNumber.Sanitize(o.GetDouble("start", 0));
                l.ClosedSum = SafeNumber.Sanitize(o.GetDouble("sum", 0));
                l.HasBest = o.Has("best");
                if (l.HasBest)
                {
                    l.Best = SafeNumber.Sanitize(o.GetDouble("best"));
                    l.BestDay = o.GetInt("bestDay", 0);
                }

                l.HasExtreme = o.Has("ext");
                if (l.HasExtreme)
                {
                    l.Extreme = SafeNumber.Sanitize(o.GetDouble("ext"));
                    l.ExtremeMinute = o.GetLong("extAt", 0);
                }

                l.HasDayExtreme = o.Has("dayExt");
                if (l.HasDayExtreme) l.DayExtreme = SafeNumber.Sanitize(o.GetDouble("dayExt"));
                l.Streak = Math.Max(0, o.GetInt("streak", 0));
                l.LongestStreak = Math.Max(0, o.GetInt("longest", 0));
                l.LongestEndDay = o.GetInt("longestEnd", 0);
            }

            // Una cifra nueva del catálogo en una partida antigua empieza la jornada con la lectura de la carga.
            _ledger.Clear();
            string[] savedIds = state.GetString("ids", string.Empty).Split(',');
            var map = new int[savedIds.Length];
            for (int k = 0; k < savedIds.Length; k++)
            {
                RecordLine l = LineOf(savedIds[k]);
                map[k] = l != null ? l.Definition.Index : -1;
            }

            int unreadable = 0;
            JsonArray ledger = state.GetArray("ledger", true);
            int skip = ledger != null ? Math.Max(0, ledger.Count - LedgerDays) : 0;
            for (int i = skip; ledger != null && i < ledger.Count; i++)
            {
                JsonObject o = ledger[i].AsObject();
                var values = new double[_lines.Count];
                for (int k = 0; k < values.Length; k++) values[k] = double.NaN;
                string[] parts = o.GetString("v", string.Empty).Split(',');
                for (int k = 0; k < parts.Length && k < map.Length; k++)
                {
                    if (map[k] < 0 || parts[k].Length == 0) continue;
                    if (double.TryParse(parts[k], NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && !double.IsInfinity(v)) values[map[k]] = v;
                    else unreadable++;
                }

                _ledger.Add(new RecordDay(o.GetInt("d", 0), o.GetBool("p", false), values));
            }

            ReadHistory(state);
            foreach (string id in retired) context.Warn("REGISTRO DE CAMPAÑA: CIFRA " + id + " RETIRADA DEL CATÁLOGO: DESCARTADA");
            if (unreadable > 0) context.Warn("REGISTRO DE CAMPAÑA: " + unreadable + " CIFRAS DEL DIARIO ILEGIBLES: QUEDAN EN BLANCO");
            Revision++;
        }

        private static void Clear(RecordLine l)
        {
            l.DayStart = 0;
            l.ClosedSum = 0;
            l.HasBest = false;
            l.Best = 0;
            l.BestDay = 0;
            l.HasExtreme = false;
            l.Extreme = 0;
            l.ExtremeMinute = 0;
            l.HasDayExtreme = false;
            l.DayExtreme = 0;
            l.Streak = 0;
            l.LongestStreak = 0;
            l.LongestEndDay = 0;
        }

        /// <summary>Un solo NaN para la huella.</summary>
        private static double Canon(double v) => double.IsNaN(v) ? double.NaN : v;

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Key).Add(Armed).Add(StartMinute).Add(Campaign).Add(Day).Add(DayOpenMinute).Add(DayPartial).Add(ClosedDays).Add(Reports);
            for (int i = 0; i < _lines.Count; i++)
            {
                RecordLine l = _lines[i];
                hasher.Add(l.DayStart).Add(l.ClosedSum).Add(l.HasBest).Add(l.Best).Add(l.BestDay).Add(l.HasExtreme).Add(l.Extreme).Add(l.ExtremeMinute)
                    .Add(l.HasDayExtreme).Add(l.DayExtreme).Add(l.Streak).Add(l.LongestStreak).Add(l.LongestEndDay);
            }

            hasher.Add(_ledger.Count);
            for (int i = 0; i < _ledger.Count; i++)
            {
                RecordDay day = _ledger[i];
                hasher.Add(day.Day).Add(day.Partial);
                for (int k = 0; k < day.Values.Length; k++) hasher.Add(Canon(day.Values[k]));
            }

            hasher.Add(PastDays).Add(_history.Count);
            for (int i = 0; i < _history.Count; i++)
            {
                RecordCampaign c = _history[i];
                hasher.Add(c.Campaign).Add(c.Days).Add(c.Hours);
                foreach (var pair in Sorted(c.Totals)) hasher.Add(pair.Key).Add(pair.Value);
            }

            foreach (var pair in Sorted(_allTime)) hasher.Add(pair.Key).Add(pair.Value);
            var marks = new List<string>(_marks.Keys);
            marks.Sort(string.CompareOrdinal);
            foreach (string id in marks) hasher.Add(id).Add(_marks[id].Value).Add(_marks[id].Campaign).Add(_marks[id].Day);
        }
    }
}
