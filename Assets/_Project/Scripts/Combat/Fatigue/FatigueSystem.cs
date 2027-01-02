using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Combat.Fatigue
{
    /// <summary>
    /// ROTACIÓN Y FATIGA DE LA GUARNICIÓN (0.0.50, Frontline, orden 22: tras la jefatura de personal, que
    /// ya ha movido las escuadras del minuto, y antes de la integridad de los sectores), cada minuto con el
    /// enlace: avanza la fatiga de cada escuadra (equilibrio de su postura en el puesto, descanso, marcha,
    /// asalto), revisa su nivel con su parte y sus efectos, tira las caídas por agotamiento de las escuadras
    /// extenuadas, completa o anula los relevos en curso y, cada 10 min, aplica la rotación automática de
    /// los sectores que la tienen: relevos, descansos sin relevo (de las cansadas con el puesto guarnecido
    /// por otra escuadra y sin contacto reciente; de las agotadas o peor, aunque el puesto quede sin
    /// guarnecer, solo con el sector tranquilo) y vuelta
    /// a sus puestos (todas ante una horda o un pico sobre el sector; las del puesto vacío ante cualquier
    /// contacto). Cada hora anota la fatiga media.
    /// </summary>
    public sealed class FatigueSystem : SimulationSystemBase, IRestoreFinalizer
    {
        public const string SystemId = "cmb.fatigue";

        private FatigueState _state;
        private GarrisonState _garrison;
        private PerimeterState _perimeter;
        private ThreatState _threat;
        private readonly StringBuilder _text = new StringBuilder(256);
        private readonly List<Squad> _scratch = new List<Squad>();
        private bool _changed;

        public override string Id => SystemId;

        public override string DisplayName => "ROTACIÓN Y FATIGA DE LA GUARNICIÓN";

        public override SimulationPhase Phase => SimulationPhase.Frontline;

        public override int Order => 22;

        protected override string Callsign => FatigueState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<FatigueState>();
            _garrison = _state.Garrison;
            _perimeter = _state.Perimeter;
            _threat = _state.Threat;
        }

        public void OnRestoreCompleted(RestoreContext context)
        {
            for (int i = 0; i < _garrison.Squads.Count; i++) _garrison.ApplyFatigue(_garrison.Squads[i]);
            _perimeter.Evaluate();
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!_state.Configured || !_perimeter.Active) return;
            long now = ThreatState.MinuteOf(tick.CampaignTime);
            bool night = tick.DayPhase == DayPhase.Night;
            _state.Now = now;
            _state.Night = night;
            if (!_state.Active)
            {
                Activate(night);
                return;
            }

            _changed = false;
            Advance(night);
            Collapses();
            Reliefs();
            if (now % FatigueState.AutoEvery == 0) Rotate();
            if (now % 60 == 0) _state.Hourly(now / 60);
            if (_changed)
            {
                _perimeter.Evaluate();
                _garrison.Touch();
            }

            _state.Touch();
        }

        // ---------------------------------------------------------------- Enlace

        /// <summary>Al enlazar, las escuadras en su puesto están en el equilibrio de su postura, sin partes.</summary>
        private void Activate(bool night)
        {
            _state.Active = true;
            for (int i = 0; i < _garrison.Squads.Count; i++)
            {
                Squad q = _garrison.Squads[i];
                if (q.Status == SquadStatus.Posted)
                {
                    q.Fatigue = Math.Max(q.Fatigue, FatigueState.Equilibrium(q.Sector, night));
                    q.LineSince = _state.Now;
                }

                q.FatigueLevel = _state.LevelFor(q.Fatigue, FatigueLevel.Rested);
                _garrison.ApplyFatigue(q);
                q.Evaluate();
            }

            _perimeter.Evaluate();
            _garrison.Touch();
            FatigueLevelDefinition tired = _state.Def(FatigueLevel.Tired), exhausted = _state.Def(FatigueLevel.Exhausted);
            Report(LogChannel.Combat, Precedence.Routine, "CONTROL DE FATIGA Y ROTACIÓN EN SERVICIO: LAS ESCUADRAS EN SU PUESTO TIENDEN A FATIGA "
                + FatigueState.Points(FatigueState.NormalEquilibrium) + " EN POSTURA NORMAL, " + FatigueState.Points(FatigueState.ReinforcedEquilibrium) + " EN REFORZADA Y "
                + FatigueState.Points(FatigueState.MaximumEquilibrium) + " EN MÁXIMA (+" + FatigueState.Points(FatigueState.NightEquilibrium) + " DE NOCHE); LOS CONTACTOS LA CARGAN. "
                + (tired != null ? tired.Name + " DESDE " + FatigueState.Points(tired.Floor) + ", " : string.Empty)
                + (exhausted != null ? exhausted.Name + " DESDE " + FatigueState.Points(exhausted.Floor) + ": RELEVO O DESCANSO. " : string.Empty)
                + "EL DESCANSO EN LA RETAGUARDIA DEL SECTOR RECUPERA " + FatigueState.Points(FatigueState.RestPerHour) + " PUNTOS POR HORA");
        }

        // ---------------------------------------------------------------- Fatiga

        private void Advance(bool night)
        {
            for (int i = 0; i < _garrison.Squads.Count; i++)
            {
                Squad q = _garrison.Squads[i];
                _state.Advance(q, night);
                if (q.Status == SquadStatus.Posted)
                {
                    if (q.LineSince < 0) q.LineSince = _state.Now;
                    if (q.FatigueLevel >= FatigueLevel.Tired) _state.TiredMinutes++;
                    if (q.FatigueLevel >= FatigueLevel.Exhausted) _state.ExhaustedMinutes++;
                }

                FatigueLevel before = q.FatigueLevel;
                FatigueLevel level = _state.LevelFor(q.Fatigue, before);
                if (level == before) continue;
                q.FatigueLevel = level;
                _garrison.ApplyFatigue(q);
                q.Evaluate();
                _changed = true;
                if (level > before) Worse(q, level);
                else if (level == FatigueLevel.Rested && q.Status == SquadStatus.Resting) Rested(q);
            }
        }

        private void Worse(Squad q, FatigueLevel level)
        {
            // Solo dan parte las escuadras en su puesto o en camino a él; en descanso el empeoramiento no cuenta.
            if (q.Status == SquadStatus.Resting || q.Status == SquadStatus.Withdrawing || q.Status == SquadStatus.Forming) return;
            FatigueLevelDefinition d = _state.Def(level);
            if (d == null || level < FatigueLevel.Tired) return;
            _text.Length = 0;
            double hours = q.LineSince >= 0 ? (_state.Now - q.LineSince) / 60.0 : 0;
            _text.Append(q.Sector.Callsign).Append(": ").Append(q.Callsign).Append(" (").Append(q.Definition.Name).Append(") ").Append(d.Name).Append(": FATIGA ")
                .Append(FatigueState.Points(q.Fatigue)).Append(" TRAS ").Append(FatigueState.Hours(hours)).Append(" EN POSICIÓN Y ").Append(q.LineContacts)
                .Append(q.LineContacts == 1 ? " CONTACTO. " : " CONTACTOS. ").Append(Effects(d));
            if (level >= FatigueLevel.Exhausted)
            {
                Squad by = _state.BestReliever(q);
                _text.Append(". SOLICITA RELEVO").Append(by != null ? ": DISPONIBLE " + by.Callsign + " (FATIGA " + FatigueState.Points(by.Fatigue) + ")" : ": SIN ESCUADRA EN DESCANSO EN EL SECTOR");
            }

            if (d.Collapse > 0) _text.Append(". RIESGO DE BAJAS POR AGOTAMIENTO");
            Report(LogChannel.Combat, (Precedence)Math.Max(0, Math.Min(3, d.Precedence)), _text.ToString());
        }

        /// <summary>El mismo texto que <see cref="Effects"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.94).</summary>
        public static TextComposer AddEffects(TextComposer into, FatigueLevelDefinition d)
        {
            if (d == null || (d.Fire >= 1 - 1e-9 && d.Ammo <= 1 + 1e-9 && d.Risk <= 1 + 1e-9)) return into.Add("SIN EFECTO EN EL COMBATE");
            PerimeterState.AddPercent(into.Add("FUEGO −"), 1 - d.Fire).Add(", CONSUMO DE MUNICIÓN +");
            PerimeterState.AddPercent(into, d.Ammo - 1).Add(", BAJAS EN CONTACTO +");
            return PerimeterState.AddPercent(into, d.Risk - 1);
        }

        /// <summary>"FUEGO −22 %, MUNICIÓN +30 %, BAJAS +25 %".</summary>
        public static string Effects(FatigueLevelDefinition d)
        {
            if (d == null || (d.Fire >= 1 - 1e-9 && d.Ammo <= 1 + 1e-9 && d.Risk <= 1 + 1e-9)) return "SIN EFECTO EN EL COMBATE";
            return "FUEGO −" + PerimeterState.Percent(1 - d.Fire) + ", CONSUMO DE MUNICIÓN +" + PerimeterState.Percent(d.Ammo - 1) + ", BAJAS EN CONTACTO +" + PerimeterState.Percent(d.Risk - 1);
        }

        private void Rested(Squad q)
        {
            double hours = q.RestSince >= 0 ? (_state.Now - q.RestSince) / 60.0 : 0;
            SectorRotation r = _state.Of(q.Sector);
            Report(LogChannel.Combat, Precedence.Routine, q.Sector.Callsign + ": " + q.Callsign + " DESCANSADA (FATIGA " + FatigueState.Points(q.Fatigue) + ") TRAS "
                + FatigueState.Hours(hours) + " DE DESCANSO. " + (r != null && r.Auto ? "LA ROTACIÓN AUTOMÁTICA LA EMPLEA EN EL SIGUIENTE RELEVO O LA DEVUELVE A SU PUESTO" : "DISPONIBLE PARA RELEVO O PARA VOLVER A SU PUESTO"));
        }

        /// <summary>Caídas por agotamiento de los hombres en posición de las escuadras con riesgo (extenuadas).</summary>
        private void Collapses()
        {
            DeterministicRandom rng = null;
            for (int i = 0; i < _garrison.Squads.Count; i++)
            {
                Squad q = _garrison.Squads[i];
                if (q.Status != SquadStatus.Posted) continue;
                FatigueLevelDefinition d = _state.Def(q.FatigueLevel);
                if (d == null || d.Collapse <= 0) continue;
                if (rng == null) rng = Context.GetRandomStream(FatigueState.RandomStream);
                double p = d.Collapse / 60;
                _text.Length = 0;
                int fallen = 0;
                for (int k = 0; k < q.Definition.Men; k++)
                {
                    Soldier m = q.MemberAt(k);
                    if (m == null || m.Status != SoldierStatus.Fit || rng.NextDouble() >= p) continue;
                    string role = q.Definition.Slots[k].Name;
                    _garrison.Collapse(m, _perimeter.Minute, FatigueState.CollapseMinutes);
                    if (_text.Length > 0) _text.Append(", ");
                    _text.Append(m.Name).Append(" (").Append(role).Append(')');
                    fallen++;
                }

                if (fallen == 0) continue;
                _changed = true;
                SectorRotation r = _state.Of(q.Sector);
                if (r != null) r.Collapses += fallen;
                _state.Record(RotationKind.Collapse, q.Sector, q.Callsign + ": " + fallen + (fallen == 1 ? " HOMBRE CAÍDO" : " HOMBRES CAÍDOS") + " POR AGOTAMIENTO", false);
                Context.Counters.Add(CombatCounters.Collapses, fallen);
                Report(LogChannel.Combat, Precedence.Priority, q.Sector.Callsign + ": " + q.Callsign + " EXTENUADA. " + (fallen == 1 ? "CAE POR AGOTAMIENTO " : "CAEN POR AGOTAMIENTO ") + _text
                    + "; AL PUESTO DE SOCORRO, ALTA EN " + GarrisonState.Minutes(FatigueState.CollapseMinutes) + ". " + q.Present + " DE " + q.Definition.Men + " HOMBRES EN POSICIÓN. RELEVO URGENTE");
            }
        }

        // ---------------------------------------------------------------- Relevos

        private void Reliefs()
        {
            for (int i = _state.Reliefs.Count - 1; i >= 0; i--)
            {
                if (i >= _state.Reliefs.Count) continue;
                ReliefOperation op = _state.Reliefs[i];
                Squad by = op.Reliever, q = op.Relieved;
                string reason = null;
                if (op.Sector.Fallen) reason = "SECTOR CAÍDO";
                else if (_garrison.Find(by.Id) != by || by.Status == SquadStatus.Withdrawing || by.InOperation) reason = by.Callsign + " RETIRADA DEL RELEVO";
                else if (_garrison.Find(q.Id) != q || q.Status == SquadStatus.Withdrawing || q.InOperation) reason = q.Callsign + " YA NO GUARNECE EL SECTOR";
                else if (!by.IsIndirect && by.Post != op.Post) reason = by.Callsign + " DESTINADA A OTRO PUESTO";
                if (reason != null)
                {
                    Report(LogChannel.Combat, Precedence.Routine, _state.Cancel(op, reason));
                    continue;
                }

                if (by.Status != SquadStatus.Posted) continue;
                Report(LogChannel.Combat, Precedence.Routine, _state.Complete(op));
                Context.Counters.Increment(CombatCounters.Reliefs);
                _changed = true;
            }
        }

        // ---------------------------------------------------------------- Rotación automática

        private bool Threatened(FrontSector s)
        {
            if (_threat == null) return false;
            if (_threat.HordeOn(s)) return true;
            ActivityPeak p = _threat.Peak;
            return p != null && p.Started && p.Sector == s;
        }

        private void Rotate()
        {
            for (int i = 0; i < _state.Sectors.Count; i++)
            {
                SectorRotation r = _state.Sectors[i];
                FrontSector s = r.Front;
                if (!r.Auto || s.Fallen) continue;
                bool threatened = Threatened(s);
                RelieveTired(s);
                bool disturbed = _state.Disturbed(s);
                if (!threatened && !disturbed) RestTired(s, s.LastContact < 0 || _perimeter.Minute - s.LastContact >= FatigueState.QuietMinutes);
                ReturnRested(s, threatened, disturbed);
            }
        }

        /// <summary>Relevo de las escuadras cansadas o peor con una escuadra en descanso del sector bastante más fresca.</summary>
        private void RelieveTired(FrontSector s)
        {
            _scratch.Clear();
            for (int k = 0; k < s.SquadList.Count; k++)
            {
                Squad q = s.SquadList[k];
                if (q.Status == SquadStatus.Posted && q.FatigueLevel >= FatigueLevel.Tired && !q.InOperation && _state.ReliefOf(q) == null && _state.ReliefBy(q) == null) _scratch.Add(q);
            }

            _scratch.Sort((a, b) => a.Fatigue != b.Fatigue ? b.Fatigue.CompareTo(a.Fatigue) : a.Id.CompareTo(b.Id));
            for (int k = 0; k < _scratch.Count; k++)
            {
                Squad q = _scratch[k];
                Squad by = _state.BestReliever(q);
                if (by == null || by.FatigueLevel > FatigueLevel.Fit || by.Fatigue > q.Fatigue - FatigueState.FreshGap) continue;
                if (_state.CheckRelief(q, by) != RotationResult.Done) continue;
                ReliefOperation op = _state.Relieve(q, by, true);
                Report(LogChannel.Combat, Precedence.Routine, _state.OrderText(op));
                _changed = true;
            }
        }

        /// <summary>
        /// Descanso sin relevo sin contacto reciente en el sector (una escuadra por vez): la cansada o peor
        /// cuyo puesto sigue guarnecido por otra escuadra o, con el sector tranquilo, la agotada o peor aunque
        /// su puesto quede sin guarnecer.
        /// </summary>
        private void RestTired(FrontSector s, bool quiet)
        {
            Squad pick = null;
            for (int k = 0; k < s.SquadList.Count; k++)
            {
                Squad q = s.SquadList[k];
                if (q.Status != SquadStatus.Posted || q.FatigueLevel < FatigueLevel.Tired || q.InOperation || _state.ReliefOf(q) != null || _state.ReliefBy(q) != null) continue;
                if (!FatigueState.PostKept(q) && (q.FatigueLevel < FatigueLevel.Exhausted || !quiet)) continue;
                if (pick == null || q.Fatigue > pick.Fatigue + 1e-9) pick = q;
            }

            if (pick == null) return;
            Report(LogChannel.Combat, Precedence.Routine, _state.Rest(pick, true));
            _changed = true;
        }

        /// <summary>
        /// Vuelta a su puesto de las escuadras descansadas; de las que dejaron su puesto vacío, al quedar
        /// cansadas o mejor, o ante un contacto en el sector; ante la amenaza, de todas salvo las extenuadas.
        /// </summary>
        private void ReturnRested(FrontSector s, bool threatened, bool disturbed)
        {
            for (int k = 0; k < s.SquadList.Count; k++)
            {
                Squad q = s.SquadList[k];
                if (q.Status != SquadStatus.Resting || q.InOperation) continue;
                bool empty = !FatigueState.PostKept(q);
                bool alarm = threatened || (empty && disturbed);
                bool go = alarm ? q.FatigueLevel <= FatigueLevel.Exhausted : q.FatigueLevel == FatigueLevel.Rested || (empty && q.FatigueLevel <= FatigueLevel.Tired);
                if (!go) continue;
                string why = threatened ? "ANTE LA AMENAZA SOBRE EL SECTOR" : alarm ? "POR CONTACTO EN EL SECTOR CON SU PUESTO VACÍO" : empty && q.FatigueLevel != FatigueLevel.Rested ? "A GUARNECER SU PUESTO VACÍO" : null;
                Report(LogChannel.Combat, alarm ? Precedence.Priority : Precedence.Routine, _state.Return(q, true, why));
                _changed = true;
            }
        }
    }
}
