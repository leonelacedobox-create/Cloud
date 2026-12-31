using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Panel PLAN DE APERTURA de la pestaña MANDO (0.0.86): fase en curso y apoyo de la reserva del Alto Mando; fase
    /// siguiente con su hora, su requisito y una barra de avance (ámbar si espera un requisito vencido); tabla de fases;
    /// hitos de apertura con el minuto alcanzado y la ventana de referencia (verde en plazo, ámbar fuera de plazo); diario
    /// del plan. Solo lee <see cref="OpeningModel"/>; no da órdenes.
    /// </summary>
    internal sealed class OpeningPanelView
    {
        private readonly OpeningModel _model;
        private readonly HintLine _hints;
        private readonly Label _header;
        private readonly Label _support;
        private readonly Label _next;
        private readonly VisualElement _progress;
        private readonly VisualElement _fill;
        private readonly Lines _stages;
        private readonly Label _summary;
        private readonly VisualElement _milestoneBox;
        private readonly Lines _journal;
        private readonly List<MilestoneLine> _milestoneLines = new List<MilestoneLine>();

        public OpeningPanelView(OpeningModel model, HintLine hints)
        {
            _model = model;
            _hints = hints;
            VisualElement body;
            Root = Ui.Panel("PLAN DE APERTURA", out body, "opening");
            _header = Ui.Text(string.Empty, "front__heading", "cc-wrap");
            body.Add(_header);
            _support = Ui.Text(string.Empty, "front__line", "cc-wrap");
            body.Add(_support);
            _next = Ui.Text(string.Empty, "front__note", "cc-wrap");
            body.Add(_next);
            _progress = Ui.Box("progress");
            _fill = Ui.Box("progress__fill");
            _progress.Add(_fill);
            body.Add(_progress);
            body.Add(Ui.Text("FASES DEL PLAN", "front__heading"));
            _stages = new Lines(body, "front__note");
            _summary = Ui.Text(string.Empty, "front__heading");
            body.Add(_summary);
            _milestoneBox = Ui.Box("front__rows");
            body.Add(_milestoneBox);
            body.Add(Ui.Text("DIARIO DEL PLAN", "front__heading"));
            _journal = new Lines(body, "front__note");
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Visible) return;
            Ui.SetText(_header, _model.HeaderText);
            Ui.SetText(_support, _model.SupportText);
            Ui.Toggle(_support, "front__sts--green", !_model.Concluded);
            Ui.SetText(_next, _model.NextText);
            Ui.Toggle(_next, "front__sts--amber", _model.Waiting);
            _fill.style.width = Length.Percent((float)(Math.Max(0, Math.Min(1, _model.NextProgress)) * 100));
            Ui.Toggle(_progress, "progress--done", _model.Concluded);
            _stages.Bind(_model.Stages);
            Ui.SetText(_summary, _model.MilestoneSummary);
            while (_milestoneLines.Count < _model.Milestones.Count)
            {
                int index = _milestoneLines.Count;
                var line = new MilestoneLine(() => index < _model.Milestones.Count ? _model.Milestones[index] : null);
                _milestoneLines.Add(line);
                _milestoneBox.Add(line.Root);
                _hints.Attach(line.Root, () => index < _model.Milestones.Count ? _model.Milestones[index].Description : string.Empty);
            }

            for (int i = 0; i < _milestoneLines.Count; i++) _milestoneLines[i].Bind();
            _journal.Bind(_model.Journal);
        }

        private sealed class Lines
        {
            private readonly VisualElement _box;
            private readonly string _style;
            private readonly List<Label> _labels = new List<Label>();

            public Lines(VisualElement parent, string style)
            {
                _box = Ui.Box("front__rows");
                _style = style;
                parent.Add(_box);
            }

            public void Bind(IReadOnlyList<string> lines)
            {
                while (_labels.Count < lines.Count)
                {
                    Label l = Ui.Text(string.Empty, _style, "cc-wrap");
                    _labels.Add(l);
                    _box.Add(l);
                }

                for (int i = 0; i < _labels.Count; i++)
                {
                    bool visible = i < lines.Count;
                    _labels[i].style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                    if (visible) Ui.SetText(_labels[i], lines[i]);
                }
            }
        }

        private sealed class MilestoneLine
        {
            private readonly Func<OpeningMilestoneRow> _current;
            private readonly Label _title;
            private readonly Label _when;
            private readonly Label _window;

            public MilestoneLine(Func<OpeningMilestoneRow> current)
            {
                _current = current;
                Root = Ui.Box("front__row", "opening__milestone");
                _title = Ui.Text(string.Empty, "front__title");
                Root.Add(_title);
                _when = Ui.Text(string.Empty, "front__line");
                Root.Add(_when);
                _window = Ui.Text(string.Empty, "front__note");
                Root.Add(_window);
            }

            public VisualElement Root { get; }

            public void Bind()
            {
                OpeningMilestoneRow r = _current();
                Root.style.display = r != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (r == null) return;
                Ui.SetText(_title, r.Abbr + " · " + r.Name);
                Ui.SetText(_when, r.WhenText);
                Ui.Toggle(_when, "front__sts--green", r.Mark == OpeningMark.OnTime);
                Ui.Toggle(_when, "front__sts--amber", r.Mark == OpeningMark.Late || r.Mark == OpeningMark.Overdue);
                Ui.SetText(_window, r.WindowText);
            }
        }
    }
}
