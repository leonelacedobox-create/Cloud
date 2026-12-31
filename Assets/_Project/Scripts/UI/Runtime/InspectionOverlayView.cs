using System;
using System.Collections.Generic;
using Retaguardia.Core.Logging;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// FICHA TÉCNICA (0.0.85): panel sobre la consola con la hoja de una línea, un convoy o un sector. A la izquierda los
    /// apartados con sus magnitudes, cada una teñida por su nivel frente al umbral de inspection.json (normal, aviso,
    /// alarma); a la derecha los últimos partes del diario que nombran la unidad. ANTERIOR y SIGUIENTE (o las flechas)
    /// recorren las unidades de la misma clase; CERRAR (o ESC) la retira. Los apartados y las filas se reutilizan y solo se
    /// repintan al subir la revisión del modelo.
    /// </summary>
    internal sealed class InspectionOverlayView
    {
        private readonly InspectionModel _model;
        private readonly Label _title;
        private readonly Label _position;
        private readonly Label _subtitle;
        private readonly Label _summary;
        private readonly VisualElement _sectionsHost;
        private readonly Label _historyTitle;
        private readonly VisualElement _historyHost;
        private readonly Label _historyEmpty;
        private readonly List<SectionView> _sections = new List<SectionView>();
        private readonly List<NoteView> _notes = new List<NoteView>();
        private int _seen = -1;
        private bool _displayed;

        private sealed class SectionView
        {
            public VisualElement Root;
            public Label Title;
            public readonly List<RowView> Rows = new List<RowView>();
        }

        private sealed class RowView
        {
            public VisualElement Root;
            public Label Label;
            public Label Value;
        }

        private sealed class NoteView
        {
            public VisualElement Root;
            public Label Stamp;
            public Label Text;
        }

        public InspectionOverlayView(InspectionModel model, HintLine hints, Action<int> step)
        {
            _model = model;
            Root = Ui.Box("inspect");
            Root.pickingMode = PickingMode.Position;

            VisualElement head = Ui.Box("inspect__head");
            _title = Ui.Text(string.Empty, "cc-title", "inspect__title");
            head.Add(_title);
            _position = Ui.Text(string.Empty, "inspect__position");
            head.Add(_position);
            Button previous = Ui.Command("ANTERIOR", () => step(-1), "inspect__step");
            hints.Attach(previous, () => "FICHA DE LA UNIDAD ANTERIOR DE LA MISMA CLASE. TECLA FLECHA IZQUIERDA.");
            head.Add(previous);
            Button next = Ui.Command("SIGUIENTE", () => step(1), "inspect__step");
            hints.Attach(next, () => "FICHA DE LA UNIDAD SIGUIENTE DE LA MISMA CLASE. TECLA FLECHA DERECHA.");
            head.Add(next);
            Button close = Ui.Command("CERRAR", () => _model.Close(), "inspect__close");
            hints.Attach(close, () => "CIERRA LA FICHA TÉCNICA. TECLA ESC.");
            head.Add(close);
            Root.Add(head);

            _subtitle = Ui.Text(string.Empty, "inspect__subtitle");
            Root.Add(_subtitle);
            _summary = Ui.Text(string.Empty, "inspect__summary");
            Root.Add(_summary);

            VisualElement body = Ui.Box("inspect__body");
            ScrollView sheet = Ui.Scroll("inspect__sheet");
            _sectionsHost = sheet.contentContainer;
            body.Add(sheet);

            VisualElement history = Ui.Box("inspect__history");
            _historyTitle = Ui.Text(string.Empty, "inspect__history-title");
            history.Add(_historyTitle);
            ScrollView notes = Ui.Scroll("inspect__notes");
            _historyHost = notes.contentContainer;
            _historyEmpty = Ui.Text("SIN PARTES QUE LA NOMBREN EN EL DIARIO RECIENTE.", "inspect__empty");
            _historyHost.Add(_historyEmpty);
            history.Add(notes);
            body.Add(history);
            Root.Add(body);
            Root.style.display = DisplayStyle.None;
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            bool open = _model.Open;
            if (open != _displayed)
            {
                _displayed = open;
                Root.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (!open || _seen == _model.Revision) return;
            _seen = _model.Revision;
            Ui.SetText(_title, _model.Title);
            Ui.SetText(_position, _model.PositionText);
            Ui.SetText(_subtitle, _model.Subtitle);
            Ui.SetText(_summary, _model.Summary);
            Ui.Toggle(Root, "inspect--gone", _model.Gone);
            Ui.Toggle(_summary, "inspect__summary--warning", _model.Worst == InspectionLevel.Warning);
            Ui.Toggle(_summary, "inspect__summary--critical", _model.Worst == InspectionLevel.Critical);

            IReadOnlyList<InspectionSection> sections = _model.Sections;
            while (_sections.Count < sections.Count) _sections.Add(NewSection());
            for (int i = 0; i < _sections.Count; i++)
            {
                SectionView v = _sections[i];
                bool shown = i < sections.Count;
                v.Root.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                if (!shown) continue;
                InspectionSection s = sections[i];
                Ui.SetText(v.Title, s.Title);
                Ui.Toggle(v.Title, "inspect__section-title--warning", s.Level == InspectionLevel.Warning);
                Ui.Toggle(v.Title, "inspect__section-title--critical", s.Level == InspectionLevel.Critical);
                BindRows(v, s.Rows);
            }

            IReadOnlyList<InspectionNote> history = _model.History;
            Ui.SetText(_historyTitle, _model.HistoryTitle);
            _historyEmpty.style.display = history.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            while (_notes.Count < history.Count) _notes.Add(NewNote());
            for (int i = 0; i < _notes.Count; i++)
            {
                NoteView n = _notes[i];
                bool shown = i < history.Count;
                n.Root.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                if (!shown) continue;
                InspectionNote note = history[i];
                Ui.SetText(n.Stamp, note.Stamp + " · " + note.Origin);
                Ui.SetText(n.Text, note.Text);
                Ui.Toggle(n.Root, "inspect__note--flash", note.Precedence >= Precedence.Flash);
                Ui.Toggle(n.Root, "inspect__note--immediate", note.Precedence == Precedence.Immediate);
            }
        }

        private static void BindRows(SectionView v, IReadOnlyList<InspectionRow> rows)
        {
            while (v.Rows.Count < rows.Count)
            {
                var r = new RowView { Root = Ui.Box("inspect__row") };
                r.Label = Ui.Text(string.Empty, "inspect__label");
                r.Value = Ui.Text(string.Empty, "inspect__value");
                r.Root.Add(r.Label);
                r.Root.Add(r.Value);
                v.Root.Add(r.Root);
                v.Rows.Add(r);
            }

            for (int i = 0; i < v.Rows.Count; i++)
            {
                RowView r = v.Rows[i];
                bool shown = i < rows.Count;
                r.Root.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                if (!shown) continue;
                InspectionRow row = rows[i];
                Ui.SetText(r.Label, row.Label);
                Ui.SetText(r.Value, row.Value);
                Ui.Toggle(r.Value, "inspect__value--normal", row.Level == InspectionLevel.Normal);
                Ui.Toggle(r.Value, "inspect__value--warning", row.Level == InspectionLevel.Warning);
                Ui.Toggle(r.Value, "inspect__value--critical", row.Level == InspectionLevel.Critical);
            }
        }

        private SectionView NewSection()
        {
            var v = new SectionView { Root = Ui.Box("inspect__section") };
            v.Title = Ui.Text(string.Empty, "inspect__section-title");
            v.Root.Add(v.Title);
            _sectionsHost.Add(v.Root);
            return v;
        }

        private NoteView NewNote()
        {
            var n = new NoteView { Root = Ui.Box("inspect__note") };
            n.Stamp = Ui.Text(string.Empty, "inspect__note-stamp");
            n.Text = Ui.Text(string.Empty, "inspect__note-text");
            n.Root.Add(n.Stamp);
            n.Root.Add(n.Text);
            _historyHost.Add(n.Root);
            return n;
        }
    }
}
