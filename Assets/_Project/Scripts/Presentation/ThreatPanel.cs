using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Presentation
{
    /// <summary>Línea del registro de la Sección de Inteligencia o del archivo de hordas.</summary>
    public sealed class IntelLine
    {
        public string Text { get; internal set; } = string.Empty;

        /// <summary>Preaviso de pico o de horda (se destaca).</summary>
        public bool Warning { get; internal set; }

        /// <summary>Horda con muertos o infiltraciones.</summary>
        public bool Costly { get; internal set; }
    }

    /// <summary>
    /// Panel "INTELIGENCIA Y AMENAZA" de la pestaña FRENTE (0.0.44): fase de la amenaza, composición,
    /// picos de actividad y hordas en curso o anunciadas, preaviso, plan de alerta, abatidos por clase,
    /// registro de la Sección de Inteligencia y archivo de hordas rechazadas.
    /// </summary>
    public sealed class ThreatPanel
    {
        public const int ReportLines = ThreatState.MaxReports;

        private readonly RefreshGate _gate = new RefreshGate();
        private readonly List<IntelLine> _reports = new List<IntelLine>();
        private readonly List<IntelLine> _hordes = new List<IntelLine>();

        public bool Visible { get; private set; }

        /// <summary>Hay un pico de actividad o una horda en curso o anunciados.</summary>
        public bool Alert { get; private set; }

        /// <summary>Hay una horda anunciada o en curso.</summary>
        public bool HordeAlert { get; private set; }

        /// <summary>"FASE 2 DE 5 · GRUPOS EN APROXIMACIÓN · CONTACTOS ×1.10 · DÍA 3 DE CAMPAÑA".</summary>
        public string StageText { get; private set; } = string.Empty;

        /// <summary>"COMPOSICIÓN: CAMINANTES 65 %, CORREDORES 22 %, MASA 13 %".</summary>
        public string MixText { get; private set; } = string.Empty;

        /// <summary>"SIGUIENTE FASE: CONCENTRACIONES A PARTIR DEL DÍA 5 (DENTRO DE 2 DÍAS)".</summary>
        public string NextStageText { get; private set; } = string.Empty;

        /// <summary>Pico de actividad en curso, anunciado o estimado.</summary>
        public string PeakText { get; private set; } = string.Empty;

        /// <summary>Horda en curso, anunciada o próxima noche estimada.</summary>
        public string HordeText { get; private set; } = string.Empty;

        /// <summary>"PREAVISO DE LA SECCIÓN: PICOS 1 H · HORDAS 2 H (+1 H DE PUESTOS DE ESCUCHA)".</summary>
        public string WarningText { get; private set; } = string.Empty;

        public AlertPlan Plan { get; private set; }

        /// <summary>"PLAN DE ALERTA EN VIGOR: ALERTA REFORZADA ANTE CADA PREAVISO · 1 SECTOR ELEVADO EN ESTE MOMENTO".</summary>
        public string PlanText { get; private set; } = string.Empty;

        /// <summary>"DESDE EL ENLACE: 3 PICOS · 1 HORDA RECHAZADA (3 OLEADAS) · 160 INFECTADOS EN HORDAS · 1 INFILTRACIÓN".</summary>
        public string TotalsText { get; private set; } = string.Empty;

        /// <summary>"ABATIDOS POR CLASE: CAMINANTES 410 · CORREDORES 63 · MASA 120 · ACORAZADOS 4".</summary>
        public string KillsText { get; private set; } = string.Empty;

        public IReadOnlyList<IntelLine> Reports => _reports;

        public IReadOnlyList<IntelLine> Hordes => _hordes;

        public bool CanSetPlan { get; private set; }

        /// <summary>
        /// Puerta de la parte (0.0.91): la sección de inteligencia no lleva revisión, así que entra lo que muestra por su
        /// valor: fase y día, factores, pico y horda con sus cifras, preavisos, plan, sectores elevados, totales, abatidos
        /// por clase y los partes ya escritos. El minuto, solo mientras un pico o una horda anunciados cuentan hacia atrás.
        /// </summary>
        private bool Unchanged(GameManager game, ThreatState state)
        {
            long now = state.Now;
            _gate.BeginPart(game);
            _gate.AddRef(state);
            _gate.Add(state.Day);
            _gate.AddRef(state.Stage);
            _gate.Add(state.ThreatFactor);
            ActivityPeak peak = state.Peak;
            _gate.AddRef(peak);
            if (peak != null)
            {
                _gate.AddRef(peak.Sector);
                _gate.Add(peak.Started);
                _gate.Add(peak.StartAt);
                _gate.Add(peak.EndAt);
                _gate.Add(peak.Factor);
                _gate.Add(peak.Contacts);
                _gate.Add(peak.Infected);
                if (!peak.Started) _gate.Add(now);
            }

            Horde h = state.Horde;
            _gate.AddRef(h);
            if (h != null)
            {
                _gate.AddRef(h.Sector);
                _gate.Add(h.Warned);
                _gate.Add(h.Wave);
                _gate.Add(h.Waves);
                _gate.Add(h.Killed);
                _gate.Add(h.Remaining);
                _gate.Add(h.Casualties);
                _gate.Add(h.Dead);
                _gate.Add(h.Breaches);
                _gate.Add(h.Total);
                _gate.Add(h.StartAt);
                if (h.Warned && !h.Started) _gate.Add(now);
            }

            _gate.Add(state.NextHordeDay);
            _gate.Add(state.PeakWarning);
            _gate.Add(state.HordeWarning);
            _gate.Add(state.ExtraWarning);
            _gate.Add((int)state.Plan);
            for (int i = 0; i < state.Perimeter.Sectors.Count; i++) _gate.Add(state.RaisedOn(state.Perimeter.Sectors[i]));
            _gate.Add(state.TotalRaised);
            _gate.Add(state.TotalPeaks);
            _gate.Add(state.TotalHordes);
            _gate.Add(state.TotalWaves);
            _gate.Add(state.TotalHordeInfected);
            _gate.Add(state.TotalHordeBreaches);
            for (int i = 0; i < state.Catalog.Infected.Count; i++) _gate.Add(state.KilledOf(state.Catalog.Infected[i]));
            for (int i = 0; i < state.Reports.Count; i++) _gate.AddRef(state.Reports[i]);
            for (int i = 0; i < state.Hordes.Count; i++) _gate.AddRef(state.Hordes[i]);
            return !_gate.End();
        }

        internal void Refresh(GameManager game)
        {
            ThreatState state;
            if (game == null || !game.Context.Services.TryGet(out state) || !state.Active)
            {
                _gate.Reset();
                Visible = false;
                _reports.Clear();
                _hordes.Clear();
                return;
            }

            Visible = true;
            if (Unchanged(game, state)) return;
            CanSetPlan = game.State == GameState.Running;
            int day = state.Day;
            ThreatStageDefinition stage = state.Stage;
            BindStage(state, stage, day);
            Bind(state, day);
        }

        private void BindStage(ThreatState state, ThreatStageDefinition stage, int day)
        {
            var stages = state.Catalog.ThreatStages;
            if (stage == null)
            {
                StageText = "SIN VALORACIÓN DE LA AMENAZA";
                MixText = string.Empty;
                NextStageText = string.Empty;
                return;
            }

            double threat = state.ThreatFactor;
            StageText = "FASE " + (stage.Index + 1) + " DE " + stages.Count + " · " + stage.Name + " · CONTACTOS ×" + stage.Contacts.ToString("0.00", CultureInfo.InvariantCulture)
                + (Math.Abs(threat - 1) > 1e-9 ? " · AMENAZA GENERAL ×" + threat.ToString("0.00", CultureInfo.InvariantCulture) : string.Empty) + " · DÍA " + (day + 1) + " DE CAMPAÑA";
            MixText = "COMPOSICIÓN: " + ThreatState.MixText(stage);
            ThreatStageDefinition next = stage.Index + 1 < stages.Count ? stages[stage.Index + 1] : null;
            if (next == null) NextStageText = "FASE FINAL DE LA AMENAZA";
            else
            {
                int left = next.FromDay - day;
                NextStageText = "SIGUIENTE FASE: " + next.Name + " A PARTIR DEL DÍA " + (next.FromDay + 1) + (left <= 1 ? " (MAÑANA)" : " (DENTRO DE " + left + " DÍAS)");
            }
        }

        private void Bind(ThreatState state, int day)
        {
            long now = state.Now;
            ThreatStageDefinition stage = state.Stage;
            ActivityPeak peak = state.Peak;
            if (peak != null)
            {
                string where = peak.Sector.Callsign + " (" + peak.Sector.Sector.Name + ")";
                PeakText = peak.Started
                    ? "PICO DE ACTIVIDAD EN CURSO EN " + where + " HASTA LAS " + ThreatState.Clock(peak.EndAt) + " · CONTACTOS ×" + peak.Factor.ToString("0.0", CultureInfo.InvariantCulture)
                      + " · " + peak.Contacts + (peak.Contacts == 1 ? " CONTACTO, " : " CONTACTOS, ") + peak.Infected + " INFECTADOS ABATIDOS"
                    : "PICO DE ACTIVIDAD ANUNCIADO EN " + where + " A LAS " + ThreatState.Clock(peak.StartAt) + " (DENTRO DE " + PerimeterModel.Ago(peak.StartAt - now) + ")";
            }
            else if (stage != null && stage.PeakEvery > 0)
            {
                PeakText = "SIN PICO ANUNCIADO · FRECUENCIA ESTIMADA: UNO CADA " + stage.PeakEvery.ToString("0.#", CultureInfo.InvariantCulture) + " DÍAS, DE "
                    + stage.PeakHours.ToString("0.#", CultureInfo.InvariantCulture) + " H, CON CONTACTOS ×" + stage.PeakFactor.ToString("0.0", CultureInfo.InvariantCulture);
            }
            else PeakText = "SIN PICOS DE ACTIVIDAD EN ESTA FASE";

            Horde h = state.Horde;
            if (h != null && h.Warned)
            {
                string where = h.Sector.Callsign + " (" + h.Sector.Sector.Name + ")";
                HordeText = h.Started
                    ? "HORDA SOBRE " + where + " · OLEADA " + h.Wave + " DE " + h.Waves + " · " + h.Killed + " INFECTADOS ABATIDOS · " + h.Remaining + " POR LLEGAR"
                      + (h.Casualties > 0 ? " · BAJAS " + h.Casualties + " (" + h.Dead + (h.Dead == 1 ? " MUERTO)" : " MUERTOS)") : string.Empty)
                      + (h.Breaches > 0 ? " · " + h.Breaches + (h.Breaches == 1 ? " INFILTRACIÓN" : " INFILTRACIONES") : string.Empty)
                    : "HORDA ANUNCIADA SOBRE " + where + " · " + ThreatSystem.Estimate(h.Total) + " INFECTADOS EN " + h.Waves + (h.Waves == 1 ? " OLEADA" : " OLEADAS")
                      + " · PRIMER CONTACTO A LAS " + ThreatState.Clock(h.StartAt) + " (DENTRO DE " + PerimeterModel.Ago(h.StartAt - now) + ")";
            }
            else if (stage != null && stage.HordeEvery > 0 && state.NextHordeDay >= 0)
            {
                int left = state.NextHordeDay - day;
                HordeText = "SIN HORDA ANUNCIADA · PRÓXIMA NOCHE DE HORDA ESTIMADA: " + (left <= 0 ? "ESTA NOCHE" : left == 1 ? "MAÑANA" : "DENTRO DE " + left + " DÍAS")
                    + " · DECISIÓN DEL ENEMIGO HACIA LAS 1800, CONTACTO ENTRE LAS 2200 Y LA 0100";
            }
            else HordeText = "SIN HORDAS NOCTURNAS EN ESTA FASE";

            HordeAlert = h != null && h.Warned;
            Alert = peak != null || HordeAlert;
            double extra = state.ExtraWarning;
            WarningText = "PREAVISO DE LA SECCIÓN: PICOS " + Hours(state.PeakWarning) + " · HORDAS " + Hours(state.HordeWarning)
                + (extra > 0 ? " (+" + Hours(extra) + " DE PUESTOS DE ESCUCHA AVANZADOS)" : " · SIN PUESTOS DE ESCUCHA AVANZADOS");
            Plan = state.Plan;
            int raised = 0;
            for (int i = 0; i < state.Perimeter.Sectors.Count; i++) if (state.RaisedOn(state.Perimeter.Sectors[i])) raised++;
            PlanText = state.Plan == AlertPlan.Off
                ? "PLAN DE ALERTA SUSPENDIDO: LA POSTURA DE LOS SECTORES NO CAMBIA ANTE LOS PREAVISOS"
                : "PLAN DE ALERTA EN VIGOR: " + ThreatState.Label(state.Plan) + " ANTE CADA PREAVISO" + (raised > 0 ? " · " + raised + (raised == 1 ? " SECTOR ELEVADO" : " SECTORES ELEVADOS") + " EN ESTE MOMENTO" : string.Empty)
                  + " · " + state.TotalRaised + (state.TotalRaised == 1 ? " ELEVACIÓN" : " ELEVACIONES") + " DESDE EL ENLACE";
            TotalsText = "DESDE EL ENLACE: " + state.TotalPeaks + (state.TotalPeaks == 1 ? " PICO" : " PICOS") + " · " + state.TotalHordes
                + (state.TotalHordes == 1 ? " HORDA RECHAZADA" : " HORDAS RECHAZADAS") + " (" + state.TotalWaves + (state.TotalWaves == 1 ? " OLEADA" : " OLEADAS") + ") · "
                + state.TotalHordeInfected + " INFECTADOS EN HORDAS · " + state.TotalHordeBreaches + (state.TotalHordeBreaches == 1 ? " INFILTRACIÓN" : " INFILTRACIONES") + " EN HORDA";
            var sb = new StringBuilder("ABATIDOS POR CLASE: ");
            for (int i = 0; i < state.Catalog.Infected.Count; i++)
            {
                InfectedDefinition k = state.Catalog.Infected[i];
                if (i > 0) sb.Append(" · ");
                sb.Append(k.Name).Append(' ').Append(state.KilledOf(k));
            }

            KillsText = sb.ToString();
            while (_reports.Count < state.Reports.Count) _reports.Add(new IntelLine());
            while (_reports.Count > state.Reports.Count) _reports.RemoveAt(_reports.Count - 1);
            for (int i = 0; i < state.Reports.Count; i++)
            {
                IntelReport r = state.Reports[i];
                _reports[i].Text = r.When + " · " + r.Text;
                _reports[i].Warning = r.Warning;
                _reports[i].Costly = false;
            }

            while (_hordes.Count < state.Hordes.Count) _hordes.Add(new IntelLine());
            while (_hordes.Count > state.Hordes.Count) _hordes.RemoveAt(_hordes.Count - 1);
            for (int i = 0; i < state.Hordes.Count; i++)
            {
                HordeRecord r = state.Hordes[i];
                _hordes[i].Text = r.When + " · " + r.Text;
                _hordes[i].Warning = false;
                _hordes[i].Costly = r.Dead > 0 || r.Breaches > 0;
            }
        }

        /// <summary>El mismo texto que <see cref="SectorMark"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.91).</summary>
        internal static TextComposer AddSectorMark(TextComposer into, ThreatState state, FrontSector s, out bool peak, out bool horde)
        {
            peak = false;
            horde = false;
            if (state == null || !state.Active) return into;
            int start = into.Length;
            Horde h = state.Horde;
            if (h != null && h.Warned && h.Sector == s)
            {
                horde = true;
                if (h.Started) into.Add("HORDA EN CURSO: OLEADA ").Add(h.Wave).Add(" DE ").Add(h.Waves);
                else ThreatState.AddClock(into.Add("HORDA ANUNCIADA: CONTACTO A LAS "), h.StartAt);
            }

            ActivityPeak p = state.Peak;
            if (p != null)
            {
                if (p.Sector == s)
                {
                    peak = true;
                    if (into.Length > start) into.Add(" · ");
                    if (p.Started) ThreatState.AddClock(into.Add("PICO DE ACTIVIDAD HASTA LAS "), p.EndAt);
                    else ThreatState.AddClock(into.Add("PICO DE ACTIVIDAD A LAS "), p.StartAt);
                }
                else if (p.Started && (p.Sector.Left == s || p.Sector.Right == s))
                {
                    if (into.Length > start) into.Add(" · ");
                    into.Add("ACTIVIDAD ELEVADA POR EL PICO EN ").Add(p.Sector.Callsign);
                }
            }

            if (state.RaisedOn(s))
            {
                if (into.Length > start) into.Add(" · ");
                into.Add("ELEVADO POR EL PLAN DE ALERTA");
            }

            return into;
        }

        /// <summary>Marca de inteligencia de la tarjeta de un sector: pico o horda sobre él o en un vecino.</summary>
        internal static string SectorMark(ThreatState state, FrontSector s, out bool peak, out bool horde)
        {
            peak = false;
            horde = false;
            if (state == null || !state.Active) return string.Empty;
            var sb = new StringBuilder();
            Horde h = state.Horde;
            if (h != null && h.Warned && h.Sector == s)
            {
                horde = true;
                sb.Append(h.Started ? "HORDA EN CURSO: OLEADA " + h.Wave + " DE " + h.Waves : "HORDA ANUNCIADA: CONTACTO A LAS " + ThreatState.Clock(h.StartAt));
            }

            ActivityPeak p = state.Peak;
            if (p != null)
            {
                if (p.Sector == s)
                {
                    peak = true;
                    if (sb.Length > 0) sb.Append(" · ");
                    sb.Append(p.Started ? "PICO DE ACTIVIDAD HASTA LAS " + ThreatState.Clock(p.EndAt) : "PICO DE ACTIVIDAD A LAS " + ThreatState.Clock(p.StartAt));
                }
                else if (p.Started && (p.Sector.Left == s || p.Sector.Right == s))
                {
                    if (sb.Length > 0) sb.Append(" · ");
                    sb.Append("ACTIVIDAD ELEVADA POR EL PICO EN ").Append(p.Sector.Callsign);
                }
            }

            if (state.RaisedOn(s))
            {
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append("ELEVADO POR EL PLAN DE ALERTA");
            }

            return sb.ToString();
        }

        internal string Shape() => _reports.Count + "|" + _hordes.Count + "|" + (Visible ? 1 : 0);

        /// <summary>El mismo texto que <see cref="Shape"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.91).</summary>
        internal TextComposer AddShape(TextComposer into) => into.Add(_reports.Count).Add('|').Add(_hordes.Count).Add('|').Add(Visible ? 1 : 0);

        // ---------------------------------------------------------------- Órdenes

        public static SetAlertPlanCommand SetPlan(GameManager game, AlertPlan plan)
        {
            ThreatState state;
            if (game == null || game.State != GameState.Running || !game.Context.Services.TryGet(out state) || state.Plan == plan) return null;
            var cmd = new SetAlertPlanCommand(plan);
            game.Enqueue(cmd);
            return cmd;
        }

        private static string Hours(double h) => (Math.Abs(h - Math.Round(h)) < 1e-9 ? Math.Round(h).ToString("0", CultureInfo.InvariantCulture) : h.ToString("0.0", CultureInfo.InvariantCulture)) + " H";
    }
}
