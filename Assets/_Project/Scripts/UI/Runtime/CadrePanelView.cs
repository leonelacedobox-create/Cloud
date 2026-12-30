using System;
using System.Collections.Generic;
using Retaguardia.Combat.Cadre;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes del panel del cuadro de veteranos.</summary>
    internal sealed class CadreActions
    {
        public Action<CadreCandidateRow> Designate;
    }

    /// <summary>
    /// Panel CUADRO DE VETERANOS de la pestaña PERSONAL (0.0.63): plazas del frente y de retaguardia con barra, reglas
    /// del cuadro y la propuesta para el repliegue (designados primero, después por experiencia), con la experiencia
    /// con la que cada hombre abriría la campaña siguiente, su situación y DESIGNAR o RETIRAR DESIGNACIÓN; los
    /// incorporados de esta campaña con su hoja de servicio y su suerte; la relación de caídos del cuadro, el diario
    /// de la sección y los totales entre campañas. Solo lee <see cref="CadreModel"/>.
    /// </summary>
    internal sealed class CadrePanelView
    {
        private readonly CadreModel _model;
        private readonly HintLine _hints;
        private readonly CadreActions _actions;
        private readonly Label _header;
        private readonly Label _inducted;
        private readonly Label _front;
        private readonly VisualElement _frontFill;
        private readonly Label _frontRule;
        private readonly VisualElement _frontHost;
        private readonly List<CandidateLine> _frontRows = new List<CandidateLine>();
        private readonly Label _rear;
        private readonly VisualElement _rearFill;
        private readonly Label _rearRule;
        private readonly VisualElement _rearHost;
        private readonly List<CandidateLine> _rearRows = new List<CandidateLine>();
        private readonly Label _feedback;
        private readonly Label _membersTitle;
        private readonly VisualElement _memberHost;
        private readonly List<MemberLine> _members = new List<MemberLine>();
        private readonly Label _memorialTitle;
        private readonly VisualElement _memorialHost;
        private readonly List<Label> _memorial = new List<Label>();
        private readonly VisualElement _journalHost;
        private readonly List<Label> _journal = new List<Label>();
        private readonly Label _totals;
        private string _shape = string.Empty;

        public CadrePanelView(CadreModel model, HintLine hints, CadreActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions ?? new CadreActions();
            VisualElement body;
            Root = Ui.Panel("CUADRO DE VETERANOS", out body, "front__panel", "personnel__panel");
            _header = Ui.Text(string.Empty, "front__heading");
            body.Add(_header);
            _inducted = Ui.Text(string.Empty, "front__line");
            hints.Attach(_inducted, () => "AL ABRIR CADA CAMPAÑA, LOS HOMBRES DEL CUADRO RELEVAN EN EL SITIO A LA DOTACIÓN INICIAL ANTES DEL PRIMER CICLO: LOS VETERANOS EN LAS PLAZAS DE JEFE Y DE TIRADOR DE MENOS EXPERIENCIA, LOS MAESTROS AL TITULAR DE MENOS EXPERIENCIA DE SU OFICIO.");
            body.Add(_inducted);
            _feedback = Ui.Text(string.Empty, "front__note");
            body.Add(_feedback);

            body.Add(Ui.Text("VETERANOS DEL FRENTE", "front__heading"));
            _front = Ui.Text(string.Empty, "front__title");
            hints.Attach(_front, () => "HOMBRES DE LA GUARNICIÓN QUE PASARÍAN CON UN REPLIEGUE ESTRATÉGICO, CON SU NOMBRE, SU EMPLEO Y SU HOJA DE SERVICIO. LOS DESIGNADOS VAN POR DELANTE; EL RESTO, POR EXPERIENCIA DE COMBATE.");
            body.Add(_front);
            VisualElement bar = Ui.Box("front__bar");
            _frontFill = Ui.Box("front__fill", "personnel__fill");
            bar.Add(_frontFill);
            body.Add(bar);
            _frontRule = Ui.Text(string.Empty, "front__note");
            body.Add(_frontRule);
            _frontHost = Ui.Box("front__rows");
            body.Add(_frontHost);

            body.Add(Ui.Text("MAESTROS DE RETAGUARDIA", "front__heading"));
            _rear = Ui.Text(string.Empty, "front__title");
            hints.Attach(_rear, () => "EL EFECTIVO MÁS ANTIGUO DE CADA OFICIO PASA CON EL REPLIEGUE Y CONSERVA SUS DÍAS DE OFICIO MÁS EL CURSO DE MAESTRÍA: SU GRADO RINDE DESDE EL PRIMER MINUTO DE LA CAMPAÑA SIGUIENTE.");
            body.Add(_rear);
            bar = Ui.Box("front__bar");
            _rearFill = Ui.Box("front__fill", "personnel__fill");
            bar.Add(_rearFill);
            body.Add(bar);
            _rearRule = Ui.Text(string.Empty, "front__note");
            body.Add(_rearRule);
            _rearHost = Ui.Box("front__rows");
            body.Add(_rearHost);

            _membersTitle = Ui.Text("INCORPORADOS EN ESTA CAMPAÑA", "front__heading");
            body.Add(_membersTitle);
            _memberHost = Ui.Box("front__contacts");
            body.Add(_memberHost);
            _memorialTitle = Ui.Text("RELACIÓN DE CAÍDOS DEL CUADRO", "front__heading");
            body.Add(_memorialTitle);
            _memorialHost = Ui.Box("front__contacts");
            body.Add(_memorialHost);
            body.Add(Ui.Text("DIARIO DE LA SECCIÓN DE PERSONAL", "front__heading"));
            _journalHost = Ui.Box("front__contacts");
            body.Add(_journalHost);
            _totals = Ui.Text(string.Empty, "front__note");
            body.Add(_totals);
        }

        public VisualElement Root { get; }

        private void Rebuild(CadreModel m)
        {
            Lines(_frontHost, _frontRows, m.Front.Count, i => i < _model.Front.Count ? _model.Front[i] : null);
            Lines(_rearHost, _rearRows, m.Rear.Count, i => i < _model.Rear.Count ? _model.Rear[i] : null);
            _memberHost.Clear();
            _members.Clear();
            for (int i = 0; i < m.Members.Count; i++)
            {
                var line = new MemberLine();
                _members.Add(line);
                _memberHost.Add(line.Root);
            }

            Labels(_memorialHost, _memorial, m.Memorial.Count);
            Labels(_journalHost, _journal, m.Journal.Count);
        }

        private void Lines(VisualElement host, List<CandidateLine> lines, int count, Func<int, CadreCandidateRow> get)
        {
            host.Clear();
            lines.Clear();
            for (int i = 0; i < count; i++)
            {
                int index = i;
                var line = new CandidateLine(this, () => get(index));
                lines.Add(line);
                host.Add(line.Root);
            }
        }

        private static void Labels(VisualElement host, List<Label> labels, int count)
        {
            host.Clear();
            labels.Clear();
            for (int i = 0; i < count; i++)
            {
                Label l = Ui.Text(string.Empty, "front__contact");
                labels.Add(l);
                host.Add(l);
            }
        }

        public void Refresh()
        {
            CadreModel m = _model;
            Root.style.display = m.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!m.Visible) return;
            string shape = m.Shape();
            if (shape != _shape)
            {
                _shape = shape;
                Rebuild(m);
            }

            Ui.SetText(_header, m.HeaderText);
            Ui.SetText(_inducted, m.InductedText);
            Ui.SetText(_feedback, m.Feedback);
            _feedback.style.display = m.Feedback.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_front, m.FrontText);
            Ui.SetWidthPercent(_frontFill, m.FrontFill);
            Ui.SetText(_frontRule, m.FrontRuleText);
            Ui.SetText(_rear, m.RearText);
            Ui.SetWidthPercent(_rearFill, m.RearFill);
            Ui.SetText(_rearRule, m.RearRuleText);
            for (int i = 0; i < _frontRows.Count; i++) _frontRows[i].Bind();
            for (int i = 0; i < _rearRows.Count; i++) _rearRows[i].Bind();
            _membersTitle.style.display = m.Members.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _members.Count && i < m.Members.Count; i++) _members[i].Bind(m.Members[i]);
            _memorialTitle.style.display = m.Memorial.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _memorial.Count && i < m.Memorial.Count; i++) Ui.SetText(_memorial[i], m.Memorial[i]);
            for (int i = 0; i < _journal.Count && i < m.Journal.Count; i++) Ui.SetText(_journal[i], m.Journal[i]);
            Ui.SetText(_totals, m.TotalsText);
        }

        private sealed class CandidateLine
        {
            private readonly Func<CadreCandidateRow> _current;
            private readonly Label _title;
            private readonly Label _detail;
            private readonly Label _experience;
            private readonly Label _status;
            private readonly Button _designate;

            public CandidateLine(CadrePanelView view, Func<CadreCandidateRow> current)
            {
                _current = current;
                Root = Ui.Box("front__row", "research__file");
                _title = Ui.Text(string.Empty, "front__title");
                Root.Add(_title);
                _detail = Ui.Text(string.Empty, "front__line");
                Root.Add(_detail);
                _experience = Ui.Text(string.Empty, "front__note");
                Root.Add(_experience);
                _status = Ui.Text(string.Empty, "front__line");
                Root.Add(_status);
                VisualElement buttons = Ui.Box("front__postures");
                _designate = Ui.Command("DESIGNAR", () =>
                {
                    CadreCandidateRow r = _current();
                    if (r != null && r.CanAct) view._actions.Designate?.Invoke(r);
                }, "front__button");
                view._hints.Attach(_designate, () =>
                {
                    CadreCandidateRow r = _current();
                    if (r == null) return string.Empty;
                    if (!r.CanAct) return r.Reason + ".";
                    return r.Designated
                        ? "RETIRA LA DESIGNACIÓN: LA PLAZA VUELVE AL ORDEN DE EXPERIENCIA."
                        : "DESIGNA A " + r.Name + " PARA EL CUADRO: PASARÁ CON EL REPLIEGUE POR DELANTE DE LOS DEMÁS, AUNQUE TENGA MENOS EXPERIENCIA.";
                });
                buttons.Add(_designate);
                Root.Add(buttons);
            }

            public VisualElement Root { get; }

            public void Bind()
            {
                CadreCandidateRow r = _current();
                Root.style.display = r != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (r == null) return;
                Ui.SetText(_title, r.Name + " · " + r.ServiceText);
                Ui.SetText(_detail, r.Detail);
                Ui.SetText(_experience, r.ExperienceText);
                Ui.SetText(_status, r.StatusText);
                Ui.Toggle(_status, "front__sts--green", r.Selected);
                Ui.Toggle(_status, "front__sts--amber", r.Wounded);
                Ui.Toggle(Root, "research__file--locked", !r.Selected);
                _designate.text = r.ActionLabel;
                _designate.SetEnabled(r.CanAct);
            }
        }

        private sealed class MemberLine
        {
            private readonly Label _title;
            private readonly Label _service;
            private readonly Label _status;

            public MemberLine()
            {
                Root = Ui.Box("front__row");
                _title = Ui.Text(string.Empty, "front__line");
                Root.Add(_title);
                _service = Ui.Text(string.Empty, "front__note");
                Root.Add(_service);
                _status = Ui.Text(string.Empty, "front__note");
                Root.Add(_status);
            }

            public VisualElement Root { get; }

            public void Bind(CadreMemberRow r)
            {
                Ui.SetText(_title, r.Name + " · " + r.Post);
                Ui.SetText(_service, r.ServiceText);
                Ui.SetText(_status, r.StatusText);
                Ui.Toggle(_status, "front__sts--red", r.Fate == CadreFate.Fallen);
                Ui.Toggle(_status, "front__sts--amber", r.Fate == CadreFate.Evacuated || r.Fate == CadreFate.Discharged);
            }
        }
    }
}
