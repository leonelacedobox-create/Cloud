using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Data;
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

        /// <summary>Efectivos por grado de veteranía (bisoños … decanos), 0.0.57.</summary>
        public int[] Grades { get; } = new int[4];

        /// <summary>"2 BIS · 4 TIT · 0 VET · 0 DEC · PERICIA 94 %" (vacío sin veteranía).</summary>
        public string VeteranText { get; internal set; } = string.Empty;

        /// <summary>Pericia del oficio sobre 1 (todos titulares).</summary>
        public double Proficiency { get; internal set; } = 1;

        /// <summary>"RENDIMIENTO DE PRENSA MANUAL −5% · DESGASTE DE MAQUINARIA +12%" o "PERICIA NEUTRA: TODOS TITULARES".</summary>
        public string ProficiencyText { get; internal set; } = string.Empty;

        /// <summary>Pericia con todos bisoños y con todos decanos.</summary>
        public string ProficiencyRange { get; internal set; } = string.Empty;

        /// <summary>"PRÓXIMO ASCENSO: 0031 JUAN PÉREZ A TITULAR EN 3 DÍAS".</summary>
        public string NextPromotion { get; internal set; } = string.Empty;

        public bool HasExperience { get; internal set; }

        public bool Instruction { get; internal set; }

        /// <summary>"INSTRUCCIÓN INTENSIVA" o "FIN DE LA INSTRUCCIÓN".</summary>
        public string InstructionLabel { get; internal set; } = string.Empty;

        /// <summary>"INSTRUCCIÓN EN CURSO: 2 BISOÑOS, 4 INSTRUCTORES (COBERTURA 100 %)" o la orden sin efecto.</summary>
        public string InstructionText { get; internal set; } = string.Empty;

        public bool CanRequestSeasoned { get; internal set; }

        /// <summary>"PEDIR TITULAR (48 H, 2 DE CUPO)" o el motivo por el que no se puede.</summary>
        public string SeasonedText { get; internal set; } = string.Empty;

        /// <summary>Accidentes, evacuados y ascensos del oficio en la campaña.</summary>
        public string ServiceText { get; internal set; } = string.Empty;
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

        /// <summary>En enfermería por accidente de servicio (0.0.57).</summary>
        public bool Injured { get; internal set; }

        /// <summary>Escalón de veteranía (0 bisoño … 3 decano).</summary>
        public int Grade { get; internal set; } = 1;

        /// <summary>"BISOÑO · 3.5 DÍAS · TITULAR EN 3.5" (vacío sin veteranía).</summary>
        public string GradeText { get; internal set; } = string.Empty;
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
    /// filiación, último parte y diario. Desde la 0.0.57, veteranía por oficio (grados, pericia y sus efectos,
    /// próximo ascenso), instrucción intensiva, traslado de titulares, enfermería y accidentes de servicio.
    /// Solo lee <see cref="RearPersonnelState"/>; las órdenes se encolan con los métodos estáticos.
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
        private readonly RefreshGate _gate = new RefreshGate();
        private string _shapeText, _shapeMorale;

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

        /// <summary>Hay grados de veteranía en el catálogo (0.0.57).</summary>
        public bool HasExperience { get; private set; }

        /// <summary>"VETERANÍA: 4 BISOÑOS · 26 TITULARES · 2 VETERANOS · 0 DECANOS · PERICIA MEDIA 101 %".</summary>
        public string VeteranSummary { get; private set; } = string.Empty;

        /// <summary>"ACCIDENTES DE SERVICIO: 3 (1 EVACUADO) · 1 EN ENFERMERÍA · 5 ASCENSOS".</summary>
        public string ServiceSummary { get; private set; } = string.Empty;

        /// <summary>0 sin incidencias, 1 con bisoños o heridos, 2 con evacuados en las últimas 24 h.</summary>
        public int ServiceLevel { get; private set; }

        /// <summary>Efectivos por grado de veteranía en toda la base.</summary>
        public int[] Grades { get; } = new int[4];

        public IReadOnlyList<PersonnelTradeRow> Trades => _trades;

        public IReadOnlyList<PersonnelStaffRow> Staff => _staff;

        public IReadOnlyList<PersonnelRequestRow> Requests => _requests;

        public IReadOnlyList<PersonnelOrderRow> Orders => _orders;

        public IReadOnlyList<string> Journal => _journal;

        public IReadOnlyList<string> History => _history;

        /// <summary>Panel MORAL OPERATIVA (0.0.58), refrescado con la pestaña.</summary>
        public MoraleModel Morale { get; } = new MoraleModel();

        /// <summary>Forma de la pestaña para la vista; se guarda hasta que el panel o la moral recomponen (0.0.80).</summary>
        public string Shape()
        {
            string morale = Morale.Shape();
            if (_shapeText != null && ReferenceEquals(morale, _shapeMorale)) return _shapeText;
            _shapeMorale = morale;
            return _shapeText = Visible + ":" + _trades.Count + ":" + _staff.Count + ":" + _requests.Count + ":" + _orders.Count + ":" + _journal.Count + ":" + _history.Count + ":" + morale;
        }

        public void Refresh(GameManager game)
        {
            Morale.Refresh(game);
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
                _gate.Reset();
                _shapeText = null;
                return;
            }

            // Puerta de refresco (0.0.80): el personal cambia en el minuto o por una orden; entre minutos, las
            // raciones de Base Central.
            _gate.Begin(game);
            _gate.Add(s.Revision);
            _gate.Watch(s.Economy != null ? s.Economy.Base : null);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();

            _shapeText = null;
            Visible = true;
            long now = Math.Max(0, s.Now);
            int inbound = s.Inbound, training = s.InTraining, injured = s.InInfirmary;
            Summary = s.Heads + " EFECTIVOS EN LA BASE" + (training > 0 ? " · " + training + " EN INSTRUCCIÓN" : string.Empty)
                + (injured > 0 ? " · " + injured + " EN ENFERMERÍA" : string.Empty) + (inbound > 0 ? " · " + inbound + " EN CAMINO" : string.Empty);
            HasExperience = s.HasExperience;
            var vet = new StringBuilder();
            for (int i = 0; i < Grades.Length; i++)
            {
                Grades[i] = s.HeadsOfGrade(i);
                if (!HasExperience) continue;
                vet.Append(i == 0 ? "VETERANÍA: " : " · ").Append(Grades[i]).Append(' ').Append(Grades[i] == 1 ? s.GradeName(i) : s.GradePlural(i));
            }

            VeteranSummary = HasExperience ? vet.Append(" · PERICIA MEDIA ").Append(Percent(s.OverallProficiency)).ToString() : string.Empty;
            ServiceSummary = HasExperience
                ? "ACCIDENTES DE SERVICIO: " + s.TotalAccidents + (s.TotalEvacuated > 0 ? " (" + s.TotalEvacuated + (s.TotalEvacuated == 1 ? " EVACUADO)" : " EVACUADOS)") : string.Empty)
                  + " · " + injured + " EN ENFERMERÍA · " + s.TotalPromotions + (s.TotalPromotions == 1 ? " ASCENSO" : " ASCENSOS") + " DE VETERANÍA"
                : string.Empty;
            ServiceLevel = !HasExperience ? 0 : s.DayAccidents > 0 || injured > 0 ? 2 : Grades[0] > 0 ? 1 : 0;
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
            for (int i = 0; i <= GameCatalog.ExtraRationOrder; i++)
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
                        + " · LLEGAN " + RearPersonnelState.When(q.ArrivesAt) + " (EN " + Hours(q.ArrivesAt - now) + ")"
                        + (HasExperience ? q.Seasoned ? " · TRASLADO DE TITULARES" : " · REEMPLAZO SIN EXPERIENCIA" : string.Empty),
                });
            }

            _staff.Clear();
            for (int t = 0; t < s.Rosters.Count; t++)
            {
                TradeRoster r = s.Rosters[t];
                _members.Clear();
                for (int i = 0; i < s.Staff.Count; i++) if (s.Staff[i].Trade == r.Trade) _members.Add(s.Staff[i]);
                _members.Sort(ByExperience);
                for (int i = 0; i < _members.Count && _staff.Count < MaxStaffRows; i++)
                {
                    RearStaffMember m = _members[i];
                    bool tr = m.InTraining(now), inj = !tr && m.Injured(now);
                    _staff.Add(new PersonnelStaffRow
                    {
                        Serial = m.Serial,
                        Name = m.Serial.ToString("0000", CultureInfo.InvariantCulture) + " " + m.Name,
                        Trade = r.Definition.Singular,
                        Training = tr,
                        Injured = inj,
                        Grade = m.Grade,
                        GradeText = HasExperience ? GradeText(s, m) : string.Empty,
                        Situation = tr
                            ? "EN INSTRUCCIÓN HASTA " + RearPersonnelState.When(m.TrainingUntil)
                            : inj
                                ? "EN ENFERMERÍA HASTA " + RearPersonnelState.When(m.InjuredUntil)
                                : "EN SERVICIO · " + s.DaysInTrade(m) + (s.DaysInTrade(m) == 1 ? " DÍA" : " DÍAS") + " EN EL OFICIO · " + s.OriginName(m.Origin),
                    });
                }
            }

            _members.Clear();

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
                + ". " + s.TotalArrivals + " INCORPORADOS, " + s.TotalDischarges + " BAJAS, " + s.TotalRetrained + " RECONVERSIONES, " + s.TotalWithdrawn + " RETIRADOS POR EL ALTO MANDO"
                + (HasExperience ? ", " + s.TotalAccidents + " ACCIDENTES DE SERVICIO, " + s.TotalEvacuated + " EVACUADOS, " + s.TotalPromotions + " ASCENSOS" : string.Empty) + ".";
        }

        private readonly List<RearStaffMember> _members = new List<RearStaffMember>();

        private static readonly Comparison<RearStaffMember> ByExperience = (a, b) =>
            a.Experience != b.Experience ? b.Experience.CompareTo(a.Experience) : a.Serial.CompareTo(b.Serial);

        private static string Percent(double v) => Math.Round(v * 100).ToString(CultureInfo.InvariantCulture) + " %";

        private static string Days1(double d) => (Math.Floor(d * 10) / 10).ToString("0.#", CultureInfo.InvariantCulture);

        private static string GradeText(RearPersonnelState s, RearStaffMember m)
        {
            string text = s.GradeName(m.Grade) + " · " + Days1(m.ExperienceDays) + " DÍAS DE OFICIO";
            double left = s.DaysToNextGrade(m);
            if (left >= 0) text += " · " + s.GradeName(m.Grade + 1) + " EN " + Days1(Math.Ceiling(left * 10) / 10) + " DÍAS";
            return text;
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
            if (r.Injured > 0) mv.Append(mv.Length > 0 ? " · " : string.Empty).Append(r.Injured).Append(" EN ENFERMERÍA");
            if (r.Inbound > 0) mv.Append(mv.Length > 0 ? " · " : string.Empty).Append(r.Inbound).Append(" EN CAMINO");
            row.Movement = mv.ToString();
            row.Level = r.OnDuty * 2 <= d.Establishment || r.State >= 3 ? 2 : r.OnDuty < d.Establishment || r.State >= 1 ? 1 : 0;
            RationingDefinition st = s.Catalog.RationStateOf(r.State);
            row.RationText = d.Rations.ToString("0.##", CultureInfo.InvariantCulture) + " RACIONES POR CABEZA · " + RearPersonnelState.Amount(s.NeedOf(r)) + " AL DÍA · "
                + (st != null ? st.Name : "—") + ", RENDIMIENTO " + Math.Round(r.Efficiency * 100).ToString(CultureInfo.InvariantCulture) + " %";
            row.EffectsText = Effects(d.Effects, r.Values, "EFECTOS NEUTROS: PLANTILLA JUSTA Y RACIÓN COMPLETA");
            var zero = new double[d.Effects.Count];
            var max = new double[d.Effects.Count];
            for (int k = 0; k < d.Effects.Count; k++)
            {
                zero[k] = RearPersonnelState.EffectValue(d.Effects[k], d, 0);
                max[k] = RearPersonnelState.EffectValue(d.Effects[k], d, d.Max);
            }

            row.RangeText = "SIN NADIE: " + Effects(d.Effects, zero, "SIN EFECTO") + ". AL TOPE: " + Effects(d.Effects, max, "SIN EFECTO") + ".";
            RearResult can = RearPersonnelActions.CanRequest(s, r.Trade, 1);
            row.CanRequest = can == RearResult.Ok;
            row.RequestText = row.CanRequest ? "PEDIR 1 (LLEGA EN " + d.ArrivalHours + " H)" : "PEDIR: " + RearPersonnelActions.Describe(can);
            row.CanDischarge = RearPersonnelActions.CanDischarge(s, r.Trade) == RearResult.Ok;
            row.CanGive = r.OnDuty > 0;
            row.CanTake = r.Present + r.Inbound < d.Max;
            Veterancy(s, r, row);
            return row;
        }

        /// <summary>Grados, pericia, instrucción, traslados y servicio del oficio (0.0.57).</summary>
        private static void Veterancy(RearPersonnelState s, TradeRoster r, PersonnelTradeRow row)
        {
            TradeDefinition d = r.Definition;
            row.HasExperience = s.HasExperience;
            for (int i = 0; i < row.Grades.Length; i++) row.Grades[i] = r.Grades[i];
            row.Proficiency = r.Proficiency;
            row.Instruction = r.Instruction;
            if (!s.HasExperience) return;
            var vet = new StringBuilder();
            for (int i = 0; i < row.Grades.Length; i++) vet.Append(i == 0 ? string.Empty : " · ").Append(row.Grades[i]).Append(' ').Append(s.GradeAbbr(i));
            row.VeteranText = vet.Append(" · PERICIA ").Append(Percent(r.Proficiency)).ToString();
            row.ProficiencyText = Effects(d.Proficiency, r.ProficiencyValues, "PERICIA NEUTRA: TODOS TITULARES");
            double min = s.MinGradeEfficiency, max = s.MaxGradeEfficiency;
            var low = new double[d.Proficiency.Count];
            var high = new double[d.Proficiency.Count];
            for (int k = 0; k < d.Proficiency.Count; k++)
            {
                low[k] = RearPersonnelState.ProficiencyValue(d.Proficiency[k], min, min, max);
                high[k] = RearPersonnelState.ProficiencyValue(d.Proficiency[k], max, min, max);
            }

            row.ProficiencyRange = d.Proficiency.Count > 0
                ? "TODOS " + s.GradePlural(0) + ": " + Effects(d.Proficiency, low, "SIN EFECTO") + ". TODOS " + s.GradePlural(3) + ": " + Effects(d.Proficiency, high, "SIN EFECTO") + "."
                : string.Empty;

            RearStaffMember next = null;
            double best = double.MaxValue;
            long now = Math.Max(0, s.Now);
            for (int i = 0; i < s.Staff.Count; i++)
            {
                RearStaffMember m = s.Staff[i];
                if (m.Trade != r.Trade || !m.OnDuty(now)) continue;
                double left = s.DaysToNextGrade(m);
                if (left < 0 || left >= best) continue;
                best = left;
                next = m;
            }

            row.NextPromotion = next != null
                ? "PRÓXIMO ASCENSO: " + next.Name + " A " + s.GradeName(next.Grade + 1) + " EN " + Days1(Math.Ceiling(best * 10) / 10) + " DÍAS DE SERVICIO"
                : "SIN ASCENSOS PENDIENTES EN SU PUESTO";

            ExperienceDefinition ins = s.Catalog.Instruction;
            row.InstructionLabel = r.Instruction ? "FIN DE LA INSTRUCCIÓN" : ins != null ? ins.Name : "INSTRUCCIÓN INTENSIVA";
            if (!r.Instruction) row.InstructionText = string.Empty;
            else if (r.Instructing)
                row.InstructionText = "INSTRUCCIÓN EN CURSO: " + r.Greens + (r.Greens == 1 ? " BISOÑO, " : " BISOÑOS, ") + Math.Min(r.Tutors, s.TutorsNeeded(r.Greens))
                    + " INSTRUCTORES (COBERTURA " + Percent(r.Coverage) + ")";
            else row.InstructionText = r.Greens == 0 ? "INSTRUCCIÓN ORDENADA: SIN BISOÑOS EN SU PUESTO" : "INSTRUCCIÓN ORDENADA: SIN TITULARES QUE INSTRUYAN";

            ExperienceDefinition service = s.Catalog.Service;
            RearResult can = RearPersonnelActions.CanRequest(s, r.Trade, 1, true);
            row.CanRequestSeasoned = can == RearResult.Ok;
            row.SeasonedText = row.CanRequestSeasoned
                ? "PEDIR TITULAR (" + RearPersonnelActions.ArrivalHours(s, r, true) + " H, " + RearPersonnelActions.QuotaCost(s, 1, true) + " DE CUPO)"
                : "TITULAR: " + RearPersonnelActions.Describe(can);
            if (service == null) row.CanRequestSeasoned = false;
            row.ServiceText = r.TotalAccidents + (r.TotalAccidents == 1 ? " ACCIDENTE" : " ACCIDENTES") + (r.TotalEvacuated > 0 ? " (" + r.TotalEvacuated + " EVACUADOS)" : string.Empty)
                + " · " + r.TotalPromotions + (r.TotalPromotions == 1 ? " ASCENSO" : " ASCENSOS");
        }

        private static string Effects(IReadOnlyList<TradeEffect> effects, double[] values, string none)
        {
            var sb = new StringBuilder();
            for (int k = 0; k < effects.Count && k < values.Length; k++)
            {
                TradeEffect e = effects[k];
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

        /// <summary>Pide un titular trasladado de otra unidad (0.0.57).</summary>
        public static RequestRearStaffCommand RequestSeasoned(GameManager game, PersonnelTradeRow row)
        {
            if (game == null || row == null) return null;
            var cmd = new RequestRearStaffCommand(row.Trade, 1, true);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Ordena o retira la instrucción intensiva de los bisoños del oficio (0.0.57).</summary>
        public static SetTradeInstructionCommand ToggleInstruction(GameManager game, PersonnelTradeRow row)
        {
            if (game == null || row == null) return null;
            var cmd = new SetTradeInstructionCommand(row.Trade, !row.Instruction);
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
