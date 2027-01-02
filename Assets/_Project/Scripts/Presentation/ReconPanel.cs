using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Recon;
using Retaguardia.Combat.Threat;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Presentation
{
    /// <summary>Información de reconocimiento de un sector en el panel.</summary>
    public sealed class ReconSectorRow
    {
        public string Id { get; internal set; } = string.Empty;

        public string Callsign { get; internal set; } = string.Empty;

        /// <summary>Valor de la información (0–1), para la barra.</summary>
        public double Value { get; internal set; }

        /// <summary>"AL DÍA", "RECIENTE", "ANTIGUA", "SIN DATOS" o "CAÍDO".</summary>
        public string LevelText { get; internal set; } = string.Empty;

        /// <summary>"PAP-4 · 1.4 CONTACTOS/H DE NOCHE · AL DÍA HASTA D+2 02:00" o vacío.</summary>
        public string DetailText { get; internal set; } = string.Empty;

        /// <summary>"PREAVISO DE HORDA +1.7 H · VIGILANCIA +9 %" o vacío.</summary>
        public string EffectText { get; internal set; } = string.Empty;

        /// <summary>"PAP-4 EN CURSO, REGRESO A LAS 1720" o vacío.</summary>
        public string MissionText { get; internal set; } = string.Empty;

        /// <summary>"PLAN: PATRULLA A PIE" o vacío.</summary>
        public string PlanText { get; internal set; } = string.Empty;

        public bool Current { get; internal set; }

        public bool Stale { get; internal set; }

        public bool Fallen { get; internal set; }

        public bool Selected { get; internal set; }
    }

    /// <summary>Misión del catálogo para el sector seleccionado, con sus condiciones.</summary>
    public sealed class ReconChoiceRow
    {
        public string Id { get; internal set; } = string.Empty;

        /// <summary>"PATRULLA A PIE (PAP)".</summary>
        public string Label { get; internal set; } = string.Empty;

        /// <summary>"3 H · 6 U DE RACIONES · CALIDAD 60 % · RIESGO 4 % POR HORA".</summary>
        public string TermsText { get; internal set; } = string.Empty;

        /// <summary>"SOBRE PN · SALIDA DE 0600 A 1700 · DESCUBRE HORDAS EN FORMACIÓN".</summary>
        public string NoteText { get; internal set; } = string.Empty;

        /// <summary>Cubre todo el frente: no lleva sector.</summary>
        public bool Front { get; internal set; }

        public bool CanOrder { get; internal set; }

        /// <summary>Por qué no se puede ordenar (vacío si se puede).</summary>
        public string Reason { get; internal set; } = string.Empty;

        /// <summary>Admite plan de reconocimiento sobre el sector.</summary>
        public bool Plannable { get; internal set; }

        /// <summary>Es el plan en vigor del sector seleccionado.</summary>
        public bool IsPlan { get; internal set; }

        public string Description { get; internal set; } = string.Empty;

        /// <summary>La misión de la fila: su rótulo y sus condiciones no cambian con ella (0.0.92).</summary>
        internal ReconDefinition Definition;
    }

    /// <summary>Misión en curso.</summary>
    public sealed class ReconMissionRow
    {
        public int Serial { get; internal set; }

        public string Code { get; internal set; } = string.Empty;

        /// <summary>"PAP-4 SOBRE PN · EQUIPO 1 · 4 HOMBRES".</summary>
        public string Title { get; internal set; } = string.Empty;

        /// <summary>"REGRESO A LAS 1720 · QUEDAN 1 H 10 MIN · SIN CONTACTOS".</summary>
        public string StatusText { get; internal set; } = string.Empty;

        public double Progress { get; internal set; }

        public bool Auto { get; internal set; }

        public bool CanRecall { get; internal set; }
    }

    /// <summary>
    /// Panel SECCIÓN DE RECONOCIMIENTO de la pestaña FRENTE (0.0.67): equipos con sus aptos, heridos y vacantes; la
    /// información de cada sector con su valor, su vigencia y sus efectos, la misión en curso y el plan; las misiones del
    /// catálogo para el sector seleccionado con su coste, calidad y riesgo, y si se pueden ordenar o planificar; las
    /// misiones en curso con su avance y REPLEGAR; diario y totales. Solo lee el estado.
    /// </summary>
    public sealed class ReconPanel
    {
        public const int JournalLines = 6;

        private readonly RefreshGate _gate = new RefreshGate();
        private readonly List<ReconSectorRow> _sectors = new List<ReconSectorRow>();
        private readonly List<ReconChoiceRow> _choices = new List<ReconChoiceRow>();
        private readonly List<ReconMissionRow> _missions = new List<ReconMissionRow>();
        private readonly List<string> _teams = new List<string>();
        private readonly List<string> _journal = new List<string>();

        // 0.0.92: los textos se componen aquí y conservan su cadena mientras dicen lo mismo.
        private readonly TextComposer _text = new TextComposer(256);
        private readonly TextLines _journalLines = new TextLines();

        public bool Visible { get; private set; }

        /// <summary>"SECCIÓN DE RECONOCIMIENTO · 2 EQUIPOS · 1 EN MISIÓN · 1 DISPONIBLE".</summary>
        public string HeaderText { get; private set; } = string.Empty;

        /// <summary>"LA INFORMACIÓN VALE 24 H · AL MÁXIMO: PREAVISO DE HORDA +3 H, VIGILANCIA +15 % · PLAN POR DEBAJO DEL 30 %".</summary>
        public string RuleText { get; private set; } = string.Empty;

        public IReadOnlyList<string> Teams => _teams;

        public IReadOnlyList<ReconSectorRow> Sectors => _sectors;

        public string SelectedId { get; private set; } = string.Empty;

        public string SelectedCallsign { get; private set; } = string.Empty;

        /// <summary>Misiones del catálogo para el sector seleccionado (y las de todo el frente).</summary>
        public IReadOnlyList<ReconChoiceRow> Choices => _choices;

        public IReadOnlyList<ReconMissionRow> Missions => _missions;

        public IReadOnlyList<string> Journal => _journal;

        /// <summary>"MISIONES 9 · CUMPLIDAS 7 · REPLEGADAS 1 · CONTACTOS 3 · BAJAS 1 MUERTO, 2 HERIDOS · HORDAS DESCUBIERTAS 1 · PREAVISO GANADO 4 H 10 MIN".</summary>
        public string TotalsText { get; private set; } = string.Empty;

        /// <summary>Respuesta a la última orden dada desde el panel.</summary>
        public string Feedback { get; set; } = string.Empty;

        internal string Shape() => Visible ? "R" + _sectors.Count + "." + _choices.Count + "." + _missions.Count + "." + _teams.Count + "." + _journal.Count : "-";

        /// <summary>El mismo texto que <see cref="Shape"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.92).</summary>
        internal TextComposer AddShape(TextComposer into)
            => Visible ? into.Add('R').Add(_sectors.Count).Add('.').Add(_choices.Count).Add('.').Add(_missions.Count).Add('.').Add(_teams.Count).Add('.').Add(_journal.Count) : into.Add('-');

        /// <summary>
        /// Puerta de la parte (0.0.92): la sección cambia con su revisión. Sin ella cambian el valor de la información, que
        /// cae con el minuto, el que está en vigor, que se pone cada hora, la ventana de las misiones con la hora, las esperas,
        /// las autorizaciones y las caídas de sectores: entran por su valor, y el minuto solo mientras haya información con
        /// valor o una misión en curso. De Base Central, lo que se leyó al componer.
        /// </summary>
        private bool Unchanged(GameManager game, ReconState state, FrontSector selected, long now)
        {
            _gate.BeginPart(game);
            _gate.Watch(state.Economy.Base);
            _gate.AddRef(state);
            _gate.AddRef(selected);
            _gate.Add(state.Revision);
            _gate.Add(now % 1440 / 60);
            bool timed = state.Underway.Count > 0;
            for (int i = 0; i < state.Intel.Count; i++)
            {
                SectorIntel x = state.Intel[i];
                _gate.Add(x.Sector.Fallen);
                _gate.Add(x.Applied);
                if (x.Value(now, state.Section.Validity) > 0) timed = true;
            }

            IUnlockQuery unlocks;
            game.Context.Services.TryGet(out unlocks);
            for (int i = 0; i < state.Missions.Count; i++)
            {
                ReconDefinition d = state.Missions[i];
                if (d.Unlock.Length > 0) _gate.Add(unlocks != null && unlocks.IsUnlocked(d.Unlock));
                _gate.Add(state.ReadyAt(d) > now);
            }

            if (timed) _gate.Add(now);
            return !_gate.End();
        }

        internal void Refresh(GameManager game, FrontSector selected)
        {
            ReconState state;
            if (game == null || !game.Context.Services.TryGet(out state) || !state.Configured || !state.Active)
            {
                _gate.Reset();
                Visible = false;
                _sectors.Clear();
                _choices.Clear();
                _missions.Clear();
                _teams.Clear();
                _journal.Clear();
                _journalLines.Clear();
                return;
            }

            Visible = true;
            bool running = game.State == GameState.Running;
            long now = ThreatState.MinuteOf(game.CurrentTime);
            if (Unchanged(game, state, selected, now)) return;
            using RefreshGate.Reading reads = _gate.Record();
            ReconDefinition sec = state.Section;
            TextComposer t = _text;
            t.Begin().Add(ReconState.Callsign).Add(" · ").Add(state.Teams.Count).Add(state.Teams.Count == 1 ? " EQUIPO" : " EQUIPOS").Add(" · ").Add(state.TeamsOut).Add(" EN MISIÓN · ")
                .Add(state.FreeTeams).Add(state.FreeTeams == 1 ? " DISPONIBLE" : " DISPONIBLES");
            HeaderText = t.Text(HeaderText);
            AddPercent(AddPercent(AddNumber(t.Begin().Add("LA INFORMACIÓN VALE ").Add(sec.Validity).Add(" H · AL MÁXIMO: PREAVISO DE HORDA +"), sec.HordeHours).Add(" H, VIGILANCIA +"), sec.Watch)
                .Add(" · EL PLAN SALE POR DEBAJO DEL "), sec.AutoBelow);
            RuleText = t.Text(RuleText);
            BindTeams(state);
            BindSectors(state, selected, now);
            BindChoices(game, state, selected, now, running);
            BindMissions(state, now, running);
            // Cada entrada del diario conserva su línea aunque entren otras por delante.
            TextLines journal = _journalLines;
            journal.Begin();
            for (int i = 0; i < state.Journal.Count && i < JournalLines; i++)
            {
                ReconEntry e = state.Journal[i];
                if (!journal.Keep(e.Minute, e.Text)) journal.Add(e.Minute, e.Text, ThreatState.AddClock(t.Begin(), e.Minute).Add(' ').Add(e.Text).ToString());
            }

            journal.End(_journal);
            int dead = state.TotalDead, wounded = state.TotalWounded;
            t.Begin().Add("MISIONES ").Add(state.TotalMissions).Add(" · CUMPLIDAS ").Add(state.TotalCompleted).Add(" · REPLEGADAS ").Add(state.TotalWithdrawn + state.TotalRecalled)
                .Add(" · CONTACTOS ").Add(state.TotalContacts).Add(" · BAJAS ").Add(dead).Add(dead == 1 ? " MUERTO, " : " MUERTOS, ").Add(wounded).Add(wounded == 1 ? " HERIDO" : " HERIDOS")
                .Add(" · HORDAS DESCUBIERTAS ").Add(state.TotalDetected).Add(" · PREAVISO GANADO ");
            TotalsText = AddSpan(t, state.TotalLeadMinutes).Text(TotalsText);
        }

        /// <summary>Lo compuesto como línea <paramref name="i"/> de la lista: la misma cadena si dice lo mismo, o una nueva al final.</summary>
        private static void Keep(List<string> lines, int i, TextComposer t)
        {
            if (i < lines.Count) lines[i] = t.Text(lines[i]);
            else lines.Add(t.ToString());
        }

        /// <summary>El mismo texto que <see cref="ReconState.Span"/>, compuesto sin crear cadenas (0.0.92).</summary>
        internal static TextComposer AddSpan(TextComposer t, long minutes)
        {
            if (minutes < 0) minutes = 0;
            long h = minutes / 60, m = minutes % 60;
            if (h == 0) return t.Add(m, "0").Add(" MIN");
            t.Add(h, "0").Add(" H");
            return m > 0 ? t.Add(' ').Add(m, "0").Add(" MIN") : t;
        }

        /// <summary>El mismo texto que <see cref="ReconState.Number"/>, compuesto sin crear cadenas (0.0.92).</summary>
        internal static TextComposer AddNumber(TextComposer t, double v)
            => Math.Abs(v - Math.Round(v)) < 1e-9 ? t.Add(Math.Round(v), "0") : t.Add(v, "0.#");

        /// <summary>El mismo texto que <see cref="ReconState.Percent"/>, compuesto sin crear cadenas (0.0.92).</summary>
        internal static TextComposer AddPercent(TextComposer t, double v) => t.Add(Math.Round(v * 100), "0").Add(" %");

        private void BindTeams(ReconState state)
        {
            TextComposer sb = _text;
            for (int i = 0; i < state.Teams.Count; i++)
            {
                ReconTeam t = state.Teams[i];
                sb.Begin().Add(t.Name).Add(" · ").Add(t.Fit).Add(" DE ").Add(t.Men).Add(" APTOS · ");
                if (t.Mission != null) sb.Add("EN MISIÓN ").Add(t.Mission.Code).Add(" SOBRE ").Add(t.Mission.Target);
                else if (t.Fit < state.Section.MinMen) sb.Add("SIN HOMBRES PARA SALIR");
                else sb.Add("EN BASE");
                if (t.Wounded > 0) ThreatState.AddWhen(sb.Add(" · ").Add(t.Wounded).Add(t.Wounded == 1 ? " HERIDO, ALTA " : " HERIDOS, PRIMERA ALTA "), Min(t.WoundedUntil));
                if (t.Vacancies > 0) ThreatState.AddWhen(sb.Add(" · ").Add(t.Vacancies).Add(t.Vacancies == 1 ? " VACANTE, RELEVO " : " VACANTES, PRIMER RELEVO "), Min(t.VacantUntil));
                Keep(_teams, i, sb);
            }

            if (_teams.Count > state.Teams.Count) _teams.RemoveRange(state.Teams.Count, _teams.Count - state.Teams.Count);
        }

        private static long Min(IReadOnlyList<long> list)
        {
            long m = long.MaxValue;
            for (int i = 0; i < list.Count; i++) if (list[i] < m) m = list[i];
            return m == long.MaxValue ? 0 : m;
        }

        private void BindSectors(ReconState state, FrontSector selected, long now)
        {
            while (_sectors.Count < state.Intel.Count) _sectors.Add(new ReconSectorRow());
            while (_sectors.Count > state.Intel.Count) _sectors.RemoveAt(_sectors.Count - 1);
            for (int i = 0; i < state.Intel.Count; i++)
            {
                SectorIntel x = state.Intel[i];
                ReconSectorRow r = _sectors[i];
                FrontSector s = x.Sector;
                double v = x.Value(now, state.Section.Validity);
                r.Id = s.Sector.Id;
                r.Callsign = s.Callsign;
                r.Fallen = s.Fallen;
                r.Value = s.Fallen ? 0 : v;
                r.LevelText = s.Fallen ? "CAÍDO" : ReconState.LevelText(v);
                r.Current = !s.Fallen && v >= ReconState.CurrentAt - 1e-9;
                r.Stale = !s.Fallen && v < ReconState.RecentAt - 1e-9;
                TextComposer t = _text.Begin();
                if (v > 1e-9 && !s.Fallen) state.AddUntilText(t.Add(x.By).Add(" · ").Add(x.Contacts, "0.0").Add(" CONTACTOS/H DE NOCHE · "), x);
                r.DetailText = t.Text(r.DetailText);
                t.Begin();
                if (x.Applied > 1e-9) AddPercent(t.Add("PREAVISO DE HORDA +").Add(x.Applied * state.Section.HordeHours, "0.0").Add(" H · VIGILANCIA +"), x.Applied * state.Section.Watch);
                r.EffectText = t.Text(r.EffectText);
                ReconMission m = state.On(s);
                t.Begin();
                if (m != null) ThreatState.AddClock(t.Add(m.Code).Add(" EN CURSO, REGRESO A LAS "), m.EndAt);
                r.MissionText = t.Text(r.MissionText);
                t.Begin();
                if (x.Plan != null) t.Add("PLAN: ").Add(x.Plan.Name);
                r.PlanText = t.Text(r.PlanText);
                r.Selected = selected != null && s == selected;
            }

            SelectedId = selected != null ? selected.Sector.Id : string.Empty;
            SelectedCallsign = selected != null ? selected.Callsign : string.Empty;
        }

        private void BindChoices(GameManager game, ReconState state, FrontSector selected, long now, bool running)
        {
            int n = 0;
            IUnlockQuery unlocks;
            game.Context.Services.TryGet(out unlocks);
            SectorIntel intel = state.IntelOf(selected);
            for (int i = 0; i < state.Missions.Count; i++)
            {
                ReconDefinition d = state.Missions[i];
                bool front = d.Coverage == ReconCoverage.All;
                if (!front && selected == null) continue;
                if (d.Unlock.Length > 0 && (unlocks == null || !unlocks.IsUnlocked(d.Unlock))) continue;
                string detail;
                ReconTeam team;
                ReconResult r = state.Check(d, front ? null : selected, unlocks, now, out detail, out team);
                if (n == _choices.Count) _choices.Add(new ReconChoiceRow());
                ReconChoiceRow row = _choices[n++];
                if (!ReferenceEquals(row.Definition, d))
                {
                    // El rótulo, las condiciones y la descripción son de la misión: se componen al cambiar de misión.
                    row.Definition = d;
                    row.Id = d.Id;
                    row.Label = d.Name + " (" + d.Abbr + ")";
                    row.TermsText = Terms(state, d);
                    row.Description = d.Description;
                }

                row.NoteText = AddNote(_text.Begin(), d, front ? null : selected).Text(row.NoteText);
                row.Front = front;
                row.CanOrder = running && r == ReconResult.Ok;
                string reason = r == ReconResult.Ok ? (running ? string.Empty : "CAMPAÑA DETENIDA") : detail;
                if (!string.Equals(row.Reason, reason, System.StringComparison.Ordinal)) row.Reason = reason;
                row.Plannable = !front && ReconState.Plannable(d);
                row.IsPlan = !front && intel != null && intel.Plan == d;
            }

            if (_choices.Count > n) _choices.RemoveRange(n, _choices.Count - n);
        }

        /// <summary>"3 H · 6 U DE RACIONES · CALIDAD 60 % · RIESGO 4 % POR HORA".</summary>
        public static string Terms(ReconState state, ReconDefinition d)
        {
            var sb = new StringBuilder(ReconState.Span(d.Hours * 60L)).Append(" · ").Append(state.Describe(d.Cost)).Append(" · CALIDAD ").Append(ReconState.Percent(d.Quality));
            if (d.Risk > 0) sb.Append(" · RIESGO ").Append(ReconState.Percent(d.Risk)).Append(" POR HORA");
            else sb.Append(" · SIN RIESGO PARA LOS HOMBRES");
            if (d.Cooldown > 0) sb.Append(" · UNA CADA ").Append(d.Cooldown).Append(" H");
            return sb.ToString();
        }

        /// <summary>Dónde actúa la misión, su horario y lo que descubre ("SOBRE N-2 Y SUS VECINOS (50 % DE LA CALIDAD) · ...").</summary>
        private static TextComposer AddNote(TextComposer sb, ReconDefinition d, FrontSector s)
        {
            if (d.Coverage == ReconCoverage.All) sb.Add("TODO EL FRENTE");
            else
            {
                sb.Add("SOBRE ").Add(s != null ? s.Callsign : "EL SECTOR");
                if (d.Coverage == ReconCoverage.Wide) AddPercent(sb.Add(" Y SUS VECINOS ("), d.Spill).Add(" DE LA CALIDAD)");
            }

            if (d.WindowText.Length > 0) sb.Add(" · ").Add(d.WindowText);
            if (d.Detect) AddSpan(sb.Add(" · DESCUBRE HORDAS EN FORMACIÓN TRAS "), ReconState.DetectAfter).Add(" EN POSICIÓN");
            if (d.Continuous) sb.Add(" · NOVEDADES CADA HORA");
            return sb;
        }

        private void BindMissions(ReconState state, long now, bool running)
        {
            TextComposer t = _text;
            for (int i = 0; i < state.Underway.Count; i++)
            {
                ReconMission m = state.Underway[i];
                if (i == _missions.Count) _missions.Add(new ReconMissionRow());
                ReconMissionRow row = _missions[i];
                t.Begin().Add(m.Code).Add(" SOBRE ").Add(m.Target);
                if (m.Team != null) t.Add(" · ").Add(m.Team.Name).Add(" · ").Add(m.Men).Add(m.Men == 1 ? " HOMBRE" : " HOMBRES");
                if (m.Auto) t.Add(" · PLAN");
                row.Title = t.Text(row.Title);
                AddSpan(ThreatState.AddClock(t.Begin().Add("REGRESO A LAS "), m.EndAt).Add(" · QUEDAN "), Math.Max(0, m.EndAt - now));
                if (m.Contacts == 0) t.Add(" · SIN CONTACTOS");
                else t.Add(" · ").Add(m.Contacts).Add(m.Contacts == 1 ? " CONTACTO" : " CONTACTOS");
                if (m.Detected) t.Add(" · HORDA DESCUBIERTA");
                row.StatusText = t.Text(row.StatusText);
                row.Serial = m.Serial;
                row.Code = m.Code;
                row.Progress = m.Progress(now);
                row.Auto = m.Auto;
                row.CanRecall = running;
            }

            if (_missions.Count > state.Underway.Count) _missions.RemoveRange(state.Underway.Count, _missions.Count - state.Underway.Count);
        }

        /// <summary>Cursa la misión de la fila sobre el sector seleccionado (o sobre todo el frente).</summary>
        public static ReconMissionCommand Order(GameManager game, ReconPanel panel, ReconChoiceRow row)
        {
            if (game == null || panel == null || row == null || !panel.Visible || !row.CanOrder || game.State != GameState.Running) return null;
            var cmd = new ReconMissionCommand(row.Id, row.Front ? string.Empty : panel.SelectedId);
            game.Enqueue(cmd);
            panel.Feedback = "ORDEN CURSADA: " + row.Label + (row.Front ? " SOBRE TODO EL FRENTE." : " SOBRE " + panel.SelectedCallsign + ".");
            return cmd;
        }

        /// <summary>Pone la misión de la fila como plan del sector seleccionado, o lo retira si ya lo era.</summary>
        public static ReconPlanCommand TogglePlan(GameManager game, ReconPanel panel, ReconChoiceRow row)
        {
            if (game == null || panel == null || row == null || !panel.Visible || !row.Plannable || panel.SelectedId.Length == 0 || game.State != GameState.Running) return null;
            var cmd = new ReconPlanCommand(panel.SelectedId, row.IsPlan ? string.Empty : row.Id);
            game.Enqueue(cmd);
            panel.Feedback = row.IsPlan ? "ORDEN CURSADA: RETIRAR EL PLAN DE RECONOCIMIENTO SOBRE " + panel.SelectedCallsign + "."
                : "ORDEN CURSADA: PLAN DE " + row.Label + " SOBRE " + panel.SelectedCallsign + ".";
            return cmd;
        }

        /// <summary>Repliega la misión de la fila.</summary>
        public static RecallReconCommand Recall(GameManager game, ReconPanel panel, ReconMissionRow row)
        {
            if (game == null || panel == null || row == null || !panel.Visible || !row.CanRecall || game.State != GameState.Running) return null;
            var cmd = new RecallReconCommand(row.Serial);
            game.Enqueue(cmd);
            panel.Feedback = "ORDEN CURSADA: REPLEGAR " + row.Code + ".";
            return cmd;
        }
    }
}
