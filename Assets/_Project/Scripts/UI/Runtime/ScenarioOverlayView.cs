using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// ESCENARIO DE CAMPAÑA (0.0.95): panel sobre la consola con los escenarios por grado a la izquierda y, a la derecha, la
    /// ORDEN DE OPERACIONES del marcado en sus cinco párrafos. Al abrir una campaña no se cierra: la campaña espera en pausa
    /// hasta fijar el escenario. Para el repliegue fija el de la campaña siguiente; para una campaña nueva pide la orden en
    /// dos pasos. Solo lee <see cref="ScenarioModel"/>.
    /// </summary>
    internal sealed class ScenarioOverlayView
    {
        private readonly ScenarioModel _model;
        private readonly Label _title;
        private readonly Label _current;
        private readonly VisualElement _listHost;
        private readonly VisualElement _orderHost;
        private readonly Label _orderTitle;
        private readonly Button _confirm;
        private readonly Button _back;
        private readonly Label _feedback;
        private readonly List<RowView> _rows = new List<RowView>();
        private readonly List<ParagraphView> _paragraphs = new List<ParagraphView>();
        private int _seen = -1;
        private bool _displayed;

        private sealed class RowView
        {
            public Button Root;
            public Label Name;
            public Label Code;
            public Label Legend;
            public Label Terms;
            public string Id = string.Empty;
        }

        private sealed class ParagraphView
        {
            public VisualElement Root;
            public Label Title;
            public readonly List<Label> Lines = new List<Label>();
        }

        public ScenarioOverlayView(ScenarioModel model, HintLine hints, Action<string> select, Action confirm, Action back)
        {
            _model = model;
            Root = Ui.Box("scenario");
            Root.pickingMode = PickingMode.Position;

            VisualElement head = Ui.Box("scenario__head");
            _title = Ui.Text(string.Empty, "cc-title", "scenario__title");
            head.Add(_title);
            _back = Ui.Command("VOLVER", back, "scenario__back");
            hints.Attach(_back, () => "CIERRA EL PANEL SIN CAMBIAR NADA. TECLA ESC.");
            head.Add(_back);
            Root.Add(head);
            _current = Ui.Text(string.Empty, "scenario__current", "cc-wrap");
            Root.Add(_current);

            VisualElement body = Ui.Box("scenario__body");
            ScrollView list = Ui.Scroll("scenario__list");
            _listHost = list.contentContainer;
            body.Add(list);
            VisualElement order = Ui.Box("scenario__order");
            _orderTitle = Ui.Text("ORDEN DE OPERACIONES", "scenario__order-title");
            order.Add(_orderTitle);
            ScrollView sheet = Ui.Scroll("scenario__sheet");
            _orderHost = sheet.contentContainer;
            order.Add(sheet);
            body.Add(order);
            Root.Add(body);

            VisualElement foot = Ui.Box("scenario__foot");
            _feedback = Ui.Text(string.Empty, "scenario__feedback", "cc-wrap");
            foot.Add(_feedback);
            _confirm = Ui.Command(string.Empty, confirm, "cc-button--primary", "scenario__confirm");
            hints.Attach(_confirm, () => _model.Mode == ScenarioChoice.NewCampaign
                ? "DOS PASOS: EL PRIMERO ARMA LA ORDEN Y EL SEGUNDO CIERRA LA CAMPAÑA EN CURSO SIN REPLIEGUE (QUEDA APARTADA EN LA RANURA PREVIA) Y ABRE LA NUEVA."
                : _model.Mode == ScenarioChoice.Regroup
                    ? "FIJA EL ESCENARIO CON QUE SE ABRIRÁ LA CAMPAÑA SIGUIENTE AL CONFIRMAR EL REPLIEGUE."
                    : "FIJA EL ESCENARIO PARA TODA LA CAMPAÑA Y DA LA ORDEN DE OPERACIONES. LA CAMPAÑA ARRANCA CON LA VELOCIDAD AL ABRIR. TECLA ENTER.");
            foot.Add(_confirm);
            Root.Add(foot);
            Root.style.display = DisplayStyle.None;
            _select = select;
        }

        private readonly Action<string> _select;

        public VisualElement Root { get; }

        /// <summary>El panel está a la vista (la consola le cede el teclado).</summary>
        public bool Displayed => _displayed;

        public void Refresh()
        {
            bool open = _model.Open && _model.Available;
            if (open != _displayed)
            {
                _displayed = open;
                Root.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
                _seen = -1;
            }

            if (!open || _seen == _model.Revision) return;
            _seen = _model.Revision;
            Ui.SetText(_title, _model.HeaderText);
            Ui.SetText(_current, _model.CurrentText);
            _back.style.display = _model.Mode == ScenarioChoice.Opening ? DisplayStyle.None : DisplayStyle.Flex;
            _confirm.style.display = _model.ConfirmText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _confirm.text = _model.ConfirmText;
            Ui.Toggle(_confirm, "scenario__confirm--armed", _model.Armed);
            Ui.SetText(_feedback, _model.Feedback);
            _feedback.style.display = _model.Feedback.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;

            IReadOnlyList<ScenarioRow> rows = _model.Rows;
            while (_rows.Count < rows.Count) _rows.Add(NewRow());
            for (int i = 0; i < _rows.Count; i++)
            {
                RowView v = _rows[i];
                bool shown = i < rows.Count;
                v.Root.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                if (!shown) continue;
                ScenarioRow r = rows[i];
                v.Id = r.Id;
                Ui.SetText(v.Name, r.Name + (r.Current ? " · EN CURSO" : r.Default ? " · REFERENCIA" : string.Empty));
                Ui.SetText(v.Code, r.Code);
                Ui.SetText(v.Legend, r.Legend);
                Ui.SetText(v.Terms, r.Terms);
                Ui.Toggle(v.Root, "scenario__row--selected", r.Selected);
                Ui.Toggle(v.Root, "scenario__row--grade2", r.Grade == 2);
                Ui.Toggle(v.Root, "scenario__row--grade3", r.Grade >= 3);
            }

            IReadOnlyList<OrderParagraph> order = _model.Order;
            while (_paragraphs.Count < order.Count) _paragraphs.Add(NewParagraph());
            for (int i = 0; i < _paragraphs.Count; i++)
            {
                ParagraphView p = _paragraphs[i];
                bool shown = i < order.Count;
                p.Root.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                if (!shown) continue;
                OrderParagraph o = order[i];
                Ui.SetText(p.Title, o.Title);
                while (p.Lines.Count < o.Lines.Count)
                {
                    Label l = Ui.Text(string.Empty, "scenario__line", "cc-wrap");
                    p.Root.Add(l);
                    p.Lines.Add(l);
                }

                for (int k = 0; k < p.Lines.Count; k++)
                {
                    bool line = k < o.Lines.Count;
                    p.Lines[k].style.display = line ? DisplayStyle.Flex : DisplayStyle.None;
                    if (line) Ui.SetText(p.Lines[k], o.Lines[k]);
                }
            }
        }

        private RowView NewRow()
        {
            var v = new RowView();
            v.Root = Ui.Command(string.Empty, () => _select?.Invoke(v.Id), "scenario__row");
            v.Name = Ui.Text(string.Empty, "scenario__row-name");
            v.Code = Ui.Text(string.Empty, "scenario__row-code");
            v.Legend = Ui.Text(string.Empty, "scenario__row-legend", "cc-wrap");
            v.Terms = Ui.Text(string.Empty, "scenario__row-terms");
            v.Root.Add(v.Name);
            v.Root.Add(v.Code);
            v.Root.Add(v.Legend);
            v.Root.Add(v.Terms);
            _listHost.Add(v.Root);
            return v;
        }

        private ParagraphView NewParagraph()
        {
            var p = new ParagraphView { Root = Ui.Box("scenario__paragraph") };
            p.Title = Ui.Text(string.Empty, "scenario__paragraph-title");
            p.Root.Add(p.Title);
            _orderHost.Add(p.Root);
            return p;
        }
    }

    /// <summary>
    /// Panel ESCENARIO DE CAMPAÑA de la pestaña ARCHIVO (0.0.95): el escenario en curso con su grado y sus términos, la
    /// orden de operaciones a consulta y la orden de campaña nueva.
    /// </summary>
    internal sealed class ScenarioPanelView
    {
        private readonly ScenarioModel _model;
        private readonly Label _current;
        private readonly Label _legend;
        private readonly Label _terms;

        public ScenarioPanelView(ScenarioModel model, HintLine hints, Action review, Action newCampaign)
        {
            _model = model;
            VisualElement body;
            Root = Ui.Panel("ESCENARIO DE CAMPAÑA", out body, "front__panel");
            _current = Ui.Text(string.Empty, "front__title");
            hints.Attach(_current, () => "EL ESCENARIO SE FIJA AL ABRIR LA CAMPAÑA Y RIGE HASTA SU CIERRE: EXISTENCIAS INICIALES, PRESIÓN ENEMIGA, APOYO DEL ALTO MANDO, CONSUMO, DESGASTE Y VALORACIÓN DE LOS MÉRITOS.");
            body.Add(_current);
            _legend = Ui.Text(string.Empty, "front__line", "cc-wrap");
            body.Add(_legend);
            _terms = Ui.Text(string.Empty, "front__note");
            body.Add(_terms);
            VisualElement buttons = Ui.Box("front__postures");
            Button order = Ui.Command("ORDEN DE OPERACIONES", review, "front__button");
            hints.Attach(order, () => "ABRE LA ORDEN DE OPERACIONES DE LA CAMPAÑA EN CURSO Y LA DE LOS DEMÁS ESCENARIOS, A CONSULTA.");
            buttons.Add(order);
            Button fresh = Ui.Command("NUEVA CAMPAÑA", newCampaign, "front__button", "front__button--danger");
            hints.Attach(fresh, () => "CIERRA LA CAMPAÑA EN CURSO SIN REPLIEGUE Y ABRE UNA CAMPAÑA 1 CON EL ESCENARIO ELEGIDO, SIN DOCTRINA NI HOJA DE SERVICIOS. LA ANTERIOR QUEDA APARTADA EN LA RANURA PREVIA.");
            buttons.Add(fresh);
            body.Add(buttons);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Available ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Available) return;
            Ui.SetText(_current, _model.CurrentText);
            ScenarioRow current = null;
            for (int i = 0; i < _model.Rows.Count; i++)
            {
                if (_model.Rows[i].Current || (current == null && _model.Rows[i].Selected)) current = _model.Rows[i];
            }

            Ui.SetText(_legend, current != null ? current.Legend : string.Empty);
            Ui.SetText(_terms, current != null ? current.Code + " · " + current.Terms : string.Empty);
        }
    }
}
