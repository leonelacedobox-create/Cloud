using System;
using System.Text;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Combat.Recon
{
    /// <summary>
    /// SECCIÓN DE RECONOCIMIENTO (0.0.67, Frontline, orden 4: antes de la Sección de Inteligencia, que anuncia en el
    /// mismo minuto la horda que descubre una patrulla). Con el enlace y su autorización entra en servicio y, cada minuto:
    /// <list type="bullet">
    /// <item>Completa los equipos de las mejoras, reincorpora a los heridos con el alta y cubre las vacantes con la reserva.</item>
    /// <item>Cuenta el preaviso ganado sobre cada horda anunciada respecto al que habría tenido sin reconocimiento.</item>
    /// <item>Lleva cada misión: contactos según la amenaza del sector (con bajas, la patrulla se repliega con parte de la
    /// información), descubrimiento de una horda en formación, novedades horarias de la observación continua y regreso
    /// con la información a su hora.</item>
    /// <item>A cada hora en punto, pone en vigor el valor de la información de cada sector, que cae con las horas, y saca
    /// las misiones del plan de reconocimiento sobre los sectores cuya información baja del umbral.</item>
    /// <item>A la hora del parte, da el parte diario de inteligencia.</item>
    /// </list>
    /// </summary>
    public sealed class ReconSystem : SimulationSystemBase, IRestoreFinalizer
    {
        public const string SystemId = "cmb.recon";

        public const string MissionsCounter = "cmb.recon.missions";

        public const string ContactsCounter = "cmb.recon.contacts";

        public const string DetectedCounter = "cmb.recon.detected";

        private ReconState _state;

        public override string Id => SystemId;

        public override string DisplayName => ReconState.Callsign;

        public override SimulationPhase Phase => SimulationPhase.Frontline;

        public override int Order => 4;

        protected override string Callsign => ReconState.Callsign;

        protected override void OnInitialize()
        {
            Context.Services.TryGet(out _state);
        }

        public void OnRestoreCompleted(RestoreContext context)
        {
            if (_state != null && _state.Configured) _state.ApplyAll();
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (_state == null || !_state.Configured || _state.Threat == null) return;
            if (!_state.Perimeter.Active || !_state.Threat.Active) return;
            long now = ThreatState.MinuteOf(tick.CampaignTime);
            if (now == _state.Now) return;
            _state.Now = now;
            if (!_state.Active)
            {
                if (!Authorized(_state.Section.Unlock)) return;
                Activate(now);
            }

            int added = _state.EnsureTeams();
            if (added > 0)
            {
                Tell(now, Precedence.Routine, "SE INCORPORA" + (added == 1 ? " UN EQUIPO" : "N " + added + " EQUIPOS") + " A LA SECCIÓN: " + _state.Teams.Count + " EQUIPOS DE "
                    + _state.Section.Men + " HOMBRES.", false);
            }

            Recover(now);
            Hordes(now);
            Missions(now, tick.DayPhase);
            if (now % 60 == 0)
            {
                for (int i = 0; i < _state.Intel.Count; i++) _state.Apply(_state.Intel[i], now);
                Plan(now);
            }

            // Parte diario solo con actividad de la sección: sin misiones ni información no hay nada que comunicar.
            if (now % 1440 == _state.Section.ReportHour * 60L && _state.LastReportDay != (int)(now / 1440) && (_state.TotalMissions > 0 || _state.Underway.Count > 0))
            {
                _state.LastReportDay = (int)(now / 1440);
                Report(LogChannel.Combat, Precedence.Routine, DailyText(_state));
            }
        }

        private bool Authorized(string unlock)
        {
            if (string.IsNullOrEmpty(unlock)) return true;
            IUnlockQuery unlocks;
            return Context.Services.TryGet(out unlocks) && unlocks.IsUnlocked(unlock);
        }

        private void Activate(long now)
        {
            _state.Active = true;
            _state.EnsureTeams();
            ReconDefinition d = _state.Section;
            Tell(now, Precedence.Routine, ReconState.Callsign + " EN SERVICIO: " + _state.Teams.Count + " EQUIPOS DE " + d.Men + " HOMBRES, " + d.MinMen
                + " APTOS PARA SALIR. LA INFORMACIÓN DE CADA SECTOR VALE " + d.Validity + " H; CON SU VALOR MÁXIMO ADELANTA " + ReconState.Number(d.HordeHours)
                + " H EL PREAVISO DE HORDA SOBRE EL SECTOR Y MEJORA UN " + ReconState.Percent(d.Watch) + " LA VIGILANCIA DE SUS ACCESOS.", false);
        }

        // ---------------------------------------------------------------- Equipos

        private void Recover(long now)
        {
            for (int i = 0; i < _state.Teams.Count; i++)
            {
                ReconTeam t = _state.Teams[i];
                int healed = 0, filled = 0;
                for (int k = t.WoundedList.Count - 1; k >= 0; k--)
                {
                    if (t.WoundedList[k] > now) continue;
                    t.WoundedList.RemoveAt(k);
                    healed++;
                }

                for (int k = t.VacantList.Count - 1; k >= 0; k--)
                {
                    if (t.VacantList[k] > now) continue;
                    t.VacantList.RemoveAt(k);
                    filled++;
                }

                if (healed == 0 && filled == 0) continue;
                _state.Touch();
                var sb = new StringBuilder(t.Name).Append(": ");
                if (healed > 0) sb.Append(healed == 1 ? "SE REINCORPORA UN HERIDO DEL PUESTO DE SOCORRO" : "SE REINCORPORAN " + healed + " HERIDOS DEL PUESTO DE SOCORRO");
                if (healed > 0 && filled > 0) sb.Append("; ");
                if (filled > 0) sb.Append(filled == 1 ? "LA RESERVA CUBRE UNA VACANTE" : "LA RESERVA CUBRE " + filled + " VACANTES");
                sb.Append(". ").Append(t.Fit).Append(" DE ").Append(t.Men).Append(" APTOS.");
                Tell(now, Precedence.Routine, sb.ToString(), false);
            }
        }

        // ---------------------------------------------------------------- Hordas

        /// <summary>Preaviso ganado sobre la horda anunciada: el que habría tenido sin la información ni el descubrimiento.</summary>
        private void Hordes(long now)
        {
            Horde h = _state.Threat.Horde;
            if (h == null || !h.Warned || h.Night == _state.LastHordeNight) return;
            _state.LastHordeNight = h.Night;
            _state.Touch();
            long created = h.Night * 1440L + ThreatState.HordeHour * 60L;
            long plain = Math.Max(created, h.StartAt - (long)Math.Round(_state.Threat.HordeWarning * 60));
            long gained = plain - h.WarnAt;
            SectorIntel intel = _state.IntelOf(h.Sector);
            bool counted = intel != null && _state.ValueOf(h.Sector) >= ReconState.CurrentAt - 1e-9;
            if (gained <= 0 && !counted) return;
            var sb = new StringBuilder("HORDA SOBRE ").Append(h.Sector.Callsign).Append(": ");
            if (gained > 0)
            {
                _state.TotalForewarned++;
                _state.TotalLeadMinutes += gained;
                sb.Append("PREAVISO ADELANTADO ").Append(ReconState.Span(gained)).Append(" POR EL RECONOCIMIENTO DEL SECTOR");
                if (intel != null && intel.By.Length > 0) sb.Append(" (").Append(intel.By).Append(')');
            }

            if (gained > 0) sb.Append(". ");
            sb.Append("RECUENTO DE LA SECCIÓN: ").Append(h.Total).Append(" INFECTADOS EN ").Append(h.Waves).Append(h.Waves == 1 ? " OLEADA." : " OLEADAS.");

            Tell(now, Precedence.Priority, sb.ToString(), false);
        }

        // ---------------------------------------------------------------- Misiones

        private void Missions(long now, DayPhase phase)
        {
            if (_state.Underway.Count == 0) return;
            DeterministicRandom rng = Context.GetRandomStream(ReconState.RandomStream);
            for (int i = _state.Underway.Count - 1; i >= 0; i--)
            {
                if (i >= _state.Underway.Count) continue;
                ReconMission m = _state.Underway[i];
                ReconDefinition d = m.Definition;
                if (m.Sector != null && m.Sector.Fallen)
                {
                    _state.Finish(m, ReconEnd.Lost);
                    Tell(now, Precedence.Priority, m.Code + " SOBRE " + m.Target + ": SECTOR CAÍDO, LA PATRULLA SE REPLIEGA SIN INFORMACIÓN.", true);
                    continue;
                }

                if (m.Sector != null && d.Risk > 0 && m.Men > 0 && rng.Chance(ContactChance(_state, m, phase)))
                {
                    int casualties;
                    string text = Contact(_state, m, now, rng, Context, out casualties);
                    if (casualties > 0)
                    {
                        Tell(now, Precedence.Priority, text + " LA PATRULLA ROMPE EL CONTACTO Y SE REPLIEGA. " + Return(_state, m, now, rng, ReconEnd.Withdrawn), true);
                        continue;
                    }

                    Tell(now, Precedence.Routine, text, false);
                }

                if (d.Detect && m.Sector != null && now - m.StartAt >= ReconState.DetectAfter) Detect(m, now);
                if (d.Continuous && now < m.EndAt && now > m.StartAt && (now - m.StartAt) % 60 == 0)
                {
                    string news = Watch(_state, m, now, rng);
                    if (news.Length > 0) Tell(now, Precedence.Routine, news, false);
                }

                if (now >= m.EndAt) Tell(now, Precedence.Routine, Return(_state, m, now, rng, ReconEnd.Completed), false);
            }
        }

        /// <summary>Probabilidad por minuto de contacto: el riesgo por hora de la misión por la amenaza del sector (×0,25 a ×4 de la básica), doble con una horda sobre él.</summary>
        public static double ContactChance(ReconState state, ReconMission m, DayPhase phase)
        {
            if (m.Sector == null || m.Definition.Risk <= 0) return 0;
            double scale = state.Threat.ContactsPerHour(m.Sector, phase) / (PerimeterState.ContactsPerHour);
            scale = Math.Max(ReconState.MinThreatScale, Math.Min(ReconState.MaxThreatScale, scale));
            double hour = Math.Min(0.9, m.Definition.Risk * scale * (state.Threat.HordeOn(m.Sector) ? 2 : 1));
            return 1 - Math.Pow(1 - hour, 1 / 60.0);
        }

        /// <summary>Contacto de la patrulla: bajas entre las del catálogo, la parte que muere según la letalidad.</summary>
        internal static string Contact(ReconState state, ReconMission m, long now, DeterministicRandom rng, SimulationContext context, out int casualties)
        {
            ReconDefinition d = m.Definition;
            m.Contacts++;
            state.TotalContacts++;
            context?.Counters.Increment(ContactsCounter);
            int n = Math.Min(m.Men, rng.NextInt(d.WoundsMin, d.WoundsMax + 1));
            double lethal = Math.Max(0, Math.Min(1, d.Lethality * (context != null ? Math.Max(0, context.Modifiers.Factor(StatKeys.CombatLethality)) : 1)));
            int dead = 0, wounded = 0;
            for (int k = 0; k < n; k++)
            {
                if (rng.Chance(lethal)) dead++;
                else wounded++;
            }

            m.Men -= n;
            m.Dead += dead;
            m.Wounded += wounded;
            state.TotalDead += dead;
            state.TotalWounded += wounded;
            ReconTeam t = m.Team;
            if (t != null)
            {
                t.Casualties += n;
                for (int k = 0; k < dead; k++) t.VacantList.Add(now + state.Section.ReplaceHours * 60L);
                for (int k = 0; k < wounded; k++) t.WoundedList.Add(now + state.Section.WoundHours * 60L);
            }

            casualties = n;
            state.Touch();
            var sb = new StringBuilder(m.Code).Append(" SOBRE ").Append(m.Target).Append(": CONTACTO CON UN GRUPO DE INFECTADOS DELANTE DE LOS ACCESOS. ");
            if (n == 0) sb.Append("SIN BAJAS; LA PATRULLA SIGUE.");
            else
            {
                sb.Append("BAJAS: ");
                if (dead > 0) sb.Append(dead).Append(dead == 1 ? " MUERTO" : " MUERTOS");
                if (dead > 0 && wounded > 0) sb.Append(", ");
                if (wounded > 0) sb.Append(wounded).Append(wounded == 1 ? " HERIDO" : " HERIDOS");
                sb.Append('.');
            }

            return sb.ToString();
        }

        private void Detect(ReconMission m, long now)
        {
            Horde h = _state.Threat.Horde;
            if (h == null || h.Warned || h.Sector != m.Sector || h.WarnAt <= now) return;
            long gained = h.WarnAt - now;
            h.WarnAt = now;
            m.Detected = true;
            _state.TotalDetected++;
            _state.Touch();
            Context.Counters.Increment(DetectedCounter);
            Tell(now, Precedence.Immediate, m.Code + " SOBRE " + m.Target + ": MOVIMIENTO DE GRAN ENTIDAD FRENTE AL SECTOR. HORDA EN FORMACIÓN, " + h.Total + " INFECTADOS SEGÚN EL RECUENTO"
                + " DE LA PATRULLA; PRIMER CONTACTO PREVISTO A LAS " + ThreatState.Clock(h.StartAt) + ". LA SECCIÓN DE INTELIGENCIA LA ANUNCIA " + ReconState.Span(gained) + " ANTES.", true);
        }

        /// <summary>Novedades horarias de la observación continua: renueva la información del sector.</summary>
        internal static string Watch(ReconState state, ReconMission m, long now, DeterministicRandom rng)
        {
            m.LastObserved = now;
            if (!Observe(state, m.Sector, m.Definition.Quality, now, m.Code, rng)) return string.Empty;
            SectorIntel i = state.IntelOf(m.Sector);
            return m.Code + " SOBRE " + m.Target + ": SIN NOVEDAD EN LA APROXIMACIÓN. CONTACTOS PREVISTOS DE NOCHE " + ReconState.Rate(i.Contacts) + " POR HORA.";
        }

        /// <summary>
        /// Regreso de la misión con su información: completa, o con la parte de lo recorrido (al menos la cuarta parte de la
        /// calidad) si se repliega antes de tiempo. Devuelve el parte.
        /// </summary>
        internal static string Return(ReconState state, ReconMission m, long now, DeterministicRandom rng, ReconEnd end)
        {
            ReconDefinition d = m.Definition;
            double quality = d.Quality * (end == ReconEnd.Completed ? 1 : Math.Max(ReconState.PartialFloor, m.Progress(now)));
            state.Finish(m, end);
            var sb = new StringBuilder();
            if (end == ReconEnd.Completed) sb.Append(m.Code).Append(" SOBRE ").Append(m.Target).Append(" CUMPLIDA");
            else if (end == ReconEnd.Recalled) sb.Append(m.Code).Append(" SOBRE ").Append(m.Target).Append(" REPLEGADA POR ORDEN DEL MANDO");
            else sb.Append("REGRESO DE ").Append(m.Code);
            if (end != ReconEnd.Completed) sb.Append(" CON EL ").Append(ReconState.Percent(quality / d.Quality)).Append(" DE LA INFORMACIÓN");
            sb.Append(": ");
            int updated = 0;
            if (d.Coverage == ReconCoverage.All)
            {
                for (int i = 0; i < state.Perimeter.Sectors.Count; i++)
                {
                    FrontSector s = state.Perimeter.Sectors[i];
                    if (!Observe(state, s, quality, now, m.Code, rng)) continue;
                    if (updated++ > 0) sb.Append("; ");
                    sb.Append(SectorText(state, s));
                }
            }
            else
            {
                if (Observe(state, m.Sector, quality, now, m.Code, rng))
                {
                    updated++;
                    sb.Append(SectorText(state, m.Sector));
                    string seen = Sightings(state, m.Sector);
                    if (seen.Length > 0) sb.Append(". ").Append(seen);
                }

                if (d.Coverage == ReconCoverage.Wide)
                {
                    foreach (FrontSector n in new[] { m.Sector.Left, m.Sector.Right })
                    {
                        if (n == null || !Observe(state, n, quality * d.Spill, now, m.Code, rng)) continue;
                        sb.Append(updated++ > 0 ? "; " : string.Empty).Append(SectorText(state, n));
                    }
                }
            }

            if (updated == 0) sb.Append("SIN MEJORA SOBRE LA INFORMACIÓN EN VIGOR");
            sb.Append('.');
            if (m.Team != null) sb.Append(' ').Append(m.Team.Name).Append(" EN BASE CON ").Append(m.Team.Fit).Append(" DE ").Append(m.Team.Men).Append(" APTOS.");
            return sb.ToString();
        }

        /// <summary>"PN AL DÍA HASTA D+2 02:00, CONTACTOS PREVISTOS DE NOCHE 1.4 POR HORA".</summary>
        private static string SectorText(ReconState state, FrontSector s)
        {
            SectorIntel i = state.IntelOf(s);
            return s.Callsign + " " + state.UntilText(i) + ", CONTACTOS PREVISTOS DE NOCHE " + ReconState.Rate(i.Contacts) + " POR HORA";
        }

        /// <summary>Confirmación del pico de actividad o de la horda anunciados sobre el sector.</summary>
        private static string Sightings(ReconState state, FrontSector s)
        {
            ThreatState t = state.Threat;
            var sb = new StringBuilder();
            if (t.Peak != null && t.Peak.Sector == s)
            {
                sb.Append(t.Peak.Started ? "PICO DE ACTIVIDAD EN CURSO HASTA LAS " + ThreatState.Clock(t.Peak.EndAt) : "PICO DE ACTIVIDAD CONFIRMADO PARA LAS " + ThreatState.Clock(t.Peak.StartAt));
            }

            if (t.Horde != null && t.Horde.Warned && t.Horde.Sector == s)
            {
                if (sb.Length > 0) sb.Append(". ");
                sb.Append("HORDA CONFIRMADA: ").Append(t.Horde.Remaining).Append(" INFECTADOS POR LLEGAR");
            }

            return sb.ToString();
        }

        /// <summary>Observa el sector: contactos previstos de noche con un error que crece al bajar la calidad, y la composición de la fase.</summary>
        private static bool Observe(ReconState state, FrontSector s, double quality, long now, string by, DeterministicRandom rng)
        {
            if (s == null || s.Fallen) return false;
            double noise = 1 + rng.Range(-1, 1) * (1 - Math.Min(1, quality)) * 0.4;
            double contacts = state.Threat.ContactsPerHour(s, DayPhase.Night) * noise;
            return state.Observe(s, quality, now, by, contacts, ThreatState.MixText(state.Threat.Stage));
        }

        // ---------------------------------------------------------------- Plan

        private void Plan(long now)
        {
            IUnlockQuery unlocks;
            Context.Services.TryGet(out unlocks);
            for (int i = 0; i < _state.Intel.Count; i++)
            {
                SectorIntel x = _state.Intel[i];
                if (x.Plan == null || x.Sector.Fallen || _state.On(x.Sector) != null) continue;
                if (x.Value(now, _state.Section.Validity) >= _state.Section.AutoBelow - 1e-9) continue;
                string detail;
                ReconTeam team;
                if (_state.Check(x.Plan, x.Sector, unlocks, now, out detail, out team) != ReconResult.Ok) continue;
                ReconMission m = _state.Launch(x.Plan, x.Sector, team, now, true);
                Context.Counters.Increment(MissionsCounter);
                Tell(now, Precedence.Routine, "PLAN DE RECONOCIMIENTO: " + LaunchText(_state, m), false);
            }
        }

        // ---------------------------------------------------------------- Textos

        /// <summary>"PAP-4 SALE SOBRE PN CON EL EQUIPO 1 (4 HOMBRES): 3 H, REGRESO A LAS 1720. COSTE: 6 U DE RACIONES."</summary>
        public static string LaunchText(ReconState state, ReconMission m)
        {
            var sb = new StringBuilder(m.Code).Append(" (").Append(m.Definition.Name).Append(") SALE SOBRE ").Append(m.Target);
            if (m.Team != null) sb.Append(" CON EL ").Append(m.Team.Name).Append(" (").Append(ReconState.Men(m.Men)).Append(')');
            sb.Append(": ").Append(ReconState.Span(m.EndAt - m.StartAt)).Append(", REGRESO A LAS ").Append(ThreatState.Clock(m.EndAt)).Append(". COSTE: ")
                .Append(state.Describe(m.Definition.Cost)).Append('.');
            return sb.ToString();
        }

        /// <summary>Parte diario de inteligencia: información de cada sector, misiones en curso y equipos.</summary>
        public static string DailyText(ReconState state)
        {
            var sb = new StringBuilder("PARTE DE INTELIGENCIA DE LAS ").Append(ThreatState.Clock(state.Now)).Append(": ");
            for (int i = 0; i < state.Intel.Count; i++)
            {
                SectorIntel x = state.Intel[i];
                if (i > 0) sb.Append("; ");
                if (x.Sector.Fallen)
                {
                    sb.Append(x.Sector.Callsign).Append(" CAÍDO");
                    continue;
                }

                double v = x.Value(state.Now, state.Section.Validity);
                sb.Append(x.Sector.Callsign).Append(' ').Append(ReconState.LevelText(v));
                if (v > 1e-9) sb.Append(" (").Append(x.By).Append(", ").Append(ReconState.Rate(x.Contacts)).Append(" CONTACTOS/H DE NOCHE)");
                ReconMission m = state.On(x.Sector);
                if (m != null) sb.Append(", ").Append(m.Code).Append(" EN CURSO");
            }

            int wounded = 0, vacant = 0;
            for (int i = 0; i < state.Teams.Count; i++)
            {
                wounded += state.Teams[i].Wounded;
                vacant += state.Teams[i].Vacancies;
            }

            sb.Append(". EQUIPOS: ").Append(state.FreeTeams).Append(" DISPONIBLES, ").Append(state.TeamsOut).Append(" EN MISIÓN DE ").Append(state.Teams.Count)
                .Append("; ").Append(wounded).Append(wounded == 1 ? " HERIDO" : " HERIDOS").Append(", ").Append(vacant).Append(vacant == 1 ? " VACANTE." : " VACANTES.");
            return sb.ToString();
        }

        private void Tell(long now, Precedence precedence, string text, bool adverse)
        {
            _state.Note(now, text, adverse);
            Report(LogChannel.Combat, precedence, text);
        }
    }
}
