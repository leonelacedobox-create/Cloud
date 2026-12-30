using System.Collections.Generic;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Panel "SECCIÓN DE RECONOCIMIENTO" de la pestaña FRENTE (0.0.67): equipos con sus aptos, heridos y vacantes; la
    /// información de cada sector con su barra de valor, su vigencia, sus efectos, la misión en curso y el plan; las
    /// misiones del catálogo para el sector seleccionado con ORDENAR y PLAN; las misiones en curso con su avance y
    /// REPLEGAR; diario y totales. Solo lee <see cref="ReconPanel"/> y entrega las órdenes a <see cref="FrontActions"/>.
    /// </summary>
    internal sealed class ReconPanelView
    {
        private readonly PerimeterModel _model;
        private readonly HintLine _hints;
        private readonly FrontActions _actions;
        private readonly Label _header;
        private readonly Label _rule;
        private readonly Label _feedback;
        private readonly VisualElement _teamHost;
        private readonly List<Label> _teams = new List<Label>();
        private readonly VisualElement _sectorHost;
        private readonly List<SectorBlock> _sectors = new List<SectorBlock>();
        private readonly Label _choiceHeading;
        private readonly VisualElement _choiceHost;
        private readonly List<ChoiceBlock> _choices = new List<ChoiceBlock>();
        private readonly Label _noMissions;
        private readonly VisualElement _missionHost;
        private readonly List<MissionBlock> _missions = new List<MissionBlock>();
        private readonly VisualElement _journalHost;
        private readonly List<Label> _journal = new List<Label>();
        private readonly Label _totals;
        private string _shape = string.Empty;

        public ReconPanelView(PerimeterModel model, HintLine hints, FrontActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions;
            VisualElement body;
            Root = Ui.Panel("SECCIÓN DE RECONOCIMIENTO", out body, "front__panel", "front__panel--recon");
            _header = Ui.Text(string.Empty, "front__title");
            hints.Attach(_header, () => "EQUIPOS DE CUATRO HOMBRES QUE SALEN MÁS ALLÁ DE LOS ACCESOS. LA INFORMACIÓN DE UN SECTOR PIERDE VALOR CON LAS HORAS; MIENTRAS VALE, ADELANTA"
                + " EL PREAVISO DE UNA HORDA SOBRE EL SECTOR Y MEJORA LA VIGILANCIA DE SUS ACCESOS. LAS PATRULLAS NOCTURNAS Y LOS OBSERVATORIOS DESCUBREN LA HORDA EN FORMACIÓN.");
            body.Add(_header);
            _rule = Ui.Text(string.Empty, "front__note");
            body.Add(_rule);
            _feedback = Ui.Text(string.Empty, "front__note");
            body.Add(_feedback);
            _teamHost = Ui.Box("front__contacts");
            body.Add(_teamHost);

            body.Add(Ui.Text("INFORMACIÓN POR SECTOR", "front__heading"));
            _sectorHost = Ui.Box("front__rows");
            body.Add(_sectorHost);

            _choiceHeading = Ui.Text(string.Empty, "front__heading");
            body.Add(_choiceHeading);
            _choiceHost = Ui.Box("front__rows");
            body.Add(_choiceHost);

            body.Add(Ui.Text("MISIONES EN CURSO", "front__heading"));
            _noMissions = Ui.Text("SIN MISIONES EN CURSO", "front__note");
            body.Add(_noMissions);
            _missionHost = Ui.Box("front__rows");
            body.Add(_missionHost);

            body.Add(Ui.Text("DIARIO DE LA SECCIÓN", "front__heading"));
            _journalHost = Ui.Box("front__contacts");
            body.Add(_journalHost);
            _totals = Ui.Text(string.Empty, "front__note");
            body.Add(_totals);
        }

        public VisualElement Root { get; }

        private void Rebuild(ReconPanel p)
        {
            _teamHost.Clear();
            _teams.Clear();
            for (int i = 0; i < p.Teams.Count; i++)
            {
                Label line = Ui.Text(string.Empty, "front__line");
                _teams.Add(line);
                _teamHost.Add(line);
            }

            _sectorHost.Clear();
            _sectors.Clear();
            for (int i = 0; i < p.Sectors.Count; i++)
            {
                var block = new SectorBlock();
                _sectors.Add(block);
                _sectorHost.Add(block.Root);
            }

            _choiceHost.Clear();
            _choices.Clear();
            for (int i = 0; i < p.Choices.Count; i++)
            {
                int index = i;
                var block = new ChoiceBlock(() => index < _model.Recon.Choices.Count ? _model.Recon.Choices[index] : null, _actions, _hints);
                _choices.Add(block);
                _choiceHost.Add(block.Root);
            }

            _missionHost.Clear();
            _missions.Clear();
            for (int i = 0; i < p.Missions.Count; i++)
            {
                int index = i;
                var block = new MissionBlock(() => index < _model.Recon.Missions.Count ? _model.Recon.Missions[index] : null, _actions, _hints);
                _missions.Add(block);
                _missionHost.Add(block.Root);
            }

            _journalHost.Clear();
            _journal.Clear();
            for (int i = 0; i < p.Journal.Count; i++)
            {
                Label line = Ui.Text(string.Empty, "front__contact");
                _journal.Add(line);
                _journalHost.Add(line);
            }
        }

        public void Bind()
        {
            ReconPanel p = _model.Recon;
            Root.style.display = p.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!p.Visible) return;
            string shape = p.Teams.Count + "." + p.Sectors.Count + "." + p.Choices.Count + "." + p.Missions.Count + "." + p.Journal.Count;
            if (shape != _shape)
            {
                _shape = shape;
                Rebuild(p);
            }

            Ui.SetText(_header, p.HeaderText);
            Ui.SetText(_rule, p.RuleText);
            Ui.SetText(_feedback, p.Feedback);
            _feedback.style.display = p.Feedback.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _teams.Count && i < p.Teams.Count; i++) Ui.SetText(_teams[i], p.Teams[i]);
            for (int i = 0; i < _sectors.Count && i < p.Sectors.Count; i++) _sectors[i].Bind(p.Sectors[i]);
            Ui.SetText(_choiceHeading, p.SelectedCallsign.Length > 0 ? "MISIONES SOBRE " + p.SelectedCallsign : "MISIONES");
            for (int i = 0; i < _choices.Count && i < p.Choices.Count; i++) _choices[i].Bind(p.Choices[i]);
            _noMissions.style.display = p.Missions.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _missions.Count && i < p.Missions.Count; i++) _missions[i].Bind(p.Missions[i]);
            for (int i = 0; i < _journal.Count && i < p.Journal.Count; i++) Ui.SetText(_journal[i], p.Journal[i]);
            Ui.SetText(_totals, p.TotalsText);
        }

        private static void Show(Label label, string text)
        {
            Ui.SetText(label, text);
            label.style.display = text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private sealed class SectorBlock
        {
            private readonly Label _title;
            private readonly VisualElement _fill;
            private readonly Label _detail;
            private readonly Label _effect;
            private readonly Label _mission;

            public SectorBlock()
            {
                Root = Ui.Box("front__recon-sector");
                _title = Ui.Text(string.Empty, "front__line");
                Root.Add(_title);
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill", "front__fill--recon");
                bar.Add(_fill);
                Root.Add(bar);
                _detail = Ui.Text(string.Empty, "front__note");
                Root.Add(_detail);
                _effect = Ui.Text(string.Empty, "front__note");
                Root.Add(_effect);
                _mission = Ui.Text(string.Empty, "front__note");
                Root.Add(_mission);
            }

            public VisualElement Root { get; }

            public void Bind(ReconSectorRow row)
            {
                Ui.SetText(_title, row.Callsign + " · " + row.LevelText + (row.PlanText.Length > 0 ? " · " + row.PlanText : string.Empty));
                Ui.SetWidthPercent(_fill, row.Value);
                Ui.Toggle(_fill, "front__fill--weak", row.Stale);
                Show(_detail, row.DetailText);
                Show(_effect, row.EffectText);
                Show(_mission, row.MissionText);
                Ui.Toggle(Root, "front__recon-sector--selected", row.Selected);
                Ui.Toggle(Root, "front__recon-sector--current", row.Current);
                Ui.Toggle(Root, "front__recon-sector--fallen", row.Fallen);
            }
        }

        private sealed class ChoiceBlock
        {
            private readonly System.Func<ReconChoiceRow> _current;
            private readonly Label _label;
            private readonly Label _terms;
            private readonly Label _note;
            private readonly Button _order;
            private readonly Button _plan;

            public ChoiceBlock(System.Func<ReconChoiceRow> current, FrontActions actions, HintLine hints)
            {
                _current = current;
                Root = Ui.Box("front__recon-choice");
                _label = Ui.Text(string.Empty, "front__line");
                Root.Add(_label);
                _terms = Ui.Text(string.Empty, "front__note");
                Root.Add(_terms);
                _note = Ui.Text(string.Empty, "front__note");
                Root.Add(_note);
                VisualElement buttons = Ui.Box("front__buttons");
                _order = Ui.Command("ORDENAR", () =>
                {
                    ReconChoiceRow row = _current();
                    if (row != null && row.CanOrder) actions.OrderRecon?.Invoke(row);
                }, "front__button");
                hints.Attach(_order, () =>
                {
                    ReconChoiceRow row = _current();
                    if (row == null) return string.Empty;
                    return row.Label + ": " + row.Description + (row.Reason.Length > 0 ? " · " + row.Reason : string.Empty);
                });
                buttons.Add(_order);
                _plan = Ui.Command("PLAN", () =>
                {
                    ReconChoiceRow row = _current();
                    if (row != null && row.Plannable) actions.ToggleReconPlan?.Invoke(row);
                }, "front__button");
                hints.Attach(_plan, () =>
                {
                    ReconChoiceRow row = _current();
                    if (row == null) return string.Empty;
                    return row.IsPlan ? "RETIRA EL PLAN DE RECONOCIMIENTO DEL SECTOR."
                        : "LA MISIÓN SALE SOLA, A LA HORA EN PUNTO, CADA VEZ QUE LA INFORMACIÓN DEL SECTOR BAJA DEL UMBRAL Y HAY EQUIPO, HORAS DE SALIDA Y COSTE EN BASE CENTRAL.";
                });
                buttons.Add(_plan);
                Root.Add(buttons);
            }

            public VisualElement Root { get; }

            public void Bind(ReconChoiceRow row)
            {
                Ui.SetText(_label, row.Label);
                Ui.SetText(_terms, row.TermsText);
                Show(_note, row.NoteText + (row.Reason.Length > 0 ? " · " + row.Reason : string.Empty));
                _order.SetEnabled(row.CanOrder);
                _plan.style.display = row.Plannable ? DisplayStyle.Flex : DisplayStyle.None;
                string plan = row.IsPlan ? "RETIRAR PLAN" : "PLAN";
                if (_plan.text != plan) _plan.text = plan;
                Ui.Toggle(Root, "front__recon-choice--blocked", !row.CanOrder);
                Ui.Toggle(Root, "front__recon-choice--plan", row.IsPlan);
            }
        }

        private sealed class MissionBlock
        {
            private readonly System.Func<ReconMissionRow> _current;
            private readonly Label _title;
            private readonly VisualElement _fill;
            private readonly Label _status;
            private readonly Button _recall;

            public MissionBlock(System.Func<ReconMissionRow> current, FrontActions actions, HintLine hints)
            {
                _current = current;
                Root = Ui.Box("front__recon-mission");
                _title = Ui.Text(string.Empty, "front__line");
                Root.Add(_title);
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill", "front__fill--recon");
                bar.Add(_fill);
                Root.Add(bar);
                _status = Ui.Text(string.Empty, "front__note");
                Root.Add(_status);
                _recall = Ui.Command("REPLEGAR", () =>
                {
                    ReconMissionRow row = _current();
                    if (row != null && row.CanRecall) actions.RecallRecon?.Invoke(row);
                }, "front__button", "front__button--warning");
                hints.Attach(_recall, () => "LA MISIÓN VUELVE EN EL ACTO CON LA PARTE DE LA INFORMACIÓN DE LO RECORRIDO. EL COSTE NO SE RECUPERA.");
                Root.Add(_recall);
            }

            public VisualElement Root { get; }

            public void Bind(ReconMissionRow row)
            {
                Ui.SetText(_title, row.Title);
                Ui.SetWidthPercent(_fill, row.Progress);
                Ui.SetText(_status, row.StatusText);
                _recall.SetEnabled(row.CanRecall);
            }
        }
    }
}
