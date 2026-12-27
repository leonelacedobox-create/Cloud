using System;
using System.Collections.Generic;
using Retaguardia.Core.Logging;
using Retaguardia.Logistics.Radio;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes del panel RED DE TRÁNSITO (las conecta el anfitrión).</summary>
    internal sealed class TransitRadioActions
    {
        public Action<TransitUnitRow> Request;

        public Action<TransitRelayRow> Install;

        public Action CycleCadence;
    }

    /// <summary>
    /// Panel RED DE TRÁNSITO de la pestaña LOGÍSTICA (0.0.39): enlace con cada unidad en ruta, último
    /// parte, posición conocida, ETA y retraso con PEDIR POSICIÓN; cadencia de los partes; operadores,
    /// cola y cobertura con sus huecos; tráfico de la red; repetidores de campaña con INSTALAR; totales.
    /// </summary>
    internal sealed class TransitRadioView
    {
        private readonly TransitRadioModel _model;
        private readonly HintLine _hints;
        private readonly TransitRadioActions _actions;
        private readonly Label _status;
        private readonly Label _net;
        private readonly Label _coverage;
        private readonly Label _gaps;
        private readonly Button _cadence;
        private readonly Label _warning;
        private readonly VisualElement _unitHost;
        private readonly Label _noUnits;
        private readonly VisualElement _trafficHost;
        private readonly Label _noTraffic;
        private readonly VisualElement _relayHost;
        private readonly Label _summary;
        private readonly List<UnitBlock> _units = new List<UnitBlock>();
        private readonly List<Label> _traffic = new List<Label>();
        private readonly List<RelayBlock> _relays = new List<RelayBlock>();
        private int _structure = -1;

        public TransitRadioView(TransitRadioModel model, HintLine hints, TransitRadioActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions ?? new TransitRadioActions();
            VisualElement body;
            Root = Ui.Panel("RED DE TRÁNSITO", out body, "transit");
            _status = Ui.Text(string.Empty, "transit__status");
            hints.Attach(_status, () => "LOS CONVOYES Y EQUIPOS DE RECUPERACIÓN DAN PARTE POR RADIO. FUERA DE COBERTURA EL MANDO SOLO CONOCE SU ÚLTIMA POSICIÓN; LOS PARTES SE CURSAN AL RECUPERAR EL ENLACE.");
            body.Add(_status);
            _net = Ui.Text(string.Empty, "transit__line");
            hints.Attach(_net, () => "CADA OPERADOR CURSA UN MINUTO DE EMISIÓN POR MINUTO. CON LA COLA LLENA SE DESCARTAN PARTES DE POSICIÓN. TURNO DE OPERADORES DE RADIO (LOGÍSTICA) AÑADE OPERADORES.");
            body.Add(_net);
            _coverage = Ui.Text(string.Empty, "transit__line");
            hints.Attach(_coverage, () => "KM DE LA RED ABIERTA AL ALCANCE DE ALGUNA ESTACIÓN O REPETIDOR. CANALES, RIBERAS Y TRINCHERAS FERROVIARIAS REDUCEN EL ALCANCE. EQUIPOS DE RADIO DE LARGO ALCANCE LO AUMENTAN.");
            body.Add(_coverage);
            _gaps = Ui.Text(string.Empty, "transit__note");
            body.Add(_gaps);
            VisualElement cadence = Ui.Box("transit__cadence");
            _cadence = Ui.Command(string.Empty, () => _actions.CycleCadence?.Invoke(), "transit__button", "transit__button--wide");
            hints.Attach(_cadence, () => "CAMBIA LA CADENCIA: 15 → 30 → 60 MIN. MÁS PARTES, POSICIONES MÁS RECIENTES Y MÁS TRÁFICO EN LA RED.");
            cadence.Add(_cadence);
            _warning = Ui.Text(string.Empty, "transit__note");
            cadence.Add(_warning);
            body.Add(cadence);
            body.Add(Ui.Text("UNIDADES EN RUTA", "transit__heading"));
            _noUnits = Ui.Text("SIN UNIDADES EN RUTA", "transit__note");
            body.Add(_noUnits);
            _unitHost = Ui.Box("transit__rows");
            body.Add(_unitHost);
            body.Add(Ui.Text("TRÁFICO DE LA RED", "transit__heading"));
            _noTraffic = Ui.Text("SIN TRÁFICO", "transit__note");
            body.Add(_noTraffic);
            _trafficHost = Ui.Box("transit__traffic");
            body.Add(_trafficHost);
            body.Add(Ui.Text("REPETIDORES DE CAMPAÑA", "transit__heading"));
            _relayHost = Ui.Box("transit__rows");
            body.Add(_relayHost);
            _summary = Ui.Text(string.Empty, "transit__summary");
            body.Add(_summary);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Visible) return;
            Ui.SetText(_status, _model.StatusText);
            Ui.SetText(_net, _model.NetText);
            Ui.SetText(_coverage, _model.CoverageText);
            Ui.SetText(_gaps, _model.GapsText);
            if (_cadence.text != _model.CadenceText) _cadence.text = _model.CadenceText;
            Ui.SetText(_warning, _model.WarningText);
            Ui.SetText(_summary, _model.SummaryText);
            Ui.Toggle(Root, "transit--alert", _model.Alert);
            _noUnits.style.display = _model.Units.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _noTraffic.style.display = _model.Traffic.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (_structure != _model.StructureRevision) Rebuild();
            for (int i = 0; i < _units.Count && i < _model.Units.Count; i++) _units[i].Bind(_model.Units[i]);
            for (int i = 0; i < _traffic.Count && i < _model.Traffic.Count; i++)
            {
                TransitTrafficRow row = _model.Traffic[i];
                Label line = _traffic[i];
                Ui.SetText(line, row.Text);
                Ui.Toggle(line, "transit__msg--out", row.Outbound);
                Ui.Toggle(line, "transit__msg--deferred", row.Deferred);
                Ui.Toggle(line, "transit__msg--priority", row.Precedence == Precedence.Priority);
                Ui.Toggle(line, "transit__msg--immediate", row.Precedence >= Precedence.Immediate);
            }

            for (int i = 0; i < _relays.Count && i < _model.Relays.Count; i++) _relays[i].Bind(_model.Relays[i]);
        }

        private void Rebuild()
        {
            _structure = _model.StructureRevision;
            _unitHost.Clear();
            _units.Clear();
            for (int i = 0; i < _model.Units.Count; i++)
            {
                int index = i;
                var block = new UnitBlock(() => index < _model.Units.Count ? _model.Units[index] : null, _actions, _hints);
                _units.Add(block);
                _unitHost.Add(block.Root);
            }

            _trafficHost.Clear();
            _traffic.Clear();
            for (int i = 0; i < _model.Traffic.Count; i++)
            {
                Label line = Ui.Text(string.Empty, "transit__msg");
                _traffic.Add(line);
                _trafficHost.Add(line);
            }

            _relayHost.Clear();
            _relays.Clear();
            for (int i = 0; i < _model.Relays.Count; i++)
            {
                int index = i;
                var block = new RelayBlock(() => index < _model.Relays.Count ? _model.Relays[index] : null, _actions, _hints);
                _relays.Add(block);
                _relayHost.Add(block.Root);
            }
        }

        private sealed class UnitBlock
        {
            private readonly Label _name;
            private readonly Label _contact;
            private readonly Label _last;
            private readonly Label _known;
            private readonly Label _eta;
            private readonly Button _request;

            public UnitBlock(Func<TransitUnitRow> current, TransitRadioActions actions, HintLine hints)
            {
                Root = Ui.Box("transit__row");
                VisualElement head = Ui.Box("transit__head");
                _name = Ui.Text(string.Empty, "transit__name");
                head.Add(_name);
                _request = Ui.Command("PEDIR POSICIÓN", () =>
                {
                    TransitUnitRow row = current();
                    if (row != null && row.CanRequest) actions.Request?.Invoke(row);
                }, "transit__button");
                hints.Attach(_request, () =>
                {
                    TransitUnitRow row = current();
                    if (row == null) return string.Empty;
                    if (!row.CanRequest) return row.RequestBlock + ".";
                    return row.Contact == TransitContact.Lost
                        ? "LA UNIDAD ESTÁ FUERA DE COBERTURA: LA PETICIÓN SALE, PERO NO SE RECIBIRÁ."
                        : "PETICIÓN PRIORITARIA: LA UNIDAD RESPONDE CON SU POSICIÓN Y ESTADO EN CUANTO LA RECIBE.";
                });
                head.Add(_request);
                Root.Add(head);
                _contact = Ui.Text(string.Empty, "transit__contact");
                _last = Ui.Text(string.Empty, "transit__spec");
                _known = Ui.Text(string.Empty, "transit__spec");
                _eta = Ui.Text(string.Empty, "transit__eta");
                Root.Add(_contact);
                Root.Add(_last);
                Root.Add(_known);
                Root.Add(_eta);
            }

            public VisualElement Root { get; }

            public void Bind(TransitUnitRow row)
            {
                Ui.SetText(_name, row.Callsign);
                Ui.SetText(_contact, row.ContactText);
                Ui.SetText(_last, row.LastText);
                Ui.SetText(_known, row.KnownText);
                Ui.SetText(_eta, row.EtaText);
                _eta.style.display = row.EtaText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                _request.SetEnabled(row.CanRequest);
                Ui.Toggle(Root, "transit__row--weak", row.Contact == TransitContact.Weak);
                Ui.Toggle(Root, "transit__row--lost", row.Contact == TransitContact.Lost);
                Ui.Toggle(Root, "transit__row--late", row.Delayed);
                Ui.Toggle(Root, "transit__row--nonews", row.NoNews > 0);
                Ui.Toggle(Root, "transit__row--warned", row.Warned);
            }
        }

        private sealed class RelayBlock
        {
            private readonly Label _name;
            private readonly Label _state;
            private readonly Label _range;
            private readonly Label _gain;
            private readonly Label _cost;
            private readonly VisualElement _bar;
            private readonly VisualElement _fill;
            private readonly Button _install;

            public RelayBlock(Func<TransitRelayRow> current, TransitRadioActions actions, HintLine hints)
            {
                Root = Ui.Box("transit__row");
                VisualElement head = Ui.Box("transit__head");
                _name = Ui.Text(string.Empty, "transit__name");
                head.Add(_name);
                _install = Ui.Command("INSTALAR", () =>
                {
                    TransitRelayRow row = current();
                    if (row != null && row.CanInstall) actions.Install?.Invoke(row);
                }, "transit__button");
                hints.Attach(_install, () =>
                {
                    TransitRelayRow row = current();
                    if (row == null) return string.Empty;
                    return row.CanInstall ? "ENTREGA " + row.CostText + " Y PONE LA INSTALACIÓN EN LA COLA DE LAS SECCIONES DE TRANSMISIONES. " + row.GainText + "." : row.InstallBlock + ".";
                });
                head.Add(_install);
                Root.Add(head);
                _state = Ui.Text(string.Empty, "transit__state");
                _range = Ui.Text(string.Empty, "transit__spec");
                _gain = Ui.Text(string.Empty, "transit__spec");
                _cost = Ui.Text(string.Empty, "transit__note");
                Root.Add(_state);
                _bar = Ui.Box("transit__bar");
                _fill = Ui.Box("transit__fill");
                _bar.Add(_fill);
                Root.Add(_bar);
                Root.Add(_range);
                Root.Add(_gain);
                Root.Add(_cost);
            }

            public VisualElement Root { get; }

            public void Bind(TransitRelayRow row)
            {
                Ui.SetText(_name, row.Name);
                Ui.SetText(_state, row.StateText);
                Ui.SetText(_range, row.RangeText);
                Ui.SetText(_gain, row.GainText);
                Ui.SetText(_cost, row.Installed ? string.Empty : "MATERIAL: " + row.CostText);
                _cost.style.display = row.Installed ? DisplayStyle.None : DisplayStyle.Flex;
                Ui.SetWidthPercent(_fill, row.Progress);
                _bar.style.display = row.Working ? DisplayStyle.Flex : DisplayStyle.None;
                _install.style.display = row.Installed || row.Working ? DisplayStyle.None : DisplayStyle.Flex;
                _install.SetEnabled(row.CanInstall);
                Ui.Toggle(Root, "transit__row--on", row.Installed && !row.Down);
                Ui.Toggle(Root, "transit__row--down", row.Down);
                Ui.Toggle(Root, "transit__row--work", row.Working);
            }
        }
    }
}
