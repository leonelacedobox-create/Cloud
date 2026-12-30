using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using Retaguardia.Progression.Doctrine;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes que la pestaña DOCTRINA entrega al anfitrión.</summary>
    internal sealed class DoctrineActions
    {
        public Action<DoctrineDocumentRow> Draft;
        public Action Suspend;
        public Action<DoctrineTreeNodeRow> Adopt;
        public Action FollowBoard;
    }

    /// <summary>
    /// Pestaña DOCTRINA (0.0.61). Columna izquierda: Oficina de Doctrina (oficiales, ritmo, barra de doctrina
    /// codificada, campaña y legado), mesa de redacción con su barra, codificación prevista y SUSPENDER, doctrina en
    /// vigor, último parte, diario y totales. Columna derecha: una ficha por rama con sus expedientes por escalón:
    /// situación, avance, pruebas de la campaña con su barra, horas y expedientes que ingresa, normas, tesis y
    /// REDACTAR o REANUDAR. Desde 0.0.62 la columna izquierda lleva además la Junta de Doctrina y la derecha alterna
    /// entre EXPEDIENTES y ÁRBOL PERMANENTE (<see cref="DoctrineTreeView"/>). Solo lee <see cref="DoctrineModel"/> y
    /// <see cref="DoctrineTreeModel"/>. Desde 0.0.68 la derecha tiene un tercer modo, CUADRO DE MANDO
    /// (<see cref="DoctrineBoardView"/>), que lee <see cref="DoctrineBoardModel"/>.
    /// </summary>
    internal sealed class DoctrinePageView
    {
        private readonly DoctrineModel _model;
        private readonly HintLine _hints;
        private readonly DoctrineActions _actions;
        private readonly Label _office;
        private readonly Label _rate;
        private readonly Label _summary;
        private readonly VisualElement _fill;
        private readonly Label _campaign;
        private readonly Label _legacy;
        private readonly Label _draftTitle;
        private readonly Label _draftText;
        private readonly VisualElement _draftFill;
        private readonly Button _suspend;
        private readonly Label _feedback;
        private readonly Label _noForce;
        private readonly VisualElement _forceHost;
        private readonly List<Label> _force = new List<Label>();
        private readonly Label _reportTitle;
        private readonly Label _reportText;
        private readonly VisualElement _journalHost;
        private readonly List<Label> _journal = new List<Label>();
        private readonly Label _totals;
        private readonly VisualElement _branchHost;
        private readonly List<BranchBlock> _branches = new List<BranchBlock>();
        private readonly DoctrineTreeView _tree;
        private readonly VisualElement _documentsHost;
        private readonly Button _showDocuments;
        private readonly Button _showTree;
        private readonly Button _showBoard;
        private readonly DoctrineBoardView _board;
        private int _mode;
        private string _shape = string.Empty;

        public DoctrinePageView(DoctrineModel model, DoctrineTreeModel tree, DoctrineBoardModel board, HintLine hints, DoctrineActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions;
            Root = Ui.Box("page-columns", "doctrine");

            ScrollView left = Ui.Scroll("column", "research__column");
            Root.Add(left);
            VisualElement host = left.contentContainer;
            VisualElement body;
            host.Add(Ui.Panel("OFICINA DE DOCTRINA", out body, "front__panel", "research__panel"));
            _office = Ui.Text(string.Empty, "front__title");
            hints.Attach(_office, () => "LOS OFICIALES DE ESTADO MAYOR DEDICAN CADA HORA SUS HORAS DE REDACCIÓN AL EXPEDIENTE EN LA MESA. LO CODIFICADO NO SE PIERDE NUNCA: SUS NORMAS RIGEN EN TODAS LAS CAMPAÑAS.");
            body.Add(_office);
            _rate = Ui.Text(string.Empty, "front__note");
            body.Add(_rate);
            _summary = Ui.Text(string.Empty, "front__line");
            body.Add(_summary);
            VisualElement bar = Ui.Box("front__bar");
            _fill = Ui.Box("front__fill", "doctrine__fill");
            bar.Add(_fill);
            body.Add(bar);
            _campaign = Ui.Text(string.Empty, "front__line");
            body.Add(_campaign);
            _legacy = Ui.Text(string.Empty, "front__note");
            body.Add(_legacy);

            host.Add(Ui.Panel("MESA DE REDACCIÓN", out body, "front__panel", "research__panel"));
            _draftTitle = Ui.Text(string.Empty, "front__title");
            body.Add(_draftTitle);
            bar = Ui.Box("front__bar");
            _draftFill = Ui.Box("front__fill", "doctrine__fill");
            bar.Add(_draftFill);
            body.Add(bar);
            _draftText = Ui.Text(string.Empty, "front__line");
            body.Add(_draftText);
            VisualElement buttons = Ui.Box("front__postures");
            _suspend = Ui.Command("SUSPENDER REDACCIÓN", () =>
            {
                if (_model.CanSuspend) _actions.Suspend?.Invoke();
            }, "front__button");
            hints.Attach(_suspend, () => "RETIRA EL EXPEDIENTE DE LA MESA. CONSERVA SU AVANCE HASTA EL FIN DE LA CAMPAÑA; EL REPLIEGUE LO PIERDE.");
            buttons.Add(_suspend);
            body.Add(buttons);
            _feedback = Ui.Text(string.Empty, "front__note");
            body.Add(_feedback);

            host.Add(Ui.Panel("DOCTRINA EN VIGOR", out body, "front__panel"));
            _noForce = Ui.Text("NINGÚN EXPEDIENTE CODIFICADO TODAVÍA.", "front__note");
            body.Add(_noForce);
            _forceHost = Ui.Box("front__contacts");
            body.Add(_forceHost);

            _tree = new DoctrineTreeView(tree, hints, row => _actions.Adopt?.Invoke(row));
            host.Add(_tree.Board);

            host.Add(Ui.Panel("PARTE DE LA OFICINA", out body, "front__panel"));
            _reportTitle = Ui.Text(string.Empty, "front__heading");
            body.Add(_reportTitle);
            _reportText = Ui.Text(string.Empty, "front__line");
            body.Add(_reportText);
            body.Add(Ui.Text("DIARIO DE LA OFICINA", "front__heading"));
            _journalHost = Ui.Box("front__contacts");
            body.Add(_journalHost);
            _totals = Ui.Text(string.Empty, "front__note");
            body.Add(_totals);

            ScrollView right = Ui.Scroll("column", "research__column", "research__column--files");
            Root.Add(right);
            host = right.contentContainer;
            VisualElement modes = Ui.Box("front__postures");
            _showDocuments = Ui.Command("EXPEDIENTES", () => _mode = 0, "front__button", "fuel__regime-button");
            hints.Attach(_showDocuments, () => "EXPEDIENTES DE DOCTRINA: SE REDACTAN SOBRE PRUEBAS DE LA CAMPAÑA E INGRESAN EXPEDIENTES EN EL ARCHIVO.");
            modes.Add(_showDocuments);
            _showTree = Ui.Command("ÁRBOL PERMANENTE", () => _mode = 1, "front__button", "fuel__regime-button");
            hints.Attach(_showTree, () => "NORMAS PERMANENTES: SE ADOPTAN INVIRTIENDO EXPEDIENTES DEL ARCHIVO Y RIGEN EN TODAS LAS CAMPAÑAS.");
            modes.Add(_showTree);
            _showBoard = Ui.Command("CUADRO DE MANDO", () => _mode = 2, "front__button", "fuel__regime-button");
            hints.Attach(_showBoard, () => "CUADRO DE MANDO DOCTRINAL: ÍNDICE POR ÁREA, GANANCIA DE CADA INDICADOR POR ORIGEN Y PERMANENCIA, CAMBIOS CON CAUSA Y RECOMENDACIÓN.");
            modes.Add(_showBoard);
            host.Add(modes);
            _documentsHost = Ui.Box("research__documents");
            host.Add(_documentsHost);
            host.Add(_tree.Tree);
            _board = new DoctrineBoardView(board, hints, () => _actions.FollowBoard?.Invoke());
            host.Add(_board.Root);
            host = _documentsHost;
            host.Add(Ui.Text("CADA EXPEDIENTE SE REDACTA SOBRE PRUEBAS REUNIDAS EN LA CAMPAÑA EN CURSO Y, DESDE EL SEGUNDO ESCALÓN, SOBRE LOS EXPEDIENTES PREVIOS DE SU RAMA CODIFICADOS. UNO A LA VEZ EN LA MESA; AL CODIFICARSE, SUS NORMAS RIGEN EN TODAS LAS CAMPAÑAS E INGRESA EXPEDIENTES DE DOCTRINA EN EL ARCHIVO.", "front__note", "research__intro"));
            _branchHost = Ui.Box("research__branches");
            host.Add(_branchHost);
        }

        public VisualElement Root { get; }

        private void Rebuild(DoctrineModel m)
        {
            _branchHost.Clear();
            _branches.Clear();
            for (int i = 0; i < m.Branches.Count; i++)
            {
                int index = i;
                var block = new BranchBlock(this, () => index < _model.Branches.Count ? _model.Branches[index] : null, m.Branches[i].Name, m.Branches[i].Documents.Count);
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
            DoctrineModel m = _model;
            Root.style.display = m.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!m.Visible) return;
            string shape = m.Shape();
            if (shape != _shape)
            {
                _shape = shape;
                Rebuild(m);
            }

            Ui.SetText(_office, m.OfficeText);
            Ui.SetText(_rate, m.RateText);
            Ui.SetText(_summary, m.SummaryText);
            Ui.SetWidthPercent(_fill, m.Fill);
            Ui.SetText(_campaign, m.CampaignText);
            Ui.SetText(_legacy, m.LegacyText);
            Ui.SetText(_draftTitle, m.DraftTitle);
            Ui.SetText(_draftText, m.DraftText);
            Ui.SetWidthPercent(_draftFill, m.DraftFill);
            Ui.Toggle(_draftTitle, "front__sts--amber", m.Idle);
            Ui.Toggle(_draftText, "front__sts--amber", m.Idle);
            _suspend.style.display = m.CanSuspend ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_feedback, m.Feedback);
            _feedback.style.display = m.Feedback.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _noForce.style.display = m.InForce.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _force.Count && i < m.InForce.Count; i++) Ui.SetText(_force[i], m.InForce[i]);
            Ui.SetText(_reportTitle, m.ReportTitle);
            Ui.SetText(_reportText, m.ReportText);
            for (int i = 0; i < _journal.Count && i < m.Journal.Count; i++) Ui.SetText(_journal[i], m.Journal[i]);
            Ui.SetText(_totals, m.Totals);
            for (int i = 0; i < _branches.Count; i++) _branches[i].Bind();
            _tree.Refresh();
            if (_mode == 2) _board.Refresh();
            Ui.Toggle(_showDocuments, "fuel__regime-button--on", _mode == 0);
            Ui.Toggle(_showTree, "fuel__regime-button--on", _mode == 1);
            Ui.Toggle(_showBoard, "fuel__regime-button--on", _mode == 2);
            _documentsHost.style.display = _mode == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _tree.Tree.style.display = _mode == 1 ? DisplayStyle.Flex : DisplayStyle.None;
            _board.Root.style.display = _mode == 2 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private sealed class BranchBlock
        {
            private readonly Func<DoctrineBranchRow> _current;
            private readonly Label _title;
            private readonly VisualElement _fill;
            private readonly List<DocumentLine> _documents = new List<DocumentLine>();

            public BranchBlock(DoctrinePageView view, Func<DoctrineBranchRow> current, string name, int documents)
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
                for (int i = 0; i < documents; i++)
                {
                    int index = i;
                    var line = new DocumentLine(view, () =>
                    {
                        DoctrineBranchRow b = _current();
                        return b != null && index < b.Documents.Count ? b.Documents[index] : null;
                    });
                    _documents.Add(line);
                    body.Add(line.Root);
                }
            }

            public VisualElement Root { get; }

            public void Bind()
            {
                DoctrineBranchRow b = _current();
                Root.style.display = b != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (b == null) return;
                Ui.SetText(_title, b.Text);
                Ui.SetWidthPercent(_fill, b.Fill);
                for (int i = 0; i < _documents.Count; i++) _documents[i].Bind();
            }
        }

        private sealed class DocumentLine
        {
            private readonly Func<DoctrineDocumentRow> _current;
            private readonly Label _title;
            private readonly Label _status;
            private readonly VisualElement _bar;
            private readonly VisualElement _fill;
            private readonly Label _evidence;
            private readonly VisualElement _evidenceBar;
            private readonly VisualElement _evidenceFill;
            private readonly Label _cost;
            private readonly Label _measures;
            private readonly Label _thesis;
            private readonly Button _draft;

            public DocumentLine(DoctrinePageView view, Func<DoctrineDocumentRow> current)
            {
                _current = current;
                Root = Ui.Box("front__row", "research__file");
                _title = Ui.Text(string.Empty, "front__title");
                view._hints.Attach(_title, () =>
                {
                    DoctrineDocumentRow r = _current();
                    return r != null ? "NORMAS: " + r.Effects + "." : string.Empty;
                });
                Root.Add(_title);
                _status = Ui.Text(string.Empty, "front__line");
                Root.Add(_status);
                _bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill", "doctrine__fill");
                _bar.Add(_fill);
                Root.Add(_bar);
                _evidence = Ui.Text(string.Empty, "front__note");
                view._hints.Attach(_evidence, () => "LAS PRUEBAS SON DE LA CAMPAÑA EN CURSO: TRAS EL REPLIEGUE SE VUELVEN A REUNIR. SOLO SE PIDEN PARA EMPEZAR LA REDACCIÓN.");
                Root.Add(_evidence);
                _evidenceBar = Ui.Box("front__bar", "research__evidence");
                _evidenceFill = Ui.Box("front__fill", "research__evidence-fill");
                _evidenceBar.Add(_evidenceFill);
                Root.Add(_evidenceBar);
                _cost = Ui.Text(string.Empty, "front__note");
                Root.Add(_cost);
                _measures = Ui.Text(string.Empty, "front__line", "research__measures");
                Root.Add(_measures);
                _thesis = Ui.Text(string.Empty, "front__note", "research__findings");
                Root.Add(_thesis);
                VisualElement buttons = Ui.Box("front__postures");
                _draft = Ui.Command("REDACTAR", () =>
                {
                    DoctrineDocumentRow r = _current();
                    if (r != null && r.CanDraft) view._actions.Draft?.Invoke(r);
                }, "front__button");
                view._hints.Attach(_draft, () =>
                {
                    DoctrineDocumentRow r = _current();
                    if (r == null) return string.Empty;
                    return r.CanDraft ? "PONE EL EXPEDIENTE EN LA MESA: " + r.CostText + ". SI HABÍA OTRO EN REDACCIÓN, QUEDA SUSPENDIDO CON SU AVANCE." : r.DraftDetail + ".";
                });
                buttons.Add(_draft);
                Root.Add(buttons);
            }

            public VisualElement Root { get; }

            public void Bind()
            {
                DoctrineDocumentRow r = _current();
                Root.style.display = r != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (r == null) return;
                bool codified = r.Status == DoctrineStatus.Codified;
                bool drafting = r.Status == DoctrineStatus.Drafting;
                bool started = drafting || r.Status == DoctrineStatus.Suspended;
                Ui.SetText(_title, r.Title);
                Ui.SetText(_status, r.StatusText);
                Ui.Toggle(_status, "front__sts--green", codified || drafting);
                Ui.Toggle(_status, "front__sts--amber", r.Status == DoctrineStatus.Available || r.Status == DoctrineStatus.Suspended);
                Ui.Toggle(Root, "research__file--locked", r.Status == DoctrineStatus.Locked);
                Ui.Toggle(Root, "research__file--closed", codified);
                _bar.style.display = started || codified ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.SetWidthPercent(_fill, r.Fill);
                bool evidence = r.EvidenceText.Length > 0 && !codified && !started;
                Ui.SetText(_evidence, r.EvidenceText);
                _evidence.style.display = evidence ? DisplayStyle.Flex : DisplayStyle.None;
                _evidenceBar.style.display = evidence ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.SetWidthPercent(_evidenceFill, r.EvidenceFill);
                Ui.Toggle(_evidenceFill, "research__evidence-fill--met", r.EvidenceFill >= 0.999);
                Ui.SetText(_cost, r.CostText);
                _cost.style.display = codified ? DisplayStyle.None : DisplayStyle.Flex;
                Ui.SetText(_measures, "NORMAS: " + r.Measures);
                Ui.SetText(_thesis, codified ? "TESIS: " + r.Thesis : string.Empty);
                _thesis.style.display = codified ? DisplayStyle.Flex : DisplayStyle.None;
                _draft.text = r.DraftLabel;
                _draft.style.display = !codified && !drafting ? DisplayStyle.Flex : DisplayStyle.None;
                _draft.SetEnabled(r.CanDraft);
            }
        }
    }
}
