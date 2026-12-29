using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using Retaguardia.Progression.Doctrine;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Árbol permanente de la pestaña DOCTRINA (0.0.62). <see cref="Board"/> va en la columna izquierda: Junta de
    /// Doctrina con el archivo, los rangos adoptados con su barra, la bonificación del archivo que se resiente al
    /// invertir, la campaña con lo heredado y el acopio entregado, la respuesta a la última orden, las normas en vigor, el
    /// diario y los totales. <see cref="Tree"/> va en la columna derecha: una ficha por rama con sus normas: rango con
    /// barra, situación coloreada, lo que rige, el siguiente rango con su coste, requisitos y ADOPTAR con el motivo si no
    /// se puede. Solo lee <see cref="DoctrineTreeModel"/>.
    /// </summary>
    internal sealed class DoctrineTreeView
    {
        private readonly DoctrineTreeModel _model;
        private readonly HintLine _hints;
        private readonly Action<DoctrineTreeNodeRow> _adopt;
        private readonly Label _board;
        private readonly Label _summary;
        private readonly VisualElement _fill;
        private readonly Label _bonus;
        private readonly Label _campaign;
        private readonly Label _delivered;
        private readonly Label _legacy;
        private readonly Label _feedback;
        private readonly Label _noForce;
        private readonly VisualElement _forceHost;
        private readonly List<Label> _force = new List<Label>();
        private readonly VisualElement _journalHost;
        private readonly List<Label> _journal = new List<Label>();
        private readonly Label _totals;
        private readonly VisualElement _branchHost;
        private readonly List<BranchBlock> _branches = new List<BranchBlock>();
        private string _shape = string.Empty;

        public DoctrineTreeView(DoctrineTreeModel model, HintLine hints, Action<DoctrineTreeNodeRow> adopt)
        {
            _model = model;
            _hints = hints;
            _adopt = adopt;
            VisualElement body;
            Board = Ui.Panel("JUNTA DE DOCTRINA", out body, "front__panel", "research__panel");
            _board = Ui.Text(string.Empty, "front__title");
            hints.Attach(_board, () => "LA JUNTA INVIERTE EXPEDIENTES DE DOCTRINA DEL ARCHIVO EN NORMAS PERMANENTES. LO ADOPTADO RIGE EN TODAS LAS CAMPAÑAS Y NO SE REVOCA.");
            body.Add(_board);
            _summary = Ui.Text(string.Empty, "front__line");
            body.Add(_summary);
            VisualElement bar = Ui.Box("front__bar");
            _fill = Ui.Box("front__fill", "doctrine__fill");
            bar.Add(_fill);
            body.Add(bar);
            _bonus = Ui.Text(string.Empty, "front__note");
            hints.Attach(_bonus, () => "EL ALTO MANDO BONIFICA CADA EXPEDIENTE EN ARCHIVO HASTA SU TOPE. INVERTIR CAMBIA ESA BONIFICACIÓN POR UNA NORMA FIJA.");
            body.Add(_bonus);
            _campaign = Ui.Text(string.Empty, "front__line");
            body.Add(_campaign);
            _delivered = Ui.Text(string.Empty, "front__note");
            body.Add(_delivered);
            _legacy = Ui.Text(string.Empty, "front__note");
            body.Add(_legacy);
            _feedback = Ui.Text(string.Empty, "front__note");
            body.Add(_feedback);
            body.Add(Ui.Text("NORMAS PERMANENTES EN VIGOR", "front__heading"));
            _noForce = Ui.Text("NINGUNA NORMA ADOPTADA TODAVÍA.", "front__note");
            body.Add(_noForce);
            _forceHost = Ui.Box("front__contacts");
            body.Add(_forceHost);
            body.Add(Ui.Text("DIARIO DE LA JUNTA", "front__heading"));
            _journalHost = Ui.Box("front__contacts");
            body.Add(_journalHost);
            _totals = Ui.Text(string.Empty, "front__note");
            body.Add(_totals);

            Tree = Ui.Box("research__tree");
            Tree.Add(Ui.Text("CADA NORMA TIENE UNO O VARIOS RANGOS; CADA RANGO SE ADOPTA CON EXPEDIENTES DE DOCTRINA DEL ARCHIVO Y CUESTA MÁS QUE EL ANTERIOR. LAS NORMAS DE SEGUNDO NIVEL EXIGEN LAS PREVIAS DE SU RAMA.", "front__note", "research__intro"));
            _branchHost = Ui.Box("research__branches");
            Tree.Add(_branchHost);
        }

        /// <summary>Panel de la Junta para la columna izquierda.</summary>
        public VisualElement Board { get; }

        /// <summary>Ramas del árbol para la columna derecha.</summary>
        public VisualElement Tree { get; }

        private void Rebuild(DoctrineTreeModel m)
        {
            _branchHost.Clear();
            _branches.Clear();
            for (int i = 0; i < m.Branches.Count; i++)
            {
                int index = i;
                var block = new BranchBlock(this, () => index < _model.Branches.Count ? _model.Branches[index] : null, m.Branches[i].Name, m.Branches[i].Nodes.Count);
                _branches.Add(block);
                _branchHost.Add(block.Root);
            }

            Lines(_forceHost, _force, m.InForce.Count);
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
            DoctrineTreeModel m = _model;
            Board.style.display = m.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!m.Visible) return;
            string shape = m.Shape();
            if (shape != _shape)
            {
                _shape = shape;
                Rebuild(m);
            }

            Ui.SetText(_board, m.BoardText);
            Ui.SetText(_summary, m.SummaryText);
            Ui.SetWidthPercent(_fill, m.Fill);
            Ui.SetText(_bonus, m.BonusText);
            Ui.SetText(_campaign, m.CampaignText);
            Ui.SetText(_delivered, m.DeliveredText);
            _delivered.style.display = m.DeliveredText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_legacy, m.LegacyText);
            Ui.SetText(_feedback, m.Feedback);
            _feedback.style.display = m.Feedback.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _noForce.style.display = m.InForce.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _force.Count && i < m.InForce.Count; i++) Ui.SetText(_force[i], m.InForce[i]);
            for (int i = 0; i < _journal.Count && i < m.Journal.Count; i++) Ui.SetText(_journal[i], m.Journal[i]);
            Ui.SetText(_totals, m.Totals);
            for (int i = 0; i < _branches.Count; i++) _branches[i].Bind();
        }

        private sealed class BranchBlock
        {
            private readonly Func<DoctrineTreeBranchRow> _current;
            private readonly Label _title;
            private readonly VisualElement _fill;
            private readonly List<NodeLine> _nodes = new List<NodeLine>();

            public BranchBlock(DoctrineTreeView view, Func<DoctrineTreeBranchRow> current, string name, int nodes)
            {
                _current = current;
                VisualElement body;
                Root = Ui.Panel(name, out body, "front__panel", "research__branch");
                _title = Ui.Text(string.Empty, "front__heading");
                body.Add(_title);
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill", "doctrine__fill");
                bar.Add(_fill);
                body.Add(bar);
                for (int i = 0; i < nodes; i++)
                {
                    int index = i;
                    var line = new NodeLine(view, () =>
                    {
                        DoctrineTreeBranchRow b = _current();
                        return b != null && index < b.Nodes.Count ? b.Nodes[index] : null;
                    });
                    _nodes.Add(line);
                    body.Add(line.Root);
                }
            }

            public VisualElement Root { get; }

            public void Bind()
            {
                DoctrineTreeBranchRow b = _current();
                Root.style.display = b != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (b == null) return;
                Ui.SetText(_title, b.Text);
                Ui.SetWidthPercent(_fill, b.Fill);
                for (int i = 0; i < _nodes.Count; i++) _nodes[i].Bind();
            }
        }

        private sealed class NodeLine
        {
            private readonly Func<DoctrineTreeNodeRow> _current;
            private readonly Label _title;
            private readonly Label _status;
            private readonly VisualElement _fill;
            private readonly Label _currentText;
            private readonly Label _next;
            private readonly Label _requires;
            private readonly Button _adopt;

            public NodeLine(DoctrineTreeView view, Func<DoctrineTreeNodeRow> current)
            {
                _current = current;
                Root = Ui.Box("front__row", "research__file");
                _title = Ui.Text(string.Empty, "front__title");
                Root.Add(_title);
                _status = Ui.Text(string.Empty, "front__line");
                Root.Add(_status);
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill", "doctrine__fill");
                bar.Add(_fill);
                Root.Add(bar);
                _currentText = Ui.Text(string.Empty, "front__line", "research__measures");
                Root.Add(_currentText);
                _next = Ui.Text(string.Empty, "front__note");
                Root.Add(_next);
                _requires = Ui.Text(string.Empty, "front__note");
                Root.Add(_requires);
                VisualElement buttons = Ui.Box("front__postures");
                _adopt = Ui.Command("ADOPTAR", () =>
                {
                    DoctrineTreeNodeRow r = _current();
                    if (r != null && r.CanAdopt) view._adopt?.Invoke(r);
                }, "front__button");
                view._hints.Attach(_adopt, () =>
                {
                    DoctrineTreeNodeRow r = _current();
                    if (r == null) return string.Empty;
                    return r.CanAdopt ? r.NextText + ". RIGE EN EL ACTO Y EN TODAS LAS CAMPAÑAS; NO SE REVOCA." : r.AdoptDetail + ".";
                });
                buttons.Add(_adopt);
                Root.Add(buttons);
            }

            public VisualElement Root { get; }

            public void Bind()
            {
                DoctrineTreeNodeRow r = _current();
                Root.style.display = r != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (r == null) return;
                bool maxed = r.Status == DoctrineTreeStatus.Maxed;
                Ui.SetText(_title, r.Name + " · " + r.RankText);
                Ui.SetText(_status, r.StatusText);
                Ui.Toggle(_status, "front__sts--green", maxed || r.Status == DoctrineTreeStatus.Available);
                Ui.Toggle(_status, "front__sts--amber", r.Status == DoctrineTreeStatus.Short);
                Ui.Toggle(Root, "research__file--locked", r.Status == DoctrineTreeStatus.Locked);
                Ui.Toggle(Root, "research__file--closed", maxed);
                Ui.SetWidthPercent(_fill, r.Fill);
                Ui.SetText(_currentText, r.CurrentText);
                Ui.SetText(_next, r.NextText);
                _next.style.display = r.NextText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.SetText(_requires, r.RequiresText);
                _requires.style.display = r.RequiresText.Length > 0 && r.Rank == 0 ? DisplayStyle.Flex : DisplayStyle.None;
                _adopt.text = r.AdoptLabel;
                _adopt.style.display = maxed ? DisplayStyle.None : DisplayStyle.Flex;
                _adopt.SetEnabled(r.CanAdopt);
            }
        }
    }
}
