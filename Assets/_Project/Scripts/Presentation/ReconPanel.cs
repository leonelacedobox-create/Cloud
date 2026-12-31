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

        /// <summary>El mismo texto que <see cref="Shape"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.81).</summary>
        internal TextComposer AddShape(TextComposer into)
            => Visible ? into.Add('R').Add(_sectors.Count).Add('.').Add(_choices.Count).Add('.').Add(_missions.Count).Add('.').Add(_teams.Count).Add('.').Add(_journal.Count) : into.Add('-');

        /// <summary>
        /// Puerta de la parte (0.0.81): la sección cambia con su revisión. Sin ella cambian el valor de la información, que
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
                return;
            }

            Visible = true;
            bool running = game.State == GameState.Running;
            long now = ThreatState.MinuteOf(game.CurrentTime);
            if (Unchanged(game, state, selected, now)) return;
            using RefreshGate.Reading reads = _gate.Record();
            ReconDefinition sec = state.Section;
            HeaderText = ReconState.Callsign + " · " + state.Teams.Count + (state.Teams.Count == 1 ? " EQUIPO" : " EQUIPOS") + " · " + state.TeamsOut + " EN MISIÓN · " + state.FreeTeams
                + (state.FreeTeams == 1 ? " DISPONIBLE" : " DISPONIBLES");
            RuleText = "LA INFORMACIÓN VALE " + sec.Validity + " H · AL MÁXIMO: PREAVISO DE HORDA +" + ReconState.Number(sec.HordeHours) + " H, VIGILANCIA +" + ReconState.Percent(sec.Watch)
                + " · EL PLAN SALE POR DEBAJO DEL " + ReconState.Percent(sec.AutoBelow);
            BindTeams(state);
            BindSectors(state, selected, now);
            BindChoices(game, state, selected, now, running);
            BindMissions(state, now, running);
            _journal.Clear();
            for (int i = 0; i < state.Journal.Count && i < JournalLines; i++) _journal.Add(ThreatState.Clock(state.Journal[i].Minute) + " " + state.Journal[i].Text);
            int dead = state.TotalDead, wounded = state.TotalWounded;
            TotalsText = "MISIONES " + state.TotalMissions + " · CUMPLIDAS " + state.TotalCompleted + " · REPLEGADAS " + (state.TotalWithdrawn + state.TotalRecalled) + " · CONTACTOS "
                + state.TotalContacts + " · BAJAS " + dead + (dead == 1 ? " MUERTO, " : " MUERTOS, ") + wounded + (wounded == 1 ? " HERIDO" : " HERIDOS") + " · HORDAS DESCUBIERTAS "
                + state.TotalDetected + " · PREAVISO GANADO " + ReconState.Span(state.TotalLeadMinutes);
        }

        private void BindTeams(ReconState state)
        {
            _teams.Clear();
            for (int i = 0; i < state.Teams.Count; i++)
            {
                ReconTeam t = state.Teams[i];
                var sb = new StringBuilder(t.Name).Append(" · ").Append(t.Fit).Append(" DE ").Append(t.Men).Append(" APTOS · ");
                if (t.Mission != null) sb.Append("EN MISIÓN ").Append(t.Mission.Code).Append(" SOBRE ").Append(t.Mission.Target);
                else if (t.Fit < state.Section.MinMen) sb.Append("SIN HOMBRES PARA SALIR");
                else sb.Append("EN BASE");
                if (t.Wounded > 0) sb.Append(" · ").Append(t.Wounded).Append(t.Wounded == 1 ? " HERIDO, ALTA " : " HERIDOS, PRIMERA ALTA ").Append(ReconState.When(Min(t.WoundedUntil)));
                if (t.Vacancies > 0) sb.Append(" · ").Append(t.Vacancies).Append(t.Vacancies == 1 ? " VACANTE, RELEVO " : " VACANTES, PRIMER RELEVO ").Append(ReconState.When(Min(t.VacantUntil)));
                _teams.Add(sb.ToString());
            }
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
                r.DetailText = v > 1e-9 && !s.Fallen ? x.By + " · " + ReconState.Rate(x.Contacts) + " CONTACTOS/H DE NOCHE · " + state.UntilText(x) : string.Empty;
                r.EffectText = x.Applied > 1e-9 ? "PREAVISO DE HORDA +" + (x.Applied * state.Section.HordeHours).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " H · VIGILANCIA +"
                    + ReconState.Percent(x.Applied * state.Section.Watch) : string.Empty;
                ReconMission m = state.On(s);
                r.MissionText = m != null ? m.Code + " EN CURSO, REGRESO A LAS " + ThreatState.Clock(m.EndAt) : string.Empty;
                r.PlanText = x.Plan != null ? "PLAN: " + x.Plan.Name : string.Empty;
                r.Selected = selected != null && s == selected;
            }

            SelectedId = selected != null ? selected.Sector.Id : string.Empty;
            SelectedCallsign = selected != null ? selected.Callsign : string.Empty;
        }

        private void BindChoices(GameManager game, ReconState state, FrontSector selected, long now, bool running)
        {
            _choices.Clear();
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
                var row = new ReconChoiceRow
                {
                    Id = d.Id,
                    Label = d.Name + " (" + d.Abbr + ")",
                    TermsText = Terms(state, d),
                    NoteText = Note(d, front ? null : selected),
                    Front = front,
                    CanOrder = running && r == ReconResult.Ok,
                    Reason = r == ReconResult.Ok ? (running ? string.Empty : "CAMPAÑA DETENIDA") : detail,
                    Plannable = !front && ReconState.Plannable(d),
                    IsPlan = !front && intel != null && intel.Plan == d,
                    Description = d.Description,
                };
                _choices.Add(row);
            }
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

        private static string Note(ReconDefinition d, FrontSector s)
        {
            var sb = new StringBuilder();
            if (d.Coverage == ReconCoverage.All) sb.Append("TODO EL FRENTE");
            else
            {
                sb.Append("SOBRE ").Append(s != null ? s.Callsign : "EL SECTOR");
                if (d.Coverage == ReconCoverage.Wide) sb.Append(" Y SUS VECINOS (").Append(ReconState.Percent(d.Spill)).Append(" DE LA CALIDAD)");
            }

            if (d.WindowText.Length > 0) sb.Append(" · ").Append(d.WindowText);
            if (d.Detect) sb.Append(" · DESCUBRE HORDAS EN FORMACIÓN TRAS ").Append(ReconState.Span(ReconState.DetectAfter)).Append(" EN POSICIÓN");
            if (d.Continuous) sb.Append(" · NOVEDADES CADA HORA");
            return sb.ToString();
        }

        private void BindMissions(ReconState state, long now, bool running)
        {
            _missions.Clear();
            for (int i = 0; i < state.Underway.Count; i++)
            {
                ReconMission m = state.Underway[i];
                var title = new StringBuilder(m.Code).Append(" SOBRE ").Append(m.Target);
                if (m.Team != null) title.Append(" · ").Append(m.Team.Name).Append(" · ").Append(ReconState.Men(m.Men));
                if (m.Auto) title.Append(" · PLAN");
                var status = new StringBuilder("REGRESO A LAS ").Append(ThreatState.Clock(m.EndAt)).Append(" · QUEDAN ").Append(ReconState.Span(System.Math.Max(0, m.EndAt - now)));
                status.Append(m.Contacts == 0 ? " · SIN CONTACTOS" : " · " + m.Contacts + (m.Contacts == 1 ? " CONTACTO" : " CONTACTOS"));
                if (m.Detected) status.Append(" · HORDA DESCUBIERTA");
                _missions.Add(new ReconMissionRow
                {
                    Serial = m.Serial,
                    Code = m.Code,
                    Title = title.ToString(),
                    StatusText = status.ToString(),
                    Progress = m.Progress(now),
                    Auto = m.Auto,
                    CanRecall = running,
                });
            }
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
