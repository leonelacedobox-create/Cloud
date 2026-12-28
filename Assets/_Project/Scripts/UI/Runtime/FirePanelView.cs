using System.Collections.Generic;
using Retaguardia.Combat.FireSupport;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Panel "APOYO DE FUEGOS" de la pestaña FRENTE (0.0.49): presión del sector seleccionado con su
    /// barra (prevista y con el fuego en curso), secciones de morteros en alcance, misión y sección a
    /// elegir con la previsión, ORDENAR MISIÓN, misiones en curso con SUSPENDER, PLAN DE FUEGOS,
    /// presión del frente, misiones terminadas y totales. Solo lee <see cref="FireSupportPanel"/> y
    /// entrega las órdenes a <see cref="FrontActions"/>.
    /// </summary>
    internal sealed class FirePanelView
    {
        private readonly PerimeterModel _model;
        private readonly HintLine _hints;
        private readonly FrontActions _actions;
        private readonly Label _level;
        private readonly Label _reason;
        private readonly VisualElement _fill;
        private readonly VisualElement _mitigated;
        private readonly Label _pressure;
        private readonly Label _effect;
        private readonly VisualElement _sourceHost;
        private readonly List<SourceBlock> _sources = new List<SourceBlock>();
        private readonly VisualElement _choiceHost;
        private readonly List<Button> _choices = new List<Button>();
        private readonly Label _choiceText;
        private readonly Label _preview;
        private readonly Label _block;
        private readonly Button _order;
        private readonly Label _noMissions;
        private readonly VisualElement _missionHost;
        private readonly List<MissionBlock> _missions = new List<MissionBlock>();
        private readonly Button _plan;
        private readonly Label _planText;
        private readonly VisualElement _frontHost;
        private readonly List<Label> _front = new List<Label>();
        private readonly Label _frontText;
        private readonly Label _noHistory;
        private readonly VisualElement _historyHost;
        private readonly List<Label> _history = new List<Label>();
        private readonly Label _totals;

        public FirePanelView(PerimeterModel model, HintLine hints, FrontActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions;
            VisualElement body;
            Root = Ui.Panel("APOYO DE FUEGOS", out body, "front__panel", "front__panel--fires");
            _level = Ui.Text(string.Empty, "front__title");
            hints.Attach(_level, () => "PRESIÓN: INFECTADOS POR HORA QUE SE ESPERAN SOBRE EL SECTOR CON LA PROBABILIDAD DE CONTACTO, EL TAMAÑO MEDIO DE LOS GRUPOS DE LA FASE Y LA HORDA ANUNCIADA."
                + " EMERGENCIA CON UNA HORDA ANUNCIADA O UN PICO DE ACTIVIDAD EN CURSO; ELEVADA CON UN PICO ANUNCIADO, UNA HORDA O UN PICO EN UN VECINO O UN VECINO CAÍDO.");
            body.Add(_level);
            _reason = Ui.Text(string.Empty, "front__state");
            body.Add(_reason);
            VisualElement bar = Ui.Box("front__bar", "front__bar--pressure");
            _fill = Ui.Box("front__fill", "front__fill--pressure");
            bar.Add(_fill);
            _mitigated = Ui.Box("front__fill", "front__fill--mitigated");
            bar.Add(_mitigated);
            body.Add(bar);
            _pressure = Ui.Text(string.Empty, "front__note");
            body.Add(_pressure);
            _effect = Ui.Text(string.Empty, "front__note");
            hints.Attach(_effect, () => "EL HOSTIGAMIENTO DISPERSA PARTE DE LOS GRUPOS ANTES DE QUE ALCANCEN LOS ACCESOS Y BATE OTRA PARTE DE LOS QUE LLEGAN. LA BARRERA BATE CADA GRUPO DE LA HORDA EN SU"
                + " APROXIMACIÓN. LA PROTECCIÓN FINAL BATE LOS GRUPOS QUE LLEGAN A CORTA DISTANCIA Y REDUCE EL DESGASTE DE LAS POSICIONES.");
            body.Add(_effect);

            body.Add(Ui.Text("SECCIONES DE MORTEROS EN ALCANCE", "front__heading"));
            _sourceHost = Ui.Box("front__rows");
            body.Add(_sourceHost);

            body.Add(Ui.Text("MISIÓN DE FUEGO", "front__heading"));
            _choiceHost = Ui.Box("front__buttons");
            body.Add(_choiceHost);
            _choiceText = Ui.Text(string.Empty, "front__note");
            body.Add(_choiceText);
            _preview = Ui.Text(string.Empty, "front__state");
            hints.Attach(_preview, () => "PREVISIÓN CON LAS GRANADAS A MANO DE LA SECCIÓN, SU DOTACIÓN Y SU VETERANÍA Y LA COMPOSICIÓN DE LA FASE. LAS MASAS COMPACTAS SUFREN MÁS LA METRALLA;"
                + " LOS CORREDORES SE DISPERSAN Y LOS ACORAZADOS LA RESISTEN.");
            body.Add(_preview);
            VisualElement orderRow = Ui.Box("front__head");
            _block = Ui.Text(string.Empty, "front__note");
            orderRow.Add(_block);
            _order = Ui.Command("ORDENAR MISIÓN", () =>
            {
                if (_model.FireSupport.CanOrder) _actions.OrderFireMission?.Invoke();
            }, "front__button", "front__button--wide");
            hints.Attach(_order, () => _model.FireSupport.CanOrder
                ? "LA SECCIÓN TIRA LA MISIÓN CON TODAS SUS GRANADAS SI HACE FALTA: LA RESERVA SOLO LA RESPETA EL PLAN AUTOMÁTICO. LA REPOSICIÓN SALE DEL DEPÓSITO DEL PUESTO CADA 20 MIN."
                : _model.FireSupport.OrderBlock + ".");
            orderRow.Add(_order);
            body.Add(orderRow);

            body.Add(Ui.Text("MISIONES EN CURSO", "front__heading"));
            _noMissions = Ui.Text("SIN MISIONES DE FUEGO EN CURSO", "front__note");
            body.Add(_noMissions);
            _missionHost = Ui.Box("front__rows");
            body.Add(_missionHost);

            VisualElement planRow = Ui.Box("front__head");
            planRow.Add(Ui.Text("PLAN DE FUEGOS", "front__heading"));
            _plan = Ui.Command("AUTOMÁTICO", () => _actions.ToggleFirePlan?.Invoke(), "front__button");
            hints.Attach(_plan, () => _model.FireSupport.Automatic
                ? "SUSPENDE EL PLAN: LAS MISIONES EN CURSO CONTINÚAN Y LAS NUEVAS SALEN A ORDEN DEL MANDO."
                : "CON EL PLAN, LA CENTRAL ABRE LA MISIÓN QUE CORRESPONDE A CADA EMERGENCIA CON LA SECCIÓN QUE MÁS GRANADAS TIENE DE SOBRA, SIN BAJAR DE SU RESERVA.");
            planRow.Add(_plan);
            body.Add(planRow);
            _planText = Ui.Text(string.Empty, "front__note");
            body.Add(_planText);

            body.Add(Ui.Text("PRESIÓN DEL FRENTE", "front__heading"));
            _frontHost = Ui.Box("front__contacts");
            body.Add(_frontHost);
            _frontText = Ui.Text(string.Empty, "front__note");
            body.Add(_frontText);

            body.Add(Ui.Text("MISIONES TERMINADAS", "front__heading"));
            _noHistory = Ui.Text("SIN MISIONES DE FUEGO DESDE EL ENLACE", "front__note");
            body.Add(_noHistory);
            _historyHost = Ui.Box("front__contacts");
            body.Add(_historyHost);
            _totals = Ui.Text(string.Empty, "front__note");
            body.Add(_totals);
        }

        public VisualElement Root { get; }

        public void Rebuild()
        {
            FireSupportPanel p = _model.FireSupport;
            _sourceHost.Clear();
            _sources.Clear();
            for (int i = 0; i < p.Sources.Count; i++)
            {
                int index = i;
                var block = new SourceBlock(() =>
                {
                    if (index < _model.FireSupport.Sources.Count) _actions.SelectFireSource?.Invoke(_model.FireSupport.Sources[index]);
                });
                _sources.Add(block);
                _sourceHost.Add(block.Root);
            }

            _choiceHost.Clear();
            _choices.Clear();
            for (int i = 0; i < p.Choices.Count; i++)
            {
                int index = i;
                Button b = Ui.Command(p.Choices[i].Name, () =>
                {
                    if (index < _model.FireSupport.Choices.Count) _actions.SelectFireMission?.Invoke(_model.FireSupport.Choices[index]);
                }, "front__button");
                _hints.Attach(b, () => index < _model.FireSupport.Choices.Count ? _model.FireSupport.Choices[index].Description : string.Empty);
                _choices.Add(b);
                _choiceHost.Add(b);
            }

            _missionHost.Clear();
            _missions.Clear();
            for (int i = 0; i < p.Missions.Count; i++)
            {
                int index = i;
                var block = new MissionBlock(() =>
                {
                    if (index < _model.FireSupport.Missions.Count) _actions.CancelFireMission?.Invoke(_model.FireSupport.Missions[index]);
                }, _hints);
                _missions.Add(block);
                _missionHost.Add(block.Root);
            }

            _frontHost.Clear();
            _front.Clear();
            for (int i = 0; i < p.Front.Count; i++)
            {
                Label line = Ui.Text(string.Empty, "front__line");
                _front.Add(line);
                _frontHost.Add(line);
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
            FireSupportPanel p = _model.FireSupport;
            Root.style.display = p.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!p.Visible) return;
            Ui.Toggle(Root, "front__panel--alert", p.Alert);
            Ui.SetText(_level, p.LevelText);
            SetPressureClass(_level, p.Level, true);
            Ui.SetText(_reason, p.ReasonText);
            Ui.SetWidthPercent(_fill, p.Fill);
            SetPressureClass(_fill, p.Level, true);
            Ui.SetWidthPercent(_mitigated, p.MitigatedFill);
            _mitigated.style.display = p.MitigatedFill < p.Fill - 1e-6 ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_pressure, p.PressureText);
            Ui.SetText(_effect, p.EffectText);

            for (int i = 0; i < _sources.Count && i < p.Sources.Count; i++) _sources[i].Bind(p.Sources[i]);

            string choiceText = string.Empty;
            for (int i = 0; i < _choices.Count && i < p.Choices.Count; i++)
            {
                FireChoiceRow row = p.Choices[i];
                Ui.Toggle(_choices[i], "front__button--active", row.Selected);
                Ui.Toggle(_choices[i], "front__button--locked", row.Locked);
                if (row.Selected) choiceText = row.Text;
            }

            Ui.SetText(_choiceText, choiceText);
            Ui.SetText(_preview, p.PreviewText);
            _preview.style.display = p.PreviewText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_block, p.OrderBlock);
            _block.style.display = p.OrderBlock.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _order.SetEnabled(p.CanOrder);

            _noMissions.style.display = p.Missions.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _missions.Count && i < p.Missions.Count; i++) _missions[i].Bind(p.Missions[i]);

            string planLabel = p.Automatic ? "AUTOMÁTICO · ACTIVO" : "AUTOMÁTICO";
            if (_plan.text != planLabel) _plan.text = planLabel;
            Ui.Toggle(_plan, "front__button--active", p.Automatic);
            Ui.SetText(_planText, p.PlanText);

            for (int i = 0; i < _front.Count && i < p.Front.Count; i++)
            {
                FireFrontRow row = p.Front[i];
                Ui.SetText(_front[i], (row.Selected ? "▸ " : "  ") + row.Callsign + " · " + row.Text);
                SetPressureClass(_front[i], row.Level, !row.Fallen && row.Level != PressureLevel.Normal);
                Ui.Toggle(_front[i], "front__sts--fallen", row.Fallen);
            }

            Ui.SetText(_frontText, p.FrontText);
            _noHistory.style.display = p.History.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _history.Count && i < p.History.Count; i++) Ui.SetText(_history[i], p.History[i]);
            Ui.SetText(_totals, p.TotalsText);
        }

        internal static void SetPressureClass(VisualElement e, PressureLevel level, bool on)
        {
            Ui.Toggle(e, "front__sts--green", on && level == PressureLevel.Normal);
            Ui.Toggle(e, "front__sts--amber", on && level == PressureLevel.Elevated);
            Ui.Toggle(e, "front__sts--red", on && level == PressureLevel.Emergency);
        }

        private sealed class SourceBlock
        {
            private readonly Label _title;
            private readonly Label _status;
            private readonly VisualElement _fill;

            public SourceBlock(System.Action select)
            {
                Root = Ui.Box("front__fire-source");
                VisualElement head = Ui.Box("front__head");
                _title = Ui.Text(string.Empty, "front__line");
                head.Add(_title);
                head.Add(Ui.Command("ELEGIR", select, "front__button"));
                Root.Add(head);
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill", "front__fill--rounds");
                bar.Add(_fill);
                Root.Add(bar);
                _status = Ui.Text(string.Empty, "front__note");
                Root.Add(_status);
            }

            public VisualElement Root { get; }

            public void Bind(FireSourceRow row)
            {
                Ui.SetText(_title, row.Title);
                Ui.SetText(_status, row.Status);
                Ui.SetWidthPercent(_fill, row.Fill);
                Ui.Toggle(_fill, "front__fill--weak", row.Fill < 0.25);
                Ui.Toggle(Root, "front__fire-source--selected", row.Selected);
                Ui.Toggle(Root, "front__fire-source--busy", !row.Free);
            }
        }

        private sealed class MissionBlock
        {
            private readonly Label _title;
            private readonly Label _text;
            private readonly VisualElement _fill;
            private readonly Button _cancel;

            public MissionBlock(System.Action cancel, HintLine hints)
            {
                Root = Ui.Box("front__fire-mission");
                VisualElement head = Ui.Box("front__head");
                _title = Ui.Text(string.Empty, "front__line");
                head.Add(_title);
                _cancel = Ui.Command("SUSPENDER", cancel, "front__button");
                hints.Attach(_cancel, () => "SUSPENDE LA MISIÓN: LA SECCIÓN QUEDA LIBRE CON LAS GRANADAS QUE LE QUEDEN.");
                head.Add(_cancel);
                Root.Add(head);
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill", "front__fill--chance");
                bar.Add(_fill);
                Root.Add(bar);
                _text = Ui.Text(string.Empty, "front__note");
                Root.Add(_text);
            }

            public VisualElement Root { get; }

            public void Bind(FireMissionRow row)
            {
                Ui.SetText(_title, row.Title);
                Ui.SetText(_text, row.Text);
                Ui.SetWidthPercent(_fill, row.Progress);
                Ui.Toggle(_text, "front__card-line--alert", row.Short);
                Ui.Toggle(Root, "front__fire-mission--selected", row.OnSelected);
            }
        }
    }
}
