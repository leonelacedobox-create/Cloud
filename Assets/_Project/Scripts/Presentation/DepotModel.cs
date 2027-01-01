using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Depots;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Presentation
{
    /// <summary>Puesto avanzado servido por un depósito avanzado: destino de sus convoyes cortos.</summary>
    public sealed class DepotOutpostRow
    {
        public string SectorId { get; internal set; } = string.Empty;

        /// <summary>"PN · PUENTE NORTE".</summary>
        public string Name { get; internal set; } = string.Empty;

        /// <summary>"DIN › PN · 8 KM · 9 MIN DE MARCHA" o "SIN RUTA TERRESTRE DESDE DIN".</summary>
        public string RouteText { get; internal set; } = string.Empty;

        /// <summary>"RIESGO DE CONTACTO 4 % IDA Y VUELTA" (vacío sin ruta).</summary>
        public string RiskText { get; internal set; } = string.Empty;

        /// <summary>"DEPÓSITO DEL PUESTO: 120 CAJAS · 900 L".</summary>
        public string StockText { get; internal set; } = string.Empty;

        public double Risk { get; internal set; }

        public bool RiskHigh { get; internal set; }

        public bool Reachable { get; internal set; }

        public bool CanPallets { get; internal set; }

        public bool CanFuel { get; internal set; }

        /// <summary>Motivo por el que no sale un convoy de palés desde el depósito (vacío si sale).</summary>
        public string PalletBlock { get; internal set; } = string.Empty;

        public string FuelBlock { get; internal set; } = string.Empty;

        internal RouteNodeDefinition Node { get; set; }

        internal RoutePlan Plan { get; set; }
    }

    /// <summary>Depósito avanzado del catálogo con su obra, existencias, guarnición y órdenes.</summary>
    public sealed class DepotRow
    {
        private readonly string[] _stationBlock = { string.Empty, string.Empty, string.Empty };
        private readonly string[] _withdrawBlock = { string.Empty, string.Empty, string.Empty };
        private readonly List<DepotOutpostRow> _outposts = new List<DepotOutpostRow>();

        public string Id { get; internal set; } = string.Empty;

        /// <summary>"DEPÓSITO AVANZADO NORTE".</summary>
        public string Name { get; internal set; } = string.Empty;

        /// <summary>"DIN".</summary>
        public string Callsign { get; internal set; } = string.Empty;

        /// <summary>"DIN · NUDO NORTE".</summary>
        public string PlaceText { get; internal set; } = string.Empty;

        public string Description { get; internal set; } = string.Empty;

        public DepotStatus Status { get; internal set; }

        public bool Operational => Status == DepotStatus.Operational;

        /// <summary>Avance de la obra (1 operativo).</summary>
        public double Progress { get; internal set; }

        /// <summary>"PREVISTO · OBRA SIN ORDENAR", "EN OBRA 45 % · QUEDAN 9 H 54 MIN" u "OPERATIVO DESDE HACE 2 H".</summary>
        public string StatusText { get; internal set; } = string.Empty;

        /// <summary>"GUARNICIÓN 4 VEHÍCULOS · SURTIDOR 15 L/MIN · 72 PALÉS POR TIPO, 6000 L DE GASÓLEO".</summary>
        public string SpecText { get; internal set; } = string.Empty;

        /// <summary>"SIRVE A PN, DF".</summary>
        public string ServedText { get; internal set; } = string.Empty;

        /// <summary>"DESDE BASE CENTRAL: BC › DIN · 10 KM · 9 MIN DE MARCHA · RIESGO DE CONTACTO 2 % IDA Y VUELTA".</summary>
        public string RouteText { get; internal set; } = string.Empty;

        /// <summary>"700 CHATARRA, 50 REPUESTOS · OBRA 18 H".</summary>
        public string CostText { get; internal set; } = string.Empty;

        /// <summary>Motivo por el que no se puede ordenar la obra (vacío si se puede).</summary>
        public string BuildBlock { get; internal set; } = string.Empty;

        public bool CanBuild { get; internal set; }

        /// <summary>"EXISTENCIAS: 12 PALÉS, 40 CAJAS, 2400 L" (vacío antes de terminar la obra).</summary>
        public string StockText { get; internal set; } = string.Empty;

        /// <summary>"GUARNICIÓN 2/4: 1 TTE, 1 CIS · 2 LISTOS · 1 EN TRASLADO".</summary>
        public string GarrisonText { get; internal set; } = string.Empty;

        /// <summary>"RECIBIDO 4.2 T EN 3 CONVOYES · EXPEDIDO 2.1 T EN 2 CONVOYES · 300 L REPOSTADOS".</summary>
        public string RecordText { get; internal set; } = string.Empty;

        /// <summary>"SIN GASÓLEO PARA LA GUARNICIÓN" / "SIN MUNICIÓN PARA LAS ESCOLTAS" (vacío sin alerta).</summary>
        public string AlertText { get; internal set; } = string.Empty;

        public bool Alert => AlertText.Length > 0;

        /// <summary>Motivo por el que no sale el convoy de palés de Base Central al depósito (vacío si sale).</summary>
        public string SupplyPalletsBlock { get; internal set; } = string.Empty;

        public bool CanSupplyPallets => SupplyPalletsBlock.Length == 0;

        /// <summary>Motivo por el que no sale la cisterna de Base Central al depósito (vacío si sale).</summary>
        public string SupplyFuelBlock { get; internal set; } = string.Empty;

        public bool CanSupplyFuel => SupplyFuelBlock.Length == 0;

        /// <summary>Litros que el depósito guarda para su guarnición al despachar cisternas a los puestos.</summary>
        public double KeepLiters { get; internal set; }

        public IReadOnlyList<DepotOutpostRow> Outposts => _outposts;

        internal List<DepotOutpostRow> OutpostList => _outposts;

        internal RouteNodeDefinition Node { get; set; }

        internal RoutePlan Plan { get; set; }

        /// <summary>Motivo por el que no se puede destacar una unidad de la clase (vacío si se puede).</summary>
        public string StationBlock(StationKind kind) => _stationBlock[Index(kind)];

        public bool CanStation(StationKind kind) => _stationBlock[Index(kind)].Length == 0;

        /// <summary>Motivo por el que no se puede replegar una unidad de la clase (vacío si se puede).</summary>
        public string WithdrawBlock(StationKind kind) => _withdrawBlock[Index(kind)];

        public bool CanWithdraw(StationKind kind) => _withdrawBlock[Index(kind)].Length == 0;

        internal void SetStationBlock(StationKind kind, string text) => _stationBlock[Index(kind)] = text ?? string.Empty;

        internal void SetWithdrawBlock(StationKind kind, string text) => _withdrawBlock[Index(kind)] = text ?? string.Empty;

        private static int Index(StationKind kind) => Math.Max(0, Math.Min(2, (int)kind));
    }

    /// <summary>
    /// Panel DEPÓSITOS AVANZADOS de la pestaña LOGÍSTICA (0.0.32): obra de cada depósito con su coste
    /// y plazo; existencias, guarnición y registro; abastecimiento desde Base Central (tronco de
    /// transbordo), destacamento y repliegue de unidades y despacho de convoyes cortos a los puestos
    /// que sirve, con el motivo de bloqueo de cada orden.
    /// </summary>
    public sealed class DepotModel
    {
        private static readonly StationKind[] Kinds = { StationKind.Cargo, StationKind.Tanker, StationKind.Escort };

        private readonly List<DepotRow> _depots = new List<DepotRow>();
        private readonly List<int> _serials = new List<int>();
        private readonly List<ConvoyLoad> _cargo = new List<ConvoyLoad>();
        private int _shape = -1;
        private int _planRevision = -1;
        private RouteCriterion _planCriterion;
        private readonly RefreshGate _gate = new RefreshGate();

        public bool Visible { get; private set; }

        /// <summary>Algún depósito con su guarnición sin gasóleo o sus escoltas sin munición.</summary>
        public bool Alert { get; private set; }

        /// <summary>"DEPÓSITOS AVANZADOS: 1/3 OPERATIVOS · 1 EN OBRA · 3 VEHÍCULOS DESTACADOS".</summary>
        public string StatusText { get; private set; } = string.Empty;

        /// <summary>"ABASTECIMIENTO DESDE BASE CENTRAL: 4 PALÉS POR CONVOY · 2000 L POR CISTERNA · RESERVA DEL PARQUE 500 L".</summary>
        public string OrderText { get; private set; } = string.Empty;

        /// <summary>"EN CAMPAÑA: 1 OBRA TERMINADA · 4.2 T RECIBIDAS · 2.1 T EXPEDIDAS · 300 L REPOSTADOS A GUARNICIONES".</summary>
        public string SummaryText { get; private set; } = string.Empty;

        public IReadOnlyList<DepotRow> Depots => _depots;

        /// <summary>Cambia cuando cambia el número de filas (la vista reconstruye sus líneas).</summary>
        public int StructureRevision { get; private set; }

        public void Refresh(GameManager game)
        {
            DepotState state;
            FleetState fleet;
            ConvoyState convoys;
            RouteNetworkState network;
            EconomyState economy;
            if (game == null || !game.Context.Services.TryGet(out state) || !state.HasDepots || !game.Context.Services.TryGet(out fleet)
                || !game.Context.Services.TryGet(out convoys) || !game.Context.Services.TryGet(out network) || !game.Context.Services.TryGet(out economy))
            {
                Visible = false;
                _gate.Reset();
                return;
            }

            SimulationContext context = game.Context;
            Visible = DepotSystem.IsUnlocked(context);
            if (!Visible)
            {
                _gate.Reset();
                return;
            }

            // Puerta de refresco (0.0.90): la firma común de la logística.
            _gate.Begin(game);
            LogisticsSignature.Add(_gate, game.Context);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            DockState dock;
            context.Services.TryGet(out dock);
            BindShape(state);
            BindPlans(network);

            double keep = ConvoyModel.ReserveOf(game);
            bool full = convoys.Convoys.Count >= ConvoyState.MaxConvoys;
            bool generalOwned = AnyOwned(fleet, CargoRestriction.General);
            bool tankerOwned = AnyOwned(fleet, CargoRestriction.LiquidOnly);
            bool generalReady = AnyReady(fleet, CargoRestriction.General, null);
            bool tankerReady = AnyReady(fleet, CargoRestriction.LiquidOnly, null);
            int basePallets = ConvoyPlanner.ComposePallets(state.Catalog, fleet, economy.Base, dock, convoys.PalletsPerConvoy, _serials, _cargo);
            // Solo cuenta si sale una cisterna, y eso depende de los litros enteros de una carga por encima de la reserva.
            double baseFuel = fleet.HasFuelItem ? economy.Base.View(fleet.FuelItem, ConvoyPlanner.TankerLoad, keep, convoys.LitersPerTanker) : 0;
            double baseLiters = fleet.HasFuelItem ? ConvoyPlanner.ComposeFuel(fleet, baseFuel, fleet.FuelItem, convoys.LitersPerTanker, _serials, _cargo) : 0;
            string phase = network.Phase.ToLabel();

            bool alert = false;
            int stationed = 0;
            double received = 0;
            double shipped = 0;
            double pumped = 0;
            for (int i = 0; i < _depots.Count; i++)
            {
                DepotRow row = _depots[i];
                ForwardDepot depot = state.Depots[i];
                BindDepot(context, state, fleet, convoys, economy, network, dock, depot, row, phase);
                row.SupplyPalletsBlock = SupplyBlock(depot, row, full, generalOwned, generalReady, basePallets > 0 ? string.Empty : "SIN PALÉS EN EL MUELLE",
                    "SIN VEHÍCULOS DE CARGA", "SIN VEHÍCULOS DE CARGA LISTOS EN BASE CENTRAL", PalletRoom(depot, dock) ? string.Empty : "DEPÓSITO LLENO DE PALÉS");
                row.SupplyFuelBlock = !fleet.HasFuelItem ? "SIN COMBUSTIBLE EN CATÁLOGO"
                    : SupplyBlock(depot, row, full, tankerOwned, tankerReady, baseLiters > 0 ? string.Empty : "GASÓLEO DE BASE CENTRAL POR DEBAJO DE LA RESERVA",
                        "SIN CISTERNAS EN EL PARQUE", "SIN CISTERNAS LISTAS EN BASE CENTRAL",
                        depot.Stock.Free(fleet.FuelItem) >= 1 ? string.Empty : "TANQUES DEL DEPÓSITO LLENOS");
                BindOrders(convoys, fleet, depot, row, full);
                BindOutposts(context, state, convoys, fleet, economy, network, dock, depot, row, full, phase);
                alert |= row.Alert;
                stationed += fleet.StationedCount(depot.Node);
                received += depot.ReceivedKg;
                shipped += depot.ShippedKg;
                pumped += depot.FuelPumped;
            }

            Alert = alert;
            int operational = state.OperationalCount;
            int building = 0;
            for (int i = 0; i < state.Depots.Count; i++)
            {
                if (state.Depots[i].Status == DepotStatus.Building) building++;
            }

            StatusText = "DEPÓSITOS AVANZADOS: " + operational + "/" + state.Depots.Count + (operational == 1 ? " OPERATIVO" : " OPERATIVOS")
                + (building > 0 ? " · " + building + " EN OBRA" : string.Empty) + " · " + stationed + (stationed == 1 ? " VEHÍCULO DESTACADO" : " VEHÍCULOS DESTACADOS");
            OrderText = "ABASTECIMIENTO DESDE BASE CENTRAL: " + convoys.PalletsPerConvoy + " PALÉS POR CONVOY · " + FleetSystem.L(convoys.LitersPerTanker)
                + " L POR CISTERNA · RESERVA DEL PARQUE " + FleetSystem.L(keep) + " L";
            SummaryText = "EN CAMPAÑA: " + state.TotalBuilt + (state.TotalBuilt == 1 ? " OBRA TERMINADA · " : " OBRAS TERMINADAS · ") + FleetSystem.Tonnes(received)
                + " RECIBIDAS · " + FleetSystem.Tonnes(shipped) + " EXPEDIDAS · " + FleetSystem.L(pumped) + " L REPOSTADOS A GUARNICIONES";
        }

        private void BindShape(DepotState state)
        {
            int n = state.Depots.Count;
            while (_depots.Count < n) _depots.Add(new DepotRow());
            if (_depots.Count > n) _depots.RemoveRange(n, _depots.Count - n);
            int shape = n;
            for (int i = 0; i < n; i++)
            {
                ForwardDepot depot = state.Depots[i];
                DepotRow row = _depots[i];
                if (row.Node != depot.Node)
                {
                    row.Node = depot.Node;
                    row.OutpostList.Clear();
                    foreach (RouteNodeDefinition outpost in DepotState.Served(state.Catalog, depot.Node))
                    {
                        if (outpost.Sector == null) continue;
                        row.OutpostList.Add(new DepotOutpostRow { Node = outpost, SectorId = outpost.Sector.Id });
                    }

                    _planRevision = -1;
                }

                shape = shape * 10 + row.OutpostList.Count;
            }

            if (shape != _shape)
            {
                _shape = shape;
                StructureRevision++;
            }
        }

        private void BindPlans(RouteNetworkState network)
        {
            if (_planRevision == network.Revision && _planCriterion == network.Criterion) return;
            _planRevision = network.Revision;
            _planCriterion = network.Criterion;
            double speed = RouteNetworkSystem.ReferenceSpeed(network);
            for (int i = 0; i < _depots.Count; i++)
            {
                DepotRow row = _depots[i];
                row.Plan = network.HasNetwork && row.Node != null ? RoutePlanner.Plan(network, network.Base, row.Node, speed) : null;
                for (int o = 0; o < row.OutpostList.Count; o++)
                {
                    DepotOutpostRow outpost = row.OutpostList[o];
                    outpost.Plan = network.HasNetwork && row.Node != null ? RoutePlanner.Plan(network, row.Node, outpost.Node, speed) : null;
                }
            }
        }

        private static void BindDepot(SimulationContext context, DepotState state, FleetState fleet, ConvoyState convoys, EconomyState economy,
            RouteNetworkState network, DockState dock, ForwardDepot depot, DepotRow row, string phase)
        {
            DepotDefinition def = depot.Definition;
            row.Id = def.Id;
            row.Name = depot.Name;
            row.Callsign = depot.Callsign;
            row.PlaceText = depot.Callsign + " · " + depot.Node.Name;
            row.Description = def.Description ?? string.Empty;
            row.Status = depot.Status;
            row.Progress = depot.Progress;
            switch (depot.Status)
            {
                case DepotStatus.Building:
                    row.StatusText = "EN OBRA " + FleetSystem.Percent(depot.Progress) + " · QUEDAN " + FleetSystem.Hours(depot.Remaining);
                    break;
                case DepotStatus.Operational:
                    row.StatusText = "OPERATIVO" + (depot.Since >= 0 ? " DESDE HACE " + FleetSystem.Hours(Math.Max(0, state.Minute - depot.Since)) : string.Empty);
                    break;
                default:
                    row.StatusText = "PREVISTO · OBRA SIN ORDENAR";
                    break;
            }

            row.SpecText = "GUARNICIÓN " + def.Garrison + " VEHÍCULOS · SURTIDOR " + F0(def.PumpRate) + " L/MIN · " + DepotSystem.CapacityText(depot);
            row.ServedText = "SIRVE A " + DepotState.ServedText(state.Catalog, depot.Node);
            RoutePlan plan = row.Plan;
            if (plan != null && plan.Reachable)
            {
                double risk = ConvoyHazards.RoundTrip(ConvoyHazards.PathRisk(network, plan.Legs));
                row.RouteText = "DESDE BASE CENTRAL: " + plan.Path + " · " + F0(plan.DistanceKm) + " KM · " + FleetSystem.Hours(plan.Hours * 60) + " DE MARCHA · RIESGO DE CONTACTO "
                    + RouteNetworkSystem.Percent(risk) + " IDA Y VUELTA · " + phase;
            }
            else
            {
                row.RouteText = "SIN RUTA TERRESTRE DESDE BASE CENTRAL";
            }

            row.CostText = def.Cost.Describe(state.Catalog.Items) + " · OBRA " + FleetSystem.Hours(depot.TotalMinutes);
            row.BuildBlock = BuildBlockOf(context, state, economy, depot);
            row.CanBuild = row.BuildBlock.Length == 0;
            row.StockText = depot.Operational ? "EXISTENCIAS: " + DepotSystem.StockSummary(depot) : string.Empty;
            int garrison = fleet.StationedCount(depot.Node);
            int incoming = ConvoyNodes.Incoming(convoys, depot.Node);
            int ready = DepotSystem.ReadyAt(fleet, depot.Node);
            row.GarrisonText = depot.Status == DepotStatus.Planned && garrison == 0 && incoming == 0
                ? string.Empty
                : "GUARNICIÓN " + garrison + "/" + def.Garrison + ": " + Garrisons.Composition(fleet, depot.Node) + (garrison > 0 ? " · " + ready + (ready == 1 ? " LISTO" : " LISTOS") : string.Empty)
                    + (incoming > 0 ? " · " + incoming + " EN TRASLADO" : string.Empty);
            row.RecordText = depot.Operational
                ? "RECIBIDO " + FleetSystem.Tonnes(depot.ReceivedKg) + " EN " + depot.ConvoysIn + (depot.ConvoysIn == 1 ? " CONVOY" : " CONVOYES") + " · EXPEDIDO "
                    + FleetSystem.Tonnes(depot.ShippedKg) + " EN " + depot.ConvoysOut + (depot.ConvoysOut == 1 ? " CONVOY" : " CONVOYES") + " · " + FleetSystem.L(depot.FuelPumped)
                    + " L REPOSTADOS · " + F0(depot.AmmoLoaded) + (Math.Round(depot.AmmoLoaded) == 1 ? " CAJA A LAS ESCOLTAS" : " CAJAS A LAS ESCOLTAS")
                : string.Empty;
            var alert = new StringBuilder();
            if (depot.Operational && depot.DryAlerted) alert.Append("SIN GASÓLEO PARA LA GUARNICIÓN");
            if (depot.Operational && depot.AmmoAlerted) alert.Append(alert.Length > 0 ? " · " : string.Empty).Append("SIN MUNICIÓN PARA LAS ESCOLTAS");
            row.AlertText = alert.ToString();
            row.KeepLiters = GarrisonReserve(fleet, depot.Node);
        }

        private static string BuildBlockOf(SimulationContext context, DepotState state, EconomyState economy, ForwardDepot depot)
        {
            if (!DepotSystem.Authorized(context, depot.Definition))
            {
                UnlockDefinition unlock;
                return "REQUIERE AUTORIZACIÓN: " + (state.Catalog.Unlocks.TryGet(depot.Definition.Unlock, out unlock) ? unlock.Name : depot.Definition.Unlock);
            }

            if (depot.Status == DepotStatus.Building) return "OBRA EN CURSO";
            if (depot.Status == DepotStatus.Operational) return "DEPÓSITO OPERATIVO";
            if (!economy.Base.CanAfford(depot.Definition.Cost)) return "MATERIAL INSUFICIENTE: FALTAN " + BuildDepotCommand.Missing(economy, depot.Definition.Cost);
            return string.Empty;
        }

        private static string SupplyBlock(ForwardDepot depot, DepotRow row, bool full, bool owned, bool ready, string noStock, string noOwned, string noReady, string noRoom)
        {
            if (!depot.Operational) return NotReady(depot);
            if (full) return "DEMASIADOS CONVOYES EN MARCHA";
            if (row.Plan == null || !row.Plan.Reachable) return "SIN RUTA TERRESTRE";
            if (!owned) return noOwned;
            if (!ready) return noReady;
            if (noStock.Length > 0) return noStock;
            return noRoom;
        }

        private static string NotReady(ForwardDepot depot)
            => depot.Status == DepotStatus.Building ? "OBRA EN CURSO " + FleetSystem.Percent(depot.Progress) : "DEPÓSITO NO OPERATIVO";

        private static void BindOrders(ConvoyState convoys, FleetState fleet, ForwardDepot depot, DepotRow row, bool full)
        {
            int garrison = fleet.StationedCount(depot.Node);
            int incoming = ConvoyNodes.Incoming(convoys, depot.Node);
            bool room = garrison + incoming < depot.Definition.Garrison;
            bool reachable = row.Plan != null && row.Plan.Reachable;
            for (int k = 0; k < Kinds.Length; k++)
            {
                StationKind kind = Kinds[k];
                string common = !depot.Operational ? NotReady(depot) : full ? "DEMASIADOS CONVOYES EN MARCHA" : !reachable ? "SIN RUTA TERRESTRE" : string.Empty;
                row.SetStationBlock(kind, common.Length > 0 ? common
                    : !room ? "GUARNICIÓN COMPLETA (" + (garrison + incoming) + "/" + depot.Definition.Garrison + ")"
                    : StationUnitCommand.Pick(fleet, null, kind) == null ? "SIN " + KindLabel(kind) + " LISTO EN BASE CENTRAL"
                    : string.Empty);
                row.SetWithdrawBlock(kind, common.Length > 0 ? common
                    : StationUnitCommand.Pick(fleet, depot.Node, kind) == null ? "SIN " + KindLabel(kind) + " LISTO EN " + depot.Callsign
                    : string.Empty);
            }
        }

        private void BindOutposts(SimulationContext context, DepotState state, ConvoyState convoys, FleetState fleet, EconomyState economy, RouteNetworkState network,
            DockState dock, ForwardDepot depot, DepotRow row, bool full, string phase)
        {
            int pallets = depot.Operational ? ConvoyPlanner.ComposePallets(state.Catalog, fleet, depot.Stock, dock, convoys.PalletsPerConvoy, _serials, _cargo, depot.Node) : 0;
            double available = depot.Operational && fleet.HasFuelItem ? Math.Max(0, depot.Stock.Get(fleet.FuelItem) - row.KeepLiters) : 0;
            double liters = available > 0 ? ConvoyPlanner.ComposeFuel(fleet, available, fleet.FuelItem, convoys.LitersPerTanker, _serials, _cargo, depot.Node) : 0;
            bool generalReady = AnyReady(fleet, CargoRestriction.General, depot.Node);
            bool tankerReady = AnyReady(fleet, CargoRestriction.LiquidOnly, depot.Node);
            ItemCatalog items = economy.Catalog;
            for (int o = 0; o < row.OutpostList.Count; o++)
            {
                DepotOutpostRow outpost = row.OutpostList[o];
                SectorDefinition sector = outpost.Node.Sector;
                outpost.Name = sector.Callsign + " · " + sector.Name;
                RoutePlan plan = outpost.Plan;
                outpost.Reachable = plan != null && plan.Reachable;
                if (outpost.Reachable)
                {
                    outpost.Risk = ConvoyHazards.RoundTrip(ConvoyHazards.PathRisk(network, plan.Legs));
                    outpost.RiskHigh = ConvoyHazards.HighRiskTrip(outpost.Risk);
                    outpost.RouteText = plan.Path + " · " + F0(plan.DistanceKm) + " KM · " + FleetSystem.Hours(plan.Hours * 60) + " DE MARCHA";
                    outpost.RiskText = "RIESGO DE CONTACTO " + RouteNetworkSystem.Percent(outpost.Risk) + " IDA Y VUELTA · " + phase
                        + (outpost.RiskHigh ? (ConvoyModel.PolicyApplies(convoys.EscortPolicy, outpost.Risk) ? " · ESCOLTA DE " + depot.Callsign + " SI HAY LISTA" : " · ESCOLTA RECOMENDADA") : string.Empty);
                }
                else
                {
                    outpost.Risk = 0;
                    outpost.RiskHigh = false;
                    outpost.RouteText = "SIN RUTA TERRESTRE DESDE " + depot.Callsign;
                    outpost.RiskText = string.Empty;
                }

                outpost.StockText = OutpostStock(convoys, items, dock, fleet, sector);
                string common = !depot.Operational ? NotReady(depot) : full ? "DEMASIADOS CONVOYES EN MARCHA" : !outpost.Reachable ? "SIN RUTA TERRESTRE" : string.Empty;
                outpost.PalletBlock = common.Length > 0 ? common
                    : !generalReady ? "SIN VEHÍCULOS DE CARGA LISTOS EN " + depot.Callsign
                    : pallets <= 0 ? "SIN PALÉS EN EL DEPÓSITO" : string.Empty;
                outpost.FuelBlock = !fleet.HasFuelItem ? "SIN COMBUSTIBLE EN CATÁLOGO"
                    : common.Length > 0 ? common
                    : !tankerReady ? "SIN CISTERNAS LISTAS EN " + depot.Callsign
                    : liters <= 0 ? "GASÓLEO DEL DEPÓSITO POR DEBAJO DE LA RESERVA DE LA GUARNICIÓN" : string.Empty;
                outpost.CanPallets = outpost.PalletBlock.Length == 0;
                outpost.CanFuel = outpost.FuelBlock.Length == 0;
            }
        }

        private static string OutpostStock(ConvoyState convoys, ItemCatalog items, DockState dock, FleetState fleet, SectorDefinition sector)
        {
            Stockpile stock = convoys.Depot(sector);
            var sb = new StringBuilder("DEPÓSITO DEL PUESTO: ");
            double boxes = 0;
            if (stock != null && dock != null)
            {
                for (int r = 0; r < dock.Rules.Count; r++) boxes += stock.Get(dock.Rules[r].Box);
            }

            sb.Append(F0(boxes)).Append(" CAJAS");
            if (stock != null && fleet.HasFuelItem) sb.Append(" · ").Append(FleetSystem.L(stock.Get(fleet.FuelItem))).Append(" L");
            ItemId parts;
            if (stock != null && items.TryGet(ItemKeys.SpareParts, out parts) && stock.Get(parts) >= 1) sb.Append(" · ").Append(F0(stock.Get(parts))).Append(" LOTES DE REPUESTOS");
            return sb.ToString();
        }

        /// <summary>Queda hueco para algún tipo de palé del muelle en el depósito.</summary>
        private static bool PalletRoom(ForwardDepot depot, DockState dock)
        {
            if (dock == null) return true;
            for (int r = 0; r < dock.Rules.Count; r++)
            {
                if (depot.Stock.Free(dock.Rules[r].Pallet) >= 1) return true;
            }

            return false;
        }

        /// <summary>Litros que el depósito no despacha en cisternas a los puestos (ver <see cref="DepotSystem.GarrisonReserve"/>).</summary>
        public static double GarrisonReserve(FleetState fleet, RouteNodeDefinition node) => DepotSystem.GarrisonReserve(fleet, node);

        /// <summary>"VEHÍCULO DE CARGA", "CISTERNA", "ESCOLTA".</summary>
        public static string KindLabel(StationKind kind)
        {
            switch (kind)
            {
                case StationKind.Tanker: return "CISTERNA";
                case StationKind.Escort: return "ESCOLTA";
                default: return "VEHÍCULO DE CARGA";
            }
        }

        private static bool AnyReady(FleetState fleet, CargoRestriction cargo, RouteNodeDefinition home)
        {
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                FleetUnit u = fleet.Units[i];
                if (u.Ready && u.StationedAt(home) && !u.Definition.Airborne && u.Definition.Cargo == cargo) return true;
            }

            return false;
        }

        private static bool AnyOwned(FleetState fleet, CargoRestriction cargo)
        {
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                if (!fleet.Units[i].Definition.Airborne && fleet.Units[i].Definition.Cargo == cargo) return true;
            }

            return false;
        }

        /// <summary>Ordena la obra del depósito de la fila.</summary>
        public static BuildDepotCommand Build(GameManager game, DepotRow row)
        {
            if (game == null || row == null || game.State != GameState.Running) return null;
            var cmd = new BuildDepotCommand(row.Id);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Despacha de Base Central al depósito un convoy de palés del muelle (tronco de transbordo).</summary>
        public static QuickConvoyCommand SupplyPallets(GameManager game, DepotRow row)
        {
            if (game == null || row == null || game.State != GameState.Running) return null;
            var cmd = new QuickConvoyCommand(row.Id, ConvoyKind.Pallets);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Despacha de Base Central al depósito una cisterna sin bajar de la reserva del parque.</summary>
        public static QuickConvoyCommand SupplyFuel(GameManager game, DepotRow row)
        {
            if (game == null || row == null || game.State != GameState.Running) return null;
            var cmd = new QuickConvoyCommand(row.Id, ConvoyKind.Fuel, ConvoyModel.ReserveOf(game));
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Destaca en el depósito la mejor unidad lista de Base Central de la clase.</summary>
        public static StationUnitCommand Station(GameManager game, DepotRow row, StationKind kind)
        {
            if (game == null || row == null || game.State != GameState.Running) return null;
            var cmd = new StationUnitCommand(row.Id, kind);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Repliega a Base Central la mejor unidad lista de la clase destacada en el depósito.</summary>
        public static WithdrawUnitCommand Withdraw(GameManager game, DepotRow row, StationKind kind)
        {
            if (game == null || row == null || game.State != GameState.Running) return null;
            var cmd = new WithdrawUnitCommand(row.Id, kind);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Despacha desde el depósito al puesto un convoy de palés con las existencias y la guarnición del depósito.</summary>
        public static QuickConvoyCommand DispatchPallets(GameManager game, DepotRow row, DepotOutpostRow outpost)
        {
            if (game == null || row == null || outpost == null || game.State != GameState.Running) return null;
            var cmd = new QuickConvoyCommand(outpost.SectorId, ConvoyKind.Pallets, 0, row.Id);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Despacha desde el depósito al puesto una cisterna sin bajar de la reserva de la guarnición.</summary>
        public static QuickConvoyCommand DispatchFuel(GameManager game, DepotRow row, DepotOutpostRow outpost)
        {
            if (game == null || row == null || outpost == null || game.State != GameState.Running) return null;
            var cmd = new QuickConvoyCommand(outpost.SectorId, ConvoyKind.Fuel, row.KeepLiters, row.Id);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>"DEPÓSITOS AVANZADOS: 1/3 OPERATIVOS (DIN) · OBRA EN DIE 45 % · 3 DESTACADOS · DIN SIN GASÓLEO".</summary>
        public static string DashboardText(GameManager game) => AddDashboardText(new TextComposer(), game).ToString();

        /// <summary>El mismo texto que <see cref="DashboardText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.90).</summary>
        public static TextComposer AddDashboardText(TextComposer into, GameManager game)
        {
            DepotState state;
            FleetState fleet;
            if (game == null || !game.Context.Services.TryGet(out state) || !state.HasDepots || !game.Context.Services.TryGet(out fleet)
                || !DepotSystem.IsUnlocked(game.Context)) return into;
            int operational = 0;
            for (int i = 0; i < state.Depots.Count; i++)
            {
                if (state.Depots[i].Operational) operational++;
            }

            into.Add("DEPÓSITOS AVANZADOS: ").Add(operational).Add('/').Add(state.Depots.Count).Add(operational == 1 ? " OPERATIVO" : " OPERATIVOS");
            int mark = into.Length;
            into.Add(" (");
            int open = into.Length;
            for (int i = 0; i < state.Depots.Count; i++)
            {
                ForwardDepot d = state.Depots[i];
                if (!d.Operational) continue;
                into.Add(into.Length > open ? ", " : string.Empty).Add(d.Callsign);
            }

            if (into.Length > open) into.Add(')');
            else into.Truncate(mark);
            for (int i = 0; i < state.Depots.Count; i++)
            {
                ForwardDepot d = state.Depots[i];
                if (d.Status == DepotStatus.Building) FleetSystem.AddPercent(into.Add(" · OBRA EN ").Add(d.Callsign).Add(' '), d.Progress);
            }

            if (fleet.StationedTotal > 0) into.Add(" · ").Add(fleet.StationedTotal).Add(fleet.StationedTotal == 1 ? " DESTACADO" : " DESTACADOS");
            for (int i = 0; i < state.Depots.Count; i++)
            {
                ForwardDepot d = state.Depots[i];
                if (!d.Operational) continue;
                if (d.DryAlerted) into.Add(" · ").Add(d.Callsign).Add(" SIN GASÓLEO");
                if (d.AmmoAlerted) into.Add(" · ").Add(d.Callsign).Add(" SIN MUNICIÓN");
            }

            return into;
        }

        public static bool DashboardAlert(GameManager game)
        {
            DepotState state;
            if (game == null || !game.Context.Services.TryGet(out state)) return false;
            for (int i = 0; i < state.Depots.Count; i++)
            {
                ForwardDepot d = state.Depots[i];
                if (d.Operational && (d.DryAlerted || d.AmmoAlerted)) return true;
            }

            return false;
        }

        private static string F0(double v) => v.ToString("0", CultureInfo.InvariantCulture);
    }
}
