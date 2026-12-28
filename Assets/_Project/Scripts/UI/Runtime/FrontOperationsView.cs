using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Modo "JEFATURA DE OPERACIONES" de la pestaña FRENTE (0.0.55): valoración del frente con su índice,
    /// tendencia y reparto del tiempo; la tensión de cada sector con su desglose y su postura; las cuatro
    /// competencias delegables con DELEGAR o RETIRAR; las propuestas pendientes con APROBAR y DESESTIMAR; el
    /// último parte de operaciones con el balance de 24 h por sector y PARTE INMEDIATO; partes anteriores,
    /// diario de la Jefatura y totales. Solo lee <see cref="FrontOperationsPanel"/> y entrega las órdenes a
    /// <see cref="FrontActions"/>.
    /// </summary>
    internal sealed class FrontOperationsView
    {
        private readonly PerimeterModel _model;
        private readonly HintLine _hints;
        private readonly FrontActions _actions;
        private readonly Label _assessment;
        private readonly VisualElement _indexFill;
        private readonly Label _description;
        private readonly Label _time;
        private readonly VisualElement _sectorHost;
        private readonly List<SectorLine> _sectors = new List<SectorLine>();
        private readonly VisualElement _delegationHost;
        private readonly List<DelegationLine> _delegations = new List<DelegationLine>();
        private readonly Label _proposalText;
        private readonly VisualElement _proposalHost;
        private readonly List<ProposalBlock> _proposals = new List<ProposalBlock>();
        private readonly Label _reportTitle;
        private readonly Label _reportText;
        private readonly Button _request;
        private readonly VisualElement _balanceHost;
        private readonly List<BalanceLine> _balance = new List<BalanceLine>();
        private readonly VisualElement _historyHost;
        private readonly List<Label> _history = new List<Label>();
        private readonly VisualElement _journalHost;
        private readonly List<Label> _journal = new List<Label>();
        private readonly Label _totals;
        private string _shape = string.Empty;

        public FrontOperationsView(PerimeterModel model, HintLine hints, FrontActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions;
            ScrollView scroll = Ui.Scroll("front__staff");
            Root = scroll;
            VisualElement host = scroll.contentContainer;

            VisualElement body;
            host.Add(Ui.Panel("VALORACIÓN DEL FRENTE", out body, "front__panel", "front__panel--staff"));
            _assessment = Ui.Text(string.Empty, "front__title");
            hints.Attach(_assessment, () => "ÍNDICE DEL FRENTE: 60 % LA TENSIÓN DEL SECTOR MÁS COMPROMETIDO Y 40 % LA MEDIA DE LOS SEIS. LA VALORACIÓN CAMBIA CUANDO EL NUEVO ESCALÓN SE MANTIENE 30 MIN."
                + " TENSIÓN DE UN SECTOR: ESTADO, TIEMPO RESTANTE DE COMBATE, AMENAZA, HOMBRES EN POSICIÓN Y ESCUADRAS AGOTADAS; UN SECTOR CAÍDO VALE 100.");
            body.Add(_assessment);
            VisualElement bar = Ui.Box("front__bar");
            _indexFill = Ui.Box("front__fill", "front__fill--staff");
            bar.Add(_indexFill);
            body.Add(bar);
            _description = Ui.Text(string.Empty, "front__note");
            body.Add(_description);
            _time = Ui.Text(string.Empty, "front__note");
            body.Add(_time);
            body.Add(Ui.Text("TENSIÓN POR SECTOR", "front__heading"));
            _sectorHost = Ui.Box("front__rows");
            body.Add(_sectorHost);

            host.Add(Ui.Panel("COMPETENCIAS DE LA JEFATURA", out body, "front__panel"));
            Label note = Ui.Text("LO DELEGADO LO DECIDE LA JEFATURA CADA 30 MIN; LO DEMÁS LO PROPONE AL MANDO. LA EVACUACIÓN TOTAL SIEMPRE LA ORDENA EL MANDO.", "front__note");
            body.Add(note);
            _delegationHost = Ui.Box("front__rows");
            body.Add(_delegationHost);

            host.Add(Ui.Panel("PROPUESTAS AL MANDO", out body, "front__panel"));
            _proposalText = Ui.Text(string.Empty, "front__title");
            hints.Attach(_proposalText, () => "UNA PROPUESTA APROBADA SE CURSA EN EL ACTO; DESESTIMADA, LA JEFATURA NO LA REPITE EN ESE SECTOR EN 12 H. SI LA SITUACIÓN CAMBIA, QUEDA SIN OBJETO.");
            body.Add(_proposalText);
            _proposalHost = Ui.Box("front__rows");
            body.Add(_proposalHost);

            host.Add(Ui.Panel("PARTE DE OPERACIONES", out body, "front__panel"));
            _reportTitle = Ui.Text(string.Empty, "front__heading");
            body.Add(_reportTitle);
            _reportText = Ui.Text(string.Empty, "front__line");
            body.Add(_reportText);
            _request = Ui.Command("PARTE INMEDIATO", () => _actions.RequestOperationsReport?.Invoke(), "front__button");
            hints.Attach(_request, () => "LA JEFATURA DA EN EL ACTO EL PARTE CON EL LIBRO DESDE LAS 0600, SIN CERRARLO: EL PARTE DIARIO SALE IGUAL A SU HORA.");
            body.Add(_request);
            body.Add(Ui.Text("BALANCE DE 24 H POR SECTOR", "front__heading"));
            _balanceHost = Ui.Box("front__rows");
            body.Add(_balanceHost);
            body.Add(Ui.Text("PARTES ANTERIORES", "front__heading"));
            _historyHost = Ui.Box("front__contacts");
            body.Add(_historyHost);

            host.Add(Ui.Panel("DIARIO DE LA JEFATURA", out body, "front__panel"));
            _journalHost = Ui.Box("front__contacts");
            body.Add(_journalHost);
            _totals = Ui.Text(string.Empty, "front__note");
            body.Add(_totals);
        }

        public VisualElement Root { get; }

        private void Rebuild(FrontOperationsPanel p)
        {
            _sectorHost.Clear();
            _sectors.Clear();
            for (int i = 0; i < p.Sectors.Count; i++)
            {
                var line = new SectorLine();
                _sectors.Add(line);
                _sectorHost.Add(line.Root);
            }

            _delegationHost.Clear();
            _delegations.Clear();
            for (int i = 0; i < p.Delegations.Count; i++)
            {
                int index = i;
                var line = new DelegationLine(() => index < _model.Operations.Delegations.Count ? _model.Operations.Delegations[index] : null, _actions, _hints);
                _delegations.Add(line);
                _delegationHost.Add(line.Root);
            }

            _proposalHost.Clear();
            _proposals.Clear();
            for (int i = 0; i < p.Proposals.Count; i++)
            {
                int index = i;
                var block = new ProposalBlock(() => index < _model.Operations.Proposals.Count ? _model.Operations.Proposals[index] : null, _actions, _hints);
                _proposals.Add(block);
                _proposalHost.Add(block.Root);
            }

            _balanceHost.Clear();
            _balance.Clear();
            for (int i = 0; i < p.Balance.Count; i++)
            {
                var line = new BalanceLine();
                _balance.Add(line);
                _balanceHost.Add(line.Root);
            }

            Lines(_historyHost, _history, p.History.Count);
            Lines(_journalHost, _journal, p.Journal.Count);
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

        public void Bind()
        {
            FrontOperationsPanel p = _model.Operations;
            Root.style.display = p.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!p.Visible) return;
            string shape = p.Shape();
            if (shape != _shape)
            {
                _shape = shape;
                Rebuild(p);
            }

            Ui.SetText(_assessment, p.AssessmentText);
            Level(_assessment, p.Assessment);
            Ui.SetWidthPercent(_indexFill, p.IndexFill);
            Level(_indexFill, p.Assessment);
            Ui.SetText(_description, p.Description);
            Ui.SetText(_time, p.TimeText);
            for (int i = 0; i < _sectors.Count && i < p.Sectors.Count; i++) _sectors[i].Bind(p.Sectors[i]);
            for (int i = 0; i < _delegations.Count && i < p.Delegations.Count; i++) _delegations[i].Bind(p.Delegations[i]);
            Ui.SetText(_proposalText, p.ProposalText);
            Ui.Toggle(_proposalText, "front__sts--amber", p.Proposals.Count > 0);
            for (int i = 0; i < _proposals.Count && i < p.Proposals.Count; i++) _proposals[i].Bind(p.Proposals[i]);
            Ui.SetText(_reportTitle, p.ReportTitle);
            Ui.SetText(_reportText, p.ReportText);
            _reportText.style.display = p.ReportText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _request.SetEnabled(p.CanRequestReport);
            for (int i = 0; i < _balance.Count && i < p.Balance.Count; i++) _balance[i].Bind(p.Balance[i]);
            for (int i = 0; i < _history.Count && i < p.History.Count; i++) Ui.SetText(_history[i], p.History[i]);
            for (int i = 0; i < _journal.Count && i < p.Journal.Count; i++) Ui.SetText(_journal[i], p.Journal[i]);
            Ui.SetText(_totals, p.TotalsText);
        }

        private static void Level(VisualElement e, FrontAssessment level)
        {
            Ui.Toggle(e, "front__sts--green", level == FrontAssessment.Stable);
            Ui.Toggle(e, "front__sts--amber", level == FrontAssessment.Tense);
            Ui.Toggle(e, "front__sts--red", level >= FrontAssessment.Critical);
            Ui.Toggle(e, "front__staff--overrun", level == FrontAssessment.Overrun);
        }

        private sealed class SectorLine
        {
            private readonly Label _title;
            private readonly VisualElement _fill;
            private readonly Label _detail;

            public SectorLine()
            {
                Root = Ui.Box("front__staff-sector");
                _title = Ui.Text(string.Empty, "front__line");
                Root.Add(_title);
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill", "front__fill--staff");
                bar.Add(_fill);
                Root.Add(bar);
                _detail = Ui.Text(string.Empty, "front__note");
                Root.Add(_detail);
            }

            public VisualElement Root { get; }

            public void Bind(OperationsSectorRow row)
            {
                Ui.SetText(_title, row.Callsign + " · TENSIÓN " + row.Tension + (row.Worst ? " · EL MÁS COMPROMETIDO" : string.Empty));
                Ui.SetWidthPercent(_fill, row.Fill);
                Level(_fill, row.Level);
                Level(_title, row.Level);
                Ui.SetText(_detail, row.Breakdown + " · " + row.PostureText);
                Ui.Toggle(Root, "front__staff-sector--fallen", row.Fallen);
            }
        }

        private sealed class DelegationLine
        {
            private readonly System.Func<OperationsDelegationRow> _current;
            private readonly Label _title;
            private readonly Label _text;
            private readonly Button _button;

            public DelegationLine(System.Func<OperationsDelegationRow> current, FrontActions actions, HintLine hints)
            {
                _current = current;
                Root = Ui.Box("front__evac-plan");
                _title = Ui.Text(string.Empty, "front__line");
                Root.Add(_title);
                _text = Ui.Text(string.Empty, "front__note");
                Root.Add(_text);
                _button = Ui.Command(string.Empty, () =>
                {
                    OperationsDelegationRow row = _current();
                    if (row != null) actions.ToggleDelegation?.Invoke(row);
                }, "front__button");
                hints.Attach(_button, () =>
                {
                    OperationsDelegationRow row = _current();
                    return row == null ? string.Empty : row.On ? "LAS MEDIDAS DE " + row.Name + " VUELVEN A SER PROPUESTAS QUE EL MANDO APRUEBA." : "LA JEFATURA TOMA SOLA LAS MEDIDAS DE " + row.Name + ": " + row.Text + ".";
                });
                Root.Add(_button);
            }

            public VisualElement Root { get; }

            public void Bind(OperationsDelegationRow row)
            {
                Ui.SetText(_title, row.Name + " · " + row.StateText);
                Ui.SetText(_text, row.Text);
                if (_button.text != row.ToggleLabel) _button.text = row.ToggleLabel;
                Ui.Toggle(_button, "front__button--active", row.On);
                Ui.Toggle(Root, "front__staff-delegated", row.On);
            }
        }

        private sealed class ProposalBlock
        {
            private readonly System.Func<OperationsProposalRow> _current;
            private readonly Label _title;
            private readonly Label _text;
            private readonly Label _reason;

            public ProposalBlock(System.Func<OperationsProposalRow> current, FrontActions actions, HintLine hints)
            {
                _current = current;
                Root = Ui.Box("front__evac-plan");
                _title = Ui.Text(string.Empty, "front__heading");
                Root.Add(_title);
                _text = Ui.Text(string.Empty, "front__line");
                Root.Add(_text);
                _reason = Ui.Text(string.Empty, "front__note");
                Root.Add(_reason);
                VisualElement buttons = Ui.Box("front__modes");
                Button approve = Ui.Command("APROBAR", () =>
                {
                    OperationsProposalRow row = _current();
                    if (row != null) actions.ApproveProposal?.Invoke(row);
                }, "front__button");
                hints.Attach(approve, () => "LA MEDIDA SE CURSA EN EL ACTO CON LOS MEDIOS DE AHORA; SI YA NO PROCEDE, LA PROPUESTA QUEDA SIN OBJETO.");
                buttons.Add(approve);
                Button decline = Ui.Command("DESESTIMAR", () =>
                {
                    OperationsProposalRow row = _current();
                    if (row != null) actions.DeclineProposal?.Invoke(row);
                }, "front__button");
                hints.Attach(decline, () => "LA JEFATURA NO VUELVE A PROPONER ESTA MEDIDA EN EL SECTOR EN 12 H.");
                buttons.Add(decline);
                Root.Add(buttons);
            }

            public VisualElement Root { get; }

            public void Bind(OperationsProposalRow row)
            {
                Ui.SetText(_title, row.Title + " · " + row.Age);
                Ui.SetText(_text, row.Text);
                Ui.SetText(_reason, "MOTIVO: " + row.Reason);
                Ui.Toggle(Root, "front__evac-plan--cede", row.Grave);
            }
        }

        private sealed class BalanceLine
        {
            private readonly Label _title;
            private readonly Label _fight;
            private readonly Label _losses;

            public BalanceLine()
            {
                Root = Ui.Box("front__staff-sector");
                _title = Ui.Text(string.Empty, "front__line");
                Root.Add(_title);
                _fight = Ui.Text(string.Empty, "front__note");
                Root.Add(_fight);
                _losses = Ui.Text(string.Empty, "front__note");
                Root.Add(_losses);
            }

            public VisualElement Root { get; }

            public void Bind(OperationsBalanceRow row)
            {
                Ui.SetText(_title, row.Callsign + " · " + row.TimeText + " · " + row.TensionText);
                Ui.Toggle(_title, "front__sts--green", row.Status == SectorStatus.Green);
                Ui.Toggle(_title, "front__sts--amber", row.Status == SectorStatus.Amber);
                Ui.Toggle(_title, "front__sts--red", row.Status >= SectorStatus.Red);
                Ui.SetText(_fight, row.FightText);
                Ui.SetText(_losses, row.LossText);
                Ui.Toggle(_losses, "front__sts--red", !row.LossText.StartsWith("SIN BAJAS", System.StringComparison.Ordinal));
            }
        }
    }
}
