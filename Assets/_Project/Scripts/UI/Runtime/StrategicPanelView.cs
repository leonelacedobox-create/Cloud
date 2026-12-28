using System.Collections.Generic;
using Retaguardia.Combat.Strategic;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Panel "SECTOR SOSTENIDO" de la pestaña FRENTE (0.0.51): grado de sostenimiento del sector
    /// seleccionado con la barra de horas sostenido y las marcas de ESTABLECIDO y CONSOLIDADO,
    /// bonificación en vigor con su desglose y su barra, efectos a pleno y en vigor, producción y
    /// efectos medidos, explotación con sus tres niveles, bonificación de las últimas 24 horas,
    /// sostenimiento del frente, registro y totales. Solo lee <see cref="StrategicPanel"/> y entrega la
    /// orden de explotación a <see cref="FrontActions"/>.
    /// </summary>
    internal sealed class StrategicPanelView
    {
        private readonly PerimeterModel _model;
        private readonly HintLine _hints;
        private readonly FrontActions _actions;
        private readonly Label _grade;
        private readonly VisualElement _gradeFill;
        private readonly VisualElement[] _gradeMarks = new VisualElement[2];
        private readonly Label _factor;
        private readonly VisualElement _factorFill;
        private readonly Label _warning;
        private readonly Label _bonusText;
        private readonly VisualElement _bonusHost;
        private readonly List<Label> _bonus = new List<Label>();
        private readonly Label _output;
        private readonly Label _measured;
        private readonly VisualElement _levelHost;
        private readonly List<LevelBlock> _levels = new List<LevelBlock>();
        private readonly Label _exploitation;
        private readonly VisualElement _hours;
        private readonly VisualElement[] _hourBars = new VisualElement[24];
        private readonly VisualElement _frontHost;
        private readonly List<FrontBlock> _front = new List<FrontBlock>();
        private readonly Label _frontText;
        private readonly Label _noHistory;
        private readonly VisualElement _historyHost;
        private readonly List<Label> _history = new List<Label>();
        private readonly Label _totals;

        public StrategicPanelView(PerimeterModel model, HintLine hints, FrontActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions;
            VisualElement body;
            Root = Ui.Panel("SECTOR SOSTENIDO", out body, "front__panel", "front__panel--held");
            _grade = Ui.Text(string.Empty, "front__title");
            hints.Attach(_grade, () => "CADA SECTOR EN NUESTRAS MANOS DA SU BONIFICACIÓN A LA RETAGUARDIA. INICIAL AL ENLACE O AL RECUPERARLO (40 %), ESTABLECIDO A LAS 12 H SOSTENIDO SIN CAER (75 %),"
                + " CONSOLIDADO A LAS 48 H (100 %). AL ENLACE LOS SECTORES QUE YA SE SOSTENÍAN LLEVAN " + StrategicState.InitialHeldHours.ToString("0") + " H. EN ROJO LAS HORAS NO CUENTAN; CON LA CAÍDA VUELVEN A CERO.");
            body.Add(_grade);
            VisualElement gradeBar = Ui.Box("front__bar", "front__bar--index");
            _gradeFill = Ui.Box("front__fill", "front__fill--held");
            gradeBar.Add(_gradeFill);
            _gradeMarks[0] = Ui.Box("front__mark", "front__mark--amber");
            _gradeMarks[1] = Ui.Box("front__mark", "front__mark--green");
            gradeBar.Add(_gradeMarks[0]);
            gradeBar.Add(_gradeMarks[1]);
            body.Add(gradeBar);
            _factor = Ui.Text(string.Empty, "front__state");
            hints.Attach(_factor, () => "LA BONIFICACIÓN EN VIGOR ES LA DEL GRADO POR LA DEL ESTADO DEL SECTOR (VERDE 100 %, ÁMBAR 70 %, ROJO 30 %, CAÍDO 0 %) POR LA DE LA EXPLOTACIÓN"
                + " (RESTRINGIDA 50 %, ORDINARIA 100 %, INTENSIVA 150 %).");
            body.Add(_factor);
            VisualElement factorBar = Ui.Box("front__bar");
            _factorFill = Ui.Box("front__fill", "front__fill--held");
            factorBar.Add(_factorFill);
            body.Add(factorBar);
            _warning = Ui.Text(string.Empty, "front__note", "front__line--warning");
            body.Add(_warning);

            body.Add(Ui.Text("BONIFICACIÓN DEL SECTOR", "front__heading"));
            _bonusText = Ui.Text(string.Empty, "front__note");
            body.Add(_bonusText);
            _bonusHost = Ui.Box("front__contacts");
            body.Add(_bonusHost);
            _output = Ui.Text(string.Empty, "front__note");
            body.Add(_output);
            _measured = Ui.Text(string.Empty, "front__note");
            body.Add(_measured);

            body.Add(Ui.Text("EXPLOTACIÓN", "front__heading"));
            _levelHost = Ui.Box("front__buttons");
            body.Add(_levelHost);
            _exploitation = Ui.Text(string.Empty, "front__note");
            body.Add(_exploitation);

            body.Add(Ui.Text("BONIFICACIÓN EN LAS ÚLTIMAS 24 H", "front__heading"));
            _hours = Ui.Box("front__held-hours");
            for (int i = 0; i < _hourBars.Length; i++)
            {
                VisualElement column = Ui.Box("front__held-hour");
                _hourBars[i] = Ui.Box("front__held-hour-fill");
                column.Add(_hourBars[i]);
                _hours.Add(column);
            }

            body.Add(_hours);

            body.Add(Ui.Text("SECTORES SOSTENIDOS DEL FRENTE", "front__heading"));
            _frontHost = Ui.Box("front__rows");
            body.Add(_frontHost);
            _frontText = Ui.Text(string.Empty, "front__note");
            body.Add(_frontText);

            body.Add(Ui.Text("REGISTRO", "front__heading"));
            _noHistory = Ui.Text("SIN GRADOS, PÉRDIDAS NI ÓRDENES DE EXPLOTACIÓN DESDE EL ENLACE", "front__note");
            body.Add(_noHistory);
            _historyHost = Ui.Box("front__contacts");
            body.Add(_historyHost);
            _totals = Ui.Text(string.Empty, "front__note");
            body.Add(_totals);
        }

        public VisualElement Root { get; }

        public void Rebuild()
        {
            StrategicPanel p = _model.Strategic;
            _bonusHost.Clear();
            _bonus.Clear();
            for (int i = 0; i < p.Bonus.Count; i++)
            {
                Label line = Ui.Text(string.Empty, "front__line");
                _bonus.Add(line);
                _bonusHost.Add(line);
            }

            _levelHost.Clear();
            _levels.Clear();
            for (int i = 0; i < p.Levels.Count; i++)
            {
                int index = i;
                var block = new LevelBlock(() => index < _model.Strategic.Levels.Count ? _model.Strategic.Levels[index] : null, _actions, _hints);
                _levels.Add(block);
                _levelHost.Add(block.Root);
            }

            _frontHost.Clear();
            _front.Clear();
            for (int i = 0; i < p.Front.Count; i++)
            {
                var block = new FrontBlock();
                _front.Add(block);
                _frontHost.Add(block.Root);
            }

            _historyHost.Clear();
            _history.Clear();
            for (int i = 0; i < p.History.Count; i++)
            {
                Label line = Ui.Text(string.Empty, "front__contact");
                _history.Add(line);
                _historyHost.Add(line);
            }
        }

        public void Bind()
        {
            StrategicPanel p = _model.Strategic;
            Root.style.display = p.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!p.Visible) return;
            Ui.Toggle(Root, "front__panel--alert", p.Alert);
            Ui.SetText(_grade, p.Callsign + " · " + p.GradeText);
            SetGradeClass(_grade, p.Grade, p.Held);
            Ui.SetWidthPercent(_gradeFill, p.GradeProgress);
            for (int i = 0; i < _gradeMarks.Length && i < p.Marks.Count; i++) _gradeMarks[i].style.left = new Length((float)(p.Marks[i] * 100), LengthUnit.Percent);
            Ui.SetText(_factor, p.FactorText);
            Ui.SetWidthPercent(_factorFill, p.Fill);
            Ui.SetText(_warning, p.WarningText);
            _warning.style.display = p.WarningText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;

            Ui.SetText(_bonusText, "A PLENO: " + p.BonusText);
            for (int i = 0; i < _bonus.Count && i < p.Bonus.Count; i++)
            {
                StrategicBonusRow row = p.Bonus[i];
                Ui.SetText(_bonus[i], row.Full + " → EN VIGOR " + row.Now + " · " + row.Total);
            }

            Ui.SetText(_output, p.OutputText);
            _output.style.display = p.OutputText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_measured, p.MeasuredText);
            _measured.style.display = p.MeasuredText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;

            for (int i = 0; i < _levels.Count && i < p.Levels.Count; i++) _levels[i].Bind(p.Levels[i]);
            Ui.SetText(_exploitation, p.ExploitationText);

            for (int i = 0; i < _hourBars.Length && i < p.HourFactors.Count; i++)
            {
                _hourBars[i].style.height = new Length((float)(System.Math.Max(0, System.Math.Min(1.5, p.HourFactors[i])) / 1.5 * 100), LengthUnit.Percent);
            }

            for (int i = 0; i < _front.Count && i < p.Front.Count; i++) _front[i].Bind(p.Front[i]);
            Ui.SetText(_frontText, p.FrontText);
            _noHistory.style.display = p.History.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _history.Count && i < p.History.Count; i++) Ui.SetText(_history[i], p.History[i]);
            Ui.SetText(_totals, p.TotalsText);
        }

        /// <summary>Verde CONSOLIDADO, ámbar ESTABLECIDO o INICIAL, rojo caído.</summary>
        internal static void SetGradeClass(VisualElement e, HoldGrade grade, bool held)
        {
            Ui.Toggle(e, "front__sts--green", held && grade == HoldGrade.Consolidated);
            Ui.Toggle(e, "front__sts--amber", held && grade < HoldGrade.Consolidated);
            Ui.Toggle(e, "front__sts--red", !held);
        }

        private sealed class LevelBlock
        {
            private readonly System.Func<StrategicExploitationRow> _current;
            private readonly Button _button;

            public LevelBlock(System.Func<StrategicExploitationRow> current, FrontActions actions, HintLine hints)
            {
                _current = current;
                _button = Ui.Command(string.Empty, () =>
                {
                    StrategicExploitationRow row = _current();
                    if (row != null && row.CanSelect) actions.SetExploitation?.Invoke(row);
                }, "front__button");
                hints.Attach(_button, () =>
                {
                    StrategicExploitationRow row = _current();
                    return row == null ? string.Empty : row.Name + ": " + row.Text + ". " + row.Description;
                });
                Root = _button;
            }

            public VisualElement Root { get; }

            public void Bind(StrategicExploitationRow row)
            {
                string label = row.Selected ? row.Name + (row.Suspended ? " · SUSPENDIDA" : " · EN VIGOR") : row.Name;
                if (_button.text != label) _button.text = label;
                Ui.Toggle(_button, "front__button--active", row.Selected);
                Ui.Toggle(_button, "front__button--warning", row.Suspended);
                _button.SetEnabled(row.CanSelect || row.Selected);
            }
        }

        private sealed class FrontBlock
        {
            private readonly Label _text;
            private readonly VisualElement _fill;

            public FrontBlock()
            {
                Root = Ui.Box("front__held-sector");
                _text = Ui.Text(string.Empty, "front__line");
                Root.Add(_text);
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill", "front__fill--held");
                bar.Add(_fill);
                Root.Add(bar);
            }

            public VisualElement Root { get; }

            public void Bind(StrategicFrontRow row)
            {
                Ui.SetText(_text, (row.Selected ? "▸ " : "  ") + row.Callsign + " · " + row.Text);
                SetGradeClass(_text, row.Grade, !row.Fallen);
                Ui.SetWidthPercent(_fill, row.Fill);
                Ui.Toggle(Root, "front__held-sector--selected", row.Selected);
                Ui.Toggle(Root, "front__held-sector--fallen", row.Fallen);
            }
        }
    }
}
