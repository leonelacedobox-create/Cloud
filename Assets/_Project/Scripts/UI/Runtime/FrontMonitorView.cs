using System;
using System.Collections.Generic;
using Retaguardia.Combat.Garrison;
using Retaguardia.Core.Logging;
using Retaguardia.Data.Definitions;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Monitor del frente de la pestaña FRENTE (0.0.52): rejilla de tarjetas, una por sector, con su estado
    /// e integridad, el escalón de amenaza, las barras de reserva por calibre (horas de fuego en el sector y
    /// con lo que va en camino, con las marcas de los niveles del tiempo de combate), las escuadras y los
    /// botones de reabastecimiento urgente por carretera y por aire. Solo lee <see cref="FrontMonitorPanel"/>
    /// y entrega las órdenes a <see cref="FrontActions"/>.
    /// </summary>
    internal sealed class FrontMonitorView
    {
        private readonly PerimeterModel _model;
        private readonly HintLine _hints;
        private readonly FrontActions _actions;
        private readonly Label _header;
        private readonly Button _sort;
        private readonly Button _alerted;
        private readonly VisualElement _grid;
        private readonly List<CardBlock> _cards = new List<CardBlock>();
        private string _shape;

        public FrontMonitorView(PerimeterModel model, HintLine hints, FrontActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions;
            Root = Ui.Box("monitor");
            VisualElement head = Ui.Box("monitor__head");
            _header = Ui.Text(string.Empty, "monitor__header");
            hints.Attach(_header, () => "SECTORES DEL PERÍMETRO EN NUESTRAS MANOS, CAÍDOS Y EN ALERTA (ROJO, TIEMPO DE COMBATE BAJO O PEOR, ESCUADRA SIN MUNICIÓN U HORDA ENCIMA),"
                + " EL MENOR TIEMPO RESTANTE DE COMBATE Y LA MAYOR AMENAZA.");
            head.Add(_header);
            _sort = Ui.Command(string.Empty, () => _actions.ToggleMonitorSort?.Invoke(), "front__button");
            hints.Attach(_sort, () => "ANILLO: LOS SECTORES EN EL ORDEN DEL PERÍMETRO. URGENCIA: PRIMERO LOS DE PEOR ESTADO, MENOS HORAS DE FUEGO, MÁS AMENAZA Y ESCUADRAS EN APUROS.");
            head.Add(_sort);
            _alerted = Ui.Command(string.Empty, () => _actions.ResupplyAlerted?.Invoke(), "front__button", "front__button--wide");
            hints.Attach(_alerted, () => "DESPACHA UN CONVOY URGENTE A CADA SECTOR CON EL TIEMPO DE COMBATE EN BAJO O PEOR Y PALÉS QUE PEDIR, DEL MÁS URGENTE AL MENOS.");
            head.Add(_alerted);
            Root.Add(head);
            Label legend = Ui.Text("BARRAS: HORAS DE FUEGO DEL CALIBRE EN EL SECTOR HASTA " + FrontMonitorPanel.BarHours.ToString("0") + " H; EN CLARO, LO QUE VA EN CAMINO."
                + " MARCAS: AJUSTADO, BAJO Y CRÍTICO.", "monitor__legend");
            Root.Add(legend);
            _grid = Ui.Box("monitor__grid");
            Root.Add(_grid);
        }

        public VisualElement Root { get; }

        /// <summary>Al pulsar el título de una tarjeta (la página pasa al detalle del sector).</summary>
        public Action<MonitorCard> Opened { get; set; }

        /// <summary>Destaque de los sectores rojos en el cuadro (0.0.82): filo intermitente o fijo sobre la tarjeta.</summary>
        public void Animate(EmergencyFeedback e)
        {
            for (int i = 0; i < _cards.Count; i++) _cards[i].Animate(e);
        }

        public void Bind()
        {
            FrontMonitorPanel p = _model.Monitor;
            Root.style.display = p.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!p.Visible) return;
            string shape = p.Shape();
            if (shape != _shape) Rebuild(p, shape);
            Ui.SetText(_header, p.HeaderText);
            Ui.Toggle(_header, "monitor__header--alert", p.Alerts > 0);
            if (_sort.text != p.SortText) _sort.text = p.SortText;
            string alerted = "CONVOYES URGENTES A LOS SECTORES EN ALERTA (" + p.RoadDue + ")";
            if (_alerted.text != alerted) _alerted.text = alerted;
            _alerted.SetEnabled(p.RoadDue > 0);
            for (int i = 0; i < _cards.Count && i < p.Cards.Count; i++) _cards[i].Bind(p.Cards[i], p);
        }

        private void Rebuild(FrontMonitorPanel p, string shape)
        {
            _shape = shape;
            _grid.Clear();
            _cards.Clear();
            for (int i = 0; i < p.Cards.Count; i++)
            {
                int index = i;
                var block = new CardBlock(() => index < _model.Monitor.Cards.Count ? _model.Monitor.Cards[index] : null, p.Cards[i], p, _actions, _hints, this);
                _cards.Add(block);
                _grid.Add(block.Root);
            }
        }

        internal static void SetStatusClass(VisualElement e, SectorStatus status, bool on)
        {
            Ui.Toggle(e, "front__sts--green", on && status == SectorStatus.Green);
            Ui.Toggle(e, "front__sts--amber", on && status == SectorStatus.Amber);
            Ui.Toggle(e, "front__sts--red", on && status == SectorStatus.Red);
            Ui.Toggle(e, "front__sts--fallen", on && status == SectorStatus.Fallen);
        }

        internal static void SetThreatClass(VisualElement e, ThreatBand band, bool on)
        {
            Ui.Toggle(e, "monitor__threat--low", on && band == ThreatBand.Low);
            Ui.Toggle(e, "monitor__threat--moderate", on && band == ThreatBand.Moderate);
            Ui.Toggle(e, "monitor__threat--high", on && band == ThreatBand.High);
            Ui.Toggle(e, "monitor__threat--severe", on && band == ThreatBand.Severe);
            Ui.Toggle(e, "monitor__threat--horde", on && band == ThreatBand.Horde);
        }

        private sealed class CardBlock
        {
            private readonly Func<MonitorCard> _current;
            private readonly Button _title;
            private readonly Label _status;
            private readonly Label _alert;
            private readonly Label _evacuation;
            private readonly Label _hold;
            private readonly Label _morale;
            private readonly Label _integrity;
            private readonly VisualElement _integrityFill;
            private readonly Label _threat;
            private readonly Label _threatText;
            private readonly Label _trc;
            private readonly Label _noCalibers;
            private readonly List<CaliberBlock> _calibers = new List<CaliberBlock>();
            private readonly List<Label> _squads = new List<Label>();
            private readonly Label _squadsText;
            private readonly Button _road;
            private readonly Button _air;
            private readonly Label _plan;
            private readonly Label _inbound;
            private readonly Label _order;
            private readonly VisualElement _pulse = EmergencyCue.Overlay();
            private string _sector = string.Empty;

            public CardBlock(Func<MonitorCard> current, MonitorCard card, FrontMonitorPanel panel, FrontActions actions, HintLine hints, FrontMonitorView owner)
            {
                _current = current;
                Root = Ui.Box("monitor__card");
                VisualElement head = Ui.Box("monitor__card-head");
                _title = Ui.Command(string.Empty, () =>
                {
                    MonitorCard c = _current();
                    if (c == null) return;
                    actions.OpenSector?.Invoke(c);
                    owner.Opened?.Invoke(c);
                }, "monitor__title");
                hints.Attach(_title, () => "ABRE EL DETALLE DEL SECTOR: POSICIONES, GUARNICIÓN, MUNICIÓN, FUEGOS, FATIGA Y SOSTENIMIENTO.");
                head.Add(_title);
                if (actions.Inspect != null)
                {
                    // 0.0.85: FICHA TÉCNICA del sector con umbrales y partes del diario.
                    Button inspect = Ui.Command("FICHA", () =>
                    {
                        MonitorCard c = _current();
                        if (c != null) actions.Inspect(c.Id);
                    }, "monitor__inspect");
                    hints.Attach(inspect, () => "FICHA TÉCNICA DEL SECTOR: ESTADO, FORTIFICACIÓN, AMENAZA, GUARNICIÓN Y MUNICIÓN CON SUS UMBRALES, Y LOS ÚLTIMOS PARTES QUE LO NOMBRAN.");
                    head.Add(inspect);
                }

                _alert = Ui.Text(string.Empty, "monitor__chip", "monitor__alert");
                hints.Attach(_alert, () => "ALERTA SIN ACUSE DE RECIBO SOBRE EL SECTOR. SE ACUSA EN LA BANDA DE ALERTAS.");
                head.Add(_alert);
                _evacuation = Ui.Text(string.Empty, "monitor__chip", "monitor__evacuation");
                hints.Attach(_evacuation, () => "EVACUACIÓN EN CURSO: PLAN, CARGA DEL DEPÓSITO YA SACADA Y ESCUADRAS EN REPLIEGUE. CEDIDO: EL SECTOR SE ENTREGÓ TRAS SU EVACUACIÓN, CON LAS POSICIONES INTACTAS PARA LA RECAPTURA.");
                head.Add(_evacuation);
                _status = Ui.Text(string.Empty, "front__sts", "monitor__chip");
                head.Add(_status);
                Root.Add(head);
                _hold = Ui.Text(string.Empty, "monitor__note");
                Root.Add(_hold);
                _morale = Ui.Text(string.Empty, "monitor__note", "monitor__morale");
                hints.Attach(_morale, () => "MORAL MEDIA DE LAS ESCUADRAS DEL SECTOR Y LA MÁS BAJA (0.0.58). LA MORAL BAJA RESTA FUEGO Y SUMA BAJAS; EL RANCHO CALIENTE AL FRENTE LA SOSTIENE. DETALLE EN LA PESTAÑA PERSONAL.");
                Root.Add(_morale);
                _integrity = Ui.Text(string.Empty, "monitor__line");
                Root.Add(_integrity);
                VisualElement bar = Ui.Box("front__bar");
                _integrityFill = Ui.Box("front__fill");
                bar.Add(_integrityFill);
                Root.Add(bar);

                _threat = Ui.Text(string.Empty, "monitor__threat");
                hints.Attach(_threat, () =>
                {
                    MonitorCard c = _current();
                    return c == null ? string.Empty : "ESCALÓN DE AMENAZA POR LOS CONTACTOS PREVISTOS EN EL SECTOR CON LA FASE DEL DÍA VIGENTE: BAJA, MODERADA DESDE 0.15 POR HORA, ALTA DESDE 0.3,"
                        + " MUY ALTA DESDE 0.6. UN PICO DE ACTIVIDAD SUBE UN ESCALÓN; UNA HORDA ANUNCIADA LO FIJA EN HORDA.";
                });
                Root.Add(_threat);
                _threatText = Ui.Text(string.Empty, "monitor__note");
                Root.Add(_threatText);
                _trc = Ui.Text(string.Empty, "monitor__line");
                Root.Add(_trc);

                Root.Add(Ui.Text("RESERVA POR CALIBRE", "monitor__heading"));
                _noCalibers = Ui.Text("SIN CONSUMO DE MUNICIÓN EN EL SECTOR", "monitor__note");
                Root.Add(_noCalibers);
                for (int i = 0; i < card.Calibers.Count; i++)
                {
                    var block = new CaliberBlock(panel);
                    _calibers.Add(block);
                    Root.Add(block.Root);
                }

                Root.Add(Ui.Text("ESCUADRAS", "monitor__heading"));
                VisualElement squads = Ui.Box("monitor__squads");
                for (int i = 0; i < card.Squads.Count; i++)
                {
                    int index = i;
                    Label chip = Ui.Text(string.Empty, "monitor__squad");
                    hints.Attach(chip, () =>
                    {
                        MonitorCard c = _current();
                        return c != null && index < c.Squads.Count ? c.Squads[index].Text + " · " + c.Squads[index].Detail : string.Empty;
                    });
                    _squads.Add(chip);
                    squads.Add(chip);
                }

                Root.Add(squads);
                _squadsText = Ui.Text(string.Empty, "monitor__note");
                Root.Add(_squadsText);

                Root.Add(Ui.Text("REABASTECIMIENTO", "monitor__heading"));
                VisualElement buttons = Ui.Box("front__buttons");
                _road = Ui.Command(string.Empty, () =>
                {
                    MonitorCard c = _current();
                    if (c != null && c.CanRoad) actions.Resupply?.Invoke(c, ResupplyMeans.Road);
                }, "front__button", "monitor__button");
                hints.Attach(_road, () =>
                {
                    MonitorCard c = _current();
                    return c == null ? string.Empty : "CONVOY DESDE BASE CENTRAL CON LOS PALÉS DE MUNICIÓN QUE FALTAN AL PUESTO PARA " + UrgentResupply.TargetHours.ToString("0")
                        + " H DE GASTO, CONTANDO LO QUE VA EN CAMINO, CON LA ESCOLTA DE LA POLÍTICA VIGENTE. " + c.RoadPlan;
                });
                buttons.Add(_road);
                _air = Ui.Command(string.Empty, () =>
                {
                    MonitorCard c = _current();
                    if (c != null && c.CanAir) actions.Resupply?.Invoke(c, ResupplyMeans.Air);
                }, "front__button", "monitor__button");
                hints.Attach(_air, () => "VUELO DEL PUENTE AÉREO CON LO QUE MÁS FALTA AL PUESTO: TOMA SI TIENE ZONA DE ATERRIZAJE, LANZAMIENTO SI NO. MÁS RÁPIDO QUE EL CONVOY, CON MENOS CARGA Y RIESGO ANTIAÉREO.");
                buttons.Add(_air);
                Root.Add(buttons);
                _plan = Ui.Text(string.Empty, "monitor__note");
                Root.Add(_plan);
                _inbound = Ui.Text(string.Empty, "monitor__note", "monitor__note--inbound");
                Root.Add(_inbound);
                _order = Ui.Text(string.Empty, "monitor__note", "monitor__note--order");
                Root.Add(_order);
                Root.Add(_pulse);
            }

            public VisualElement Root { get; }

            public void Animate(EmergencyFeedback e) => EmergencyCue.Apply(_pulse, e != null && Root.style.display.value != DisplayStyle.None ? e.LevelOf(_sector) : 0f);

            public void Bind(MonitorCard c, FrontMonitorPanel panel)
            {
                _sector = c.Id;
                Ui.Toggle(Root, "monitor__card--selected", c.Selected);
                Ui.Toggle(Root, "monitor__card--alert", c.Alert);
                Ui.Toggle(Root, "monitor__card--fallen", c.Fallen);
                // 0.0.53: alerta sin acuse sobre el sector, con su precedencia.
                Ui.SetText(_evacuation, c.EvacuationText);
                _evacuation.style.display = c.EvacuationText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.Toggle(_evacuation, "monitor__evacuation--ceded", c.Fallen && c.EvacuationText.Length > 0);
                Ui.SetText(_alert, c.AlertText);
                _alert.style.display = c.AlertText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.Toggle(_alert, "alert--p", c.AlertPending == Precedence.Priority);
                Ui.Toggle(_alert, "alert--o", c.AlertPending == Precedence.Immediate);
                Ui.Toggle(_alert, "alert--z", c.AlertPending == Precedence.Flash);
                Ui.Toggle(Root, "monitor__card--flash", c.AlertPending >= Precedence.Immediate);
                string title = (c.Selected ? "▸ " : string.Empty) + c.Title;
                if (_title.text != title) _title.text = title;
                Ui.SetText(_status, c.StatusLabel.Length > 0 ? c.StatusLabel : c.Fallen ? "CAÍDO" : "SIN DATOS");
                SetStatusClass(_status, c.Status, c.StatusLabel.Length > 0);
                Ui.SetText(_hold, c.HoldText);
                _hold.style.display = c.HoldText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.SetText(_morale, c.MoraleText);
                _morale.style.display = c.MoraleText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                MoralePanelView.Mood(_morale, c.MoraleLevel);
                Ui.SetText(_integrity, c.IntegrityText);
                Ui.SetWidthPercent(_integrityFill, c.Integrity);
                SetStatusClass(_integrityFill, c.Status, true);

                Ui.SetText(_threat, c.ThreatLabel);
                SetThreatClass(_threat, c.Threat, !c.Fallen);
                Ui.SetText(_threatText, c.ThreatText);
                _threatText.style.display = c.ThreatText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.SetText(_trc, c.EnduranceText);
                _trc.style.display = c.EnduranceText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                FrontPageView.SetEnduranceClass(_trc, c.Endurance, c.EnduranceText.Length > 0);

                _noCalibers.style.display = c.Calibers.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
                for (int i = 0; i < _calibers.Count && i < c.Calibers.Count; i++) _calibers[i].Bind(c.Calibers[i]);
                for (int i = 0; i < _squads.Count && i < c.Squads.Count; i++) BindSquad(_squads[i], c.Squads[i]);
                Ui.SetText(_squadsText, c.SquadsText);

                if (_road.text != c.RoadText) _road.text = c.RoadText;
                _road.SetEnabled(c.CanRoad && c.RoadPallets > 0);
                Ui.Toggle(_road, "front__button--warning", c.CanRoad && c.RoadPallets > 0 && c.Endurance >= EnduranceLevel.Low);
                if (_air.text != c.AirText) _air.text = c.AirText;
                _air.SetEnabled(c.CanAir);
                Ui.SetText(_plan, c.CanRoad ? c.RoadPlan : c.Fallen ? "PUESTO PERDIDO CON LA CAÍDA DEL SECTOR" : "CENTRO DE CONVOYES SIN CONSTITUIR");
                Ui.SetText(_inbound, c.InboundText);
                _inbound.style.display = c.InboundText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.SetText(_order, c.OrderText);
                _order.style.display = c.OrderText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            }

            private static void BindSquad(Label chip, MonitorSquadChip q)
            {
                Ui.SetText(chip, q.Text);
                Ui.Toggle(chip, "monitor__squad--away", q.Status != SquadStatus.Posted);
                Ui.Toggle(chip, "monitor__squad--scarce", q.Ammo == AmmoStatus.Scarce);
                Ui.Toggle(chip, "monitor__squad--dry", q.Ammo == AmmoStatus.Dry);
                Ui.Toggle(chip, "monitor__squad--tired", q.Fatigue == FatigueLevel.Tired);
                Ui.Toggle(chip, "monitor__squad--exhausted", q.Fatigue >= FatigueLevel.Exhausted);
                Ui.Toggle(chip, "monitor__squad--alert", q.Alert);
            }
        }

        private sealed class CaliberBlock
        {
            private readonly Label _name;
            private readonly VisualElement _inbound;
            private readonly VisualElement _fill;
            private readonly Label _hours;
            private readonly Label _note;

            public CaliberBlock(FrontMonitorPanel panel)
            {
                Root = Ui.Box("monitor__caliber");
                VisualElement row = Ui.Box("monitor__cal-row");
                _name = Ui.Text(string.Empty, "monitor__cal-name");
                row.Add(_name);
                VisualElement bar = Ui.Box("monitor__cal-bar");
                _inbound = Ui.Box("monitor__cal-inbound");
                bar.Add(_inbound);
                _fill = Ui.Box("monitor__cal-fill");
                bar.Add(_fill);
                for (int i = 0; i < panel.Marks.Count; i++)
                {
                    VisualElement mark = Ui.Box("monitor__cal-mark");
                    mark.style.left = new Length((float)(panel.Marks[i] * 100), LengthUnit.Percent);
                    bar.Add(mark);
                }

                row.Add(bar);
                _hours = Ui.Text(string.Empty, "monitor__cal-hours");
                row.Add(_hours);
                Root.Add(row);
                _note = Ui.Text(string.Empty, "monitor__note");
                Root.Add(_note);
            }

            public VisualElement Root { get; }

            public void Bind(MonitorCaliberBar b)
            {
                Ui.SetText(_name, b.Name + (b.Main ? string.Empty : " (P)"));
                Ui.Toggle(_name, "monitor__cal-name--limiting", b.Limiting);
                Ui.SetWidthPercent(_fill, b.Fill);
                Ui.SetWidthPercent(_inbound, b.InboundFill);
                FrontPageView.SetEnduranceClass(_fill, b.Level, true);
                Ui.SetText(_hours, b.HoursText);
                FrontPageView.SetEnduranceClass(_hours, b.Level, true);
                Ui.SetText(_note, b.InboundText.Length > 0 ? b.StockText + " · " + b.InboundText : b.StockText);
            }
        }
    }
}
