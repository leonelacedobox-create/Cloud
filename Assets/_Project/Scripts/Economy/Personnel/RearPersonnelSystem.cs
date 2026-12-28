using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Economy.Personnel
{
    /// <summary>
    /// Jefatura de personal de retaguardia (0.0.56). Cada minuto de campaña: incorporaciones que llegan,
    /// fin de las instrucciones de reconversión y, a sus horas, las comidas (reparto de raciones con prioridad
    /// por oficio y la orden de racionamiento en vigor) y, a las 0600, la retirada de quien lleva 48 h sin
    /// ración, el parte de personal y el cupo de intendencia del Alto Mando. Tras cada cambio recalcula
    /// rendimientos y efectos sobre las estadísticas. Va en la fase de entorno, antes de que producción,
    /// logística y frente lean sus estadísticas.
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
                for (int k = 0; k < r.Count; k++)
                {
                    RearStaffMember m = _state.NewMember(r.Trade, RearOrigin.Request, now);
                    _state.AddMember(m);
                    if (names.Length > 0) names.Append(", ");
                    names.Append(m.Name);
                }

                roster.TotalReceived += r.Count;
                _state.TotalArrivals += r.Count;
                string text = "INCORPORADOS " + RearPersonnelState.HeadsText(roster.Definition, r.Count) + " (PETICIÓN " + r.Number + "): " + names + ".";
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
            };
            var sb = new StringBuilder("PARTE DE PERSONAL DE RETAGUARDIA ").Append(RearPersonnelState.When(now)).Append(": ").Append(r.Heads).Append(" EFECTIVOS EN LA BASE");
            if (r.Training > 0) sb.Append(" (").Append(r.Training).Append(" EN INSTRUCCIÓN)");
            if (r.Inbound > 0) sb.Append(", ").Append(r.Inbound).Append(" EN CAMINO");
            sb.Append(". RACIONES EN 24 H: ").Append(RearPersonnelState.Amount(consumed)).Append(" CONSUMIDAS");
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
