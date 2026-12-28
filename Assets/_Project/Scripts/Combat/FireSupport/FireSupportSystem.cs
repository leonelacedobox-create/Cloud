using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Combat.Ammunition;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Combat.FireSupport
{
    /// <summary>
    /// CENTRAL DE FUEGOS (0.0.49, Frontline, orden 8: tras la Sección de Inteligencia y antes del mando del
    /// perímetro), cada minuto con el municionamiento en marcha: recompone las secciones de morteros, mide
    /// la presión de cada sector, cierra las misiones cumplidas, ordena las del plan de fuegos automático,
    /// tira el hostigamiento (cadencia por pieza) y la barrera sobre los grupos de la oleada que llegan este
    /// minuto, antes de que el perímetro los resuelva. La protección final la tira el perímetro en cada
    /// contacto a corta distancia.
    /// </summary>
    public sealed class FireSupportSystem : SimulationSystemBase, IRestoreFinalizer
    {
        public const string SystemId = "cmb.fires";

        private FireSupportState _state;
        private AmmunitionState _ammo;
        private PerimeterState _perimeter;
        private ThreatState _threat;
        private readonly StringBuilder _alerts = new StringBuilder(128);
        private readonly List<FireMission> _scratch = new List<FireMission>();
        private int _lastRounds, _lastShelled, _lastMissions;

        public override string Id => SystemId;

        public override string DisplayName => "CENTRAL DE FUEGOS";

        public override SimulationPhase Phase => SimulationPhase.Frontline;

        public override int Order => 8;

        protected override string Callsign => FireSupportState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<FireSupportState>();
            _ammo = _state.Ammo;
            _perimeter = _state.Perimeter;
            _threat = _state.Threat;
        }

        public void OnRestoreCompleted(RestoreContext context)
        {
            _state.Resume();
            _lastRounds = _state.TotalRounds;
            _lastShelled = _state.TotalShelled;
            _lastMissions = _state.TotalMissions;
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!_state.Configured || !_ammo.Active || !_perimeter.Active) return;
            long now = ThreatState.MinuteOf(tick.CampaignTime);
            double threat = Math.Max(0, Context.Modifiers.Factor(StatKeys.CombatThreat));
            if (!_state.Active) Activate();
            _state.Minute++;
            _state.Now = now;
            _state.Sync();
            _state.Measure(tick.DayPhase, threat);
            _alerts.Length = 0;
            bool changed = false;
            Expire(now);
            Plan(now);
            Harass(ref changed);
            _state.Spread();
            Barrage(ref changed);
            Cover();
            _state.Measure(tick.DayPhase, threat);
            Avoided();
            if (changed) _perimeter.Evaluate();
            if (_alerts.Length > 0) Report(LogChannel.Combat, Precedence.Priority, _alerts.ToString() + ".");
            Count();
            _state.Touch();
        }

        private void Activate()
        {
            _state.Active = true;
            for (int i = 0; i < _state.Sectors.Count; i++) _state.Sectors[i].CloseSeen = _state.Sectors[i].Front.CloseContacts;
            _state.Sync();
            int tubes = 0;
            var sb = new StringBuilder(160);
            for (int i = 0; i < _state.Sectors.Count; i++)
            {
                FireUnit u = _state.Sectors[i].Unit;
                if (u.Tubes == 0) continue;
                sb.Append(tubes == 0 ? string.Empty : ", ").Append(u.Sector.Callsign).Append(' ').Append(u.Tubes).Append(u.Tubes == 1 ? " PIEZA" : " PIEZAS");
                tubes += u.Tubes;
            }

            Report(LogChannel.Combat, Precedence.Routine, "CENTRAL DE FUEGOS EN SERVICIO: " + (tubes == 0 ? "SIN PIEZAS DE MORTERO EN POSICIÓN" : tubes + (tubes == 1 ? " PIEZA DE MORTERO (" : " PIEZAS DE MORTERO (") + sb + ")")
                + ". CADA SECCIÓN BATE SU SECTOR Y LOS VECINOS (" + Percent(FireSupportState.FlankEfficiency) + " DE EFICACIA SOBRE EL VECINO). PLAN DE FUEGOS "
                + (_state.Automatic ? "AUTOMÁTICO" : "A ORDEN DEL MANDO"));
        }

        // ---------------------------------------------------------------- Misiones

        private void Expire(long now)
        {
            Horde h = _threat != null ? _threat.Horde : null;
            ActivityPeak p = _threat != null ? _threat.Peak : null;
            for (int i = _state.Missions.Count - 1; i >= 0; i--)
            {
                FireMission m = _state.Missions[i];
                string reason = null;
                if (m.Target.Fallen) reason = "SECTOR " + m.Target.Callsign + " CAÍDO";
                else if (m.Source.Fallen) reason = "SECCIÓN PERDIDA CON SU SECTOR";
                else if (_state.Of(m.Source).Unit.Tubes == 0) reason = "SIN PIEZAS EN POSICIÓN EN " + m.Source.Callsign;
                else if (m.Kind == FireMissionKind.Barrage && (h == null || !h.Warned || h.Sector != m.Target)) reason = "HORDA RECHAZADA";
                else if (m.Kind == FireMissionKind.Harass && m.Auto && (p == null || !p.Started || p.Sector != m.Target)) reason = "CESA EL PICO DE ACTIVIDAD";
                else if (now >= m.EndAt) reason = "CUMPLIDA";
                if (reason == null) continue;
                Report(LogChannel.Combat, Precedence.Routine, _state.Close(m, reason) + ".");
            }
        }

        /// <summary>Plan de fuegos automático: barrera ante la horda anunciada, hostigamiento en el pico, protección final al primer contacto a corta distancia de una emergencia.</summary>
        private void Plan(long now)
        {
            Horde h = _threat != null ? _threat.Horde : null;
            ActivityPeak p = _threat != null ? _threat.Peak : null;
            for (int i = 0; i < _state.Sectors.Count; i++)
            {
                SectorFires f = _state.Sectors[i];
                FrontSector s = f.Front;
                bool close = s.CloseContacts > f.CloseSeen;
                f.CloseSeen = s.CloseContacts;
                if (!_state.Automatic || s.Fallen || f.Level != PressureLevel.Emergency) continue;
                if (h != null && h.Warned && h.Sector == s && _state.MissionOn(s, FireMissionKind.Barrage) == null)
                {
                    Auto(FireMissionKind.Barrage, s, now, 0);
                }

                if (p != null && p.Started && p.Sector == s && _state.MissionOn(s, FireMissionKind.Harass) == null)
                {
                    Auto(FireMissionKind.Harass, s, now, p.EndAt);
                }

                if (close && _state.MissionOn(s, FireMissionKind.FinalProtective) == null)
                {
                    Auto(FireMissionKind.FinalProtective, s, now, 0);
                }
            }
        }

        private void Auto(FireMissionKind kind, FrontSector target, long now, long until)
        {
            FireMissionDefinition def = _state.Catalog.MissionOf(kind);
            if (def == null || _state.Missions.Count >= FireSupportState.MaxMissions) return;
            FrontSector best = null;
            int bestSpare = 0;
            Consider(def, target, target, ref best, ref bestSpare);
            Consider(def, target.Left, target, ref best, ref bestSpare);
            Consider(def, target.Right, target, ref best, ref bestSpare);
            if (best == null) return;
            long end = until > now ? until : now + def.Minutes;
            FireMission m = _state.Open(def, target, best, now, end, true);
            Report(LogChannel.Combat, Precedence.Routine, "PLAN DE FUEGOS: " + FireSupportCommands.OrderText(_state, m) + ".");
        }

        /// <summary>Sección candidata: libre, en alcance y con granadas por encima de la reserva; gana la propia del sector y luego la que más tiene de sobra.</summary>
        private void Consider(FireMissionDefinition def, FrontSector source, FrontSector target, ref FrontSector best, ref int bestSpare)
        {
            if (source == null || !FireSupportState.InRange(source, target)) return;
            FireUnit u = _state.Of(source).Unit;
            if (!u.Free || u.Tubes == 0) return;
            int spare = u.Rounds - def.Reserve * u.Tubes;
            if (spare < 2) return;
            // El fuego del propio sector rinde más: solo cede ante un vecino con el doble de granadas de sobra.
            int weighted = source == target ? spare * 2 : spare;
            if (best != null && weighted <= bestSpare) return;
            best = source;
            bestSpare = weighted;
        }

        private void Harass(ref bool changed)
        {
            for (int i = 0; i < _state.Missions.Count; i++)
            {
                FireMission m = _state.Missions[i];
                if (m.Kind != FireMissionKind.Harass) continue;
                int tubes = _state.TubesOf(m);
                if (tubes == 0 || _state.Available(m) < 2)
                {
                    m.Cover = 0;
                    m.Debt = 0;
                    Short(m);
                    continue;
                }

                Resume(m);
                m.Cover = _state.CoverOf(m);
                m.Debt += m.Definition.Rate / 60.0 * tubes;
                int salvos = (int)Math.Floor(m.Debt / FireSupportState.HarassSalvo + 1e-9);
                if (salvos <= 0) continue;
                bool ch;
                int want = salvos * FireSupportState.HarassSalvo;
                int fired = _state.Fire(m, want, _alerts, out ch);
                changed |= ch;
                m.Debt = fired < want ? 0 : Math.Max(0, m.Debt - fired);
            }
        }

        /// <summary>Barrera: cada grupo de la oleada que llega este minuto sobre un sector con barrera recibe la salva de cada pieza antes de alcanzar los accesos.</summary>
        private void Barrage(ref bool changed)
        {
            if (_threat == null || _threat.Pending.Count == 0) return;
            bool any = false;
            for (int k = 0; k < _state.Missions.Count; k++) any |= _state.Missions[k].Kind == FireMissionKind.Barrage;
            if (!any) return;
            int wave = 0;
            for (int t = 0; t < _state.Sectors.Count; t++)
            {
                FrontSector s = _state.Sectors[t].Front;
                _scratch.Clear();
                for (int k = 0; k < _state.Missions.Count; k++)
                {
                    FireMission m = _state.Missions[k];
                    if (m.Target == s && m.Kind == FireMissionKind.Barrage) _scratch.Add(m);
                }

                if (_scratch.Count == 0) continue;
                int fired = 0, killed = 0, groups = 0, destroyed = 0;
                for (int i = 0; i < _threat.Pending.Count; i++)
                {
                    Assault a = _threat.Pending[i];
                    if (a.Wave <= 0 || a.Sector != s.Index || s.Fallen) continue;
                    wave = a.Wave;
                    InfectedDefinition kind = _state.Catalog.Infected[a.Infected];
                    groups++;
                    for (int k = 0; k < _scratch.Count && a.Size > 0; k++)
                    {
                        FireMission m = _scratch[k];
                        int tubes = _state.TubesOf(m);
                        if (tubes == 0 || _state.Available(m) < 2)
                        {
                            m.Cover = 0;
                            Short(m);
                            continue;
                        }

                        Resume(m);
                        m.Cover = _state.CoverOf(m);
                        bool ch;
                        int shot = _state.Fire(m, m.Definition.Salvo * tubes, _alerts, out ch);
                        changed |= ch;
                        if (shot <= 0) continue;
                        int k2 = _state.KillsOf(m, shot, kind, a.Size);
                        _state.Credit(m, kind, k2, true);
                        fired += shot;
                        killed += k2;
                        a.Size -= k2;
                    }

                    if (a.Size <= 0)
                    {
                        _threat.RemovePending(i);
                        i--;
                        destroyed++;
                    }
                    else _threat.ReplacePending(i, a);
                }

                if (fired <= 0) continue;
                Report(LogChannel.Combat, Precedence.Routine, s.Callsign + ": BARRERA SOBRE LA OLEADA " + wave + ": " + fired + " GRANADAS SOBRE " + groups + (groups == 1 ? " GRUPO, " : " GRUPOS, ")
                    + killed + (killed == 1 ? " INFECTADO BATIDO" : " INFECTADOS BATIDOS") + " EN LA APROXIMACIÓN"
                    + (destroyed > 0 ? ", " + destroyed + (destroyed == 1 ? " GRUPO DESHECHO" : " GRUPOS DESHECHOS") + " ANTES DE LLEGAR" : string.Empty) + ".");
            }
        }

        /// <summary>Cobertura de las misiones de barrera y protección final según las granadas que pueden gastar.</summary>
        private void Cover()
        {
            for (int i = 0; i < _state.Missions.Count; i++)
            {
                FireMission m = _state.Missions[i];
                if (m.Kind == FireMissionKind.Harass) continue;
                bool can = _state.TubesOf(m) > 0 && _state.Available(m) >= 2;
                m.Cover = can ? _state.CoverOf(m) : 0;
                if (can) Resume(m);
                else Short(m);
            }
        }

        private void Avoided()
        {
            for (int i = 0; i < _state.Missions.Count; i++)
            {
                FireMission m = _state.Missions[i];
                if (m.Kind != FireMissionKind.Harass || m.Cover <= 0) continue;
                SectorFires t = _state.Of(m.Target);
                double avoided = t.Chance * m.Definition.Suppression * m.Cover;
                m.Avoided += avoided;
                t.Avoided += avoided;
            }
        }

        private void Short(FireMission m)
        {
            if (m.Short) return;
            m.Short = true;
            Report(LogChannel.Combat, Precedence.Priority, "MISIÓN DE FUEGO " + m.Number + " (" + m.Definition.Short + " SOBRE " + m.Target.Callsign + "): LA SECCIÓN DE " + m.Source.Callsign
                + (m.Auto ? " LLEGA A SU RESERVA DE " + m.Definition.Reserve + " GRANADAS POR PIEZA" : _state.Of(m.Source).Unit.Tubes == 0 ? " SIN PIEZAS EN POSICIÓN" : " SE QUEDA SIN GRANADAS")
                + ". FUEGO INTERRUMPIDO A LA ESPERA DE LA REPOSICIÓN DEL DEPÓSITO DEL PUESTO.");
        }

        private void Resume(FireMission m)
        {
            if (!m.Short) return;
            m.Short = false;
            Report(LogChannel.Combat, Precedence.Routine, "MISIÓN DE FUEGO " + m.Number + ": LA SECCIÓN DE " + m.Source.Callsign + " REANUDA EL FUEGO CON " + _state.Of(m.Source).Unit.Rounds + " GRANADAS.");
        }

        private void Count()
        {
            if (_state.TotalRounds > _lastRounds) Context.Counters.Add(CombatCounters.FireRounds, _state.TotalRounds - _lastRounds);
            if (_state.TotalShelled > _lastShelled) Context.Counters.Add(CombatCounters.FireShelled, _state.TotalShelled - _lastShelled);
            if (_state.TotalMissions > _lastMissions) Context.Counters.Add(CombatCounters.FireMissions, _state.TotalMissions - _lastMissions);
            _lastRounds = _state.TotalRounds;
            _lastShelled = _state.TotalShelled;
            _lastMissions = _state.TotalMissions;
        }

        private static string Percent(double v) => Math.Round(v * 100).ToString(System.Globalization.CultureInfo.InvariantCulture) + " %";
    }
}
