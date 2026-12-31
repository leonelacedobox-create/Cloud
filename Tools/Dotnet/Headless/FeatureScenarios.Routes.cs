using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int RouteDays = 14;

        /// <summary>
        /// 0.0.26: mapa táctico de rutas. Comprueba el catálogo contra las distancias de los
        /// sectores; contrasta el planificador con la búsqueda exhaustiva en estados aleatorios de
        /// la red; hace correr 14 días de red con la autorización de paletización (bloqueos,
        /// daños, avistamientos, zapadores, partes de 6 h), una partida gemela guardada a los 5
        /// días y una ausencia de 30 min reales; mide el riesgo de día y de noche; ejercita el
        /// cierre de rutas con desvío y aislamiento, y la prioridad de despeje; mide el coste.
        /// </summary>
        private static void RouteNetwork(Report report, ulong seed)
        {
            GameCatalog catalog = GameCatalog.LoadDefault();
            Line("MAPA TÁCTICO: " + catalog.RouteNodes.Count + " NODOS, " + catalog.Routes.Count + " RUTAS");
            foreach (RouteNodeDefinition n in catalog.RouteNodes)
            {
                Line(string.Format(CultureInfo.InvariantCulture, "  NODO {0,-4} {1,-38} {2,-8} ({3,4}, {4,4}) KM", n.Callsign, n.Name, n.Kind.ToString().ToUpperInvariant(), F(n.X), F(n.Y)));
            }

            foreach (RouteDefinition r in catalog.Routes)
            {
                Line(string.Format(CultureInfo.InvariantCulture, "  RUTA {0,-30} {1,-8} {2,5} KM  {3,-9} RIESGO BASE {4,4:0.00}  AMENAZA {5:0.00}",
                    r.Name, r.From.Callsign + "–" + r.To.Callsign, F(r.DistanceKm), RoadClasses.Label(r.Road), r.BaseRisk, r.SectorThreat));
            }

            // 1. Distancias del catálogo contra la búsqueda exhaustiva.
            GameManager drill = Program.CreateGame(seed);
            drill.Start();
            RouteNetworkState net = drill.Context.Services.Get<RouteNetworkState>();
            bool distancesMatch = true;
            foreach (SectorDefinition s in catalog.Sectors)
            {
                RouteNodeDefinition outpost = catalog.OutpostOf(s);
                double shortest = outpost == null ? double.NaN : ExhaustivePaths(net, catalog.BaseNode, outpost, false).Min(p => p.Sum(e => e.Definition.DistanceKm));
                distancesMatch &= outpost != null && Math.Abs(shortest - s.DistanceKm) < 1e-9;
                Line("  SECTOR " + s.Callsign + " " + s.Name + ": " + F(s.DistanceKm) + " KM EN SECTORES, " + F(shortest) + " KM MÍNIMOS POR LA RED");
            }

            report.Check("RUTAS: catálogo con Base Central, 3 depósitos y 6 puestos avanzados; la red reproduce la distancia de cada sector",
                catalog.RouteNodes.Count(n => n.Kind == RouteNodeKind.Base) == 1 && catalog.RouteNodes.Count(n => n.Kind == RouteNodeKind.Depot) == 3
                && catalog.RouteNodes.Count(n => n.Kind == RouteNodeKind.Outpost) == catalog.Sectors.Count && distancesMatch);

            // 2. Planificador contra búsqueda exhaustiva en estados aleatorios de la red.
            drill.Context.Services.Get<UnlockState>().GrantSilently(RouteNetworkState.Unlock);
            drill.Step(drill.Config.TicksPerSecond * 2L);
            var rng = new Random((int)(seed % int.MaxValue));
            double speed = RouteNetworkSystem.ReferenceSpeed(net);
            int compared = 0, mismatches = 0, unreachable = 0, orderViolations = 0, detours = 0;
            long planTicks = 0;
            int plans = 0;
            for (int trial = 0; trial < 120; trial++)
            {
                foreach (RouteEdgeState e in net.Edges)
                {
                    bool close = rng.NextDouble() < 0.12;
                    if (e.Closed != close) drill.Enqueue(new SetRouteClosedCommand(e.Definition.Id, close));
                    double roll = rng.NextDouble();
                    if (roll < 0.06) RouteIncidents.Block(drill.Context, net, e, 10 + rng.Next(0, 6) * 10, rng.Next(0, 5));
                    else if (roll < 0.14) RouteIncidents.Degrade(drill.Context, net, e, 60, rng.Next(0, 4));
                    if (rng.NextDouble() < 0.2) RouteIncidents.Sighting(drill.Context, net, e, rng.NextDouble() * 0.5);
                }

                drill.Step(drill.Config.TicksPerSecond * (1L + rng.Next(0, 90)));
                foreach (RouteCriterion criterion in new[] { RouteCriterion.Fastest, RouteCriterion.Balanced, RouteCriterion.Safest })
                {
                    foreach (OutpostLink link in net.Outposts)
                    {
                        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                        RoutePlan plan = RoutePlanner.Plan(net, net.Base, link.Node, speed, criterion);
                        planTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
                        plans++;
                        List<List<RouteEdgeState>> all = ExhaustivePaths(net, net.Base, link.Node, true);
                        compared++;
                        if (all.Count == 0)
                        {
                            unreachable++;
                            if (plan.Reachable) mismatches++;
                            continue;
                        }

                        double best = all.Min(p => p.Sum(e => RoutePlanner.Cost(net, e, speed, criterion)));
                        double cost = plan.Reachable ? plan.Legs.Sum(e => RoutePlanner.Cost(net, e, speed, criterion)) : double.PositiveInfinity;
                        if (Math.Abs(best - cost) > 1e-9 * Math.Max(1, best)) mismatches++;
                        if (plan.DistanceKm > link.Node.Sector.DistanceKm + 0.5) detours++;
                    }
                }

                foreach (OutpostLink link in net.Outposts)
                {
                    RoutePlan fast = RoutePlanner.Plan(net, net.Base, link.Node, speed, RouteCriterion.Fastest);
                    RoutePlan safe = RoutePlanner.Plan(net, net.Base, link.Node, speed, RouteCriterion.Safest);
                    if (fast.Reachable && (fast.Hours > safe.Hours + 1e-9 || safe.Risk > fast.Risk + 1e-9)) orderViolations++;
                }
            }

            double planUs = plans > 0 ? planTicks * 1e6 / System.Diagnostics.Stopwatch.Frequency / plans : 0;
            Line("PLANIFICADOR: " + compared + " ITINERARIOS CONTRASTADOS EN 120 ESTADOS × 3 CRITERIOS · " + mismatches + " DISCREPANCIAS · " + unreachable + " SIN RUTA · "
                + detours + " DESVÍOS · " + planUs.ToString("0.0", CultureInfo.InvariantCulture) + " µS POR ITINERARIO");
            report.Check("RUTAS: el planificador coincide con la búsqueda exhaustiva (coste mínimo y alcance) en todos los estados y criterios",
                compared == 120 * 3 * net.Outposts.Count && mismatches == 0 && unreachable > 0 && detours > 0);
            report.Check("RUTAS: SEGURA nunca más arriesgada que RÁPIDA y RÁPIDA nunca más lenta que SEGURA", orderViolations == 0);
            drill.Dispose();

            // 3. Campaña de 14 días con la autorización de paletización desde el minuto 1.
            GameManager game = Program.CreateGame(seed);
            game.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            var routeReports = new LogCounter("PARTE DE RUTAS: ");
            twin.Log.AddSink(routeReports);
            int tps = game.Config.TicksPerSecond;
            var now = new DateTime(2026, 1, 1, 6, 0, 0, DateTimeKind.Utc);
            var absence = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = true, OfflineCapHours = 24 }, () => now);
            bool lockedIdle = true, reloadMatches = false, offlineMatches = false;
            long offlineTicks = 0;
            int unlockMinute = -1, maxBlocked = 0, blockedMinutes = 0, isolatedMinutes = 0;
            double dayRisk = 0, nightRisk = 0;
            int daySamples = 0, nightSamples = 0;
            var model = new RouteMapModel();
            for (int minute = 1; minute <= RouteDays * 1440; minute++)
            {
                if (minute == 30)
                {
                    lockedIdle = game.Context.Services.Get<RouteNetworkState>().Minute == 0;
                    game.Context.Services.Get<UnlockState>().GrantSilently(DockState.Unlock);
                    twin.Context.Services.Get<UnlockState>().GrantSilently(DockState.Unlock);
                    game.Context.Services.Get<UnlockState>().GrantSilently(RouteNetworkState.Unlock);
                    twin.Context.Services.Get<UnlockState>().GrantSilently(RouteNetworkState.Unlock);
                }

                game.Step(tps);
                twin.Step(tps);
                RouteNetworkState routes = game.Context.Services.Get<RouteNetworkState>();
                if (unlockMinute < 0 && RouteNetworkSystem.IsUnlocked(game.Context)) unlockMinute = minute;
                int blocked = routes.Count(RouteStatus.Blocked);
                maxBlocked = Math.Max(maxBlocked, blocked);
                if (blocked > 0) blockedMinutes++;
                if (routes.IsolatedCount > 0) isolatedMinutes++;
                if (minute % 60 == 0 && routes.Announced)
                {
                    double sum = 0;
                    foreach (OutpostLink link in routes.Outposts)
                    {
                        RoutePlan plan = RoutePlanner.Plan(routes, routes.Base, link.Node, RouteNetworkSystem.ReferenceSpeed(routes));
                        if (plan.Reachable) sum += plan.Risk;
                    }

                    if (routes.Phase == DayPhase.Night)
                    {
                        nightRisk += sum / routes.Outposts.Count;
                        nightSamples++;
                    }
                    else if (routes.Phase == DayPhase.Day)
                    {
                        dayRisk += sum / routes.Outposts.Count;
                        daySamples++;
                    }
                }

                if (minute == 5 * 1440)
                {
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                    reloadMatches = load.Status == LoadStatus.Loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    twin.Dispose();
                    twin = load.Game;
                    twin.Log.AddSink(routeReports);
                }

                if (minute == 9 * 1440)
                {
                    absence.Save(game, SaveReason.Shutdown);
                    game.Dispose();
                    now = now.AddMinutes(30);
                    LoadOutcome load = absence.Load(cfg => Program.CreateGameUnstarted(cfg), new GameConfig());
                    game = load.Game;
                    offlineTicks = load.Offline != null ? load.Offline.Ticks : 0;
                    twin.Step(offlineTicks);
                    offlineMatches = load.Status == LoadStatus.Loaded && game.ComputeStateHash() == twin.ComputeStateHash();
                    Line("  " + (load.Offline != null ? load.Offline.Summary : "SIN PARTE DE AUSENCIA"));
                }
            }

            RouteNetworkState state = game.Context.Services.Get<RouteNetworkState>();
            double days = (state.Minute) / 1440.0;
            int reports = routeReports.Count;
            Line("CENTRO DE CONTROL CONSTITUIDO EN EL MIN " + unlockMinute + " · " + state.Minute + " MIN DE RED (" + days.ToString("0.0", CultureInfo.InvariantCulture) + " DÍAS)");
            Line("INCIDENCIAS: " + state.TotalBlocks + " BLOQUEOS (" + (state.TotalBlocks / days).ToString("0.00", CultureInfo.InvariantCulture) + "/DÍA) · "
                + state.TotalCleared + " DESPEJES · " + state.TotalDamage + " DAÑOS EN FIRME (" + (state.TotalDamage / days).ToString("0.00", CultureInfo.InvariantCulture) + "/DÍA) · "
                + state.TotalSightings + " AVISTAMIENTOS (" + (state.TotalSightings / days).ToString("0.0", CultureInfo.InvariantCulture) + "/DÍA) · "
                + F(game.Context.Counters.Get(LogisticsCounters.RouteIsolations)) + " AISLAMIENTOS");
            Line("RED CORTADA " + (blockedMinutes / 60.0).ToString("0.0", CultureInfo.InvariantCulture) + " H CON ALGÚN BLOQUEO · MÁXIMO " + maxBlocked + " A LA VEZ · "
                + (isolatedMinutes / 60.0).ToString("0.0", CultureInfo.InvariantCulture) + " H CON ALGÚN SECTOR AISLADO · " + reports + " PARTES DE RUTAS");
            double meanDay = daySamples > 0 ? dayRisk / daySamples : 0;
            double meanNight = nightSamples > 0 ? nightRisk / nightSamples : 0;
            Line("RIESGO MEDIO DE ITINERARIO A LOS SECTORES: DÍA " + RouteNetworkSystem.Percent(meanDay) + " · NOCHE " + RouteNetworkSystem.Percent(meanNight));
            model.Refresh(game);
            Line(model.StatusText);
            Line(model.ReferenceText);
            Line(model.EngineersText);
            foreach (SectorRouteRow row in model.Sectors) Line("  " + row.Callsign + " " + row.Name + ": " + row.Path + " · " + row.Text);
            Line(model.SummaryText);
            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(game);
            Line(dashboard.RoutesText);
            Line(game.Log.FindLatestContaining("PARTE DE RUTAS: ").Message ?? string.Empty);

            report.Check("RUTAS: centro de control inactivo sin autorización; se constituye tras la paletización", lockedIdle && unlockMinute >= 30 && unlockMinute < 40);
            report.Check("RUTAS: 14 días con bloqueos (0,3–3/día), daños de firme y avistamientos; un parte cada 6 h",
                state.TotalBlocks / days >= 0.3 && state.TotalBlocks / days <= 3 && state.TotalDamage > 0 && state.TotalSightings / days > 5
                && reports >= (int)(days * 4) - 1);
            report.Check("RUTAS: los zapadores despejan los bloqueos (despejes = bloqueos salvo los abiertos al cierre)",
                state.TotalCleared + state.Count(RouteStatus.Blocked) == state.TotalBlocks && state.TotalCleared > 0);
            report.Check("RUTAS: de noche el riesgo medio de itinerario a los sectores es mayor que de día", meanNight > meanDay * 1.3 && daySamples > 0 && nightSamples > 0);
            report.Check("RUTAS: mapa, itinerarios y tablero muestran la red", model.Visible && model.Edges.Count == catalog.Routes.Count && model.Sectors.Count == 6
                && dashboard.RoutesText.StartsWith("RUTAS: ", StringComparison.Ordinal));
            report.Check("RUTAS: guardado a los 5 días idéntico a la gemela; ausencia de 30 min reales idéntica (30 h de red)",
                reloadMatches && offlineMatches && offlineTicks == 1800L * tps && game.ComputeStateHash() == twin.ComputeStateHash());

            // 4. Órdenes del mando: desvío, aislamiento, restablecimiento y prioridad de despeje.
            RouteOrders orders = RouteOrdersDrill(game);
            Line(orders.Detour);
            Line(orders.Isolated);
            Line(orders.Restored);
            Line(orders.Priority);
            report.Check("RUTAS: cerrar el acceso al puente desvía PN por el canal; cerrar sus tres accesos lo aísla y reabrir lo restablece",
                orders.DetourPath == "BC › PN" && orders.WasIsolated && orders.RestoredPath == "BC › DIN › PN");
            report.Check("RUTAS: con dos bloqueos, la sección de zapadores pasa al priorizado por el mando y lo despeja primero", orders.PriorityHonoured);

            // 5. Coste de la red en régimen (la partida a los 14 días).
            long measured = tps * 600L;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            twin.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE CON RED DE RUTAS: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture)
                + " B/CICLO · ITINERARIO " + planUs.ToString("0.0", CultureInfo.InvariantCulture) + " µS");
            report.Check("RUTAS: coste estable (< 50 µs y < 64 B por ciclo; itinerario < 50 µs)", usPerTick < 50 && bytesPerTick < 64 && planUs < 50);
            game.Dispose();
            twin.Dispose();
        }

        /// <summary>Resultado del ejercicio de órdenes sobre la red.</summary>
        private sealed class RouteOrders
        {
            public string Detour = string.Empty;
            public string DetourPath = string.Empty;
            public string Isolated = string.Empty;
            public bool WasIsolated;
            public string Restored = string.Empty;
            public string RestoredPath = string.Empty;
            public string Priority = string.Empty;
            public bool PriorityHonoured;
        }

        private static RouteOrders RouteOrdersDrill(GameManager game)
        {
            int tps = game.Config.TicksPerSecond;
            RouteNetworkState net = game.Context.Services.Get<RouteNetworkState>();
            var result = new RouteOrders();
            RouteNodeDefinition pn = net.Catalog.RouteNodes.Require("node.outpost_pn");
            double speed = RouteNetworkSystem.ReferenceSpeed(net);

            // Se reabren las rutas que estuvieran cerradas y se espera a una red sin bloqueos en el norte.
            foreach (RouteEdgeState e in net.Edges)
            {
                if (e.Closed) game.Enqueue(new SetRouteClosedCommand(e.Definition.Id, false));
            }

            for (int i = 0; i < 48 * 60 && (net.Edge("rt.bridge").Status == RouteStatus.Blocked || net.Edge("rt.n1").Status == RouteStatus.Blocked
                || net.Edge("rt.canal").Status == RouteStatus.Blocked || net.Edge("rt.riverside").Status == RouteStatus.Blocked || net.Edge("rt.station").Status == RouteStatus.Blocked); i++)
            {
                game.Step(tps);
            }

            game.Enqueue(new SetRouteCriterionCommand(RouteCriterion.Fastest));
            game.Enqueue(new SetRouteClosedCommand("rt.bridge", true));
            game.Step(tps);
            RoutePlan detour = RoutePlanner.Plan(net, net.Base, pn, speed);
            result.DetourPath = detour.Path;
            result.Detour = "CIERRE DEL ACCESO AL PUENTE: PN POR " + detour.Path + ", " + RouteNetworkSystem.Km(detour.DistanceKm);
            game.Enqueue(new SetRouteClosedCommand("rt.canal", true));
            game.Enqueue(new SetRouteClosedCommand("rt.riverside", true));
            game.Step(tps * 2L);
            result.WasIsolated = net.Outpost(pn).Isolated;
            result.Isolated = game.Log.FindLatestContaining("SECTOR PUENTE NORTE (PN) SIN RUTA").Message ?? "SIN AVISO DE AISLAMIENTO";
            game.Enqueue(new SetRouteClosedCommand("rt.bridge", false));
            game.Enqueue(new SetRouteClosedCommand("rt.canal", false));
            game.Enqueue(new SetRouteClosedCommand("rt.riverside", false));
            game.Step(tps * 2L);
            result.RestoredPath = net.Outpost(pn).Isolated ? "SIN RUTA" : RoutePlanner.Plan(net, net.Base, pn, speed).Path;
            result.Restored = game.Log.FindLatestContaining("RUTA TERRESTRE A PUENTE NORTE RESTABLECIDA").Message ?? "SIN AVISO DE RESTABLECIMIENTO";

            // Prioridad: dos bloqueos nuevos; el mando prioriza el segundo.
            game.Context.Modifiers.ClearSource("test.engineers");
            for (int i = 0; i < 48 * 60 && net.Count(RouteStatus.Blocked) > 0; i++) game.Step(tps);
            RouteIncidents.Block(game.Context, net, net.Edge("rt.south_ring"), 120, 0);
            game.Step(tps * 3L);
            RouteIncidents.Block(game.Context, net, net.Edge("rt.ring"), 60, 1);
            game.Step(tps * 3L);
            bool oldestFirst = net.Edge("rt.south_ring").Clearing && !net.Edge("rt.ring").Clearing;
            var order = new PrioritizeClearingCommand("rt.ring");
            game.Enqueue(order);
            game.Step(tps * 2L);
            bool switched = net.Edge("rt.ring").Clearing && !net.Edge("rt.south_ring").Clearing;
            for (int i = 0; i < 6 * 60 && net.Edge("rt.ring").Status == RouteStatus.Blocked; i++) game.Step(tps);
            bool ringFirst = net.Edge("rt.ring").Status != RouteStatus.Blocked && net.Edge("rt.south_ring").Status == RouteStatus.Blocked;
            result.PriorityHonoured = oldestFirst && order.Result == RouteOrderResult.Done && switched && ringFirst;
            result.Priority = "PRIORIDAD DE DESPEJE: " + (oldestFirst ? "PRIMERO EL MÁS ANTIGUO" : "ORDEN INESPERADO") + " · " + (switched ? "PASA AL PRIORIZADO" : "NO PASA")
                + " · " + (ringFirst ? "RONDA URBANA DESPEJADA ANTES QUE LA CIRCUNVALACIÓN SUR" : "ORDEN DE DESPEJE INCORRECTO");
            return result;
        }

        /// <summary>Todos los caminos simples entre dos nodos (transitables o no).</summary>
        private static List<List<RouteEdgeState>> ExhaustivePaths(RouteNetworkState net, RouteNodeDefinition from, RouteNodeDefinition to, bool passableOnly)
        {
            var result = new List<List<RouteEdgeState>>();
            var visited = new HashSet<RouteNodeDefinition> { from };
            var path = new List<RouteEdgeState>();
            void Walk(RouteNodeDefinition at)
            {
                if (at == to)
                {
                    result.Add(new List<RouteEdgeState>(path));
                    return;
                }

                foreach (RouteEdgeState e in net.EdgesOf(at))
                {
                    // Sin filtro de tránsito, la red principal del catálogo (las vías secundarias, 0.0.37, nacen sin abrir).
                    if (passableOnly ? !e.Passable : e.Definition.Secondary) continue;
                    RouteNodeDefinition next = e.Definition.Other(at);
                    if (!visited.Add(next)) continue;
                    path.Add(e);
                    Walk(next);
                    path.RemoveAt(path.Count - 1);
                    visited.Remove(next);
                }
            }

            Walk(from);
            return result;
        }

        /// <summary>Cuenta los partes que contienen un fragmento según se emiten.</summary>
        private sealed class LogCounter : ILogSink
        {
            private readonly string _fragment;

            public LogCounter(string fragment)
            {
                _fragment = fragment;
            }

            public int Count { get; private set; }

            public void Write(in LogEntry entry)
            {
                if (entry.Message != null && entry.Message.IndexOf(_fragment, StringComparison.Ordinal) >= 0) Count++;
            }
        }
    }
}
