using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;
using Retaguardia.Economy.Personnel;

namespace Retaguardia.Combat.Morale
{
    /// <summary>
    /// MORAL OPERATIVA (0.0.58, Frontline, orden 23: tras la fatiga, que ya ha fijado el nivel de cada
    /// escuadra en el minuto, y antes de la integridad de los sectores). Cada minuto de campaña:
    /// <list type="bullet">
    /// <item>A cada hora en punto cuenta las noticias nuevas: muertos del frente, sectores caídos y
    /// recapturados, accidentes de servicio en la retaguardia y hordas rechazadas en cada sector. Después
    /// resta peso a golpes y alivios y lleva la moral de cada escuadra y la de la retaguardia hacia su
    /// objetivo, a los ritmos del catálogo. Si cambia un nivel, aplica sus efectos (fuego y bajas de la
    /// escuadra; rendimiento, aprendizaje y accidentes de la retaguardia) y da el parte.</item>
    /// <item>A la hora del rancho sirve el rancho caliente a los sectores que lo tienen ordenado, con
    /// raciones de la cámara de víveres, a prorrata si no alcanzan.</item>
    /// <item>A las 0600 da el parte diario de moral.</item>
    /// </list>
    /// </summary>
    public sealed class MoraleSystem : SimulationSystemBase
    {
        public const string SystemId = "cmb.morale";

        /// <summary>Minuto del día del parte de moral (0600).</summary>
        public const int ReportMinute = 360;

        private MoraleState _state;
        private IRearMorale _rear;
        private readonly List<MoraleFactor> _parts = new List<MoraleFactor>();
        private readonly List<Squad> _changed = new List<Squad>();
        private readonly int[] _levels = new int[5];

        public override string Id => SystemId;

        public override string DisplayName => "MORAL OPERATIVA";

        public override SimulationPhase Phase => SimulationPhase.Frontline;

        public override int Order => 23;

        protected override string Callsign => MoraleState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<MoraleState>();
            ISectorSupply supply;
            if (Context.Services.TryGet(out supply)) _state.Supply = supply;
            RearPersonnelState rear;
            if (Context.Services.TryGet(out rear) && rear.Configured)
            {
                _state.Rear = rear;
                _rear = rear;
            }
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!_state.Configured) return;
            long now = ThreatState.MinuteOf(tick.CampaignTime);
            if (now == _state.Now) return;
            _state.Now = now;
            if (!_state.Started)
            {
                Start(now);
                return;
            }

            bool any = false;
            if (now % 60 == 0)
            {
                Hourly(now);
                any = true;
            }

            MoraleDefinition mess = _state.Catalog.Mess;
            int mod = (int)(now % 1440);
            if (mess != null && mod == mess.Minute && Serve(now)) any = true;
            if (mod == ReportMinute)
            {
                Daily(now);
                any = true;
            }

            if (any) _state.Touch();
        }

        // ---------------------------------------------------------------- Arranque

        /// <summary>Primer ciclo: las noticias anteriores ya están contadas y la retaguardia toma su nivel.</summary>
        private void Start(long now)
        {
            _state.Started = true;
            _state.SeenKilled = Context.Counters.Get(CombatCounters.Killed);
            _state.SeenFalls = Context.Counters.Get(CombatCounters.SectorFalls);
            _state.SeenRecaptures = Context.Counters.Get(CombatCounters.SectorsRecaptured);
            _state.SeenHordes = _state.Threat.TotalHordes;
            if (_state.Rear != null)
            {
                _state.SeenAccidents = _state.Rear.TotalAccidents;
                _state.SeenEvacuated = _state.Rear.TotalEvacuated;
                _rear.SetMorale(_state.RearLevel);
            }

            _state.Touch();
            MoraleDefinition f = _state.Catalog.FrontMorale, mess = _state.Catalog.Mess;
            Report(LogChannel.Command, Precedence.Routine, "SECCIÓN DE PERSONAL: SEGUIMIENTO DE LA MORAL OPERATIVA. ESCUADRAS EN " + MoraleState.Points(f.Start)
                + " PUNTOS, RETAGUARDIA EN " + MoraleState.Points(_state.RearMorale) + " (" + _state.LevelName(_state.RearLevel) + "). PARTE DIARIO A LAS "
                + ThreatState.Clock(ReportMinute) + "; RANCHO CALIENTE AL FRENTE A LAS " + ThreatState.Clock(mess.Minute) + " PARA LOS SECTORES QUE LO TENGAN ORDENADO, "
                + MoraleState.Points(mess.Share * 100) + " % DE RACIÓN POR HOMBRE.");
        }

        // ---------------------------------------------------------------- Paso horario

        private void Hourly(long now)
        {
            MoraleDefinition f = _state.Catalog.FrontMorale, r = _state.Catalog.RearMorale;
            double df = MoraleState.Decay(f), dr = MoraleState.Decay(r);
            IReadOnlyList<Squad> squads = _state.Garrison.Squads;
            for (int i = 0; i < squads.Count; i++)
            {
                Squad q = squads[i];
                q.Shock = q.Shock * df < 0.05 ? 0 : q.Shock * df;
                q.Lift = q.Lift * df < 0.05 ? 0 : q.Lift * df;
            }

            _state.RearShock = _state.RearShock * dr < 0.05 ? 0 : _state.RearShock * dr;
            _state.RearLift = _state.RearLift * dr < 0.05 ? 0 : _state.RearLift * dr;
            News(f, r);
            Front(now, f);
            RearStep(now, r);
        }

        /// <summary>Noticias nuevas desde la última hora.</summary>
        private void News(MoraleDefinition f, MoraleDefinition r)
        {
            double kia = Context.Counters.Get(CombatCounters.Killed);
            double falls = Context.Counters.Get(CombatCounters.SectorFalls);
            double recaptures = Context.Counters.Get(CombatCounters.SectorsRecaptured);
            double shock = Math.Max(0, kia - _state.SeenKilled) * r.FrontKilled + Math.Max(0, falls - _state.SeenFalls) * r.SectorFall;
            double lift = Math.Max(0, recaptures - _state.SeenRecaptures) * r.Recapture;
            _state.SeenKilled = kia;
            _state.SeenFalls = falls;
            _state.SeenRecaptures = recaptures;
            if (_state.Rear != null)
            {
                int acc = _state.Rear.TotalAccidents, evac = _state.Rear.TotalEvacuated;
                shock += Math.Max(0, acc - _state.SeenAccidents) * r.Accident + Math.Max(0, evac - _state.SeenEvacuated) * r.Evacuated;
                _state.SeenAccidents = acc;
                _state.SeenEvacuated = evac;
            }

            _state.RearShock = Math.Min(r.ShockCap, _state.RearShock + shock);
            _state.RearLift = Math.Min(r.LiftCap, _state.RearLift + lift);
            ThreatState threat = _state.Threat;
            int hordes = threat.TotalHordes - _state.SeenHordes;
            for (int k = 0; k < hordes && k < threat.Hordes.Count; k++)
            {
                HordeRecord h = threat.Hordes[k];
                FrontSector s = Sector(h.Sector);
                if (s == null || s.Fallen) continue;
                IReadOnlyList<Squad> list = s.Squads;
                for (int i = 0; i < list.Count; i++)
                {
                    Squad q = list[i];
                    if (MoraleState.Counts(q)) q.Lift = Math.Min(f.LiftCap, q.Lift + f.Repelled);
                }
            }

            _state.SeenHordes = threat.TotalHordes;
        }

        private FrontSector Sector(string callsign)
        {
            IReadOnlyList<FrontSector> sectors = _state.Perimeter.Sectors;
            for (int i = 0; i < sectors.Count; i++) if (sectors[i].Callsign == callsign) return sectors[i];
            return null;
        }

        private void Front(long now, MoraleDefinition f)
        {
            _changed.Clear();
            GarrisonState garrison = _state.Garrison;
            IReadOnlyList<Squad> squads = garrison.Squads;
            for (int i = 0; i < squads.Count; i++)
            {
                Squad q = squads[i];
                if (!MoraleState.Counts(q)) continue;
                double target = _state.FrontTarget(q, now);
                q.MoraleTarget = target;
                q.Morale = MoraleState.Step(q.Morale, target, f);
                MoraleLevel level = _state.Catalog.MoraleLevelFor(q.Morale, q.MoraleLevel);
                if (q.MoraleLevel <= MoraleLevel.Low && q.InSector) _state.LowHours++;
                if (level == q.MoraleLevel) continue;
                MoraleLevel before = q.MoraleLevel;
                q.MoraleLevel = level;
                garrison.ApplyMorale(q);
                q.Evaluate();
                _changed.Add(q);
                _parts.Clear();
                _state.FrontTarget(q, now, _parts);
                string text = q.Callsign + ": MORAL " + _state.LevelName(level) + " (ANTES " + _state.LevelName(before) + ", " + MoraleState.Points(q.Morale)
                    + " PUNTOS; OBJETIVO " + MoraleState.Points(target) + ": " + MoraleState.FactorsText(_parts, 3) + ").";
                _state.AddChange(new MoraleChange { Minute = now, Unit = q.Callsign, From = before, To = level, Text = text });
                MoraleDefinition d = _state.Catalog.MoraleOf(level);
                Report(LogChannel.Combat, level < before && d != null ? d.Precedence : Precedence.Routine, text);
            }

            if (_changed.Count == 0) return;
            _state.Perimeter.Evaluate();
            garrison.Touch();
        }

        private void RearStep(long now, MoraleDefinition r)
        {
            if (_state.Rear == null) return;
            double target = _state.RearTargetNow();
            _state.RearTarget = target;
            _state.RearMorale = MoraleState.Step(_state.RearMorale, target, r);
            MoraleLevel level = _state.Catalog.MoraleLevelFor(_state.RearMorale, _state.RearLevel);
            if (level == _state.RearLevel) return;
            MoraleLevel before = _state.RearLevel;
            _state.RearLevel = level;
            _rear.SetMorale(level);
            _parts.Clear();
            _state.RearTargetNow(_parts);
            MoraleDefinition d = _state.Catalog.MoraleOf(level);
            string text = "MORAL DE LA RETAGUARDIA " + _state.LevelName(level) + " (ANTES " + _state.LevelName(before) + ", " + MoraleState.Points(_state.RearMorale)
                + " PUNTOS; OBJETIVO " + MoraleState.Points(target) + ": " + MoraleState.FactorsText(_parts, 3) + "). RENDIMIENTO DE LOS OFICIOS "
                + MoraleState.Points((d != null ? d.Efficiency : 1) * 100) + " %.";
            _state.AddChange(new MoraleChange { Minute = now, Unit = string.Empty, From = before, To = level, Text = text });
            Report(LogChannel.Command, level < before && d != null ? d.Precedence : Precedence.Routine, text);
        }

        // ---------------------------------------------------------------- Rancho caliente

        private bool Serve(long now)
        {
            MoraleDefinition mess = _state.Catalog.Mess;
            IReadOnlyList<SectorMess> list = _state.Mess;
            double total = 0;
            for (int i = 0; i < list.Count; i++)
            {
                SectorMess m = list[i];
                if (m.Ordered && !m.Front.Fallen) total += _state.MessMen(m.Front) * mess.Share;
            }

            if (total <= 1e-9) return false;
            double drawn = _rear != null ? _rear.DrawFieldRations(total) : 0;
            double share = Math.Max(0, Math.Min(1, drawn / total));
            long until = now + mess.Hours * 60L;
            var sb = new StringBuilder(160);
            int served = 0;
            for (int i = 0; i < list.Count; i++)
            {
                SectorMess m = list[i];
                if (!m.Ordered || m.Front.Fallen) continue;
                int men = _state.MessMen(m.Front);
                if (men == 0) continue;
                double rations = men * mess.Share * share;
                m.LastServed = now;
                m.LastMen = men;
                m.LastRations = rations;
                m.LastShare = share;
                m.TotalRations += rations;
                if (share <= 0) continue;
                m.TotalServed++;
                served++;
                IReadOnlyList<Squad> squads = m.Front.Squads;
                for (int k = 0; k < squads.Count; k++)
                {
                    Squad q = squads[k];
                    if (!q.InSector) continue;
                    q.MealUntil = until;
                    q.MealShare = share;
                }

                sb.Append(sb.Length == 0 ? string.Empty : ", ").Append(m.Callsign).Append(" (").Append(men).Append(" HOMBRES)");
            }

            _state.TotalRations += drawn;
            _state.DayRations += drawn;
            if (served > 0) _state.TotalMeals++;
            string stock = _rear != null ? RearPersonnelState.Amount(_rear.Stock) : "0";
            if (share <= 0)
            {
                Report(LogChannel.Command, Precedence.Priority, "RANCHO CALIENTE AL FRENTE SIN SERVIR: CÁMARA DE VÍVERES VACÍA. FALTAN " + RearPersonnelState.Amount(total) + " RACIONES.");
                return true;
            }

            string text = "RANCHO CALIENTE AL FRENTE: " + RearPersonnelState.Amount(drawn) + " RACIONES EN MARMITAS PARA " + sb + ". EXISTENCIAS EN LA CÁMARA DE VÍVERES: " + stock + ".";
            if (share < 0.999) text += " CÁMARA CORTA: RANCHO SERVIDO AL " + MoraleState.Points(share * 100) + " %.";
            Report(LogChannel.Command, share < 0.999 ? Precedence.Priority : Precedence.Routine, text);
            return true;
        }

        // ---------------------------------------------------------------- Parte diario

        private void Daily(long now)
        {
            var report = new MoraleReport
            {
                Day = now / 1440,
                Minute = now,
                Rear = _state.RearMorale,
                RearLevel = _state.RearLevel,
                Front = _state.FrontMorale,
                Rations = _state.DayRations,
            };
            _state.CountLevels(report.Levels);
            _state.DayRations = 0;
            var sb = new StringBuilder(320);
            sb.Append("PARTE DE MORAL ").Append(ThreatState.When(now)).Append(": ");
            if (_state.Rear != null)
            {
                _parts.Clear();
                _state.RearTargetNow(_parts);
                sb.Append("RETAGUARDIA ").Append(_state.LevelName(report.RearLevel)).Append(" (").Append(MoraleState.Points(report.Rear)).Append("; OBJETIVO ")
                    .Append(MoraleState.Points(_state.RearTarget)).Append(": ").Append(MoraleState.FactorsText(_parts, 3)).Append("). ");
            }

            bool broken = report.RearLevel == MoraleLevel.Broken;
            if (report.Front < 0) sb.Append("ESCUADRAS: SIN ENLACE CON EL FRENTE.");
            else
            {
                sb.Append("ESCUADRAS:");
                for (int i = 0; i < report.Levels.Length; i++)
                    sb.Append(i == 0 ? " " : ", ").Append(report.Levels[i]).Append(' ').Append(_state.LevelAbbr((MoraleLevel)i));
                sb.Append("; MEDIA ").Append(MoraleState.Points(report.Front)).Append(". SECTORES:");
                IReadOnlyList<FrontSector> sectors = _state.Perimeter.Sectors;
                bool first = true;
                Squad lowest = null;
                for (int i = 0; i < sectors.Count; i++)
                {
                    FrontSector s = sectors[i];
                    double m = _state.SectorMorale(s);
                    if (m < 0) continue;
                    sb.Append(first ? " " : ", ").Append(s.Callsign).Append(' ').Append(MoraleState.Points(m));
                    first = false;
                    Squad low = _state.Lowest(s);
                    if (low != null && (lowest == null || low.Morale < lowest.Morale - 1e-9)) lowest = low;
                }

                if (first) sb.Append(" NINGUNO");
                sb.Append('.');
                if (lowest != null) sb.Append(" MÁS BAJA: ").Append(lowest.Callsign).Append(' ').Append(MoraleState.Points(lowest.Morale)).Append(" (").Append(_state.LevelName(lowest.MoraleLevel)).Append(").");
                if (report.Levels[0] > 0) broken = true;
            }

            if (_state.MessOrdered > 0)
            {
                sb.Append(" RANCHO CALIENTE EN");
                bool first = true;
                for (int i = 0; i < _state.Mess.Count; i++)
                {
                    SectorMess m = _state.Mess[i];
                    if (!m.Ordered) continue;
                    sb.Append(first ? " " : ", ").Append(m.Callsign);
                    first = false;
                }

                sb.Append(": ").Append(RearPersonnelState.Amount(report.Rations)).Append(" RACIONES EN 24 H.");
            }

            report.Text = sb.ToString();
            _state.AddReport(report);
            Report(LogChannel.Command, broken || report.RearLevel <= MoraleLevel.Low ? Precedence.Priority : Precedence.Routine, report.Text);
        }
    }
}
