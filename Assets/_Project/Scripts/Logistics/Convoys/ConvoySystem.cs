using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Depots;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Logistics.Convoys
{
    /// <summary>
    /// Centro de convoyes (0.0.28). Con el centro de control de rutas constituido y la dotación del
    /// parque móvil recibida, cada minuto de campaña mueve los convoyes en marcha:
    /// <list type="number">
    /// <item>formación y carga en el muelle de Base Central (10 min más 2 min por palé o el trasiego de las cisternas);</item>
    /// <item>marcha tramo a tramo por el itinerario del centro de control de rutas a la velocidad del
    /// vehículo más lento según el firme y el estado de cada tramo; en cada nodo comprueba el tramo
    /// siguiente y reitinera si está cortado; si el tramo que recorre se corta, se detiene hasta el despeje;</item>
    /// <item>cada vehículo quema gasóleo de su depósito según el recorrido y la carga (70 % en vacío) y
    /// se desgasta según el firme; el que agota el depósito sigue a remolque y el convoy marcha a la mitad;</item>
    /// <item>en el puesto avanzado descarga: despaletiza las cajas al depósito del puesto, trasiega el
    /// combustible y carga de vuelta los palés vacíos y lo que no cupo;</item>
    /// <item>de regreso en Base Central entrega la carga de vuelta y devuelve las unidades al parque para repostar.</item>
    /// <item>riesgo en ruta (0.0.30): emboscadas y averías mientras marcha (ver ConvoySystem.Hazards.cs).</item>
    /// <item>depósitos avanzados (0.0.32): un convoy sale de Base Central o de un depósito avanzado y
    /// regresa a su origen; hacia un depósito o Base Central almacena la carga sin desembalar
    /// (transbordo) y el tronco recoge los palés vacíos del depósito; un convoy de traslado deja
    /// sus unidades destacadas en el destino y no regresa.</item>
    /// </list>
    /// </summary>
    public sealed partial class ConvoySystem : SimulationSystemBase
    {
        public const string SystemId = "log.convoys";

        private ConvoyState _state;
        private FleetState _fleet;
        private RouteNetworkState _network;
        private Radio.TransitRadioState _radio;
        private EconomyState _economy;
        private DockState _dock;
        private DepotState _depots;
        private int _networkRevision = -1;
        private readonly List<Convoy> _active = new List<Convoy>(ConvoyState.MaxConvoys);

        public override string Id => SystemId;

        public override string DisplayName => "CENTRO DE CONVOYES";

        public override SimulationPhase Phase => SimulationPhase.Logistics;

        public override int Order => 6;

        protected override string Callsign => ConvoyState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<ConvoyState>();
            _fleet = Context.Services.Get<FleetState>();
            _network = Context.Services.Get<RouteNetworkState>();
            _economy = Context.Services.Get<EconomyState>();
            Context.Services.TryGet(out _dock);
            Context.Services.TryGet(out _depots);
            Context.Services.TryGet(out _radio);
        }

        /// <summary>Despacho de convoyes disponible: red de rutas en servicio y dotación del parque recibida.</summary>
        public static bool IsUnlocked(SimulationContext context, FleetState fleet)
        {
            RouteNetworkState network;
            return fleet != null && fleet.Issued && RouteNetworkSystem.IsUnlocked(context) && context.Services.TryGet(out network) && network.HasNetwork;
        }

        public override void Tick(in TickContext tick)
        {
            if (!_network.HasNetwork) return;
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!IsUnlocked(Context, _fleet)) return;
            _state.Minute++;
            bool networkChanged = _networkRevision != _network.Revision;
            _networkRevision = _network.Revision;
            Traffic();
            if (_state.Convoys.Count == 0) return;
            _active.Clear();
            for (int i = 0; i < _state.Convoys.Count; i++) _active.Add(_state.Convoys[i]);
            double fuelFactor = Math.Max(0, Context.Modifiers.Factor(StatKeys.LogisticsFuelUse));
            _wearFactor = Math.Max(0, Context.Modifiers.Factor(StatKeys.FleetWear));
            _breakdownFactor = Math.Max(0, Context.Modifiers.Factor(StatKeys.LogisticsBreakdown));
            _fireFactor = Math.Max(0, Context.Modifiers.Factor(StatKeys.EscortFirepower));
            for (int i = 0; i < _active.Count; i++) Step(_active[i], networkChanged, fuelFactor);

            // Recuento al cerrar el minuto: lo que muestra el plano y lo que se guarda es la posición real tras el avance.
            Traffic();
        }

        /// <summary>
        /// Tráfico por ruta (0.0.81): convoyes en marcha con tramo asignado, en ambos sentidos. El recuento al empezar el
        /// minuto rige la congestión de todo el minuto, sea cual sea el orden en que avanzan los convoyes; el del cierre
        /// deja la cifra que muestra el plano.
        /// </summary>
        private void Traffic()
        {
            IReadOnlyList<RouteEdgeState> edges = _network.Edges;
            for (int i = 0; i < edges.Count; i++) edges[i].Traffic = 0;
            for (int i = 0; i < _state.Convoys.Count; i++)
            {
                Convoy c = _state.Convoys[i];
                if (c.Leg == null || c.Phase == ConvoyPhase.Loading || c.Phase == ConvoyPhase.Unloading) continue;
                c.Leg.Traffic++;
            }
        }

        private void Step(Convoy c, bool networkChanged, double fuelFactor)
        {
            switch (c.Phase)
            {
                case ConvoyPhase.Loading:
                    c.PhaseMinutes = Math.Max(0, c.PhaseMinutes - 1);
                    if (c.PhaseMinutes <= 1e-9) Depart(c, ConvoyPhase.Outbound);
                    break;
                case ConvoyPhase.Unloading:
                    c.PhaseMinutes = Math.Max(0, c.PhaseMinutes - 1);
                    if (c.PhaseMinutes <= 1e-9)
                    {
                        if (c.Relocate)
                        {
                            Settle(c);
                            break;
                        }

                        if (c.Transfer) Transfer(c);
                        else Deliver(c);
                        Depart(c, ConvoyPhase.Return);
                    }

                    break;
                default:
                    Move(c, networkChanged, fuelFactor);
                    break;
            }
        }

        /// <summary>Sale del origen o del destino hacia el nodo de la fase por el itinerario vigente.</summary>
        private void Depart(Convoy c, ConvoyPhase phase)
        {
            c.Phase = phase;
            c.PhaseMinutes = 0;
            c.At = phase == ConvoyPhase.Return ? c.Target : c.Origin;
            c.Leg = null;
            c.LegKm = 0;
            c.Path.Clear();
            RouteNodeDefinition to = c.Destination;
            RoutePlan plan = RoutePlanner.Plan(_network, c.At, to, c.SpeedKmh);
            _state.Touch();
            if (!plan.Reachable)
            {
                c.Halt = ConvoyHalt.NoRoute;
                Report(LogChannel.Logistics, Precedence.Priority, c.Label + " RETENIDO EN " + c.At.Name + ": SIN RUTA TRANSITABLE HASTA " + to.Name
                    + ". ESPERA A LA APERTURA DE UNA VÍA");
                return;
            }

            c.Halt = ConvoyHalt.None;
            for (int i = 0; i < plan.Legs.Count; i++) c.Path.Add(plan.Legs[i]);
            Report(LogChannel.Logistics, Precedence.Routine, c.Label + (phase == ConvoyPhase.Return ? " INICIA EL REGRESO DESDE " : " SALE DE ") + c.At.Name
                + " HACIA " + to.Name + " POR " + plan.Path + ": " + Km(plan.DistanceKm) + " KM, LLEGADA ESTIMADA EN " + FleetSystem.Hours(EtaMinutes(_network, c)));
        }

        private void Move(Convoy c, bool networkChanged, double fuelFactor)
        {
            if (Hold(c)) return;
            RouteNodeDefinition destination = c.Destination;
            double budget = 1;
            int guard = 0;
            while (budget > 1e-9 && guard++ < 64)
            {
                if (c.Leg == null)
                {
                    if (c.At == destination)
                    {
                        Arrive(c);
                        return;
                    }

                    if (!NextLeg(c, destination, networkChanged)) return;
                }

                RouteEdgeState leg = c.Leg;
                if (leg.Status == RouteStatus.Blocked)
                {
                    if (c.Halt != ConvoyHalt.LegBlocked)
                    {
                        c.Halt = ConvoyHalt.LegBlocked;
                        _state.Touch();
                        Report(LogChannel.Logistics, Precedence.Priority, c.Label + " DETENIDO EN " + leg.Definition.Name + " A " + Km(c.LegKm) + " KM DE "
                            + c.At.Callsign + ": VÍA CORTADA. ESPERA AL DESPEJE DE LOS ZAPADORES");
                    }

                    return;
                }

                if (c.Halt == ConvoyHalt.LegBlocked)
                {
                    c.Halt = ConvoyHalt.None;
                    _state.Touch();
                    Report(LogChannel.Logistics, Precedence.Routine, c.Label + " REANUDA LA MARCHA POR " + leg.Definition.Name + " TRAS EL DESPEJE");
                }

                double kmh = _network.SpeedOn(leg, c.SpeedKmh) * (c.Towing ? ConvoyState.TowSpeed : 1);
                if (kmh <= 1e-9) return;
                double left = Math.Max(0, leg.Definition.DistanceKm - c.LegKm);
                double km = Math.Min(left, kmh * budget / 60);
                Advance(c, leg, km, fuelFactor);
                budget -= km / kmh * 60;
                c.LegKm += km;
                bool stopped = Hazards(c, leg, km);
                if (c.LegKm + 1e-9 < leg.Definition.DistanceKm) return;
                c.At = leg.Definition.Other(c.At);
                c.Leg = null;
                c.LegKm = 0;
                _state.Touch();
                if (stopped) return;
            }

            if (c.Leg == null && c.At == destination) Arrive(c);
        }

        /// <summary>Toma el siguiente tramo del itinerario; reitinera si falta o está cortado.</summary>
        private bool NextLeg(Convoy c, RouteNodeDefinition destination, bool networkChanged)
        {
            RouteEdgeState next = c.Path.Count > 0 ? c.Path[0] : null;
            bool valid = next != null && next.Passable && next.Definition.Touches(c.At);
            if (!valid)
            {
                if (c.Halt == ConvoyHalt.NoRoute && !networkChanged) return false;
                RoutePlan plan = RoutePlanner.Plan(_network, c.At, destination, c.SpeedKmh);
                c.Path.Clear();
                if (!plan.Reachable)
                {
                    if (c.Halt != ConvoyHalt.NoRoute)
                    {
                        c.Halt = ConvoyHalt.NoRoute;
                        _state.Touch();
                        Report(LogChannel.Logistics, Precedence.Priority, c.Label + " RETENIDO EN " + c.At.Name + ": SIN RUTA TRANSITABLE HASTA "
                            + destination.Name + ". ESPERA A LA APERTURA DE UNA VÍA");
                    }

                    return false;
                }

                for (int i = 0; i < plan.Legs.Count; i++) c.Path.Add(plan.Legs[i]);
                bool resumed = c.Halt == ConvoyHalt.NoRoute;
                c.Halt = ConvoyHalt.None;
                _state.Touch();
                Report(LogChannel.Logistics, resumed ? Precedence.Routine : Precedence.Priority, c.Label + (resumed ? " REANUDA LA MARCHA" : " CAMBIA DE ITINERARIO")
                    + " EN " + c.At.Callsign + " POR " + plan.Path + ": " + Km(plan.DistanceKm) + " KM HASTA " + destination.Callsign);
                next = c.Path[0];
            }

            c.Path.RemoveAt(0);
            c.Leg = next;
            c.LegKm = 0;
            return true;
        }

        /// <summary>Kilómetros recorridos por todas las unidades: cuentakilómetros, desgaste y gasóleo.</summary>
        private void Advance(Convoy c, RouteEdgeState leg, double km, double fuelFactor)
        {
            if (km <= 0) return;
            double wear = RoadClasses.WearFactor(leg.Road) * _wearFactor;
            double burned = 0;
            for (int k = 0; k < c.Serials.Length; k++)
            {
                FleetUnit unit = _fleet.Unit(c.Serials[k]);
                if (unit == null) continue;
                _fleet.Drive(unit, km, wear);
                VehicleDefinition def = unit.Definition;
                double load = LoadFraction(def, c.UnitLoadKg[k]);
                double liters = km * def.FuelPer100Km / 100 * (ConvoyState.EmptyFuelFactor + (1 - ConvoyState.EmptyFuelFactor) * load) * fuelFactor * unit.FuelFactor;
                double used = _fleet.Burn(unit, liters);
                burned += used;
                if (used + 1e-9 < liters && !c.Towing)
                {
                    c.Towing = true;
                    _state.Touch();
                    Report(LogChannel.Logistics, Precedence.Priority, c.Label + ": " + unit.Callsign + " SIN COMBUSTIBLE EN " + leg.Definition.Name
                        + ". CONTINÚA A REMOLQUE, MARCHA DEL CONVOY REDUCIDA A LA MITAD");
                }
            }

            c.Km += km;
            c.Fuel += burned;
            _state.TotalKm += km;
            _state.TotalFuel += burned;
            Context.Counters.Add(LogisticsCounters.ConvoyKm, km);
            if (burned > 0) Context.Counters.Add(LogisticsCounters.ConvoyFuel, burned);
        }

        private void Arrive(Convoy c)
        {
            c.Path.Clear();
            c.Halt = ConvoyHalt.None;
            _state.Touch();
            if (c.Phase == ConvoyPhase.Return)
            {
                Complete(c);
                return;
            }

            c.Phase = ConvoyPhase.Unloading;
            c.Arrived = _state.Minute;
            c.OutboundKm = c.Km;
            c.PhaseMinutes = c.HandlingMinutes;
            Report(LogChannel.Logistics, Precedence.Routine, c.Label + " EN " + PlaceName(c.Target) + " (" + c.Target.Callsign + ") TRAS "
                + FleetSystem.Hours(_state.Minute - c.Dispatched) + " Y " + Km(c.Km) + " KM. " + (c.Relocate ? "RELEVO DE UNIDADES EN " : "DESCARGA EN ")
                + FleetSystem.Hours(c.PhaseMinutes));
        }

        /// <summary>Descarga en el puesto: cajas despaletizadas y combustible al depósito; vuelven los palés vacíos y lo que no cupo.</summary>
        private void Deliver(Convoy c)
        {
            Stockpile depot = _state.Depot(c.Sector);
            // Puesto perdido con la caída del sector (0.0.46): no hay dónde descargar y toda la carga vuelve.
            ISectorSupply supply;
            bool lost = c.Sector != null && Context.Services.TryGet(out supply) && supply.IsAbandoned(c.Sector);
            if (lost) depot = null;
            GameCatalog catalog = _state.Catalog;
            ItemCatalog items = catalog.Items;
            c.Backload.Clear();
            double boxes = 0;
            double palletBoxes = 0;
            double pallets = 0;
            double liters = 0;
            double parts = 0;
            var returned = new StringBuilder();
            var other = new StringBuilder();
            for (int i = 0; i < c.Cargo.Count; i++)
            {
                ConvoyLoad line = c.Cargo[i];
                PalletRule rule = ConvoyPlanner.RuleOf(_dock, line.Item);
                if (rule != null && depot != null && rule.BoxesPerPallet > 0)
                {
                    double room = Math.Max(0, depot.Capacity(rule.Box) - depot.Get(rule.Box));
                    double unload = Math.Min(line.Amount, Math.Floor(room / rule.BoxesPerPallet + 1e-9));
                    if (unload > 0)
                    {
                        double added = depot.Add(rule.Box, unload * rule.BoxesPerPallet);
                        boxes += added;
                        palletBoxes += added;
                        pallets += unload;
                        _state.Custody.Deliver(line.Item, unload);
                        if (_dock.HasFrames)
                        {
                            AddLoad(c.Backload, _dock.EmptyPallet, unload);
                            _state.Custody.Pick(_dock.EmptyPallet, unload);
                        }
                    }

                    double back = line.Amount - unload;
                    if (back > 1e-9)
                    {
                        AddLoad(c.Backload, line.Item, back);
                        Append(returned, ConvoyPlanner.AmountText(catalog, line.Item, back));
                    }

                    continue;
                }

                CargoDefinition packing = catalog.CargoOf(line.Item);
                double put = 0;
                if (depot != null)
                {
                    double space = Math.Max(0, depot.Capacity(line.Item) - depot.Get(line.Item));
                    put = Math.Min(line.Amount, space);
                    if (packing == null || packing.Discrete) put = Math.Floor(put + 1e-9);
                    put = put > 0 ? depot.Add(line.Item, put) : 0;
                }

                if (put > 0) _state.Custody.Deliver(line.Item, put);
                if (put > 1e-9)
                {
                    ItemDefinition def = items[line.Item];
                    if (packing != null && packing.Liquid) liters += put;
                    else if (def.Category == ItemCategory.Supply) boxes += put;
                    else if (def.Category == ItemCategory.Parts) parts += put;
                    if (packing == null || !packing.Liquid) Append(other, ConvoyPlanner.AmountText(catalog, line.Item, put));
                }

                if (line.Amount - put > 1e-6)
                {
                    AddLoad(c.Backload, line.Item, line.Amount - put);
                    Append(returned, ConvoyPlanner.AmountText(catalog, line.Item, line.Amount - put));
                }
            }

            c.DeliveredBoxes = boxes;
            c.DeliveredFuel = liters;
            c.DeliveredParts = parts;
            double backMass = MassOf(items, c.Backload);
            double deliveredKg = Math.Max(0, MassOf(items, c.Cargo) - backMass);
            _state.TotalBoxes += boxes;
            _state.TotalLiters += liters;
            _state.TotalPallets += pallets;
            _state.TotalParts += parts;
            _state.TotalKg += deliveredKg;
            if (boxes > 0) Context.Counters.Add(LogisticsCounters.DeliveredBoxes, boxes);
            if (liters > 0) Context.Counters.Add(LogisticsCounters.DeliveredFuel, liters);
            if (pallets > 0) Context.Counters.Add(LogisticsCounters.DeliveredPallets, pallets);
            if (parts > 0) Context.Counters.Add(LogisticsCounters.DeliveredParts, parts);
            if (deliveredKg > 0) Context.Counters.Add(LogisticsCounters.DeliveredKg, deliveredKg);

            // Vuelve lo no entregado, los palés vacíos y la tara de los bidones.
            double ratio = c.MassKg > 1e-9 ? Math.Max(0, Math.Min(1, (backMass + c.TareKg) / c.MassKg)) : 0;
            for (int k = 0; k < c.UnitLoadKg.Length; k++) c.UnitLoadKg[k] *= ratio;
            _state.Touch();
            var sb = new StringBuilder(c.Label).Append(" DESCARGA EN ").Append(c.Target.Name).Append(": ");
            bool any = false;
            if (palletBoxes > 0)
            {
                sb.Append(Count(palletBoxes)).Append(" CAJAS (").Append(Count(pallets)).Append(pallets == 1 ? " PALÉ)" : " PALÉS)");
                any = true;
            }

            if (other.Length > 0)
            {
                if (any) sb.Append(", ");
                sb.Append(other);
                any = true;
            }

            if (liters > 0)
            {
                if (any) sb.Append(", ");
                sb.Append(FleetSystem.L(liters)).Append(" L DE COMBUSTIBLE");
                any = true;
            }

            if (!any) sb.Append(lost ? "SECTOR CAÍDO, PUESTO ABANDONADO. NADA ENTREGADO" : "NADA ENTREGADO");
            double frames = _dock != null && _dock.HasFrames ? Amount(c.Backload, _dock.EmptyPallet) : 0;
            bool cans = c.TareKg > 1e-9;
            if (frames > 0 || cans)
            {
                sb.Append(". CARGA DE VUELTA: ");
                if (frames > 0) sb.Append(Count(frames)).Append(frames == 1 ? " PALÉ VACÍO" : " PALÉS VACÍOS");
                if (cans) sb.Append(frames > 0 ? ", " : string.Empty).Append("BIDONES VACÍOS");
            }

            bool full = returned.Length > 0;
            if (full) sb.Append(". DEPÓSITO DEL PUESTO LLENO, REGRESA SIN DESCARGAR: ").Append(returned);
            Report(LogChannel.Logistics, full ? Precedence.Priority : Precedence.Routine, sb.ToString());
        }

        /// <summary>
        /// Transbordo (0.0.32): en un depósito avanzado o en Base Central la carga se almacena sin
        /// desembalar (palés, cajas, repuestos y gasóleo) hasta la capacidad; lo que no cabe vuelve.
        /// Un tronco de Base Central recoge en el depósito los palés vacíos para el muelle, hasta
        /// <see cref="ConvoyState.FramesPerPosition"/> por posición de carga de sus vehículos.
        /// </summary>
        private void Transfer(Convoy c)
        {
            Stockpile stock = StockAt(c.Target);
            GameCatalog catalog = _state.Catalog;
            ItemCatalog items = catalog.Items;
            c.Backload.Clear();
            double pallets = 0;
            double boxes = 0;
            double liters = 0;
            double parts = 0;
            var stored = new StringBuilder();
            var returned = new StringBuilder();
            for (int i = 0; i < c.Cargo.Count; i++)
            {
                ConvoyLoad line = c.Cargo[i];
                CargoDefinition packing = catalog.CargoOf(line.Item);
                double put = 0;
                if (stock != null)
                {
                    put = Math.Min(line.Amount, Math.Max(0, stock.Capacity(line.Item) - stock.Get(line.Item)));
                    if (packing == null || packing.Discrete) put = Math.Floor(put + 1e-9);
                    put = put > 0 ? stock.Add(line.Item, put) : 0;
                }

                if (put > 0) _state.Custody.Deliver(line.Item, put);
                if (put > 1e-9)
                {
                    ItemDefinition def = items[line.Item];
                    if (def.Category == ItemCategory.Cargo) pallets += put;
                    else if (packing != null && packing.Liquid) liters += put;
                    else if (def.Category == ItemCategory.Supply) boxes += put;
                    else if (def.Category == ItemCategory.Parts) parts += put;
                    Append(stored, ConvoyPlanner.AmountText(catalog, line.Item, put));
                }

                if (line.Amount - put > 1e-6)
                {
                    AddLoad(c.Backload, line.Item, line.Amount - put);
                    Append(returned, ConvoyPlanner.AmountText(catalog, line.Item, line.Amount - put));
                }
            }

            c.DeliveredPallets = pallets;
            c.DeliveredBoxes = boxes;
            c.DeliveredFuel = liters;
            c.DeliveredParts = parts;
            double storedKg = Math.Max(0, MassOf(items, c.Cargo) - MassOf(items, c.Backload));
            ForwardDepot depot = _depots != null ? _depots.At(c.Target) : null;
            if (depot != null)
            {
                depot.ReceivedKg += storedKg;
                depot.ConvoysIn++;
                _depots.Touch();
                if (storedKg > 0) Context.Counters.Add(LogisticsCounters.DepotReceivedKg, storedKg);
            }

            double frames = 0;
            if (depot != null && stock != null && _dock != null && _dock.HasFrames && c.Origin.Kind == RouteNodeKind.Base)
            {
                int slots = 0;
                for (int k = 0; k < c.Serials.Length; k++)
                {
                    FleetUnit unit = _fleet.Unit(c.Serials[k]);
                    if (unit != null && ConvoyPlanner.CarriesPacked(unit.Definition)) slots += unit.Definition.CargoSlots;
                }

                frames = Math.Min(Math.Floor(slots * ConvoyState.FramesPerPosition), Math.Floor(stock.Get(_dock.EmptyPallet) + 1e-9));
                if (frames > 0)
                {
                    frames = stock.Remove(_dock.EmptyPallet, frames);
                    AddLoad(c.Backload, _dock.EmptyPallet, frames);
                    _state.Custody.Pick(_dock.EmptyPallet, frames);
                }
            }

            double ratio = c.MassKg > 1e-9 ? Math.Max(0, Math.Min(1, (MassOf(items, c.Backload) + c.TareKg) / c.MassKg)) : 0;
            for (int k = 0; k < c.UnitLoadKg.Length; k++) c.UnitLoadKg[k] *= ratio;
            _state.Touch();
            var sb = new StringBuilder(c.Label).Append(" TRANSBORDA EN ").Append(PlaceName(c.Target)).Append(": ");
            sb.Append(stored.Length > 0 ? stored.ToString() : "NADA ALMACENADO");
            bool cans = c.TareKg > 1e-9;
            if (frames > 0 || cans)
            {
                sb.Append(". CARGA DE VUELTA: ");
                if (frames > 0) sb.Append(Count(frames)).Append(frames == 1 ? " PALÉ VACÍO" : " PALÉS VACÍOS");
                if (cans) sb.Append(frames > 0 ? ", " : string.Empty).Append("BIDONES VACÍOS");
            }

            bool full = returned.Length > 0;
            if (full) sb.Append(". DEPÓSITO LLENO, REGRESA SIN DESCARGAR: ").Append(returned);
            Report(LogChannel.Logistics, full ? Precedence.Priority : Precedence.Routine, sb.ToString());
        }

        /// <summary>
        /// Traslado (0.0.32): las unidades quedan con su parque en el destino (destacadas en el
        /// depósito avanzado o replegadas en Base Central) y el convoy se cierra sin regresar.
        /// </summary>
        private void Settle(Convoy c)
        {
            bool withdraw = c.Target.Kind == RouteNodeKind.Base;
            var units = new StringBuilder();
            int moved = 0;
            for (int k = 0; k < c.Serials.Length; k++)
            {
                FleetUnit unit = _fleet.Unit(c.Serials[k]);
                if (unit == null) continue;
                _fleet.Station(unit, c.Target);
                _fleet.Release(unit, true);
                Append(units, unit.Callsign);
                moved++;
            }

            _state.Close(c);
            Context.Counters.Increment(LogisticsCounters.ConvoysCompleted);
            if (moved > 0) Context.Counters.Add(withdraw ? LogisticsCounters.UnitsWithdrawn : LogisticsCounters.UnitsStationed, moved);
            var sb = new StringBuilder(c.Label).Append(" CUMPLE EL TRASLADO TRAS ").Append(FleetSystem.Hours(_state.Minute - c.Dispatched)).Append(" Y ")
                .Append(Km(c.Km)).Append(" KM: ").Append(units.Length > 0 ? units.ToString() : "SIN UNIDADES");
            if (withdraw)
            {
                sb.Append(moved == 1 ? " REPLEGADO EN BASE CENTRAL" : " REPLEGADOS EN BASE CENTRAL");
            }
            else
            {
                ForwardDepot depot = _depots != null ? _depots.At(c.Target) : null;
                sb.Append(moved == 1 ? " DESTACADO EN " : " DESTACADOS EN ").Append(PlaceName(c.Target)).Append(" (").Append(c.Target.Callsign).Append(')');
                if (depot != null) sb.Append(". GUARNICIÓN ").Append(_fleet.StationedCount(c.Target)).Append('/').Append(depot.Definition.Garrison);
            }

            sb.Append(". REPOSTAN EN SU NUEVO PARQUE");
            string incidents = IncidentsText(c);
            if (incidents.Length > 0) sb.Append(". INCIDENCIAS EN RUTA: ").Append(incidents);
            Report(LogChannel.Logistics, c.Ambushes > 0 || c.Breakdowns > 0 ? Precedence.Priority : Precedence.Routine, sb.ToString());
        }

        /// <summary>Existencias del nudo: Base Central o un depósito avanzado operativo (null otro).</summary>
        private Stockpile StockAt(RouteNodeDefinition node)
        {
            if (_depots != null) return _depots.StockAt(node);
            return node == null || node.Kind == RouteNodeKind.Base ? _economy.Base : null;
        }

        private string PlaceName(RouteNodeDefinition node) => _depots != null ? _depots.PlaceName(node) : node.Name;

        /// <summary>De regreso en su origen: entrega la carga de vuelta, devuelve las unidades a su parque y cierra el convoy.</summary>
        private void Complete(Convoy c)
        {
            Stockpile stock = StockAt(c.Origin) ?? _economy.Base;
            ItemCatalog items = _economy.Catalog;
            var lost = new StringBuilder();
            for (int i = 0; i < c.Backload.Count; i++)
            {
                ConvoyLoad line = c.Backload[i];
                double accepted = stock.Add(line.Item, line.Amount);
                _state.Custody.Return(line.Item, accepted);
                _state.Custody.Discard(line.Item, line.Amount - accepted);
                if (line.Amount - accepted > 1e-6) Append(lost, Count(line.Amount - accepted) + " " + items[line.Item].Unit + " DE " + items[line.Item].Name);
            }

            c.Backload.Clear();
            int towed = 0;
            for (int k = 0; k < c.Serials.Length; k++)
            {
                FleetUnit unit = _fleet.Unit(c.Serials[k]);
                if (unit == null) continue;
                if (unit.Fuel <= 1e-9 || unit.Unserviceable) towed++;
                _fleet.Release(unit, true);
            }

            _state.Close(c);
            Context.Counters.Increment(LogisticsCounters.ConvoysCompleted);
            bool home = c.Origin.Kind == RouteNodeKind.Base;
            var sb = new StringBuilder(c.Label).Append(" DE REGRESO EN ").Append(PlaceName(c.Origin)).Append(" TRAS ").Append(FleetSystem.Hours(_state.Minute - c.Dispatched))
                .Append(": ").Append(Km(c.Km)).Append(" KM, ").Append(FleetSystem.L(c.Fuel)).Append(" L CONSUMIDOS. ").Append(c.Transfer ? "TRANSBORDADO EN " : "ENTREGADO EN ")
                .Append(c.Target.Callsign).Append(": ");
            int parts0 = sb.Length;
            if (c.DeliveredPallets > 0) sb.Append(Count(c.DeliveredPallets)).Append(c.DeliveredPallets == 1 ? " PALÉ" : " PALÉS");
            if (c.DeliveredBoxes > 0) sb.Append(sb.Length > parts0 ? ", " : string.Empty).Append(Count(c.DeliveredBoxes)).Append(" CAJAS");
            if (c.DeliveredParts > 0) sb.Append(sb.Length > parts0 ? ", " : string.Empty).Append(Count(c.DeliveredParts)).Append(" LOTES DE REPUESTOS");
            if (c.DeliveredFuel > 0) sb.Append(sb.Length > parts0 ? ", " : string.Empty).Append(FleetSystem.L(c.DeliveredFuel)).Append(" L");
            if (sb.Length == parts0) sb.Append("NADA");
            sb.Append(home ? ". UNIDADES AL PARQUE PARA REPOSTAJE" : ". UNIDADES AL DEPÓSITO AVANZADO PARA REPOSTAJE");
            if (towed > 0) sb.Append(" (").Append(towed).Append(" A REMOLQUE)");
            string incidents = IncidentsText(c);
            if (incidents.Length > 0) sb.Append(". INCIDENCIAS EN RUTA: ").Append(incidents);
            if (lost.Length > 0) sb.Append(". SIN ESPACIO EN ").Append(home ? "BASE CENTRAL" : PlaceName(c.Origin)).Append(", PERDIDO: ").Append(lost);
            Report(LogChannel.Logistics, lost.Length > 0 || towed > 0 || c.LostKg > 1e-6 ? Precedence.Priority : Precedence.Routine, sb.ToString());
        }

        /// <summary>Minutos estimados hasta el destino de la fase en curso (incluye carga o descarga pendiente).</summary>
        public static double EtaMinutes(RouteNetworkState network, Convoy c)
        {
            if (network == null || c == null) return 0;
            double factor = c.Towing ? ConvoyState.TowSpeed : 1;
            double minutes = c.Phase == ConvoyPhase.Loading || c.Phase == ConvoyPhase.Unloading ? c.PhaseMinutes : 0;
            if (c.Phase == ConvoyPhase.Unloading) return minutes;
            if (c.Holding) minutes += c.HaltMinutes;
            if (c.Leg != null)
            {
                double kmh = network.SpeedOn(c.Leg, c.SpeedKmh) * factor;
                if (kmh > 1e-9) minutes += Math.Max(0, c.Leg.Definition.DistanceKm - c.LegKm) / kmh * 60;
            }

            for (int i = 0; i < c.Path.Count; i++)
            {
                double kmh = network.SpeedOn(c.Path[i], c.SpeedKmh) * factor;
                if (kmh > 1e-9) minutes += c.Path[i].Definition.DistanceKm / kmh * 60;
            }

            return minutes;
        }

        /// <summary>Avance de la fase en curso [0, 1] por kilómetros (por tiempo en carga y descarga).</summary>
        public static double Progress(Convoy c)
        {
            if (c == null) return 0;
            if (!c.Moving)
            {
                double minutes = c.Phase == ConvoyPhase.Loading ? ConvoyState.FormMinutes + c.HandlingMinutes : c.HandlingMinutes;
                return minutes <= 0 ? 1 : Math.Max(0, Math.Min(1, 1 - c.PhaseMinutes / minutes));
            }

            double travelled = c.Phase == ConvoyPhase.Return ? Math.Max(0, c.Km - c.OutboundKm) : c.Km;
            double total = travelled + c.RemainingKm;
            return total <= 1e-9 ? 0 : Math.Max(0, Math.Min(1, travelled / total));
        }

        /// <summary>El mismo texto que <see cref="UnitsText"/>, compuesto sin crear cadenas (0.0.95).</summary>
        public static TextComposer AddUnitsText(TextComposer into, FleetState fleet, Convoy c)
        {
            int start = into.Length;
            for (int k = 0; k < c.Serials.Length; k++)
            {
                FleetUnit unit = fleet != null ? fleet.Unit(c.Serials[k]) : null;
                if (into.Length > start) into.Add(", ");
                if (unit != null) into.Add(unit.Callsign);
                else into.Add('#').Add(c.Serials[k]);
            }

            return into;
        }

        /// <summary>"TTE-01, LIG-02".</summary>
        public static string UnitsText(FleetState fleet, Convoy c)
        {
            var sb = new StringBuilder();
            for (int k = 0; k < c.Serials.Length; k++)
            {
                FleetUnit unit = fleet != null ? fleet.Unit(c.Serials[k]) : null;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(unit != null ? unit.Callsign : "#" + c.Serials[k]);
            }

            return sb.ToString();
        }

        /// <summary>" · ESCOLTA: ESC-01, BLD-01" con las unidades armadas del convoy (vacío si va sin escolta).</summary>
        public static string EscortText(FleetState fleet, Convoy c)
        {
            if (fleet == null || c == null) return string.Empty;
            var sb = new StringBuilder();
            for (int k = 0; k < c.Serials.Length; k++)
            {
                FleetUnit unit = fleet.Unit(c.Serials[k]);
                if (unit == null || unit.Definition.Escort == null || !unit.Armed) continue;
                Append(sb, unit.Callsign);
            }

            return sb.Length > 0 ? " · ESCOLTA: " + sb : string.Empty;
        }

        /// <summary>El mismo texto que <see cref="PolicyText"/>, compuesto sin crear cadenas (0.0.95).</summary>
        public static TextComposer AddPolicyText(TextComposer into, EscortPolicy policy, int escorts)
        {
            switch (policy)
            {
                case EscortPolicy.Never: return into.Add("NUNCA (SOLO ESCOLTA ASIGNADA A MANO)");
                case EscortPolicy.Always: into.Add("SIEMPRE, "); break;
                default: FleetSystem.AddPercent(into.Add("CON RIESGO ALTO (≥ "), ConvoyHazards.HighRisk).Add("), "); break;
            }

            return into.Add(escorts).Add(escorts == 1 ? " ESCOLTA POR CONVOY" : " ESCOLTAS POR CONVOY");
        }

        /// <summary>"CON RIESGO ALTO, 1 ESCOLTA POR CONVOY".</summary>
        public static string PolicyText(EscortPolicy policy, int escorts)
        {
            string count = escorts + (escorts == 1 ? " ESCOLTA POR CONVOY" : " ESCOLTAS POR CONVOY");
            switch (policy)
            {
                case EscortPolicy.Never: return "NUNCA (SOLO ESCOLTA ASIGNADA A MANO)";
                case EscortPolicy.Always: return "SIEMPRE, " + count;
                default: return "CON RIESGO ALTO (≥ " + FleetSystem.Percent(ConvoyHazards.HighRisk) + "), " + count;
            }
        }

        /// <summary>El mismo texto que <see cref="CargoText"/>, compuesto sin crear cadenas (0.0.95).</summary>
        public static TextComposer AddCargoText(TextComposer into, GameCatalog catalog, Convoy c)
        {
            int start = into.Length;
            if (catalog != null)
            {
                var rules = catalog.Cargo;
                for (int r = 0; r < rules.Count; r++)
                {
                    CargoDefinition rule = rules[r];
                    double n = 0;
                    for (int i = 0; i < c.Cargo.Count; i++)
                    {
                        if (catalog.CargoOf(c.Cargo[i].Item) == rule) n += c.Cargo[i].Amount;
                    }

                    if (n <= 1e-9) continue;
                    if (into.Length > start) into.Add(" · ");
                    AddCount(into, n).Add(' ').Add(rule.UnitFor(n));
                }
            }

            if (into.Length == start) into.Add("SIN CARGA");
            return FleetSystem.AddTonnes(into.Add(" ("), c.MassKg).Add(')');
        }

        /// <summary>"12 PALÉS · 40 CAJAS · 2000 L DE COMBUSTIBLE (8.4 T)": la carga agrupada por embalaje.</summary>
        public static string CargoText(GameCatalog catalog, Convoy c)
        {
            var sb = new StringBuilder();
            if (catalog != null)
            {
                foreach (CargoDefinition rule in catalog.Cargo)
                {
                    double n = 0;
                    for (int i = 0; i < c.Cargo.Count; i++)
                    {
                        if (catalog.CargoOf(c.Cargo[i].Item) == rule) n += c.Cargo[i].Amount;
                    }

                    if (n <= 1e-9) continue;
                    if (sb.Length > 0) sb.Append(" · ");
                    sb.Append(Count(n)).Append(' ').Append(rule.UnitFor(n));
                }
            }

            if (sb.Length == 0) sb.Append("SIN CARGA");
            sb.Append(" (").Append(FleetSystem.Tonnes(c.MassKg)).Append(')');
            return sb.ToString();
        }

        /// <summary>Masa de una lista de carga (combustible por densidad, el resto por masa unitaria).</summary>
        public static double MassOf(ItemCatalog items, List<ConvoyLoad> loads)
        {
            double kg = 0;
            for (int i = 0; i < loads.Count; i++) kg += loads[i].Amount * items[loads[i].Item].UnitMassKg;
            return kg;
        }

        private static void AddLoad(List<ConvoyLoad> loads, ItemId item, double amount)
        {
            if (amount <= 1e-9) return;
            for (int i = 0; i < loads.Count; i++)
            {
                if (loads[i].Item.Index != item.Index) continue;
                loads[i] = new ConvoyLoad(item, loads[i].Amount + amount);
                return;
            }

            loads.Add(new ConvoyLoad(item, amount));
        }

        private static double Amount(List<ConvoyLoad> loads, ItemId item)
        {
            double n = 0;
            for (int i = 0; i < loads.Count; i++)
            {
                if (loads[i].Item.Index == item.Index) n += loads[i].Amount;
            }

            return n;
        }

        private static void Append(StringBuilder sb, string text)
        {
            if (sb.Length > 0) sb.Append(", ");
            sb.Append(text);
        }

        public static string Km(double km) => Math.Max(0, km).ToString("0", CultureInfo.InvariantCulture);

        public static string Count(double n) => Math.Max(0, n).ToString("0", CultureInfo.InvariantCulture);

        /// <summary>El mismo texto que <see cref="Count"/>, compuesto sin crear cadenas (0.0.95).</summary>
        public static TextComposer AddCount(TextComposer into, double n) => into.Add(Math.Max(0, n), "0");
    }
}
