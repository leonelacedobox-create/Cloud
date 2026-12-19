using System;
using System.Collections.Generic;
using Retaguardia.Logistics.Depots;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes del panel DEPÓSITOS AVANZADOS (las conecta el anfitrión).</summary>
    internal sealed class DepotActions
    {
        public Action<DepotRow> Build;

        public Action<DepotRow> SupplyPallets;

        public Action<DepotRow> SupplyFuel;

        public Action<DepotRow, StationKind> Station;

        public Action<DepotRow, StationKind> Withdraw;

        public Action<DepotRow, DepotOutpostRow> DispatchPallets;

        public Action<DepotRow, DepotOutpostRow> DispatchFuel;
    }

    /// <summary>
    /// Panel DEPÓSITOS AVANZADOS de la pestaña LOGÍSTICA (0.0.32): por depósito, obra con coste,
    /// plazo y avance; ya operativo, existencias, guarnición y registro; abastecimiento desde Base
    /// Central (PALÉS, CISTERNA), DESTACAR y REPLEGAR por clase de vehículo y convoyes cortos a los
    /// puestos que sirve, cada orden con el motivo de su bloqueo.
    /// </summary>
    internal sealed class DepotView
    {
        private static readonly StationKind[] Kinds = { StationKind.Cargo, StationKind.Tanker, StationKind.Escort };

        private readonly DepotModel _model;
        private readonly HintLine _hints;
        private readonly DepotActions _actions;
        private readonly Label _status;
        private readonly Label _order;
        private readonly Label _summary;
        private readonly VisualElement _host;
        private readonly List<DepotBlock> _blocks = new List<DepotBlock>();
        private int _structure = -1;

        public DepotView(DepotModel model, HintLine hints, DepotActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions ?? new DepotActions();
            VisualElement body;
            Root = Ui.Panel("DEPÓSITOS AVANZADOS", out body, "depots");
            _status = Ui.Text(string.Empty, "depots__status");
            hints.Attach(_status, () => "UN DEPÓSITO AVANZADO RECIBE LA CARGA DE BASE CENTRAL TAL CUAL LLEGA Y DESPACHA CONVOYES CORTOS A LOS PUESTOS QUE SIRVE "
                + "CON SUS EXISTENCIAS Y LOS VEHÍCULOS DESTACADOS EN SU GUARNICIÓN.");
            body.Add(_status);
            _order = Ui.Text(string.Empty, "depots__line");
            hints.Attach(_order, () => "LA CARGA DE LOS CONVOYES DE ABASTECIMIENTO SIGUE LA ORDEN RÁPIDA DEL CENTRO DE CONVOYES. LOS PALÉS VACÍOS DE LOS PUESTOS "
                + "SE ACUMULAN EN EL DEPÓSITO Y VUELVEN A BASE CENTRAL EN EL SIGUIENTE TRONCO.");
            body.Add(_order);
            _host = Ui.Box("depots__list");
            body.Add(_host);
            _summary = Ui.Text(string.Empty, "depots__summary");
            body.Add(_summary);
        }

        public VisualElement Root { get; }

        public void Refresh()
        {
            Root.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_model.Visible) return;
            Ui.SetText(_status, _model.StatusText);
            Ui.SetText(_order, _model.OrderText);
            Ui.SetText(_summary, _model.SummaryText);
            Ui.Toggle(Root, "depots--alert", _model.Alert);
            if (_structure != _model.StructureRevision) Rebuild();
            for (int i = 0; i < _blocks.Count && i < _model.Depots.Count; i++) _blocks[i].Bind(_model.Depots[i]);
        }

        private void Rebuild()
        {
            _structure = _model.StructureRevision;
            _host.Clear();
            _blocks.Clear();
            for (int i = 0; i < _model.Depots.Count; i++)
            {
                int index = i;
                var block = new DepotBlock(() => index < _model.Depots.Count ? _model.Depots[index] : null, _model.Depots[i].Outposts.Count, _actions, _hints);
                _blocks.Add(block);
                _host.Add(block.Root);
            }
        }

        private static string Short(StationKind kind)
        {
            switch (kind)
            {
                case StationKind.Tanker: return "CISTERNA";
                case StationKind.Escort: return "ESCOLTA";
                default: return "CARGA";
            }
        }

        private sealed class DepotBlock
        {
            private readonly Label _name;
            private readonly Label _place;
            private readonly Label _state;
            private readonly VisualElement _fill;
            private readonly Label _spec;
            private readonly Label _route;
            private readonly VisualElement _works;
            private readonly Label _cost;
            private readonly Label _buildBlock;
            private readonly Button _build;
            private readonly VisualElement _ops;
            private readonly Label _stock;
            private readonly Label _garrison;
            private readonly Label _record;
            private readonly Label _alert;
            private readonly Button _supplyPallets;
            private readonly Button _supplyFuel;
            private readonly Label _supplyBlock;
            private readonly Button[] _station = new Button[3];
            private readonly Button[] _withdraw = new Button[3];
            private readonly List<OutpostLine> _outposts = new List<OutpostLine>();

            public DepotBlock(Func<DepotRow> current, int outposts, DepotActions actions, HintLine hints)
            {
                Root = Ui.Box("depots__depot");
                VisualElement head = Ui.Box("depots__head");
                _name = Ui.Text(string.Empty, "depots__name");
                _place = Ui.Text(string.Empty, "depots__place");
                _state = Ui.Text(string.Empty, "depots__state");
                head.Add(_name);
                head.Add(_place);
                head.Add(_state);
                Root.Add(head);
                VisualElement bar = Ui.Box("depots__bar");
                _fill = Ui.Box("depots__fill");
                bar.Add(_fill);
                Root.Add(bar);
                _spec = Ui.Text(string.Empty, "depots__spec");
                _route = Ui.Text(string.Empty, "depots__spec");
                Root.Add(_spec);
                Root.Add(_route);
                hints.Attach(_spec, () =>
                {
                    DepotRow row = current();
                    return row == null ? string.Empty : row.Name + ": " + row.Description.ToUpperInvariant();
                });

                _works = Ui.Box("depots__works");
                VisualElement worksHead = Ui.Box("depots__row");
                _cost = Ui.Text(string.Empty, "depots__cost");
                worksHead.Add(_cost);
                _build = Ui.Command("ORDENAR OBRA", () =>
                {
                    DepotRow row = current();
                    if (row != null && row.CanBuild && actions.Build != null) actions.Build(row);
                }, "depots__button");
                worksHead.Add(_build);
                _works.Add(worksHead);
                _buildBlock = Ui.Text(string.Empty, "depots__block");
                _works.Add(_buildBlock);
                hints.Attach(_build, () =>
                {
                    DepotRow row = current();
                    if (row == null) return string.Empty;
                    return row.CanBuild
                        ? "OBRA: SE RETIRA DE BASE CENTRAL EL MATERIAL (" + row.CostText + "). AL TERMINAR, EL DEPÓSITO ADMITE CONVOYES Y GUARNICIÓN."
                        : "OBRA NO DISPONIBLE: " + row.BuildBlock + ".";
                });
                Root.Add(_works);

                _ops = Ui.Box("depots__ops");
                _stock = Ui.Text(string.Empty, "depots__line");
                _garrison = Ui.Text(string.Empty, "depots__line");
                _record = Ui.Text(string.Empty, "depots__record");
                _alert = Ui.Text(string.Empty, "depots__alert");
                _ops.Add(_alert);
                _ops.Add(_stock);
                _ops.Add(_garrison);
                hints.Attach(_garrison, () => "LAS UNIDADES DESTACADAS SALEN DEL DEPÓSITO, VUELVEN A ÉL Y REPOSTAN Y REMUNICIONAN DE SUS EXISTENCIAS CON SU SURTIDOR.");
                _ops.Add(_record);

                VisualElement supply = Ui.Box("depots__row");
                supply.Add(Ui.Text("ABASTECER DESDE BC", "depots__label"));
                _supplyPallets = Ui.Command("PALÉS", () =>
                {
                    DepotRow row = current();
                    if (row != null && row.CanSupplyPallets && actions.SupplyPallets != null) actions.SupplyPallets(row);
                }, "depots__button");
                _supplyFuel = Ui.Command("CISTERNA", () =>
                {
                    DepotRow row = current();
                    if (row != null && row.CanSupplyFuel && actions.SupplyFuel != null) actions.SupplyFuel(row);
                }, "depots__button");
                supply.Add(_supplyPallets);
                supply.Add(_supplyFuel);
                _ops.Add(supply);
                _supplyBlock = Ui.Text(string.Empty, "depots__block");
                _ops.Add(_supplyBlock);
                hints.Attach(_supplyPallets, () =>
                {
                    DepotRow row = current();
                    if (row == null) return string.Empty;
                    return row.CanSupplyPallets
                        ? "TRONCO DE TRANSBORDO: PALÉS DEL MUELLE DE BASE CENTRAL AL DEPÓSITO; A LA VUELTA RECOGE LOS PALÉS VACÍOS ACUMULADOS."
                        : "TRONCO NO DISPONIBLE: " + row.SupplyPalletsBlock + ".";
                });
                hints.Attach(_supplyFuel, () =>
                {
                    DepotRow row = current();
                    if (row == null) return string.Empty;
                    return row.CanSupplyFuel
                        ? "CISTERNA DE BASE CENTRAL AL DEPÓSITO SIN BAJAR DE LA RESERVA DEL PARQUE: REPOSTA LA GUARNICIÓN Y ABASTECE LAS CISTERNAS DESTACADAS."
                        : "CISTERNA NO DISPONIBLE: " + row.SupplyFuelBlock + ".";
                });

                VisualElement station = Ui.Box("depots__row");
                station.Add(Ui.Text("DESTACAR", "depots__label"));
                VisualElement withdraw = Ui.Box("depots__row");
                withdraw.Add(Ui.Text("REPLEGAR", "depots__label"));
                for (int k = 0; k < Kinds.Length; k++)
                {
                    StationKind kind = Kinds[k];
                    _station[k] = Ui.Command(Short(kind), () =>
                    {
                        DepotRow row = current();
                        if (row != null && row.CanStation(kind) && actions.Station != null) actions.Station(row, kind);
                    }, "depots__button");
                    station.Add(_station[k]);
                    hints.Attach(_station[k], () =>
                    {
                        DepotRow row = current();
                        if (row == null) return string.Empty;
                        return row.CanStation(kind)
                            ? "DESTACAR: TRASLADA SIN CARGA LA " + DepotModel.KindLabel(kind) + " LISTA DE MÁS CAPACIDAD DE BASE CENTRAL A LA GUARNICIÓN DEL DEPÓSITO."
                            : "DESTACAR " + DepotModel.KindLabel(kind) + ": " + row.StationBlock(kind) + ".";
                    });
                    _withdraw[k] = Ui.Command(Short(kind), () =>
                    {
                        DepotRow row = current();
                        if (row != null && row.CanWithdraw(kind) && actions.Withdraw != null) actions.Withdraw(row, kind);
                    }, "depots__button");
                    withdraw.Add(_withdraw[k]);
                    hints.Attach(_withdraw[k], () =>
                    {
                        DepotRow row = current();
                        if (row == null) return string.Empty;
                        return row.CanWithdraw(kind)
                            ? "REPLEGAR: DEVUELVE SIN CARGA A BASE CENTRAL LA " + DepotModel.KindLabel(kind) + " LISTA DE LA GUARNICIÓN."
                            : "REPLEGAR " + DepotModel.KindLabel(kind) + ": " + row.WithdrawBlock(kind) + ".";
                    });
                }

                _ops.Add(station);
                _ops.Add(withdraw);
                if (outposts > 0) _ops.Add(Ui.Text("CONVOYES CORTOS A LOS PUESTOS SERVIDOS", "depots__heading"));
                for (int o = 0; o < outposts; o++)
                {
                    int index = o;
                    Func<DepotOutpostRow> outpost = () =>
                    {
                        DepotRow row = current();
                        return row != null && index < row.Outposts.Count ? row.Outposts[index] : null;
                    };
                    var line = new OutpostLine(current, outpost, actions, hints);
                    _outposts.Add(line);
                    _ops.Add(line.Root);
                }

                Root.Add(_ops);
            }

            public VisualElement Root { get; }

            public void Bind(DepotRow row)
            {
                if (row == null) return;
                Ui.SetText(_name, row.Name);
                Ui.SetText(_place, row.PlaceText);
                Ui.SetText(_state, row.StatusText);
                Ui.SetWidthPercent(_fill, row.Progress);
                Ui.SetText(_spec, row.SpecText + " · " + row.ServedText);
                Ui.SetText(_route, row.RouteText);
                bool ops = row.Operational;
                _works.style.display = ops ? DisplayStyle.None : DisplayStyle.Flex;
                _ops.style.display = ops ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.Toggle(Root, "depots__depot--operational", ops);
                Ui.Toggle(Root, "depots__depot--building", row.Status == DepotStatus.Building);
                Ui.Toggle(Root, "depots__depot--alert", row.Alert);
                if (!ops)
                {
                    Ui.SetText(_cost, row.CostText);
                    Ui.SetText(_buildBlock, row.BuildBlock);
                    _buildBlock.style.display = row.BuildBlock.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
                    _build.SetEnabled(row.CanBuild);
                    return;
                }

                Ui.SetText(_alert, row.AlertText);
                _alert.style.display = row.Alert ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.SetText(_stock, row.StockText);
                Ui.SetText(_garrison, row.GarrisonText);
                Ui.SetText(_record, row.RecordText);
                _supplyPallets.SetEnabled(row.CanSupplyPallets);
                _supplyFuel.SetEnabled(row.CanSupplyFuel);
                string block = !row.CanSupplyPallets && !row.CanSupplyFuel
                    ? "PALÉS: " + row.SupplyPalletsBlock + " · CISTERNA: " + row.SupplyFuelBlock
                    : string.Empty;
                Ui.SetText(_supplyBlock, block);
                _supplyBlock.style.display = block.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
                for (int k = 0; k < Kinds.Length; k++)
                {
                    _station[k].SetEnabled(row.CanStation(Kinds[k]));
                    _withdraw[k].SetEnabled(row.CanWithdraw(Kinds[k]));
                }

                for (int o = 0; o < _outposts.Count && o < row.Outposts.Count; o++) _outposts[o].Bind(row.Outposts[o]);
            }
        }

        private sealed class OutpostLine
        {
            private readonly Label _name;
            private readonly Label _route;
            private readonly Label _risk;
            private readonly Label _stock;
            private readonly Label _block;
            private readonly Button _pallets;
            private readonly Button _fuel;

            public OutpostLine(Func<DepotRow> depot, Func<DepotOutpostRow> current, DepotActions actions, HintLine hints)
            {
                Root = Ui.Box("depots__outpost");
                VisualElement head = Ui.Box("depots__row");
                _name = Ui.Text(string.Empty, "depots__outpost-name");
                _route = Ui.Text(string.Empty, "depots__outpost-route");
                head.Add(_name);
                head.Add(_route);
                _pallets = Ui.Command("PALÉS", () =>
                {
                    DepotRow d = depot();
                    DepotOutpostRow row = current();
                    if (d != null && row != null && row.CanPallets && actions.DispatchPallets != null) actions.DispatchPallets(d, row);
                }, "depots__button");
                _fuel = Ui.Command("CISTERNA", () =>
                {
                    DepotRow d = depot();
                    DepotOutpostRow row = current();
                    if (d != null && row != null && row.CanFuel && actions.DispatchFuel != null) actions.DispatchFuel(d, row);
                }, "depots__button");
                head.Add(_pallets);
                head.Add(_fuel);
                Root.Add(head);
                _risk = Ui.Text(string.Empty, "depots__outpost-risk");
                _stock = Ui.Text(string.Empty, "depots__outpost-stock");
                _block = Ui.Text(string.Empty, "depots__block");
                Root.Add(_risk);
                Root.Add(_stock);
                Root.Add(_block);
                hints.Attach(_pallets, () =>
                {
                    DepotOutpostRow row = current();
                    if (row == null) return string.Empty;
                    return row.CanPallets
                        ? "CONVOY CORTO: PALÉS DEL DEPÓSITO AL PUESTO CON LOS VEHÍCULOS DE CARGA DESTACADOS; VUELVE AL DEPÓSITO CON LOS PALÉS VACÍOS."
                        : "PALÉS NO DISPONIBLE: " + row.PalletBlock + ".";
                });
                hints.Attach(_fuel, () =>
                {
                    DepotRow d = depot();
                    DepotOutpostRow row = current();
                    if (row == null || d == null) return string.Empty;
                    return row.CanFuel
                        ? "CISTERNA DESTACADA AL PUESTO SIN BAJAR DE LA RESERVA DE LA GUARNICIÓN (" + ((int)Math.Round(d.KeepLiters)) + " L)."
                        : "CISTERNA NO DISPONIBLE: " + row.FuelBlock + ".";
                });
            }

            public VisualElement Root { get; }

            public void Bind(DepotOutpostRow row)
            {
                Ui.SetText(_name, row.Name);
                Ui.SetText(_route, row.RouteText);
                Ui.SetText(_risk, row.RiskText);
                _risk.style.display = row.RiskText.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
                Ui.Toggle(_risk, "depots__outpost-risk--high", row.RiskHigh);
                Ui.SetText(_stock, row.StockText);
                _pallets.SetEnabled(row.CanPallets);
                _fuel.SetEnabled(row.CanFuel);
                string block = !row.CanPallets && !row.CanFuel ? "PALÉS: " + row.PalletBlock + " · CISTERNA: " + row.FuelBlock : string.Empty;
                Ui.SetText(_block, block);
                _block.style.display = block.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            }
        }
    }
}
