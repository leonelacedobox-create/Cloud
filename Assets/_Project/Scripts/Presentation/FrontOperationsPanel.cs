using System;
using System.Collections.Generic;
using Retaguardia.Combat.Operations;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Presentation
{
    /// <summary>Un sector en la valoración de la Jefatura de Operaciones.</summary>
    public sealed class OperationsSectorRow
    {
        public string Id { get; internal set; } = string.Empty;

        public string Callsign { get; internal set; } = string.Empty;

        public int Tension { get; internal set; }

        /// <summary>Barra de tensión (0–1).</summary>
        public double Fill { get; internal set; }

        /// <summary>Escalón que regiría si el frente fuera solo este sector.</summary>
        public FrontAssessment Level { get; internal set; }

        /// <summary>"ESTADO +25 · TIEMPO DE COMBATE +10 · AMENAZA +6".</summary>
        public string Breakdown { get; internal set; } = string.Empty;

        /// <summary>"POSTURA REFORZADA · VETO DEL MANDO HASTA D+3 12:00".</summary>
        public string PostureText { get; internal set; } = string.Empty;

        public bool Fallen { get; internal set; }

        /// <summary>El sector más tenso del frente.</summary>
        public bool Worst { get; internal set; }
    }

    /// <summary>Competencia delegable con su estado.</summary>
    public sealed class OperationsDelegationRow
    {
        public FrontDelegation Delegation { get; internal set; }

        public string Name { get; internal set; } = string.Empty;

        public string Text { get; internal set; } = string.Empty;

        public bool On { get; internal set; }

        /// <summary>"DELEGADA" o "EN EL MANDO".</summary>
        public string StateText { get; internal set; } = string.Empty;

        /// <summary>"DELEGAR" o "RETIRAR".</summary>
        public string ToggleLabel { get; internal set; } = string.Empty;
    }

    /// <summary>Propuesta pendiente del mando.</summary>
    public sealed class OperationsProposalRow
    {
        public int Number { get; internal set; }

        /// <summary>"PROPUESTA 12 · ZI · POSTURA".</summary>
        public string Title { get; internal set; } = string.Empty;

        public string Text { get; internal set; } = string.Empty;

        public string Reason { get; internal set; } = string.Empty;

        /// <summary>"HACE 40 MIN".</summary>
        public string Age { get; internal set; } = string.Empty;

        /// <summary>Saca del depósito o evacuación total: pide una decisión grave.</summary>
        public bool Grave { get; internal set; }
    }

    /// <summary>Un sector en el balance de 24 h del último parte.</summary>
    public sealed class OperationsBalanceRow
    {
        public string Callsign { get; internal set; } = string.Empty;

        public SectorStatus Status { get; internal set; }

        /// <summary>"VERDE 24 H" o "ÁMBAR 6 H · ROJO 2 H".</summary>
        public string TimeText { get; internal set; } = string.Empty;

        /// <summary>"TENSIÓN MEDIA 41, MÁXIMA 58".</summary>
        public string TensionText { get; internal set; } = string.Empty;

        /// <summary>"3 242 DISPAROS · 12 CONTACTOS (4 CERCANOS) · 120 ABATIDOS".</summary>
        public string FightText { get; internal set; } = string.Empty;

        /// <summary>"1 MUERTO · 2 HERIDOS · 3 ALERTAS" o "SIN BAJAS · SIN ALERTAS".</summary>
        public string LossText { get; internal set; } = string.Empty;
    }

    /// <summary>
    /// Panel "JEFATURA DE OPERACIONES" de la pestaña FRENTE (0.0.55): valoración del frente con su índice y
    /// tendencia, la tensión de cada sector con su desglose y su postura, las cuatro competencias
    /// delegables con DELEGAR o RETIRAR, las propuestas pendientes con APROBAR y DESESTIMAR, el último parte
    /// diario con el balance de 24 h por sector, los partes anteriores, el diario de la Jefatura y los
    /// totales. Solo lee el estado: las órdenes salen por los métodos estáticos.
    /// </summary>
    public sealed class FrontOperationsPanel
    {
        private readonly List<OperationsSectorRow> _sectors = new List<OperationsSectorRow>();
        private readonly List<OperationsDelegationRow> _delegations = new List<OperationsDelegationRow>();
        private readonly List<OperationsProposalRow> _proposals = new List<OperationsProposalRow>();
        private readonly List<OperationsBalanceRow> _balance = new List<OperationsBalanceRow>();
        private readonly List<string> _journal = new List<string>();
        private readonly List<string> _history = new List<string>();
        private string _shapeText;
        private string _shapeLast;
        private readonly RefreshGate _gate = new RefreshGate();
        private readonly List<SectorOperations> _order = new List<SectorOperations>();
        private readonly TextComposer _text = new TextComposer(256);
        private readonly TextLines _journalLines = new TextLines();

        private static readonly string[] StatusNames = { "VERDE", "ÁMBAR", "ROJO", "CAÍDO" };

        /// <summary>Sectores de más a menos tensión; a igualdad, por su orden en el perímetro.</summary>
        private static readonly Comparison<SectorOperations> ByTension = (a, b) => a.Tension != b.Tension ? b.Tension.CompareTo(a.Tension) : a.Front.Index.CompareTo(b.Front.Index);

        public bool Visible { get; private set; }

        public FrontAssessment Assessment { get; private set; }

        /// <summary>"FRENTE TENSO · ÍNDICE 31 · HACE 24 H 24, AL ALZA".</summary>
        public string AssessmentText { get; private set; } = string.Empty;

        /// <summary>Descripción del escalón vigente.</summary>
        public string Description { get; private set; } = string.Empty;

        /// <summary>Índice del frente (0–1) para la barra.</summary>
        public double IndexFill { get; private set; }

        public IReadOnlyList<OperationsSectorRow> Sectors => _sectors;

        public IReadOnlyList<OperationsDelegationRow> Delegations => _delegations;

        public IReadOnlyList<OperationsProposalRow> Proposals => _proposals;

        /// <summary>"2 PROPUESTAS PENDIENTES DEL MANDO" o "SIN PROPUESTAS PENDIENTES".</summary>
        public string ProposalText { get; private set; } = string.Empty;

        /// <summary>"PARTE DIARIO D+4 06:00" o "SIN PARTE DIARIO TODAVÍA: EL PRIMERO A LAS 0600".</summary>
        public string ReportTitle { get; private set; } = string.Empty;

        public string ReportText { get; private set; } = string.Empty;

        public IReadOnlyList<OperationsBalanceRow> Balance => _balance;

        /// <summary>Partes anteriores: "D+3 · TENSO 31 · 2 MUERTOS · 4 ALERTAS · ZI EL MÁS COMPROMETIDO".</summary>
        public IReadOnlyList<string> History => _history;

        /// <summary>Diario de la Jefatura: "D+3 12:30 · MEDIDA DE LA JEFATURA (DISPOSITIVO): …".</summary>
        public IReadOnlyList<string> Journal => _journal;

        /// <summary>"DESDE EL ENLACE: 12 MEDIDAS · 30 PROPUESTAS (8 APROBADAS, 3 DESESTIMADAS, 19 SIN OBJETO) · …".</summary>
        public string TotalsText { get; private set; } = string.Empty;

        /// <summary>"TIEMPO DEL FRENTE: ESTABLE 62 % · TENSO 25 % · CRÍTICO 9 % · DESBORDADO 4 %".</summary>
        public string TimeText { get; private set; } = string.Empty;

        public bool CanRequestReport { get; private set; }

        /// <summary>Propuesta grave pendiente o frente CRÍTICO o peor.</summary>
        public bool Alert { get; private set; }

        /// <summary>Forma del panel para la vista; se guarda hasta el siguiente refresco (0.0.91).</summary>
        public string Shape()
        {
            if (_shapeText != null) return _shapeText;

            // La misma cadena mientras la forma no cambia (0.0.91).
            _text.Begin().Add(Visible ? bool.TrueString : bool.FalseString).Add(':').Add(_sectors.Count).Add(':').Add(_delegations.Count).Add(':').Add(_proposals.Count).Add(':')
                .Add(_balance.Count).Add(':').Add(_history.Count).Add(':').Add(_journal.Count);
            return _shapeText = _shapeLast = _text.Text(_shapeLast);
        }

        /// <summary>
        /// Puerta de la parte (0.0.91): la jefatura cambia con su revisión, pero la tensión de los sectores y sus factores,
        /// la postura, el tiempo en cada valoración, el índice de hace 24 h y la edad de las propuestas cambian en el minuto
        /// sin ella. Entran por su valor; el minuto, solo mientras haya un veto o una propuesta abierta que lo muestre.
        /// </summary>
        private bool Unchanged(GameManager game, FrontOperationsState state)
        {
            long now = state.Now;
            _gate.BeginPart(game);
            _gate.AddRef(state);
            _gate.AddRef(state.Catalog);
            _gate.Add(state.Revision);
            _gate.Add((int)state.Assessment);
            _gate.Add((int)state.Pending);
            _gate.Add(state.Index);
            _gate.Add(state.IndexAgo(24, now / 60));
            _gate.Add(state.ReportRequested);
            for (int i = 0; i < state.Sectors.Count; i++)
            {
                SectorOperations s = state.Sectors[i];
                _gate.AddRef(s);
                _gate.Add(s.Tension);
                for (int k = 0; k < s.Parts.Length; k++) _gate.Add(s.Parts[k]);
                _gate.Add(s.Front.Fallen);
                _gate.Add((int)s.Front.Posture);
                _gate.Add(s.VetoUntil > now ? s.VetoUntil : -1);
            }

            for (int i = 0; i < FrontOperationsState.DelegationCount; i++) _gate.Add(state.IsDelegated((FrontDelegation)i));
            for (int i = 0; i < state.Proposals.Count; i++)
            {
                OperationsProposal p = state.Proposals[i];
                _gate.AddRef(p);
                _gate.Add(p.IsOpen);
                if (!p.IsOpen) continue;
                _gate.AddRef(p.Text);
                _gate.AddRef(p.Reason);
                _gate.Add(Math.Max(0, now - p.RaisedAt));
            }

            for (int i = 0; i < state.Reports.Count; i++) _gate.AddRef(state.Reports[i]);
            for (int i = 0; i < state.Journal.Count; i++) _gate.AddRef(state.Journal[i]);
            _gate.Add(state.TotalMeasures);
            _gate.Add(state.TotalProposals);
            _gate.Add(state.TotalApproved);
            _gate.Add(state.TotalDeclined);
            _gate.Add(state.TotalLapsed);
            _gate.Add(state.TotalRefused);
            _gate.Add(state.TotalVetoes);
            _gate.Add(state.TotalChanges);
            _gate.Add(state.TotalReports);
            long total = 0;
            for (int i = 0; i < 4; i++) total += state.MinutesIn((FrontAssessment)i);
            for (int i = 0; i < 4; i++) _gate.Add(Math.Round((total > 0 ? state.MinutesIn((FrontAssessment)i) / (double)total : 0) * 100));
            return !_gate.End();
        }

        public void Refresh(GameManager game)
        {
            FrontOperationsState state;
            if (game == null || !game.Context.Services.TryGet(out state) || !state.Configured || !state.Active)
            {
                _gate.Reset();
                _shapeText = null;
                Visible = false;
                _sectors.Clear();
                _delegations.Clear();
                _proposals.Clear();
                _balance.Clear();
                _journal.Clear();
                _journalLines.Clear();
                _history.Clear();
                return;
            }

            Visible = true;
            if (Unchanged(game, state)) return;
            _shapeText = null;
            long now = state.Now;
            Assessment = state.Assessment;
            int previous = state.IndexAgo(24, now / 60);

            // 0.0.91: los textos se componen en un búfer y conservan su cadena mientras dicen lo mismo.
            TextComposer t = _text;
            state.AddAssessmentName(t.Begin().Add("FRENTE "), state.Assessment).Add(" · ÍNDICE ").Add(state.Index, "0");
            if (previous >= 0) t.Add(" · HACE 24 H ").Add(previous, "0").Add(", ").Add(FrontOperationsState.Trend(state.Index, previous));
            if (state.Pending != state.Assessment) state.AddAssessmentName(t.Add(" · TIENDE A "), state.Pending);
            AssessmentText = t.Text(AssessmentText);
            FrontAssessmentDefinition d = state.Catalog.AssessmentOf(state.Assessment);
            Description = d != null ? d.Description : string.Empty;
            IndexFill = state.Index / 100.0;

            // Sectores de más a menos tensión; a igualdad, por su orden en el perímetro.
            Resize(_sectors, state.Sectors.Count);
            List<SectorOperations> order = _order;
            order.Clear();
            order.AddRange(state.Sectors);
            order.Sort(ByTension);
            for (int i = 0; i < order.Count; i++)
            {
                SectorOperations s = order[i];
                OperationsSectorRow row = _sectors[i];
                row.Id = s.Front.Sector.Id;
                row.Callsign = s.Callsign;
                row.Tension = s.Tension;
                row.Fill = s.Tension / 100.0;
                row.Level = state.Catalog.AssessmentFor(s.Tension);
                row.Fallen = s.Front.Fallen;
                row.Breakdown = state.AddBreakdown(t.Begin(), s).Text(row.Breakdown);
                row.Worst = i == 0 && s.Tension > 0;
                if (s.Front.Fallen)
                {
                    row.PostureText = "SIN GUARNICIÓN";
                }
                else
                {
                    t.Begin().Add("POSTURA ").Add(PerimeterState.Label(s.Front.Posture));
                    if (s.VetoUntil > now) ThreatState.AddWhen(t.Add(" · VETO DEL MANDO HASTA "), s.VetoUntil);
                    row.PostureText = t.Text(row.PostureText);
                }
            }

            Resize(_delegations, FrontOperationsState.DelegationCount);
            for (int i = 0; i < FrontOperationsState.DelegationCount; i++)
            {
                var del = (FrontDelegation)i;
                OperationsDelegationRow row = _delegations[i];
                row.Delegation = del;
                row.Name = FrontOperationsState.DelegationName(del);
                row.Text = FrontOperationsState.DelegationText(del);
                row.On = state.IsDelegated(del);
                row.StateText = row.On ? "DELEGADA EN LA JEFATURA" : "EN EL MANDO: LA JEFATURA PROPONE";
                row.ToggleLabel = row.On ? "RETIRAR" : "DELEGAR";
            }

            int open = 0;
            bool grave = false;
            for (int i = 0; i < state.Proposals.Count; i++) if (state.Proposals[i].IsOpen) open++;
            Resize(_proposals, open);
            int k = 0;
            for (int i = 0; i < state.Proposals.Count; i++)
            {
                OperationsProposal p = state.Proposals[i];
                if (!p.IsOpen) continue;
                OperationsProposalRow row = _proposals[k++];
                row.Number = p.Number;
                row.Title = t.Begin().Add("PROPUESTA ").Add(p.Number, "0").Add(" · ").Add(p.Sector.Callsign).Add(" · ").Add(FrontOperationsState.MeasureName(p.Measure)).Text(row.Title);
                row.Text = p.Text;
                row.Reason = p.Reason;
                row.Age = Retaguardia.Combat.Garrison.GarrisonState.AddMinutes(t.Begin().Add("HACE "), Math.Max(0, now - p.RaisedAt)).Text(row.Age);
                row.Grave = p.Measure == OperationsMeasure.Evacuate || p.Measure == OperationsMeasure.DepotLift;
                grave |= row.Grave;
            }

            ProposalText = open == 0
                ? "SIN PROPUESTAS PENDIENTES"
                : t.Begin().Add(open).Add(open == 1 ? " PROPUESTA PENDIENTE DEL MANDO" : " PROPUESTAS PENDIENTES DEL MANDO").Text(ProposalText);

            OperationsReport last = state.Reports.Count > 0 ? state.Reports[0] : null;
            if (last == null)
            {
                ReportTitle = "SIN PARTE DIARIO TODAVÍA: EL PRIMERO A LAS 0600";
                ReportText = string.Empty;
                Resize(_balance, 0);
            }
            else
            {
                ReportTitle = ThreatState.AddWhen(t.Begin().Add(last.Immediate ? "PARTE INMEDIATO " : "PARTE DIARIO "), last.Minute).Text(ReportTitle);
                ReportText = last.Text;
                Resize(_balance, last.Rows.Count);
                for (int i = 0; i < last.Rows.Count; i++) BindBalance(t, _balance[i], last.Rows[i]);
            }

            Resize(_history, Math.Max(0, state.Reports.Count - 1));
            for (int i = 1; i < state.Reports.Count; i++)
            {
                OperationsReport r = state.Reports[i];
                ThreatState.AddWhen(t.Begin(), r.Minute).Add(r.Immediate ? " (INMEDIATO)" : string.Empty).Add(" · ");
                state.AddAssessmentName(t, r.Assessment).Add(' ').Add(r.Index).Add(" · ");
                FrontOperationsState.AddCount(t, r.Fired).Add(" DISPAROS · ").Add(r.Killed).Add(r.Killed == 1 ? " MUERTO" : " MUERTOS").Add(" · ").Add(r.Alerts).Add(r.Alerts == 1 ? " ALERTA" : " ALERTAS");
                if (r.Falls > 0) t.Add(" · ").Add(r.Falls).Add(r.Falls == 1 ? " SECTOR PERDIDO" : " SECTORES PERDIDOS");
                if (r.Worst.Length > 0) t.Add(" · ").Add(r.Worst).Add(" EL MÁS COMPROMETIDO");
                _history[i - 1] = t.Text(_history[i - 1]);
            }

            // Cada entrada del diario conserva su línea aunque entren otras por delante (0.0.91).
            TextLines journal = _journalLines;
            journal.Begin();
            for (int i = 0; i < state.Journal.Count; i++)
            {
                OperationsEntry e = state.Journal[i];
                if (!journal.Keep(e.Minute, e.Text)) journal.Add(e.Minute, e.Text, ThreatState.AddWhen(t.Begin(), e.Minute).Add(" · ").Add(e.Text).ToString());
            }

            journal.End(_journal);

            t.Begin().Add("DESDE EL ENLACE: ").Add(state.TotalMeasures).Add(state.TotalMeasures == 1 ? " MEDIDA DE LA JEFATURA · " : " MEDIDAS DE LA JEFATURA · ")
                .Add(state.TotalProposals).Add(state.TotalProposals == 1 ? " PROPUESTA (" : " PROPUESTAS (").Add(state.TotalApproved).Add(state.TotalApproved == 1 ? " APROBADA, " : " APROBADAS, ")
                .Add(state.TotalDeclined).Add(state.TotalDeclined == 1 ? " DESESTIMADA, " : " DESESTIMADAS, ").Add(state.TotalLapsed).Add(" SIN OBJETO) · ").Add(state.TotalRefused)
                .Add(state.TotalRefused == 1 ? " NO CURSADA · " : " NO CURSADAS · ").Add(state.TotalVetoes).Add(state.TotalVetoes == 1 ? " VETO · " : " VETOS · ").Add(state.TotalChanges)
                .Add(state.TotalChanges == 1 ? " CAMBIO DE VALORACIÓN · " : " CAMBIOS DE VALORACIÓN · ").Add(state.TotalReports).Add(state.TotalReports == 1 ? " PARTE" : " PARTES");
            TotalsText = t.Text(TotalsText);
            long total = 0;
            for (int i = 0; i < 4; i++) total += state.MinutesIn((FrontAssessment)i);
            t.Begin().Add("TIEMPO DEL FRENTE DESDE EL ENLACE:");
            for (int i = 0; i < 4; i++)
            {
                double share = total > 0 ? state.MinutesIn((FrontAssessment)i) / (double)total : 0;
                state.AddAssessmentName(t.Add(i == 0 ? " " : " · "), (FrontAssessment)i).Add(' ').Add(Math.Round(share * 100), "0").Add(" %");
            }

            TimeText = t.Text(TimeText);
            CanRequestReport = !state.ReportRequested && game.State == GameState.Running;
            Alert = grave || state.Assessment >= FrontAssessment.Critical;
        }

        private static void BindBalance(TextComposer t, OperationsBalanceRow row, OperationsReportRow r)
        {
            row.Callsign = r.Callsign;
            row.Status = r.Status;
            t.Begin();
            for (int i = 0; i < 4; i++)
            {
                if (r.Minutes[i] <= 0) continue;
                if (t.Length > 0) t.Add(" · ");
                Retaguardia.Combat.Garrison.GarrisonState.AddMinutes(t.Add(StatusNames[i]).Add(' '), r.Minutes[i]);
            }

            row.TimeText = t.Length > 0 ? t.Text(row.TimeText) : StatusNames[(int)r.Status];
            row.TensionText = t.Begin().Add("TENSIÓN MEDIA ").Add(r.MeanTension).Add(", MÁXIMA ").Add(r.MaxTension).Text(row.TensionText);
            FrontOperationsState.AddCount(t.Begin(), r.Fired).Add(" DISPAROS · ").Add(r.Contacts).Add(r.Contacts == 1 ? " CONTACTO (" : " CONTACTOS (").Add(r.Close)
                .Add(r.Close == 1 ? " CERCANO) · " : " CERCANOS) · ");
            row.FightText = FrontOperationsState.AddCount(t, r.Infected).Add(" ABATIDOS").Text(row.FightText);
            t.Begin();
            if (r.Killed + r.Wounded == 0) t.Add("SIN BAJAS");
            else t.Add(r.Killed).Add(r.Killed == 1 ? " MUERTO · " : " MUERTOS · ").Add(r.Wounded).Add(r.Wounded == 1 ? " HERIDO" : " HERIDOS");
            t.Add(" · ");
            if (r.Alerts == 0) t.Add("SIN ALERTAS");
            else t.Add(r.Alerts).Add(r.Alerts == 1 ? " ALERTA" : " ALERTAS");
            row.LossText = t.Text(row.LossText);
        }

        private static void Resize<T>(List<T> list, int count) where T : class, new()
        {
            while (list.Count > count) list.RemoveAt(list.Count - 1);
            while (list.Count < count) list.Add(new T());
        }

        private static void Resize(List<string> list, int count)
        {
            while (list.Count > count) list.RemoveAt(list.Count - 1);
            while (list.Count < count) list.Add(string.Empty);
        }

        // ---------------------------------------------------------------- Órdenes

        /// <summary>Delega o retira la competencia de la fila.</summary>
        public static SetFrontDelegationCommand Toggle(GameManager game, FrontOperationsPanel panel, OperationsDelegationRow row)
        {
            if (game == null || panel == null || row == null || !panel.Visible || game.State != GameState.Running) return null;
            var cmd = new SetFrontDelegationCommand(row.Delegation, !row.On);
            game.Enqueue(cmd);
            return cmd;
        }

        public static ApproveProposalCommand Approve(GameManager game, FrontOperationsPanel panel, OperationsProposalRow row)
        {
            if (game == null || panel == null || row == null || !panel.Visible || game.State != GameState.Running) return null;
            var cmd = new ApproveProposalCommand(row.Number);
            game.Enqueue(cmd);
            return cmd;
        }

        public static DeclineProposalCommand Decline(GameManager game, FrontOperationsPanel panel, OperationsProposalRow row)
        {
            if (game == null || panel == null || row == null || !panel.Visible || game.State != GameState.Running) return null;
            var cmd = new DeclineProposalCommand(row.Number);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Pide el parte inmediato de operaciones.</summary>
        public static RequestOperationsReportCommand RequestReport(GameManager game, FrontOperationsPanel panel)
        {
            if (game == null || panel == null || !panel.Visible || !panel.CanRequestReport) return null;
            var cmd = new RequestOperationsReportCommand();
            game.Enqueue(cmd);
            return cmd;
        }
    }
}
