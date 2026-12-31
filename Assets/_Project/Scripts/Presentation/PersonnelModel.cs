using System;
using System.Collections.Generic;
using Retaguardia.Core;
using Retaguardia.Core.Text;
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

        // Oficio y grados con que se compusieron los rangos, que solo dependen de ellos (0.0.89).
        internal TradeDefinition RangeOf;
        internal TradeDefinition ProficiencyOf;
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
        private readonly TextComposer _text = new TextComposer(256);
        private string _shapeText, _shapeMorale;
        private bool _shapeStale;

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

        /// <summary>
        /// Forma de la pestaña para la vista; se guarda hasta que el panel o la moral recomponen (0.0.89), y la misma
        /// cadena mientras dice lo mismo.
        /// </summary>
        public string Shape()
        {
            string morale = Morale.Shape();
            if (!_shapeStale && _shapeText != null && ReferenceEquals(morale, _shapeMorale)) return _shapeText;
            _shapeStale = false;
            _shapeMorale = morale;
            return _shapeText = _text.Begin().Add(Visible ? "True" : "False").Add(':').Add(_trades.Count).Add(':').Add(_staff.Count).Add(':').Add(_requests.Count)
                .Add(':').Add(_orders.Count).Add(':').Add(_journal.Count).Add(':').Add(_history.Count).Add(':').Add(morale).Text(_shapeText);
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

            // Puerta de refresco (0.0.89): el personal cambia en el minuto o por una orden; entre minutos, las
            // raciones de Base Central.
            _gate.Begin(game);
            _gate.Add(s.Revision);
            _gate.Watch(s.Economy != null ? s.Economy.Base : null);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();

            // Al recomponer (0.0.89), las filas se reutilizan y cada texto se compone y se conserva si dice lo mismo.
            _shapeStale = true;
            Visible = true;
            long now = Math.Max(0, s.Now);
            int inbound = s.Inbound, training = s.InTraining, injured = s.InInfirmary;
            _text.Begin().Add(s.Heads).Add(" EFECTIVOS EN LA BASE");
            if (training > 0) _text.Add(" · ").Add(training).Add(" EN INSTRUCCIÓN");
            if (injured > 0) _text.Add(" · ").Add(injured).Add(" EN ENFERMERÍA");
            if (inbound > 0) _text.Add(" · ").Add(inbound).Add(" EN CAMINO");
            Summary = _text.Text(Summary);
            HasExperience = s.HasExperience;
            _text.Begin();
            for (int i = 0; i < Grades.Length; i++)
            {
                Grades[i] = s.HeadsOfGrade(i);
                if (!HasExperience) continue;
                _text.Add(i == 0 ? "VETERANÍA: " : " · ").Add(Grades[i]).Add(' ').Add(Grades[i] == 1 ? s.GradeName(i) : s.GradePlural(i));
            }

            VeteranSummary = HasExperience ? AddPercent(_text.Add(" · PERICIA MEDIA "), s.OverallProficiency).Text(VeteranSummary) : string.Empty;
            if (HasExperience)
            {
                _text.Begin().Add("ACCIDENTES DE SERVICIO: ").Add(s.TotalAccidents);
                if (s.TotalEvacuated > 0) _text.Add(" (").Add(s.TotalEvacuated).Add(s.TotalEvacuated == 1 ? " EVACUADO)" : " EVACUADOS)");
                _text.Add(" · ").Add(injured).Add(" EN ENFERMERÍA · ").Add(s.TotalPromotions).Add(s.TotalPromotions == 1 ? " ASCENSO" : " ASCENSOS").Add(" DE VETERANÍA");
                ServiceSummary = _text.Text(ServiceSummary);
            }
            else
            {
                ServiceSummary = string.Empty;
            }

            ServiceLevel = !HasExperience ? 0 : s.DayAccidents > 0 || injured > 0 ? 2 : Grades[0] > 0 ? 1 : 0;
            double days = s.DaysLeft;
            RearPersonnelState.AddAmount(_text.Begin().Add("RACIONES "), s.Stock).Add(" · ");
            StockText = RearPersonnelState.AddDays(_text, days).Text(StockText);
            StockFill = double.IsInfinity(days) ? 1 : Math.Max(0, Math.Min(1, days / 7));
            StockLevel = days < 1 ? 2 : days < 2 ? 1 : 0;
            double balance = s.DailyBalance;
            RearPersonnelState.AddAmount(_text.Begin().Add("CONSUMO "), s.DailyNeed).Add(" DIARIAS · CUPO ").Add(s.Allotment).Add(" A LAS ");
            RearPersonnelState.AddClock(_text, s.Commissary.AllotmentMinute).Add(" · BALANCE ").Add(balance >= 0 ? "+" : "−");
            BalanceText = RearPersonnelState.AddAmount(_text, Math.Abs(balance)).Add(" AL DÍA").Text(BalanceText);
            StateLevel = s.OverallState;
            StateText = AddWhole(_text.Begin().Add("ESTADO DE RACIÓN: ").Add(s.StateName(StateLevel)).Add(" (MEDIA "), s.OverallFraction * 100)
                .Add(" % DE RACIÓN EN LAS TRES ÚLTIMAS COMIDAS)").Text(StateText);
            int left = RearPersonnelActions.QuotaLeft(s);
            QuotaText = _text.Begin().Add("INCORPORACIONES QUE ATIENDE HOY EL ALTO MANDO: ").Add(left).Add(" DE ").Add(s.Commissary.Quota).Text(QuotaText);
            NextMealText = NextMeal(s, now);
            OrderLevel = s.RationOrder;

            int orders = 0;
            for (int i = 0; i <= GameCatalog.ExtraRationOrder; i++)
            {
                RationingDefinition d = s.Catalog.RationOrderOf(i);
                if (d == null) continue;
                if (orders == _orders.Count) _orders.Add(new PersonnelOrderRow());
                PersonnelOrderRow row = _orders[orders++];
                row.Level = i;
                row.Name = d.Name;
                row.Description = d.Description;
                row.Active = i == s.RationOrder;
            }

            Trim(_orders, orders);
            for (int i = 0; i < s.Rosters.Count; i++)
            {
                if (i == _trades.Count) _trades.Add(new PersonnelTradeRow());
                TradeRow(s, s.Rosters[i], _trades[i]);
            }

            Trim(_trades, s.Rosters.Count);
            for (int i = 0; i < s.Requests.Count; i++)
            {
                RearRequest q = s.Requests[i];
                TradeRoster r = s.Of(q.Trade);
                if (i == _requests.Count) _requests.Add(new PersonnelRequestRow());
                PersonnelRequestRow row = _requests[i];
                row.Number = q.Number;
                _text.Begin().Add("PETICIÓN ").Add(q.Number).Add(" · ");
                if (r != null) RearPersonnelState.AddHeadsText(_text, r.Definition, q.Count);
                else _text.Add(q.Count);
                RearPersonnelState.AddWhen(_text.Add(" · LLEGAN "), q.ArrivesAt).Add(" (EN ");
                AddHours(_text, q.ArrivesAt - now).Add(')');
                if (HasExperience) _text.Add(q.Seasoned ? " · TRASLADO DE TITULARES" : " · REEMPLAZO SIN EXPERIENCIA");
                row.Text = _text.Text(row.Text);
            }

            Trim(_requests, s.Requests.Count);
            int staff = 0;
            for (int t = 0; t < s.Rosters.Count; t++)
            {
                TradeRoster r = s.Rosters[t];
                _members.Clear();
                for (int i = 0; i < s.Staff.Count; i++) if (s.Staff[i].Trade == r.Trade) _members.Add(s.Staff[i]);
                _members.Sort(ByExperience);
                for (int i = 0; i < _members.Count && staff < MaxStaffRows; i++)
                {
                    RearStaffMember m = _members[i];
                    bool tr = m.InTraining(now), inj = !tr && m.Injured(now);
                    if (staff == _staff.Count) _staff.Add(new PersonnelStaffRow());
                    PersonnelStaffRow row = _staff[staff++];
                    row.Serial = m.Serial;
                    row.Name = _text.Begin().Add(m.Serial, "0000").Add(' ').Add(m.Name).Text(row.Name);
                    row.Trade = r.Definition.Singular;
                    row.Training = tr;
                    row.Injured = inj;
                    row.Grade = m.Grade;
                    row.GradeText = HasExperience ? AddGradeText(_text.Begin(), s, m).Text(row.GradeText) : string.Empty;
                    _text.Begin();
                    if (tr)
                    {
                        RearPersonnelState.AddWhen(_text.Add("EN INSTRUCCIÓN HASTA "), m.TrainingUntil);
                    }
                    else if (inj)
                    {
                        RearPersonnelState.AddWhen(_text.Add("EN ENFERMERÍA HASTA "), m.InjuredUntil);
                    }
                    else
                    {
                        long inTrade = s.DaysInTrade(m);
                        _text.Add("EN SERVICIO · ").Add(inTrade).Add(inTrade == 1 ? " DÍA" : " DÍAS").Add(" EN EL OFICIO · ").Add(s.OriginName(m.Origin));
                    }

                    row.Situation = _text.Text(row.Situation);
                }
            }

            Trim(_staff, staff);
            _members.Clear();

            int journal = Math.Min(s.Journal.Count, MaxJournalRows);
            for (int i = 0; i < journal; i++) Put(_journal, i, RearPersonnelState.AddWhen(_text.Begin(), s.Journal[i].Minute).Add(" · ").Add(s.Journal[i].Text));
            Trim(_journal, journal);

            int history = 0;
            if (s.Reports.Count > 0)
            {
                RearReport last = s.Reports[0];
                ReportTitle = RearPersonnelState.AddWhen(_text.Begin().Add("PARTE DE PERSONAL "), last.Minute).Text(ReportTitle);
                ReportText = last.Text;
                for (int i = 1; i < s.Reports.Count; i++)
                {
                    RearReport r = s.Reports[i];
                    RearPersonnelState.AddWhen(_text.Begin(), r.Minute).Add(" · ").Add(r.Heads).Add(" EFECTIVOS · ");
                    RearPersonnelState.AddAmount(_text, r.Consumed).Add(" CONSUMIDAS · ");
                    RearPersonnelState.AddAmount(_text, r.Received).Add(" RECIBIDAS");
                    if (r.Short > 1e-6) RearPersonnelState.AddAmount(_text.Add(" · FALTARON "), r.Short);
                    Put(_history, history++, _text.Add(" · ").Add(s.StateName(r.State)));
                }
            }
            else
            {
                ReportTitle = "PARTE DE PERSONAL";
                ReportText = RearPersonnelState.AddClock(_text.Begin().Add("PRIMER PARTE A LAS "), s.Commissary.AllotmentMinute).Add('.').Text(ReportText);
            }

            Trim(_history, history);
            RearPersonnelState.AddAmount(_text.Begin().Add("TOTALES: "), s.TotalConsumed).Add(" RACIONES CONSUMIDAS, ");
            RearPersonnelState.AddAmount(_text, s.TotalReceived).Add(" RECIBIDAS");
            if (s.TotalLost > 1e-6) RearPersonnelState.AddAmount(_text.Add(", "), s.TotalLost).Add(" PERDIDAS");
            if (s.TotalShortMeals > 0) RearPersonnelState.AddAmount(_text.Add("; ").Add(s.TotalShortMeals).Add(" COMIDAS INCOMPLETAS ("), s.TotalShort).Add(" RACIONES)");
            _text.Add(". ").Add(s.TotalArrivals).Add(" INCORPORADOS, ").Add(s.TotalDischarges).Add(" BAJAS, ").Add(s.TotalRetrained).Add(" RECONVERSIONES, ")
                .Add(s.TotalWithdrawn).Add(" RETIRADOS POR EL ALTO MANDO");
            if (HasExperience) _text.Add(", ").Add(s.TotalAccidents).Add(" ACCIDENTES DE SERVICIO, ").Add(s.TotalEvacuated).Add(" EVACUADOS, ").Add(s.TotalPromotions).Add(" ASCENSOS");
            Totals = _text.Add('.').Text(Totals);
        }

        private readonly List<RearStaffMember> _members = new List<RearStaffMember>();

        private static readonly Comparison<RearStaffMember> ByExperience = (a, b) =>
            a.Experience != b.Experience ? b.Experience.CompareTo(a.Experience) : a.Serial.CompareTo(b.Serial);

        /// <summary>Deja en la lista las <paramref name="count"/> primeras filas.</summary>
        private static void Trim<T>(List<T> list, int count)
        {
            if (list.Count > count) list.RemoveRange(count, list.Count - count);
        }

        /// <summary>Pone lo compuesto en la línea <paramref name="index"/>, con la misma cadena si dice lo mismo.</summary>
        private static void Put(List<string> lines, int index, TextComposer text)
        {
            if (index < lines.Count) lines[index] = text.Text(lines[index]);
            else lines.Add(text.ToString());
        }

        /// <summary>Como <c>Math.Round(v).ToString(CultureInfo.InvariantCulture)</c>.</summary>
        private static TextComposer AddWhole(TextComposer into, double v) => into.Add(Math.Round(v), null);

        /// <summary>"94 %".</summary>
        private static TextComposer AddPercent(TextComposer into, double v) => AddWhole(into, v * 100).Add(" %");

        /// <summary>Días con una décima, truncados: <c>(Math.Floor(d * 10) / 10).ToString("0.#")</c>.</summary>
        private static TextComposer AddDays1(TextComposer into, double d) => into.Add(Math.Floor(d * 10) / 10, "0.#");

        private static TextComposer AddGradeText(TextComposer into, RearPersonnelState s, RearStaffMember m)
        {
            AddDays1(into.Add(s.GradeName(m.Grade)).Add(" · "), m.ExperienceDays).Add(" DÍAS DE OFICIO");
            double left = s.DaysToNextGrade(m);
            if (left >= 0) AddDays1(into.Add(" · ").Add(s.GradeName(m.Grade + 1)).Add(" EN "), Math.Ceiling(left * 10) / 10).Add(" DÍAS");
            return into;
        }

        private void TradeRow(RearPersonnelState s, TradeRoster r, PersonnelTradeRow row)
        {
            TradeDefinition d = r.Definition;
            row.Trade = r.Trade;
            row.Name = d.Name;
            row.Abbr = d.Abbr;
            row.Strength = _text.Begin().Add(r.Present).Add('/').Add(d.Establishment).Add(" · TOPE ").Add(d.Max).Text(row.Strength);
            row.Fill = d.Max > 0 ? Math.Min(1, (double)r.Present / d.Max) : 0;
            row.Mark = d.Max > 0 ? Math.Min(1, (double)d.Establishment / d.Max) : 0;
            row.Description = d.Description;
            row.Priority = r.Priority;
            row.PriorityLabel = r.Priority ? "QUITAR PRIORIDAD" : "PRIORIDAD EN RACIONES";
            row.RetrainHours = d.RetrainHours;
            _text.Begin();
            if (r.Training > 0) _text.Add(r.Training).Add(" EN INSTRUCCIÓN");
            if (r.Injured > 0) _text.Add(_text.Length > 0 ? " · " : string.Empty).Add(r.Injured).Add(" EN ENFERMERÍA");
            if (r.Inbound > 0) _text.Add(_text.Length > 0 ? " · " : string.Empty).Add(r.Inbound).Add(" EN CAMINO");
            row.Movement = _text.Text(row.Movement);
            row.Level = r.OnDuty * 2 <= d.Establishment || r.State >= 3 ? 2 : r.OnDuty < d.Establishment || r.State >= 1 ? 1 : 0;
            RationingDefinition st = s.Catalog.RationStateOf(r.State);
            RearPersonnelState.AddAmount(_text.Begin().Add(d.Rations, "0.##").Add(" RACIONES POR CABEZA · "), s.NeedOf(r)).Add(" AL DÍA · ")
                .Add(st != null ? st.Name : "—").Add(", RENDIMIENTO ");
            row.RationText = AddWhole(_text, r.Efficiency * 100).Add(" %").Text(row.RationText);
            row.EffectsText = AddEffects(_text.Begin(), d.Effects, r.Values, "EFECTOS NEUTROS: PLANTILLA JUSTA Y RACIÓN COMPLETA").Text(row.EffectsText);
            if (!ReferenceEquals(row.RangeOf, d))
            {
                // El rango solo depende del oficio: se compone al tomar la fila otro oficio.
                row.RangeOf = d;
                var zero = new double[d.Effects.Count];
                var max = new double[d.Effects.Count];
                for (int k = 0; k < d.Effects.Count; k++)
                {
                    zero[k] = RearPersonnelState.EffectValue(d.Effects[k], d, 0);
                    max[k] = RearPersonnelState.EffectValue(d.Effects[k], d, d.Max);
                }

                AddEffects(_text.Begin().Add("SIN NADIE: "), d.Effects, zero, "SIN EFECTO").Add(". AL TOPE: ");
                row.RangeText = AddEffects(_text, d.Effects, max, "SIN EFECTO").Add('.').Text(row.RangeText);
            }

            RearResult can = RearPersonnelActions.CanRequest(s, r.Trade, 1);
            row.CanRequest = can == RearResult.Ok;
            row.RequestText = row.CanRequest
                ? _text.Begin().Add("PEDIR 1 (LLEGA EN ").Add(d.ArrivalHours).Add(" H)").Text(row.RequestText)
                : _text.Begin().Add("PEDIR: ").Add(RearPersonnelActions.Describe(can)).Text(row.RequestText);
            row.CanDischarge = RearPersonnelActions.CanDischarge(s, r.Trade) == RearResult.Ok;
            row.CanGive = r.OnDuty > 0;
            row.CanTake = r.Present + r.Inbound < d.Max;
            Veterancy(s, r, row);
        }

        /// <summary>Grados, pericia, instrucción, traslados y servicio del oficio (0.0.57).</summary>
        private void Veterancy(RearPersonnelState s, TradeRoster r, PersonnelTradeRow row)
        {
            TradeDefinition d = r.Definition;
            row.HasExperience = s.HasExperience;
            for (int i = 0; i < row.Grades.Length; i++) row.Grades[i] = r.Grades[i];
            row.Proficiency = r.Proficiency;
            row.Instruction = r.Instruction;
            if (!s.HasExperience)
            {
                // Lo que una fila nueva tendría sin veteranía (0.0.89: las filas se reutilizan).
                row.VeteranText = row.ProficiencyText = row.ProficiencyRange = row.NextPromotion = string.Empty;
                row.InstructionLabel = row.InstructionText = row.SeasonedText = row.ServiceText = string.Empty;
                row.CanRequestSeasoned = false;
                row.ProficiencyOf = null;
                return;
            }

            _text.Begin();
            for (int i = 0; i < row.Grades.Length; i++) _text.Add(i == 0 ? string.Empty : " · ").Add(row.Grades[i]).Add(' ').Add(s.GradeAbbr(i));
            row.VeteranText = AddPercent(_text.Add(" · PERICIA "), r.Proficiency).Text(row.VeteranText);
            row.ProficiencyText = AddEffects(_text.Begin(), d.Proficiency, r.ProficiencyValues, "PERICIA NEUTRA: TODOS TITULARES").Text(row.ProficiencyText);
            double min = s.MinGradeEfficiency, max = s.MaxGradeEfficiency;
            if (!ReferenceEquals(row.ProficiencyOf, d))
            {
                // Como el rango de efectos: depende del oficio y de los grados, que vienen del mismo catálogo.
                row.ProficiencyOf = d;
                var low = new double[d.Proficiency.Count];
                var high = new double[d.Proficiency.Count];
                for (int k = 0; k < d.Proficiency.Count; k++)
                {
                    low[k] = RearPersonnelState.ProficiencyValue(d.Proficiency[k], min, min, max);
                    high[k] = RearPersonnelState.ProficiencyValue(d.Proficiency[k], max, min, max);
                }

                if (d.Proficiency.Count > 0)
                {
                    AddEffects(_text.Begin().Add("TODOS ").Add(s.GradePlural(0)).Add(": "), d.Proficiency, low, "SIN EFECTO").Add(". TODOS ").Add(s.GradePlural(3)).Add(": ");
                    row.ProficiencyRange = AddEffects(_text, d.Proficiency, high, "SIN EFECTO").Add('.').Text(row.ProficiencyRange);
                }
                else
                {
                    row.ProficiencyRange = string.Empty;
                }
            }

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
                ? AddDays1(_text.Begin().Add("PRÓXIMO ASCENSO: ").Add(next.Name).Add(" A ").Add(s.GradeName(next.Grade + 1)).Add(" EN "), Math.Ceiling(best * 10) / 10)
                    .Add(" DÍAS DE SERVICIO").Text(row.NextPromotion)
                : "SIN ASCENSOS PENDIENTES EN SU PUESTO";

            ExperienceDefinition ins = s.Catalog.Instruction;
            row.InstructionLabel = r.Instruction ? "FIN DE LA INSTRUCCIÓN" : ins != null ? ins.Name : "INSTRUCCIÓN INTENSIVA";
            if (!r.Instruction)
            {
                row.InstructionText = string.Empty;
            }
            else if (r.Instructing)
            {
                _text.Begin().Add("INSTRUCCIÓN EN CURSO: ").Add(r.Greens).Add(r.Greens == 1 ? " BISOÑO, " : " BISOÑOS, ").Add(Math.Min(r.Tutors, s.TutorsNeeded(r.Greens)))
                    .Add(" INSTRUCTORES (COBERTURA ");
                row.InstructionText = AddPercent(_text, r.Coverage).Add(')').Text(row.InstructionText);
            }
            else
            {
                row.InstructionText = r.Greens == 0 ? "INSTRUCCIÓN ORDENADA: SIN BISOÑOS EN SU PUESTO" : "INSTRUCCIÓN ORDENADA: SIN TITULARES QUE INSTRUYAN";
            }

            ExperienceDefinition service = s.Catalog.Service;
            RearResult can = RearPersonnelActions.CanRequest(s, r.Trade, 1, true);
            row.CanRequestSeasoned = can == RearResult.Ok;
            row.SeasonedText = row.CanRequestSeasoned
                ? _text.Begin().Add("PEDIR TITULAR (").Add(RearPersonnelActions.ArrivalHours(s, r, true)).Add(" H, ").Add(RearPersonnelActions.QuotaCost(s, 1, true)).Add(" DE CUPO)")
                    .Text(row.SeasonedText)
                : _text.Begin().Add("TITULAR: ").Add(RearPersonnelActions.Describe(can)).Text(row.SeasonedText);
            if (service == null) row.CanRequestSeasoned = false;
            _text.Begin().Add(r.TotalAccidents).Add(r.TotalAccidents == 1 ? " ACCIDENTE" : " ACCIDENTES");
            if (r.TotalEvacuated > 0) _text.Add(" (").Add(r.TotalEvacuated).Add(" EVACUADOS)");
            row.ServiceText = _text.Add(" · ").Add(r.TotalPromotions).Add(r.TotalPromotions == 1 ? " ASCENSO" : " ASCENSOS").Text(row.ServiceText);
        }

        /// <summary>Los efectos que no son neutros, separados por " · "; <paramref name="none"/> si no hay ninguno.</summary>
        private static TextComposer AddEffects(TextComposer into, IReadOnlyList<TradeEffect> effects, double[] values, string none)
        {
            int start = into.Length;
            for (int k = 0; k < effects.Count && k < values.Length; k++)
            {
                TradeEffect e = effects[k];
                if (RearPersonnelState.IsNeutral(e, values[k])) continue;
                if (into.Length > start) into.Add(" · ");
                StatLabels.AddDescribeEffect(into, RearPersonnelState.ModifierOf(e, values[k]));
            }

            return into.Length > start ? into : into.Add(none);
        }

        private string NextMeal(RearPersonnelState s, long now)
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

            RearPersonnelState.AddClock(_text.Begin().Add("PRÓXIMA COMIDA "), next).Add(" · ");
            return RearPersonnelState.AddAmount(_text, s.DailyNeed / meals.Count).Add(" RACIONES").Text(NextMealText);
        }

        private static TextComposer AddHours(TextComposer into, long minutes)
        {
            minutes = Math.Max(0, minutes);
            if (minutes < 60) return into.Add(minutes).Add(" MIN");
            return into.Add(minutes / 60).Add(" H");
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
