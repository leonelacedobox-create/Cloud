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
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int FleetDays = 4;

        /// <summary>
        /// 0.0.27: parque móvil. Recorre el catálogo de tipos; hace correr 4 días de campaña con la
        /// paletización autorizada en el minuto 30 (dotación inicial con el centro de control,
        /// altas en naves con mejoras de nave, surtidor y plazas, refinería de diésel el día 1,
        /// salidas de ensayo cada 3 h a un sector por el itinerario del centro de control,
        /// depósito seco y reanudación, baja con desguace), una gemela guardada el día 2 y una
        /// ausencia de 30 min reales; ejercita los rechazos de órdenes y mide el coste.
        /// </summary>
        private static void Fleet(Report report, ulong seed)
        {
            GameCatalog catalog = GameCatalog.LoadDefault();
            Line("PARQUE MÓVIL: " + catalog.Vehicles.Count + " TIPOS DE VEHÍCULO");
            foreach (VehicleDefinition v in catalog.Vehicles)
            {
                Line(string.Format(CultureInfo.InvariantCulture, "  {0} {1,-24} {2} · COSTE {3} · MONTAJE {4} · {5}{6}",
                    v.Code, v.Name, FleetModel.SpecOf(v), v.Cost.Describe(catalog.Items), FleetSystem.Hours(v.BuildHours * 60),
                    v.Unlock.Length == 0 ? "SIN AUTORIZACIÓN PROPIA" : "AUTORIZACIÓN " + v.Unlock, v.Issue > 0 ? " · DOTACIÓN INICIAL " + v.Issue : string.Empty));
            }

            report.Check("FLOTA: 6 tipos con código único, dotación inicial de 3 unidades y autorización por tipo",
                catalog.Vehicles.Count == 6 && catalog.Vehicles.Select(v => v.Code).Distinct().Count() == 6 && catalog.Vehicles.Sum(v => v.Issue) == 3
                && catalog.Vehicles.All(v => v.AvailableAtStart == (v.Unlock.Length == 0)));

            GameManager game = Program.CreateGame(seed);
            game.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            var fleetReports = new LogCounter("PARTE DE FLOTA: ");
            twin.Log.AddSink(fleetReports);
            int tps = game.Config.TicksPerSecond;
            var now = new DateTime(2026, 1, 1, 6, 0, 0, DateTimeKind.Utc);
            var absence = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = true, OfflineCapHours = 24 }, () => now);
            bool idleBeforeRoutes = true, reloadMatches = false, offlineMatches = false;
            long offlineTicks = 0;
            int issueMinute = -1, routeMinute = -1, trips = 0, skipped = 0, maxAssigned = 0;
            int ordersDone = 0, dryMinutes = 0;
            double tripKm = 0, tripLiters = 0;
            string firstIssue = string.Empty;
            var drills = new Dictionary<GameManager, FleetDrill>
            {
                [game] = new FleetDrill(),
                [twin] = new FleetDrill(),
            };

            for (int minute = 1; minute <= FleetDays * 1440; minute++)
            {
                if (minute == 30)
                {
                    idleBeforeRoutes = game.Context.Services.Get<FleetState>().Units.Count == 0;
                    game.Context.Services.Get<UnlockState>().GrantSilently(DockState.Unlock);
                    twin.Context.Services.Get<UnlockState>().GrantSilently(DockState.Unlock);
                    game.Context.Services.Get<UnlockState>().GrantSilently(RouteNetworkState.Unlock);
                    twin.Context.Services.Get<UnlockState>().GrantSilently(RouteNetworkState.Unlock);
                }

                foreach (GameManager g in new[] { game, twin })
                {
                    FleetActions(g, minute, drills[g]);
                }

                game.Step(tps);
                twin.Step(tps);
                FleetState fleet = game.Context.Services.Get<FleetState>();
                if (routeMinute < 0 && RouteNetworkSystem.IsUnlocked(game.Context)) routeMinute = minute;
                if (issueMinute < 0 && fleet.Issued)
                {
                    issueMinute = minute;
                    firstIssue = game.Log.FindLatestContaining("DOTACIÓN INICIAL").Message ?? string.Empty;
                }

                maxAssigned = Math.Max(maxAssigned, fleet.Count(FleetUnitStatus.Assigned));
                if (fleet.DryAlerted) dryMinutes++;

                if (minute == 2 * 1440)
                {
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                    reloadMatches = load.Status == LoadStatus.Loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    FleetDrill drill = drills[twin];
                    drills.Remove(twin);
                    twin.Dispose();
                    twin = load.Game;
                    drills[twin] = drill;
                    twin.Log.AddSink(fleetReports);
                }

                if (minute == 3 * 1440)
                {
                    absence.Save(game, SaveReason.Shutdown);
                    FleetDrill drill = drills[game];
                    drills.Remove(game);
                    game.Dispose();
                    now = now.AddMinutes(30);
                    LoadOutcome load = absence.Load(cfg => Program.CreateGameUnstarted(cfg), new GameConfig());
                    game = load.Game;
                    drills[game] = drill;
                    offlineTicks = load.Offline != null ? load.Offline.Ticks : 0;
                    twin.Step(offlineTicks);
                    // Ninguna de las dos recibe órdenes durante la ausencia: los regresos pendientes se cursan después, en ambas.
                    offlineMatches = load.Status == LoadStatus.Loaded && game.ComputeStateHash() == twin.ComputeStateHash();
                    Line("  " + (load.Offline != null ? load.Offline.Summary : "SIN PARTE DE AUSENCIA"));
                }
            }

            FleetState state = game.Context.Services.Get<FleetState>();
            FleetDrill final = drills[game];
            trips = final.Trips;
            skipped = final.Skipped;
            tripKm = final.Km;
            tripLiters = final.Liters;
            ordersDone = final.OrdersDone;
            int reports = fleetReports.Count;
            Line("CENTRO DE CONTROL DE RUTAS EN EL MIN " + routeMinute + " · DOTACIÓN INICIAL EN EL MIN " + issueMinute);
            Line(firstIssue);
            Line("ALTAS " + state.TotalAcquired + " · BAJAS " + state.TotalDecommissioned + " · ÓRDENES CURSADAS " + ordersDone + " · UNIDADES "
                + string.Join(", ", state.Units.Select(u => u.Callsign)));
            Line("SALIDAS DE ENSAYO: " + trips + " (" + skipped + " SIN UNIDAD LISTA) · " + tripKm.ToString("0", CultureInfo.InvariantCulture) + " KM · "
                + tripLiters.ToString("0", CultureInfo.InvariantCulture) + " L QUEMADOS · MÁXIMO " + maxAssigned + " EN SERVICIO A LA VEZ");
            Line("GASÓLEO: " + FleetSystem.L(state.FuelSupplied) + " L DEL ALTO MANDO · " + FleetSystem.L(state.FuelDrawn) + " L DEL DEPÓSITO PROPIO · "
                + dryMinutes + " MIN CON EL DEPÓSITO SECO · " + reports + " PARTES DE FLOTA");
            var model = new FleetModel();
            model.Refresh(game);
            Line(model.StatusText);
            Line(model.FuelText);
            Line(model.LiftText);
            foreach (FleetUnitRow row in model.Units) Line("  " + row.Callsign + " " + row.TypeName + ": " + row.StatusText + " · " + row.FuelText + " · " + row.RecordText);
            foreach (FleetTypeRow row in model.Types) Line("  ALTA " + row.Code + ": " + (row.CanOrder ? "DISPONIBLE" : row.BlockText) + " · " + row.CountText);
            if (model.AttachedText.Length > 0) Line(model.AttachedText);
            Line(model.SummaryText);
            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(game);
            Line(dashboard.FleetText);
            Line(game.Log.FindLatestContaining("PARTE DE FLOTA: ").Message ?? string.Empty);
            Line(game.Log.FindLatestContaining("DEPÓSITO DE BASE CENTRAL SIN GASÓLEO").Message ?? "SIN AVISO DE DEPÓSITO SECO");
            Line(game.Log.FindLatestContaining("BAJA DEL VEHÍCULO").Message ?? "SIN BAJAS");

            report.Check("FLOTA: parque inactivo sin centro de control; dotación inicial (LIG-01, LIG-02, TTE-01) al constituirse, una sola vez",
                idleBeforeRoutes && issueMinute - routeMinute <= 1 && issueMinute >= 30 && issueMinute < 40
                && firstIssue.Contains("2 × CAMIONETA 4X4 (LIG-01, LIG-02), 1 × CAMIÓN 6X6 (TTE-01)"));
            report.Check("FLOTA: altas montadas en naves con indicativo correlativo; mejoras de nave, surtidor y plazas en vigor",
                state.TotalAcquired == 4 && state.Find("TTE-02") != null && state.Find("TTE-03") != null && state.Find("CIS-01") != null
                && state.Bays == 2 && Math.Abs(state.PumpRate - 30) < 1e-9 && state.Capacity == 9);
            report.Check("FLOTA: salidas de ensayo reservan y liberan unidades; cuentakilómetros, desgaste y gasóleo coherentes",
                trips >= 20 && maxAssigned >= 1 && state.Units.Sum(u => u.Odometer) > 0 && state.Units.Sum(u => u.Trips) == final.TripsOfLiving()
                && state.Units.All(u => u.Condition <= 1 && u.Condition > 0.5));
            report.Check("FLOTA: el Alto Mando abastece hasta la refinería; después reposta del depósito propio y avisa si se seca",
                state.FuelSupplied > 0 && state.FuelDrawn > 0 && dryMinutes > 0 && !state.DryAlerted
                && Math.Abs(game.Context.Counters.Get(LogisticsCounters.FleetFuel) - state.FuelDrawn) <= 80.001);
            report.Check("FLOTA: baja con desguace; los indicativos no se reutilizan", state.TotalDecommissioned == 1 && state.Find("LIG-02") == null
                && state.Find("LIG-03") != null);
            report.Check("FLOTA: un parte de flota cada 6 h; panel y tablero muestran el parque",
                reports >= FleetDays * 4 - 2 && model.Visible && model.Units.Count == state.Units.Count && dashboard.FleetText.StartsWith("FLOTA: ", StringComparison.Ordinal));
            report.Check("FLOTA: guardado el día 2 idéntico a la gemela; ausencia de 30 min reales idéntica",
                reloadMatches && offlineMatches && offlineTicks == 1800L * tps && game.ComputeStateHash() == twin.ComputeStateHash());

            // Rechazos de órdenes.
            string refusals = FleetRefusals(game, out bool refusalsOk);
            Line(refusals);
            report.Check("FLOTA: rechaza tipos sin autorización, parque completo y falta de material; cancelar devuelve lo no montado", refusalsOk);

            // Coste en régimen.
            long measured = tps * 600L;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            twin.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE CON PARQUE MÓVIL: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO");
            report.Check("FLOTA: coste estable (< 50 µs y < 64 B por ciclo)", usPerTick < 50 && bytesPerTick < 64);
            game.Dispose();
            twin.Dispose();
        }

        /// <summary>Salidas de ensayo de una partida: unidades fuera del parque y su regreso previsto.</summary>
        private sealed class FleetDrill
        {
            public readonly List<(int Serial, int ReturnMinute, double Km, double Wear, double Liters)> Out = new List<(int, int, double, double, double)>();
            public int Trips;
            public int Skipped;
            public double Km;
            public double Liters;
            public int OrdersDone;
            public int DecommissionedTrips;
            public bool Retired;

            /// <summary>Salidas completadas por las unidades que siguen en servicio.</summary>
            public int TripsOfLiving() => Trips - DecommissionedTrips;
        }

        /// <summary>
        /// Órdenes del mando en una partida, iguales en la gemela: material y mejoras, altas,
        /// refinería, salidas de ensayo cada 3 h al sector de turno, depósito seco y baja.
        /// </summary>
        private static void FleetActions(GameManager g, int minute, FleetDrill drill)
        {
            FleetState fleet = g.Context.Services.Get<FleetState>();
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            GameCatalog catalog = fleet.Catalog;
            ItemId scrap = catalog.Items.Require(ItemKeys.Scrap);
            ItemId parts = catalog.Items.Require(ItemKeys.SpareParts);
            ItemId fuel = catalog.Items.Require(ItemKeys.Fuel);

            // Regresos de las salidas de ensayo.
            for (int i = drill.Out.Count - 1; i >= 0; i--)
            {
                var trip = drill.Out[i];
                if (trip.ReturnMinute > minute) continue;
                drill.Out.RemoveAt(i);
                FleetUnit unit = fleet.Unit(trip.Serial);
                if (unit == null) continue;
                fleet.Drive(unit, trip.Km, trip.Wear);
                drill.Liters += fleet.Burn(unit, trip.Liters);
                drill.Km += trip.Km;
                fleet.Release(unit, true);
                drill.Trips++;
            }

            switch (minute)
            {
                case 40:
                    UpgradeState upgrades = g.Context.Services.Get<UpgradeState>();
                    upgrades.SetLevel("upg.yard.bulk", 8, g.Context.Modifiers);
                    upgrades.SetLevel("upg.fleet.bays", 1, g.Context.Modifiers);
                    upgrades.SetLevel("upg.fleet.pump", 1, g.Context.Modifiers);
                    upgrades.SetLevel("upg.fleet.yard", 1, g.Context.Modifiers);
                    break;
                case 42:
                    eco.Base.SetAmount(scrap, 1500);
                    eco.Base.SetAmount(parts, 100);
                    Order(g, drill, "veh.truck6x6");
                    Order(g, drill, "veh.pickup");
                    break;
                case 300:
                    eco.Base.SetAmount(scrap, 1500);
                    eco.Base.SetAmount(parts, 100);
                    Order(g, drill, "veh.truck6x6");
                    break;
                case 1440:
                    g.Context.Services.Get<UnlockState>().GrantSilently(FleetState.OwnFuelUnlock);
                    break;
                case 1450:
                    eco.Base.SetAmount(scrap, 1500);
                    eco.Base.SetAmount(parts, 100);
                    Order(g, drill, "veh.tanker");
                    break;
                case 1800:
                    // Ensayo de depósito seco: una unidad vuelve de consumo con medio depósito.
                    eco.Base.SetAmount(fuel, 0);
                    FleetUnit probe = fleet.Available(catalog.Vehicles.Require("veh.truck6x6"));
                    if (probe != null && fleet.TryAssign(probe, "ENSAYO DE CONSUMO"))
                    {
                        fleet.Burn(probe, probe.Fuel * 0.5);
                        fleet.Release(probe, false);
                    }

                    break;
                case 1900:
                    eco.Base.SetAmount(fuel, eco.Base.Capacity(fuel));
                    break;
            }

            if (minute >= 2600 && !drill.Retired)
            {
                FleetUnit retired = fleet.Find("LIG-02");
                if (retired != null && retired.Status == FleetUnitStatus.InBase)
                {
                    drill.Retired = true;
                    drill.DecommissionedTrips += retired.Trips;
                    g.Enqueue(new DecommissionVehicleCommand(retired.Serial));
                }
            }

            // Combustible de la refinería: la campaña de ensayo repone el depósito cada 4 h salvo el ensayo seco.
            if (minute > 1440 && minute % 240 == 0 && (minute < 1800 || minute >= 1900)) eco.Base.SetAmount(fuel, eco.Base.Capacity(fuel));

            // Salida de ensayo cada 3 h al sector de turno, con la unidad lista del tipo de turno.
            if (!fleet.Issued || minute % 180 != 90) return;
            RouteNetworkState routes = g.Context.Services.Get<RouteNetworkState>();
            OutpostLink target = routes.Outposts[(minute / 180) % routes.Outposts.Count];
            VehicleDefinition type = catalog.Vehicles[(minute / 180) % 2];
            FleetUnit candidate = fleet.Available(type);
            if (candidate == null)
            {
                drill.Skipped++;
                return;
            }

            RoutePlan plan = RoutePlanner.Plan(routes, routes.Base, target.Node, candidate.Definition.SpeedKmh);
            if (!plan.Reachable || plan.DistanceKm * 2 > candidate.RangeKm || !fleet.TryAssign(candidate, "ENSAYO DE RUTA A " + target.Node.Callsign))
            {
                drill.Skipped++;
                return;
            }

            double wear = 0;
            foreach (RouteEdgeState leg in plan.Legs) wear += RoadClasses.WearFactor(leg.Definition.Road) * leg.Definition.DistanceKm;
            wear /= Math.Max(1e-9, plan.DistanceKm);
            double km = plan.DistanceKm * 2;
            int back = minute + Math.Max(1, (int)Math.Ceiling(plan.Hours * 2 * 60));
            drill.Out.Add((candidate.Serial, back, km, wear, km * candidate.Definition.FuelPer100Km / 100));
        }

        private static void Order(GameManager g, FleetDrill drill, string type)
        {
            var cmd = new OrderVehicleCommand(type);
            g.Enqueue(cmd);
            drill.OrdersDone++;
        }

        private static string FleetRefusals(GameManager game, out bool ok)
        {
            int tps = game.Config.TicksPerSecond;
            FleetState fleet = game.Context.Services.Get<FleetState>();
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            ItemId scrap = fleet.Catalog.Items.Require(ItemKeys.Scrap);
            ItemId parts = fleet.Catalog.Items.Require(ItemKeys.SpareParts);
            var helo = new OrderVehicleCommand("veh.helo");
            game.Enqueue(helo);
            game.Step(1);
            eco.Base.SetAmount(scrap, 0);
            var poor = new OrderVehicleCommand("veh.pickup");
            game.Enqueue(poor);
            game.Step(1);
            eco.Base.SetAmount(scrap, 1500);
            eco.Base.SetAmount(parts, 100);
            var fill = new List<OrderVehicleCommand>();
            while (fleet.FreeSlots > 0 && fill.Count < 10)
            {
                var cmd = new OrderVehicleCommand("veh.pickup");
                game.Enqueue(cmd);
                game.Step(1);
                fill.Add(cmd);
                if (cmd.Result != FleetOrderResult.Done) break;
            }

            var full = new OrderVehicleCommand("veh.pickup");
            game.Enqueue(full);
            game.Step(1);
            double before = eco.Base.Get(scrap);
            int queued = fleet.Queue.Count;
            FleetOrder last = fleet.Queue[fleet.Queue.Count - 1];
            var cancel = new CancelVehicleOrderCommand(last.Ticket);
            game.Enqueue(cancel);
            game.Step(1);
            double refunded = eco.Base.Get(scrap) - before;
            ok = helo.Result == FleetOrderResult.Unauthorized && poor.Result == FleetOrderResult.NoMaterial
                && fill.All(c => c.Result == FleetOrderResult.Done) && full.Result == FleetOrderResult.NoCapacity
                && cancel.Result == FleetOrderResult.Done && fleet.Queue.Count == queued - 1 && refunded > 0;
            game.Step(tps);
            return "RECHAZOS: HELICÓPTERO " + FleetOrderResults.Label(helo.Result) + " · CHATARRA A CERO " + FleetOrderResults.Label(poor.Result) + " · " + fill.Count
                + " ALTAS HASTA COMPLETAR PLAZAS · ALTA ADICIONAL " + FleetOrderResults.Label(full.Result) + " · CANCELACIÓN " + FleetOrderResults.Label(cancel.Result) + ": DEVUELVE " + refunded.ToString("0.#", CultureInfo.InvariantCulture) + " KG DE CHATARRA";
        }
    }
}
