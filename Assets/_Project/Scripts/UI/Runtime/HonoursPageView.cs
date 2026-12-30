using System;
using System.Collections.Generic;
using Retaguardia.Combat.Honours;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Pestaña HONORES (0.0.64). Columna izquierda: Junta de Recompensas (próxima junta, resumen, moral de los
    /// condecorados y el cupo de cada condecoración con su barra), propuestas en el orden en que las resolvería la junta
    /// con CONCEDER, RESERVAR o LEVANTAR RESERVA y DESESTIMAR, la respuesta a la última orden, el diario y los totales.
    /// Columna derecha: libro de hitos del mando (grados de servicio con su barra y su efecto, menciones de campaña con su
    /// condición), condecorados de la campaña con su suerte y el libro de honor de todas las campañas. Solo lee
    /// <see cref="HonoursModel"/>; las órdenes las cursa el anfitrión.
    /// </summary>
    internal sealed class HonoursPageView
    {
        private readonly HonoursModel _model;
        private readonly HintLine _hints;
        private readonly Action<HonourProposalRow, HonourAction> _order;
        private readonly Label _header;
        private readonly Label _summary;
        private readonly Label _morale;
        private readonly List<QuotaLine> _quotas = new List<QuotaLine>();
        private readonly VisualElement _quotaHost;
        private readonly Label _noProposals;
        private readonly List<ProposalLine> _proposals = new List<ProposalLine>();
        private readonly Label _feedback;
        private readonly List<Label> _journal = new List<Label>();
        private readonly Label _totals;
        private readonly Label _milestonesText;
        private readonly VisualElement _milestoneHost;
        private readonly List<MilestoneLine> _milestones = new List<MilestoneLine>();
        private readonly Label _noDecorations;
        private readonly List<DecorationLine> _decorations = new List<DecorationLine>();
        private readonly Label _noRoll;
        private readonly List<Label> _roll = new List<Label>();

        public HonoursPageView(HonoursModel model, HintLine hints, Action<HonourProposalRow, HonourAction> order)
        {
            _model = model;
            _hints = hints;
            _order = order;
            Root = Ui.Box("page-columns", "honours");

            ScrollView left = Ui.Scroll("column", "research__column");
            Root.Add(left);
            VisualElement host = left.contentContainer;
            VisualElement body;
            host.Add(Ui.Panel("JUNTA DE RECOMPENSAS", out body, "front__panel", "research__panel"));
            _header = Ui.Text(string.Empty, "front__title");
            hints.Attach(_header, () => "LA JUNTA SE REÚNE UNA VEZ POR JORNADA Y CONCEDE LAS PROPUESTAS PENDIENTES POR ORDEN DE PRECEDENCIA, DENTRO DEL CUPO DE LA CAMPAÑA. LAS RESERVADAS ESPERAN A QUE EL MANDO LEVANTE LA RESERVA.");
            body.Add(_header);
            _summary = Ui.Text(string.Empty, "front__line");
            body.Add(_summary);
            _morale = Ui.Text(string.Empty, "front__note");
            hints.Attach(_morale, () => "CADA CONDECORADO EN SERVICIO SUMA MORAL A SU ESCUADRA O A LA RETAGUARDIA, CON UN TOPE. SI CAE O CAUSA BAJA, LA DEJA DE SUMAR.");
            body.Add(_morale);
            _quotaHost = Ui.Box("front__contacts");
            body.Add(_quotaHost);

            host.Add(Ui.Panel("PROPUESTAS DE RECOMPENSA", out body, "front__panel", "research__panel"));
            body.Add(Ui.Text("LAS PROPONEN LOS JEFES DE SECTOR Y DE OFICIO POR LOS HECHOS DE LA CAMPAÑA. LA MEDALLA DE HERIDO SE CONCEDE POR DERECHO, SIN PROPUESTA NI CUPO.", "front__note"));
            _noProposals = Ui.Text("SIN PROPUESTAS PENDIENTES.", "front__note");
            body.Add(_noProposals);
            for (int i = 0; i < HonoursModel.MaxProposalRows; i++)
            {
                int index = i;
                var line = new ProposalLine(this, () => index < _model.Proposals.Count ? _model.Proposals[index] : null);
                _proposals.Add(line);
                body.Add(line.Root);
            }

            _feedback = Ui.Text(string.Empty, "front__note");
            body.Add(_feedback);

            host.Add(Ui.Panel("DIARIO DE LA JUNTA", out body, "front__panel"));
            VisualElement journal = Ui.Box("front__contacts");
            body.Add(journal);
            for (int i = 0; i < HonoursModel.MaxJournalRows; i++)
            {
                Label line = Ui.Text(string.Empty, "front__contact");
                _journal.Add(line);
                journal.Add(line);
            }

            _totals = Ui.Text(string.Empty, "front__note");
            body.Add(_totals);

            ScrollView right = Ui.Scroll("column", "research__column", "research__column--files");
            Root.Add(right);
            host = right.contentContainer;
            host.Add(Ui.Panel("LIBRO DE HITOS DEL MANDO", out body, "front__panel", "research__panel"));
            _milestonesText = Ui.Text(string.Empty, "front__title");
            hints.Attach(_milestonesText, () => "LOS GRADOS DE SERVICIO CUENTAN EN TODAS LAS CAMPAÑAS Y NO SE PIERDEN CON EL REPLIEGUE: CADA GRADO INGRESA EXPEDIENTES DE DOCTRINA Y DEJA SU EFECTO EN VIGOR. LAS MENCIONES SE GANAN UNA VEZ POR CAMPAÑA SI SE CUMPLE SU CONDICIÓN.");
            body.Add(_milestonesText);
            _milestoneHost = Ui.Box("research__branches");
            body.Add(_milestoneHost);

            host.Add(Ui.Panel("CONDECORADOS DE LA CAMPAÑA", out body, "front__panel"));
            _noDecorations = Ui.Text("NINGUNA CONDECORACIÓN CONCEDIDA EN LA CAMPAÑA.", "front__note");
            body.Add(_noDecorations);
            for (int i = 0; i < HonoursModel.MaxDecorationRows; i++)
            {
                int index = i;
                var line = new DecorationLine(this, () => index < _model.Decorations.Count ? _model.Decorations[index] : null);
                _decorations.Add(line);
                body.Add(line.Root);
            }

            host.Add(Ui.Panel("LIBRO DE HONOR", out body, "front__panel"));
            body.Add(Ui.Text("CONDECORACIONES DE TODAS LAS CAMPAÑAS, LA MÁS RECIENTE PRIMERO. EL LIBRO PASA CON EL REPLIEGUE.", "front__note"));
            _noRoll = Ui.Text("EL LIBRO DE HONOR ESTÁ EN BLANCO.", "front__note");
            body.Add(_noRoll);
            VisualElement roll = Ui.Box("front__contacts");
            body.Add(roll);
            for (int i = 0; i < HonoursModel.MaxRollRows; i++)
            {
                Label line = Ui.Text(string.Empty, "front__contact");
                _roll.Add(line);
                roll.Add(line);
            }
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            HonoursModel m = _model;
            Root.style.display = m.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!m.Visible) return;
            if (_quotas.Count != m.Quotas.Count)
            {
                _quotaHost.Clear();
                _quotas.Clear();
                for (int i = 0; i < m.Quotas.Count; i++)
                {
                    int index = i;
                    var line = new QuotaLine(() => index < _model.Quotas.Count ? _model.Quotas[index] : null);
                    _quotas.Add(line);
                    _quotaHost.Add(line.Root);
                }
            }

            if (_milestones.Count != m.Milestones.Count)
            {
                _milestoneHost.Clear();
                _milestones.Clear();
                for (int i = 0; i < m.Milestones.Count; i++)
                {
                    int index = i;
                    var line = new MilestoneLine(() => index < _model.Milestones.Count ? _model.Milestones[index] : null);
                    _milestones.Add(line);
                    _milestoneHost.Add(line.Root);
                }
            }

            Ui.SetText(_header, m.HeaderText);
            Ui.SetText(_summary, m.SummaryText);
            Ui.SetText(_morale, m.MoraleText);
            for (int i = 0; i < _quotas.Count; i++) _quotas[i].Bind();
            _noProposals.style.display = m.Proposals.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _proposals.Count; i++) _proposals[i].Bind();
            Ui.SetText(_feedback, m.Feedback);
            _feedback.style.display = m.Feedback.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Fill(_journal, m.Journal);
            Ui.SetText(_totals, m.TotalsText);
            Ui.SetText(_milestonesText, m.MilestonesText);
            for (int i = 0; i < _milestones.Count; i++) _milestones[i].Bind();
            _noDecorations.style.display = m.Decorations.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _decorations.Count; i++) _decorations[i].Bind();
            _noRoll.style.display = m.Roll.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Fill(_roll, m.Roll);
        }

        private static void Fill(List<Label> lines, IReadOnlyList<string> texts)
        {
            for (int i = 0; i < lines.Count; i++)
            {
                bool shown = i < texts.Count;
                lines[i].style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                if (shown) Ui.SetText(lines[i], texts[i]);
            }
        }

        private sealed class QuotaLine
        {
            private readonly Func<HonourQuotaRow> _current;
            private readonly Label _title;
            private readonly Label _text;
            private readonly VisualElement _bar;
            private readonly VisualElement _fill;
            private readonly Label _rule;

            public QuotaLine(Func<HonourQuotaRow> current)
            {
                _current = current;
                Root = Ui.Box("front__row", "research__file");
                _title = Ui.Text(string.Empty, "front__heading");
                Root.Add(_title);
                _text = Ui.Text(string.Empty, "front__line");
                Root.Add(_text);
                _bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill", "doctrine__fill");
                _bar.Add(_fill);
                Root.Add(_bar);
                _rule = Ui.Text(string.Empty, "front__note");
                Root.Add(_rule);
            }

            public VisualElement Root { get; }

            public void Bind()
            {
                HonourQuotaRow r = _current();
                Root.style.display = r != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (r == null) return;
                Ui.SetText(_title, r.Abbr + " · " + r.Name);
                Ui.SetText(_text, r.Text);
                Ui.Toggle(_text, "front__sts--amber", r.Spent);
                _bar.style.display = r.Automatic ? DisplayStyle.None : DisplayStyle.Flex;
                Ui.SetWidthPercent(_fill, r.Fill);
                Ui.SetText(_rule, r.RuleText);
            }
        }

        private sealed class ProposalLine
        {
            private readonly Func<HonourProposalRow> _current;
            private readonly Label _title;
            private readonly Label _citation;
            private readonly Label _raised;
            private readonly Label _status;
            private readonly Button _award;
            private readonly Button _hold;
            private readonly Button _dismiss;

            public ProposalLine(HonoursPageView view, Func<HonourProposalRow> current)
            {
                _current = current;
                Root = Ui.Box("front__row", "research__file");
                _title = Ui.Text(string.Empty, "front__title");
                Root.Add(_title);
                _citation = Ui.Text(string.Empty, "front__line");
                Root.Add(_citation);
                _raised = Ui.Text(string.Empty, "front__note");
                Root.Add(_raised);
                _status = Ui.Text(string.Empty, "front__line");
                Root.Add(_status);
                VisualElement buttons = Ui.Box("front__postures");
                _award = Ui.Command("CONCEDER", () => Act(view, HonourAction.Award), "front__button");
                view._hints.Attach(_award, () =>
                {
                    HonourProposalRow r = _current();
                    if (r == null) return string.Empty;
                    return r.CanAward ? "CONCEDE LA CONDECORACIÓN AHORA, SIN ESPERAR A LA JUNTA. CONSUME UNA DEL CUPO DE LA CAMPAÑA." : r.AwardReason + ".";
                });
                buttons.Add(_award);
                _hold = Ui.Command("RESERVAR", () => Act(view, HonourAction.Hold), "front__button");
                view._hints.Attach(_hold, () => "LA JUNTA NO RESUELVE UNA PROPUESTA RESERVADA: GUARDA EL CUPO PARA OTROS HECHOS. SE LEVANTA CON LA MISMA ORDEN.");
                buttons.Add(_hold);
                _dismiss = Ui.Command("DESESTIMAR", () => Act(view, HonourAction.Dismiss), "front__button");
                view._hints.Attach(_dismiss, () => "RETIRA LA PROPUESTA. EL MISMO HOMBRE NO VOLVERÁ A SER PROPUESTO PARA ESTA CONDECORACIÓN EN LA CAMPAÑA.");
                buttons.Add(_dismiss);
                Root.Add(buttons);
            }

            public VisualElement Root { get; }

            private void Act(HonoursPageView view, HonourAction action)
            {
                HonourProposalRow r = _current();
                if (r == null) return;
                if (action == HonourAction.Award && !r.CanAward) return;
                view._order?.Invoke(r, action);
            }

            public void Bind()
            {
                HonourProposalRow r = _current();
                Root.style.display = r != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (r == null) return;
                Ui.SetText(_title, r.Abbr + " · " + r.Name + " · " + r.Detail);
                Ui.SetText(_citation, r.Citation);
                Ui.SetText(_raised, r.RaisedText);
                Ui.SetText(_status, r.StatusText);
                Ui.Toggle(_status, "front__sts--green", r.InQuota);
                Ui.Toggle(_status, "front__sts--amber", r.Held || !r.InQuota);
                Ui.Toggle(Root, "research__file--locked", r.Held);
                _award.SetEnabled(r.CanAward);
                _hold.text = r.HoldLabel;
            }
        }

        private sealed class MilestoneLine
        {
            private readonly Func<MilestoneRow> _current;
            private readonly Label _title;
            private readonly Label _value;
            private readonly VisualElement _fill;
            private readonly Label _legend;
            private readonly Label _guard;
            private readonly Label _reward;

            public MilestoneLine(Func<MilestoneRow> current)
            {
                _current = current;
                Root = Ui.Box("front__row", "research__file");
                _title = Ui.Text(string.Empty, "front__heading");
                Root.Add(_title);
                _value = Ui.Text(string.Empty, "front__line");
                Root.Add(_value);
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill", "doctrine__fill");
                bar.Add(_fill);
                Root.Add(bar);
                _legend = Ui.Text(string.Empty, "front__note");
                Root.Add(_legend);
                _guard = Ui.Text(string.Empty, "front__line");
                Root.Add(_guard);
                _reward = Ui.Text(string.Empty, "front__note");
                Root.Add(_reward);
            }

            public VisualElement Root { get; }

            public void Bind()
            {
                MilestoneRow r = _current();
                Root.style.display = r != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (r == null) return;
                Ui.SetText(_title, r.Name + " · " + r.TierText);
                Ui.Toggle(_title, "front__sts--green", r.ReachedNow);
                Ui.SetText(_value, r.ValueText);
                Ui.SetWidthPercent(_fill, r.Fill);
                Ui.SetText(_legend, r.LegendText);
                _legend.style.display = r.LegendText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.SetText(_guard, r.GuardText);
                _guard.style.display = r.GuardText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.Toggle(_guard, "front__sts--red", r.Broken);
                Ui.SetText(_reward, r.RewardText);
                Ui.Toggle(Root, "research__file--closed", r.Maxed);
                Ui.Toggle(Root, "research__file--locked", r.Broken);
            }
        }

        private sealed class DecorationLine
        {
            private readonly Func<DecorationRow> _current;
            private readonly Label _title;
            private readonly Label _citation;
            private readonly Label _when;
            private readonly Label _status;

            public DecorationLine(HonoursPageView view, Func<DecorationRow> current)
            {
                _current = current;
                Root = Ui.Box("front__row", "research__file");
                _title = Ui.Text(string.Empty, "front__title");
                Root.Add(_title);
                _citation = Ui.Text(string.Empty, "front__line");
                Root.Add(_citation);
                _when = Ui.Text(string.Empty, "front__note");
                view._hints.Attach(_when, () => "LAS CONDECORACIONES DE LOS HOMBRES DEL CUADRO DE VETERANOS PASAN CON ELLOS A LA CAMPAÑA SIGUIENTE.");
                Root.Add(_when);
                _status = Ui.Text(string.Empty, "front__line");
                Root.Add(_status);
            }

            public VisualElement Root { get; }

            public void Bind()
            {
                DecorationRow r = _current();
                Root.style.display = r != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (r == null) return;
                Ui.SetText(_title, r.Abbr + " · " + r.Name + " · " + r.Detail);
                Ui.SetText(_citation, r.Citation);
                Ui.SetText(_when, r.WhenText);
                Ui.SetText(_status, r.StatusText);
                Ui.Toggle(_status, "front__sts--green", r.Fate == HonourFate.Serving);
                Ui.Toggle(_status, "front__sts--red", r.Fate == HonourFate.Fallen);
                Ui.Toggle(_status, "front__sts--amber", r.Fate == HonourFate.Evacuated || r.Fate == HonourFate.Discharged);
                Ui.Toggle(Root, "research__file--closed", r.Fate != HonourFate.Serving);
            }
        }
    }
}
