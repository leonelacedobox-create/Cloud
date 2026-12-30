using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.FireSupport;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Presentation
{
    /// <summary>Sección de morteros que alcanza el sector seleccionado.</summary>
    public sealed class FireSourceRow
    {
        public string Id { get; internal set; } = string.Empty;

        public string Callsign { get; internal set; } = string.Empty;

        /// <summary>"CE · 1 PIEZA · 16 GRANADAS (DOTACIÓN 16) · DEPÓSITO 8 · EFICACIA 100 %".</summary>
        public string Title { get; internal set; } = string.Empty;

        /// <summary>"LIBRE" o "MISIÓN 3: BARRERA SOBRE CE".</summary>
        public string Status { get; internal set; } = string.Empty;

        public bool Free { get; internal set; }

        /// <summary>Piezas en posición de la sección.</summary>
        public int Tubes { get; internal set; }

        /// <summary>Granadas frente a la carga de las piezas (0–1).</summary>
        public double Fill { get; internal set; }

        public bool Selected { get; internal set; }

        /// <summary>Sección propia del sector seleccionado (no la de un vecino).</summary>
        public bool Own { get; internal set; }
    }

    /// <summary>Misión de fuego que se puede elegir.</summary>
    public sealed class FireChoiceRow
    {
        public string Id { get; internal set; } = string.Empty;

        /// <summary>"HOSTIGAMIENTO".</summary>
        public string Name { get; internal set; } = string.Empty;

        /// <summary>"2 H · 6 GRANADAS POR PIEZA Y HORA · CONTACTOS −35 % · GRUPOS −25 %".</summary>
        public string Text { get; internal set; } = string.Empty;

        public string Description { get; internal set; } = string.Empty;

        public bool Selected { get; internal set; }

        /// <summary>No se puede tirar sobre el sector ahora (barrera sin horda anunciada).</summary>
        public bool Locked { get; internal set; }
    }

    /// <summary>Misión de fuego en curso sobre cualquier sector.</summary>
    public sealed class FireMissionRow
    {
        public int Number { get; internal set; }

        /// <summary>"MISIÓN 3 · HOSTIGAMIENTO SOBRE ZI DESDE CE · PLAN".</summary>
        public string Title { get; internal set; } = string.Empty;

        /// <summary>"14 GRANADAS · 3 BATIDOS · 0.8 CONTACTOS EVITADOS · HASTA LAS 1420".</summary>
        public string Text { get; internal set; } = string.Empty;

        /// <summary>Tiempo transcurrido de la misión (0–1).</summary>
        public double Progress { get; internal set; }

        /// <summary>Fuego interrumpido por falta de granadas o de piezas.</summary>
        public bool Short { get; internal set; }

        public bool Auto { get; internal set; }

        /// <summary>Misión sobre el sector seleccionado.</summary>
        public bool OnSelected { get; internal set; }
    }

    /// <summary>Presión de un sector del frente.</summary>
    public sealed class FireFrontRow
    {
        public string Callsign { get; internal set; } = string.Empty;

        /// <summary>"EMERGENCIA · 51 INF/H · BARRERA".</summary>
        public string Text { get; internal set; } = string.Empty;

        public PressureLevel Level { get; internal set; }

        public bool Selected { get; internal set; }

        public bool Fallen { get; internal set; }
    }

    /// <summary>
    /// Panel "APOYO DE FUEGOS" de la pestaña FRENTE (0.0.49): presión del sector seleccionado con su
    /// nivel y su motivo, la presión que queda con el hostigamiento en curso y el efecto de las
    /// misiones; secciones de morteros que lo alcanzan (la propia y las de los vecinos) con piezas,
    /// granadas, depósito, eficacia y estado; misión a elegir con su previsión de consumo y efecto,
    /// ORDENAR MISIÓN y el motivo del bloqueo; misiones en curso en todo el frente con SUSPENDER;
    /// PLAN DE FUEGOS automático; presión de los seis sectores, misiones terminadas y totales.
    /// </summary>
    public sealed class FireSupportPanel
    {
        /// <summary>Presión (infectados por hora) que llena la barra.</summary>
        public const double PressureCap = 60;

        private readonly List<FireSourceRow> _sources = new List<FireSourceRow>();
        private readonly List<FireChoiceRow> _choices = new List<FireChoiceRow>();
        private readonly List<FireMissionRow> _missions = new List<FireMissionRow>();
        private readonly List<FireFrontRow> _front = new List<FireFrontRow>();
        private readonly List<string> _history = new List<string>();
        private string _sectorId = string.Empty;
        private string _pickedMission = string.Empty;
        private string _pickedSource = string.Empty;

        public bool Visible { get; private set; }

        public string SectorId => _sectorId;

        /// <summary>Misión elegida (solo presentación).</summary>
        public string MissionId { get; private set; } = string.Empty;

        /// <summary>Sección elegida (solo presentación).</summary>
        public string SourceId { get; private set; } = string.Empty;

        public PressureLevel Level { get; private set; }

        /// <summary>"PRESIÓN EMERGENCIA".</summary>
        public string LevelText { get; private set; } = string.Empty;

        /// <summary>"HORDA ANUNCIADA: PRIMER CONTACTO A LAS 2326" o "SIN AMENAZA PARTICULAR SOBRE EL SECTOR".</summary>
        public string ReasonText { get; private set; } = string.Empty;

        /// <summary>"PREVISTOS 51 INFECTADOS/H (43 DE LA HORDA) · CON EL FUEGO EN CURSO 38/H".</summary>
        public string PressureText { get; private set; } = string.Empty;

        /// <summary>Presión frente a <see cref="PressureCap"/> (0–1).</summary>
        public double Fill { get; private set; }

        /// <summary>Presión que queda con el fuego en curso (0–1).</summary>
        public double MitigatedFill { get; private set; }

        /// <summary>"HOSTIGAMIENTO EN CURSO: CONTACTOS −35 %, GRUPOS −25 % · 36 INFECTADOS BATIDOS SOBRE EL SECTOR DESDE EL ENLACE".</summary>
        public string EffectText { get; private set; } = string.Empty;

        public IReadOnlyList<FireSourceRow> Sources => _sources;

        public IReadOnlyList<FireChoiceRow> Choices => _choices;

        /// <summary>Previsión de la misión elegida desde la sección elegida.</summary>
        public string PreviewText { get; private set; } = string.Empty;

        public bool CanOrder { get; private set; }

        /// <summary>Por qué no se puede ordenar (vacío si se puede).</summary>
        public string OrderBlock { get; private set; } = string.Empty;

        public IReadOnlyList<FireMissionRow> Missions => _missions;

        public bool Automatic { get; private set; }

        /// <summary>"PLAN DE FUEGOS AUTOMÁTICO: …" o "PLAN DE FUEGOS A ORDEN DEL MANDO: …".</summary>
        public string PlanText { get; private set; } = string.Empty;

        public IReadOnlyList<FireFrontRow> Front => _front;

        /// <summary>"FRENTE: 1 EMERGENCIA · 2 ELEVADA · 3 NORMAL · 1 PIEZA EN 1 SECCIÓN, 17 GRANADAS".</summary>
        public string FrontText { get; private set; } = string.Empty;

        public IReadOnlyList<string> History => _history;

        /// <summary>"DESDE EL ENLACE: 3 MISIONES (2 DEL PLAN) · 52 GRANADAS · 36 INFECTADOS BATIDOS · 1.4 CONTACTOS EVITADOS".</summary>
        public string TotalsText { get; private set; } = string.Empty;

        /// <summary>Sector seleccionado en emergencia.</summary>
        public bool Alert { get; private set; }

        internal string Shape() => Visible ? "F" + _sources.Count + "." + _choices.Count + "." + _missions.Count + "." + _front.Count + "." + _history.Count : "-";

        /// <summary>Elige la misión (solo presentación).</summary>
        public void SelectMission(string missionId)
        {
            if (string.IsNullOrEmpty(missionId)) return;
            _pickedMission = missionId;
            LocalRevision++;
        }

        /// <summary>Elige la sección que tira (solo presentación).</summary>
        public void SelectSource(string sectorId)
        {
            if (string.IsNullOrEmpty(sectorId)) return;
            _pickedSource = sectorId;
            LocalRevision++;
        }

        /// <summary>Cuenta las elecciones del jugador (misión, sección): entra en la firma de refresco del frente.</summary>
        internal int LocalRevision { get; private set; }

        internal void Refresh(GameManager game, FrontSector front)
        {
            FireSupportState state;
            SectorFires f;
            if (game == null || front == null || !game.Context.Services.TryGet(out state) || !state.Active || (f = state.Of(front)) == null)
            {
                Visible = false;
                _sources.Clear();
                _choices.Clear();
                _missions.Clear();
                _front.Clear();
                _history.Clear();
                return;
            }

            Visible = true;
            if (front.Sector.Id != _sectorId)
            {
                _sectorId = front.Sector.Id;
                _pickedSource = string.Empty;
                _pickedMission = string.Empty;
            }

            BindPressure(state, f);
            BindSources(state, front);
            BindChoices(state, front);
            BindPreview(state, front);
            BindMissions(state, front);
            Automatic = state.Automatic;
            PlanText = state.Automatic
                ? "PLAN DE FUEGOS AUTOMÁTICO: BARRERA ANTE CADA HORDA ANUNCIADA, HOSTIGAMIENTO EN CADA PICO EN CURSO Y PROTECCIÓN FINAL AL PRIMER CONTACTO A CORTA DISTANCIA DE UNA EMERGENCIA, SIN GASTAR LA RESERVA DE LAS PIEZAS"
                : "PLAN DE FUEGOS A ORDEN DEL MANDO: NINGUNA MISIÓN SALE SIN ORDEN";
            BindFront(state, front);
            BindHistory(state);
            TotalsText = "DESDE EL ENLACE: " + state.TotalMissions + (state.TotalMissions == 1 ? " MISIÓN" : " MISIONES") + " (" + state.TotalAuto + " DEL PLAN) · "
                + state.TotalRounds + (state.TotalRounds == 1 ? " GRANADA" : " GRANADAS") + " · " + state.TotalShelled + " INFECTADOS BATIDOS · "
                + Num1(TotalAvoided(state)) + " CONTACTOS EVITADOS (ESTIMACIÓN)";
        }

        private static double TotalAvoided(FireSupportState state)
        {
            double total = state.TotalAvoided;
            for (int i = 0; i < state.Missions.Count; i++) total += state.Missions[i].Avoided;
            return total;
        }

        private void BindPressure(FireSupportState state, SectorFires f)
        {
            Level = f.Level;
            LevelText = "PRESIÓN " + FireSupportState.Label(f.Level);
            Alert = f.Level == PressureLevel.Emergency;
            ReasonText = f.Front.Fallen ? "SECTOR CAÍDO: SIN APOYO DE FUEGOS HASTA SU RECAPTURA" : f.Reason.Length > 0 ? f.Reason : "SIN AMENAZA PARTICULAR SOBRE EL SECTOR";
            var sb = new StringBuilder(120);
            sb.Append("PREVISTOS ").Append(Num0(f.Pressure)).Append(" INFECTADOS/H");
            if (f.Horde > 0) sb.Append(" (").Append(Num0(f.Horde)).Append(" DE LA HORDA)");
            if (f.Pressure - f.Mitigated > 0.05) sb.Append(" · CON EL FUEGO EN CURSO ").Append(Num0(f.Mitigated)).Append("/H");
            PressureText = sb.ToString();
            Fill = Bar(f.Pressure);
            MitigatedFill = Bar(f.Mitigated);

            var effect = new StringBuilder(160);
            if (f.Suppression > 1e-6 || f.Attrition > 1e-6)
                effect.Append("HOSTIGAMIENTO EN CURSO: CONTACTOS −").Append(Pct(f.Suppression)).Append(", GRUPOS −").Append(Pct(f.Attrition));
            FireMission barrage = state.MissionOn(f.Front, FireMissionKind.Barrage), fpf = state.MissionOn(f.Front, FireMissionKind.FinalProtective);
            if (barrage != null) effect.Append(effect.Length > 0 ? " · " : string.Empty).Append("BARRERA PREPARADA SOBRE LA APROXIMACIÓN DE LA HORDA");
            if (fpf != null) effect.Append(effect.Length > 0 ? " · " : string.Empty).Append("PROTECCIÓN FINAL HASTA LAS ").Append(ThreatState.Clock(fpf.EndAt));
            if (effect.Length == 0) effect.Append("SIN FUEGO SOBRE EL SECTOR");
            effect.Append(" · ").Append(f.Shelled).Append(" INFECTADOS BATIDOS Y ").Append(f.Rounds).Append(f.Rounds == 1 ? " GRANADA" : " GRANADAS").Append(" SOBRE EL SECTOR DESDE EL ENLACE");
            EffectText = effect.ToString();
        }

        private void BindSources(FireSupportState state, FrontSector front)
        {
            _sources.Clear();
            Add(state, front, front);
            Add(state, front.Left, front);
            Add(state, front.Right, front);
            bool valid = false;
            for (int i = 0; i < _sources.Count; i++) valid |= _sources[i].Id == _pickedSource;
            SourceId = valid ? _pickedSource : Suggested();
            for (int i = 0; i < _sources.Count; i++) _sources[i].Selected = _sources[i].Id == SourceId;
        }

        private void Add(FireSupportState state, FrontSector source, FrontSector target)
        {
            if (source == null || !FireSupportState.InRange(source, target)) return;
            FireUnit u = state.Of(source).Unit;
            if (u.Tubes == 0 && source != target) return;
            var row = new FireSourceRow { Id = source.Sector.Id, Callsign = source.Callsign, Own = source == target, Free = u.Free && u.Tubes > 0, Tubes = u.Tubes };
            double depot = state.DepotOf(source);
            row.Title = source.Callsign + " · " + u.Tubes + (u.Tubes == 1 ? " PIEZA · " : " PIEZAS · ") + u.Rounds + " GRANADAS (DOTACIÓN " + u.Load + ")"
                + " · DEPÓSITO " + (double.IsNaN(depot) ? "SIN DATO" : double.IsPositiveInfinity(depot) ? "ALTO MANDO" : Num0(depot))
                + " · EFICACIA " + Pct(FireSupportState.Efficiency(source, target));
            row.Fill = u.Load > 0 ? Math.Max(0, Math.Min(1, u.Rounds / (double)u.Load)) : 0;
            row.Status = u.Tubes == 0 ? "SIN PIEZAS EN POSICIÓN" : u.Free ? "LIBRE" : "MISIÓN " + u.Mission.Number + ": " + u.Mission.Definition.Short + " SOBRE " + u.Mission.Target.Callsign;
            _sources.Add(row);
        }

        private string Suggested()
        {
            FireSourceRow best = null;
            for (int i = 0; i < _sources.Count; i++)
            {
                FireSourceRow r = _sources[i];
                if (!r.Free) continue;
                if (best == null || (r.Own && !best.Own) || (r.Own == best.Own && r.Fill > best.Fill)) best = r;
            }

            // Sin sección libre se queda la que tiene piezas (para mostrar por qué no puede tirar).
            for (int i = 0; i < _sources.Count && best == null; i++) if (_sources[i].Tubes > 0) best = _sources[i];
            if (best == null && _sources.Count > 0) best = _sources[0];
            return best != null ? best.Id : string.Empty;
        }

        private void BindChoices(FireSupportState state, FrontSector front)
        {
            var missions = state.Catalog.FireMissions;
            while (_choices.Count < missions.Count) _choices.Add(new FireChoiceRow());
            while (_choices.Count > missions.Count) _choices.RemoveAt(_choices.Count - 1);
            Horde h = state.Threat != null ? state.Threat.Horde : null;
            bool horde = h != null && h.Warned && h.Sector == front;
            string pick = _pickedMission;
            bool valid = false;
            for (int i = 0; i < missions.Count; i++) valid |= missions[i].Id == pick;
            if (!valid)
            {
                FireMissionDefinition d = state.Catalog.MissionOf(horde ? FireMissionKind.Barrage : FireMissionKind.Harass);
                pick = d != null ? d.Id : missions.Count > 0 ? missions[0].Id : string.Empty;
            }

            MissionId = pick;
            for (int i = 0; i < missions.Count; i++)
            {
                FireMissionDefinition d = missions[i];
                FireChoiceRow row = _choices[i];
                row.Id = d.Id;
                row.Name = d.Short;
                row.Description = d.Description;
                row.Selected = d.Id == pick;
                row.Locked = d.Kind == FireMissionKind.Barrage && !horde;
                row.Text = ChoiceText(d);
            }
        }

        private static string ChoiceText(FireMissionDefinition d)
        {
            switch (d.Kind)
            {
                case FireMissionKind.Harass:
                    return FireSupportStateText.Hours(d.Minutes) + " · " + Num1(d.Rate) + " GRANADAS POR PIEZA Y HORA · CONTACTOS −" + Pct(d.Suppression) + " · GRUPOS −" + Pct(d.Attrition)
                           + " · HASTA " + d.Tubes + (d.Tubes == 1 ? " PIEZA" : " PIEZAS");
                case FireMissionKind.Barrage:
                    return "HASTA EL FIN DE LA HORDA (" + FireSupportStateText.Hours(d.Minutes) + " COMO MÁXIMO) · " + d.Salvo + " GRANADAS POR PIEZA SOBRE CADA GRUPO · HASTA " + d.Tubes
                           + (d.Tubes == 1 ? " PIEZA" : " PIEZAS");
                default:
                    return FireSupportStateText.Hours(d.Minutes) + " · " + d.Salvo + " GRANADAS POR PIEZA SOBRE CADA GRUPO A CORTA DISTANCIA · DESGASTE −" + Pct(d.WearCut) + " · HASTA "
                           + d.Tubes + (d.Tubes == 1 ? " PIEZA" : " PIEZAS");
            }
        }

        private void BindPreview(FireSupportState state, FrontSector front)
        {
            FireMissionDefinition def;
            FrontSector source = state.Perimeter.Find(SourceId);
            if (!state.Catalog.FireMissions.TryGet(MissionId, out def) || source == null)
            {
                PreviewText = string.Empty;
                CanOrder = false;
                OrderBlock = front.Fallen ? FireSupportCommands.Label(FireResult.Fallen) : FireSupportCommands.Label(FireResult.NoTubes);
                return;
            }

            FireResult check = FireSupportCommands.Check(state, def, front, source);
            CanOrder = check == FireResult.Done;
            OrderBlock = CanOrder ? string.Empty : FireSupportCommands.Label(check);
            FireUnit u = state.Of(source).Unit;
            int used = Math.Min(u.Tubes, def.Tubes);
            if (used == 0)
            {
                PreviewText = "SIN PIEZAS EN POSICIÓN EN " + source.Callsign;
                return;
            }

            double eff = FireSupportState.Efficiency(source, front);
            double cover = Math.Min(1, u.Crew * used / u.Tubes / def.Tubes) * eff;
            double shell = MeanShell(state);
            var sb = new StringBuilder(200);
            switch (def.Kind)
            {
                case FireMissionKind.Harass:
                {
                    double perHour = def.Rate * used;
                    double want = perHour * def.Minutes / 60.0;
                    double hours = perHour > 0 ? u.Rounds / perHour : 0;
                    sb.Append("CONSUMO ").Append(Num0(Math.Min(want, u.Rounds))).Append(" GRANADAS (").Append(Num1(perHour)).Append("/H)");
                    sb.Append(hours * 60 + 1e-9 >= def.Minutes ? " · LAS GRANADAS ALCANZAN PARA TODA LA MISIÓN" : " · LAS GRANADAS ALCANZAN PARA " + FireSupportStateText.Hours(hours * 60));
                    sb.Append(" · CONTACTOS −").Append(Pct(def.Suppression * cover)).Append(" · GRUPOS −").Append(Pct(def.Attrition * cover));
                    SectorFires f = state.Of(front);
                    double baseline = f.Pressure - f.Horde;
                    double after = baseline * (1 - def.Suppression * cover) * (1 - def.Attrition * cover) + f.Horde;
                    sb.Append(" · PRESIÓN ").Append(Num0(f.Pressure)).Append(" → ").Append(Num0(after)).Append(" INF/H");
                    break;
                }

                default:
                {
                    int salvo = def.Salvo * used;
                    double kills = salvo * def.Kill * shell * eff * u.Skill;
                    int groups = salvo > 0 ? u.Rounds / salvo : 0;
                    sb.Append(salvo).Append(" GRANADAS POR GRUPO · UNOS ").Append(Num1(kills)).Append(" INFECTADOS BATIDOS POR GRUPO · LAS GRANADAS ALCANZAN PARA ").Append(groups)
                        .Append(groups == 1 ? " GRUPO" : " GRUPOS");
                    if (def.Kind == FireMissionKind.Barrage)
                    {
                        Horde h = state.Threat != null ? state.Threat.Horde : null;
                        if (h != null && h.Warned && h.Sector == front) sb.Append(" · HORDA DE UNOS ").Append(h.Remaining).Append(" INFECTADOS EN ").Append(h.Waves).Append(" OLEADAS");
                    }
                    else
                    {
                        sb.Append(" · DESGASTE DE LAS POSICIONES −").Append(Pct(def.WearCut * cover)).Append(" EN CADA CONTACTO CERCANO");
                    }

                    break;
                }
            }

            if (source != front) sb.Append(" · DESDE EL VECINO ").Append(source.Callsign).Append(": EFICACIA ").Append(Pct(eff));
            PreviewText = sb.ToString();
        }

        /// <summary>Rendimiento medio de una granada con la composición de la fase.</summary>
        private static double MeanShell(FireSupportState state)
        {
            ThreatStageDefinition stage = state.Threat != null ? state.Threat.Stage : null;
            if (stage == null || stage.Mix.Count == 0) return 1;
            double total = 0, shell = 0;
            for (int i = 0; i < stage.Mix.Count; i++)
            {
                total += stage.Mix[i].Weight;
                shell += stage.Mix[i].Weight * FireSupportState.KindFactor(stage.Mix[i].Infected);
            }

            return total > 0 ? shell / total : 1;
        }

        private void BindMissions(FireSupportState state, FrontSector front)
        {
            int n = state.Missions.Count;
            while (_missions.Count < n) _missions.Add(new FireMissionRow());
            while (_missions.Count > n) _missions.RemoveAt(_missions.Count - 1);
            for (int i = 0; i < n; i++)
            {
                FireMission m = state.Missions[i];
                FireMissionRow row = _missions[i];
                row.Number = m.Number;
                row.Auto = m.Auto;
                row.Short = m.Short;
                row.OnSelected = m.Target == front;
                row.Title = "MISIÓN " + m.Number + " · " + m.Definition.Short + " SOBRE " + m.Target.Callsign + " DESDE " + m.Source.Callsign + (m.Auto ? " · PLAN" : " · MANDO");
                var sb = new StringBuilder(120);
                sb.Append(m.Fired).Append(m.Fired == 1 ? " GRANADA · " : " GRANADAS · ").Append(m.Killed).Append(" BATIDOS");
                if (m.Kind == FireMissionKind.Harass) sb.Append(" · ").Append(Num1(m.Avoided)).Append(" CONTACTOS EVITADOS");
                sb.Append(" · ").Append(m.Kind == FireMissionKind.Barrage ? "HASTA EL FIN DE LA HORDA" : "HASTA LAS " + ThreatState.Clock(m.EndAt));
                if (m.Short) sb.Append(" · FUEGO INTERRUMPIDO: A LA ESPERA DE GRANADAS");
                row.Text = sb.ToString();
                long span = Math.Max(1, m.EndAt - m.StartAt);
                row.Progress = Math.Max(0, Math.Min(1, (state.Now - m.StartAt) / (double)span));
            }
        }

        private void BindFront(FireSupportState state, FrontSector selected)
        {
            int count = state.Sectors.Count;
            while (_front.Count < count) _front.Add(new FireFrontRow());
            while (_front.Count > count) _front.RemoveAt(_front.Count - 1);
            var levels = new int[3];
            int tubes = 0, units = 0, rounds = 0;
            for (int i = 0; i < count; i++)
            {
                SectorFires f = state.Sectors[i];
                FireFrontRow row = _front[i];
                row.Callsign = f.Front.Callsign;
                row.Selected = f.Front == selected;
                row.Level = f.Level;
                row.Fallen = f.Front.Fallen;
                if (f.Unit.Tubes > 0)
                {
                    units++;
                    tubes += f.Unit.Tubes;
                    rounds += f.Unit.Rounds;
                }

                if (f.Front.Fallen)
                {
                    row.Text = "CAÍDO";
                    continue;
                }

                levels[(int)f.Level]++;
                var sb = new StringBuilder(FireSupportState.Label(f.Level));
                sb.Append(" · ").Append(Num0(f.Pressure)).Append(" INF/H");
                FireMission on = null;
                for (int k = 0; k < state.Missions.Count && on == null; k++) if (state.Missions[k].Target == f.Front) on = state.Missions[k];
                if (on != null) sb.Append(" · ").Append(on.Definition.Short);
                if (f.Unit.Tubes > 0) sb.Append(" · ").Append(f.Unit.Tubes).Append(f.Unit.Tubes == 1 ? " PIEZA" : " PIEZAS");
                row.Text = sb.ToString();
            }

            var text = new StringBuilder("FRENTE:");
            int parts = 0;
            for (int l = levels.Length - 1; l >= 0; l--)
            {
                if (levels[l] == 0) continue;
                text.Append(parts++ == 0 ? " " : " · ").Append(levels[l]).Append(' ').Append(FireSupportState.Label((PressureLevel)l));
            }

            text.Append(" · ").Append(tubes).Append(tubes == 1 ? " PIEZA EN " : " PIEZAS EN ").Append(units).Append(units == 1 ? " SECCIÓN, " : " SECCIONES, ").Append(rounds).Append(" GRANADAS A MANO");
            FrontText = text.ToString();
        }

        private void BindHistory(FireSupportState state)
        {
            _history.Clear();
            for (int i = 0; i < state.History.Count; i++)
            {
                FireMissionRecord r = state.History[i];
                _history.Add(r.When + " · MISIÓN " + r.Number + " · " + r.Name + " SOBRE " + r.Target + " DESDE " + r.Source + (r.Auto ? " (PLAN)" : " (MANDO)") + " · " + r.Fired
                             + " GRANADAS, " + r.Killed + " BATIDOS" + (r.Avoided > 0.05 ? ", " + Num1(r.Avoided) + " CONTACTOS EVITADOS" : string.Empty) + " · " + r.Reason);
            }
        }

        private static double Bar(double pressure) => Math.Max(0, Math.Min(1, pressure / PressureCap));

        private static string Num0(double v) => Math.Round(v).ToString("0", CultureInfo.InvariantCulture);

        private static string Num1(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

        private static string Pct(double v) => Math.Round(v * 100).ToString("0", CultureInfo.InvariantCulture) + " %";

        // ---------------------------------------------------------------- Órdenes

        public static OrderFireMissionCommand Order(GameManager game, FireSupportPanel panel)
        {
            if (game == null || panel == null || !panel.Visible || !panel.CanOrder || game.State != GameState.Running) return null;
            var cmd = new OrderFireMissionCommand(panel.MissionId, panel.SectorId, panel.SourceId);
            game.Enqueue(cmd);
            return cmd;
        }

        public static CancelFireMissionCommand Cancel(GameManager game, FireMissionRow row)
        {
            if (game == null || row == null || game.State != GameState.Running) return null;
            var cmd = new CancelFireMissionCommand(row.Number);
            game.Enqueue(cmd);
            return cmd;
        }

        public static SetFirePlanCommand TogglePlan(GameManager game, FireSupportPanel panel)
        {
            if (game == null || panel == null || !panel.Visible || game.State != GameState.Running) return null;
            var cmd = new SetFirePlanCommand(!panel.Automatic);
            game.Enqueue(cmd);
            return cmd;
        }
    }

    internal static class FireSupportStateText
    {
        /// <summary>"2 H", "1 H 30 MIN" o "45 MIN".</summary>
        public static string Hours(double minutes)
        {
            long m = (long)Math.Floor(Math.Max(0, minutes) + 1e-9);
            long h = m / 60, r = m % 60;
            if (h == 0) return r + " MIN";
            return r == 0 ? h + " H" : h + " H " + r + " MIN";
        }
    }
}
