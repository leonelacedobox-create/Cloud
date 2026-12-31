using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// PALETA DE ÓRDENES (0.0.78, tecla O): recuadro sobre la consola con el campo de búsqueda y las órdenes que casan,
    /// de más a menos pertinente. Cada fila da su sección, su rótulo y su tecla (orden de consola) o su disponibilidad
    /// (orden de partida). Flechas para elegir, INTRO para cursar, ESC para cerrar; el ratón elige y cursa con un clic.
    /// Las filas se reutilizan y solo se rehacen al subir la revisión del modelo.
    /// </summary>
    internal sealed class CommandPaletteView
    {
        private readonly CommandPaletteModel _model;
        private readonly Action<PaletteRow> _execute;
        private readonly Label _header;
        private readonly TextField _field;
        private readonly ScrollView _list;
        private readonly Label _empty;
        private readonly List<RowView> _rows = new List<RowView>();
        private readonly Label _detailTitle;
        private readonly Label _detailText;
        private readonly Label _detailState;
        private readonly Label _feedback;
        private int _seen = -1;
        private int _seenSelected = -2;
        private bool _displayed;
        private bool _typing;

        private sealed class RowView
        {
            public Button Root;
            public Label Section;
            public Label Title;
            public Label State;
            public PaletteRow Row;
        }

        public CommandPaletteView(CommandPaletteModel model, HintLine hints, Action<PaletteRow> execute)
        {
            _model = model;
            _execute = execute;
            Root = Ui.Box("palette");
            Root.pickingMode = PickingMode.Position;

            VisualElement head = Ui.Box("palette__head");
            head.Add(Ui.Text(CommandPaletteModel.Title, "cc-title", "palette__title"));
            _header = Ui.Text(string.Empty, "palette__header");
            head.Add(_header);
            Button close = Ui.Command("CERRAR", () => _model.Hide(), "palette__close");
            hints.Attach(close, () => "CIERRA LA PALETA (ESC). LAS ÓRDENES CURSADAS SIGUEN SU CURSO.");
            head.Add(close);
            Root.Add(head);

            VisualElement bar = Ui.Box("palette__bar");
            bar.Add(Ui.Text("ORDEN", "palette__prompt"));
            _field = new TextField { maxLength = CommandPaletteModel.MaxQuery, isDelayed = false };
            _field.AddToClassList("palette__query");
            _field.RegisterValueChangedCallback(evt => _model.SetQuery(evt.newValue));
            _field.RegisterCallback<FocusInEvent>(_ => _typing = true);
            _field.RegisterCallback<FocusOutEvent>(_ => _typing = false);
            bar.Add(_field);
            Root.Add(bar);

            _list = Ui.Scroll("palette__list");
            _empty = Ui.Text("NINGUNA ORDEN CASA CON LA BÚSQUEDA.", "palette__empty");
            _list.Add(_empty);
            Root.Add(_list);

            VisualElement detail = Ui.Box("palette__detail");
            _detailTitle = Ui.Text(string.Empty, "palette__detail-title");
            _detailText = Ui.Text(string.Empty, "palette__detail-text");
            _detailState = Ui.Text(string.Empty, "palette__detail-state");
            detail.Add(_detailTitle);
            detail.Add(_detailText);
            detail.Add(_detailState);
            Root.Add(detail);

            _feedback = Ui.Text(string.Empty, "palette__feedback");
            Root.Add(_feedback);
            Root.Add(Ui.Text("↑ ↓ ELEGIR · INTRO CURSAR · ESC CERRAR · SIN ACENTOS, POR COMIENZO DE PALABRA", "palette__keys"));
            Root.style.display = DisplayStyle.None;
        }

        public VisualElement Root { get; }

        /// <summary>El campo de búsqueda tiene el foco: las teclas son suyas y no de los atajos.</summary>
        public bool Typing => _typing;

        public void Refresh()
        {
            bool open = _model.Open;
            if (open != _displayed)
            {
                _displayed = open;
                Root.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
                if (open)
                {
                    _field.SetValueWithoutNotify(_model.Query);
                    // Al cuadro siguiente: el carácter de la tecla que la abrió no debe caer en el campo.
                    Root.schedule.Execute(() => _field.Focus());
                }
                else
                {
                    _field.Blur();
                    _typing = false;
                }
            }

            if (!open || _seen == _model.Revision) return;
            _seen = _model.Revision;
            Ui.SetText(_header, _model.Header);

            IReadOnlyList<PaletteRow> rows = _model.Results;
            while (_rows.Count < rows.Count) _rows.Add(NewRow());
            RowView selectedView = null;
            for (int i = 0; i < _rows.Count; i++)
            {
                RowView v = _rows[i];
                bool shown = i < rows.Count;
                v.Root.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                if (!shown)
                {
                    v.Row = null;
                    continue;
                }

                PaletteRow r = rows[i];
                v.Row = r;
                Ui.SetText(v.Section, r.Section);
                Ui.SetText(v.Title, r.Title);
                Ui.SetText(v.State, State(r));
                bool selected = i == _model.Selected;
                if (selected) selectedView = v;
                Ui.Toggle(v.Root, "cc-button--selected", selected);
                Ui.Toggle(v.Root, "palette__row--unavailable", !r.Available);
                Ui.Toggle(v.Root, "palette__row--recent", r.Recent);
                Ui.Toggle(v.Root, "palette__row--order", r.Kind == PaletteKind.Order);
            }

            _empty.style.display = rows.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (selectedView != null && _seenSelected != _model.Selected) _list.ScrollTo(selectedView.Root);
            _seenSelected = _model.Selected;

            PaletteRow s = _model.SelectedRow;
            Ui.SetText(_detailTitle, s != null ? s.Title : "ESCRIBA PARTE DEL NOMBRE DE UNA ORDEN.");
            Ui.SetText(_detailText, s != null ? s.Description : string.Empty);
            Ui.SetText(_detailState, s == null ? string.Empty : Detail(s));
            Ui.SetText(_feedback, _model.Feedback);
            Ui.Toggle(_feedback, "palette__feedback--ok", _model.Feedback.Length > 0 && _model.FeedbackOk);
            Ui.Toggle(_feedback, "palette__feedback--denied", _model.Feedback.Length > 0 && !_model.FeedbackOk);
        }

        private static string State(PaletteRow r)
        {
            if (r.Kind == PaletteKind.Console) return r.Shortcut;
            return r.Available ? "DISPONIBLE" : r.Reason;
        }

        private static string Detail(PaletteRow r)
        {
            if (r.Kind == PaletteKind.Console)
            {
                return r.Shortcut.Length > 0 ? "ORDEN DE CONSOLA · TECLA " + r.Shortcut : "ORDEN DE CONSOLA · SIN TECLA ASIGNADA";
            }

            return r.Entry.Name + " · " + (r.Available ? "SE PUEDE CURSAR AHORA" : "NO DISPONIBLE: " + r.Reason);
        }

        private RowView NewRow()
        {
            var v = new RowView();
            v.Root = Ui.Command(string.Empty, () =>
            {
                if (v.Row != null) _execute?.Invoke(v.Row);
            }, "palette__row");
            v.Root.text = string.Empty;
            v.Section = Ui.Text(string.Empty, "palette__section");
            v.Title = Ui.Text(string.Empty, "palette__row-title");
            v.State = Ui.Text(string.Empty, "palette__state");
            v.Root.Add(v.Section);
            v.Root.Add(v.Title);
            v.Root.Add(v.State);
            _list.Add(v.Root);
            return v;
        }
    }
}
