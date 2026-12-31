using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// BANDEJA DE AVISOS (0.0.77, botón AVISOS de la barra superior o tecla N): panel desplegado bajo la barra superior
    /// con los avisos del más reciente al más antiguo (precedencia, hora, clase, titular y estado: EN CURSO, RESUELTO o
    /// agrupados), filtros TODOS / SIN LEER / EN CURSO, LEER TODOS y ARCHIVAR LEÍDOS. Elegir un aviso lo da por leído y
    /// muestra lo que se espera del mando; VER lleva a su pestaña y cierra la bandeja. Las filas se reutilizan y solo se
    /// rehacen al subir la revisión del modelo.
    /// </summary>
    internal sealed class NoticeTrayView
    {
        private static readonly NoticeFilter[] Filters = { NoticeFilter.All, NoticeFilter.Unread, NoticeFilter.Held };
        private static readonly string[] FilterLabels = { "TODOS", "SIN LEER", "EN CURSO" };

        private readonly NoticeTrayModel _model;
        private readonly Action<CommandTab> _openTab;
        private readonly Label _header;
        private readonly Button[] _filters = new Button[Filters.Length];
        private readonly ScrollView _list;
        private readonly Label _empty;
        private readonly List<RowView> _rows = new List<RowView>();
        private readonly Label _detailTitle;
        private readonly Label _detailText;
        private readonly Label _detailState;
        private readonly Button _view;
        private int _seen = -1;
        private bool _displayed;

        private sealed class RowView
        {
            public Button Root;
            public Label Level;
            public Label Stamp;
            public Label Kind;
            public Label Title;
            public Label State;
            public NoticeRow Row;
        }

        public NoticeTrayView(NoticeTrayModel model, HintLine hints, Action<CommandTab> openTab)
        {
            _model = model;
            _openTab = openTab;
            Root = Ui.Box("notices");
            Root.pickingMode = PickingMode.Position;

            VisualElement head = Ui.Box("notices__head");
            head.Add(Ui.Text(NoticeTrayModel.Title, "cc-title", "notices__title"));
            _header = Ui.Text(string.Empty, "notices__header");
            head.Add(_header);
            Button close = Ui.Command("CERRAR", () => _model.SetOpen(false), "notices__close");
            hints.Attach(close, () => "CIERRA LA BANDEJA. LOS AVISOS SE CONSERVAN.");
            head.Add(close);
            Root.Add(head);

            VisualElement bar = Ui.Box("notices__bar");
            for (int i = 0; i < Filters.Length; i++)
            {
                NoticeFilter f = Filters[i];
                _filters[i] = Ui.Command(FilterLabels[i], () => _model.SetFilter(f), "notices__filter");
                bar.Add(_filters[i]);
            }

            bar.Add(Ui.Box("notices__spacer"));
            Button readAll = Ui.Command("LEER TODOS", () => _model.MarkAllRead(), "notices__action");
            hints.Attach(readAll, () => "DA POR LEÍDOS TODOS LOS AVISOS.");
            bar.Add(readAll);
            Button archive = Ui.Command("ARCHIVAR LEÍDOS", () => _model.ArchiveRead(), "notices__action");
            hints.Attach(archive, () => "RETIRA LOS AVISOS LEÍDOS CUYA CONDICIÓN YA NO ESTÁ EN CURSO.");
            bar.Add(archive);
            Root.Add(bar);

            _list = Ui.Scroll("notices__list");
            _empty = Ui.Text("SIN AVISOS EN ESTE FILTRO.", "notices__empty");
            _list.Add(_empty);
            Root.Add(_list);

            VisualElement detail = Ui.Box("notices__detail");
            _detailTitle = Ui.Text(string.Empty, "notices__detail-title");
            _detailText = Ui.Text(string.Empty, "notices__detail-text");
            _detailState = Ui.Text(string.Empty, "notices__detail-state");
            detail.Add(_detailTitle);
            detail.Add(_detailText);
            detail.Add(_detailState);
            _view = Ui.Command("VER", OnView, "notices__view");
            hints.Attach(_view, () => _model.Selected != null && _model.Selected.Tab.HasValue
                ? "LLEVA A LA PESTAÑA " + HelpModel.TabLabel(_model.Selected.Tab.Value) + " Y CIERRA LA BANDEJA."
                : "ELIJA UN AVISO.");
            detail.Add(_view);
            Root.Add(detail);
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
            Ui.SetText(_header, _model.Header);
            for (int i = 0; i < Filters.Length; i++) Ui.Toggle(_filters[i], "cc-button--selected", _model.Filter == Filters[i]);

            IReadOnlyList<NoticeRow> rows = _model.Rows;
            while (_rows.Count < rows.Count) _rows.Add(NewRow());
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

                NoticeRow r = rows[i];
                v.Row = r;
                Ui.SetText(v.Level, LevelMark(r.Level));
                Ui.SetText(v.Stamp, r.Stamp);
                Ui.SetText(v.Kind, r.Kind.Name);
                Ui.SetText(v.Title, r.Title);
                Ui.SetText(v.State, r.State);
                Ui.Toggle(v.Root, "notices__row--unread", !r.Read);
                Ui.Toggle(v.Root, "notices__row--held", r.Held);
                Ui.Toggle(v.Root, "notices__row--priority", r.Level == NoticeLevel.Priority);
                Ui.Toggle(v.Root, "notices__row--immediate", r.Level == NoticeLevel.Immediate);
                Ui.Toggle(v.Root, "cc-button--selected", ReferenceEquals(r, _model.Selected));
            }

            _empty.style.display = rows.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;

            NoticeRow s = _model.Selected;
            Ui.SetText(_detailTitle, s != null ? s.Title : "ELIJA UN AVISO PARA VER LO QUE SE ESPERA DEL MANDO.");
            Ui.SetText(_detailText, s != null ? s.Kind.Description : string.Empty);
            Ui.SetText(_detailState, s == null ? string.Empty
                : s.Kind.Name + " · " + s.Stamp + (s.State.Length > 0 ? " · " + s.State : string.Empty));
            _view.SetEnabled(s != null && s.Tab.HasValue);
        }

        private RowView NewRow()
        {
            var v = new RowView();
            v.Root = Ui.Command(string.Empty, () => _model.Select(v.Row), "notices__row");
            v.Root.text = string.Empty;
            v.Level = Ui.Text(string.Empty, "notices__level");
            v.Stamp = Ui.Text(string.Empty, "notices__stamp");
            v.Kind = Ui.Text(string.Empty, "notices__kind");
            v.Title = Ui.Text(string.Empty, "notices__row-title");
            v.State = Ui.Text(string.Empty, "notices__state");
            v.Root.Add(v.Level);
            v.Root.Add(v.Stamp);
            v.Root.Add(v.Kind);
            v.Root.Add(v.Title);
            v.Root.Add(v.State);
            _list.Add(v.Root);
            return v;
        }

        private void OnView()
        {
            CommandTab? tab = _model.View(_model.Selected);
            if (!tab.HasValue) return;
            _model.SetOpen(false);
            _openTab?.Invoke(tab.Value);
        }

        private static string LevelMark(NoticeLevel level) => level == NoticeLevel.Immediate ? "O" : level == NoticeLevel.Priority ? "P" : "R";
    }
}
