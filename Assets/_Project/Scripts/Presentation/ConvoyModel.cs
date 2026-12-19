using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Fuel;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Presentation
{
    /// <summary>Puesto avanzado como destino de despacho.</summary>
    public sealed class ConvoySectorRow
    {
        public string SectorId { get; internal set; } = string.Empty;

        /// <summary>"PN · PUENTE NORTE".</summary>
        public string Name { get; internal set; } = string.Empty;

        /// <summary>"BC › DIN › PN · 18 KM · 25 MIN" o "SIN RUTA TERRESTRE".</summary>
        public string RouteText { get; internal set; } = string.Empty;

        /// <summary>"DEPÓSITO: 288 CAJAS · 1500 L" y los convoyes en camino.</summary>
        public string DepotText { get; internal set; } = string.Empty;

        public bool Reachable { get; internal set; }

        public bool CanPallets { get; internal set; }

        public bool CanFuel { get; internal set; }

        /// <summary>Motivo por el que no sale un convoy de palés (vacío si sale).</summary>
        public string PalletBlock { get; internal set; } = string.Empty;

        public string FuelBlock { get; internal set; } = string.Empty;
    }

    /// <summary>Convoy en marcha.</summary>
    public sealed class ConvoyRow
    {
        public int Number { get; internal set; }

        /// <summary>"CONVOY 3 · PN".</summary>
        public string Title { get; internal set; } = string.Empty;

        /// <summary>"EN RUTA A PN · N1 · 6/18 KM · LLEGADA EN 15 MIN".</summary>
        public string PhaseText { get; internal set; } = string.Empty;

        /// <summary>"TTE-01, LIG-02 · 12 PALÉS (3.5 T)".</summary>
        public string LoadText { get; internal set; } = string.Empty;

        /// <summary>"24 KM · 9 L".</summary>
        public string RecordText { get; internal set; } = string.Empty;

        public double Progress { get; internal set; }

        public ConvoyPhase Phase { get; internal set; }

        public bool Halted { get; internal set; }

        public bool Towing { get; internal set; }
    }

    /// <summary>
    /// Panel CENTRO DE CONVOYES de la pestaña LOGÍSTICA (0.0.28): carga de las órdenes rápidas,
    /// existencias en el muelle y gasóleo disponible; puestos avanzados con itinerario, depósito y
    /// orden de despacho de palés o de combustible (o el motivo del bloqueo); convoyes en marcha
    /// con fase, avance, llegada estimada y detenciones.
    /// </summary>
    public sealed class ConvoyModel
    {
        private readonly List<ConvoySectorRow> _sectors = new List<ConvoySectorRow>();
        private readonly List<ConvoyRow> _convoys = new List<ConvoyRow>();
        private readonly List<int> _serials = new List<int>();
        private readonly List<ConvoyLoad> _cargo = new List<ConvoyLoad>();
        private RoutePlan[] _plans = new RoutePlan[0];
        private int _planRevision = -1;
        private RouteCriterion _planCriterion;
        private int _shape = -1;

        public bool Visible { get; private set; }

        /// <summary>Convoy detenido o marchando a remolque.</summary>
        public bool Alert { get; private set; }

        /// <summary>"CENTRO DE CONVOYES: 2 EN MARCHA · 1 CARGANDO · 0 DETENIDOS · MÁXIMO 12".</summary>
        public string StatusText { get; private set; } = string.Empty;

        /// <summary>"ORDEN RÁPIDA: 12 PALÉS POR CONVOY · 2000 L POR CISTERNA".</summary>
        public string LoadText { get; private set; } = string.Empty;

        /// <summary>"EN MUELLE: 18 PALÉS · PRÓXIMO CONVOY: 12 PALÉS EN TTE-01".</summary>
        public string StockText { get; private set; } = string.Empty;

        /// <summary>"GASÓLEO DISPONIBLE PARA CISTERNAS: 1200 L (RESERVA 40 L)".</summary>
        public string FuelText { get; private set; } = string.Empty;

        public string SummaryText { get; private set; } = string.Empty;

        public int PalletsPerConvoy { get; private set; }

        public double LitersPerTanker { get; private set; }

        /// <summary>Litros que el despacho de combustible deja en Base Central (reserva del parque).</summary>
        public double KeepLiters { get; private set; }

        public IReadOnlyList<ConvoySectorRow> Sectors => _sectors;

        public IReadOnlyList<ConvoyRow> Convoys => _convoys;

        /// <summary>Cambia cuando cambia el número de filas (la vista reconstruye sus líneas).</summary>
        public int StructureRevision { get; private set; }

        public void Refresh(GameManager game)
        {
            ConvoyState state;
            FleetState fleet;
            RouteNetworkState network;
            EconomyState economy;
            if (game == null || !game.Context.Services.TryGet(out state) || !game.Context.Services.TryGet(out fleet)
                || !game.Context.Services.TryGet(out network) || !game.Context.Services.TryGet(out economy))
            {
                Visible = false;
                return;
            }

            Visible = ConvoySystem.IsUnlocked(game.Context, fleet);
            if (!Visible) return;
            DockState dock;
            game.Context.Services.TryGet(out dock);
            KeepLiters = ReserveOf(game);
            PalletsPerConvoy = state.PalletsPerConvoy;
            LitersPerTanker = state.LitersPerTanker;
            ItemCatalog items = economy.Catalog;
            Stockpile stock = economy.Base;

            // Composición de la próxima orden rápida (igual para todos los destinos).
            int pallets = ConvoyPlanner.ComposePallets(fleet, stock, dock, state.PalletsPerConvoy, _serials, _cargo);
            string palletPreview = pallets > 0 ? pallets + (pallets == 1 ? " PALÉ EN " : " PALÉS EN ") + Callsigns(fleet, _serials) : string.Empty;
            bool generalReady = AnyReady(fleet, CargoRestriction.General);
            double available = fleet.HasFuelItem ? Math.Max(0, stock.Get(fleet.FuelItem) - KeepLiters) : 0;
            double liters = fleet.HasFuelItem ? ConvoyPlanner.ComposeFuel(fleet, available, fleet.FuelItem, state.LitersPerTanker, _serials, _cargo) : 0;
            string fuelPreview = liters > 0 ? FleetSystem.L(liters) + " L EN " + Callsigns(fleet, _serials) : string.Empty;
            bool tankerReady = AnyReady(fleet, CargoRestriction.LiquidOnly);
            bool tankerOwned = AnyOwned(fleet, CargoRestriction.LiquidOnly);
            bool full = state.Convoys.Count >= ConvoyState.MaxConvoys;

            int stocked = 0;
            if (dock != null)
            {
                for (int r = 0; r < dock.Rules.Count; r++) stocked += (int)Math.Floor(stock.Get(dock.Rules[r].Pallet) + 1e-9);
            }

            LoadText = "ORDEN RÁPIDA: " + state.PalletsPerConvoy + " PALÉS POR CONVOY · " + FleetSystem.L(state.LitersPerTanker) + " L POR CISTERNA";
            StockText = "EN MUELLE: " + stocked + (stocked == 1 ? " PALÉ" : " PALÉS") + (palletPreview.Length > 0 ? " · PRÓXIMO CONVOY: " + palletPreview : string.Empty);
            FuelText = fleet.HasFuelItem
                ? "GASÓLEO PARA CISTERNAS: " + FleetSystem.L(available) + " L (RESERVA DEL PARQUE " + FleetSystem.L(KeepLiters) + " L)"
                    + (fuelPreview.Length > 0 ? " · PRÓXIMA CISTERNA: " + fuelPreview : string.Empty)
                : string.Empty;

            BindPlans(network, state);
            BindSectors(state, items, dock, fleet, full, pallets, generalReady, liters, tankerReady, tankerOwned);
            BindConvoys(state, fleet, network, items);
            int shape = _sectors.Count * 100 + _convoys.Count;
            if (shape != _shape)
            {
                _shape = shape;
                StructureRevision++;
            }

            int moving = state.Count(ConvoyPhase.Outbound) + state.Count(ConvoyPhase.Return);
            int halted = state.HaltedCount;
            bool towing = false;
            for (int i = 0; i < state.Convoys.Count; i++) towing |= state.Convoys[i].Towing;
            Alert = halted > 0 || towing;
            StatusText = "CENTRO DE CONVOYES: " + state.Convoys.Count + "/" + ConvoyState.MaxConvoys + " EN SERVICIO · " + state.Count(ConvoyPhase.Loading)
                + " CARGANDO · " + moving + " EN RUTA · " + state.Count(ConvoyPhase.Unloading) + " DESCARGANDO" + (halted > 0 ? " · " + halted + " DETENIDOS" : string.Empty);
            SummaryText = "EN CAMPAÑA: " + state.TotalDispatched + " DESPACHADOS · " + state.TotalCompleted + " DE REGRESO · " + F0(state.TotalBoxes)
                + " CAJAS Y " + F0(state.TotalLiters) + " L ENTREGADOS · " + F0(state.TotalKm) + " KM · " + F0(state.TotalFuel) + " L CONSUMIDOS EN RUTA";
        }

        private void BindPlans(RouteNetworkState network, ConvoyState state)
        {
            int n = state.Catalog.Sectors.Count;
            if (_plans.Length != n)
            {
                _plans = new RoutePlan[n];
                _planRevision = -1;
            }

            if (_planRevision == network.Revision && _planCriterion == network.Criterion) return;
            _planRevision = network.Revision;
            _planCriterion = network.Criterion;
            double speed = RouteNetworkSystem.ReferenceSpeed(network);
            for (int s = 0; s < n; s++)
            {
                RouteNodeDefinition outpost = state.Catalog.OutpostOf(state.Catalog.Sectors[s]);
                _plans[s] = outpost != null && network.HasNetwork ? RoutePlanner.Plan(network, network.Base, outpost, speed) : null;
            }
        }

        private void BindSectors(ConvoyState state, ItemCatalog items, DockState dock, FleetState fleet, bool full, int pallets, bool generalReady,
            double liters, bool tankerReady, bool tankerOwned)
        {
            int n = state.Catalog.Sectors.Count;
            while (_sectors.Count < n) _sectors.Add(new ConvoySectorRow());
            if (_sectors.Count > n) _sectors.RemoveRange(n, _sectors.Count - n);
            for (int s = 0; s < n; s++)
            {
                SectorDefinition sector = state.Catalog.Sectors[s];
                ConvoySectorRow row = _sectors[s];
                RoutePlan plan = _plans[s];
                row.SectorId = sector.Id;
                row.Name = sector.Callsign + " · " + sector.Name;
                row.Reachable = plan != null && plan.Reachable;
                row.RouteText = row.Reachable
                    ? plan.Path + " · " + F0(plan.DistanceKm) + " KM · " + FleetSystem.Hours(plan.Hours * 60) + " DE MARCHA"
                    : "SIN RUTA TERRESTRE DESDE BASE CENTRAL";
                row.DepotText = DepotOf(state, items, dock, fleet, sector);
                string common = full ? "DEMASIADOS CONVOYES EN MARCHA" : !row.Reachable ? "SIN RUTA TERRESTRE" : string.Empty;
                row.PalletBlock = common.Length > 0 ? common : !generalReady ? "SIN VEHÍCULOS DE CARGA LISTOS" : pallets <= 0 ? "SIN PALÉS EN EL MUELLE" : string.Empty;
                row.FuelBlock = !fleet.HasFuelItem ? "SIN COMBUSTIBLE EN CATÁLOGO"
                    : common.Length > 0 ? common
                    : !tankerOwned ? "SIN CISTERNAS EN EL PARQUE"
                    : !tankerReady ? "SIN CISTERNAS LISTAS"
                    : liters <= 0 ? "GASÓLEO POR DEBAJO DE LA RESERVA" : string.Empty;
                row.CanPallets = row.PalletBlock.Length == 0;
                row.CanFuel = row.FuelBlock.Length == 0;
            }
        }

        private static string DepotOf(ConvoyState state, ItemCatalog items, DockState dock, FleetState fleet, SectorDefinition sector)
        {
            Stockpile depot = state.Depot(sector);
            var sb = new StringBuilder("DEPÓSITO: ");
            double boxes = 0;
            if (depot != null && dock != null)
            {
                for (int r = 0; r < dock.Rules.Count; r++) boxes += depot.Get(dock.Rules[r].Box);
            }

            sb.Append(F0(boxes)).Append(" CAJAS");
            if (depot != null && fleet.HasFuelItem) sb.Append(" · ").Append(FleetSystem.L(depot.Get(fleet.FuelItem))).Append(" L");
            int coming = 0;
            for (int i = 0; i < state.Convoys.Count; i++)
            {
                Convoy c = state.Convoys[i];
                if (c.Sector == sector && (c.Phase == ConvoyPhase.Loading || c.Phase == ConvoyPhase.Outbound || c.Phase == ConvoyPhase.Unloading)) coming++;
            }

            if (coming > 0) sb.Append(" · ").Append(coming).Append(coming == 1 ? " CONVOY EN CAMINO" : " CONVOYES EN CAMINO");
            return sb.ToString();
        }

        private void BindConvoys(ConvoyState state, FleetState fleet, RouteNetworkState network, ItemCatalog items)
        {
            int n = state.Convoys.Count;
            while (_convoys.Count < n) _convoys.Add(new ConvoyRow());
            if (_convoys.Count > n) _convoys.RemoveRange(n, _convoys.Count - n);
            for (int i = 0; i < n; i++)
            {
                Convoy c = state.Convoys[i];
                ConvoyRow row = _convoys[i];
                row.Number = c.Number;
                row.Title = c.Label + " · " + c.Sector.Callsign;
                row.Phase = c.Phase;
                row.Halted = c.Halt != ConvoyHalt.None;
                row.Towing = c.Towing;
                row.Progress = ConvoySystem.Progress(c);
                row.PhaseText = PhaseOf(network, c);
                row.LoadText = ConvoySystem.UnitsText(fleet, c) + " · " + ConvoySystem.CargoText(items, c);
                row.RecordText = F0(c.Km) + " KM · " + FleetSystem.L(c.Fuel) + " L · " + FleetSystem.Hours(state.Minute - c.Dispatched) + " DESDE EL DESPACHO";
            }
        }

        /// <summary>Texto de fase de un convoy con su llegada estimada o el motivo de la detención.</summary>
        public static string PhaseOf(RouteNetworkState network, Convoy c)
        {
            string eta = FleetSystem.Hours(ConvoySystem.EtaMinutes(network, c));
            string to = c.Destination(network.Base).Callsign;
            switch (c.Phase)
            {
                case ConvoyPhase.Loading:
                    return "CARGANDO EN EL MUELLE · SALIDA EN " + eta;
                case ConvoyPhase.Unloading:
                    return "DESCARGANDO EN " + c.Outpost.Callsign + " · " + eta;
            }

            string verb = c.Phase == ConvoyPhase.Return ? "REGRESO A " : "EN RUTA A ";
            if (c.Halt == ConvoyHalt.NoRoute) return "RETENIDO EN " + c.At.Callsign + ": SIN RUTA HASTA " + to;
            if (c.Halt == ConvoyHalt.LegBlocked && c.Leg != null) return "DETENIDO EN " + c.Leg.Definition.Name + ": VÍA CORTADA";
            var sb = new StringBuilder(verb).Append(to);
            if (c.Leg != null)
            {
                sb.Append(" · ").Append(c.Leg.Definition.Name).Append(' ').Append(F0(c.LegKm)).Append('/').Append(F0(c.Leg.Definition.DistanceKm)).Append(" KM");
            }

            sb.Append(" · LLEGADA EN ").Append(eta);
            if (c.Towing) sb.Append(" · A REMOLQUE");
            return sb.ToString();
        }

        /// <summary>Litros que deja la orden rápida de combustible: la reserva del parque del departamento de combustibles.</summary>
        public static double ReserveOf(GameManager game)
        {
            FuelState fuel;
            return game != null && game.Context.Services.TryGet(out fuel) ? Math.Max(0, fuel.FleetReserve) : 0;
        }

        private static bool AnyReady(FleetState fleet, CargoRestriction cargo)
        {
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                FleetUnit u = fleet.Units[i];
                if (u.Ready && !u.Definition.Airborne && u.Definition.Cargo == cargo) return true;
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

        private static string Callsigns(FleetState fleet, List<int> serials)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < serials.Count; i++)
            {
                FleetUnit u = fleet.Unit(serials[i]);
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(u != null ? u.Callsign : "#" + serials[i]);
            }

            return sb.ToString();
        }

        /// <summary>Despacha un convoy de palés al puesto de la fila.</summary>
        public static QuickConvoyCommand DispatchPallets(GameManager game, ConvoySectorRow sector)
        {
            if (game == null || sector == null || game.State != GameState.Running) return null;
            var cmd = new QuickConvoyCommand(sector.SectorId, ConvoyKind.Pallets);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Despacha una cisterna al puesto de la fila sin bajar de la reserva del parque.</summary>
        public static QuickConvoyCommand DispatchFuel(GameManager game, ConvoySectorRow sector)
        {
            if (game == null || sector == null || game.State != GameState.Running) return null;
            var cmd = new QuickConvoyCommand(sector.SectorId, ConvoyKind.Fuel, ReserveOf(game));
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Ajusta la carga de las órdenes rápidas: ±<paramref name="pallets"/> palés y ±<paramref name="steps"/> pasos de 500 L.</summary>
        public static SetConvoyLoadCommand StepLoad(GameManager game, ConvoyModel model, int pallets, int steps)
        {
            if (game == null || model == null || game.State != GameState.Running) return null;
            var cmd = new SetConvoyLoadCommand(model.PalletsPerConvoy + pallets, model.LitersPerTanker + steps * ConvoyState.LitersStep);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>"CONVOYES: 2 EN SERVICIO · 1 DETENIDO · 576 CAJAS ENTREGADAS".</summary>
        public static string DashboardText(GameManager game)
        {
            ConvoyState state;
            FleetState fleet;
            if (game == null || !game.Context.Services.TryGet(out state) || !game.Context.Services.TryGet(out fleet) || !ConvoySystem.IsUnlocked(game.Context, fleet))
            {
                return string.Empty;
            }

            if (state.Convoys.Count == 0 && state.TotalDispatched == 0) return string.Empty;
            var sb = new StringBuilder("CONVOYES: ").Append(state.Convoys.Count).Append(" EN SERVICIO");
            int halted = state.HaltedCount;
            if (halted > 0) sb.Append(" · ").Append(halted).Append(halted == 1 ? " DETENIDO" : " DETENIDOS");
            sb.Append(" · ").Append(F0(state.TotalBoxes)).Append(" CAJAS Y ").Append(F0(state.TotalLiters)).Append(" L ENTREGADOS");
            return sb.ToString();
        }

        public static bool DashboardAlert(GameManager game)
        {
            ConvoyState state;
            if (game == null || !game.Context.Services.TryGet(out state)) return false;
            if (state.HaltedCount > 0) return true;
            for (int i = 0; i < state.Convoys.Count; i++)
            {
                if (state.Convoys[i].Towing) return true;
            }

            return false;
        }

        private static string F0(double v) => Math.Max(0, v).ToString("0", CultureInfo.InvariantCulture);
    }
}
