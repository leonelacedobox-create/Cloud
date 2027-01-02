using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Ammunition;
using Retaguardia.Combat.Endurance;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Presentation
{
    /// <summary>Calibre del sector seleccionado en el panel del tiempo restante de combate.</summary>
    public sealed class EnduranceCaliberRow
    {
        /// <summary>"7.62 MM · 2 ESCUADRAS" o "9 MM · ARMA PERSONAL · 3 ESCUADRAS".</summary>
        public string Title { get; internal set; } = string.Empty;

        /// <summary>"A MANO 1 480 · DEPÓSITO 6 000 · EN CAMINO 4 800 (EL CONVOY 14, LLEGADA EN 1 H 40 MIN)".</summary>
        public string StockText { get; internal set; } = string.Empty;

        /// <summary>"CONSUMO 188 DISPAROS/H (ÚLTIMAS 3 H) · ÚLTIMA HORA 240 · FUEGO DE POSICIÓN 80/H".</summary>
        public string RateText { get; internal set; } = string.Empty;

        /// <summary>"40 H · SOLO CON LO QUE HAY EN EL SECTOR 31 H · PREVISIÓN CON EL PERFIL DE 24 H 37 H".</summary>
        public string HoursText { get; internal set; } = string.Empty;

        /// <summary>Horas de fuego del calibre contando lo que llega (infinito sin consumo).</summary>
        public double Hours { get; internal set; }

        /// <summary>Horas respecto del horizonte de 72 h, para la barra (0–1).</summary>
        public double Fill { get; internal set; }

        /// <summary>El calibre que antes se agota en el sector.</summary>
        public bool Limiting { get; internal set; }

        /// <summary>Nivel que le correspondería al sector si limitara este calibre.</summary>
        public EnduranceLevel Level { get; internal set; }

        /// <summary>Por debajo del suelo de AJUSTADO.</summary>
        public bool Warning { get; internal set; }

        /// <summary>Crítico o agotándose.</summary>
        public bool Alert { get; internal set; }
    }

    /// <summary>Escuadra en posición con sus minutos de fuego a mano.</summary>
    public sealed class EnduranceSquadRow
    {
        /// <summary>"AMP-1/PN".</summary>
        public string Callsign { get; internal set; } = string.Empty;

        /// <summary>"7.62 MM · 380 DISPAROS A MANO · 2 H 10 MIN DE FUEGO SIN REPOSICIÓN".</summary>
        public string Text { get; internal set; } = string.Empty;

        /// <summary>Menos de una hora de fuego a mano.</summary>
        public bool Low { get; internal set; }
    }

    /// <summary>Línea del resumen del frente: un sector con su tiempo y nivel.</summary>
    public sealed class EnduranceSectorRow
    {
        /// <summary>"ZI".</summary>
        public string Callsign { get; internal set; } = string.Empty;

        /// <summary>"40 H · AJUSTADO · LIMITA 7.62".</summary>
        public string Text { get; internal set; } = string.Empty;

        public EnduranceLevel Level { get; internal set; }

        /// <summary>Sector sin seguimiento (caído o sin escuadras).</summary>
        public bool Idle { get; internal set; }

        public bool Selected { get; internal set; }
    }

    /// <summary>
    /// Panel "TIEMPO RESTANTE DE COMBATE" de la pestaña FRENTE (0.0.48): horas y minutos de fuego que le
    /// quedan al sector seleccionado al consumo actual, contando la munición a mano, el depósito del puesto
    /// y lo que va en camino; desglose por calibre con el que limita, previsión con el perfil de 24 h,
    /// minutos de fuego de cada escuadra, historial de 24 h, umbrales y resumen de todo el frente.
    /// </summary>
    public sealed class EndurancePanel
    {
        private readonly List<EnduranceCaliberRow> _calibers = new List<EnduranceCaliberRow>();
        private readonly List<EnduranceSquadRow> _squads = new List<EnduranceSquadRow>();
        private readonly List<EnduranceSectorRow> _front = new List<EnduranceSectorRow>();
        private double[] _trend = new double[EnduranceState.TrendHours];

        public bool Visible { get; private set; }

        /// <summary>El sector tiene escuadras en posición y no ha caído.</summary>
        public bool Tracked { get; private set; }

        public EnduranceLevel Level { get; private set; }

        /// <summary>"AJUSTADO".</summary>
        public string LevelLabel { get; private set; } = string.Empty;

        /// <summary>"40 H" o "6 H 53 MIN".</summary>
        public string HoursText { get; private set; } = string.Empty;

        /// <summary>"AL CONSUMO ACTUAL CONTANDO LO QUE VA EN CAMINO · AJUSTADO DESDE HACE 2 H · AGOTAMIENTO HACIA LAS D+3 06:40".</summary>
        public string HeaderText { get; private set; } = string.Empty;

        /// <summary>Detalle del calibre que limita (el mismo texto que el parte).</summary>
        public string LimitText { get; private set; } = string.Empty;

        /// <summary>"PREVISIÓN CON EL PERFIL DE FUEGO DE 24 H: 37 H (LIMITA 7.62 MM) · SOLO CON LO QUE HAY EN EL SECTOR: 31 H".</summary>
        public string ForecastText { get; private set; } = string.Empty;

        /// <summary>Horas del sector respecto del horizonte de 72 h (0–1).</summary>
        public double Fill { get; private set; }

        /// <summary>Suelos de AJUSTADO, BAJO y CRÍTICO respecto del horizonte, para las marcas de la barra.</summary>
        public double TightMark { get; private set; }

        public double LowMark { get; private set; }

        public double CriticalMark { get; private set; }

        /// <summary>"SOSTENIDO DESDE 48 H (VUELVE CON 60 H) · AJUSTADO DESDE 24 H (28 H) · …".</summary>
        public string ThresholdText { get; private set; } = string.Empty;

        /// <summary>Horas al cierre de cada una de las últimas 24 h (−1 sin dato), de la más antigua a la última.</summary>
        public IReadOnlyList<double> Trend => _trend;

        /// <summary>Tope de la gráfica del historial.</summary>
        public double TrendCap => EnduranceState.TrendCap;

        /// <summary>"ÚLTIMAS 24 H: MÍNIMO 6 H 53 MIN HACE 9 H · AHORA 52 H".</summary>
        public string TrendText { get; private set; } = string.Empty;

        /// <summary>"DESDE EL ENLACE: 4 AVISOS · 1 VEZ EN CRÍTICO · PEOR NIVEL CRÍTICO".</summary>
        public string HistoryText { get; private set; } = string.Empty;

        /// <summary>"CONSUMO MEDIDO EN VENTANAS DE 10 MIN DE LAS ÚLTIMAS 3 H; COMO MÍNIMO EL FUEGO DE POSICIÓN (NOCHE ×1,5)".</summary>
        public string MethodText { get; private set; } = string.Empty;

        /// <summary>"FRENTE: 4 SOSTENIDO · 1 AJUSTADO · 1 CRÍTICO · PEOR CE 6 H 53 MIN".</summary>
        public string FrontText { get; private set; } = string.Empty;

        /// <summary>Sector seleccionado en crítico o peor.</summary>
        public bool Alert { get; private set; }

        public IReadOnlyList<EnduranceCaliberRow> Calibers => _calibers;

        public IReadOnlyList<EnduranceSquadRow> Squads => _squads;

        public IReadOnlyList<EnduranceSectorRow> Front => _front;

        internal string Shape() => Visible ? "E" + (Tracked ? "T" : "-") + _calibers.Count + "." + _squads.Count + "." + _front.Count : "-";

        internal void Refresh(GameManager game, FrontSector front)
        {
            EnduranceState state;
            SectorEndurance e;
            if (game == null || front == null || !game.Context.Services.TryGet(out state) || !state.Active || (e = state.Of(front)) == null)
            {
                Visible = false;
                _calibers.Clear();
                _squads.Clear();
                _front.Clear();
                return;
            }

            Visible = true;
            Tracked = e.Tracked;
            Level = e.Level;
            LevelLabel = state.Label(e.Level);
            Alert = e.Tracked && e.Level >= EnduranceLevel.Critical;
            double horizon = EnduranceState.HorizonHours;
            TightMark = state.LevelDefinition(EnduranceLevel.Tight).FloorHours / horizon;
            LowMark = state.LevelDefinition(EnduranceLevel.Low).FloorHours / horizon;
            CriticalMark = state.LevelDefinition(EnduranceLevel.Critical).FloorHours / horizon;
            ThresholdText = Thresholds(state);
            MethodText = "CONSUMO MEDIDO EN TRAMOS DE " + EnduranceState.BucketMinutes + " MIN DE LAS ÚLTIMAS " + EnduranceState.WindowMinutes / 60
                + " H; COMO MÍNIMO EL FUEGO DE POSICIÓN DE LAS ESCUADRAS (NOCHE ×" + Num1(AmmunitionState.NightWatch) + "). EL NIVEL EMPEORA AL MOMENTO Y MEJORA TRAS "
                + EnduranceState.ImproveMinutes + " MIN POR ENCIMA DEL MARGEN";

            if (!e.Tracked)
            {
                HoursText = front.Fallen ? "SECTOR CAÍDO" : EnduranceState.Duration(double.NaN);
                HeaderText = front.Fallen ? "SIN GUARNICIÓN QUE CONSUMA: EL TIEMPO SE MIDE DE NUEVO AL REGUARNECER EL SECTOR" : "SIN CONSUMO QUE MEDIR HASTA QUE HAYA ESCUADRAS EN POSICIÓN";
                LimitText = string.Empty;
                ForecastText = string.Empty;
                Fill = 0;
            }
            else
            {
                HoursText = EnduranceState.Duration(e.Hours);
                Fill = Bar(e.Hours);
                var header = new StringBuilder(double.IsPositiveInfinity(e.Hours) ? "SIN CONSUMO QUE AGOTE LA MUNICIÓN O REPOSICIÓN DEL ALTO MANDO" : "AL CONSUMO ACTUAL CONTANDO LO QUE VA EN CAMINO");
                header.Append(" · ").Append(LevelLabel).Append(e.LevelSince < 0 ? " DESDE EL ENLACE" : " DESDE EL " + ThreatState.When(e.LevelSince));
                if (!double.IsInfinity(e.Hours) && e.Hours < EnduranceState.HorizonHours)
                    header.Append(" · AGOTAMIENTO HACIA EL ").Append(ThreatState.When(state.Now + (long)Math.Floor(e.Hours * 60)));
                HeaderText = header.ToString();
                LimitText = state.DetailText(e);
                ForecastText = "PREVISIÓN CON EL PERFIL DE FUEGO DE 24 H: " + EnduranceState.ForecastText(e.ForecastHours)
                    + (e.ForecastLimiting != null && !double.IsInfinity(e.ForecastHours) ? " (LIMITA " + EnduranceState.CaliberText(e.ForecastLimiting.Definition) + ")" : string.Empty)
                    + " · SOLO CON LO QUE HAY EN EL SECTOR: " + EnduranceState.Duration(e.OnSiteHours);
            }

            BindCalibers(state, e);
            BindSquads(state, front);
            BindTrend(state, e);
            HistoryText = "DESDE EL ENLACE: " + e.Alerts + (e.Alerts == 1 ? " AVISO" : " AVISOS") + " · " + e.CriticalEntries + (e.CriticalEntries == 1 ? " VEZ" : " VECES")
                + " EN CRÍTICO O PEOR · PEOR NIVEL " + state.Label(e.Worst);
            BindFront(state, front);
        }

        private void BindCalibers(EnduranceState state, SectorEndurance e)
        {
            int n = 0;
            for (int i = 0; i < e.Lines.Length; i++) if (e.Lines[i].InUse) n++;
            if (!e.Tracked) n = 0;
            while (_calibers.Count < n) _calibers.Add(new EnduranceCaliberRow());
            while (_calibers.Count > n) _calibers.RemoveAt(_calibers.Count - 1);
            int k = 0;
            for (int i = 0; i < e.Lines.Length && k < n; i++)
            {
                EnduranceLine l = e.Lines[i];
                if (!l.InUse) continue;
                EnduranceCaliberRow row = _calibers[k++];
                CaliberDefinition d = l.Definition;
                row.Title = EnduranceState.CaliberText(d) + (l.Main ? string.Empty : " · ARMA PERSONAL") + " · " + l.Squads + (l.Squads == 1 ? " ESCUADRA" : " ESCUADRAS");
                row.StockText = "A MANO " + EnduranceState.Rounds(l.OnHand) + " · " + (double.IsInfinity(l.Depot) ? "REPONE EL ALTO MANDO" : "DEPÓSITO " + EnduranceState.Rounds(l.Depot))
                    + (l.InboundLots > 0 ? " · " + EnduranceState.InboundText(l) : string.Empty);
                row.RateText = l.Rate <= 1e-12
                    ? "SIN CONSUMO EN LAS ÚLTIMAS " + EnduranceState.WindowMinutes / 60 + " H"
                    : "CONSUMO " + EnduranceState.Rounds(l.Rate * 60) + " " + EnduranceState.RoundsWord(d, l.Rate * 60) + "/H " + (l.Measured >= l.Floor ? "(ÚLTIMAS " + EnduranceState.WindowMinutes / 60 + " H)" : "(FUEGO DE POSICIÓN)")
                      + " · ÚLTIMA HORA " + EnduranceState.Rounds(l.LastHour) + " · FUEGO DE POSICIÓN " + EnduranceState.Rounds(l.Floor * 60) + "/H";
                row.Hours = l.Hours;
                row.Fill = Bar(l.Hours);
                row.Limiting = e.Limiting == l && !double.IsInfinity(l.Hours);
                row.Level = state.LevelFor(l.Hours);
                row.Warning = row.Level >= EnduranceLevel.Low;
                row.Alert = row.Level >= EnduranceLevel.Critical;
                row.HoursText = EnduranceState.Duration(l.Hours)
                    + (double.IsInfinity(l.Hours) ? string.Empty : " · EN EL SECTOR " + EnduranceState.Duration(l.OnSiteHours) + " · PREVISIÓN " + EnduranceState.ForecastText(l.ForecastHours))
                    + (row.Limiting ? " · LIMITA" : string.Empty);
            }
        }

        private void BindSquads(EnduranceState state, FrontSector front)
        {
            int n = 0;
            for (int i = 0; i < front.Squads.Count; i++) if (front.Squads[i].Status == SquadStatus.Posted) n++;
            while (_squads.Count < n) _squads.Add(new EnduranceSquadRow());
            while (_squads.Count > n) _squads.RemoveAt(_squads.Count - 1);
            int k = 0;
            for (int i = 0; i < front.Squads.Count; i++)
            {
                Squad q = front.Squads[i];
                if (q.Status != SquadStatus.Posted) continue;
                EnduranceSquadRow row = _squads[k++];
                double minutes = state.SquadMinutes(q);
                CaliberDefinition c = q.Definition.Caliber;
                row.Callsign = q.Callsign;
                row.Text = EnduranceState.CaliberText(c) + " · " + EnduranceState.Rounds(q.Rounds) + " " + EnduranceState.RoundsWord(c, q.Rounds) + " A MANO · "
                    + (double.IsInfinity(minutes) ? "SIN CONSUMO" : EnduranceState.Duration(minutes / 60) + " DE FUEGO SIN REPOSICIÓN");
                row.Low = !double.IsInfinity(minutes) && minutes < 60;
            }
        }

        private void BindTrend(EnduranceState state, SectorEndurance e)
        {
            long hour = state.Minute / 60 - 1;
            _trend = hour >= 0 ? state.TrendOf(e, hour) : Empty();
            double min = double.PositiveInfinity;
            int at = -1;
            for (int i = 0; i < _trend.Length; i++)
            {
                if (_trend[i] < 0 || _trend[i] >= min) continue;
                min = _trend[i];
                at = i;
            }

            TrendText = at < 0
                ? "SIN HISTORIAL: SE ANOTA AL CIERRE DE CADA HORA"
                : "ÚLTIMAS 24 H: MÍNIMO " + (min >= EnduranceState.TrendCap ? "MÁS DE " + Num0(EnduranceState.TrendCap) + " H" : EnduranceState.Duration(min))
                  + (at == _trend.Length - 1 ? " EN LA ÚLTIMA HORA" : " HACE " + (_trend.Length - at) + " H") + " · AHORA " + (e.Tracked ? EnduranceState.Duration(e.Hours) : "SIN SEGUIMIENTO");
        }

        private void BindFront(EnduranceState state, FrontSector selected)
        {
            int count = state.Sectors.Count;
            while (_front.Count < count) _front.Add(new EnduranceSectorRow());
            while (_front.Count > count) _front.RemoveAt(_front.Count - 1);
            var levels = new int[5];
            SectorEndurance worst = null;
            int tracked = 0;
            for (int i = 0; i < count; i++)
            {
                SectorEndurance s = state.Sectors[i];
                EnduranceSectorRow row = _front[i];
                row.Callsign = s.Front.Callsign;
                row.Selected = s.Front == selected;
                row.Idle = !s.Tracked;
                row.Level = s.Level;
                if (!s.Tracked)
                {
                    row.Text = s.Front.Fallen ? "CAÍDO" : "SIN ESCUADRAS EN POSICIÓN";
                    continue;
                }

                tracked++;
                levels[(int)s.Level]++;
                if (worst == null || s.Hours < worst.Hours) worst = s;
                row.Text = EnduranceState.Duration(s.Hours) + " · " + state.Label(s.Level)
                           + (s.Limiting != null && !double.IsInfinity(s.Hours) ? " · LIMITA " + s.Limiting.Definition.ShortName : string.Empty);
            }

            if (tracked == 0)
            {
                FrontText = "FRENTE: NINGÚN SECTOR CON ESCUADRAS EN POSICIÓN";
                return;
            }

            var sb = new StringBuilder("FRENTE:");
            int parts = 0;
            for (int l = 0; l < levels.Length; l++)
            {
                if (levels[l] == 0) continue;
                sb.Append(parts++ == 0 ? " " : " · ").Append(levels[l]).Append(' ').Append(state.Label((EnduranceLevel)l));
            }

            if (worst != null && !double.IsInfinity(worst.Hours)) sb.Append(" · MENOR TIEMPO ").Append(worst.Front.Callsign).Append(' ').Append(EnduranceState.Duration(worst.Hours));
            sb.Append(" · DESDE EL ENLACE ").Append(state.TotalAlerts).Append(state.TotalAlerts == 1 ? " AVISO" : " AVISOS").Append(", ").Append(state.TotalCritical)
                .Append(" EN CRÍTICO, ").Append(state.TotalExhausted).Append(" AGOTÁNDOSE");
            FrontText = sb.ToString();
        }

        private static string Thresholds(EnduranceState state)
        {
            var sb = new StringBuilder();
            var levels = state.Catalog.EnduranceLevels;
            for (int i = 0; i < levels.Count; i++)
            {
                EnduranceLevelDefinition d = levels[i];
                if (i > 0) sb.Append(" · ");
                sb.Append(d.Name);
                if (d.FloorHours <= 0)
                {
                    sb.Append(" POR DEBAJO");
                    continue;
                }

                sb.Append(" DESDE ").Append(Num0(d.FloorHours)).Append(" H");
                if (d.MarginHours > 0) sb.Append(" (VUELVE CON ").Append(Num0(d.FloorHours + d.MarginHours)).Append(" H)");
            }

            return sb.ToString();
        }

        private static double Bar(double hours)
        {
            if (double.IsNaN(hours)) return 0;
            if (double.IsPositiveInfinity(hours)) return 1;
            return Math.Max(0, Math.Min(1, hours / EnduranceState.HorizonHours));
        }

        private static double[] Empty()
        {
            var values = new double[EnduranceState.TrendHours];
            for (int i = 0; i < values.Length; i++) values[i] = -1;
            return values;
        }

        private static string Num0(double v) => Math.Round(v).ToString("0", CultureInfo.InvariantCulture);

        private static string Num1(double v) => v.ToString("0.#", CultureInfo.InvariantCulture).Replace('.', ',');
    }
}
