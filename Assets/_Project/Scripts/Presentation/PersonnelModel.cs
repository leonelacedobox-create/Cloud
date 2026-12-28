using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy.Personnel;

namespace Retaguardia.Presentation
{
    /// <summary>Un oficio de retaguardia en la pestaña PERSONAL.</summary>
    public sealed class PersonnelTradeRow
    {
        public RearTrade Trade { get; internal set; }

        public string Name { get; internal set; } = string.Empty;

        public string Abbr { get; internal set; } = string.Empty;

        /// <summary>"6/6 · TOPE 12".</summary>
        public string Strength { get; internal set; } = string.Empty;

        /// <summary>"1 EN INSTRUCCIÓN · 2 EN CAMINO" (vacío si nada).</summary>
        public string Movement { get; internal set; } = string.Empty;

        /// <summary>Efectivos sobre el tope (0–1).</summary>
        public double Fill { get; internal set; }

        /// <summary>Plantilla sobre el tope (0–1): marca de la barra.</summary>
        public double Mark { get; internal set; }

        /// <summary>0 en plantilla y comiendo, 1 por debajo de plantilla o con ración recortada, 2 a media plantilla o sin ración.</summary>
        public int Level { get; internal set; }

        /// <summary>"1.25 RACIONES POR CABEZA · 7.5 AL DÍA · RACIÓN COMPLETA, RENDIMIENTO 100 %".</summary>
        public string RationText { get; internal set; } = string.Empty;

        /// <summary>"CADENCIA MANUAL −12% · CADENCIA DE PRENSA −8%" o "EFECTOS NEUTROS: PLANTILLA JUSTA".</summary>
        public string EffectsText { get; internal set; } = string.Empty;

        /// <summary>Rango de efectos: sin nadie y al tope.</summary>
        public string RangeText { get; internal set; } = string.Empty;

        public string Description { get; internal set; } = string.Empty;

        public bool Priority { get; internal set; }

        public string PriorityLabel { get; internal set; } = string.Empty;

        public bool CanRequest { get; internal set; }

        /// <summary>"PEDIR 1 (LLEGA EN 24 H)" o el motivo por el que no se puede.</summary>
        public string RequestText { get; internal set; } = string.Empty;

        public bool CanDischarge { get; internal set; }

        /// <summary>Hay alguien en servicio para ceder a otro oficio.</summary>
        public bool CanGive { get; internal set; }

        /// <summary>Puede recibir un reconvertido (no está al tope).</summary>
        public bool CanTake { get; internal set; }

        public int RetrainHours { get; internal set; }
    }

    /// <summary>Un efectivo en la filiación de retaguardia.</summary>
    public sealed class PersonnelStaffRow
    {
        public int Serial { get; internal set; }

        /// <summary>"0012 ANTONIO GARCÍA".</summary>
        public string Name { get; internal set; } = string.Empty;

        public string Trade { get; internal set; } = string.Empty;

        /// <summary>"EN SERVICIO · 45 DÍAS EN EL OFICIO" o "EN INSTRUCCIÓN HASTA D+3 12:00".</summary>
        public string Situation { get; internal set; } = string.Empty;

        public bool Training { get; internal set; }
    }

    /// <summary>Una petición en curso ante el Alto Mando.</summary>
    public sealed class PersonnelRequestRow
    {
        public int Number { get; internal set; }

        /// <summary>"PETICIÓN 3 · 2 CONDUCTORES · LLEGAN D+2 18:00 (EN 9 H)".</summary>
        public string Text { get; internal set; } = string.Empty;
    }

    /// <summary>Orden de racionamiento elegible.</summary>
    public sealed class PersonnelOrderRow
    {
        public int Level { get; internal set; }

        public string Name { get; internal set; } = string.Empty;

        public string Description { get; internal set; } = string.Empty;

        public bool Active { get; internal set; }
    }

    /// <summary>
    /// Modelo de la pestaña PERSONAL (0.0.56): cámara de víveres (existencias, días, cupo y consumo), orden de
    /// racionamiento, estado de ración, plantillas por oficio con sus efectos y acciones, peticiones en curso,
    /// filiación, último parte y diario. Solo lee <see cref="RearPersonnelState"/>; las órdenes se encolan con
    /// los métodos estáticos.
    /// </summary>
    public sealed class PersonnelModel
    {
        public const int MaxStaffRows = 80;
        public const int MaxJournalRows = 14;

        private readonly List<PersonnelTradeRow> _trades = new List<PersonnelTradeRow>();
        private readonly List<PersonnelStaffRow> _staff = new List<PersonnelStaffRow>();
        private readonly List<PersonnelRequestRow> _requests = new List<PersonnelRequestRow>();
        private readonly List<PersonnelOrderRow> _orders = new List<PersonnelOrderRow>();
        private readonly List<string> _journal = new List<string>();
        private readonly List<string> _history = new List<string>();

        public bool Visible { get; private set; }

        /// <summary>"30 EFECTIVOS EN LA BASE · 2 EN INSTRUCCIÓN · 1 EN CAMINO".</summary>
        public string Summary { get; private set; } = string.Empty;

        /// <summary>"RACIONES 126 · 3.6 DÍAS".</summary>
        public string StockText { get; private set; } = string.Empty;

        /// <summary>Días de raciones sobre 7 (0–1).</summary>
        public double StockFill { get; private set; }

        /// <summary>0 holgado, 1 menos de 2 días, 2 menos de 1 día.</summary>
        public int StockLevel { get; private set; }

        /// <summary>"CONSUMO 34.5 DIARIAS · CUPO 40 A LAS 0600 · BALANCE +5.5".</summary>
        public string BalanceText { get; private set; } = string.Empty;

        /// <summary>"ESTADO DE RACIÓN: RACIÓN COMPLETA (MEDIA 100 % DE LAS TRES ÚLTIMAS COMIDAS)".</summary>
        public string StateText { get; private set; } = string.Empty;

        public int StateLevel { get; private set; }

        /// <summary>"INCORPORACIONES DISPONIBLES HOY: 3 DE 4".</summary>
        public string QuotaText { get; private set; } = string.Empty;

        /// <summary>"PRÓXIMA COMIDA 1300 · 11.5 RACIONES".</summary>
        public string NextMealText { get; private set; } = string.Empty;

        public string ReportTitle { get; private set; } = string.Empty;

        public string ReportText { get; private set; } = string.Empty;

        public string Totals { get; private set; } = string.Empty;

        public int OrderLevel { get; private set; }

        public IReadOnlyList<PersonnelTradeRow> Trades => _trades;

        public IReadOnlyList<PersonnelStaffRow> Staff => _staff;

        public IReadOnlyList<PersonnelRequestRow> Requests => _requests;

        public IReadOnlyList<PersonnelOrderRow> Orders => _orders;

        public IReadOnlyList<string> Journal => _journal;

        public IReadOnlyList<string> History => _history;

        public string Shape() => Visible + ":" + _trades.Count + ":" + _staff.Count + ":" + _requests.Count + ":" + _orders.Count + ":" + _journal.Count + ":" + _history.Count;

        public void Refresh(GameManager game)
        {
            RearPersonnelState s;
            if (game == null || !game.Context.Services.TryGet(out s) || !s.Configured)
            {
                Visible = false;
                _trades.Clear();
                _staff.Clear();
                _requests.Clear();
                _orders.Clear();
                _journal.Clear();
                _history.Clear();
                return;
            }

            Visible = true;
            long now = Math.Max(0, s.Now);
            int inbound = s.Inbound, training = s.InTraining;
            Summary = s.Heads + " EFECTIVOS EN LA BASE" + (training > 0 ? " · " + training + " EN INSTRUCCIÓN" : string.Empty) + (inbound > 0 ? " · " + inbound + " EN CAMINO" : string.Empty);
            double days = s.DaysLeft;
            StockText = "RACIONES " + RearPersonnelState.Amount(s.Stock) + " · " + RearPersonnelState.Days(days);
            StockFill = double.IsInfinity(days) ? 1 : Math.Max(0, Math.Min(1, days / 7));
            StockLevel = days < 1 ? 2 : days < 2 ? 1 : 0;
            double balance = s.DailyBalance;
            BalanceText = "CONSUMO " + RearPersonnelState.Amount(s.DailyNeed) + " DIARIAS · CUPO " + s.Allotment + " A LAS " + RearPersonnelState.Clock(s.Commissary.AllotmentMinute)
                + " · BALANCE " + (balance >= 0 ? "+" : "−") + RearPersonnelState.Amount(Math.Abs(balance)) + " AL DÍA";
            StateLevel = s.OverallState;
            StateText = "ESTADO DE RACIÓN: " + s.StateName(StateLevel) + " (MEDIA " + Math.Round(s.OverallFraction * 100).ToString(CultureInfo.InvariantCulture)
                + " % DE RACIÓN EN LAS TRES ÚLTIMAS COMIDAS)";
            int left = RearPersonnelActions.QuotaLeft(s);
            QuotaText = "INCORPORACIONES QUE ATIENDE HOY EL ALTO MANDO: " + left + " DE " + s.Commissary.Quota;
            NextMealText = NextMeal(s, now);
            OrderLevel = s.RationOrder;

            _orders.Clear();
            for (int i = 0; i < 3; i++)
            {
                RationingDefinition d = s.Catalog.RationOrderOf(i);
                if (d == null) continue;
                _orders.Add(new PersonnelOrderRow { Level = i, Name = d.Name, Description = d.Description, Active = i == s.RationOrder });
            }

            _trades.Clear();
            for (int i = 0; i < s.Rosters.Count; i++) _trades.Add(TradeRow(s, s.Rosters[i]));

            _requests.Clear();
            for (int i = 0; i < s.Requests.Count; i++)
            {
                RearRequest q = s.Requests[i];
                TradeRoster r = s.Of(q.Trade);
                _requests.Add(new PersonnelRequestRow
                {
                    Number = q.Number,
                    Text = "PETICIÓN " + q.Number + " · " + (r != null ? RearPersonnelState.HeadsText(r.Definition, q.Count) : q.Count.ToString(CultureInfo.InvariantCulture))
                        + " · LLEGAN " + RearPersonnelState.When(q.ArrivesAt) + " (EN " + Hours(q.ArrivesAt - now) + ")",
                });
            }

            _staff.Clear();
            for (int t = 0; t < s.Rosters.Count; t++)
            {
                TradeRoster r = s.Rosters[t];
                for (int i = 0; i < s.Staff.Count && _staff.Count < MaxStaffRows; i++)
                {
                    RearStaffMember m = s.Staff[i];
                    if (m.Trade != r.Trade) continue;
                    bool tr = m.InTraining(now);
                    _staff.Add(new PersonnelStaffRow
                    {
                        Serial = m.Serial,
                        Name = m.Serial.ToString("0000", CultureInfo.InvariantCulture) + " " + m.Name,
                        Trade = r.Definition.Singular,
                        Training = tr,
                        Situation = tr
                            ? "EN INSTRUCCIÓN HASTA " + RearPersonnelState.When(m.TrainingUntil)
                            : "EN SERVICIO · " + s.DaysInTrade(m) + (s.DaysInTrade(m) == 1 ? " DÍA" : " DÍAS") + " EN EL OFICIO · " + s.OriginName(m.Origin),
                    });
                }
            }

            _journal.Clear();
            for (int i = 0; i < s.Journal.Count && i < MaxJournalRows; i++) _journal.Add(RearPersonnelState.When(s.Journal[i].Minute) + "  " + s.Journal[i].Text);

            _history.Clear();
            if (s.Reports.Count > 0)
            {
                RearReport last = s.Reports[0];
                ReportTitle = "PARTE DE PERSONAL " + RearPersonnelState.When(last.Minute);
                ReportText = last.Text;
                for (int i = 1; i < s.Reports.Count; i++)
                {
                    RearReport r = s.Reports[i];
                    _history.Add(RearPersonnelState.When(r.Minute) + "  " + r.Heads + " EFECTIVOS · " + RearPersonnelState.Amount(r.Consumed) + " CONSUMIDAS · "
                        + RearPersonnelState.Amount(r.Received) + " RECIBIDAS" + (r.Short > 1e-6 ? " · FALTARON " + RearPersonnelState.Amount(r.Short) : string.Empty)
                        + " · " + s.StateName(r.State));
                }
            }
            else
            {
                ReportTitle = "PARTE DE PERSONAL";
                ReportText = "PRIMER PARTE A LAS " + RearPersonnelState.Clock(s.Commissary.AllotmentMinute) + ".";
            }

            Totals = "TOTALES: " + RearPersonnelState.Amount(s.TotalConsumed) + " RACIONES CONSUMIDAS, " + RearPersonnelState.Amount(s.TotalReceived) + " RECIBIDAS"
                + (s.TotalLost > 1e-6 ? ", " + RearPersonnelState.Amount(s.TotalLost) + " PERDIDAS" : string.Empty)
                + (s.TotalShortMeals > 0 ? "; " + s.TotalShortMeals + " COMIDAS INCOMPLETAS (" + RearPersonnelState.Amount(s.TotalShort) + " RACIONES)" : string.Empty)
                + ". " + s.TotalArrivals + " INCORPORADOS, " + s.TotalDischarges + " BAJAS, " + s.TotalRetrained + " RECONVERSIONES, " + s.TotalWithdrawn + " RETIRADOS POR EL ALTO MANDO.";
        }

        private static PersonnelTradeRow TradeRow(RearPersonnelState s, TradeRoster r)
        {
            TradeDefinition d = r.Definition;
            var row = new PersonnelTradeRow
            {
                Trade = r.Trade,
                Name = d.Name,
                Abbr = d.Abbr,
                Strength = r.Present + "/" + d.Establishment + " · TOPE " + d.Max,
                Fill = d.Max > 0 ? Math.Min(1, (double)r.Present / d.Max) : 0,
                Mark = d.Max > 0 ? Math.Min(1, (double)d.Establishment / d.Max) : 0,
                Description = d.Description,
                Priority = r.Priority,
                PriorityLabel = r.Priority ? "QUITAR PRIORIDAD" : "PRIORIDAD EN RACIONES",
                RetrainHours = d.RetrainHours,
            };
            var mv = new StringBuilder();
            if (r.Training > 0) mv.Append(r.Training).Append(" EN INSTRUCCIÓN");
            if (r.Inbound > 0) mv.Append(mv.Length > 0 ? " · " : string.Empty).Append(r.Inbound).Append(" EN CAMINO");
            row.Movement = mv.ToString();
            row.Level = r.OnDuty * 2 <= d.Establishment || r.State >= 3 ? 2 : r.OnDuty < d.Establishment || r.State >= 1 ? 1 : 0;
            RationingDefinition st = s.Catalog.RationStateOf(r.State);
            row.RationText = d.Rations.ToString("0.##", CultureInfo.InvariantCulture) + " RACIONES POR CABEZA · " + RearPersonnelState.Amount(s.NeedOf(r)) + " AL DÍA · "
                + (st != null ? st.Name : "—") + ", RENDIMIENTO " + Math.Round(r.Efficiency * 100).ToString(CultureInfo.InvariantCulture) + " %";
            row.EffectsText = Effects(d, r.Values, "EFECTOS NEUTROS: PLANTILLA JUSTA Y RACIÓN COMPLETA");
            var zero = new double[d.Effects.Count];
            var max = new double[d.Effects.Count];
            for (int k = 0; k < d.Effects.Count; k++)
            {
                zero[k] = RearPersonnelState.EffectValue(d.Effects[k], d, 0);
                max[k] = RearPersonnelState.EffectValue(d.Effects[k], d, d.Max);
            }

            row.RangeText = "SIN NADIE: " + Effects(d, zero, "SIN EFECTO") + ". AL TOPE: " + Effects(d, max, "SIN EFECTO") + ".";
            RearResult can = RearPersonnelActions.CanRequest(s, r.Trade, 1);
            row.CanRequest = can == RearResult.Ok;
            row.RequestText = row.CanRequest ? "PEDIR 1 (LLEGA EN " + d.ArrivalHours + " H)" : "PEDIR: " + RearPersonnelActions.Describe(can);
            row.CanDischarge = RearPersonnelActions.CanDischarge(s, r.Trade) == RearResult.Ok;
            row.CanGive = r.OnDuty > 0;
            row.CanTake = r.Present + r.Inbound < d.Max;
            return row;
        }

        private static string Effects(TradeDefinition d, double[] values, string none)
        {
            var sb = new StringBuilder();
            for (int k = 0; k < d.Effects.Count && k < values.Length; k++)
            {
                TradeEffect e = d.Effects[k];
                if (RearPersonnelState.IsNeutral(e, values[k])) continue;
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(StatLabels.DescribeEffect(RearPersonnelState.ModifierOf(e, values[k])));
            }

            return sb.Length > 0 ? sb.ToString() : none;
        }

        private static string NextMeal(RearPersonnelState s, long now)
        {
            IReadOnlyList<int> meals = s.Commissary.Meals;
            if (meals.Count == 0) return string.Empty;
            int mod = (int)(now % 1440);
            int next = meals[0];
            for (int i = 0; i < meals.Count; i++)
            {
                if (meals[i] <= mod) continue;
                next = meals[i];
                break;
            }

            return "PRÓXIMA COMIDA " + RearPersonnelState.Clock(next) + " · " + RearPersonnelState.Amount(s.DailyNeed / meals.Count) + " RACIONES";
        }

        private static string Hours(long minutes)
        {
            minutes = Math.Max(0, minutes);
            if (minutes < 60) return minutes.ToString(CultureInfo.InvariantCulture) + " MIN";
            return (minutes / 60).ToString(CultureInfo.InvariantCulture) + " H";
        }

        // ---------------------------------------------------------------- Órdenes

        public static RequestRearStaffCommand Request(GameManager game, PersonnelTradeRow row)
        {
            if (game == null || row == null) return null;
            var cmd = new RequestRearStaffCommand(row.Trade, 1);
            game.Enqueue(cmd);
            return cmd;
        }

        public static DischargeRearStaffCommand Discharge(GameManager game, PersonnelTradeRow row)
        {
            if (game == null || row == null) return null;
            var cmd = new DischargeRearStaffCommand(row.Trade);
            game.Enqueue(cmd);
            return cmd;
        }

        public static RetrainRearStaffCommand Retrain(GameManager game, RearTrade from, RearTrade to)
        {
            if (game == null) return null;
            var cmd = new RetrainRearStaffCommand(from, to);
            game.Enqueue(cmd);
            return cmd;
        }

        public static SetRationPriorityCommand TogglePriority(GameManager game, PersonnelTradeRow row)
        {
            if (game == null || row == null) return null;
            var cmd = new SetRationPriorityCommand(row.Trade, !row.Priority);
            game.Enqueue(cmd);
            return cmd;
        }

        public static SetRationOrderCommand SetOrder(GameManager game, int level)
        {
            if (game == null) return null;
            var cmd = new SetRationOrderCommand(level);
            game.Enqueue(cmd);
            return cmd;
        }

        public static CancelRearRequestCommand Cancel(GameManager game, PersonnelRequestRow row)
        {
            if (game == null || row == null) return null;
            var cmd = new CancelRearRequestCommand(row.Number);
            game.Enqueue(cmd);
            return cmd;
        }
    }
}
