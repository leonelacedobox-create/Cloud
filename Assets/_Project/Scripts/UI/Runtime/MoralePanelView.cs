using System;
using System.Collections.Generic;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes del panel de moral que la vista entrega al anfitrión.</summary>
    internal sealed class MoraleActions
    {
        public Action<MoraleSectorRow> ToggleMess;
        public Action<bool> SetAllMess;
    }

    /// <summary>
    /// Panel MORAL OPERATIVA de la pestaña PERSONAL (0.0.58): moral de la retaguardia con barra, objetivo,
    /// factores y efectos en los oficios; nota de la RACIÓN EXTRAORDINARIA; moral de las escuadras por nivel;
    /// rancho caliente al frente con RANCHO CALIENTE SÍ/NO por sector (y en todos), coste en raciones y último
    /// servicio; media y escuadra más baja de cada sector; relación de las escuadras más bajas con sus factores;
    /// último parte de moral y cambios de nivel. Solo lee <see cref="MoraleModel"/>.
    /// </summary>
    internal sealed class MoralePanelView
    {
        private static readonly string[] LevelNames = { "QBR", "BAJ", "FIR", "ALT", "EXC" };

        private readonly MoraleModel _model;
        private readonly HintLine _hints;
        private readonly MoraleActions _actions;
        private readonly Label _rear;
        private readonly VisualElement _rearFill;
        private readonly Label _rearFactors;
        private readonly Label _rearEffects;
        private readonly Label _extra;
        private readonly Label _front;
        private readonly VisualElement _levelHost;
        private readonly List<Label> _levels = new List<Label>();
        private readonly Label _mess;
        private readonly Button _allOn;
        private readonly Button _allOff;
        private readonly VisualElement _sectorHost;
        private readonly List<SectorLine> _sectors = new List<SectorLine>();
        private readonly VisualElement _squadHost;
        private readonly List<SquadLine> _squads = new List<SquadLine>();
        private readonly Label _reportTitle;
        private readonly Label _reportText;
        private readonly VisualElement _changeHost;
        private readonly List<Label> _changes = new List<Label>();
        private readonly Label _totals;
        private string _shape = string.Empty;

        public MoralePanelView(MoraleModel model, HintLine hints, MoraleActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions;
            VisualElement body;
            Root = Ui.Panel("MORAL OPERATIVA", out body, "front__panel", "personnel__panel", "morale");

            _rear = Ui.Text(string.Empty, "front__title");
            hints.Attach(_rear, () => "LA MORAL DE LA RETAGUARDIA (0–100) SE MUEVE CADA HORA HACIA SU OBJETIVO: RACIÓN DE LOS OFICIOS, ORDEN DE RACIONAMIENTO, PLANTILLAS INCOMPLETAS, ACCIDENTES DE SERVICIO Y NOTICIAS DEL FRENTE (MUERTOS, SECTORES CAÍDOS Y RECAPTURADOS). QUEBRANTADA POR DEBAJO DE 25, BAJA DE 25, FIRME DE 45, ALTA DE 70, EXCELENTE DE 85.");
            body.Add(_rear);
            VisualElement bar = Ui.Box("front__bar");
            _rearFill = Ui.Box("front__fill", "morale__fill");
            bar.Add(_rearFill);
            body.Add(bar);
            _rearFactors = Ui.Text(string.Empty, "front__line");
            body.Add(_rearFactors);
            _rearEffects = Ui.Text(string.Empty, "front__note");
            hints.Attach(_rearEffects, () => "CON MORAL BAJA LOS OFICIOS RINDEN MENOS, APRENDEN MÁS DESPACIO Y SUFREN MÁS ACCIDENTES DE SERVICIO; CON MORAL ALTA, AL REVÉS.");
            body.Add(_rearEffects);
            _extra = Ui.Text(string.Empty, "front__note");
            body.Add(_extra);

            body.Add(Ui.Text("ESCUADRAS DEL FRENTE", "front__heading"));
            _front = Ui.Text(string.Empty, "front__line");
            hints.Attach(_front, () => "LA MORAL DE CADA ESCUADRA SUBE O BAJA CADA HORA HACIA SU OBJETIVO: FATIGA, MUNICIÓN, MANDO, ABASTECIMIENTO DEL PUESTO, RANCHO CALIENTE, BAJAS PROPIAS Y DE LA SECCIÓN, Y HORDAS RECHAZADAS. QUEBRANTADA TIRA AL 85 % Y SUFRE UN 15 % MÁS DE BAJAS; EXCELENTE TIRA AL 108 %.");
            body.Add(_front);
            _levelHost = Ui.Box("personnel__grades");
            for (int i = 0; i < LevelNames.Length; i++)
            {
                Label l = Ui.Text(string.Empty, "personnel__grade", "morale__level");
                _levels.Add(l);
                _levelHost.Add(l);
            }

            body.Add(_levelHost);

            body.Add(Ui.Text("RANCHO CALIENTE AL FRENTE", "front__heading"));
            _mess = Ui.Text(string.Empty, "front__line");
            hints.Attach(_mess, () => "LA COCINA CENTRAL SUBE MARMITAS A LOS SECTORES ORDENADOS A LA HORA DEL RANCHO: UN CUARTO DE RACIÓN POR HOMBRE EN POSICIÓN, DE LA CÁMARA DE VÍVERES. LA ESCUADRA SERVIDA GANA MORAL DURANTE 24 H; SI LA CÁMARA NO ALCANZA, SE REPARTE A PRORRATA.");
            body.Add(_mess);
            VisualElement all = Ui.Box("front__postures");
            _allOn = Ui.Command("ORDENAR EN TODOS", () => _actions.SetAllMess?.Invoke(true), "front__button", "front__posture");
            hints.Attach(_allOn, () => "ORDENA EL RANCHO CALIENTE EN TODOS LOS SECTORES SIN CAER.");
            _allOff = Ui.Command("SUSPENDER EN TODOS", () => _actions.SetAllMess?.Invoke(false), "front__button", "front__posture");
            hints.Attach(_allOff, () => "SUSPENDE EL RANCHO CALIENTE EN TODOS LOS SECTORES: LA CÁMARA DE VÍVERES DEJA DE GASTAR EN EL FRENTE.");
            all.Add(_allOn);
            all.Add(_allOff);
            body.Add(all);
            _sectorHost = Ui.Box("front__rows");
            body.Add(_sectorHost);

            body.Add(Ui.Text("ESCUADRAS CON MORAL MÁS BAJA", "front__heading"));
            _squadHost = Ui.Box("front__contacts");
            body.Add(_squadHost);

            _reportTitle = Ui.Text(string.Empty, "front__heading");
            body.Add(_reportTitle);
            _reportText = Ui.Text(string.Empty, "front__line");
            body.Add(_reportText);
            body.Add(Ui.Text("CAMBIOS DE NIVEL", "front__heading"));
            _changeHost = Ui.Box("front__contacts");
            body.Add(_changeHost);
            _totals = Ui.Text(string.Empty, "front__note");
            body.Add(_totals);
        }

        public VisualElement Root { get; }

        private void Rebuild(MoraleModel m)
        {
            _sectorHost.Clear();
            _sectors.Clear();
            for (int i = 0; i < m.Sectors.Count; i++)
            {
                int index = i;
                var line = new SectorLine(() => index < _model.Sectors.Count ? _model.Sectors[index] : null, _actions, _hints);
                _sectors.Add(line);
                _sectorHost.Add(line.Root);
            }

            _squadHost.Clear();
            _squads.Clear();
            for (int i = 0; i < m.Squads.Count; i++)
            {
                var line = new SquadLine();
                _squads.Add(line);
                _squadHost.Add(line.Root);
            }

            _changeHost.Clear();
            _changes.Clear();
            for (int i = 0; i < m.Changes.Count; i++)
            {
                Label l = Ui.Text(string.Empty, "front__contact");
                _changes.Add(l);
                _changeHost.Add(l);
            }
        }

        public void Refresh()
        {
            MoraleModel m = _model;
            Root.style.display = m.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!m.Visible) return;
            string shape = m.Shape();
            if (shape != _shape)
            {
                _shape = shape;
                Rebuild(m);
            }

            Ui.SetText(_rear, m.RearText);
            Mood(_rear, m.RearLevel);
            Ui.SetWidthPercent(_rearFill, m.RearFill);
            Mood(_rearFill, m.RearLevel);
            Ui.SetText(_rearFactors, m.RearFactors);
            Ui.SetText(_rearEffects, m.RearEffects);
            Ui.SetText(_extra, m.ExtraText);
            _extra.style.display = m.ExtraText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_front, m.FrontText);
            Mood(_front, m.FrontLevel);
            int squads = 0;
            for (int i = 0; i < m.Levels.Length; i++) squads += m.Levels[i];
            for (int i = 0; i < _levels.Count && i < m.Levels.Length; i++)
            {
                Ui.SetText(_levels[i], LevelNames[i] + " " + m.Levels[i]);
                _levels[i].style.flexGrow = squads > 0 ? Math.Max(0.15f, (float)m.Levels[i] / squads * 5) : 1;
                for (int k = 0; k < LevelNames.Length; k++) Ui.Toggle(_levels[i], "morale__level--" + k, k == i);
            }

            Ui.SetText(_mess, m.MessText);
            _allOn.SetEnabled(m.CanOrderAll);
            _allOff.SetEnabled(m.CanStopAll);
            for (int i = 0; i < _sectors.Count; i++) _sectors[i].Bind();
            for (int i = 0; i < _squads.Count && i < m.Squads.Count; i++) _squads[i].Bind(m.Squads[i]);
            Ui.SetText(_reportTitle, m.ReportTitle);
            Ui.SetText(_reportText, m.ReportText);
            for (int i = 0; i < _changes.Count && i < m.Changes.Count; i++) Ui.SetText(_changes[i], m.Changes[i]);
            Ui.SetText(_totals, m.Totals);
        }

        /// <summary>QUEBRANTADA en rojo, BAJA en ámbar, FIRME sin marca, ALTA y EXCELENTE en verde.</summary>
        internal static void Mood(VisualElement e, int level)
        {
            Ui.Toggle(e, "front__sts--red", level <= 0);
            Ui.Toggle(e, "front__sts--amber", level == 1);
            Ui.Toggle(e, "front__sts--green", level >= 3);
        }

        private sealed class SectorLine
        {
            private readonly Func<MoraleSectorRow> _row;
            private readonly Label _text;
            private readonly VisualElement _fill;
            private readonly Label _lowest;
            private readonly Label _cost;
            private readonly Button _toggle;

            public SectorLine(Func<MoraleSectorRow> row, MoraleActions actions, HintLine hints)
            {
                _row = row;
                Root = Ui.Box("front__row", "morale__sector");
                _text = Ui.Text(string.Empty, "front__line");
                Root.Add(_text);
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill", "morale__fill");
                bar.Add(_fill);
                Root.Add(bar);
                _lowest = Ui.Text(string.Empty, "front__note");
                Root.Add(_lowest);
                _cost = Ui.Text(string.Empty, "front__note");
                Root.Add(_cost);
                _toggle = Ui.Command(string.Empty, () =>
                {
                    MoraleSectorRow r = _row();
                    if (r != null) actions.ToggleMess?.Invoke(r);
                }, "front__button", "front__posture");
                hints.Attach(_toggle, () =>
                {
                    MoraleSectorRow r = _row();
                    return r == null ? string.Empty : r.MessOrdered
                        ? "SUSPENDE EL RANCHO CALIENTE EN " + r.Callsign + "."
                        : "ORDENA EL RANCHO CALIENTE EN " + r.Callsign + ": " + r.MessText + ".";
                });
                Root.Add(_toggle);
            }

            public VisualElement Root { get; }

            public void Bind()
            {
                MoraleSectorRow r = _row();
                if (r == null) return;
                Ui.SetText(_text, r.Text);
                Mood(_text, r.Fallen ? 0 : r.Level);
                Ui.SetWidthPercent(_fill, r.Fill);
                Mood(_fill, r.Level);
                Ui.SetText(_lowest, r.Lowest);
                _lowest.style.display = r.Lowest.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.SetText(_cost, r.MessText);
                _toggle.text = r.MessLabel;
                Ui.Toggle(_toggle, "front__posture--on", r.MessOrdered);
                _toggle.SetEnabled(r.MessOrdered || !r.Fallen);
            }
        }

        private sealed class SquadLine
        {
            private readonly Label _text;
            private readonly Label _factors;

            public SquadLine()
            {
                Root = Ui.Box("morale__squad");
                _text = Ui.Text(string.Empty, "front__contact");
                Root.Add(_text);
                _factors = Ui.Text(string.Empty, "front__note");
                Root.Add(_factors);
            }

            public VisualElement Root { get; }

            public void Bind(MoraleSquadRow r)
            {
                Ui.SetText(_text, r.Text);
                Mood(_text, r.Level);
                Ui.SetText(_factors, r.Factors);
            }
        }
    }
}
