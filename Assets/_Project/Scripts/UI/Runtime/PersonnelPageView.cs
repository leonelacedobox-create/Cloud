using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes que la pestaña PERSONAL entrega al anfitrión.</summary>
    internal sealed class PersonnelActions
    {
        public Action<PersonnelTradeRow> Request;
        public Action<PersonnelTradeRow> RequestSeasoned;
        public Action<PersonnelTradeRow> ToggleInstruction;
        public Action<PersonnelTradeRow> Discharge;
        public Action<PersonnelTradeRow> TogglePriority;
        public Action<RearTrade, RearTrade> Retrain;
        public Action<int> SetOrder;
        public Action<PersonnelRequestRow> Cancel;

        /// <summary>Rancho caliente al frente (0.0.58).</summary>
        public MoraleActions Morale = new MoraleActions();

        /// <summary>Designación para el cuadro de veteranos (0.0.63).</summary>
        public CadreActions Cadre = new CadreActions();
    }

    /// <summary>
    /// Pestaña PERSONAL (0.0.56). Columna izquierda: cámara de víveres (existencias, días, consumo, cupo y
    /// balance, estado de ración, próxima comida, cupo de incorporaciones), orden de racionamiento y la plantilla
    /// de cada oficio con barra hasta el tope y marca de plantilla, ración, efectos en vigor y las órdenes PEDIR,
    /// BAJA, CEDER/RECIBIR (reconversión en dos pasos) y PRIORIDAD EN RACIONES. Columna derecha: peticiones en
    /// curso con ANULAR, filiación por oficio, último parte de personal con los anteriores y diario.
    /// Desde la 0.0.57: panel de VETERANÍA (grados, pericia media, accidentes, enfermería y ascensos) y, en cada
    /// oficio, grados con su pericia y efectos, próximo ascenso, INSTRUCCIÓN INTENSIVA y PEDIR TITULAR; la
    /// filiación muestra grado, días de oficio y enfermería. Desde la 0.0.58: cuarta orden de racionamiento (RACIÓN
    /// EXTRAORDINARIA) y panel MORAL OPERATIVA (<see cref="MoralePanelView"/>) tras la cámara de víveres.
    /// Desde la 0.0.63: panel CUADRO DE VETERANOS (<see cref="CadrePanelView"/>) en la columna derecha, tras el parte de
    /// personal. Solo lee <see cref="PersonnelModel"/> y <see cref="CadreModel"/>.
    /// </summary>
    internal sealed class PersonnelPageView
    {
        private readonly PersonnelModel _model;
        private readonly HintLine _hints;
        private readonly PersonnelActions _actions;
        private readonly Label _summary;
        private readonly Label _stock;
        private readonly VisualElement _stockFill;
        private readonly Label _balance;
        private readonly Label _state;
        private readonly Label _meal;
        private readonly Label _quota;
        private readonly VisualElement _orderHost;
        private readonly List<Button> _orders = new List<Button>();
        private readonly Label _orderNote;
        private readonly VisualElement _tradeHost;
        private readonly List<TradeBlock> _trades = new List<TradeBlock>();
        private readonly Label _giveNote;
        private readonly VisualElement _requestHost;
        private readonly List<RequestLine> _requests = new List<RequestLine>();
        private readonly Label _noRequests;
        private readonly VisualElement _staffHost;
        private readonly List<Label> _staff = new List<Label>();
        private readonly Label _reportTitle;
        private readonly Label _reportText;
        private readonly VisualElement _historyHost;
        private readonly List<Label> _history = new List<Label>();
        private readonly VisualElement _journalHost;
        private readonly List<Label> _journal = new List<Label>();
        private readonly Label _totals;
        private readonly VisualElement _veteranPanel;
        private readonly Label _veteran;
        private readonly VisualElement _gradeHost;
        private readonly List<Label> _grades = new List<Label>();
        private readonly Label _service;
        private readonly MoralePanelView _morale;
        private readonly CadrePanelView _cadre;
        private string _shape = string.Empty;
        private bool _giving;
        private RearTrade _giveFrom;

        public PersonnelPageView(PersonnelModel model, CadreModel cadre, HintLine hints, PersonnelActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions;
            Root = Ui.Box("page-columns", "personnel");

            ScrollView left = Ui.Scroll("column", "personnel__column");
            Root.Add(left);
            VisualElement host = left.contentContainer;
            VisualElement body;
            host.Add(Ui.Panel("CÁMARA DE VÍVERES", out body, "front__panel", "personnel__panel"));
            _summary = Ui.Text(string.Empty, "front__heading");
            body.Add(_summary);
            _stock = Ui.Text(string.Empty, "front__title");
            hints.Attach(_stock, () => "RACIONES DE CAMPAÑA EN LA CÁMARA DE VÍVERES Y DÍAS QUE CUBREN AL CONSUMO ACTUAL. LA BARRA LLEGA AL TOPE CON 7 DÍAS.");
            body.Add(_stock);
            VisualElement bar = Ui.Box("front__bar");
            _stockFill = Ui.Box("front__fill", "personnel__fill");
            bar.Add(_stockFill);
            body.Add(bar);
            _balance = Ui.Text(string.Empty, "front__line");
            hints.Attach(_balance, () => "EL ALTO MANDO ENVÍA CADA DÍA A LAS 0600 SU CUPO DE RACIONES; LA COCINA CENTRAL Y EL HUERTO DE LA BASE LO AUMENTAN. CADA OFICIO COME SU RACIÓN POR CABEZA, TAMBIÉN QUIEN ESTÁ EN INSTRUCCIÓN.");
            body.Add(_balance);
            _state = Ui.Text(string.Empty, "front__line");
            hints.Attach(_state, () => "RACIÓN COMPLETA: RENDIMIENTO PLENO. REDUCIDA: 92 %. MEDIA RACIÓN: 80 %. SIN RACIÓN: 55 %; TRAS 48 H SIN COMER EL ALTO MANDO RETIRA CADA DÍA UN EFECTIVO DE CADA OFICIO SIN RACIÓN. EL ESTADO DE RACIÓN TAMBIÉN PESA EN LA MORAL DE LA RETAGUARDIA.");
            body.Add(_state);
            _meal = Ui.Text(string.Empty, "front__note");
            body.Add(_meal);
            _quota = Ui.Text(string.Empty, "front__note");
            body.Add(_quota);
            body.Add(Ui.Text("ORDEN DE RACIONAMIENTO", "front__heading"));
            _orderHost = Ui.Box("front__postures");
            body.Add(_orderHost);
            _orderNote = Ui.Text(string.Empty, "front__note");
            body.Add(_orderNote);

            _morale = new MoralePanelView(model.Morale, hints, actions.Morale ?? new MoraleActions());
            host.Add(_morale.Root);

            _veteranPanel = Ui.Panel("VETERANÍA Y PERICIA", out body, "front__panel", "personnel__panel");
            host.Add(_veteranPanel);
            _veteran = Ui.Text(string.Empty, "front__heading");
            hints.Attach(_veteran, () => "CADA EFECTIVO GANA EXPERIENCIA EN SU OFICIO CON CADA HORA EN SU PUESTO. BISOÑO HASTA LOS 7 DÍAS (RINDE 75 %), TITULAR (100 %), VETERANO DESDE LOS 45 (110 %) Y DECANO DESDE LOS 120 (120 %). LA PERICIA DEL OFICIO REDUCE EL DESPERDICIO DE MATERIAL, EL CONSUMO Y EL DESGASTE.");
            body.Add(_veteran);
            _gradeHost = Ui.Box("personnel__grades");
            for (int i = 0; i < 4; i++)
            {
                Label g = Ui.Text(string.Empty, "personnel__grade");
                _grades.Add(g);
                _gradeHost.Add(g);
            }

            body.Add(_gradeHost);
            _service = Ui.Text(string.Empty, "front__line");
            hints.Attach(_service, () => "LOS BISOÑOS SUFREN ACCIDENTES DE SERVICIO: EL RIESGO BAJA CON LA EXPERIENCIA, SE REDUCE A LA MITAD CON INSTRUCCIÓN INTENSIVA Y SE MULTIPLICA CON EL HAMBRE. EL HERIDO PASA DE 24 A 72 H EN ENFERMERÍA; UNO DE CADA DIEZ SE EVACÚA.");
            body.Add(_service);

            host.Add(Ui.Panel("PLANTILLAS POR OFICIO", out body, "front__panel"));
            body.Add(Ui.Text("CON LA PLANTILLA JUSTA Y RACIÓN COMPLETA EL OFICIO NO ALTERA NADA. POR DEBAJO SE PIERDE CADENCIA, ALCANCE O CAPACIDAD; POR ENCIMA, HASTA EL TOPE, SE GANA ALGO MÁS O SE ABREN PUESTOS.", "front__note"));
            _giveNote = Ui.Text(string.Empty, "front__line", "front__line--critical");
            body.Add(_giveNote);
            _tradeHost = Ui.Box("front__rows");
            body.Add(_tradeHost);

            ScrollView right = Ui.Scroll("column", "personnel__column");
            Root.Add(right);
            host = right.contentContainer;
            host.Add(Ui.Panel("PETICIONES AL ALTO MANDO", out body, "front__panel"));
            _noRequests = Ui.Text("SIN PETICIONES EN CURSO.", "front__note");
            body.Add(_noRequests);
            _requestHost = Ui.Box("front__rows");
            body.Add(_requestHost);

            host.Add(Ui.Panel("PARTE DE PERSONAL", out body, "front__panel"));
            _reportTitle = Ui.Text(string.Empty, "front__heading");
            body.Add(_reportTitle);
            _reportText = Ui.Text(string.Empty, "front__line");
            body.Add(_reportText);
            body.Add(Ui.Text("PARTES ANTERIORES", "front__heading"));
            _historyHost = Ui.Box("front__contacts");
            body.Add(_historyHost);

            _cadre = new CadrePanelView(cadre ?? new CadreModel(), hints, actions.Cadre ?? new CadreActions());
            host.Add(_cadre.Root);

            host.Add(Ui.Panel("FILIACIÓN DE RETAGUARDIA", out body, "front__panel"));
            _staffHost = Ui.Box("front__contacts");
            body.Add(_staffHost);

            host.Add(Ui.Panel("DIARIO DE PERSONAL", out body, "front__panel"));
            _journalHost = Ui.Box("front__contacts");
            body.Add(_journalHost);
            _totals = Ui.Text(string.Empty, "front__note");
            body.Add(_totals);
        }

        public VisualElement Root { get; }

        private void Rebuild(PersonnelModel m)
        {
            _orderHost.Clear();
            _orders.Clear();
            for (int i = 0; i < m.Orders.Count; i++)
            {
                int level = m.Orders[i].Level;
                Button b = Ui.Command(m.Orders[i].Name, () => _actions.SetOrder?.Invoke(level), "front__button", "front__posture");
                int index = i;
                _hints.Attach(b, () => index < _model.Orders.Count ? _model.Orders[index].Description : string.Empty);
                _orders.Add(b);
                _orderHost.Add(b);
            }

            _tradeHost.Clear();
            _trades.Clear();
            for (int i = 0; i < m.Trades.Count; i++)
            {
                int index = i;
                var block = new TradeBlock(this, () => index < _model.Trades.Count ? _model.Trades[index] : null);
                _trades.Add(block);
                _tradeHost.Add(block.Root);
            }

            _requestHost.Clear();
            _requests.Clear();
            for (int i = 0; i < m.Requests.Count; i++)
            {
                int index = i;
                var line = new RequestLine(() => index < _model.Requests.Count ? _model.Requests[index] : null, _actions);
                _requests.Add(line);
                _requestHost.Add(line.Root);
            }

            Lines(_staffHost, _staff, m.Staff.Count);
            Lines(_historyHost, _history, m.History.Count);
            Lines(_journalHost, _journal, m.Journal.Count);
        }

        private static void Lines(VisualElement host, List<Label> lines, int count)
        {
            host.Clear();
            lines.Clear();
            for (int i = 0; i < count; i++)
            {
                Label line = Ui.Text(string.Empty, "front__contact");
                lines.Add(line);
                host.Add(line);
            }
        }

        public void Refresh()
        {
            PersonnelModel m = _model;
            Root.style.display = m.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!m.Visible) return;
            string shape = m.Shape();
            if (shape != _shape)
            {
                _shape = shape;
                Rebuild(m);
            }

            Ui.SetText(_summary, m.Summary);
            Ui.SetText(_stock, m.StockText);
            Level(_stock, m.StockLevel);
            Ui.SetWidthPercent(_stockFill, m.StockFill);
            Level(_stockFill, m.StockLevel);
            Ui.SetText(_balance, m.BalanceText);
            Ui.SetText(_state, m.StateText);
            Level(_state, m.StateLevel >= 3 ? 2 : m.StateLevel >= 1 ? 1 : 0);
            Ui.SetText(_meal, m.NextMealText);
            Ui.SetText(_quota, m.QuotaText);
            _morale.Refresh();
            _cadre.Refresh();
            _veteranPanel.style.display = m.HasExperience ? DisplayStyle.Flex : DisplayStyle.None;
            if (m.HasExperience)
            {
                Ui.SetText(_veteran, m.VeteranSummary);
                int heads = 0;
                for (int i = 0; i < m.Grades.Length; i++) heads += m.Grades[i];
                for (int i = 0; i < _grades.Count && i < m.Grades.Length; i++)
                {
                    Ui.SetText(_grades[i], GradeNames[i] + " " + m.Grades[i]);
                    _grades[i].style.flexGrow = heads > 0 ? Math.Max(0.15f, (float)m.Grades[i] / heads * 4) : 1;
                    Ui.Toggle(_grades[i], "personnel__grade--" + i, true);
                }

                Ui.SetText(_service, m.ServiceSummary);
                Level(_service, m.ServiceLevel);
            }

            for (int i = 0; i < _orders.Count && i < m.Orders.Count; i++)
            {
                Ui.Toggle(_orders[i], "front__posture--on", m.Orders[i].Active);
                if (m.Orders[i].Active) Ui.SetText(_orderNote, m.Orders[i].Description);
            }

            if (_giving)
            {
                bool still = false;
                for (int i = 0; i < m.Trades.Count; i++) if (m.Trades[i].Trade == _giveFrom && m.Trades[i].CanGive) still = true;
                if (!still) _giving = false;
            }

            string from = string.Empty;
            for (int i = 0; i < m.Trades.Count; i++) if (_giving && m.Trades[i].Trade == _giveFrom) from = m.Trades[i].Name;
            Ui.SetText(_giveNote, _giving ? "RECONVERSIÓN: CEDE " + from + ". ELIJA EL OFICIO QUE LO RECIBE (RECIBIR) O CANCELE." : string.Empty);
            _giveNote.style.display = _giving ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _trades.Count; i++) _trades[i].Bind();

            _noRequests.style.display = m.Requests.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _requests.Count; i++) _requests[i].Bind();
            for (int i = 0; i < _staff.Count && i < m.Staff.Count; i++)
            {
                PersonnelStaffRow r = m.Staff[i];
                Ui.SetText(_staff[i], r.Name + " · " + r.Trade + (r.GradeText.Length > 0 ? " · " + r.GradeText : string.Empty) + " · " + r.Situation);
                Ui.Toggle(_staff[i], "front__sts--amber", r.Training || (r.Grade == 0 && m.HasExperience));
                Ui.Toggle(_staff[i], "front__sts--red", r.Injured);
            }

            Ui.SetText(_reportTitle, m.ReportTitle);
            Ui.SetText(_reportText, m.ReportText);
            for (int i = 0; i < _history.Count && i < m.History.Count; i++) Ui.SetText(_history[i], m.History[i]);
            for (int i = 0; i < _journal.Count && i < m.Journal.Count; i++) Ui.SetText(_journal[i], m.Journal[i]);
            Ui.SetText(_totals, m.Totals);
        }

        private void Give(RearTrade trade)
        {
            if (_giving && _giveFrom == trade) _giving = false;
            else
            {
                _giving = true;
                _giveFrom = trade;
            }

            Refresh();
        }

        private void Take(RearTrade trade)
        {
            if (!_giving || _giveFrom == trade) return;
            _actions.Retrain?.Invoke(_giveFrom, trade);
            _giving = false;
        }

        private static readonly string[] GradeNames = { "BIS", "TIT", "VET", "DEC" };

        private static void Level(VisualElement e, int level)
        {
            Ui.Toggle(e, "front__sts--green", level == 0);
            Ui.Toggle(e, "front__sts--amber", level == 1);
            Ui.Toggle(e, "front__sts--red", level >= 2);
        }

        private sealed class TradeBlock
        {
            private readonly PersonnelPageView _view;
            private readonly Func<PersonnelTradeRow> _current;
            private readonly Label _title;
            private readonly VisualElement _fill;
            private readonly VisualElement _mark;
            private readonly Label _ration;
            private readonly Label _effects;
            private readonly Label _veteran;
            private readonly Label _proficiency;
            private readonly Label _promotion;
            private readonly Label _instruction;
            private readonly Button _request;
            private readonly Button _seasoned;
            private readonly Button _instruct;
            private readonly Button _discharge;
            private readonly Button _give;
            private readonly Button _take;
            private readonly Button _priority;

            public TradeBlock(PersonnelPageView view, Func<PersonnelTradeRow> current)
            {
                _view = view;
                _current = current;
                Root = Ui.Box("front__row", "personnel__trade");
                _title = Ui.Text(string.Empty, "front__title");
                view._hints.Attach(_title, () =>
                {
                    PersonnelTradeRow r = _current();
                    return r != null ? r.Description + " " + r.RangeText : string.Empty;
                });
                Root.Add(_title);
                VisualElement bar = Ui.Box("front__bar", "personnel__bar");
                _fill = Ui.Box("front__fill", "personnel__fill");
                bar.Add(_fill);
                _mark = Ui.Box("personnel__mark");
                bar.Add(_mark);
                Root.Add(bar);
                _ration = Ui.Text(string.Empty, "front__note");
                Root.Add(_ration);
                _effects = Ui.Text(string.Empty, "front__line");
                Root.Add(_effects);
                _veteran = Ui.Text(string.Empty, "front__note", "personnel__veteran");
                view._hints.Attach(_veteran, () =>
                {
                    PersonnelTradeRow r = _current();
                    return r != null ? "BISOÑOS · TITULARES · VETERANOS · DECANOS DEL OFICIO. " + r.ProficiencyRange + " " + r.ServiceText + "." : string.Empty;
                });
                Root.Add(_veteran);
                _proficiency = Ui.Text(string.Empty, "front__line");
                Root.Add(_proficiency);
                _promotion = Ui.Text(string.Empty, "front__note");
                Root.Add(_promotion);
                _instruction = Ui.Text(string.Empty, "front__note", "front__sts--amber");
                Root.Add(_instruction);
                VisualElement buttons = Ui.Box("front__postures");
                _request = Ui.Command("PEDIR 1", () =>
                {
                    PersonnelTradeRow r = _current();
                    if (r != null && r.CanRequest) view._actions.Request?.Invoke(r);
                }, "front__button");
                view._hints.Attach(_request, () =>
                {
                    PersonnelTradeRow r = _current();
                    return r != null ? r.RequestText + ". EL ALTO MANDO ATIENDE UN NÚMERO LIMITADO DE INCORPORACIONES AL DÍA; CADA NUEVO EFECTIVO COME DESDE QUE LLEGA." : string.Empty;
                });
                buttons.Add(_request);
                _seasoned = Ui.Command("PEDIR TITULAR", () =>
                {
                    PersonnelTradeRow r = _current();
                    if (r != null && r.CanRequestSeasoned) view._actions.RequestSeasoned?.Invoke(r);
                }, "front__button");
                view._hints.Attach(_seasoned, () =>
                {
                    PersonnelTradeRow r = _current();
                    return r != null ? r.SeasonedText + ". EL ALTO MANDO TRASLADA UN TITULAR CON DIEZ DÍAS DE OFICIO DESDE OTRA UNIDAD: RINDE DESDE QUE LLEGA, PERO TARDA EL DOBLE Y CUENTA DOBLE EN EL CUPO." : string.Empty;
                });
                buttons.Add(_seasoned);
                _instruct = Ui.Command("INSTRUCCIÓN INTENSIVA", () =>
                {
                    PersonnelTradeRow r = _current();
                    if (r != null && r.HasExperience) view._actions.ToggleInstruction?.Invoke(r);
                }, "front__button");
                view._hints.Attach(_instruct, () => "LOS TITULARES DEL OFICIO INSTRUYEN A LOS BISOÑOS (UNO POR CADA TRES): APRENDEN AL DOBLE DE RITMO Y CON LA MITAD DE ACCIDENTES, PERO LOS INSTRUCTORES RINDEN UN 20 % MENOS MIENTRAS HAYA BISOÑOS.");
                buttons.Add(_instruct);
                _discharge = Ui.Command("BAJA", () =>
                {
                    PersonnelTradeRow r = _current();
                    if (r != null && r.CanDischarge) view._actions.Discharge?.Invoke(r);
                }, "front__button", "front__button--danger");
                view._hints.Attach(_discharge, () => "EL DE MENOS EXPERIENCIA DEL OFICIO PASA A LA RESERVA DEL ALTO MANDO Y DEJA DE CONSUMIR RACIONES.");
                buttons.Add(_discharge);
                _give = Ui.Command("CEDER UNO", () =>
                {
                    PersonnelTradeRow r = _current();
                    if (r != null && (r.CanGive || (view._giving && view._giveFrom == r.Trade))) view.Give(r.Trade);
                }, "front__button");
                view._hints.Attach(_give, () => "RECONVERSIÓN: EL DE MENOS EXPERIENCIA EN SU PUESTO PASA A OTRO OFICIO Y QUEDA EN INSTRUCCIÓN LAS HORAS DEL OFICIO DE DESTINO; COME PERO NO RINDE HASTA TERMINAR Y CONSERVA LA CUARTA PARTE DE SU EXPERIENCIA.");
                buttons.Add(_give);
                _take = Ui.Command("RECIBIR", () =>
                {
                    PersonnelTradeRow r = _current();
                    if (r != null && r.CanTake) view.Take(r.Trade);
                }, "front__button", "front__button--warning");
                buttons.Add(_take);
                _priority = Ui.Command(string.Empty, () =>
                {
                    PersonnelTradeRow r = _current();
                    if (r != null) view._actions.TogglePriority?.Invoke(r);
                }, "front__button");
                view._hints.Attach(_priority, () => "CON PRIORIDAD, SI LAS RACIONES NO ALCANZAN PARA TODOS, ESTE OFICIO COME PRIMERO; EL RESTO SE REPARTE LO QUE QUEDE A PRORRATA.");
                buttons.Add(_priority);
                Root.Add(buttons);
            }

            public VisualElement Root { get; }

            public void Bind()
            {
                PersonnelTradeRow r = _current();
                if (r == null) return;
                Ui.SetText(_title, r.Name + " · " + r.Strength + (r.Movement.Length > 0 ? " · " + r.Movement : string.Empty));
                Level(_title, r.Level);
                Ui.SetWidthPercent(_fill, r.Fill);
                Level(_fill, r.Level);
                _mark.style.left = new Length((float)(r.Mark * 100), LengthUnit.Percent);
                Ui.SetText(_ration, r.RationText);
                Ui.SetText(_effects, r.EffectsText);
                DisplayStyle vet = r.HasExperience ? DisplayStyle.Flex : DisplayStyle.None;
                _veteran.style.display = vet;
                _proficiency.style.display = vet;
                _promotion.style.display = vet;
                _seasoned.style.display = vet;
                _instruct.style.display = vet;
                _instruction.style.display = r.HasExperience && r.InstructionText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                if (r.HasExperience)
                {
                    Ui.SetText(_veteran, r.VeteranText);
                    Ui.SetText(_proficiency, r.ProficiencyText);
                    Level(_proficiency, r.Proficiency < 0.9 ? 2 : r.Proficiency < 0.999 ? 1 : 0);
                    Ui.SetText(_promotion, r.NextPromotion);
                    Ui.SetText(_instruction, r.InstructionText);
                    _seasoned.SetEnabled(r.CanRequestSeasoned);
                    _instruct.text = r.InstructionLabel;
                    Ui.Toggle(_instruct, "front__button--active", r.Instruction);
                }

                _request.SetEnabled(r.CanRequest);
                _discharge.SetEnabled(r.CanDischarge);
                bool giving = _view._giving;
                bool source = giving && _view._giveFrom == r.Trade;
                _give.text = source ? "CANCELAR" : "CEDER UNO";
                _give.SetEnabled(source || (!giving && r.CanGive));
                _give.style.display = !giving || source ? DisplayStyle.Flex : DisplayStyle.None;
                _take.text = "RECIBIR (" + r.RetrainHours + " H)";
                _take.style.display = giving && !source ? DisplayStyle.Flex : DisplayStyle.None;
                _take.SetEnabled(r.CanTake);
                _priority.text = r.PriorityLabel;
                Ui.Toggle(_priority, "front__button--active", r.Priority);
            }
        }

        private sealed class RequestLine
        {
            private readonly Func<PersonnelRequestRow> _current;
            private readonly Label _text;

            public RequestLine(Func<PersonnelRequestRow> current, PersonnelActions actions)
            {
                _current = current;
                Root = Ui.Box("front__row", "personnel__request");
                _text = Ui.Text(string.Empty, "front__line");
                Root.Add(_text);
                Root.Add(Ui.Command("ANULAR", () =>
                {
                    PersonnelRequestRow r = _current();
                    if (r != null) actions.Cancel?.Invoke(r);
                }, "front__button"));
            }

            public VisualElement Root { get; }

            public void Bind()
            {
                PersonnelRequestRow r = _current();
                if (r != null) Ui.SetText(_text, r.Text);
            }
        }
    }
}
