using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Data;

namespace Retaguardia.Economy.Personnel
{
    /// <summary>
    /// Jefatura de personal de retaguardia (0.0.56). Cada minuto de campaña: incorporaciones que llegan,
    /// fin de las instrucciones de reconversión y, a sus horas, las comidas (reparto de raciones con prioridad
    /// por oficio y la orden de racionamiento en vigor) y, a las 0600, la retirada de quien lleva 48 h sin
    /// ración, el parte de personal y el cupo de intendencia del Alto Mando. Tras cada cambio recalcula
    /// rendimientos y efectos sobre las estadísticas. Va en la fase de entorno, antes de que producción,
    /// logística y frente lean sus estadísticas.
    /// Desde la 0.0.57, cada hora: experiencia de quien está en su puesto (más deprisa con instrucción
    /// intensiva, más despacio con hambre), ascensos de grado de veteranía, accidentes de servicio de los
    /// bisoños y altas de enfermería. La pericia del oficio (rendimiento medio por grado) ajusta el
    /// desperdicio, el consumo y el desgaste que dependen de su mano.
    /// </summary>
    public sealed class RearPersonnelSystem : SimulationSystemBase
    {
        public const string SystemId = "eco.rear";

        public const string RadioCallsign = "JEFATURA DE PERSONAL";

        private readonly double[] _need = new double[5];
        private readonly double[] _served = new double[5];
        private RearPersonnelState _state;

        public override string Id => SystemId;

        public override string DisplayName => "JEFATURA DE PERSONAL DE RETAGUARDIA";

        public override SimulationPhase Phase => SimulationPhase.Environment;

        public override int Order => 50;

        protected override string Callsign => RadioCallsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<RearPersonnelState>();
            if (!_state.Configured) return;
            _state.Apply();
            RationingDefinition c = _state.Commissary;
            Report(LogChannel.Command, Precedence.Routine, "JEFATURA DE PERSONAL DE RETAGUARDIA CONSTITUIDA: " + _state.Heads + " EFECTIVOS EN " + _state.Rosters.Count
                + " OFICIOS. CONSUMO " + RearPersonnelState.Amount(_state.DailyNeed) + " RACIONES DIARIAS; CUPO DEL ALTO MANDO " + _state.Allotment + " A LAS "
                + RearPersonnelState.Clock(c.AllotmentMinute) + "; " + c.Meals.Count + " COMIDAS AL DÍA.");
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!_state.Configured) return;
            long now = tick.CampaignTime.TotalSeconds / 60;
            if (now == _state.Now) return;
            bool first = _state.Now < 0;
            _state.Now = now;
            bool changed = first;
            if (Arrivals(now)) changed = true;
            if (Trained(now)) changed = true;
            if (!first && now % 60 == 0 && _state.HasExperience && Hourly(now)) changed = true;
            RationingDefinition c = _state.Commissary;
            int mod = (int)(now % 1440);
            if (mod == c.AllotmentMinute)
            {
                Daily(now, first);
                changed = true;
            }

            for (int i = 0; i < c.Meals.Count; i++)
            {
                if (mod != c.Meals[i]) continue;
                Meal(now, c.Meals.Count);
                changed = true;
            }

            if (!changed) return;
            _state.Recount(now);
            _state.Apply();
            Low(now);
            _state.Touch();
        }

        private bool Arrivals(long now)
        {
            bool any = false;
            for (int i = _state.Requests.Count - 1; i >= 0; i--)
            {
                RearRequest r = _state.Requests[i];
                if (r.ArrivesAt > now) continue;
                TradeRoster roster = _state.Of(r.Trade);
                _state.RemoveRequestAt(i);
                any = true;
                if (roster == null) continue;
                var names = new StringBuilder();
                double days = r.Seasoned && _state.Catalog.Service != null ? _state.Catalog.Service.TransferDays : 0;
                for (int k = 0; k < r.Count; k++)
                {
                    RearStaffMember m = _state.NewMember(r.Trade, r.Seasoned ? RearOrigin.Transfer : RearOrigin.Request, now);
                    _state.SetExperience(m, days * 1440);
                    _state.AddMember(m);
                    if (names.Length > 0) names.Append(", ");
                    names.Append(m.Name);
                }

                roster.TotalReceived += r.Count;
                _state.TotalArrivals += r.Count;
                string text = "INCORPORADOS " + RearPersonnelState.HeadsText(roster.Definition, r.Count) + " (PETICIÓN " + r.Number
                    + (_state.HasExperience ? r.Seasoned ? ", TRASLADO DE OTRA UNIDAD CON " + (int)Math.Round(days) + " DÍAS DE OFICIO" : ", REEMPLAZO SIN EXPERIENCIA" : string.Empty) + "): " + names + ".";
                _state.Record(now, RearEntryKind.Arrival, text);
                Report(LogChannel.Command, Precedence.Routine, text);
            }

            return any;
        }

        private bool Trained(long now)
        {
            bool any = false;
            IReadOnlyList<RearStaffMember> staff = _state.Staff;
            for (int i = 0; i < staff.Count; i++)
            {
                RearStaffMember m = staff[i];
                if (m.TrainingUntil < 0 || m.TrainingUntil > now) continue;
                m.TrainingUntil = -1;
                any = true;
                TradeRoster r = _state.Of(m.Trade);
                string text = "FIN DE LA INSTRUCCIÓN: " + m.Name + ", EN SERVICIO COMO " + (r != null ? r.Definition.Singular : m.Trade.ToString()) + ".";
                _state.Record(now, RearEntryKind.Trained, text);
                Report(LogChannel.Command, Precedence.Routine, text);
            }

            return any;
        }

        /// <summary>
        /// Hora de servicio (0.0.57): altas de enfermería, experiencia y ascensos de quien está en su puesto y
        /// accidentes de los bisoños. Devuelve si algo cambió el recuento o los grados.
        /// </summary>
        private bool Hourly(long now)
        {
            bool any = false;
            GameCatalog catalog = _state.Catalog;
            ExperienceDefinition ins = catalog.Instruction, acc = catalog.Accidents;
            IReadOnlyList<RearStaffMember> staff = _state.Staff;
            for (int i = 0; i < staff.Count; i++)
            {
                RearStaffMember m = staff[i];
                if (m.InjuredUntil < 0 || m.InjuredUntil > now) continue;
                m.InjuredUntil = -1;
                any = true;
                TradeRoster r = _state.Of(m.Trade);
                string text = "ALTA DE ENFERMERÍA: " + m.Name + ", " + (r != null ? r.Definition.Singular : m.Trade.ToString()) + ", VUELVE A SU PUESTO.";
                _state.Record(now, RearEntryKind.Recovered, text);
                Report(LogChannel.Command, Precedence.Routine, text);
            }

            if (any)
            {
                _state.Recount(now);
                _state.Apply();
            }

            for (int i = staff.Count - 1; i >= 0; i--)
            {
                RearStaffMember m = staff[i];
                if (!m.OnDuty(now)) continue;
                TradeRoster r = _state.Of(m.Trade);
                if (r == null) continue;
                bool green = m.Grade == 0;
                double coverage = green ? r.Coverage : 0;
                double learn = 60 * r.Efficiency * _state.MoraleLearning * (ins != null ? 1 + (ins.LearnRate - 1) * coverage : 1);
                double days = m.ExperienceDays;
                int before = m.Grade;
                if (_state.SetExperience(m, m.Experience + learn) && m.Grade > before)
                {
                    any = true;
                    Promote(m, r, now);
                }

                if (!green || acc == null) continue;
                double p = catalog.AccidentRate(days) / 24.0;
                if (p <= 0) continue;
                if (ins != null) p *= 1 - (1 - ins.AccidentFactor) * coverage;
                p *= 1 + acc.Hunger * Math.Max(0, 1 - r.Efficiency);
                p *= _state.MoraleAccidents;
                if (_state.Roll() >= p) continue;
                any = true;
                Accident(m, r, now, acc);
            }

            return any;
        }

        private void Promote(RearStaffMember m, TradeRoster r, long now)
        {
            ExperienceDefinition g = _state.Catalog.GradeOf(m.Grade);
            r.TotalPromotions++;
            _state.TotalPromotions++;
            _state.DayPromotions++;
            string text = "VETERANÍA: " + m.Name + ", " + r.Definition.Singular + ", PASA A " + (g != null ? g.Name : "TITULAR") + " CON "
                + Math.Floor(m.ExperienceDays) + " DÍAS EN EL OFICIO.";
            _state.Record(now, RearEntryKind.Promotion, text);
            Report(LogChannel.Command, g != null ? g.Precedence : Precedence.Routine, text);
        }

        private void Accident(RearStaffMember m, TradeRoster r, long now, ExperienceDefinition acc)
        {
            r.TotalAccidents++;
            _state.TotalAccidents++;
            _state.DayAccidents++;
            string text;
            if (_state.Roll() < acc.Severe)
            {
                _state.RemoveMember(m);
                r.TotalEvacuated++;
                _state.TotalEvacuated++;
                text = "ACCIDENTE DE SERVICIO EN " + r.Definition.Name + ": " + m.Name + ", BISOÑO, HERIDO DE GRAVEDAD Y EVACUADO FUERA DE LA BASE. BAJA EN LA PLANTILLA.";
            }
            else
            {
                int hours = acc.InjuryHoursMin + _state.RollInt(acc.InjuryHoursMax - acc.InjuryHoursMin + 1);
                m.InjuredUntil = now + hours * 60L;
                text = "ACCIDENTE DE SERVICIO EN " + r.Definition.Name + ": " + m.Name + ", BISOÑO, A ENFERMERÍA " + hours + " H. ALTA PREVISTA " + RearPersonnelState.When(m.InjuredUntil) + ".";
            }

            _state.Record(now, RearEntryKind.Accident, text);
            Report(LogChannel.Command, acc.Precedence, text);
        }

        /// <summary>Reparto de una comida: primero los oficios con prioridad, después el resto, a prorrata.</summary>
        private void Meal(long now, int meals)
        {
            IReadOnlyList<TradeRoster> rosters = _state.Rosters;
            double share = _state.Share;
            double total = 0, priority = 0;
            for (int i = 0; i < rosters.Count; i++)
            {
                _need[i] = _state.NeedOf(rosters[i]) / Math.Max(1, meals);
                _served[i] = 0;
                total += _need[i];
                if (rosters[i].Priority) priority += _need[i];
            }

            double available = _state.Stock;
            if (available >= total - 1e-9)
            {
                for (int i = 0; i < rosters.Count; i++) _served[i] = _need[i];
            }
            else
            {
                double f = priority > 1e-12 ? Math.Min(1, available / priority) : 0;
                double used = 0;
                for (int i = 0; i < rosters.Count; i++)
                {
                    if (!rosters[i].Priority) continue;
                    _served[i] = _need[i] * f;
                    used += _served[i];
                }

                double rest = total - priority;
                double left = Math.Max(0, available - used);
                double g = rest > 1e-12 ? Math.Min(1, left / rest) : 0;
                for (int i = 0; i < rosters.Count; i++)
                {
                    if (rosters[i].Priority) continue;
                    _served[i] = _need[i] * g;
                }
            }

            double served = 0;
            for (int i = 0; i < rosters.Count; i++) served += _served[i];
            if (served > 0 && _state.HasRations) served = _state.Economy.Base.Remove(_state.Rations, served);
            _state.DayConsumed += served;
            _state.TotalConsumed += served;
            _state.TotalMeals++;
            int hungry = 0;
            for (int i = 0; i < rosters.Count; i++)
            {
                TradeRoster r = rosters[i];
                r.DayRations += _served[i];
                double fed = _need[i] > 1e-12 ? _served[i] / _need[i] : 1;
                int before = r.State;
                if (r.Present > 0 && fed < 0.999) hungry += r.Present;
                if (!_state.PushMeal(r, share * fed, now) || r.Present == 0) continue;
                RationingDefinition s = _state.Catalog.RationStateOf(r.State);
                string text = r.Definition.Name + ": " + _state.StateName(r.State) + " (ANTES " + _state.StateName(before) + "), RENDIMIENTO "
                    + Math.Round((s != null ? s.Efficiency : 1) * 100) + " %.";
                _state.Record(now, RearEntryKind.Ration, text);
                Report(LogChannel.Command, r.State > before && s != null ? s.Precedence : Precedence.Routine, text);
            }

            double lacking = total - served;
            if (lacking <= 1e-6) return;
            _state.DayShort += lacking;
            _state.TotalShort += lacking;
            _state.TotalShortMeals++;
            string say = "COMIDA DE LAS " + RearPersonnelState.Clock((int)(now % 1440)) + ": FALTAN " + RearPersonnelState.Amount(lacking) + " RACIONES; " + hungry
                + " EFECTIVOS SIN RACIÓN COMPLETA. CÁMARA DE VÍVERES VACÍA.";
            _state.Record(now, RearEntryKind.Shortage, say);
            Report(LogChannel.Command, Precedence.Priority, say);
        }

        /// <summary>0600: retiradas por hambre, parte del día que cierra y cupo del día que empieza.</summary>
        private void Daily(long now, bool first)
        {
            Withdraw(now);
            _state.Recount(now);
            double consumed = _state.DayConsumed, lacking = _state.DayShort;
            int accidents = _state.DayAccidents, promotions = _state.DayPromotions;
            double field = _state.DayField;
            _state.ResetDay();
            int allotment = _state.Allotment;
            double accepted = allotment > 0 && _state.HasRations ? _state.Economy.Base.Add(_state.Rations, allotment) : 0;
            double lost = Math.Max(0, allotment - accepted);
            _state.DayReceived += accepted;
            _state.DayLost += lost;
            _state.TotalReceived += accepted;
            _state.TotalLost += lost;
            string cupo = "CUPO DE INTENDENCIA: " + RearPersonnelState.Amount(accepted) + " RACIONES RECIBIDAS"
                + (lost > 1e-6 ? ", " + RearPersonnelState.Amount(lost) + " PERDIDAS POR FALTA DE CÁMARA" : string.Empty) + ".";
            _state.Record(now, RearEntryKind.Allotment, cupo);
            if (lost > 1e-6) Report(LogChannel.Command, Precedence.Routine, cupo);
            if (first) return;

            var r = new RearReport
            {
                Day = now / 1440,
                Minute = now,
                Heads = _state.Heads,
                Training = _state.InTraining,
                Inbound = _state.Inbound,
                Consumed = consumed,
                Received = accepted,
                Lost = lost,
                Short = lacking,
                Stock = _state.Stock,
                Days = _state.DaysLeft,
                State = _state.OverallState,
                Accidents = accidents,
                Promotions = promotions,
                Injured = _state.InInfirmary,
                Field = field,
                Morale = _state.MoraleLevel,
            };
            for (int i = 0; i < r.Grades.Length; i++) r.Grades[i] = _state.HeadsOfGrade(i);
            var sb = new StringBuilder("PARTE DE PERSONAL DE RETAGUARDIA ").Append(RearPersonnelState.When(now)).Append(": ").Append(r.Heads).Append(" EFECTIVOS EN LA BASE");
            if (r.Training > 0) sb.Append(" (").Append(r.Training).Append(" EN INSTRUCCIÓN)");
            if (r.Inbound > 0) sb.Append(", ").Append(r.Inbound).Append(" EN CAMINO");
            sb.Append(". RACIONES EN 24 H: ").Append(RearPersonnelState.Amount(consumed)).Append(" CONSUMIDAS");
            if (field > 1e-6) sb.Append(" (").Append(RearPersonnelState.Amount(field)).Append(" EN RANCHO CALIENTE AL FRENTE)");
            if (lacking > 1e-6) sb.Append(", FALTARON ").Append(RearPersonnelState.Amount(lacking));
            sb.Append(". CUPO DE HOY: ").Append(RearPersonnelState.Amount(accepted)).Append(" RECIBIDAS");
            if (lost > 1e-6) sb.Append(" Y ").Append(RearPersonnelState.Amount(lost)).Append(" PERDIDAS POR FALTA DE CÁMARA");
            sb.Append(". EXISTENCIAS ").Append(RearPersonnelState.Amount(r.Stock)).Append(": ").Append(RearPersonnelState.Days(r.Days)).Append(" A ")
                .Append(RearPersonnelState.Amount(_state.DailyNeed)).Append(" DIARIAS");
            if (_state.RationOrder > 0) sb.Append(" CON ").Append(_state.OrderName(_state.RationOrder));
            sb.Append(". ESTADO DE RACIÓN: ").Append(_state.StateName(r.State)).Append(". PLANTILLAS:");
            for (int i = 0; i < _state.Rosters.Count; i++)
            {
                TradeRoster t = _state.Rosters[i];
                sb.Append(i == 0 ? " " : ", ").Append(t.Definition.Abbr).Append(' ').Append(t.Present).Append('/').Append(t.Definition.Establishment);
            }

            sb.Append('.');
            if (_state.HasExperience)
            {
                sb.Append(" VETERANÍA:");
                for (int i = 0; i < r.Grades.Length; i++) sb.Append(i == 0 ? " " : ", ").Append(r.Grades[i]).Append(' ').Append(_state.GradeAbbr(i));
                sb.Append("; PERICIA ").Append(Math.Round(_state.OverallProficiency * 100)).Append(" %");
                if (accidents > 0) sb.Append("; ").Append(accidents).Append(accidents == 1 ? " ACCIDENTE DE SERVICIO" : " ACCIDENTES DE SERVICIO");
                if (r.Injured > 0) sb.Append("; ").Append(r.Injured).Append(" EN ENFERMERÍA");
                if (promotions > 0) sb.Append("; ").Append(promotions).Append(promotions == 1 ? " ASCENSO" : " ASCENSOS");
                sb.Append('.');
            }

            MoraleDefinition morale = _state.MoraleEffects;
            if (morale != null && _state.Catalog.HasMorale) sb.Append(" MORAL DE LA RETAGUARDIA: ").Append(morale.Name).Append('.');
            r.Text = sb.ToString();
            _state.AddReport(r);
            _state.Record(now, RearEntryKind.Report, r.Text);
            RationingDefinition state = _state.Catalog.RationStateOf(r.State);
            Report(LogChannel.Command, r.Short > 1e-6 || r.Days < 1 ? Precedence.Priority : state != null ? state.Precedence : Precedence.Routine, r.Text);
        }

        private void Withdraw(long now)
        {
            int hours = _state.Commissary.WithdrawHours;
            if (hours <= 0) return;
            for (int i = 0; i < _state.Rosters.Count; i++)
            {
                TradeRoster r = _state.Rosters[i];
                if (r.HungrySince < 0 || now - r.HungrySince < hours * 60L || r.Present == 0) continue;
                RearStaffMember m = _state.Newest(r.Trade, false, now);
                if (m == null) continue;
                _state.RemoveMember(m);
                r.TotalWithdrawn++;
                _state.TotalWithdrawn++;
                string text = "EL ALTO MANDO RETIRA A " + m.Name + ", " + r.Definition.Singular + ": " + hours + " H SIN RACIÓN EN " + r.Definition.Name + ".";
                _state.Record(now, RearEntryKind.Withdrawal, text);
                Report(LogChannel.Command, Precedence.Priority, text);
            }
        }

        private void Low(long now)
        {
            double days = _state.DaysLeft;
            if (!_state.LowWarned && days < 1)
            {
                _state.LowWarned = true;
                string text = "RACIONES PARA MENOS DE 24 H: " + RearPersonnelState.Amount(_state.Stock) + " EN LA CÁMARA PARA UN CONSUMO DE " + RearPersonnelState.Amount(_state.DailyNeed)
                    + " DIARIAS. CUPO DEL ALTO MANDO A LAS " + RearPersonnelState.Clock(_state.Commissary.AllotmentMinute) + ": " + _state.Allotment + ".";
                _state.Record(now, RearEntryKind.Shortage, text);
                Report(LogChannel.Command, Precedence.Priority, text);
            }
            else if (_state.LowWarned && days >= 1.5)
            {
                _state.LowWarned = false;
            }
        }
    }
}
