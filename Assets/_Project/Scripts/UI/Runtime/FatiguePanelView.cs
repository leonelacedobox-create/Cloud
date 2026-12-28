using System.Collections.Generic;
using Retaguardia.Combat.Fatigue;
using Retaguardia.Combat.Garrison;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Panel "FATIGA Y ROTACIÓN" de la pestaña FRENTE (0.0.50): peor escuadra del sector seleccionado,
    /// equilibrio de la postura y reserva de rotación; una ficha por escuadra con su barra de fatiga y
    /// las marcas de CANSADA, AGOTADA y EXTENUADA, ritmo, efectos y DESCANSO, VOLVER AL PUESTO y RELEVAR;
    /// ROTACIÓN AUTOMÁTICA del sector; relevos en curso; fatiga del frente, historial y totales. Solo lee
    /// <see cref="FatiguePanel"/> y entrega las órdenes a <see cref="FrontActions"/>.
    /// </summary>
    internal sealed class FatiguePanelView
    {
        private readonly PerimeterModel _model;
        private readonly HintLine _hints;
        private readonly FrontActions _actions;
        private readonly Label _worst;
        private readonly Label _equilibrium;
        private readonly Label _reserve;
        private readonly VisualElement _squadHost;
        private readonly List<SquadBlock> _squads = new List<SquadBlock>();
        private readonly Button _auto;
        private readonly Label _autoText;
        private readonly Label _noReliefs;
        private readonly VisualElement _reliefHost;
        private readonly List<ReliefBlock> _reliefs = new List<ReliefBlock>();
        private readonly VisualElement _frontHost;
        private readonly List<Label> _front = new List<Label>();
        private readonly Label _frontText;
        private readonly Label _noHistory;
        private readonly VisualElement _historyHost;
        private readonly List<Label> _history = new List<Label>();
        private readonly Label _totals;

        public FatiguePanelView(PerimeterModel model, HintLine hints, FrontActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions;
            VisualElement body;
            Root = Ui.Panel("FATIGA Y ROTACIÓN", out body, "front__panel", "front__panel--fatigue");
            _worst = Ui.Text(string.Empty, "front__title");
            hints.Attach(_worst, () => "FATIGA DE 0 A 100. CANSADA DESDE 50: FUEGO −10 %, MUNICIÓN +12 %, BAJAS +10 %. AGOTADA DESDE 70: FUEGO −22 %, MUNICIÓN +30 %, BAJAS +25 %."
                + " EXTENUADA DESDE 85: FUEGO −38 %, MUNICIÓN +55 %, BAJAS +50 % Y CAÍDAS POR AGOTAMIENTO. MEJORA DE NIVEL 5 PUNTOS POR DEBAJO DE SU SUELO.");
            body.Add(_worst);
            _equilibrium = Ui.Text(string.Empty, "front__state");
            hints.Attach(_equilibrium, () => "EN SU PUESTO LA ESCUADRA SUBE " + FatigueState.Points(FatigueState.RisePerHour) + " PUNTOS POR HORA HASTA EL EQUILIBRIO DE LA POSTURA Y BAJA "
                + FatigueState.LineRecoveryPerHour.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " POR HORA HACIA ÉL. CADA CONTACTO LA CARGA: MÁS A CORTA DISTANCIA,"
                + " MÁS EN UNA INFILTRACIÓN Y MÁS DE NOCHE. LA MARCHA Y EL ASALTO TAMBIÉN CANSAN.");
            body.Add(_equilibrium);
            _reserve = Ui.Text(string.Empty, "front__note");
            hints.Attach(_reserve, () => "PARA ROTAR SIN DEJAR UN ACCESO SIN GUARNECER HACE FALTA UNA ESCUADRA EN DESCANSO QUE RELEVE O UN PUESTO GUARNECIDO POR DOS ESCUADRAS."
                + " EL DESCANSO EN LA RETAGUARDIA DEL SECTOR RECUPERA " + FatigueState.Points(FatigueState.RestPerHour) + " PUNTOS POR HORA (" + FatigueState.Points(FatigueState.NightRestPerHour)
                + " DE NOCHE) Y SE INTERRUMPE CON UN CONTACTO EN EL SECTOR.");
            body.Add(_reserve);

            body.Add(Ui.Text("ESCUADRAS DEL SECTOR", "front__heading"));
            _squadHost = Ui.Box("front__rows");
            body.Add(_squadHost);

            VisualElement autoRow = Ui.Box("front__head");
            autoRow.Add(Ui.Text("ROTACIÓN AUTOMÁTICA", "front__heading"));
            _auto = Ui.Command("AUTOMÁTICA", () =>
            {
                if (_model.Fatigue.CanToggle) _actions.ToggleRotation?.Invoke();
            }, "front__button");
            hints.Attach(_auto, () => _model.Fatigue.Auto
                ? "SUSPENDE LA ROTACIÓN DEL SECTOR: LOS RELEVOS EN CURSO TERMINAN Y LAS ESCUADRAS EN DESCANSO SE QUEDAN HASTA NUEVA ORDEN."
                : "CADA " + FatigueState.AutoEvery + " MIN LA JEFATURA RELEVA LAS ESCUADRAS CANSADAS CON LAS DEL SECTOR EN DESCANSO AL MENOS " + FatigueState.Points(FatigueState.FreshGap)
                  + " PUNTOS MÁS FRESCAS, DA DESCANSO A LAS QUE LO PERMITEN Y LAS DEVUELVE A SU PUESTO; ANTE UNA HORDA O UN PICO SOBRE EL SECTOR, TODAS LAS QUE PUEDEN COMBATIR VUELVEN.");
            autoRow.Add(_auto);
            body.Add(autoRow);
            _autoText = Ui.Text(string.Empty, "front__note");
            body.Add(_autoText);

            body.Add(Ui.Text("RELEVOS EN CURSO", "front__heading"));
            _noReliefs = Ui.Text("SIN RELEVOS EN CURSO", "front__note");
            body.Add(_noReliefs);
            _reliefHost = Ui.Box("front__rows");
            body.Add(_reliefHost);

            body.Add(Ui.Text("FATIGA DEL FRENTE", "front__heading"));
            _frontHost = Ui.Box("front__contacts");
            body.Add(_frontHost);
            _frontText = Ui.Text(string.Empty, "front__note");
            body.Add(_frontText);

            body.Add(Ui.Text("ROTACIONES", "front__heading"));
            _noHistory = Ui.Text("SIN RELEVOS NI DESCANSOS DESDE EL ENLACE", "front__note");
            body.Add(_noHistory);
            _historyHost = Ui.Box("front__contacts");
            body.Add(_historyHost);
            _totals = Ui.Text(string.Empty, "front__note");
            body.Add(_totals);
        }

        public VisualElement Root { get; }

        public void Rebuild()
        {
            FatiguePanel p = _model.Fatigue;
            _squadHost.Clear();
            _squads.Clear();
            for (int i = 0; i < p.Squads.Count; i++)
            {
                int index = i;
                var block = new SquadBlock(() => index < _model.Fatigue.Squads.Count ? _model.Fatigue.Squads[index] : null, _actions, _hints);
                _squads.Add(block);
                _squadHost.Add(block.Root);
            }

            _reliefHost.Clear();
            _reliefs.Clear();
            for (int i = 0; i < p.Reliefs.Count; i++)
            {
                var block = new ReliefBlock();
                _reliefs.Add(block);
                _reliefHost.Add(block.Root);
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
            FatiguePanel p = _model.Fatigue;
            Root.style.display = p.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!p.Visible) return;
            Ui.Toggle(Root, "front__panel--alert", p.Alert);
            Ui.SetText(_worst, p.WorstText);
            SetLevelClass(_worst, p.Level, true);
            Ui.SetText(_equilibrium, p.EquilibriumText);
            Ui.SetText(_reserve, p.ReserveText);
            Ui.Toggle(_reserve, "front__line--warning", p.NoReserve);

            for (int i = 0; i < _squads.Count && i < p.Squads.Count; i++) _squads[i].Bind(p.Squads[i], p.Marks);

            string autoLabel = p.Auto ? "AUTOMÁTICA · ACTIVA" : "AUTOMÁTICA";
            if (_auto.text != autoLabel) _auto.text = autoLabel;
            Ui.Toggle(_auto, "front__button--active", p.Auto);
            _auto.SetEnabled(p.CanToggle);
            Ui.SetText(_autoText, p.AutoText);

            _noReliefs.style.display = p.Reliefs.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _reliefs.Count && i < p.Reliefs.Count; i++) _reliefs[i].Bind(p.Reliefs[i]);

            for (int i = 0; i < _front.Count && i < p.Front.Count; i++)
            {
                FatigueFrontRow row = p.Front[i];
                Ui.SetText(_front[i], (row.Selected ? "▸ " : "  ") + row.Callsign + " · " + row.Text);
                SetLevelClass(_front[i], row.Level, !row.Fallen && row.Level >= FatigueLevel.Tired);
                Ui.Toggle(_front[i], "front__sts--fallen", row.Fallen);
            }

            Ui.SetText(_frontText, p.FrontText);
            _noHistory.style.display = p.History.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _history.Count && i < p.History.Count; i++) Ui.SetText(_history[i], p.History[i]);
            Ui.SetText(_totals, p.TotalsText);
        }

        /// <summary>Verde hasta OPERATIVA, ámbar CANSADA, rojo AGOTADA o EXTENUADA.</summary>
        internal static void SetLevelClass(VisualElement e, FatigueLevel level, bool on)
        {
            Ui.Toggle(e, "front__sts--green", on && level <= FatigueLevel.Fit);
            Ui.Toggle(e, "front__sts--amber", on && level == FatigueLevel.Tired);
            Ui.Toggle(e, "front__sts--red", on && level >= FatigueLevel.Exhausted);
        }

        private sealed class SquadBlock
        {
            private readonly System.Func<FatigueSquadRow> _current;
            private readonly Label _title;
            private readonly Label _status;
            private readonly Label _level;
            private readonly VisualElement _fill;
            private readonly VisualElement[] _marks = new VisualElement[3];
            private readonly Label _trend;
            private readonly Label _effects;
            private readonly Label _warning;
            private readonly Button _rest;
            private readonly Button _return;
            private readonly Button _relieve;

            public SquadBlock(System.Func<FatigueSquadRow> current, FrontActions actions, HintLine hints)
            {
                _current = current;
                Root = Ui.Box("front__fatigue-squad");
                VisualElement head = Ui.Box("front__head");
                _title = Ui.Text(string.Empty, "front__line");
                head.Add(_title);
                Root.Add(head);
                _status = Ui.Text(string.Empty, "front__note");
                Root.Add(_status);
                _level = Ui.Text(string.Empty, "front__state");
                Root.Add(_level);
                VisualElement bar = Ui.Box("front__bar", "front__bar--index");
                _fill = Ui.Box("front__fill", "front__fill--fatigue");
                bar.Add(_fill);
                _marks[0] = Ui.Box("front__mark", "front__mark--amber");
                _marks[1] = Ui.Box("front__mark", "front__mark--red");
                _marks[2] = Ui.Box("front__mark", "front__mark--red");
                for (int i = 0; i < _marks.Length; i++) bar.Add(_marks[i]);
                Root.Add(bar);
                _trend = Ui.Text(string.Empty, "front__note");
                Root.Add(_trend);
                _effects = Ui.Text(string.Empty, "front__note");
                Root.Add(_effects);
                _warning = Ui.Text(string.Empty, "front__note", "front__line--warning");
                Root.Add(_warning);
                VisualElement buttons = Ui.Box("front__buttons");
                _rest = Ui.Command("DESCANSO", () =>
                {
                    FatigueSquadRow row = _current();
                    if (row != null && row.CanRest) actions.RestSquad?.Invoke(row);
                }, "front__button");
                hints.Attach(_rest, () =>
                {
                    FatigueSquadRow row = _current();
                    if (row == null) return string.Empty;
                    return "LA ESCUADRA DEJA SU PUESTO Y DESCANSA EN LA RETAGUARDIA DEL SECTOR SIN RELEVO" + (row.RestWarning.Length > 0 ? ": " + row.RestWarning : string.Empty) + ".";
                });
                buttons.Add(_rest);
                _return = Ui.Command("VOLVER AL PUESTO", () =>
                {
                    FatigueSquadRow row = _current();
                    if (row != null && row.CanReturn) actions.ReturnSquad?.Invoke(row);
                }, "front__button");
                hints.Attach(_return, () => "LA ESCUADRA EN DESCANSO VUELVE A SU PUESTO: EN POSICIÓN EN " + GarrisonState.Minutes(FatigueState.ReturnMinutes) + ".");
                buttons.Add(_return);
                _relieve = Ui.Command("RELEVAR", () =>
                {
                    FatigueSquadRow row = _current();
                    if (row != null && row.CanRelieve) actions.RelieveSquad?.Invoke(row);
                }, "front__button", "front__button--wide");
                hints.Attach(_relieve, () =>
                {
                    FatigueSquadRow row = _current();
                    if (row == null) return string.Empty;
                    return row.RelieverId > 0
                        ? "LA ESCUADRA EN DESCANSO OCUPA EL PUESTO EN " + GarrisonState.Minutes(FatigueState.ReliefMinutes) + "; HASTA QUE LLEGA, LA RELEVADA SIGUE TIRANDO. AL LLEGAR, LA RELEVADA PASA A DESCANSO."
                        : "SIN ESCUADRA EN DESCANSO DE LA MISMA CLASE DE FUEGO MÁS FRESCA EN EL SECTOR.";
                });
                buttons.Add(_relieve);
                Root.Add(buttons);
            }

            public VisualElement Root { get; }

            public void Bind(FatigueSquadRow row, IReadOnlyList<double> marks)
            {
                Ui.SetText(_title, row.Title);
                Ui.SetText(_status, row.StatusText);
                Ui.SetText(_level, row.LevelText);
                SetLevelClass(_level, row.Level, true);
                Ui.SetWidthPercent(_fill, row.Fill);
                SetLevelClass(_fill, row.Level, true);
                for (int i = 0; i < _marks.Length && i < marks.Count; i++) _marks[i].style.left = new Length((float)(marks[i] * 100), LengthUnit.Percent);
                Ui.SetText(_trend, row.TrendText);
                Ui.SetText(_effects, row.EffectsText);
                Ui.SetText(_warning, row.RestWarning);
                _warning.style.display = row.RestWarning.Length > 0 && row.CanRest ? DisplayStyle.Flex : DisplayStyle.None;
                bool posted = row.Status == SquadStatus.Posted;
                _rest.style.display = posted ? DisplayStyle.Flex : DisplayStyle.None;
                _rest.SetEnabled(row.CanRest);
                _return.style.display = row.Resting ? DisplayStyle.Flex : DisplayStyle.None;
                _return.SetEnabled(row.CanReturn);
                _relieve.style.display = posted ? DisplayStyle.Flex : DisplayStyle.None;
                string relieve = row.RelieveText.Length > 0 ? row.RelieveText : "RELEVAR";
                if (_relieve.text != relieve) _relieve.text = relieve;
                _relieve.SetEnabled(row.CanRelieve);
                Ui.Toggle(Root, "front__fatigue-squad--alert", row.Alert);
                Ui.Toggle(Root, "front__fatigue-squad--resting", row.Resting);
                Ui.Toggle(Root, "front__fatigue-squad--relief", row.InRelief);
            }
        }

        private sealed class ReliefBlock
        {
            private readonly Label _title;
            private readonly Label _text;
            private readonly VisualElement _fill;

            public ReliefBlock()
            {
                Root = Ui.Box("front__fire-mission");
                _title = Ui.Text(string.Empty, "front__line");
                Root.Add(_title);
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill", "front__fill--chance");
                bar.Add(_fill);
                Root.Add(bar);
                _text = Ui.Text(string.Empty, "front__note");
                Root.Add(_text);
            }

            public VisualElement Root { get; }

            public void Bind(FatigueReliefRow row)
            {
                Ui.SetText(_title, row.Title);
                Ui.SetText(_text, row.Text);
                Ui.SetWidthPercent(_fill, row.Progress);
                Ui.Toggle(Root, "front__fire-mission--selected", row.OnSelected);
            }
        }
    }
}
