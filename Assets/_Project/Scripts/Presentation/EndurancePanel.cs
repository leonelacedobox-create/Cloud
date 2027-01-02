using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Combat.Ammunition;
using Retaguardia.Combat.Endurance;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core;
using Retaguardia.Core.Text;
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
        private readonly double[] _trend = new double[EnduranceState.TrendHours];
        private readonly int[] _levels = new int[5];
        private readonly TextComposer _text = new TextComposer(256);

        /// <summary>Cómo se mide el consumo: solo constantes, se compone una vez (0.0.96).</summary>
        private static readonly string Method = "CONSUMO MEDIDO EN TRAMOS DE " + EnduranceState.BucketMinutes + " MIN DE LAS ÚLTIMAS " + EnduranceState.WindowMinutes / 60
            + " H; COMO MÍNIMO EL FUEGO DE POSICIÓN DE LAS ESCUADRAS (NOCHE ×" + Num1(AmmunitionState.NightWatch) + "). EL NIVEL EMPEORA AL MOMENTO Y MEJORA TRAS "
            + EnduranceState.ImproveMinutes + " MIN POR ENCIMA DEL MARGEN";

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

        /// <summary>El mismo texto que <see cref="Shape"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        internal TextComposer AddShape(TextComposer into) => Visible ? into.Add('E').Add(Tracked ? 'T' : '-').Add(_calibers.Count).Add('.').Add(_squads.Count).Add('.').Add(_front.Count) : into.Add('-');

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
            // 0.0.96: los textos se componen en un búfer y conservan su cadena mientras dicen lo mismo.
            TextComposer t = _text;
            ThresholdText = AddThresholds(t.Begin(), state).Text(ThresholdText);
            MethodText = Method;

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
                HoursText = EnduranceState.AddDuration(t.Begin(), e.Hours).Text(HoursText);
                Fill = Bar(e.Hours);
                t.Begin().Add(double.IsPositiveInfinity(e.Hours) ? "SIN CONSUMO QUE AGOTE LA MUNICIÓN O REPOSICIÓN DEL ALTO MANDO" : "AL CONSUMO ACTUAL CONTANDO LO QUE VA EN CAMINO");
                t.Add(" · ").Add(LevelLabel);
                if (e.LevelSince < 0) t.Add(" DESDE EL ENLACE");
                else ThreatState.AddWhen(t.Add(" DESDE EL "), e.LevelSince);
                if (!double.IsInfinity(e.Hours) && e.Hours < EnduranceState.HorizonHours)
                    ThreatState.AddWhen(t.Add(" · AGOTAMIENTO HACIA EL "), state.Now + (long)Math.Floor(e.Hours * 60));
                HeaderText = t.Text(HeaderText);
                LimitText = state.AddDetailText(t.Begin(), e).Text(LimitText);
                EnduranceState.AddForecastText(t.Begin().Add("PREVISIÓN CON EL PERFIL DE FUEGO DE 24 H: "), e.ForecastHours);
                if (e.ForecastLimiting != null && !double.IsInfinity(e.ForecastHours)) EnduranceState.AddCaliberText(t.Add(" (LIMITA "), e.ForecastLimiting.Definition).Add(')');
                ForecastText = EnduranceState.AddDuration(t.Add(" · SOLO CON LO QUE HAY EN EL SECTOR: "), e.OnSiteHours).Text(ForecastText);
            }

            BindCalibers(t, state, e);
            BindSquads(t, state, front);
            BindTrend(t, state, e);
            t.Begin().Add("DESDE EL ENLACE: ").Add(e.Alerts).Add(e.Alerts == 1 ? " AVISO" : " AVISOS").Add(" · ").Add(e.CriticalEntries).Add(e.CriticalEntries == 1 ? " VEZ" : " VECES")
                .Add(" EN CRÍTICO O PEOR · PEOR NIVEL ").Add(state.Label(e.Worst));
            HistoryText = t.Text(HistoryText);
            BindFront(t, state, front);
        }

        private void BindCalibers(TextComposer t, EnduranceState state, SectorEndurance e)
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
                EnduranceState.AddCaliberText(t.Begin(), d).Add(l.Main ? string.Empty : " · ARMA PERSONAL").Add(" · ").Add(l.Squads).Add(l.Squads == 1 ? " ESCUADRA" : " ESCUADRAS");
                row.Title = t.Text(row.Title);
                EnduranceState.AddRounds(t.Begin().Add("A MANO "), l.OnHand).Add(" · ");
                if (double.IsInfinity(l.Depot)) t.Add("REPONE EL ALTO MANDO");
                else EnduranceState.AddRounds(t.Add("DEPÓSITO "), l.Depot);
                if (l.InboundLots > 0) EnduranceState.AddInboundText(t.Add(" · "), l);
                row.StockText = t.Text(row.StockText);
                if (l.Rate <= 1e-12)
                {
                    row.RateText = Unused;
                }
                else
                {
                    EnduranceState.AddRoundsWord(EnduranceState.AddRounds(t.Begin().Add("CONSUMO "), l.Rate * 60).Add(' '), d, l.Rate * 60).Add("/H ");
                    if (l.Measured >= l.Floor) t.Add("(ÚLTIMAS ").Add(EnduranceState.WindowMinutes / 60).Add(" H)");
                    else t.Add("(FUEGO DE POSICIÓN)");
                    EnduranceState.AddRounds(EnduranceState.AddRounds(t.Add(" · ÚLTIMA HORA "), l.LastHour).Add(" · FUEGO DE POSICIÓN "), l.Floor * 60).Add("/H");
                    row.RateText = t.Text(row.RateText);
                }
                row.Hours = l.Hours;
                row.Fill = Bar(l.Hours);
                row.Limiting = e.Limiting == l && !double.IsInfinity(l.Hours);
                row.Level = state.LevelFor(l.Hours);
                row.Warning = row.Level >= EnduranceLevel.Low;
                row.Alert = row.Level >= EnduranceLevel.Critical;
                EnduranceState.AddDuration(t.Begin(), l.Hours);
                if (!double.IsInfinity(l.Hours))
                    EnduranceState.AddForecastText(EnduranceState.AddDuration(t.Add(" · EN EL SECTOR "), l.OnSiteHours).Add(" · PREVISIÓN "), l.ForecastHours);
                if (row.Limiting) t.Add(" · LIMITA");
                row.HoursText = t.Text(row.HoursText);
            }
        }

        private void BindSquads(TextComposer t, EnduranceState state, FrontSector front)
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
                EnduranceState.AddRoundsWord(EnduranceState.AddRounds(EnduranceState.AddCaliberText(t.Begin(), c).Add(" · "), q.Rounds).Add(' '), c, q.Rounds).Add(" A MANO · ");
                if (double.IsInfinity(minutes)) t.Add("SIN CONSUMO");
                else EnduranceState.AddDuration(t, minutes / 60).Add(" DE FUEGO SIN REPOSICIÓN");
                row.Text = t.Text(row.Text);
                row.Low = !double.IsInfinity(minutes) && minutes < 60;
            }
        }

        private void BindTrend(TextComposer t, EnduranceState state, SectorEndurance e)
        {
            long hour = state.Minute / 60 - 1;
            if (hour >= 0) state.TrendOf(e, hour, _trend);
            else Array.Fill(_trend, -1);
            double min = double.PositiveInfinity;
            int at = -1;
            for (int i = 0; i < _trend.Length; i++)
            {
                if (_trend[i] < 0 || _trend[i] >= min) continue;
                min = _trend[i];
                at = i;
            }

            if (at < 0)
            {
                TrendText = "SIN HISTORIAL: SE ANOTA AL CIERRE DE CADA HORA";
                return;
            }

            t.Begin().Add("ÚLTIMAS 24 H: MÍNIMO ");
            if (min >= EnduranceState.TrendCap) t.Add("MÁS DE ").Add(Math.Round(EnduranceState.TrendCap), "0").Add(" H");
            else EnduranceState.AddDuration(t, min);
            if (at == _trend.Length - 1) t.Add(" EN LA ÚLTIMA HORA");
            else t.Add(" HACE ").Add(_trend.Length - at).Add(" H");
            t.Add(" · AHORA ");
            if (e.Tracked) EnduranceState.AddDuration(t, e.Hours);
            else t.Add("SIN SEGUIMIENTO");
            TrendText = t.Text(TrendText);
        }

        private void BindFront(TextComposer t, EnduranceState state, FrontSector selected)
        {
            int count = state.Sectors.Count;
            while (_front.Count < count) _front.Add(new EnduranceSectorRow());
            while (_front.Count > count) _front.RemoveAt(_front.Count - 1);
            int[] levels = _levels;
            Array.Clear(levels, 0, levels.Length);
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
                EnduranceState.AddDuration(t.Begin(), s.Hours).Add(" · ").Add(state.Label(s.Level));
                if (s.Limiting != null && !double.IsInfinity(s.Hours)) t.Add(" · LIMITA ").Add(s.Limiting.Definition.ShortName);
                row.Text = t.Text(row.Text);
            }

            if (tracked == 0)
            {
                FrontText = "FRENTE: NINGÚN SECTOR CON ESCUADRAS EN POSICIÓN";
                return;
            }

            t.Begin().Add("FRENTE:");
            int parts = 0;
            for (int l = 0; l < levels.Length; l++)
            {
                if (levels[l] == 0) continue;
                t.Add(parts++ == 0 ? " " : " · ").Add(levels[l]).Add(' ').Add(state.Label((EnduranceLevel)l));
            }

            if (worst != null && !double.IsInfinity(worst.Hours)) EnduranceState.AddDuration(t.Add(" · MENOR TIEMPO ").Add(worst.Front.Callsign).Add(' '), worst.Hours);
            t.Add(" · DESDE EL ENLACE ").Add(state.TotalAlerts).Add(state.TotalAlerts == 1 ? " AVISO" : " AVISOS").Add(", ").Add(state.TotalCritical)
                .Add(" EN CRÍTICO, ").Add(state.TotalExhausted).Add(" AGOTÁNDOSE");
            FrontText = t.Text(FrontText);
        }

        /// <summary>"SIN CONSUMO EN LAS ÚLTIMAS 3 H": solo constantes (0.0.96).</summary>
        private static readonly string Unused = "SIN CONSUMO EN LAS ÚLTIMAS " + EnduranceState.WindowMinutes / 60 + " H";

        private static TextComposer AddThresholds(TextComposer into, EnduranceState state)
        {
            var levels = state.Catalog.EnduranceLevels;
            for (int i = 0; i < levels.Count; i++)
            {
                EnduranceLevelDefinition d = levels[i];
                if (i > 0) into.Add(" · ");
                into.Add(d.Name);
                if (d.FloorHours <= 0)
                {
                    into.Add(" POR DEBAJO");
                    continue;
                }

                into.Add(" DESDE ").Add(Math.Round(d.FloorHours), "0").Add(" H");
                if (d.MarginHours > 0) into.Add(" (VUELVE CON ").Add(Math.Round(d.FloorHours + d.MarginHours), "0").Add(" H)");
            }

            return into;
        }

        private static double Bar(double hours)
        {
            if (double.IsNaN(hours)) return 0;
            if (double.IsPositiveInfinity(hours)) return 1;
            return Math.Max(0, Math.Min(1, hours / EnduranceState.HorizonHours));
        }

        private static string Num1(double v) => v.ToString("0.#", CultureInfo.InvariantCulture).Replace('.', ',');
    }
}
