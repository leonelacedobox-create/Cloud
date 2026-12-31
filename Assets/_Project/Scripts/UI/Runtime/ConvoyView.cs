using System;
using System.Collections.Generic;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Panel CENTRO DE CONVOYES de la pestaña LOGÍSTICA (0.0.28): carga de las órdenes rápidas
    /// (palés por convoy y litros por cisterna), existencias del muelle y gasóleo disponible;
    /// puestos avanzados con itinerario, depósito y órdenes PALÉS y CISTERNA; convoyes en marcha con
    /// fase, avance y llegada estimada. Desde la 0.0.29, manifiesto de carga mixta y orden
    /// MANIFIESTO por puesto. Desde la 0.0.30, riesgo de contacto por itinerario, escolta disponible
    /// e incidencias en ruta (emboscadas, averías y carga perdida). Desde la 0.0.31, escoltas
    /// listas con su dotación, política de escolta automática (NUNCA / RIESGO ALTO / SIEMPRE y
    /// escoltas por convoy) y balance de combates de escolta.
    /// </summary>
    internal sealed class ConvoyView
    {
        private readonly ConvoyModel _model;
        private readonly HintLine _hints;
        private readonly Action<ConvoySectorRow> _pallets;
        private readonly Action<ConvoySectorRow> _fuel;
        private readonly Action<ConvoySectorRow> _manifest;
        private readonly ManifestView _manifestView;
        private readonly Label _status;
        private readonly Label _load;
        private readonly Label _stock;
        private readonly Label _fuelText;
        private readonly Label _summary;
        private readonly Label _escort;
        private readonly Label _policy;
        private readonly Button _policyButton;
        private readonly Label _escortRecord;
        private readonly Label _incidents;
        private readonly Label _convoysHeading;
        private readonly VisualElement _sectorsHost;
        private readonly VisualElement _convoysHost;
        private readonly List<SectorLine> _sectors = new List<SectorLine>();
        private readonly List<ConvoyLine> _convoys = new List<ConvoyLine>();
        private readonly Action<int> _inspect;
        private int _structure = -1;

        public ConvoyView(ConvoyModel model, HintLine hints, Action<ConvoySectorRow> pallets, Action<ConvoySectorRow> fuel, Action<int, int> stepLoad,
            Action<ConvoySectorRow> manifest, Action<ManifestRow, int> stepManifest, Action<ManifestRow> manifestAll, Action clearManifest,
            Action cyclePolicy, Action<int> stepEscorts, Action<int> inspect = null)
        {
            _inspect = inspect;
            _model = model;
            _hints = hints;
            _pallets = pallets;
            _fuel = fuel;
            _manifest = manifest;
            VisualElement body;
            Root = Ui.Panel("CENTRO DE CONVOYES", out body, "convoys");
            _status = Ui.Text(string.Empty, "convoys__status");
            body.Add(_status);

            VisualElement load = Ui.Box("convoys__load");
            _load = Ui.Text(string.Empty, "convoys__line");
            load.Add(_load);
            VisualElement controls = Ui.Box("actions", "convoys__controls");
            controls.Add(Ui.Command("−4 PALÉS", () => stepLoad(-4, 0), "convoys__step"));
            controls.Add(Ui.Command("+4 PALÉS", () => stepLoad(4, 0), "convoys__step"));
            controls.Add(Ui.Command("−500 L", () => stepLoad(0, -1), "convoys__step"));
            controls.Add(Ui.Command("+500 L", () => stepLoad(0, 1), "convoys__step"));
            load.Add(controls);
            body.Add(load);
            hints.Attach(load, () => "ORDEN RÁPIDA: EL CENTRO COMPONE EL CONVOY CON LOS VEHÍCULOS LISTOS (DE MÁS A MENOS POSICIONES) Y REPARTE LOS PALÉS DEL MUELLE POR TURNO ENTRE LOS CALIBRES. HASTA "
                + ConvoyState.MaxPallets + " PALÉS Y " + ConvoyState.MaxLiters.ToString("0") + " L.");
            _stock = Ui.Text(string.Empty, "convoys__line");
            body.Add(_stock);
            _fuelText = Ui.Text(string.Empty, "convoys__line");
            hints.Attach(_fuelText, () => "LA CISTERNA NUNCA DEJA EL PARQUE DE COMBUSTIBLES POR DEBAJO DE LA RESERVA DEL PARQUE MÓVIL FIJADA POR EL DEPARTAMENTO DE COMBUSTIBLES.");
            body.Add(_fuelText);
            _manifestView = new ManifestView(model, hints, stepManifest, manifestAll, clearManifest);
            body.Add(_manifestView.Root);

            body.Add(Ui.Text("PUESTOS AVANZADOS", "convoys__heading"));
            _escort = Ui.Text(string.Empty, "convoys__escort");
            hints.Attach(_escort, () => "EMBOSCADA SIN ESCOLTA: EL CONVOY PIERDE ENTRE EL " + (ConvoyHazards.MinLoss * 100).ToString("0") + " Y EL "
                + (ConvoyHazards.MaxLoss * 100).ToString("0") + " % DE CADA LÍNEA DE CARGA (MENOS SU BLINDAJE) Y LOS VEHÍCULOS CALCINADOS PUEDEN CORTAR LA VÍA. "
                + "LA ESCOLTA ARMADA DISUADE HASTA UN " + (ConvoyHazards.Deterrence * 100).ToString("0") + " % DE LOS CONTACTOS; SI SU POTENCIA DE FUEGO IGUALA LA INTENSIDAD "
                + "DEL ATAQUE LO RECHAZA SIN PÉRDIDA DE CARGA, SI NO LO CONTIENE Y SOLO SE PIERDE LA PARTE NO DETENIDA. CADA COMBATE GASTA CAJAS DE SU DOTACIÓN.");
            body.Add(_escort);
            VisualElement policy = Ui.Box("convoys__policy");
            _policy = Ui.Text(string.Empty, "convoys__line");
            policy.Add(_policy);
            VisualElement policyControls = Ui.Box("actions", "convoys__controls");
            _policyButton = Ui.Command("RIESGO ALTO", cyclePolicy, "convoys__policy-cycle");
            policyControls.Add(_policyButton);
            policyControls.Add(Ui.Command("−1 ESCOLTA", () => stepEscorts(-1), "convoys__step"));
            policyControls.Add(Ui.Command("+1 ESCOLTA", () => stepEscorts(1), "convoys__step"));
            policy.Add(policyControls);
            hints.Attach(policy, () => "POLÍTICA DE ESCOLTA: LOS DESPACHOS RÁPIDOS Y POR MANIFIESTO AÑADEN ESCOLTAS LISTAS (DE MÁS A MENOS POTENCIA) NUNCA, CUANDO EL RIESGO DE IDA Y VUELTA LLEGA AL "
                + (ConvoyHazards.HighRisk * 100).ToString("0") + " % O SIEMPRE. UNA ESCOLTA SALE CON AL MENOS LA MITAD DE SU DOTACIÓN Y REMUNICIONA EN BASE CENTRAL.");
            body.Add(policy);
            _escortRecord = Ui.Text(string.Empty, "convoys__escort-record");
            body.Add(_escortRecord);
            _sectorsHost = Ui.Box("convoys__sectors");
            body.Add(_sectorsHost);
            _convoysHeading = Ui.Text("CONVOYES EN MARCHA", "convoys__heading");
            body.Add(_convoysHeading);
            _convoysHost = Ui.Box("convoys__list");
            body.Add(_convoysHost);
            _summary = Ui.Text(string.Empty, "convoys__summary");
            body.Add(_summary);
            _incidents = Ui.Text(string.Empty, "convoys__incidents");
            hints.Attach(_incidents, () => "AVERÍAS: SEGÚN EL FIRME, EL ESTADO DEL CHASIS Y LA CARGA. SE REPARAN EN RUTA EN "
                + ConvoyHazards.MinRepairMinutes.ToString("0") + "–" + ConvoyHazards.MaxRepairMinutes.ToString("0") + " MIN, A LA MITAD SI LA CARGA LLEVA "
                + ConvoyHazards.RepairParts.ToString("0") + " LOTES DE REPUESTOS. UNA AVERÍA GRAVE DEJA LA UNIDAD A REMOLQUE.");
            body.Add(_incidents);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Visible) return;
            Ui.SetText(_status, _model.StatusText);
            Ui.SetText(_load, _model.LoadText);
            Ui.SetText(_stock, _model.StockText);
            Ui.SetText(_fuelText, _model.FuelText);
            _fuelText.style.display = string.IsNullOrEmpty(_model.FuelText) ? DisplayStyle.None : DisplayStyle.Flex;
            Ui.SetText(_summary, _model.SummaryText);
            Ui.SetText(_escort, _model.EscortText);
            Ui.Toggle(_escort, "convoys__escort--none", !_model.EscortReady);
            Ui.SetText(_policy, _model.PolicyText);
            string policyLabel = ConvoyModel.PolicyLabel(_model.Policy);
            if (_policyButton.text != policyLabel) _policyButton.text = policyLabel;
            Ui.SetText(_escortRecord, _model.EscortRecordText);
            _escortRecord.style.display = _model.EscortRecordText.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            Ui.SetText(_incidents, _model.IncidentText);
            Ui.Toggle(Root, "convoys--alert", _model.Alert);
            _manifestView.Refresh();
            if (_structure != _model.StructureRevision) Rebuild();
            bool any = _model.Convoys.Count > 0;
            _convoysHeading.style.display = any ? DisplayStyle.Flex : DisplayStyle.None;
            _convoysHost.style.display = any ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _sectors.Count && i < _model.Sectors.Count; i++) _sectors[i].Bind(_model.Sectors[i]);
            for (int i = 0; i < _convoys.Count && i < _model.Convoys.Count; i++) _convoys[i].Bind(_model.Convoys[i]);
        }

        private void Rebuild()
        {
            _structure = _model.StructureRevision;
            _sectorsHost.Clear();
            _sectors.Clear();
            for (int i = 0; i < _model.Sectors.Count; i++)
            {
                int index = i;
                var line = new SectorLine(() => index < _model.Sectors.Count ? _model.Sectors[index] : null, _pallets, _fuel, _manifest, _hints);
                _sectors.Add(line);
                _sectorsHost.Add(line.Root);
            }

            _convoysHost.Clear();
            _convoys.Clear();
            for (int i = 0; i < _model.Convoys.Count; i++)
            {
                var line = new ConvoyLine(_inspect);
                _convoys.Add(line);
                _convoysHost.Add(line.Root);
            }
        }

        private sealed class SectorLine
        {
            private readonly Label _name;
            private readonly Label _route;
            private readonly Label _depot;
            private readonly Label _block;
            private readonly Label _risk;
            private readonly Button _pallets;
            private readonly Button _fuel;
            private readonly Button _manifest;

            public SectorLine(Func<ConvoySectorRow> current, Action<ConvoySectorRow> pallets, Action<ConvoySectorRow> fuel, Action<ConvoySectorRow> manifest, HintLine hints)
            {
                Root = Ui.Box("convoys__sector");
                VisualElement head = Ui.Box("convoys__sector-head");
                _name = Ui.Text(string.Empty, "convoys__sector-name");
                head.Add(_name);
                _pallets = Ui.Command("PALÉS", () =>
                {
                    ConvoySectorRow row = current();
                    if (row != null && row.CanPallets) pallets(row);
                }, "convoys__button");
                _fuel = Ui.Command("CISTERNA", () =>
                {
                    ConvoySectorRow row = current();
                    if (row != null && row.CanFuel) fuel(row);
                }, "convoys__button");
                _manifest = Ui.Command("MANIFIESTO", () =>
                {
                    ConvoySectorRow row = current();
                    if (row != null && row.CanManifest) manifest(row);
                }, "convoys__button");
                head.Add(_pallets);
                head.Add(_fuel);
                head.Add(_manifest);
                Root.Add(head);
                _route = Ui.Text(string.Empty, "convoys__sector-route");
                _depot = Ui.Text(string.Empty, "convoys__sector-depot");
                _block = Ui.Text(string.Empty, "convoys__sector-block");
                _risk = Ui.Text(string.Empty, "convoys__sector-risk");
                Root.Add(_route);
                Root.Add(_risk);
                Root.Add(_depot);
                Root.Add(_block);
                hints.Attach(_pallets, () =>
                {
                    ConvoySectorRow row = current();
                    if (row == null) return string.Empty;
                    return row.CanPallets
                        ? "DESPACHAR CONVOY DE PALÉS A " + row.Name + ": EL PUESTO DESPALETIZA LAS CAJAS EN SU DEPÓSITO Y EL CONVOY REGRESA CON LOS PALÉS VACÍOS."
                        : "SIN DESPACHO DE PALÉS: " + row.PalletBlock + ".";
                });
                hints.Attach(_fuel, () =>
                {
                    ConvoySectorRow row = current();
                    if (row == null) return string.Empty;
                    return row.CanFuel ? "DESPACHAR CISTERNA DE GASÓLEO A " + row.Name + "." : "SIN DESPACHO DE CISTERNA: " + row.FuelBlock + ".";
                });
                hints.Attach(_manifest, () =>
                {
                    ConvoySectorRow row = current();
                    if (row == null) return string.Empty;
                    return row.CanManifest
                        ? "DESPACHAR EL MANIFIESTO DE CARGA A " + row.Name + " CON LOS VEHÍCULOS LISTOS DEL REPARTO."
                        : "SIN DESPACHO DE MANIFIESTO: " + row.ManifestBlock + ".";
                });
            }

            public VisualElement Root { get; }

            public void Bind(ConvoySectorRow row)
            {
                Ui.SetText(_name, row.Name);
                Ui.SetText(_route, row.RouteText);
                Ui.SetText(_depot, row.DepotText);
                Ui.SetText(_risk, row.RiskText);
                _risk.style.display = row.RiskText.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
                Ui.Toggle(_risk, "convoys__sector-risk--high", row.RiskHigh);
                Ui.Toggle(_risk, "convoys__sector-risk--escorted", row.EscortCovered);
                string block = !row.CanPallets && !row.CanFuel && !row.CanManifest ? row.PalletBlock : string.Empty;
                Ui.SetText(_block, block);
                _block.style.display = block.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
                _pallets.SetEnabled(row.CanPallets);
                _fuel.SetEnabled(row.CanFuel);
                _manifest.SetEnabled(row.CanManifest);
                Ui.Toggle(Root, "convoys__sector--isolated", !row.Reachable);
            }
        }

        private sealed class ConvoyLine
        {
            private readonly Label _title;
            private readonly Label _phase;
            private readonly VisualElement _fill;
            private readonly Label _load;
            private readonly Label _record;
            private readonly Label _risk;
            private readonly Label _incidents;
            private int _number;

            public ConvoyLine(Action<int> inspect)
            {
                Root = Ui.Box("convoys__convoy");
                VisualElement head = Ui.Box("convoys__convoy-head");
                _title = Ui.Text(string.Empty, "convoys__convoy-title");
                _phase = Ui.Text(string.Empty, "convoys__convoy-phase");
                head.Add(_title);
                head.Add(_phase);
                if (inspect != null)
                {
                    // 0.0.85: FICHA TÉCNICA del convoy.
                    head.Add(Ui.Command("FICHA", () => inspect(_number), "convoys__convoy-inspect"));
                }

                Root.Add(head);
                VisualElement bar = Ui.Box("convoys__bar");
                _fill = Ui.Box("convoys__fill");
                bar.Add(_fill);
                Root.Add(bar);
                _load = Ui.Text(string.Empty, "convoys__convoy-load");
                _record = Ui.Text(string.Empty, "convoys__convoy-record");
                _risk = Ui.Text(string.Empty, "convoys__convoy-risk");
                _incidents = Ui.Text(string.Empty, "convoys__convoy-incidents");
                Root.Add(_load);
                Root.Add(_risk);
                Root.Add(_incidents);
                Root.Add(_record);
            }

            public VisualElement Root { get; }

            public void Bind(ConvoyRow row)
            {
                _number = row.Number;
                Ui.SetText(_title, row.Title);
                Ui.SetText(_phase, row.PhaseText);
                Ui.SetText(_load, row.LoadText);
                Ui.SetText(_record, row.RecordText);
                Ui.SetText(_risk, row.RiskText);
                Ui.Toggle(_risk, "convoys__convoy-risk--escorted", row.Escorted);
                Ui.SetText(_incidents, row.IncidentText);
                _incidents.style.display = row.IncidentText.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
                Ui.SetWidthPercent(_fill, row.Progress);
                Ui.Toggle(Root, "convoys__convoy--contact", row.Contact);
                Ui.Toggle(Root, "convoys__convoy--halted", row.Halted);
                Ui.Toggle(Root, "convoys__convoy--towing", row.Towing);
                Ui.Toggle(Root, "convoys__convoy--return", row.Phase == ConvoyPhase.Return);
                Ui.Toggle(Root, "convoys__convoy--static", row.Phase == ConvoyPhase.Loading || row.Phase == ConvoyPhase.Unloading);
            }
        }
    }
}
