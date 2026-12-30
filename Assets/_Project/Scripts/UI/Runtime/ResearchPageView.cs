using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using Retaguardia.Progression.Research;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes que la pestaña INVESTIGACIÓN entrega al anfitrión.</summary>
    internal sealed class ResearchActions
    {
        public Action<ResearchFileRow> Open;
        public Action<ResearchQueueRow> Cancel;
        public Action<ResearchQueueRow> Prioritize;
    }

    /// <summary>
    /// Pestaña INVESTIGACIÓN (0.0.59). Columna izquierda: Sección Técnica (analistas, ritmo y factores, barra de
    /// expedientes cerrados), expediente en estudio con su barra y cierre previsto, cola de estudio con PRIORIZAR
    /// y ANULAR, medidas en vigor, último parte, diario y totales. Columna derecha: una ficha por rama con sus
    /// expedientes por escalón: situación, avance, pruebas con su barra, horas y material, medidas, conclusiones
    /// al cerrar y ABRIR. Solo lee <see cref="ResearchModel"/>.
    /// </summary>
    internal sealed class ResearchPageView
    {
        private readonly ResearchModel _model;
        private readonly HintLine _hints;
        private readonly ResearchActions _actions;
        private readonly Label _office;
        private readonly Label _rate;
        private readonly Label _summary;
        private readonly VisualElement _fill;
        private readonly Label _studyTitle;
        private readonly Label _studyText;
        private readonly VisualElement _studyFill;
        private readonly Label _queueText;
        private readonly VisualElement _queueHost;
        private readonly List<QueueLine> _queue = new List<QueueLine>();
        private readonly Label _noMeasures;
        private readonly VisualElement _measureHost;
        private readonly List<Label> _measures = new List<Label>();
        private readonly Label _reportTitle;
        private readonly Label _reportText;
        private readonly VisualElement _journalHost;
        private readonly List<Label> _journal = new List<Label>();
        private readonly Label _totals;
        private readonly VisualElement _branchHost;
        private readonly List<BranchBlock> _branches = new List<BranchBlock>();
        private string _shape = string.Empty;

        public ResearchPageView(ResearchModel model, HintLine hints, ResearchActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions;
            Root = Ui.Box("page-columns", "research");

            ScrollView left = Ui.Scroll("column", "research__column");
            Root.Add(left);
            VisualElement host = left.contentContainer;
            VisualElement body;
            host.Add(Ui.Panel("SECCIÓN TÉCNICA DE INVESTIGACIÓN", out body, "front__panel", "research__panel"));
            _office = Ui.Text(string.Empty, "front__title");
            hints.Attach(_office, () => "LA SECCIÓN DEDICA A LA COLA CADA HORA LAS HORAS DE ESTUDIO DE SUS ANALISTAS. CADA SALA DE ANÁLISIS AÑADE UN ANALISTA HASTA EL TOPE; LA MORAL DE LA RETAGUARDIA ACELERA O FRENA EL ESTUDIO COMO EL APRENDIZAJE DE LOS OFICIOS.");
            body.Add(_office);
            _rate = Ui.Text(string.Empty, "front__note");
            body.Add(_rate);
            _summary = Ui.Text(string.Empty, "front__line");
            body.Add(_summary);
            VisualElement bar = Ui.Box("front__bar");
            _fill = Ui.Box("front__fill", "research__fill");
            bar.Add(_fill);
            body.Add(bar);

            host.Add(Ui.Panel("EXPEDIENTE EN ESTUDIO", out body, "front__panel", "research__panel"));
            _studyTitle = Ui.Text(string.Empty, "front__title");
            body.Add(_studyTitle);
            bar = Ui.Box("front__bar");
            _studyFill = Ui.Box("front__fill", "research__fill");
            bar.Add(_studyFill);
            body.Add(bar);
            _studyText = Ui.Text(string.Empty, "front__line");
            body.Add(_studyText);

            host.Add(Ui.Panel("COLA DE ESTUDIO", out body, "front__panel"));
            _queueText = Ui.Text(string.Empty, "front__heading");
            hints.Attach(_queueText, () => "EL PRIMERO DE LA COLA ESTÁ EN ESTUDIO; AL CERRARSE, LAS HORAS SOBRANTES PASAN AL SIGUIENTE. PRIORIZAR LO PASA A ESTUDIO Y EL QUE ESTABA QUEDA SEGUNDO CON SUS HORAS. ANULAR PIERDE EL AVANCE: DEVUELVE TODO EL MATERIAL SI NO SE HABÍA EMPEZADO Y LA MITAD SI SÍ.");
            body.Add(_queueText);
            _queueHost = Ui.Box("front__rows");
            body.Add(_queueHost);

            host.Add(Ui.Panel("MEDIDAS EN VIGOR", out body, "front__panel"));
            _noMeasures = Ui.Text("NINGÚN EXPEDIENTE CERRADO TODAVÍA.", "front__note");
            body.Add(_noMeasures);
            _measureHost = Ui.Box("front__contacts");
            body.Add(_measureHost);

            host.Add(Ui.Panel("PARTE DE LA SECCIÓN", out body, "front__panel"));
            _reportTitle = Ui.Text(string.Empty, "front__heading");
            body.Add(_reportTitle);
            _reportText = Ui.Text(string.Empty, "front__line");
            body.Add(_reportText);
            body.Add(Ui.Text("DIARIO DE LA SECCIÓN", "front__heading"));
            _journalHost = Ui.Box("front__contacts");
            body.Add(_journalHost);
            _totals = Ui.Text(string.Empty, "front__note");
            body.Add(_totals);

            ScrollView right = Ui.Scroll("column", "research__column", "research__column--files");
            Root.Add(right);
            host = right.contentContainer;
            host.Add(Ui.Text("CADA EXPEDIENTE PIDE PRUEBAS REUNIDAS EN LA CAMPAÑA Y, DESDE EL SEGUNDO ESCALÓN, LOS EXPEDIENTES PREVIOS DE SU RAMA CERRADOS. AL ABRIRLO SE RETIRA SU MATERIAL DE BASE CENTRAL; AL CERRARLO SUS MEDIDAS QUEDAN EN VIGOR PARA EL RESTO DE LA CAMPAÑA.", "front__note", "research__intro"));
            _branchHost = Ui.Box("research__branches");
            host.Add(_branchHost);
        }

        public VisualElement Root { get; }

        private void Rebuild(ResearchModel m)
        {
            _queueHost.Clear();
            _queue.Clear();
            for (int i = 0; i < m.Queue.Count; i++)
            {
                int index = i;
                var line = new QueueLine(() => index < _model.Queue.Count ? _model.Queue[index] : null, _actions, _hints);
                _queue.Add(line);
                _queueHost.Add(line.Root);
            }

            _branchHost.Clear();
            _branches.Clear();
            for (int i = 0; i < m.Branches.Count; i++)
            {
                int index = i;
                var block = new BranchBlock(this, () => index < _model.Branches.Count ? _model.Branches[index] : null, m.Branches[i].Name, m.Branches[i].Files.Count);
                _branches.Add(block);
                _branchHost.Add(block.Root);
            }

            Lines(_measureHost, _measures, m.Measures.Count);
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
            ResearchModel m = _model;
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
            Ui.SetText(_studyTitle, m.StudyTitle);
            Ui.SetText(_studyText, m.StudyText);
            Ui.SetWidthPercent(_studyFill, m.StudyFill);
            Ui.Toggle(_studyTitle, "front__sts--amber", m.Idle);
            Ui.Toggle(_studyText, "front__sts--amber", m.Idle);
            Ui.SetText(_queueText, m.QueueText);
            for (int i = 0; i < _queue.Count; i++) _queue[i].Bind();
            _noMeasures.style.display = m.Measures.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _measures.Count && i < m.Measures.Count; i++) Ui.SetText(_measures[i], m.Measures[i]);
            Ui.SetText(_reportTitle, m.ReportTitle);
            Ui.SetText(_reportText, m.ReportText);
            for (int i = 0; i < _journal.Count && i < m.Journal.Count; i++) Ui.SetText(_journal[i], m.Journal[i]);
            Ui.SetText(_totals, m.Totals);
            for (int i = 0; i < _branches.Count; i++) _branches[i].Bind();
        }

        private sealed class QueueLine
        {
            private readonly Func<ResearchQueueRow> _current;
            private readonly Label _title;
            private readonly VisualElement _fill;
            private readonly Label _text;
            private readonly Button _prioritize;
            private readonly Button _cancel;

            public QueueLine(Func<ResearchQueueRow> current, ResearchActions actions, HintLine hints)
            {
                _current = current;
                Root = Ui.Box("front__row", "research__queue");
                _title = Ui.Text(string.Empty, "front__title");
                Root.Add(_title);
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill", "research__fill");
                bar.Add(_fill);
                Root.Add(bar);
                _text = Ui.Text(string.Empty, "front__note");
                Root.Add(_text);
                VisualElement buttons = Ui.Box("front__postures");
                _prioritize = Ui.Command("PRIORIZAR", () =>
                {
                    ResearchQueueRow r = _current();
                    if (r != null && r.CanPrioritize) actions.Prioritize?.Invoke(r);
                }, "front__button");
                hints.Attach(_prioritize, () => "PASA EL EXPEDIENTE A ESTUDIO. EL QUE ESTABA EN ESTUDIO QUEDA EL SIGUIENTE Y CONSERVA SUS HORAS.");
                buttons.Add(_prioritize);
                _cancel = Ui.Command("ANULAR", () =>
                {
                    ResearchQueueRow r = _current();
                    if (r != null) actions.Cancel?.Invoke(r);
                }, "front__button", "front__button--danger");
                hints.Attach(_cancel, () => "SACA EL EXPEDIENTE DE LA COLA Y PIERDE SUS HORAS DE ESTUDIO. SE PUEDE VOLVER A ABRIR SI SE PAGA DE NUEVO SU MATERIAL.");
                buttons.Add(_cancel);
                Root.Add(buttons);
            }

            public VisualElement Root { get; }

            public void Bind()
            {
                ResearchQueueRow r = _current();
                Root.style.display = r != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (r == null) return;
                Ui.SetText(_title, r.Title);
                Ui.SetWidthPercent(_fill, r.Fill);
                Ui.SetText(_text, r.Text);
                Ui.Toggle(_title, "front__sts--green", r.Studying);
                _prioritize.SetEnabled(r.CanPrioritize);
                _prioritize.style.display = r.CanPrioritize ? DisplayStyle.Flex : DisplayStyle.None;
                _cancel.text = r.CancelLabel;
            }
        }

        private sealed class BranchBlock
        {
            private readonly Func<ResearchBranchRow> _current;
            private readonly Label _title;
            private readonly VisualElement _fill;
            private readonly List<FileLine> _files = new List<FileLine>();

            public BranchBlock(ResearchPageView view, Func<ResearchBranchRow> current, string name, int files)
            {
                _current = current;
                VisualElement body;
                Root = Ui.Panel(name, out body, "front__panel", "research__branch");
                _title = Ui.Text(string.Empty, "front__heading");
                view._hints.Attach(_title, () =>
                {
                    ResearchBranchRow b = _current();
                    return b != null ? b.Description : string.Empty;
                });
                body.Add(_title);
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill", "research__fill");
                bar.Add(_fill);
                body.Add(bar);
                for (int i = 0; i < files; i++)
                {
                    int index = i;
                    var line = new FileLine(view, () =>
                    {
                        ResearchBranchRow b = _current();
                        return b != null && index < b.Files.Count ? b.Files[index] : null;
                    });
                    _files.Add(line);
                    body.Add(line.Root);
                }
            }

            public VisualElement Root { get; }

            public void Bind()
            {
                ResearchBranchRow b = _current();
                Root.style.display = b != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (b == null) return;
                Ui.SetText(_title, b.Text);
                Ui.SetWidthPercent(_fill, b.Fill);
                for (int i = 0; i < _files.Count; i++) _files[i].Bind();
            }
        }

        private sealed class FileLine
        {
            private readonly Func<ResearchFileRow> _current;
            private readonly Label _title;
            private readonly Label _status;
            private readonly VisualElement _bar;
            private readonly VisualElement _fill;
            private readonly Label _evidence;
            private readonly VisualElement _evidenceBar;
            private readonly VisualElement _evidenceFill;
            private readonly Label _cost;
            private readonly Label _measures;
            private readonly Label _findings;
            private readonly Button _open;

            public FileLine(ResearchPageView view, Func<ResearchFileRow> current)
            {
                _current = current;
                Root = Ui.Box("front__row", "research__file");
                _title = Ui.Text(string.Empty, "front__title");
                view._hints.Attach(_title, () =>
                {
                    ResearchFileRow r = _current();
                    return r != null ? r.Description + " MEDIDAS: " + r.Effects + "." : string.Empty;
                });
                Root.Add(_title);
                _status = Ui.Text(string.Empty, "front__line");
                Root.Add(_status);
                _bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill", "research__fill");
                _bar.Add(_fill);
                Root.Add(_bar);
                _evidence = Ui.Text(string.Empty, "front__note");
                view._hints.Attach(_evidence, () => "LAS PRUEBAS SE REÚNEN EN LA CAMPAÑA: CONTACTOS, BAJAS, CICLOS DE PRODUCCIÓN, KILÓMETROS DE CONVOY. NO SE PIERDEN AL ANULAR NI AL CERRAR.");
                Root.Add(_evidence);
                _evidenceBar = Ui.Box("front__bar", "research__evidence");
                _evidenceFill = Ui.Box("front__fill", "research__evidence-fill");
                _evidenceBar.Add(_evidenceFill);
                Root.Add(_evidenceBar);
                _cost = Ui.Text(string.Empty, "front__note");
                Root.Add(_cost);
                _measures = Ui.Text(string.Empty, "front__line", "research__measures");
                Root.Add(_measures);
                _findings = Ui.Text(string.Empty, "front__note", "research__findings");
                Root.Add(_findings);
                VisualElement buttons = Ui.Box("front__postures");
                _open = Ui.Command("ABRIR", () =>
                {
                    ResearchFileRow r = _current();
                    if (r != null && r.CanOpen) view._actions.Open?.Invoke(r);
                }, "front__button");
                view._hints.Attach(_open, () =>
                {
                    ResearchFileRow r = _current();
                    if (r == null) return string.Empty;
                    return r.CanOpen ? "ABRE EL EXPEDIENTE: " + r.CostText + ". PASA AL FINAL DE LA COLA DE ESTUDIO." : r.OpenDetail + ".";
                });
                buttons.Add(_open);
                Root.Add(buttons);
            }

            public VisualElement Root { get; }

            public void Bind()
            {
                ResearchFileRow r = _current();
                Root.style.display = r != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (r == null) return;
                bool closed = r.Status == ResearchStatus.Closed;
                bool open = r.Status == ResearchStatus.Studying || r.Status == ResearchStatus.Queued;
                Ui.SetText(_title, r.Title);
                Ui.SetText(_status, r.StatusText);
                Ui.Toggle(_status, "front__sts--green", closed || r.Status == ResearchStatus.Studying);
                Ui.Toggle(_status, "front__sts--amber", r.Status == ResearchStatus.Available || r.Status == ResearchStatus.Queued);
                Ui.Toggle(Root, "research__file--locked", r.Status == ResearchStatus.Locked);
                Ui.Toggle(Root, "research__file--closed", closed);
                _bar.style.display = open || closed ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.SetWidthPercent(_fill, r.Fill);
                bool evidence = r.EvidenceText.Length > 0 && !closed;
                Ui.SetText(_evidence, r.EvidenceText);
                _evidence.style.display = evidence ? DisplayStyle.Flex : DisplayStyle.None;
                _evidenceBar.style.display = evidence ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.SetWidthPercent(_evidenceFill, r.EvidenceFill);
                Ui.Toggle(_evidenceFill, "research__evidence-fill--met", r.EvidenceFill >= 0.999);
                Ui.SetText(_cost, r.CostText);
                _cost.style.display = closed ? DisplayStyle.None : DisplayStyle.Flex;
                Ui.SetText(_measures, "MEDIDAS: " + r.Measures);
                Ui.SetText(_findings, r.Findings.Length > 0 ? "CONCLUSIONES: " + r.Findings : string.Empty);
                _findings.style.display = r.Findings.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                bool showOpen = !closed && !open;
                _open.style.display = showOpen ? DisplayStyle.Flex : DisplayStyle.None;
                _open.SetEnabled(r.CanOpen);
            }
        }
    }
}
