using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Definitions;
using Retaguardia.Simulation.Trends;

namespace Retaguardia.Presentation
{
    /// <summary>Fila de una serie en la pestaña TENDENCIAS: último valor, variación, sentido, alarma y traza corta.</summary>
    public sealed class TrendRow
    {
        internal TrendRow(TrendDefinition definition, int seriesIndex)
        {
            Definition = definition;
            SeriesIndex = seriesIndex;
            Spark = new float[TrendModel.SparkPoints];
            for (int i = 0; i < Spark.Length; i++) Spark[i] = float.NaN;
        }

        public TrendDefinition Definition { get; }

        /// <summary>Posición de la serie en el registrador (<see cref="TrendState.Series"/>).</summary>
        public int SeriesIndex { get; }

        public string Id => Definition.Id;

        public string Name => Definition.Name;

        public string Abbr => Definition.Abbreviation;

        public double Latest { get; internal set; } = double.NaN;

        /// <summary>Variación sobre la ventana de ajuste de la resolución elegida.</summary>
        public double Delta { get; internal set; } = double.NaN;

        /// <summary>+1 en alza, -1 a la baja, 0 estable o sin datos.</summary>
        public int Direction { get; internal set; }

        /// <summary>El último valor está fuera del umbral de reglamento.</summary>
        public bool Alarm { get; internal set; }

        /// <summary>El ritmo actual lleva la serie hacia su umbral (sin haberlo cruzado aún).</summary>
        public bool Worsening { get; internal set; }

        public string ValueText { get; internal set; } = TrendFormat.NoData;

        public string DeltaText { get; internal set; } = string.Empty;

        public string DirectionText => Direction > 0 ? "ALZA" : Direction < 0 ? "BAJA" : "ESTABLE";

        /// <summary>Traza corta normalizada (0 abajo, 1 arriba; NaN en los huecos), de la más antigua a la más reciente.</summary>
        public float[] Spark { get; }

        public bool Selected { get; internal set; }
    }

    /// <summary>Bloque de filas de un área (INDUSTRIA, LOGÍSTICA, FRENTE, RETAGUARDIA, MANDO).</summary>
    public sealed class TrendBlock
    {
        internal TrendBlock(TrendGroup group)
        {
            Group = group;
            Label = TrendFormat.GroupLabel(group);
        }

        public TrendGroup Group { get; }

        public string Label { get; }

        public List<TrendRow> Rows { get; } = new List<TrendRow>();

        public int Alarms { get; internal set; }
    }

    /// <summary>Marca de un eje: posición normalizada (0..1) y rótulo.</summary>
    public struct TrendTick
    {
        public TrendTick(float at, string label)
        {
            At = at;
            Label = label;
        }

        public float At { get; }

        public string Label { get; }
    }

    /// <summary>
    /// Gráfica de la serie elegida: puntos normalizados en la ventana fija de la resolución (el borde derecho es el último
    /// minuto medido), escala vertical con marcas redondas, umbral, recta de ajuste y serie de comparación opcional con su
    /// propia escala. Las matrices se reutilizan; <see cref="Count"/> dice cuántos puntos valen.
    /// </summary>
    public sealed class TrendChart
    {
        internal float[] Xs = new float[0];
        internal float[] Ys = new float[0];
        internal float[] Overlay = new float[0];

        public int Count { get; internal set; }

        public float X(int i) => Xs[i];

        /// <summary>Altura normalizada del punto (NaN en un hueco).</summary>
        public float Y(int i) => Ys[i];

        /// <summary>Altura normalizada de la serie de comparación en el mismo instante (NaN sin comparación o en un hueco).</summary>
        public float OverlayY(int i) => HasOverlay ? Overlay[i] : float.NaN;

        public bool HasOverlay { get; internal set; }

        public double Min { get; internal set; } = double.NaN;

        public double Max { get; internal set; } = double.NaN;

        public double Mean { get; internal set; } = double.NaN;

        /// <summary>Límites de la escala vertical (redondeados a la marca).</summary>
        public double AxisLow { get; internal set; }

        public double AxisHigh { get; internal set; } = 1;

        public List<TrendTick> ValueTicks { get; } = new List<TrendTick>();

        public List<TrendTick> TimeTicks { get; } = new List<TrendTick>();

        public bool HasThreshold { get; internal set; }

        public float ThresholdY { get; internal set; } = float.NaN;

        /// <summary>Recta de ajuste sobre la ventana de la resolución (extremos normalizados).</summary>
        public bool HasFit { get; internal set; }

        public float FitX0 { get; internal set; }

        public float FitY0 { get; internal set; }

        public float FitX1 { get; internal set; }

        public float FitY1 { get; internal set; }

        /// <summary>Pendiente del ajuste por hora de campaña, en la unidad de la serie.</summary>
        public double SlopePerHour { get; internal set; } = double.NaN;

        public long FirstMinute { get; internal set; }

        public long LastMinute { get; internal set; } = -1;

        public long SpanMinutes { get; internal set; }
    }

    /// <summary>Pronóstico de umbral de la serie elegida.</summary>
    public enum TrendForecast
    {
        /// <summary>Serie sin umbral de reglamento.</summary>
        NoThreshold = 0,

        /// <summary>Sin muestras suficientes para el ajuste.</summary>
        Insufficient = 1,

        /// <summary>Ya fuera del umbral.</summary>
        Breached = 2,

        /// <summary>Al ritmo actual cruza el umbral dentro del horizonte.</summary>
        Approaching = 3,

        /// <summary>Al ritmo actual no lo cruza dentro del horizonte.</summary>
        Clear = 4,
    }

    /// <summary>
    /// Pestaña TENDENCIAS (0.0.74): lee el registrador de tendencias (<see cref="TrendState"/>) y prepara filas por área,
    /// la gráfica de la serie elegida con su escala, umbral y ajuste lineal, el pronóstico de cruce de umbral y la lectura
    /// del cursor. Solo rehace cifras y textos cuando el registrador mide una muestra nueva o cambia la selección.
    /// </summary>
    public sealed class TrendModel
    {
        public const int SparkPoints = 48;

        /// <summary>Horizonte del pronóstico de umbral, en horas de campaña.</summary>
        public const double ForecastHorizonHours = 7 * 24;

        /// <summary>Variación relativa por debajo de la cual una serie se da por estable.</summary>
        public const double SteadyFraction = 0.02;

        private readonly List<TrendBlock> _blocks = new List<TrendBlock>();
        private readonly List<TrendRow> _rows = new List<TrendRow>();
        private TrendState _state;
        private int _builtRevision = -1;
        private int _selectionRevision;
        private int _builtSelection = -1;
        private int _resolution;
        private string _selected;
        private string _compare;
        private int _hover = -1;

        public bool Available { get; private set; }

        public string Status { get; private set; } = "REGISTRADOR DE TENDENCIAS SIN ENLACE";

        public IReadOnlyList<TrendBlock> Blocks => _blocks;

        public IReadOnlyList<TrendRow> Rows => _rows;

        public IReadOnlyList<TrendDefinition> Resolutions => _state != null ? _state.Catalog.Resolutions : (IReadOnlyList<TrendDefinition>)Array.Empty<TrendDefinition>();

        public int ResolutionIndex => _resolution;

        public TrendDefinition Resolution => _state != null && _resolution < _state.Tracks.Count ? _state.Tracks[_resolution].Resolution : null;

        public TrendRow Selected { get; private set; }

        public TrendRow Compare { get; private set; }

        public TrendChart Chart { get; } = new TrendChart();

        public TrendForecast Forecast { get; private set; }

        public string ForecastText { get; private set; } = string.Empty;

        /// <summary>Minuto de campaña previsto para el cruce (-1 si no procede).</summary>
        public long ForecastMinute { get; private set; } = -1;

        public string StatsText { get; private set; } = string.Empty;

        public string SlopeText { get; private set; } = string.Empty;

        public string HeaderText { get; private set; } = string.Empty;

        public string SpanText { get; private set; } = string.Empty;

        public string AlarmText { get; private set; } = string.Empty;

        public int Alarms { get; private set; }

        /// <summary>Muestra bajo el cursor (-1 sin cursor).</summary>
        public int Hover => _hover;

        public string HoverText { get; private set; } = string.Empty;

        /// <summary>Sube cada vez que cambian cifras o textos; la vista repinta solo entonces.</summary>
        public int Revision { get; private set; }

        /// <summary>Recuentos de trabajo, para medir el coste.</summary>
        public long Rebuilds { get; private set; }

        public void Refresh(GameManager game)
        {
            TrendState state = null;
            if (game != null) game.Context.Services.TryGet(out state);
            Refresh(state);
        }

        /// <summary>Lee un registrador concreto (null lo desenlaza).</summary>
        public void Refresh(TrendState state)
        {
            if (!ReferenceEquals(state, _state)) Bind(state);
            if (_state == null) return;
            if (_builtRevision == _state.Revision && _builtSelection == _selectionRevision) return;
            Rebuild();
        }

        /// <summary>Elige resolución por índice (0 = la más fina). Sin registrador enlazado se recuerda y se valida al enlazar.</summary>
        public bool SelectResolution(int index)
        {
            if (index < 0 || index == _resolution || (_state != null && index >= _state.Tracks.Count)) return false;
            _resolution = index;
            _hover = -1;
            _selectionRevision++;
            return true;
        }

        /// <summary>Pasa a la resolución siguiente (cíclica).</summary>
        public void CycleResolution()
        {
            if (_state == null || _state.Tracks.Count == 0) return;
            SelectResolution((_resolution + 1) % _state.Tracks.Count);
        }

        /// <summary>Lleva una serie a la gráfica. Sin registrador enlazado se recuerda y se valida al enlazar.</summary>
        public bool Select(string seriesId)
        {
            if (string.IsNullOrEmpty(seriesId) || seriesId == _selected || (_state != null && _state.Catalog.SeriesOf(seriesId) == null)) return false;
            _selected = seriesId;
            if (_compare == seriesId) _compare = null;
            _selectionRevision++;
            Picks++;
            return true;
        }

        /// <summary>Series llevadas a la gráfica por el mando (la instrucción inicial las observa).</summary>
        public int Picks { get; private set; }

        /// <summary>Superpone otra serie con su propia escala; null o la misma serie la retiran.</summary>
        public bool SetCompare(string seriesId)
        {
            string next = seriesId != null && seriesId != _selected && (_state == null || _state.Catalog.SeriesOf(seriesId) != null) ? seriesId : null;
            if (next == _compare) return false;
            _compare = next;
            _selectionRevision++;
            return true;
        }

        /// <summary>Mueve la selección a la fila anterior o siguiente.</summary>
        public void Step(int direction)
        {
            if (_rows.Count == 0) return;
            int at = Selected != null ? _rows.IndexOf(Selected) : 0;
            at = ((at + Math.Sign(direction)) % _rows.Count + _rows.Count) % _rows.Count;
            Select(_rows[at].Id);
        }

        /// <summary>Cursor sobre la gráfica en posición normalizada (0 izquierda, 1 derecha); fuera de rango lo retira.</summary>
        public void HoverAt(float x)
        {
            int next = -1;
            if (x >= 0 && x <= 1 && Chart.Count > 0)
            {
                float best = float.MaxValue;
                for (int i = 0; i < Chart.Count; i++)
                {
                    float d = Math.Abs(Chart.Xs[i] - x);
                    if (d < best)
                    {
                        best = d;
                        next = i;
                    }
                }
            }

            if (next == _hover) return;
            _hover = next;
            BuildHover();
            Revision++;
        }

        private void Bind(TrendState state)
        {
            _state = state;
            _blocks.Clear();
            _rows.Clear();
            Selected = null;
            Compare = null;
            _hover = -1;
            _builtRevision = -1;
            Available = state != null;
            if (state == null)
            {
                Status = "REGISTRADOR DE TENDENCIAS SIN ENLACE";
                Revision++;
                return;
            }

            if (_resolution >= state.Tracks.Count) _resolution = 0;
            foreach (TrendGroup group in (TrendGroup[])Enum.GetValues(typeof(TrendGroup)))
            {
                var block = new TrendBlock(group);
                for (int i = 0; i < state.Series.Count; i++)
                {
                    if (state.Series[i].Group != group) continue;
                    var row = new TrendRow(state.Series[i], i);
                    block.Rows.Add(row);
                    _rows.Add(row);
                }

                if (block.Rows.Count > 0) _blocks.Add(block);
            }

            if (_selected == null || state.Catalog.SeriesOf(_selected) == null) _selected = _rows.Count > 0 ? _rows[0].Id : null;
            if (_compare != null && state.Catalog.SeriesOf(_compare) == null) _compare = null;
            Status = state.Unresolved.Count == 0
                ? "REGISTRADOR EN SERVICIO: " + state.Series.Count + " SERIES"
                : "REGISTRADOR EN SERVICIO: " + (state.Series.Count - state.Unresolved.Count) + " DE " + state.Series.Count + " SERIES CON INDICADOR";
        }

        private void Rebuild()
        {
            Rebuilds++;
            _builtRevision = _state.Revision;
            _builtSelection = _selectionRevision;
            TrendTrack track = _state.Tracks[_resolution];
            TrendDefinition res = track.Resolution;
            int fit = Math.Max(2, res.FitSamples);

            Alarms = 0;
            for (int b = 0; b < _blocks.Count; b++)
            {
                TrendBlock block = _blocks[b];
                block.Alarms = 0;
                for (int r = 0; r < block.Rows.Count; r++)
                {
                    TrendRow row = block.Rows[r];
                    BuildRow(row, track, fit);
                    row.Selected = row.Id == _selected;
                    if (row.Selected) Selected = row;
                    if (row.Alarm) block.Alarms++;
                }

                Alarms += block.Alarms;
            }

            Compare = null;
            if (_compare != null)
            {
                for (int i = 0; i < _rows.Count; i++)
                {
                    if (_rows[i].Id == _compare) Compare = _rows[i];
                }
            }

            AlarmText = Alarms == 0 ? "SIN INDICADORES EN ALARMA" : Alarms == 1 ? "1 INDICADOR EN ALARMA" : Alarms + " INDICADORES EN ALARMA";
            HeaderText = "RESOLUCIÓN " + res.Name + " · " + res.Abbreviation + " · MUESTRA CADA " + TrendFormat.Interval(res.IntervalMinutes);
            SpanText = track.Count == 0
                ? "SIN MUESTRAS"
                : track.Count + " DE " + track.Capacity + " MUESTRAS · ÚLTIMA " + new CampaignTime(track.LastMinute * 60);
            BuildChart(track, fit);
            if (_hover >= Chart.Count) _hover = -1;
            BuildHover();
            Revision++;
        }

        private static void BuildRow(TrendRow row, TrendTrack track, int fit)
        {
            TrendDefinition d = row.Definition;
            int s = row.SeriesIndex;
            int n = track.Count;
            double latest = n > 0 ? track.Value(s, n - 1) : double.NaN;
            row.Latest = latest;
            row.ValueText = TrendFormat.Value(d, latest, true);
            row.Alarm = !double.IsNaN(latest) && d.Alarming(latest);

            int from = Math.Max(0, n - fit);
            double earlier = double.NaN;
            for (int i = from; i < n - 1 && double.IsNaN(earlier); i++) earlier = track.Value(s, i);
            row.Delta = double.IsNaN(latest) || double.IsNaN(earlier) ? double.NaN : latest - earlier;
            row.Direction = TrendMath.Direction(row.Delta, latest, earlier);
            row.DeltaText = double.IsNaN(row.Delta) ? string.Empty : TrendFormat.Signed(d, row.Delta);

            row.Worsening = false;
            if (!row.Alarm && d.HasThreshold && TrendMath.Fit(track, s, Math.Max(0, n - fit), n, out double slope, out _, out _) && !double.IsNaN(latest))
            {
                row.Worsening = d.HasWarnBelow ? slope < 0 : slope > 0;
                if (row.Worsening)
                {
                    double minutes = (d.Threshold - latest) / slope;
                    row.Worsening = minutes > 0 && minutes <= ForecastHorizonHours * 60;
                }
            }

            TrendMath.Spark(track, s, d, row.Spark);
        }

        private void BuildChart(TrendTrack track, int fit)
        {
            TrendChart c = Chart;
            c.ValueTicks.Clear();
            c.TimeTicks.Clear();
            c.HasFit = false;
            c.HasOverlay = false;
            c.HasThreshold = false;
            c.ThresholdY = float.NaN;
            c.SlopePerHour = double.NaN;
            c.Min = c.Max = c.Mean = double.NaN;
            int n = track.Count;
            if (c.Xs.Length < track.Capacity)
            {
                c.Xs = new float[track.Capacity];
                c.Ys = new float[track.Capacity];
                c.Overlay = new float[track.Capacity];
            }

            c.Count = n;
            c.SpanMinutes = (long)track.IntervalMinutes * Math.Max(1, track.Capacity - 1);
            c.LastMinute = track.LastMinute;
            c.FirstMinute = track.LastMinute - c.SpanMinutes;
            Forecast = TrendForecast.Insufficient;
            ForecastMinute = -1;
            ForecastText = string.Empty;
            StatsText = string.Empty;
            SlopeText = string.Empty;
            TrendRow row = Selected;
            if (row == null || n == 0)
            {
                ForecastText = "SIN MUESTRAS DEL REGISTRADOR";
                return;
            }

            TrendDefinition d = row.Definition;
            int s = row.SeriesIndex;
            double min = double.PositiveInfinity, max = double.NegativeInfinity, sum = 0;
            int valid = 0;
            for (int i = 0; i < n; i++)
            {
                double v = track.Value(s, i);
                c.Xs[i] = (float)((track.MinuteAt(i) - c.FirstMinute) / (double)c.SpanMinutes);
                if (double.IsNaN(v)) continue;
                if (v < min) min = v;
                if (v > max) max = v;
                sum += v;
                valid++;
            }

            if (valid > 0)
            {
                c.Min = min;
                c.Max = max;
                c.Mean = sum / valid;
            }

            double low = valid > 0 ? min : 0, high = valid > 0 ? max : 1;
            if (d.ZeroBased && low > 0) low = 0;
            if (d.ZeroBased && high < 0) high = 0;
            if (d.HasThreshold)
            {
                low = Math.Min(low, d.Threshold);
                high = Math.Max(high, d.Threshold);
            }

            TrendMath.Axis(low, high, 4, out double axisLow, out double axisHigh, out double step);
            c.AxisLow = axisLow;
            c.AxisHigh = axisHigh;
            for (double t = axisLow; t <= axisHigh + step * 1e-6; t += step)
            {
                c.ValueTicks.Add(new TrendTick(Norm(t, axisLow, axisHigh), TrendFormat.Value(d, Math.Abs(t) < step * 1e-9 ? 0 : t, false)));
            }

            for (int i = 0; i < n; i++)
            {
                double v = track.Value(s, i);
                c.Ys[i] = double.IsNaN(v) ? float.NaN : Norm(v, axisLow, axisHigh);
            }

            if (d.HasThreshold)
            {
                c.HasThreshold = true;
                c.ThresholdY = Norm(d.Threshold, axisLow, axisHigh);
            }

            BuildTimeTicks(c, track.IntervalMinutes);
            BuildOverlay(c, track);

            StatsText = valid == 0
                ? "SIN DATOS EN LA VENTANA"
                : "MÍN. " + TrendFormat.Value(d, min, false) + " · MÁX. " + TrendFormat.Value(d, max, false) + " · MEDIA " + TrendFormat.Value(d, c.Mean, false) + " " + d.Unit;

            int from = Math.Max(0, n - fit);
            if (!TrendMath.Fit(track, s, from, n, out double slope, out double intercept, out int used))
            {
                Forecast = d.HasThreshold ? TrendForecast.Insufficient : TrendForecast.NoThreshold;
                SlopeText = "AJUSTE: MUESTRAS INSUFICIENTES";
                ForecastText = d.HasThreshold ? "PRONÓSTICO DE UMBRAL: MUESTRAS INSUFICIENTES" : "SIN UMBRAL DE REGLAMENTO";
                if (d.HasThreshold && row.Alarm) Breached(track, s, d);
                return;
            }

            // Recta de ajuste: x en minutos relativos al último instante medido.
            long x0 = track.MinuteAt(from) - track.LastMinute;
            c.HasFit = true;
            c.FitX0 = (float)((track.MinuteAt(from) - c.FirstMinute) / (double)c.SpanMinutes);
            c.FitX1 = 1f;
            c.FitY0 = Norm(intercept + slope * x0, axisLow, axisHigh);
            c.FitY1 = Norm(intercept, axisLow, axisHigh);
            c.SlopePerHour = slope * 60;
            SlopeText = "RITMO " + TrendFormat.Signed(d, c.SlopePerHour) + " " + d.Unit + " POR HORA · AJUSTE SOBRE " + used + " MUESTRAS";

            if (!d.HasThreshold)
            {
                Forecast = TrendForecast.NoThreshold;
                ForecastText = "SIN UMBRAL DE REGLAMENTO";
                return;
            }

            double latest = row.Latest;
            if (row.Alarm)
            {
                Breached(track, s, d);
                return;
            }

            double reference = double.IsNaN(latest) ? intercept : latest;
            bool toward = d.HasWarnBelow ? slope < 0 : slope > 0;
            double minutes = toward ? (d.Threshold - reference) / slope : double.PositiveInfinity;
            if (toward && minutes > 0 && minutes <= ForecastHorizonHours * 60)
            {
                Forecast = TrendForecast.Approaching;
                ForecastMinute = track.LastMinute + (long)Math.Ceiling(minutes);
                ForecastText = "UMBRAL DE " + TrendFormat.Value(d, d.Threshold, true) + " PREVISTO EN " + TrendFormat.Hours(minutes / 60.0)
                    + " (" + new CampaignTime(ForecastMinute * 60) + ")";
            }
            else
            {
                Forecast = TrendForecast.Clear;
                ForecastText = "SIN RIESGO DE UMBRAL AL RITMO ACTUAL";
            }
        }

        private void Breached(TrendTrack track, int s, TrendDefinition d)
        {
            Forecast = TrendForecast.Breached;
            int start = track.Count - 1;
            while (start > 0)
            {
                double v = track.Value(s, start - 1);
                if (double.IsNaN(v) || !d.Alarming(v)) break;
                start--;
            }

            ForecastMinute = track.MinuteAt(start);
            ForecastText = (d.HasWarnBelow ? "BAJO EL UMBRAL DE " : "SOBRE EL UMBRAL DE ") + TrendFormat.Value(d, d.Threshold, true)
                + (start == 0 && track.Count == track.Capacity ? " DESDE ANTES DE " : " DESDE ") + new CampaignTime(ForecastMinute * 60);
        }

        private static void BuildTimeTicks(TrendChart c, int interval)
        {
            long step = c.SpanMinutes <= 36 * 60 ? 240 : c.SpanMinutes <= 8 * 1440 ? 1440 : 2880;
            if (step < interval) step = interval;
            long first = (c.FirstMinute + step - 1) / step * step;
            if (first < 0) first = 0;
            for (long m = first; m <= c.LastMinute; m += step)
            {
                var t = new CampaignTime(m * 60);
                string label = step < 1440
                    ? t.Hour.ToString("00", CultureInfo.InvariantCulture) + ":00"
                    : "D+" + t.Day.ToString(CultureInfo.InvariantCulture);
                c.TimeTicks.Add(new TrendTick((float)((m - c.FirstMinute) / (double)c.SpanMinutes), label));
            }
        }

        private void BuildOverlay(TrendChart c, TrendTrack track)
        {
            if (Compare == null) return;
            int s = Compare.SeriesIndex;
            double min = double.PositiveInfinity, max = double.NegativeInfinity;
            for (int i = 0; i < c.Count; i++)
            {
                double v = track.Value(s, i);
                if (double.IsNaN(v)) continue;
                if (v < min) min = v;
                if (v > max) max = v;
            }

            if (double.IsInfinity(min)) return;
            if (Compare.Definition.ZeroBased && min > 0) min = 0;
            TrendMath.Axis(min, max, 4, out double low, out double high, out _);
            for (int i = 0; i < c.Count; i++)
            {
                double v = track.Value(s, i);
                c.Overlay[i] = double.IsNaN(v) ? float.NaN : Norm(v, low, high);
            }

            c.HasOverlay = true;
        }

        private void BuildHover()
        {
            if (_hover < 0 || Selected == null || _state == null || _hover >= Chart.Count)
            {
                HoverText = string.Empty;
                return;
            }

            TrendTrack track = _state.Tracks[_resolution];
            double v = track.Value(Selected.SeriesIndex, _hover);
            string text = new CampaignTime(track.MinuteAt(_hover) * 60) + " · " + Selected.Abbr + " " + TrendFormat.Value(Selected.Definition, v, true);
            if (Compare != null) text += " · " + Compare.Abbr + " " + TrendFormat.Value(Compare.Definition, track.Value(Compare.SeriesIndex, _hover), true);
            HoverText = text;
        }

        private static float Norm(double v, double low, double high) => high > low ? (float)((v - low) / (high - low)) : 0.5f;
    }

    /// <summary>Cálculo de la pestaña TENDENCIAS: escala, ajuste lineal, sentido y traza corta.</summary>
    public static class TrendMath
    {
        private static readonly double[] Steps = { 1, 2, 2.5, 5, 10 };

        /// <summary>Escala con marcas redondas (1, 2, 2,5 o 5 por potencia de diez) que cubre [low, high].</summary>
        public static void Axis(double low, double high, int ticks, out double axisLow, out double axisHigh, out double step)
        {
            if (double.IsNaN(low) || double.IsNaN(high) || double.IsInfinity(low) || double.IsInfinity(high))
            {
                low = 0;
                high = 1;
            }

            if (high < low)
            {
                double t = low;
                low = high;
                high = t;
            }

            if (high - low < 1e-9)
            {
                double pad = Math.Abs(high) > 1e-9 ? Math.Abs(high) * 0.1 : 1;
                low -= pad;
                high += pad;
            }

            double raw = (high - low) / Math.Max(1, ticks);
            double magnitude = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            step = magnitude;
            for (int i = 0; i < Steps.Length; i++)
            {
                step = Steps[i] * magnitude;
                if (step >= raw - raw * 1e-9) break;
            }

            axisLow = Math.Floor(low / step + 1e-9) * step;
            axisHigh = Math.Ceiling(high / step - 1e-9) * step;
            if (axisHigh <= axisLow) axisHigh = axisLow + step;
        }

        /// <summary>
        /// Mínimos cuadrados sobre las muestras [from, to) de la serie, con x en minutos relativos al último instante del
        /// registro: <paramref name="intercept"/> es el valor ajustado en ese instante y <paramref name="slope"/> la
        /// pendiente por minuto. Hace falta un mínimo de dos muestras válidas.
        /// </summary>
        public static bool Fit(TrendTrack track, int series, int from, int to, out double slope, out double intercept, out int used)
        {
            slope = double.NaN;
            intercept = double.NaN;
            used = 0;
            double sx = 0, sy = 0, sxx = 0, sxy = 0;
            for (int i = Math.Max(0, from); i < Math.Min(to, track.Count); i++)
            {
                double y = track.Value(series, i);
                if (double.IsNaN(y)) continue;
                double x = track.MinuteAt(i) - track.LastMinute;
                sx += x;
                sy += y;
                sxx += x * x;
                sxy += x * y;
                used++;
            }

            if (used < 2) return false;
            double den = used * sxx - sx * sx;
            if (Math.Abs(den) < 1e-12) return false;
            slope = (used * sxy - sx * sy) / den;
            intercept = (sy - slope * sx) / used;
            return true;
        }

        /// <summary>Sentido de una variación con banda muerta relativa (<see cref="TrendModel.SteadyFraction"/>).</summary>
        public static int Direction(double delta, double latest, double earlier)
        {
            if (double.IsNaN(delta)) return 0;
            double reference = Math.Max(Math.Abs(latest), Math.Abs(earlier));
            double dead = Math.Max(1e-9, reference * TrendModel.SteadyFraction);
            return delta > dead ? 1 : delta < -dead ? -1 : 0;
        }

        /// <summary>Traza corta: la ventana completa en tramos iguales, media de cada tramo, normalizada a su propio rango.</summary>
        public static void Spark(TrendTrack track, int series, TrendDefinition d, float[] into)
        {
            int points = into.Length;
            int n = track.Count;
            int capacity = track.Capacity;
            double min = double.PositiveInfinity, max = double.NegativeInfinity;
            for (int p = 0; p < points; p++)
            {
                // Tramo p de la ventana fija: muestras cronológicas [a, b) contadas desde el final del registro.
                int a = (int)((long)p * capacity / points) - (capacity - n);
                int b = (int)((long)(p + 1) * capacity / points) - (capacity - n);
                double sum = 0;
                int k = 0;
                for (int i = Math.Max(0, a); i < Math.Min(n, b); i++)
                {
                    double v = track.Value(series, i);
                    if (double.IsNaN(v)) continue;
                    sum += v;
                    k++;
                }

                double mean = k > 0 ? sum / k : double.NaN;
                into[p] = (float)mean;
                if (k == 0) continue;
                if (mean < min) min = mean;
                if (mean > max) max = mean;
            }

            if (double.IsInfinity(min)) return;
            if (d.ZeroBased && min > 0) min = 0;
            double span = max - min;
            for (int p = 0; p < points; p++)
            {
                if (float.IsNaN(into[p])) continue;
                into[p] = span > 1e-12 ? (float)((into[p] - min) / span) : 0.5f;
            }
        }
    }

    /// <summary>Rótulos de la pestaña TENDENCIAS.</summary>
    public static class TrendFormat
    {
        public const string NoData = "S/D";

        public static string GroupLabel(TrendGroup group)
        {
            switch (group)
            {
                case TrendGroup.Industry: return "INDUSTRIA";
                case TrendGroup.Logistics: return "LOGÍSTICA";
                case TrendGroup.Front: return "FRENTE";
                case TrendGroup.Rear: return "RETAGUARDIA";
                default: return "MANDO";
            }
        }

        /// <summary>Valor con los decimales de la serie (y su unidad si se pide); S/D sin dato.</summary>
        public static string Value(TrendDefinition d, double v, bool unit)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return NoData;
            string text = Math.Abs(v) >= 100000 ? NumberFormatter.Format(v) : v.ToString("F" + d.Decimals, CultureInfo.InvariantCulture);
            return unit && d.Unit.Length > 0 ? text + " " + d.Unit : text;
        }

        public static string Signed(TrendDefinition d, double v)
        {
            string text = Value(d, Math.Abs(v), false);
            if (text == Value(d, 0, false)) return "±" + text;
            return (v < 0 ? "-" : "+") + text;
        }

        public static string Interval(int minutes) =>
            minutes % 1440 == 0 ? (minutes / 1440) + " D" : minutes % 60 == 0 ? (minutes / 60) + " H" : minutes + " MIN";

        public static string Hours(double hours)
        {
            if (hours < 1) return Math.Max(1, (int)Math.Ceiling(hours * 60)).ToString(CultureInfo.InvariantCulture) + " MIN";
            if (hours < 48) return hours.ToString("F1", CultureInfo.InvariantCulture) + " H";
            return (hours / 24).ToString("F1", CultureInfo.InvariantCulture) + " D";
        }
    }
}
