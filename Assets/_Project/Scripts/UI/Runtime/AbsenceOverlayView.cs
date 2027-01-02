using System;
using System.Collections.Generic;
using Retaguardia.Core.Logging;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// PARTE DE AUSENCIA (0.0.92): panel sobre la consola al volver. Mientras se computa la ausencia muestra la barra de
    /// avance y la hora de campaña alcanzada, y la consola no admite órdenes. Al cerrarse el cómputo da la cabecera, las
    /// secciones del parte (renglones adversos en ámbar) y, a la derecha, los partes INMEDIATO y FLASH recibidos, del más
    /// reciente al más antiguo. ASUMIR EL MANDO (o ENTER) lo retira; el parte sigue en la pestaña ARCHIVO.
    /// </summary>
    internal sealed class AbsenceOverlayView
    {
        private readonly AbsenceModel _model;
        private readonly Label _title;
        private readonly Label _status;
        private readonly VisualElement _progress;
        private readonly VisualElement _progressFill;
        private readonly Label _progressText;
        private readonly VisualElement _headerHost;
        private readonly VisualElement _body;
        private readonly VisualElement _blocksHost;
        private readonly Label _notesTitle;
        private readonly VisualElement _notesHost;
        private readonly Button _assume;
        private readonly List<KeyValueView> _header = new List<KeyValueView>();
        private readonly List<BlockView> _blocks = new List<BlockView>();
        private readonly List<NoteView> _notes = new List<NoteView>();
        private int _seen = -1;
        private bool _displayed;

        private sealed class KeyValueView
        {
            public VisualElement Root;
            public Label Key;
            public Label Value;
        }

        private sealed class BlockView
        {
            public VisualElement Root;
            public Label Title;
            public readonly List<KeyValueView> Rows = new List<KeyValueView>();
        }

        private sealed class NoteView
        {
            public VisualElement Root;
            public Label Stamp;
            public Label Text;
        }

        public AbsenceOverlayView(AbsenceModel model, HintLine hints, Action assume)
        {
            _model = model;
            Root = Ui.Box("absence");
            Root.pickingMode = PickingMode.Position;

            VisualElement head = Ui.Box("absence__head");
            _title = Ui.Text(string.Empty, "cc-title", "absence__title");
            head.Add(_title);
            _assume = Ui.Command("ASUMIR EL MANDO", assume, "cc-button--primary", "absence__assume");
            hints.Attach(_assume, () => "RETIRA EL PARTE Y DEVUELVE LA CONSOLA AL MANDO. EL PARTE QUEDA EN LA PESTAÑA ARCHIVO. TECLA ENTER.");
            head.Add(_assume);
            Root.Add(head);

            _status = Ui.Text(string.Empty, "absence__status", "cc-wrap");
            Root.Add(_status);

            _progress = Ui.Box("absence__progress");
            VisualElement track = Ui.Box("absence__track");
            _progressFill = Ui.Box("absence__fill");
            track.Add(_progressFill);
            _progress.Add(track);
            _progressText = Ui.Text(string.Empty, "absence__progress-text");
            _progress.Add(_progressText);
            Root.Add(_progress);

            _headerHost = Ui.Box("absence__header");
            Root.Add(_headerHost);

            _body = Ui.Box("absence__body");
            ScrollView sheet = Ui.Scroll("absence__sheet");
            _blocksHost = sheet.contentContainer;
            _body.Add(sheet);
            VisualElement radio = Ui.Box("absence__radio");
            _notesTitle = Ui.Text(string.Empty, "absence__notes-title", "cc-wrap");
            radio.Add(_notesTitle);
            ScrollView notes = Ui.Scroll("absence__notes");
            _notesHost = notes.contentContainer;
            radio.Add(notes);
            _body.Add(radio);
            Root.Add(_body);
            Root.style.display = DisplayStyle.None;
        }

        public VisualElement Root { get; }

        /// <summary>El panel está a la vista (la consola le cede el teclado).</summary>
        public bool Displayed => _displayed;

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
            bool computing = _model.Computing;
            Ui.SetText(_title, _model.Title);
            Ui.SetText(_status, _model.Status);
            Ui.Toggle(_status, "absence__status--halted", _model.Halted);
            _progress.style.display = computing ? DisplayStyle.Flex : DisplayStyle.None;
            _headerHost.style.display = computing ? DisplayStyle.None : DisplayStyle.Flex;
            _body.style.display = computing ? DisplayStyle.None : DisplayStyle.Flex;
            _assume.SetEnabled(!computing);
            if (computing)
            {
                _progressFill.style.width = new Length((float)(_model.Progress * 100), LengthUnit.Percent);
                Ui.SetText(_progressText, _model.ProgressText);
                return;
            }

            BindPairs(_header, _headerHost, _model.Header);

            IReadOnlyList<AbsenceBlock> blocks = _model.Blocks;
            while (_blocks.Count < blocks.Count) _blocks.Add(NewBlock());
            for (int i = 0; i < _blocks.Count; i++)
            {
                BlockView v = _blocks[i];
                bool shown = i < blocks.Count;
                v.Root.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                if (!shown) continue;
                AbsenceBlock b = blocks[i];
                Ui.SetText(v.Title, b.Title);
                Ui.Toggle(v.Title, "absence__block-title--adverse", b.Adverse);
                BindLines(v, b.Lines);
            }

            Ui.SetText(_notesTitle, _model.NotesTitle);
            IReadOnlyList<AbsenceNote> notes = _model.Notes;
            while (_notes.Count < notes.Count) _notes.Add(NewNote());
            for (int i = 0; i < _notes.Count; i++)
            {
                NoteView n = _notes[i];
                bool shown = i < notes.Count;
                n.Root.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                if (!shown) continue;
                AbsenceNote note = notes[i];
                Ui.SetText(n.Stamp, note.Stamp + " · " + note.Origin);
                Ui.SetText(n.Text, note.Text);
                Ui.Toggle(n.Root, "absence__note--flash", note.Precedence >= Precedence.Flash);
            }
        }

        private static void BindPairs(List<KeyValueView> views, VisualElement host, IReadOnlyList<KeyValuePair<string, string>> pairs)
        {
            while (views.Count < pairs.Count)
            {
                KeyValueView v = NewPair("absence__pair");
                host.Add(v.Root);
                views.Add(v);
            }

            for (int i = 0; i < views.Count; i++)
            {
                bool shown = i < pairs.Count;
                views[i].Root.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                if (!shown) continue;
                Ui.SetText(views[i].Key, pairs[i].Key);
                Ui.SetText(views[i].Value, pairs[i].Value);
            }
        }

        private static void BindLines(BlockView v, List<AbsenceLine> lines)
        {
            while (v.Rows.Count < lines.Count)
            {
                KeyValueView r = NewPair("absence__row");
                v.Root.Add(r.Root);
                v.Rows.Add(r);
            }

            for (int i = 0; i < v.Rows.Count; i++)
            {
                KeyValueView r = v.Rows[i];
                bool shown = i < lines.Count;
                r.Root.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                if (!shown) continue;
                AbsenceLine line = lines[i];
                Ui.SetText(r.Key, line.Label);
                Ui.SetText(r.Value, line.Value);
                Ui.Toggle(r.Value, "absence__value--adverse", line.Adverse);
                Ui.Toggle(r.Value, "absence__value--quiet", !line.Changed);
            }
        }

        private static KeyValueView NewPair(string cls)
        {
            var v = new KeyValueView { Root = Ui.Box(cls) };
            v.Key = Ui.Text(string.Empty, "absence__key");
            v.Value = Ui.Text(string.Empty, "absence__value");
            v.Root.Add(v.Key);
            v.Root.Add(v.Value);
            return v;
        }

        private BlockView NewBlock()
        {
            var v = new BlockView { Root = Ui.Box("absence__block") };
            v.Title = Ui.Text(string.Empty, "absence__block-title");
            v.Root.Add(v.Title);
            _blocksHost.Add(v.Root);
            return v;
        }

        private NoteView NewNote()
        {
            var n = new NoteView { Root = Ui.Box("absence__note") };
            n.Stamp = Ui.Text(string.Empty, "absence__note-stamp");
            n.Text = Ui.Text(string.Empty, "absence__note-text", "cc-wrap");
            n.Root.Add(n.Stamp);
            n.Root.Add(n.Text);
            _notesHost.Add(n.Root);
            return n;
        }
    }
}
