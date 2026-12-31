using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Orders;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int OrderDays = 4;

        /// <summary>
        /// 0.0.33: sostenimiento de los puestos avanzados y órdenes permanentes de ruta en flujo real,
        /// con los riesgos de catálogo. Dos campañas con la misma semilla, la misma flota (dotación
        /// inicial más una cisterna y un camión encargados en el minuto 2) y el mismo reabastecimiento
        /// del Alto Mando cada 3 h: la columna de PLAN FIJO despacha cada 2 h la orden rápida de palés
        /// al puesto de turno y cada 4 h una cisterna en rotación; la columna de ÓRDENES registra una
        /// orden de palés y otra de gasóleo por puesto (mínimo del 40 %; la de palés a CE solo de día)
        /// y no da más órdenes. Comprueba la dotación y el consumo, los despachos automáticos por
        /// mínimo con la carga según necesidad, que la orden de día no sale de noche, la menor demanda
        /// desatendida frente al plan fijo, el panel y el tablero, la gemela guardada con convoyes de
        /// orden en ruta y el coste.
        /// </summary>
        private static void StandingOrders(Report report, ulong seed)
        {
            GameManager manual = Program.CreateGame(seed);
            manual.Start();
            GameManager auto = Program.CreateGame(seed);
            auto.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            var ops = new Dictionary<GameManager, OrderOps>
            {
                [manual] = new OrderOps { Standing = false },
                [auto] = new OrderOps { Standing = true },
                [twin] = new OrderOps { Standing = true },
            };
            int tps = auto.Config.TicksPerSecond;
            bool reloaded = false, reloadMatches = false;
            int reloadMinute = -1;
            string reloadState = string.Empty;
            int nightDepartures = 0, nightHolds = 0;
            var departedAt = new Dictionary<int, int>();

            for (int minute = 1; minute <= OrderDays * 1440; minute++)
            {
                foreach (GameManager g in new[] { manual, auto, twin }) OrderActionsOf(g, minute, ops[g]);
                manual.Step(tps);
                auto.Step(tps);
                twin.Step(tps);

                // La orden de palés a CE solo sale de día.
                RouteOrderState orders = auto.Context.Services.Get<RouteOrderState>();
                RouteNetworkState network = auto.Context.Services.Get<RouteNetworkState>();
                StandingRouteOrder ce = ops[auto].DayOrder > 0 ? orders.Find(ops[auto].DayOrder) : null;
                if (ce != null)
                {
                    if (ce.Hold == RouteOrderHold.Night) nightHolds++;
                    if (ce.LastDispatch == orders.Minute && !departedAt.ContainsKey(ce.LastConvoy))
                    {
                        departedAt[ce.LastConvoy] = minute;
                        if (network.Phase == DayPhase.Night) nightDepartures++;
                    }
                }

                if (!reloaded && minute >= 1440 + 60)
                {
                    RouteOrderState twinOrders = twin.Context.Services.Get<RouteOrderState>();
                    int inFlight = twinOrders.Orders.Sum(o => o.Convoys.Count);
                    if (inFlight >= 1 || minute >= (OrderDays - 1) * 1440)
                    {
                        reloaded = true;
                        reloadMinute = minute;
                        reloadState = inFlight + " CONVOYES DE ORDEN EN CAMINO · " + twinOrders.Blocked + " ÓRDENES EN ESPERA";
                        var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                        saves.Save(twin, SaveReason.Manual);
                        LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                        RouteOrderState restored = load.Game != null ? load.Game.Context.Services.Get<RouteOrderState>() : null;
                        reloadMatches = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0 && load.Game.ComputeStateHash() == twin.ComputeStateHash()
                            && inFlight >= 1 && restored != null && restored.Orders.Count == twinOrders.Orders.Count
                            && restored.Orders.Sum(o => o.Convoys.Count) == inFlight;
                        OrderOps o = ops[twin];
                        ops.Remove(twin);
                        twin.Dispose();
                        twin = load.Game;
                        ops[twin] = o;
                    }
                }
            }

            OrderOps oa = ops[auto];
            OrderOps om = ops[manual];
            OrderSummary sa = Summarize(auto);
            OrderSummary sm = Summarize(manual);
            RouteOrderState ra = auto.Context.Services.Get<RouteOrderState>();
            OutpostState pa = auto.Context.Services.Get<OutpostState>();
            Line("PLAN FIJO: " + om.Dispatched + " CONVOYES ORDENADOS (" + om.Refused + " RECHAZADOS) · " + sm.Text);
            Line("ÓRDENES PERMANENTES: " + ra.TotalDispatched + " CONVOYES DESPACHADOS SOLOS (" + ra.TotalRefused + " NEGATIVAS) · " + sa.Text);
            Line("CALIBRES QUE EL PUESTO NO CONSUME, ENTREGADOS: PLAN FIJO " + F(sm.Foreign) + " CAJAS · ÓRDENES " + F(sa.Foreign) + " CAJAS");
            Line("ORDEN DE DÍA A CE: " + nightHolds + " MIN EN ESPERA DE NOCHE · " + nightDepartures + " SALIDAS DE NOCHE · " + departedAt.Count + " SALIDAS");
            foreach (StandingRouteOrder o in ra.Orders)
            {
                Line("  " + o.Label + ": " + o.Dispatched + " DESPACHOS · " + o.Refusals + " NEGATIVAS · " + Retaguardia.Logistics.Orders.RouteOrders.HoldText(o) + " · LLENADO " + F(o.Fill * 100) + " %");
            }

            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + ": " + reloadState);
            var model = new RouteOrderModel();
            model.Refresh(auto);
            Line(model.StatusText);
            foreach (SustainmentRow row in model.Outposts) Line("  " + row.Name + ": " + row.AutonomyText + " · " + row.LinesText);
            Line(model.SustainmentSummary);
            Line(model.OrdersStatusText);
            Line(RouteOrderModel.DashboardText(auto));
            foreach (string fragment in new[] { "EL ALTO MANDO ENTREGA", "EN FORMACIÓN POR", "EN ESPERA:", "PARTE DE SOSTENIMIENTO" })
            {
                Line(auto.Log.FindLatestContaining(fragment).Message ?? "SIN MENSAJE: " + fragment);
            }

            int served = ra.Orders.Count(o => o.Dispatched > 0);
            // 0.0.87: asignación de rutina recalibrada al fuego medido (unas 90 cajas diarias entre los seis puestos); se exige al menos
            // el 60 % de la asignación de catálogo en los días completos medidos.
            ItemCatalog upkeepItems = auto.Context.Services.Get<EconomyState>().Catalog;
            double catalogBoxes = 0;
            foreach (Outpost o in pa.Outposts)
            {
                for (int i = 0; i < o.Sector.Upkeep.Count; i++) catalogBoxes += upkeepItems[o.Sector.Upkeep[i].Item].Category == ItemCategory.Supply ? o.Sector.Upkeep[i].Amount : 0;
            }

            Line("ASIGNACIÓN DE CATÁLOGO: " + F(catalogBoxes) + " CAJAS POR DÍA · CONSUMIDAS EN " + OrderDays + " DÍAS: " + F(pa.TotalBoxes));
            report.Check("SOSTENIMIENTO: dotación de 3 días y consumo diario de catálogo en los seis puestos, contabilizado",
                pa.Initialized && pa.Outposts.Count(o => o.Lines.Count > 0) == 6 && pa.TotalBoxes > 0.6 * catalogBoxes * (OrderDays - 1) && pa.TotalLiters > 200 * (OrderDays - 1)
                && Math.Abs(auto.Context.Counters.Get(LogisticsCounters.OutpostBoxes) - pa.TotalBoxes) < 1e-6
                && auto.Log.FindLatestContaining("EL ALTO MANDO ENTREGA").Message != null);
            report.Check("ÓRDENES: doce órdenes permanentes despachan solas por existencias bajo mínimo a los seis puestos",
                ra.Orders.Count == RouteOrderState.MaxOrders && ra.TotalDispatched >= 16 && served >= 11
                && auto.Context.Counters.Get(LogisticsCounters.OrdersDispatched) == ra.TotalDispatched && oa.Dispatched == 0);
            report.Check("ÓRDENES: palés según necesidad: ningún puesto recibe calibres que no consume (el plan fijo sí los envía)",
                sa.Foreign < 1e-6 && sm.Foreign > 0);
            report.Check("ÓRDENES: la orden solo de día espera de noche y no sale hasta el amanecer",
                nightHolds > 0 && nightDepartures == 0 && departedAt.Count >= 2);
            report.Check("ÓRDENES: los puestos sostenidos por órdenes acumulan menos demanda desatendida que con el plan fijo",
                sa.Unmet < sm.Unmet && sa.DryDays < sm.DryDays && sa.MinAutonomy > 0.5);
            report.Check("ÓRDENES: panel de sostenimiento y órdenes; tablero con la autonomía mínima y las órdenes activas",
                model.Visible && model.OrdersUnlocked && model.Orders.Count == 12 && model.Outposts.Count == 6
                && RouteOrderModel.DashboardText(auto).Contains("ÓRDENES 12/12 ACTIVAS"));
            report.Check("ÓRDENES: gemela guardada con convoyes de orden en camino, idéntica hasta el final",
                reloadMatches && auto.ComputeStateHash() == twin.ComputeStateHash());

            long measured = tps * 600L;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            twin.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE CON 12 ÓRDENES PERMANENTES Y SEIS PUESTOS EN CONSUMO: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · "
                + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO");
            report.Check("ÓRDENES: coste estable (< 60 µs y < 96 B por ciclo)", usPerTick < 60 && bytesPerTick < 96);
            manual.Dispose();
            auto.Dispose();
            twin.Dispose();
        }

        /// <summary>Balance de sostenimiento de una columna al cierre.</summary>
        private sealed class OrderSummary
        {
            public double Unmet;
            public double DryDays;
            public double MinAutonomy;
            public double Foreign;
            public string Text = string.Empty;
        }

        private static OrderSummary Summarize(GameManager g)
        {
            OutpostState outposts = g.Context.Services.Get<OutpostState>();
            GameCatalog catalog = outposts.Catalog;
            double factor = OutpostSystem.Factor(g.Context);
            var s = new OrderSummary { MinAutonomy = double.PositiveInfinity, DryDays = outposts.DryDays };
            string worst = string.Empty;
            foreach (Outpost o in outposts.Outposts)
            {
                foreach (OutpostUpkeepLine line in o.Lines) s.Unmet += line.Unmet;
                double days = o.Autonomy(factor);
                if (days < s.MinAutonomy)
                {
                    s.MinAutonomy = days;
                    worst = o.Callsign;
                }

                for (int i = 0; i < catalog.Items.Count; i++)
                {
                    var item = new ItemId(i);
                    // Calibre que el puesto no consume: sin línea o con línea de combate sin escuadras que lo disparen (0.0.45).
                    OutpostUpkeepLine line = o.LineOf(item);
                    if (catalog.Items[item].Category != ItemCategory.Supply || (line != null && o.RateOf(line, factor) > 1e-9)) continue;
                    s.Foreign += o.Stock.Get(item);
                }
            }

            s.Text = "DEMANDA DESATENDIDA " + F(s.Unmet) + " · " + F(s.DryDays) + " DÍAS CON CONSUMO DESATENDIDO · AUTONOMÍA MÍNIMA AL CIERRE "
                + OutpostSystem.Days(s.MinAutonomy) + " (" + worst + ")";
            return s;
        }

        /// <summary>Mando logístico del escenario de órdenes permanentes.</summary>
        private sealed class OrderOps
        {
            public readonly List<QuickConvoyCommand> Pending = new List<QuickConvoyCommand>();
            public bool Standing;
            public int Turn;
            public int FuelTurn;
            public int Dispatched;
            public int Refused;
            public int DayOrder;
            public CreateRouteOrderCommand DayCreate;
        }

        /// <summary>
        /// Minuto 1: centro de rutas, línea de gasóleo y material del Alto Mando (en la columna de
        /// órdenes, también su autorización). Minuto 2: encargo de una cisterna y un camión. Minuto 3,
        /// columna de órdenes: palés y gasóleo de Base Central a cada puesto; la de palés a CE, solo de
        /// día. Cada 3 h, el Alto Mando repone en Base Central los palés de los seis calibres, los
        /// repuestos y el gasóleo. Plan fijo: palés al puesto de turno cada 2 h y una cisterna cada 4 h.
        /// </summary>
        private static void OrderActionsOf(GameManager g, int minute, OrderOps o)
        {
            foreach (QuickConvoyCommand cmd in o.Pending)
            {
                if (cmd.Result != ConvoyOrderResult.Done) o.Refused++;
            }

            o.Pending.Clear();
            if (o.DayCreate != null && o.DayOrder == 0 && o.DayCreate.Result == StandingOrderResult.Done)
            {
                o.DayOrder = o.DayCreate.Id;
                g.Enqueue(new ConfigureRouteOrderCommand(o.DayOrder, RouteOrderSetting.DaylightOnly));
            }

            FleetState fleet = g.Context.Services.Get<FleetState>();
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            GameCatalog catalog = g.Context.Services.Get<GameCatalog>();
            Stockpile stock = eco.Base;
            if (minute == 1)
            {
                UnlockState unlocks = g.Context.Services.Get<UnlockState>();
                unlocks.GrantSilently(RouteNetworkState.Unlock);
                unlocks.GrantSilently("unl.lines.diesel");
                if (o.Standing) unlocks.GrantSilently(RouteOrderState.Unlock);
                foreach ((string key, double amount) in new[] { (ItemKeys.Scrap, 2700.0), (ItemKeys.SpareParts, 150.0), (ItemKeys.Fuel, 6000.0) })
                {
                    ItemId item = catalog.Items.Require(key);
                    if (stock.Capacity(item) < amount) stock.SetCapacity(item, amount);
                    stock.SetAmount(item, amount);
                }

                return;
            }

            if (minute == 2)
            {
                g.Enqueue(new OrderVehicleCommand("veh.tanker"));
                g.Enqueue(new OrderVehicleCommand("veh.truck6x6"));
                return;
            }

            if (minute == 3 && o.Standing)
            {
                foreach (SectorDefinition sector in catalog.Sectors)
                {
                    var pallets = new CreateRouteOrderCommand(string.Empty, sector.Id, ConvoyKind.Pallets);
                    g.Enqueue(pallets);
                    if (sector.Id == "sec.east_containment") o.DayCreate = pallets;
                    g.Enqueue(new CreateRouteOrderCommand(string.Empty, sector.Id, ConvoyKind.Fuel));
                }

                return;
            }

            if (minute % 180 == 4)
            {
                string[] pallets = { ItemKeys.Pallet762, ItemKeys.Pallet9, ItemKeys.Pallet556, ItemKeys.Pallet127, ItemKeys.PalletAT, ItemKeys.PalletMortar };
                foreach (string key in pallets)
                {
                    ItemId plt = catalog.Items.Require(key);
                    stock.SetAmount(plt, stock.Capacity(plt));
                }

                ItemId parts = catalog.Items.Require(ItemKeys.SpareParts);
                stock.SetAmount(parts, stock.Capacity(parts));
                stock.SetAmount(fleet.FuelItem, stock.Capacity(fleet.FuelItem));
            }

            if (o.Standing || !ConvoySystem.IsUnlocked(g.Context, fleet)) return;
            if (minute % 120 == 10)
            {
                Queue(g, o, new QuickConvoyCommand(catalog.Sectors[o.Turn++ % catalog.Sectors.Count].Id, ConvoyKind.Pallets));
            }

            if (minute % 240 == 70)
            {
                Queue(g, o, new QuickConvoyCommand(catalog.Sectors[o.FuelTurn++ % catalog.Sectors.Count].Id, ConvoyKind.Fuel, ConvoyModel.ReserveOf(g)));
            }
        }

        private static void Queue(GameManager g, OrderOps o, QuickConvoyCommand cmd)
        {
            g.Enqueue(cmd);
            o.Pending.Add(cmd);
            o.Dispatched++;
        }
    }
}
