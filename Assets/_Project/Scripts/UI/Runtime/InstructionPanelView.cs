using System;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes del panel de instrucción hacia el anfitrión.</summary>
    internal sealed class InstructionActions
    {
        /// <summary>Abre la ficha del término en AYUDA Y GLOSARIO.</summary>
        public Action<GlossaryEntry> OpenTerm;

        /// <summary>Lleva a la pestaña del paso en curso.</summary>
        public Action<CommandTab> OpenTab;
    }

    /// <summary>
    /// INSTRUCCIÓN INICIAL (0.0.76): ficha fija en la esquina de la zona de pestañas con el paso en curso (rótulo, dónde
    /// se cumple, la orden y su motivo), sus objetivos con cifra y barra, los términos del glosario que enseña, el último
    /// paso anotado y las órdenes OMITIR PASO, TERMINAR INSTRUCCIÓN (con confirmación) y OCULTAR. Cumplida o terminada,
    /// muestra el resumen y REPETIR INSTRUCCIÓN. Los elementos se reutilizan y solo se rehacen al subir la revisión.
    /// </summary>
    internal sealed class InstructionPanelView
    {
        private const int GoalSlots = InstructionValidatorLimits.Goals;
        private const int TermSlots = InstructionValidatorLimits.Terms;

        private readonly InstructionModel _model;
        private readonly InstructionActions _actions;
        private readonly Label _header;
        private readonly VisualElement _bar;
        private readonly Label _name;
        private readonly Button _where;
        private readonly Label _text;
        private readonly Label _purpose;
        private readonly VisualElement _goalsBox;
        private readonly VisualElement[] _goalRows = new VisualElement[GoalSlots];
        private readonly Label[] _goalMarks = new Label[GoalSlots];
        private readonly Label[] _goalLabels = new Label[GoalSlots];
        private readonly Label[] _goalProgress = new Label[GoalSlots];
        private readonly VisualElement[] _goalBars = new VisualElement[GoalSlots];
        private readonly VisualElement _termsBox;
        private readonly Button[] _terms = new Button[TermSlots];
        private readonly Label _last;
        private readonly Label _summary;
        private readonly VisualElement _foot;
        private readonly Button _skip;
        private readonly Button _close;
        private readonly Button _restart;
        private int _seen = -1;
        private bool _displayed;

        public InstructionPanelView(InstructionModel model, HintLine hints, InstructionActions actions)
        {
            _model = model;
            _actions = actions;
            Root = Ui.Box("instruction");

            VisualElement head = Ui.Box("instruction__head");
            head.Add(Ui.Text(InstructionModel.Title, "cc-title", "instruction__title"));
            _header = Ui.Text(string.Empty, "instruction__header");
            head.Add(_header);
            Button hide = Ui.Command("OCULTAR", () => _model.Hide(), "instruction__hide");
            hints.Attach(hide, () => "OCULTA EL PANEL; LA INSTRUCCIÓN SIGUE. LA TECLA DE INSTRUCCIÓN LO VUELVE A MOSTRAR.");
            head.Add(hide);
            Root.Add(head);

            VisualElement track = Ui.Box("instruction__track");
            _bar = Ui.Box("instruction__bar");
            track.Add(_bar);
            Root.Add(track);

            _name = Ui.Text(string.Empty, "instruction__name");
            Root.Add(_name);
            _where = Ui.Command(string.Empty, () =>
            {
                if (_model.TabTarget.HasValue) _actions.OpenTab?.Invoke(_model.TabTarget.Value);
            }, "instruction__where");
            hints.Attach(_where, () => _model.TabTarget.HasValue ? "LLEVA A LA PESTAÑA DEL PASO." : "EL PASO SE CUMPLE EN LA RADIO O EN LA BARRA SUPERIOR.");
            Root.Add(_where);
            _text = Ui.Text(string.Empty, "instruction__text");
            Root.Add(_text);
            _purpose = Ui.Text(string.Empty, "instruction__purpose");
            Root.Add(_purpose);

            _goalsBox = Ui.Box("instruction__goals");
            _goalsBox.Add(Ui.Text("OBJETIVOS", "instruction__block-title"));
            for (int i = 0; i < GoalSlots; i++)
            {
                VisualElement row = Ui.Box("instruction__goal");
                VisualElement line = Ui.Box("instruction__goal-line");
                _goalMarks[i] = Ui.Text("□", "instruction__goal-mark");
                _goalLabels[i] = Ui.Text(string.Empty, "instruction__goal-label");
                _goalProgress[i] = Ui.Text(string.Empty, "instruction__goal-progress");
                line.Add(_goalMarks[i]);
                line.Add(_goalLabels[i]);
                line.Add(_goalProgress[i]);
                row.Add(line);
                VisualElement goalTrack = Ui.Box("instruction__goal-track");
                _goalBars[i] = Ui.Box("instruction__goal-bar");
                goalTrack.Add(_goalBars[i]);
                row.Add(goalTrack);
                _goalRows[i] = row;
                _goalsBox.Add(row);
            }

            Root.Add(_goalsBox);

            _termsBox = Ui.Box("instruction__terms");
            _termsBox.Add(Ui.Text("GLOSARIO", "instruction__terms-label"));
            for (int i = 0; i < TermSlots; i++)
            {
                int slot = i;
                Button chip = Ui.Command(string.Empty, () => OpenTerm(slot), "instruction__term");
                hints.Attach(chip, () => slot < _model.Terms.Count ? "ABRE LA FICHA DE " + _model.Terms[slot].Headword + " EN LA AYUDA." : string.Empty);
                _terms[i] = chip;
                _termsBox.Add(chip);
            }

            Root.Add(_termsBox);

            _summary = Ui.Text(string.Empty, "instruction__summary");
            Root.Add(_summary);
            _last = Ui.Text(string.Empty, "instruction__last");
            Root.Add(_last);

            _foot = Ui.Box("instruction__foot");
            _skip = Ui.Command("OMITIR PASO", () => _model.Skip(), "instruction__skip");
            hints.Attach(_skip, () => "ANOTA EL PASO COMO OMITIDO Y PASA AL SIGUIENTE.");
            _close = Ui.Command("TERMINAR INSTRUCCIÓN", () => _model.RequestClose(), "instruction__close");
            hints.Attach(_close, () => _model.ConfirmingClose ? "PULSE DE NUEVO PARA TERMINAR LA INSTRUCCIÓN." : "DA LA INSTRUCCIÓN POR TERMINADA; PIDE CONFIRMACIÓN.");
            _restart = Ui.Command("REPETIR INSTRUCCIÓN", () => _model.Restart(), "instruction__restart");
            hints.Attach(_restart, () => "BORRA EL AVANCE Y EMPIEZA POR EL PRIMER PASO.");
            _foot.Add(_skip);
            _foot.Add(_close);
            _foot.Add(_restart);
            Root.Add(_foot);
            Root.style.display = DisplayStyle.None;
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            bool visible = _model.Visible;
            if (visible != _displayed)
            {
                _displayed = visible;
                Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (!visible || _seen == _model.Revision) return;
            _seen = _model.Revision;

            InstructionDefinition step = _model.Current;
            bool active = step != null;
            Ui.SetText(_header, _model.Header);
            Ui.SetWidthPercent(_bar, _model.Fraction);
            Ui.SetText(_name, active ? step.Name : _model.Finished ? "INSTRUCCIÓN CUMPLIDA" : "INSTRUCCIÓN TERMINADA");
            _where.text = active ? _model.TabLine : string.Empty;
            _where.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.Toggle(_where, "instruction__where--link", active && _model.TabTarget.HasValue);
            Ui.SetText(_text, active ? step.Description : string.Empty);
            _text.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_purpose, active ? step.Purpose : string.Empty);
            _purpose.style.display = active && step.Purpose.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;

            _goalsBox.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < GoalSlots; i++)
            {
                bool shown = active && i < _model.Goals.Count;
                _goalRows[i].style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                if (!shown) continue;
                InstructionGoalRow row = _model.Goals[i];
                Ui.SetText(_goalMarks[i], row.Met ? "■" : "□");
                Ui.SetText(_goalLabels[i], row.Label);
                Ui.SetText(_goalProgress[i], row.Progress);
                Ui.SetWidthPercent(_goalBars[i], row.Fraction);
                Ui.Toggle(_goalRows[i], "instruction__goal--met", row.Met);
            }

            int terms = active ? _model.Terms.Count : 0;
            _termsBox.style.display = terms > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < TermSlots; i++)
            {
                bool shown = i < terms;
                _terms[i].style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                if (shown) _terms[i].text = _model.Terms[i].Headword;
            }

            Ui.SetText(_summary, _model.Summary);
            _summary.style.display = _model.Summary.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_last, _model.LastLine);
            _last.style.display = _model.LastLine.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;

            _skip.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
            _close.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
            _close.text = _model.ConfirmingClose ? "CONFIRMAR: TERMINAR" : "TERMINAR INSTRUCCIÓN";
            Ui.Toggle(_close, "instruction__close--confirm", _model.ConfirmingClose);
            _restart.style.display = active ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private void OpenTerm(int slot)
        {
            if (slot < _model.Terms.Count) _actions.OpenTerm?.Invoke(_model.Terms[slot]);
        }
    }

    /// <summary>Topes de instruction.json que fijan los huecos del panel (los mismos que su validador).</summary>
    internal static class InstructionValidatorLimits
    {
        public const int Goals = 4;

        public const int Terms = 4;
    }
}
