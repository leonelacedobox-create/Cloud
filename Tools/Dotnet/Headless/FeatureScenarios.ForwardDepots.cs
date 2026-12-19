using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Depots;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int DepotDays = 3;

        private const string DepotNorth = "dep.north";

        private const string DepotNode = "node.depot_north";

        private static readonly string[] DepotServed = { "sec.north_bridge", "sec.rail_depot" };

        /// <summary>
        /// 0.0.32: depósitos avanzados y nodos de transbordo en flujo real, con los riesgos de catálogo.
        /// Dos campañas con la misma semilla, la misma flota (dotación inicial más una cisterna y un
        /// camión encargados en el minuto 2) y el mismo reabastecimiento del Alto Mando: la columna
        /// DIRECTA despacha dos veces por hora la orden rápida de palés de Base Central a PN y DF; la
        /// columna con DEPÓSITO ordena la obra de DIN y, ya operativo, destaca allí los camiones, lo
        /// abastece por tronco con las camionetas y la cisterna, y despacha los convoyes cortos DIN→PN/DF
        /// con sus existencias. Comprueba la obra y su parte, el transbordo con los palés vacíos de vuelta,
        /// la guarnición que solo sale de DIN y reposta de su gasóleo, el menor tiempo de marcha medio a
        /// los puestos servidos, el panel, la gemela guardada con convoyes de depósito en ruta y el coste.
        /// </summary>
        private static void ForwardDepots(Report report, ulong seed)
        {
            GameManager direct = Program.CreateGame(seed);
            direct.Start();
            GameManager depot = Program.CreateGame(seed);
            depot.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            var ops = new Dictionary<GameManager, DepotOps>
            {
                [direct] = new DepotOps { UseDepot = false },
                [depot] = new DepotOps { UseDepot = true },
                [twin] = new DepotOps { UseDepot = true },
            };
            int tps = depot.Config.TicksPerSecond;
            var leadDirect = new DepotLead();
            var leadDepot = new DepotLead();
            int wrongHome = 0, framesBack = 0;
            string wrongText = "NINGUNA";
            var framesSeen = new HashSet<int>();
            bool reloaded = false, reloadMatches = false, snapshot = false;
            int reloadMinute = -1;
            string reloadState = string.Empty;

            for (int minute = 1; minute <= DepotDays * 1440; minute++)
            {
                foreach (GameManager g in new[] { direct, depot, twin }) DepotActionsOf(g, minute, ops[g]);
                direct.Step(tps);
                depot.Step(tps);
                twin.Step(tps);
                int window = ops[depot].OperationalMinute;
                if (window > 0 && !snapshot)
                {
                    snapshot = true;
                    ops[direct].KgAtWindow = direct.Context.Services.Get<ConvoyState>().TotalKg;
                    ops[depot].KgAtWindow = depot.Context.Services.Get<ConvoyState>().TotalKg;
                }

                Track(direct, minute, window, leadDirect);
                Track(depot, minute, window, leadDepot);

                ConvoyState state = depot.Context.Services.Get<ConvoyState>();
                FleetState fleet = depot.Context.Services.Get<FleetState>();
                DepotState depots = depot.Context.Services.Get<DepotState>();
                RouteNodeDefinition din = depots.Find(DepotNorth).Node;
                ItemId frame = depots.Catalog.Items.Require(ItemKeys.EmptyPallet);
                foreach (Convoy c in state.Convoys)
                {
                    if (c.Phase == ConvoyPhase.Loading && !c.Relocate)
                    {
                        // La guarnición solo sale de DIN y desde DIN solo sale la guarnición.
                        foreach (int serial in c.Serials)
                        {
                            FleetUnit u = fleet.Unit(serial);
                            if (u == null || (c.Origin == din) == u.StationedAt(din)) continue;
                            wrongHome++;
                            wrongText = c.Label + " CON " + u.Callsign;
                        }
                    }

                    if (c.Transfer && c.Phase == ConvoyPhase.Return && !framesSeen.Contains(c.Number))
                    {
                        double back = c.Backload.Where(l => l.Item == frame).Sum(l => l.Amount);
                        if (back > 0)
                        {
                            framesSeen.Add(c.Number);
                            framesBack += (int)Math.Round(back);
                        }
                    }
                }

                if (!reloaded && minute >= 2 * 1440)
                {
                    ConvoyState twinState = twin.Context.Services.Get<ConvoyState>();
                    DepotState twinDepots = twin.Context.Services.Get<DepotState>();
                    RouteNodeDefinition twinDin = twinDepots.Find(DepotNorth).Node;
                    Convoy local = twinState.Convoys.FirstOrDefault(c => c.Origin == twinDin && c.Phase == ConvoyPhase.Outbound);
                    Convoy trunk = twinState.Convoys.FirstOrDefault(c => c.Transfer && c.Phase != ConvoyPhase.Loading);
                    if ((local != null && trunk != null) || minute >= (DepotDays - 1) * 1440 + 720)
                    {
                        reloaded = true;
                        reloadMinute = minute;
                        reloadState = (local != null ? local.Label + " DIN › " + local.Target.Callsign + " EN RUTA" : "SIN CONVOY CORTO EN RUTA")
                            + (trunk != null ? " · TRONCO " + ConvoyModel.TitleOf(trunk) : string.Empty);
                        var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                        saves.Save(twin, SaveReason.Manual);
                        LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                        DepotState restored = load.Game != null ? load.Game.Context.Services.Get<DepotState>() : null;
                        reloadMatches = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0 && load.Game.ComputeStateHash() == twin.ComputeStateHash()
                            && local != null && trunk != null && restored != null && restored.Find(DepotNorth).Operational
                            && Math.Abs(restored.Find(DepotNorth).ReceivedKg - twinDepots.Find(DepotNorth).ReceivedKg) < 1e-9;
                        DepotOps o = ops[twin];
                        ops.Remove(twin);
                        twin.Dispose();
                        twin = load.Game;
                        ops[twin] = o;
                    }
                }
            }

            DepotOps od = ops[depot];
            DepotOps oc = ops[direct];
            ConvoyState sd = depot.Context.Services.Get<ConvoyState>();
            ConvoyState sc = direct.Context.Services.Get<ConvoyState>();
            FleetState fd = depot.Context.Services.Get<FleetState>();
            DepotState dd = depot.Context.Services.Get<DepotState>();
            ForwardDepot north = dd.Find(DepotNorth);
            double deliveredDepot = sd.TotalKg - od.KgAtWindow;
            double deliveredDirect = sc.TotalKg - oc.KgAtWindow;
            Line("OBRA DE DIN ORDENADA EN EL MIN " + od.BuildMinute + " (" + od.BuildResult + ") · OPERATIVO EN EL MIN " + od.OperationalMinute + " · "
                + (od.OperationalReport ?? "SIN PARTE DE OBRA"));
            Line("COLUMNA DIRECTA DESDE EL MIN " + od.OperationalMinute + ": " + leadDirect.Count + " CONVOYES DE PALÉS EN PN/DF · MARCHA MEDIA " + F(leadDirect.Mean)
                + " MIN · ENTREGADO " + FleetSystem.Tonnes(deliveredDirect) + " · " + oc.Refused + " ÓRDENES RECHAZADAS · PERDIDO EN RUTA " + FleetSystem.Tonnes(sc.TotalLostKg));
            Line("COLUMNA CON DEPÓSITO DESDE EL MIN " + od.OperationalMinute + ": " + leadDepot.Count + " CONVOYES DE PALÉS EN PN/DF · MARCHA MEDIA " + F(leadDepot.Mean)
                + " MIN · ENTREGADO " + FleetSystem.Tonnes(deliveredDepot) + " · " + od.Refused + " ÓRDENES RECHAZADAS · PERDIDO EN RUTA " + FleetSystem.Tonnes(sd.TotalLostKg));
            Line("DIN: " + north.ConvoysIn + " CONVOYES RECIBIDOS (" + FleetSystem.Tonnes(north.ReceivedKg) + ") · " + north.ConvoysOut + " EXPEDIDOS (" + FleetSystem.Tonnes(north.ShippedKg)
                + ") · " + FleetSystem.L(north.FuelPumped) + " L REPOSTADOS A LA GUARNICIÓN · " + framesBack + " PALÉS VACÍOS DE VUELTA A BC EN " + framesSeen.Count + " TRONCOS");
            Line("EXISTENCIAS DE DIN AL CIERRE: " + DepotSystem.StockSummary(north) + " · GUARNICIÓN " + Garrisons.Composition(fd, north.Node) + " · "
                + od.Stationed + " DESTACAMENTOS ORDENADOS · " + wrongHome + " SALIDAS FUERA DE SU PARQUE (" + wrongText + ")");
            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + ": " + reloadState);
            var model = new DepotModel();
            model.Refresh(depot);
            DepotRow row = model.Depots[0];
            Line(model.StatusText);
            Line("  " + row.Name + " · " + row.StatusText + " · " + row.GarrisonText);
            Line("  " + row.StockText);
            Line("  " + row.RecordText);
            foreach (DepotOutpostRow o in row.Outposts) Line("    " + o.Name + ": " + o.RouteText + " · " + o.RiskText + " · " + o.StockText);
            Line(DepotModel.DashboardText(depot));
            foreach (string fragment in new[] { "TRANSBORDA EN", "CUMPLE EL TRASLADO", "EN FORMACIÓN EN DIN", "PARTE DE DEPÓSITOS AVANZADOS" })
            {
                Line(depot.Log.FindLatestContaining(fragment).Message ?? "SIN MENSAJE: " + fragment);
            }

            report.Check("DEPÓSITOS: obra de DIN con material de Base Central, operativa en su plazo con parte de radio",
                od.BuildResult == DepotOrderResult.Done && od.OperationalMinute - od.BuildMinute >= 18 * 60 - 1 && od.OperationalMinute - od.BuildMinute <= 18 * 60 + 2
                && depot.Context.Counters.Get(LogisticsCounters.DepotsBuilt) == 1 && od.OperationalReport != null);
            report.Check("DEPÓSITOS: tronco BC›DIN que almacena la carga tal cual y devuelve los palés vacíos de los puestos",
                north.ConvoysIn >= 20 && north.ReceivedKg > 0 && framesBack > 0
                && Math.Abs(depot.Context.Counters.Get(LogisticsCounters.DepotReceivedKg) - north.ReceivedKg) < 1e-6);
            report.Check("DEPÓSITOS: guarnición de dos camiones que solo sale de DIN y reposta del gasóleo del depósito",
                fd.StationedCount(north.Node) == 2 && wrongHome == 0 && north.FuelPumped > 0 && !north.DryAlerted
                && Math.Abs(depot.Context.Counters.Get(LogisticsCounters.DepotFuel) - north.FuelPumped) < 1e-6
                && depot.Context.Counters.Get(LogisticsCounters.UnitsStationed) == 2);
            report.Check("DEPÓSITOS: los convoyes cortos desde DIN llegan a PN/DF con menos marcha media que el suministro directo",
                leadDepot.Count >= 20 && leadDirect.Count >= 20 && leadDepot.Mean < leadDirect.Mean && north.ConvoysOut >= 20 && deliveredDepot > 0);
            report.Check("DEPÓSITOS: panel con obra, guarnición, existencias y puestos servidos; tablero con el depósito operativo",
                row.Operational && row.GarrisonText.StartsWith("GUARNICIÓN 2/4: 2 TTE", StringComparison.Ordinal) && row.StockText.StartsWith("EXISTENCIAS: ", StringComparison.Ordinal)
                && row.Outposts.Count == 2 && DepotModel.DashboardText(depot).Contains("1/3 OPERATIVO (DIN)"));
            report.Check("DEPÓSITOS: gemela guardada con tronco y convoy corto en ruta, idéntica hasta el final",
                reloadMatches && depot.ComputeStateHash() == twin.ComputeStateHash());

            long measured = tps * 600L;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            twin.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE CON DEPÓSITO AVANZADO: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · "
                + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO");
            report.Check("DEPÓSITOS: coste estable (< 60 µs y < 96 B por ciclo)", usPerTick < 60 && bytesPerTick < 96);
            direct.Dispose();
            depot.Dispose();
            twin.Dispose();
        }

        /// <summary>Tiempo de marcha de los convoyes de palés a los puestos servidos: de la salida a la llegada (detenciones incluidas).</summary>
        private sealed class DepotLead
        {
            public readonly Dictionary<int, int> Started = new Dictionary<int, int>();
            public readonly HashSet<int> Arrived = new HashSet<int>();
            public int Count;
            public double Total;

            public double Mean => Count > 0 ? Total / Count : 0;
        }

        private static void Track(GameManager g, int minute, int window, DepotLead lead)
        {
            ConvoyState state = g.Context.Services.Get<ConvoyState>();
            GameCatalog catalog = state.Catalog;
            foreach (Convoy c in state.Convoys)
            {
                if (c.Transfer || c.Relocate || c.Sector == null || Array.IndexOf(DepotServed, c.Sector.Id) < 0) continue;
                if (!c.Cargo.Any(l => catalog.Items[l.Item].Category == ItemCategory.Cargo)) continue;
                if (c.Phase == ConvoyPhase.Outbound && !lead.Started.ContainsKey(c.Number)) lead.Started[c.Number] = minute;
                if (c.Phase != ConvoyPhase.Unloading || lead.Arrived.Contains(c.Number) || !lead.Started.ContainsKey(c.Number)) continue;
                lead.Arrived.Add(c.Number);
                int started = lead.Started[c.Number];
                if (window <= 0 || started < window) continue;
                lead.Count++;
                lead.Total += minute - started;
            }
        }

        /// <summary>Mando logístico del escenario de depósitos.</summary>
        private sealed class DepotOps
        {
            public readonly List<QuickConvoyCommand> Pending = new List<QuickConvoyCommand>();
            public bool UseDepot;
            public int Turn;
            public int Refused;
            public int BuildMinute = -1;
            public DepotOrderResult BuildResult = DepotOrderResult.Invalid;
            public BuildDepotCommand Build;
            public int OperationalMinute = -1;
            public double KgAtWindow;
            public int Stationed;
            public string OperationalReport;
        }

        /// <summary>
        /// Minuto 1: centro de rutas, línea de gasóleo (parque propio y cisternas), material del Alto
        /// Mando y orden rápida de 6 palés; en la columna con depósito, autorización de depósitos.
        /// Minuto 2: encargo de una cisterna y un camión; minuto 3, obra de DIN. Cada 3 h: palés de
        /// dos calibres, repuestos y gasóleo. Dos veces por hora, palés al puesto de turno (directo, o
        /// tronco BC›DIN y convoy corto DIN›puesto con el depósito operativo); cada 6 h, la cisterna.
        /// </summary>
        private static void DepotActionsOf(GameManager g, int minute, DepotOps o)
        {
            foreach (QuickConvoyCommand cmd in o.Pending)
            {
                if (cmd.Result != ConvoyOrderResult.Done) o.Refused++;
            }

            o.Pending.Clear();
            if (o.Build != null && o.BuildMinute < 0)
            {
                o.BuildMinute = minute - 1;
                o.BuildResult = o.Build.Result;
            }

            FleetState fleet = g.Context.Services.Get<FleetState>();
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            DepotState depots = g.Context.Services.Get<DepotState>();
            ConvoyState convoys = g.Context.Services.Get<ConvoyState>();
            GameCatalog catalog = g.Context.Services.Get<GameCatalog>();
            Stockpile stock = eco.Base;
            ForwardDepot din = depots.Find(DepotNorth);
            if (minute == 1)
            {
                UnlockState unlocks = g.Context.Services.Get<UnlockState>();
                unlocks.GrantSilently(RouteNetworkState.Unlock);
                unlocks.GrantSilently("unl.lines.diesel");
                if (o.UseDepot) unlocks.GrantSilently(DepotState.Unlock);
                foreach ((string key, double amount) in new[] { (ItemKeys.Scrap, 2700.0), (ItemKeys.SpareParts, 150.0), (ItemKeys.Fuel, 6000.0) })
                {
                    ItemId item = catalog.Items.Require(key);
                    if (stock.Capacity(item) < amount) stock.SetCapacity(item, amount);
                    stock.SetAmount(item, amount);
                }

                g.Enqueue(new SetConvoyLoadCommand(6, ConvoyState.DefaultLiters));
                return;
            }

            if (minute == 2)
            {
                g.Enqueue(new OrderVehicleCommand("veh.tanker"));
                g.Enqueue(new OrderVehicleCommand("veh.truck6x6"));
                return;
            }

            if (minute == 3 && o.UseDepot)
            {
                o.Build = new BuildDepotCommand(DepotNorth);
                g.Enqueue(o.Build);
                return;
            }

            if (minute % 180 == 4)
            {
                string[] pallets = { ItemKeys.Pallet762, ItemKeys.Pallet9, ItemKeys.Pallet556, ItemKeys.Pallet127 };
                for (int k = 0; k < 2; k++)
                {
                    ItemId plt = catalog.Items.Require(pallets[(minute / 180 + k) % pallets.Length]);
                    stock.SetAmount(plt, stock.Capacity(plt));
                }

                ItemId parts = catalog.Items.Require(ItemKeys.SpareParts);
                stock.SetAmount(parts, stock.Capacity(parts));
                stock.SetAmount(fleet.FuelItem, stock.Capacity(fleet.FuelItem));
            }

            bool depotMode = o.UseDepot && din.Operational;
            if (o.UseDepot && din.Operational && o.OperationalMinute < 0)
            {
                o.OperationalMinute = minute - 1;
                o.OperationalReport = g.Log.FindLatestContaining("OPERATIVO EN DIN").Message;
            }
            if (!ConvoySystem.IsUnlocked(g.Context, fleet)) return;

            if (depotMode)
            {
                // Guarnición: los camiones listos de Base Central pasan a DIN hasta dos.
                if (fleet.StationedCount(din.Node) + ConvoyNodes.Incoming(convoys, din.Node) < 2
                    && StationUnitCommand.Pick(fleet, null, StationKind.Cargo) is FleetUnit truck && truck.Definition.Code == "TTE")
                {
                    g.Enqueue(new StationUnitCommand(DepotNorth, StationKind.Cargo, truck.Serial));
                    o.Stationed++;
                }

                if (minute % 60 == 5 || minute % 60 == 35) Queue(g, o, new QuickConvoyCommand(DepotNorth, ConvoyKind.Pallets));
                if (minute % 60 == 20 || minute % 60 == 50)
                {
                    Queue(g, o, new QuickConvoyCommand(DepotServed[o.Turn++ % DepotServed.Length], ConvoyKind.Pallets, 0, DepotNorth));
                }

                if (minute % 360 == 40)
                {
                    bool depotLow = din.Stock.Get(fleet.FuelItem) < 1500;
                    Queue(g, o, depotLow
                        ? new QuickConvoyCommand(DepotNorth, ConvoyKind.Fuel, ConvoyModel.ReserveOf(g))
                        : new QuickConvoyCommand(DepotServed[(minute / 360) % DepotServed.Length], ConvoyKind.Fuel, ConvoyModel.ReserveOf(g)));
                }

                return;
            }

            if (minute % 60 == 5 || minute % 60 == 35) Queue(g, o, new QuickConvoyCommand(DepotServed[o.Turn++ % DepotServed.Length], ConvoyKind.Pallets));
            if (minute % 360 == 40) Queue(g, o, new QuickConvoyCommand(DepotServed[(minute / 360) % DepotServed.Length], ConvoyKind.Fuel, ConvoyModel.ReserveOf(g)));
        }

        private static void Queue(GameManager g, DepotOps o, QuickConvoyCommand cmd)
        {
            g.Enqueue(cmd);
            o.Pending.Add(cmd);
        }
    }
}
