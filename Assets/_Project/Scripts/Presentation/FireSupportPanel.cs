using System;
using System.Collections.Generic;
using Retaguardia.Combat.FireSupport;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core;
using Retaguardia.Core.Text;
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
        private readonly int[] _levels = new int[3];
        private readonly TextComposer _text = new TextComposer(256);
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

        /// <summary>El mismo texto que <see cref="Shape"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        internal TextComposer AddShape(TextComposer into)
            => Visible ? into.Add('F').Add(_sources.Count).Add('.').Add(_choices.Count).Add('.').Add(_missions.Count).Add('.').Add(_front.Count).Add('.').Add(_history.Count) : into.Add('-');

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

            // 0.0.96: los textos se componen en un búfer y conservan su cadena mientras dicen lo mismo.
            TextComposer t = _text;
            BindPressure(t, state, f);
            BindSources(t, state, front);
            BindChoices(t, state, front);
            BindPreview(t, state, front);
            BindMissions(t, state, front);
            Automatic = state.Automatic;
            PlanText = state.Automatic
                ? "PLAN DE FUEGOS AUTOMÁTICO: BARRERA ANTE CADA HORDA ANUNCIADA, HOSTIGAMIENTO EN CADA PICO EN CURSO Y PROTECCIÓN FINAL AL PRIMER CONTACTO A CORTA DISTANCIA DE UNA EMERGENCIA, SIN GASTAR LA RESERVA DE LAS PIEZAS"
                : "PLAN DE FUEGOS A ORDEN DEL MANDO: NINGUNA MISIÓN SALE SIN ORDEN";
            BindFront(t, state, front);
            BindHistory(t, state);
            t.Begin().Add("DESDE EL ENLACE: ").Add(state.TotalMissions).Add(state.TotalMissions == 1 ? " MISIÓN" : " MISIONES").Add(" (").Add(state.TotalAuto).Add(" DEL PLAN) · ")
                .Add(state.TotalRounds).Add(state.TotalRounds == 1 ? " GRANADA" : " GRANADAS").Add(" · ").Add(state.TotalShelled).Add(" INFECTADOS BATIDOS · ")
                .Add(TotalAvoided(state), "0.#").Add(" CONTACTOS EVITADOS (ESTIMACIÓN)");
            TotalsText = t.Text(TotalsText);
        }

        private static double TotalAvoided(FireSupportState state)
        {
            double total = state.TotalAvoided;
            for (int i = 0; i < state.Missions.Count; i++) total += state.Missions[i].Avoided;
            return total;
        }

        private void BindPressure(TextComposer t, FireSupportState state, SectorFires f)
        {
            Level = f.Level;
            LevelText = t.Begin().Add("PRESIÓN ").Add(FireSupportState.Label(f.Level)).Text(LevelText);
            Alert = f.Level == PressureLevel.Emergency;
            ReasonText = f.Front.Fallen ? "SECTOR CAÍDO: SIN APOYO DE FUEGOS HASTA SU RECAPTURA" : f.Reason.Length > 0 ? f.Reason : "SIN AMENAZA PARTICULAR SOBRE EL SECTOR";
            AddNum0(t.Begin().Add("PREVISTOS "), f.Pressure).Add(" INFECTADOS/H");
            if (f.Horde > 0) AddNum0(t.Add(" ("), f.Horde).Add(" DE LA HORDA)");
            if (f.Pressure - f.Mitigated > 0.05) AddNum0(t.Add(" · CON EL FUEGO EN CURSO "), f.Mitigated).Add("/H");
            PressureText = t.Text(PressureText);
            Fill = Bar(f.Pressure);
            MitigatedFill = Bar(f.Mitigated);

            t.Begin();
            if (f.Suppression > 1e-6 || f.Attrition > 1e-6) AddPct(AddPct(t.Add("HOSTIGAMIENTO EN CURSO: CONTACTOS −"), f.Suppression).Add(", GRUPOS −"), f.Attrition);
            FireMission barrage = state.MissionOn(f.Front, FireMissionKind.Barrage), fpf = state.MissionOn(f.Front, FireMissionKind.FinalProtective);
            if (barrage != null) t.Add(t.Length > 0 ? " · " : string.Empty).Add("BARRERA PREPARADA SOBRE LA APROXIMACIÓN DE LA HORDA");
            if (fpf != null) ThreatState.AddClock(t.Add(t.Length > 0 ? " · " : string.Empty).Add("PROTECCIÓN FINAL HASTA LAS "), fpf.EndAt);
            if (t.Length == 0) t.Add("SIN FUEGO SOBRE EL SECTOR");
            t.Add(" · ").Add(f.Shelled).Add(" INFECTADOS BATIDOS Y ").Add(f.Rounds).Add(f.Rounds == 1 ? " GRANADA" : " GRANADAS").Add(" SOBRE EL SECTOR DESDE EL ENLACE");
            EffectText = t.Text(EffectText);
        }

        private void BindSources(TextComposer t, FireSupportState state, FrontSector front)
        {
            // 0.0.96: las filas se reutilizan, para que sus textos conserven la cadena mientras dicen lo mismo.
            int k = AddSource(t, state, front, front, 0);
            k = AddSource(t, state, front.Left, front, k);
            k = AddSource(t, state, front.Right, front, k);
            if (_sources.Count > k) _sources.RemoveRange(k, _sources.Count - k);
            bool valid = false;
            for (int i = 0; i < _sources.Count; i++) valid |= _sources[i].Id == _pickedSource;
            SourceId = valid ? _pickedSource : Suggested();
            for (int i = 0; i < _sources.Count; i++) _sources[i].Selected = _sources[i].Id == SourceId;
        }

        private int AddSource(TextComposer t, FireSupportState state, FrontSector source, FrontSector target, int k)
        {
            if (source == null || !FireSupportState.InRange(source, target)) return k;
            FireUnit u = state.Of(source).Unit;
            if (u.Tubes == 0 && source != target) return k;
            FireSourceRow row;
            if (k < _sources.Count) row = _sources[k];
            else
            {
                row = new FireSourceRow();
                _sources.Add(row);
            }

            row.Id = source.Sector.Id;
            row.Callsign = source.Callsign;
            row.Own = source == target;
            row.Free = u.Free && u.Tubes > 0;
            row.Tubes = u.Tubes;
            row.Selected = false;
            double depot = state.DepotOf(source);
            t.Begin().Add(source.Callsign).Add(" · ").Add(u.Tubes).Add(u.Tubes == 1 ? " PIEZA · " : " PIEZAS · ").Add(u.Rounds).Add(" GRANADAS (DOTACIÓN ").Add(u.Load).Add(')')
                .Add(" · DEPÓSITO ");
            if (double.IsNaN(depot)) t.Add("SIN DATO");
            else if (double.IsPositiveInfinity(depot)) t.Add("ALTO MANDO");
            else AddNum0(t, depot);
            row.Title = AddPct(t.Add(" · EFICACIA "), FireSupportState.Efficiency(source, target)).Text(row.Title);
            row.Fill = u.Load > 0 ? Math.Max(0, Math.Min(1, u.Rounds / (double)u.Load)) : 0;
            if (u.Tubes == 0) row.Status = "SIN PIEZAS EN POSICIÓN";
            else if (u.Free) row.Status = "LIBRE";
            else row.Status = t.Begin().Add("MISIÓN ").Add(u.Mission.Number).Add(": ").Add(u.Mission.Definition.Short).Add(" SOBRE ").Add(u.Mission.Target.Callsign).Text(row.Status);
            return k + 1;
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

        private void BindChoices(TextComposer t, FireSupportState state, FrontSector front)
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
                row.Text = AddChoiceText(t.Begin(), d).Text(row.Text);
            }
        }

        private static TextComposer AddChoiceText(TextComposer into, FireMissionDefinition d)
        {
            switch (d.Kind)
            {
                case FireMissionKind.Harass:
                    FireSupportStateText.AddHours(into, d.Minutes).Add(" · ").Add(d.Rate, "0.#").Add(" GRANADAS POR PIEZA Y HORA · CONTACTOS −");
                    AddPct(AddPct(into, d.Suppression).Add(" · GRUPOS −"), d.Attrition);
                    return into.Add(" · HASTA ").Add(d.Tubes).Add(d.Tubes == 1 ? " PIEZA" : " PIEZAS");
                case FireMissionKind.Barrage:
                    FireSupportStateText.AddHours(into.Add("HASTA EL FIN DE LA HORDA ("), d.Minutes).Add(" COMO MÁXIMO) · ").Add(d.Salvo).Add(" GRANADAS POR PIEZA SOBRE CADA GRUPO · HASTA ")
                        .Add(d.Tubes);
                    return into.Add(d.Tubes == 1 ? " PIEZA" : " PIEZAS");
                default:
                    FireSupportStateText.AddHours(into, d.Minutes).Add(" · ").Add(d.Salvo).Add(" GRANADAS POR PIEZA SOBRE CADA GRUPO A CORTA DISTANCIA · DESGASTE −");
                    return AddPct(into, d.WearCut).Add(" · HASTA ").Add(d.Tubes).Add(d.Tubes == 1 ? " PIEZA" : " PIEZAS");
            }
        }

        private void BindPreview(TextComposer t, FireSupportState state, FrontSector front)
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
                PreviewText = t.Begin().Add("SIN PIEZAS EN POSICIÓN EN ").Add(source.Callsign).Text(PreviewText);
                return;
            }

            double eff = FireSupportState.Efficiency(source, front);
            double cover = Math.Min(1, u.Crew * used / u.Tubes / def.Tubes) * eff;
            double shell = MeanShell(state);
            TextComposer sb = t.Begin();
            switch (def.Kind)
            {
                case FireMissionKind.Harass:
                {
                    double perHour = def.Rate * used;
                    double want = perHour * def.Minutes / 60.0;
                    double hours = perHour > 0 ? u.Rounds / perHour : 0;
                    AddNum0(sb.Add("CONSUMO "), Math.Min(want, u.Rounds)).Add(" GRANADAS (").Add(perHour, "0.#").Add("/H)");
                    if (hours * 60 + 1e-9 >= def.Minutes) sb.Add(" · LAS GRANADAS ALCANZAN PARA TODA LA MISIÓN");
                    else FireSupportStateText.AddHours(sb.Add(" · LAS GRANADAS ALCANZAN PARA "), hours * 60);
                    AddPct(AddPct(sb.Add(" · CONTACTOS −"), def.Suppression * cover).Add(" · GRUPOS −"), def.Attrition * cover);
                    SectorFires f = state.Of(front);
                    double baseline = f.Pressure - f.Horde;
                    double after = baseline * (1 - def.Suppression * cover) * (1 - def.Attrition * cover) + f.Horde;
                    AddNum0(AddNum0(sb.Add(" · PRESIÓN "), f.Pressure).Add(" → "), after).Add(" INF/H");
                    break;
                }

                default:
                {
                    int salvo = def.Salvo * used;
                    double kills = salvo * def.Kill * shell * eff * u.Skill;
                    int groups = salvo > 0 ? u.Rounds / salvo : 0;
                    sb.Add(salvo).Add(" GRANADAS POR GRUPO · UNOS ").Add(kills, "0.#").Add(" INFECTADOS BATIDOS POR GRUPO · LAS GRANADAS ALCANZAN PARA ").Add(groups)
                        .Add(groups == 1 ? " GRUPO" : " GRUPOS");
                    if (def.Kind == FireMissionKind.Barrage)
                    {
                        Horde h = state.Threat != null ? state.Threat.Horde : null;
                        if (h != null && h.Warned && h.Sector == front) sb.Add(" · HORDA DE UNOS ").Add(h.Remaining).Add(" INFECTADOS EN ").Add(h.Waves).Add(" OLEADAS");
                    }
                    else
                    {
                        AddPct(sb.Add(" · DESGASTE DE LAS POSICIONES −"), def.WearCut * cover).Add(" EN CADA CONTACTO CERCANO");
                    }

                    break;
                }
            }

            if (source != front) AddPct(sb.Add(" · DESDE EL VECINO ").Add(source.Callsign).Add(": EFICACIA "), eff);
            PreviewText = sb.Text(PreviewText);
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

        private void BindMissions(TextComposer t, FireSupportState state, FrontSector front)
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
                t.Begin().Add("MISIÓN ").Add(m.Number).Add(" · ").Add(m.Definition.Short).Add(" SOBRE ").Add(m.Target.Callsign).Add(" DESDE ").Add(m.Source.Callsign).Add(m.Auto ? " · PLAN" : " · MANDO");
                row.Title = t.Text(row.Title);
                t.Begin().Add(m.Fired).Add(m.Fired == 1 ? " GRANADA · " : " GRANADAS · ").Add(m.Killed).Add(" BATIDOS");
                if (m.Kind == FireMissionKind.Harass) t.Add(" · ").Add(m.Avoided, "0.#").Add(" CONTACTOS EVITADOS");
                t.Add(" · ");
                if (m.Kind == FireMissionKind.Barrage) t.Add("HASTA EL FIN DE LA HORDA");
                else ThreatState.AddClock(t.Add("HASTA LAS "), m.EndAt);
                if (m.Short) t.Add(" · FUEGO INTERRUMPIDO: A LA ESPERA DE GRANADAS");
                row.Text = t.Text(row.Text);
                long span = Math.Max(1, m.EndAt - m.StartAt);
                row.Progress = Math.Max(0, Math.Min(1, (state.Now - m.StartAt) / (double)span));
            }
        }

        private void BindFront(TextComposer t, FireSupportState state, FrontSector selected)
        {
            int count = state.Sectors.Count;
            while (_front.Count < count) _front.Add(new FireFrontRow());
            while (_front.Count > count) _front.RemoveAt(_front.Count - 1);
            int[] levels = _levels;
            Array.Clear(levels, 0, levels.Length);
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
                AddNum0(t.Begin().Add(FireSupportState.Label(f.Level)).Add(" · "), f.Pressure).Add(" INF/H");
                FireMission on = null;
                for (int k = 0; k < state.Missions.Count && on == null; k++) if (state.Missions[k].Target == f.Front) on = state.Missions[k];
                if (on != null) t.Add(" · ").Add(on.Definition.Short);
                if (f.Unit.Tubes > 0) t.Add(" · ").Add(f.Unit.Tubes).Add(f.Unit.Tubes == 1 ? " PIEZA" : " PIEZAS");
                row.Text = t.Text(row.Text);
            }

            t.Begin().Add("FRENTE:");
            int parts = 0;
            for (int l = levels.Length - 1; l >= 0; l--)
            {
                if (levels[l] == 0) continue;
                t.Add(parts++ == 0 ? " " : " · ").Add(levels[l]).Add(' ').Add(FireSupportState.Label((PressureLevel)l));
            }

            t.Add(" · ").Add(tubes).Add(tubes == 1 ? " PIEZA EN " : " PIEZAS EN ").Add(units).Add(units == 1 ? " SECCIÓN, " : " SECCIONES, ").Add(rounds).Add(" GRANADAS A MANO");
            FrontText = t.Text(FrontText);
        }

        private void BindHistory(TextComposer t, FireSupportState state)
        {
            int n = state.History.Count;
            for (int i = 0; i < n; i++)
            {
                FireMissionRecord r = state.History[i];
                t.Begin().Add(r.When).Add(" · MISIÓN ").Add(r.Number).Add(" · ").Add(r.Name).Add(" SOBRE ").Add(r.Target).Add(" DESDE ").Add(r.Source).Add(r.Auto ? " (PLAN)" : " (MANDO)").Add(" · ")
                    .Add(r.Fired).Add(" GRANADAS, ").Add(r.Killed).Add(" BATIDOS");
                if (r.Avoided > 0.05) t.Add(", ").Add(r.Avoided, "0.#").Add(" CONTACTOS EVITADOS");
                t.Add(" · ").Add(r.Reason);
                if (i < _history.Count) _history[i] = t.Text(_history[i]);
                else _history.Add(t.ToString());
            }

            if (_history.Count > n) _history.RemoveRange(n, _history.Count - n);
        }

        private static double Bar(double pressure) => Math.Max(0, Math.Min(1, pressure / PressureCap));

        private static TextComposer AddNum0(TextComposer into, double v) => into.Add(Math.Round(v), "0");

        private static TextComposer AddPct(TextComposer into, double v) => into.Add(Math.Round(v * 100), "0").Add(" %");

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
        /// <summary>"2 H", "1 H 30 MIN" o "45 MIN", compuesto en <paramref name="into"/> sin crear cadenas (0.0.96; antes, <c>Hours</c>).</summary>
        public static TextComposer AddHours(TextComposer into, double minutes)
        {
            long m = (long)Math.Floor(Math.Max(0, minutes) + 1e-9);
            long h = m / 60, r = m % 60;
            if (h == 0) return into.Add(r).Add(" MIN");
            into.Add(h).Add(" H");
            return r == 0 ? into : into.Add(' ').Add(r).Add(" MIN");
        }
    }
}
