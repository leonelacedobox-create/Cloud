using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Map;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.26: mapa táctico de rutas, centro de control, planificador e incidencias en ruta.</summary>
    public sealed class RouteNetworkTests
    {
        private GameManager _game;
        private RouteNetworkState _routes;
        private GameCatalog _catalog;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _routes = _game.Context.Services.Get<RouteNetworkState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private void Grant() => _game.Context.Services.Get<UnlockState>().GrantSilently(RouteNetworkState.Unlock);

        private void Minutes(int minutes) => _game.Step((long)minutes * _tps);

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private bool Logged(string text) => _game.Log.FindLatestContaining(text).IsValid;

        private RouteEdgeState Edge(string id) => _routes.Edge(id);

        private RouteNodeDefinition Node(string id) => _catalog.RouteNodes.Require(id);

        private static InMemoryCatalogSource ProjectCopy() => new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));

        /// <summary>Todos los caminos simples transitables entre dos nodos (búsqueda exhaustiva).</summary>
        private static List<List<RouteEdgeState>> AllPaths(RouteNetworkState net, RouteNodeDefinition from, RouteNodeDefinition to, bool passableOnly)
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
                    if (passableOnly && !e.Passable) continue;
                    RouteNodeDefinition next = e.Definition.Other(at);
                    if (visited.Contains(next)) continue;
                    visited.Add(next);
                    path.Add(e);
                    Walk(next);
                    path.RemoveAt(path.Count - 1);
                    visited.Remove(next);
                }
            }

            Walk(from);
            return result;
        }

        [Test]
        public void CatalogDefinesTheTacticalRouteMapConsistentWithSectors()
        {
            Assert.AreEqual(10, _catalog.RouteNodes.Count);
            Assert.AreEqual(22, _catalog.Routes.Count);
            Assert.AreEqual(17, _catalog.MainRoutes, "Red principal; las otras 5 son vías secundarias por abrir (0.0.37).");
            Assert.AreEqual(5, _catalog.Routes.Count(r => r.Secondary));
            Assert.AreEqual("node.base", _catalog.BaseNode.Id);
            Assert.AreEqual(1, _catalog.RouteNodes.Count(n => n.Kind == RouteNodeKind.Base));
            Assert.AreEqual(3, _catalog.RouteNodes.Count(n => n.Kind == RouteNodeKind.Depot));
            Assert.AreEqual(6, _catalog.RouteNodes.Count(n => n.Kind == RouteNodeKind.Outpost));
            StringAssert.Contains("10 NODOS DE RUTA, 17 RUTAS", _catalog.Summary());
            foreach (SectorDefinition sector in _catalog.Sectors)
            {
                RouteNodeDefinition outpost = _catalog.OutpostOf(sector);
                Assert.IsNotNull(outpost, sector.Id);
                Assert.AreEqual(sector.Callsign, outpost.Callsign);
                double shortest = AllPaths(_routes, _catalog.BaseNode, outpost, false).Where(p => p.All(e => !e.Definition.Secondary)).Min(p => p.Sum(e => e.Definition.DistanceKm));
                Assert.AreEqual(sector.DistanceKm, shortest, 1e-9, "La red principal reproduce la distancia del sector " + sector.Id);
            }

            foreach (RouteDefinition r in _catalog.Routes)
            {
                Assert.LessOrEqual(r.From.StraightKm(r.To), r.DistanceKm + 1e-9, r.Id);
                Assert.Greater(r.BaseRisk, 0, r.Id);
                Assert.AreSame(r, _catalog.Routes[r.Index]);
            }

            Assert.AreEqual(1.8, Edge("rt.containment").Definition.SectorThreat, 1e-12, "La ruta toma la amenaza del sector más expuesto que toca.");
            Assert.AreEqual(1.0, Edge("rt.n1").Definition.SectorThreat, 1e-12);
        }

        [Test]
        public void CatalogRejectsRouteMapsThatContradictSectorsOrAreBroken()
        {
            InMemoryCatalogSource src = ProjectCopy();
            JsonObject routes = JsonReader.ParseObject(src.Get(CatalogDocuments.Routes));
            JsonArray entries = routes.GetArray("entries");
            for (int i = 0; i < entries.Count; i++)
            {
                var o = (JsonObject)entries[i];
                if (o.GetString("id") == "rt.bridge") o.Set("distanceKm", 12.0);
            }

            entries.Add(new JsonObject().Set("id", "rt.dup").Set("name", "DUPLICADA").Set("from", "node.depot_north").Set("to", "node.base")
                .Set("distanceKm", 11.0).Set("road", "Road").Set("risk", 0.02).Set("order", 999));
            src.Set(CatalogDocuments.Routes, JsonWriter.Write(routes));

            JsonObject nodes = JsonReader.ParseObject(src.Get(CatalogDocuments.RouteNodes));
            JsonArray nodeEntries = nodes.GetArray("entries");
            for (int i = 0; i < nodeEntries.Count; i++)
            {
                var o = (JsonObject)nodeEntries[i];
                if (o.GetString("id") == "node.depot_south") o.Set("x", 40.0);
                if (o.GetString("id") == "node.outpost_ce") o.Set("callsign", "CX");
            }

            src.Set(CatalogDocuments.RouteNodes, JsonWriter.Write(nodes));
            var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            Assert.IsTrue(ex.Errors.Any(e => e.Contains("node.outpost_pn") && e.Contains("ruta mínima")), ex.Message);
            Assert.IsTrue(ex.Errors.Any(e => e.Contains("tramo repetido")), ex.Message);
            Assert.IsTrue(ex.Errors.Any(e => e.Contains("línea recta")), ex.Message);
            Assert.IsTrue(ex.Errors.Any(e => e.Contains("node.outpost_ce") && e.Contains("indicativo")), ex.Message);

            // Un puesto avanzado sin sector deja al sector sin puesto.
            InMemoryCatalogSource orphan = ProjectCopy();
            JsonObject n2 = JsonReader.ParseObject(orphan.Get(CatalogDocuments.RouteNodes));
            JsonArray n2Entries = n2.GetArray("entries");
            for (int i = 0; i < n2Entries.Count; i++)
            {
                var o = (JsonObject)n2Entries[i];
                if (o.GetString("id") == "node.outpost_ad")
                {
                    o.Set("kind", "Depot");
                    o.Remove("sector");
                }
            }

            orphan.Set(CatalogDocuments.RouteNodes, JsonWriter.Write(n2));
            var ex2 = Assert.Throws<CatalogException>(() => GameCatalog.Load(orphan));
            Assert.IsTrue(ex2.Errors.Any(e => e.Contains("sec.airfield") && e.Contains("no tiene puesto avanzado")), ex2.Message);
        }

        [Test]
        public void ControlCentreOpensWithTheFirstLineAndBoxesAndStaysIdleUntilThen()
        {
            Minutes(30);
            Assert.AreEqual(0, _routes.Minute);
            Assert.IsFalse(_routes.Announced);
            Assert.AreEqual(RouteOrderResult.Locked, Run(new SetRouteClosedCommand("rt.n1", true)).Result);
            var model = new RouteMapModel();
            model.Refresh(_game);
            Assert.IsFalse(model.Visible);
            Assert.AreEqual(string.Empty, RouteMapModel.DashboardText(_game));

            // 0.0.86: el centro de rutas ya no espera a la paletización; basta la primera línea y 8 cajas.
            _game.Context.Counters.Add("prod.boxes", 8);
            Minutes(3);
            Assert.IsFalse(_game.Context.Services.Get<UnlockState>().IsUnlocked(RouteNetworkState.Unlock), "Sin línea de producción no hay centro de rutas.");
            _game.Context.Counters.Add("ind.lines.built", 1);
            Minutes(3);
            Assert.IsTrue(_game.Context.Services.Get<UnlockState>().IsUnlocked(RouteNetworkState.Unlock), "La red de rutas sigue a la primera línea y a las primeras cajas.");
            Assert.IsFalse(_game.Context.Services.Get<UnlockState>().IsUnlocked(DockState.Unlock), "Sin paletización.");
            Minutes(2);
            Assert.IsTrue(_routes.Announced);
            Assert.Greater(_routes.Minute, 0);
            Assert.IsTrue(Logged("CENTRO DE CONTROL DE RUTAS EN SERVICIO: 17 RUTAS Y 6 PUESTOS AVANZADOS"));

            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            Assert.AreEqual(10, model.Nodes.Count);
            Assert.AreEqual(22, model.Edges.Count, "El mapa muestra también las vías secundarias sin abrir.");
            Assert.AreEqual(5, model.Edges.Count(e => e.Unopened));
            Assert.AreEqual(6, model.Sectors.Count);
            SectorRouteRow pn = model.Sectors.Single(s => s.Callsign == "PN");
            Assert.AreEqual("BC › DIN › PN", pn.Path);
            StringAssert.StartsWith("18 KM · ", pn.Text);
            Assert.IsFalse(pn.Detour);
            SectorRouteRow ce = model.Sectors.Single(s => s.Callsign == "CE");
            Assert.AreEqual("BC › DIE › ZI › CE", ce.Path);
            Assert.AreEqual(RouteCriterion.Balanced, model.Criterion);
            StringAssert.Contains("CAMIÓN 6X6 (55 KM/H)", model.ReferenceText);
            StringAssert.Contains("17 ABIERTAS", model.StatusText);
            StringAssert.Contains("SIN BLOQUEOS QUE DESPEJAR", model.EngineersText);
            Assert.IsTrue(model.Nodes.All(n => n.X >= 0 && n.X <= 1 && n.Y >= 0 && n.Y <= 1));
            Assert.AreEqual(0, model.Nodes.Single(n => n.Id == "node.base").X, 0.5, "Base Central queda dentro del plano.");
            Assert.IsTrue(model.Edges.Single(e => e.Id == "rt.bridge").OnRoute);
            Assert.IsFalse(model.Edges.Single(e => e.Id == "rt.salt_flats").OnRoute);
            StringAssert.StartsWith("RUTAS: 17/17 TRANSITABLES", RouteMapModel.DashboardText(_game));
            Assert.IsFalse(RouteMapModel.DashboardAlert(_game));
        }

        [Test]
        public void ModelKeepsWhatItComposedUntilARouteGetsHostile()
        {
            // Desde la 0.0.86 de la base, el centro de rutas abre con la primera línea y las primeras cajas, no con el muelle.
            Grant();
            Minutes(5);
            var model = new RouteMapModel();
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            RouteEdgeView edge = model.Edges.Single(e => e.Id == "rt.n1");
            string risk = edge.RiskText, status = model.StatusText;
            Assert.IsFalse(edge.Hostile);
            int compositions = model.Compositions;
            model.Refresh(_game);
            Assert.AreEqual(compositions, model.Compositions, "Sin ciclo ni orden de por medio, el mapa no recompone.");
            Assert.AreSame(risk, edge.RiskText, "Sin ciclo ni orden de por medio, el mapa conserva lo que compuso.");
            Assert.AreSame(status, model.StatusText);

            // La actividad enemiga de un tramo sube sin revisión de la red: el mapa la muestra.
            _routes.RaiseActivity(_routes.Edge("rt.n1"), 0.9);
            model.Refresh(_game);
            edge = model.Edges.Single(e => e.Id == "rt.n1");
            Assert.IsTrue(edge.Hostile);
            Assert.AreNotEqual(risk, edge.RiskText);
        }

        [Test]
        public void PlannerMatchesExhaustiveSearchForEveryCriterionAndNetworkState()
        {
            Grant();
            Minutes(2);
            double speed = RouteNetworkSystem.ReferenceSpeed(_routes);
            Action check = () =>
            {
                foreach (RouteCriterion criterion in new[] { RouteCriterion.Fastest, RouteCriterion.Balanced, RouteCriterion.Safest })
                {
                    foreach (OutpostLink link in _routes.Outposts)
                    {
                        RoutePlan plan = RoutePlanner.Plan(_routes, _routes.Base, link.Node, speed, criterion);
                        List<List<RouteEdgeState>> all = AllPaths(_routes, _routes.Base, link.Node, true);
                        Assert.AreEqual(all.Count > 0, plan.Reachable, link.Node.Id);
                        if (!plan.Reachable) continue;
                        double best = all.Min(p => p.Sum(e => RoutePlanner.Cost(_routes, e, speed, criterion)));
                        double cost = plan.Legs.Sum(e => RoutePlanner.Cost(_routes, e, speed, criterion));
                        Assert.AreEqual(best, cost, 1e-9 * Math.Max(1, best), criterion + " " + link.Node.Id);
                        Assert.AreEqual(plan.Legs.Sum(e => e.Definition.DistanceKm), plan.DistanceKm, 1e-9);
                        double safe = plan.Legs.Aggregate(1.0, (acc, e) => acc * (1 - _routes.Risk(e)));
                        Assert.AreEqual(1 - safe, plan.Risk, 1e-12);
                        Assert.AreEqual(_routes.Base, plan.Nodes[0]);
                        Assert.AreEqual(link.Node, plan.Nodes[plan.Nodes.Count - 1]);
                    }
                }

                foreach (OutpostLink link in _routes.Outposts)
                {
                    RoutePlan fast = RoutePlanner.Plan(_routes, _routes.Base, link.Node, speed, RouteCriterion.Fastest);
                    RoutePlan safe = RoutePlanner.Plan(_routes, _routes.Base, link.Node, speed, RouteCriterion.Safest);
                    if (!fast.Reachable) continue;
                    Assert.LessOrEqual(fast.Hours, safe.Hours + 1e-9, link.Node.Id);
                    Assert.LessOrEqual(safe.Risk, fast.Risk + 1e-9, link.Node.Id);
                }
            };

            check();
            RoutePlan pn = RoutePlanner.Plan(_routes, _routes.Base, Node("node.outpost_pn"), speed, RouteCriterion.Fastest);
            Assert.AreEqual("BC › DIN › PN", pn.Path);
            Assert.AreEqual(18, pn.DistanceKm, 1e-9);
            Assert.AreEqual(10 / 55.0 + 8 / (55.0 * 0.8), pn.Hours, 1e-9);

            RouteIncidents.Block(_game.Context, _routes, Edge("rt.industrial"), 240, 0);
            RouteIncidents.Degrade(_game.Context, _routes, Edge("rt.n2"), 600, 1);
            for (int i = 0; i < 4; i++) RouteIncidents.Sighting(_game.Context, _routes, Edge("rt.containment"), RouteNetworkState.SightingActivity);
            check();
            Assert.AreEqual(RouteOrderResult.Done, Run(new SetRouteClosedCommand("rt.a3", true)).Result);
            Assert.AreEqual(RouteOrderResult.Done, Run(new SetRouteClosedCommand("rt.n1", true)).Result);
            check();
            RoutePlan hc = RoutePlanner.Plan(_routes, _routes.Base, Node("node.outpost_hc"), speed, RouteCriterion.Fastest);
            Assert.IsTrue(hc.Reachable, "Sin las autovías norte y este, el hospital se alcanza por el sur o por el canal.");
            Assert.IsFalse(hc.Legs.Any(e => e.Definition.Id == "rt.a3" || e.Definition.Id == "rt.n1"));
            _game.Step(_tps * 60 * 4);
            check();
        }

        [Test]
        public void ConnectivityAndPlansShareTheSearchBuffersWithoutMixingResults()
        {
            // 0.0.96: Connected y Plan recorren con los búferes de la red. Alternados, para todo par
            // de nodos y sin cada ruta, dan lo mismo que un recorrido independiente.
            Grant();
            Minutes(2);
            double speed = RouteNetworkSystem.ReferenceSpeed(_routes);
            Action check = () =>
            {
                foreach (RouteNodeDefinition from in _catalog.RouteNodes)
                {
                    foreach (RouteNodeDefinition to in _catalog.RouteNodes)
                    {
                        bool reachable = Reachable(from, to, null);
                        RoutePlan plan = RoutePlanner.Plan(_routes, from, to, speed, RouteCriterion.Balanced);
                        Assert.AreEqual(reachable, RoutePlanner.Connected(_routes, from, to), from.Id + " → " + to.Id);
                        Assert.AreEqual(reachable, plan.Reachable, from.Id + " → " + to.Id);
                        foreach (RouteEdgeState without in _routes.Edges)
                        {
                            Assert.AreEqual(Reachable(from, to, without), RoutePlanner.Connected(_routes, from, to, null, without),
                                from.Id + " → " + to.Id + " sin " + without.Definition.Id);
                        }
                    }
                }
            };

            check();
            Run(new SetRouteClosedCommand("rt.bridge", true));
            Run(new SetRouteClosedCommand("rt.canal", true));
            check();
            Run(new SetRouteClosedCommand("rt.riverside", true));
            check();
        }

        /// <summary>Recorrido independiente del planificador, con sus propias colecciones.</summary>
        private bool Reachable(RouteNodeDefinition from, RouteNodeDefinition to, RouteEdgeState without)
        {
            var seen = new HashSet<RouteNodeDefinition> { from };
            var queue = new Queue<RouteNodeDefinition>();
            queue.Enqueue(from);
            while (queue.Count > 0)
            {
                RouteNodeDefinition at = queue.Dequeue();
                if (at == to) return true;
                foreach (RouteEdgeState e in _routes.EdgesOf(at))
                {
                    if (e == without || !e.Passable) continue;
                    RouteNodeDefinition next = e.Definition.Other(at);
                    if (seen.Add(next)) queue.Enqueue(next);
                }
            }

            return false;
        }

        [Test]
        public void PlanIntoGivesThePlansItineraryAndSumsInTheListsItIsGiven()
        {
            // 0.0.96: el mapa pide el itinerario sin crear el plan. Para todo par de nodos, todo criterio y la red
            // abierta, con cortes, daños, avistamientos y cierres, da los mismos nodos, tramos, kilómetros, horas
            // y riesgo, bit a bit, en las mismas listas de cada vez.
            Grant();
            Minutes(2);
            double speed = RouteNetworkSystem.ReferenceSpeed(_routes);
            var nodes = new List<RouteNodeDefinition> { _catalog.BaseNode };
            var legs = new List<RouteEdgeState> { _routes.Edges[0] };
            int reachable = 0, unreachable = 0;
            Action check = () =>
            {
                foreach (RouteCriterion criterion in new[] { RouteCriterion.Fastest, RouteCriterion.Balanced, RouteCriterion.Safest })
                {
                    foreach (RouteNodeDefinition from in _catalog.RouteNodes)
                    {
                        foreach (RouteNodeDefinition to in _catalog.RouteNodes)
                        {
                            RoutePlan plan = RoutePlanner.Plan(_routes, from, to, speed, criterion);
                            bool found = RoutePlanner.PlanInto(_routes, from, to, speed, criterion, nodes, legs, out double km, out double hours, out double risk);
                            string where = criterion + " " + from.Id + " → " + to.Id;
                            Assert.AreEqual(plan.Reachable, found, where);
                            CollectionAssert.AreEqual(plan.Nodes.ToList(), nodes, where);
                            CollectionAssert.AreEqual(plan.Legs.ToList(), legs, where);
                            Assert.AreEqual(BitConverter.DoubleToInt64Bits(plan.DistanceKm), BitConverter.DoubleToInt64Bits(km), where);
                            Assert.AreEqual(BitConverter.DoubleToInt64Bits(plan.Hours), BitConverter.DoubleToInt64Bits(hours), where);
                            Assert.AreEqual(BitConverter.DoubleToInt64Bits(plan.Risk), BitConverter.DoubleToInt64Bits(risk), where);
                            if (found) reachable++;
                            else unreachable++;
                        }
                    }
                }
            };

            check();
            RouteIncidents.Block(_game.Context, _routes, Edge("rt.industrial"), 240, 0);
            RouteIncidents.Degrade(_game.Context, _routes, Edge("rt.n2"), 600, 1);
            for (int i = 0; i < 4; i++) RouteIncidents.Sighting(_game.Context, _routes, Edge("rt.containment"), RouteNetworkState.SightingActivity);
            check();
            Run(new SetRouteClosedCommand("rt.bridge", true));
            Run(new SetRouteClosedCommand("rt.canal", true));
            Run(new SetRouteClosedCommand("rt.riverside", true));
            check();
            Assert.Greater(reachable, 0);
            Assert.Greater(unreachable, 0, "Con los cierres algún nodo queda sin ruta: sin plan, las listas quedan vacías.");
        }

        /// <summary>La situación de una ruta como la concatenaba la 0.0.86.</summary>
        internal static string OldStatusOf(RouteEdgeState e)
        {
            if (!e.Opened) return "VÍA SECUNDARIA SIN ABRIR: PENDIENTE DE OBRA DE APERTURA";
            string physical;
            switch (e.Status)
            {
                case RouteStatus.Degraded:
                    physical = "FIRME DAÑADO: " + RouteNetworkState.DamageCauses[e.Cause] + " · REPARACIÓN " + RouteNetworkSystem.Hours(e.RepairMinutes);
                    break;
                case RouteStatus.Blocked:
                    physical = "BLOQUEADA: " + RouteNetworkState.BlockCauses[e.Cause] + " · DESPEJE " + OldF0(e.ClearFraction * 100) + " % · RESTAN "
                        + RouteNetworkSystem.Hours(e.ClearMinutes) + (e.Clearing ? " (ZAPADORES TRABAJANDO)" : " (EN ESPERA DE ZAPADORES)");
                    break;
                default:
                    physical = "ABIERTA";
                    break;
            }

            return e.Closed ? "CERRADA POR EL MANDO · " + physical : physical;
        }

        private static string OldF0(double v) => v.ToString("0", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>Los textos del mapa de rutas como los concatenaba la 0.0.86, a partir del estado de la red.</summary>
        private static List<string> OldRouteTexts(RouteNetworkState state)
        {
            var texts = new List<string>();
            double speed = RouteNetworkSystem.ReferenceSpeed(state);
            foreach (RouteNodeDefinition d in state.Catalog.RouteNodes)
            {
                texts.Add(d.Name + (string.IsNullOrEmpty(d.Description) ? string.Empty : ": " + d.Description.ToUpperInvariant()));
            }

            foreach (OutpostLink link in state.Outposts)
            {
                RouteNodeDefinition node = link.Node;
                RoutePlan plan = RoutePlanner.Plan(state, state.Base, node, speed);
                if (!plan.Reachable)
                {
                    texts.Add("SIN RUTA");
                    texts.Add("SIN RUTA TERRESTRE DESDE BASE CENTRAL");
                    continue;
                }

                double minimum = node.Sector != null ? node.Sector.DistanceKm : plan.DistanceKm;
                bool detour = plan.DistanceKm > minimum + 0.5, shortcut = plan.DistanceKm < minimum - 0.5;
                texts.Add(plan.Path);
                texts.Add(RouteNetworkSystem.Km(plan.DistanceKm) + " · " + RouteNetworkSystem.Hours(plan.Hours * 60) + " · RIESGO " + RouteNetworkSystem.Percent(plan.Risk)
                    + (detour ? " · DESVÍO +" + RouteNetworkSystem.Km(plan.DistanceKm - minimum) : string.Empty)
                    + (shortcut ? " · ATAJO POR VÍA SECUNDARIA −" + RouteNetworkSystem.Km(minimum - plan.DistanceKm) : string.Empty));
            }

            foreach (RouteEdgeState e in state.Edges)
            {
                RouteDefinition d = e.Definition;
                texts.Add(d.From.Callsign + "–" + d.To.Callsign);
                texts.Add(RoadClasses.Label(e.Road) + " · " + RouteNetworkSystem.Km(d.DistanceKm) + (e.Road != d.Road ? " · AFIRMADA" : string.Empty)
                    + (e.Fortification < 1 - 1e-9 ? " · PUESTOS DE CONTROL" : string.Empty));
                texts.Add(OldStatusOf(e));
                texts.Add("RIESGO " + RouteNetworkSystem.Percent(state.Risk(e)) + (e.Activity >= 0.05 ? " · ACTIVIDAD HOSTIL " + OldF0(e.Activity * 100) + " %" : string.Empty));
            }

            int blocked = state.Count(RouteStatus.Blocked), isolated = state.IsolatedCount, closed = state.ClosedCount, unopened = state.UnopenedCount;
            texts.Add(state.Count(RouteStatus.Open) + " ABIERTAS · " + state.Count(RouteStatus.Degraded) + " DEGRADADAS · " + blocked + " BLOQUEADAS"
                + (closed > 0 ? " · " + closed + " CERRADAS POR EL MANDO" : string.Empty)
                + (unopened > 0 ? " · " + unopened + (unopened == 1 ? " VÍA SECUNDARIA SIN ABRIR" : " VÍAS SECUNDARIAS SIN ABRIR") : string.Empty)
                + (isolated > 0 ? " · " + isolated + " SECTOR(ES) SIN RUTA" : string.Empty)
                + " · " + state.Phase.ToLabel() + ": RIESGO ×" + RouteNetworkState.PhaseRisk(state.Phase).ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture));
            VehicleDefinition reference = RoutePlanner.ReferenceVehicle(state.Catalog.Vehicles);
            texts.Add((reference != null ? "TIEMPOS PARA " + reference.Name + " (" + OldF0(reference.SpeedKmh) + " KM/H)" : "TIEMPOS PARA 50 KM/H")
                + " · CRITERIO " + RoutePlanner.Label(state.Criterion));
            string head = "ZAPADORES (" + state.Engineers + (state.Engineers == 1 ? " SECCIÓN" : " SECCIONES") + "): ";
            var working = new System.Text.StringBuilder();
            int waiting = 0;
            foreach (RouteEdgeState e in state.Edges)
            {
                if (e.Status != RouteStatus.Blocked) continue;
                if (!e.Clearing)
                {
                    waiting++;
                    continue;
                }

                if (working.Length > 0) working.Append(" · ");
                working.Append("DESPEJANDO ").Append(RouteNetworkSystem.Label(e)).Append(' ').Append(OldF0(e.ClearFraction * 100)).Append(" %, RESTAN ")
                    .Append(RouteNetworkSystem.Hours(e.ClearMinutes));
                if (state.ClearingPriority == e) working.Append(" (PRIORIDAD DEL MANDO)");
            }

            if (working.Length == 0 && waiting == 0) texts.Add(head + "SIN BLOQUEOS QUE DESPEJAR");
            else
            {
                if (working.Length == 0) working.Append("SIN TAREA");
                texts.Add(head + working + (waiting > 0 ? " · " + waiting + " BLOQUEO(S) EN COLA" : string.Empty));
            }

            texts.Add("EN CAMPAÑA: " + state.TotalBlocks + " BLOQUEOS · " + state.TotalCleared + " DESPEJES · " + state.TotalDamage + " DAÑOS EN FIRME · "
                + state.TotalSightings + " AVISTAMIENTOS");
            return texts;
        }

        /// <summary>Las rutas por las que pasa el itinerario de algún sector, en el orden de la red.</summary>
        private static List<string> OldOnRoute(RouteNetworkState state)
        {
            double speed = RouteNetworkSystem.ReferenceSpeed(state);
            var legs = new HashSet<RouteEdgeState>();
            foreach (OutpostLink link in state.Outposts)
            {
                RoutePlan plan = RoutePlanner.Plan(state, state.Base, link.Node, speed);
                if (plan.Reachable) legs.UnionWith(plan.Legs);
            }

            return state.Edges.Where(legs.Contains).Select(e => e.Definition.Id).ToList();
        }

        /// <summary>Los mismos textos, leídos del modelo, en el mismo orden.</summary>
        private static List<string> RouteTexts(RouteMapModel model)
        {
            var texts = new List<string>();
            foreach (RouteNodeView v in model.Nodes) texts.Add(v.Hint);
            foreach (SectorRouteRow row in model.Sectors)
            {
                texts.Add(row.Path);
                texts.Add(row.Text);
            }

            foreach (RouteEdgeView v in model.Edges)
            {
                texts.Add(v.Ends);
                texts.Add(v.RoadText);
                texts.Add(v.StatusText);
                texts.Add(v.RiskText);
            }

            texts.Add(model.StatusText);
            texts.Add(model.ReferenceText);
            texts.Add(model.EngineersText);
            texts.Add(model.SummaryText);
            return texts;
        }

        /// <summary>Abre las primeras <paramref name="count"/> vías secundarias del catálogo, como al terminar su obra.</summary>
        private void OpenSecondary(int count)
        {
            JsonObject state = _routes.CaptureState();
            JsonArray edges = state.GetArray("edges", true);
            int opened = 0;
            foreach (RouteDefinition d in _catalog.Routes)
            {
                if (!d.Secondary || opened++ >= count) continue;
                for (int i = 0; i < edges.Count; i++)
                {
                    JsonObject o = edges[i].AsObject();
                    if (o.GetString("id", string.Empty) == d.Id) o.Set("opened", true);
                }
            }

            _routes.RestoreState(JsonReader.ParseObject(JsonWriter.Write(state)), new Core.Persistence.RestoreContext(_game.Context));
        }

        [Test]
        public void TheRouteMapComposesWhatTheOldConcatenationsSaidAndKeepsWhatDoesNotChange()
        {
            // 0.0.96: el mapa de rutas compone sus textos. Con la red abierta, cortada, dañada, cerrada, con zapadores
            // trabajando, en cola y con prioridad, de día y de noche, dice lo mismo que las concatenaciones de la 0.0.86,
            // también en las situaciones de cada ruta. Lo que no cambia de una recomposición a otra conserva su cadena.
            Grant();
            Minutes(2);
            var model = new RouteMapModel();
            int kept = 0, changed = 0, checks = 0, offRoute = 0, blockedSeen = 0, degradedSeen = 0, closedSeen = 0, clearingSeen = 0, waitingSeen = 0, isolatedSeen = 0;
            var saw = new HashSet<string>();
            List<string> before = null;
            Action check = () =>
            {
                model.Refresh(_game);
                List<string> now = RouteTexts(model);
                CollectionAssert.AreEqual(OldRouteTexts(_routes), now, "Minuto " + _routes.Minute);
                List<string> onRoute = OldOnRoute(_routes);
                CollectionAssert.AreEqual(onRoute, model.Edges.Where(v => v.OnRoute).Select(v => v.Id).ToList(), "Minuto " + _routes.Minute);
                offRoute += model.Edges.Count - onRoute.Count;
                foreach (RouteEdgeState e in _routes.Edges)
                {
                    var into = new Core.Text.TextComposer().Add("» ");
                    Assert.AreEqual("» " + OldStatusOf(e), RouteMapModel.AddStatusOf(into, e).ToString(), e.Definition.Id);
                    Assert.AreEqual(OldStatusOf(e), RouteMapModel.StatusOf(e), e.Definition.Id);
                    if (e.Status == RouteStatus.Blocked) blockedSeen++;
                    if (e.Status == RouteStatus.Blocked && e.Clearing) clearingSeen++;
                    if (e.Status == RouteStatus.Blocked && !e.Clearing) waitingSeen++;
                    if (e.Status == RouteStatus.Degraded) degradedSeen++;
                    if (e.Closed) closedSeen++;
                }

                if (_routes.IsolatedCount > 0) isolatedSeen++;
                if (before != null && before.Count == now.Count)
                {
                    for (int i = 0; i < now.Count; i++)
                    {
                        if (string.Equals(before[i], now[i], StringComparison.Ordinal))
                        {
                            Assert.AreSame(before[i], now[i], "Lo que dice lo mismo conserva su cadena: " + now[i]);
                            kept++;
                        }
                        else changed++;
                    }
                }

                foreach (string t in now) saw.Add(t);
                before = now;
                checks++;
            };

            check();
            // Dos secciones de zapadores para tres bloqueos: una ruta queda en cola.
            _game.Context.Modifiers.SetSource("test.engineers", new[] { new StatModifier(StatKeys.LogisticsEngineers, ModifierKind.Add, 1) });
            Minutes(1);
            Assert.AreEqual(2, _routes.Engineers);
            check();
            RouteIncidents.Block(_game.Context, _routes, Edge("rt.industrial"), 240, 0);
            RouteIncidents.Block(_game.Context, _routes, Edge("rt.n1"), 180, 1);
            RouteIncidents.Block(_game.Context, _routes, Edge("rt.a3"), 300, 0);
            RouteIncidents.Degrade(_game.Context, _routes, Edge("rt.n2"), 600, 1);
            for (int i = 0; i < 4; i++) RouteIncidents.Sighting(_game.Context, _routes, Edge("rt.containment"), RouteNetworkState.SightingActivity);
            check();
            Assert.AreEqual(RouteOrderResult.Done, Run(new PrioritizeClearingCommand("rt.a3")).Result);
            Run(new SetRouteClosedCommand("rt.bridge", true));
            Run(new SetRouteClosedCommand("rt.canal", true));
            Run(new SetRouteClosedCommand("rt.riverside", true));
            Run(new SetRouteClosedCommand("rt.n1", true));
            check();
            Run(new SetRouteCriterionCommand(RouteCriterion.Safest));
            for (int m = 0; m < 24 * 60; m += 37)
            {
                Minutes(37);
                check();
            }

            // Las vías secundarias: con una sola sin abrir, y con todas abiertas, que dan atajos.
            Assert.AreEqual(5, _routes.UnopenedCount);
            Run(new SetRouteCriterionCommand(RouteCriterion.Fastest));
            OpenSecondary(4);
            Assert.AreEqual(1, _routes.UnopenedCount);
            check();
            StringAssert.Contains(" · 1 VÍA SECUNDARIA SIN ABRIR · ", model.StatusText);
            OpenSecondary(5);
            check();
            Assert.IsFalse(model.StatusText.Contains("SIN ABRIR"));
            Assert.IsTrue(saw.Any(t => t.Contains(" · ATAJO POR VÍA SECUNDARIA −")), "Algún atajo por vía secundaria.");
            Assert.Greater(offRoute, 0, "Rutas fuera de los itinerarios.");

            Assert.Greater(blockedSeen, 0);
            Assert.Greater(clearingSeen, 0, "Con zapadores trabajando.");
            Assert.Greater(waitingSeen, 0, "Con bloqueos en cola.");
            Assert.Greater(degradedSeen, 0);
            Assert.Greater(closedSeen, 0);
            Assert.Greater(isolatedSeen, 0, "Con algún sector sin ruta.");
            Assert.IsTrue(saw.Any(t => t.Contains("(PRIORIDAD DEL MANDO)")), "Con la prioridad del mando.");
            Assert.IsTrue(saw.Any(t => t.StartsWith("CERRADA POR EL MANDO · BLOQUEADA", StringComparison.Ordinal)), "Una ruta cerrada y bloqueada.");
            Assert.Greater(kept, changed, "En " + checks + " recomposiciones casi todo dice lo mismo.");
            Assert.Greater(changed, 0);
        }

        [Test]
        public void ClosingRoutesReroutesThenIsolatesASectorAndReopeningRestoresIt()
        {
            Grant();
            Minutes(2);
            var model = new RouteMapModel();
            Assert.AreEqual(RouteOrderResult.Invalid, Run(new SetRouteClosedCommand("rt.inexistente", true)).Result);
            Assert.AreEqual(RouteOrderResult.NoChange, Run(new SetRouteClosedCommand("rt.bridge", false)).Result);
            Assert.AreEqual(RouteOrderResult.Done, Run(new SetRouteClosedCommand("rt.bridge", true)).Result);
            Assert.IsTrue(Logged("EL MANDO CIERRA AL TRÁFICO ACCESO AL PUENTE (DIN–PN)"));
            Assert.IsFalse(Edge("rt.bridge").Passable);
            model.Refresh(_game);
            SectorRouteRow pn = model.Sectors.Single(s => s.Callsign == "PN");
            Assert.AreEqual("BC › PN", pn.Path, "Sin el acceso al puente, el camino del canal.");
            Assert.IsTrue(pn.Detour);
            StringAssert.Contains("DESVÍO +3 KM", pn.Text);
            Assert.AreEqual(RiskBand.Cut, model.Edges.Single(e => e.Id == "rt.bridge").Band);

            Run(new SetRouteClosedCommand("rt.canal", true));
            model.Refresh(_game);
            Assert.AreEqual("BC › DIN › DF › PN", model.Sectors.Single(s => s.Callsign == "PN").Path);

            Run(new SetRouteClosedCommand("rt.riverside", true));
            Minutes(1);
            OutpostLink link = _routes.Outpost(Node("node.outpost_pn"));
            Assert.IsTrue(link.Isolated);
            Assert.IsTrue(Logged("SECTOR PUENTE NORTE (PN) SIN RUTA TERRESTRE DESDE BASE CENTRAL"));
            Assert.AreEqual(1, _game.Context.Counters.Get(LogisticsCounters.RouteIsolations));
            model.Refresh(_game);
            pn = model.Sectors.Single(s => s.Callsign == "PN");
            Assert.AreEqual(RiskBand.Cut, pn.Band);
            Assert.AreEqual("SIN RUTA TERRESTRE DESDE BASE CENTRAL", pn.Text);
            Assert.IsTrue(model.Nodes.Single(n => n.Callsign == "PN").Isolated);
            Assert.IsTrue(model.Alert);
            StringAssert.Contains("PN SIN RUTA", RouteMapModel.DashboardText(_game));
            Assert.IsTrue(RouteMapModel.DashboardAlert(_game));
            Minutes(30);
            Assert.AreEqual(1, _game.Context.Counters.Get(LogisticsCounters.RouteIsolations), "El aislamiento se avisa una vez.");

            Assert.AreEqual(RouteOrderResult.Done, Run(new SetRouteClosedCommand("rt.bridge", false)).Result);
            Minutes(1);
            Assert.IsFalse(link.Isolated);
            Assert.IsTrue(Logged("RUTA TERRESTRE A PUENTE NORTE RESTABLECIDA TRAS 31 MIN: BC › DIN › PN, 18 KM"));
            model.Refresh(_game);
            Assert.AreEqual("BC › DIN › PN", model.Sectors.Single(s => s.Callsign == "PN").Path);
        }

        [Test]
        public void EngineersClearOldestBlockFirstUnlessTheCommandPrioritizesAnother()
        {
            Grant();
            Minutes(2);
            Assert.AreEqual(1, _routes.Engineers);
            Assert.IsTrue(RouteIncidents.Block(_game.Context, _routes, Edge("rt.industrial"), 60, 0));
            Assert.IsFalse(RouteIncidents.Block(_game.Context, _routes, Edge("rt.industrial"), 60, 0), "Una ruta bloqueada no se vuelve a bloquear.");
            Assert.IsTrue(Logged("BLOQUEO EN CARRETERA INDUSTRIAL (DIE–ZI): VEHÍCULOS ABANDONADOS SOBRE LA CALZADA. DESPEJE ESTIMADO 1 H DE ZAPADORES"));
            Minutes(1);
            Assert.IsTrue(RouteIncidents.Block(_game.Context, _routes, Edge("rt.hospital"), 30, 2));
            Assert.IsTrue(Logged("ZAPADORES OCUPADOS: 1 BLOQUEO(S) POR DELANTE"));
            Assert.AreEqual(RouteOrderResult.Invalid, Run(new PrioritizeClearingCommand("rt.n1")).Result, "Solo se prioriza un bloqueo.");
            Minutes(4);
            Assert.IsTrue(Edge("rt.industrial").Clearing);
            Assert.IsFalse(Edge("rt.hospital").Clearing);
            var model = new RouteMapModel();
            model.Refresh(_game);
            StringAssert.Contains("DESPEJANDO CARRETERA INDUSTRIAL (DIE–ZI)", model.EngineersText);
            StringAssert.Contains("1 BLOQUEO(S) EN COLA", model.EngineersText);
            StringAssert.Contains("EN ESPERA DE ZAPADORES", model.Edges.Single(e => e.Id == "rt.hospital").StatusText);
            Assert.IsTrue(model.Alert);
            double before = Edge("rt.industrial").ClearMinutes;

            Assert.AreEqual(RouteOrderResult.Done, Run(new PrioritizeClearingCommand("rt.hospital")).Result);
            Assert.AreEqual(RouteOrderResult.NoChange, Run(new PrioritizeClearingCommand("rt.hospital")).Result);
            Minutes(1);
            Assert.IsTrue(Edge("rt.hospital").Clearing);
            Assert.IsFalse(Edge("rt.industrial").Clearing);
            Assert.IsTrue(Logged("SECCIÓN DE ZAPADORES PASA A AVENIDA DEL HOSPITAL (DIE–HC)"));
            Minutes(31);
            Assert.AreEqual(RouteStatus.Open, Edge("rt.hospital").Status);
            Assert.IsNull(_routes.ClearingPriority);
            Assert.IsTrue(Logged("ZAPADORES DESPEJAN AVENIDA DEL HOSPITAL (DIE–HC)"));
            Assert.AreEqual(RouteStatus.Blocked, Edge("rt.industrial").Status);
            Assert.AreEqual(before, Edge("rt.industrial").ClearMinutes, 3.0, "El bloqueo relegado conserva su avance.");
            Minutes((int)Math.Ceiling(before) + 2);
            Assert.AreEqual(RouteStatus.Open, Edge("rt.industrial").Status);
            Assert.AreEqual(2, _routes.TotalCleared);
            Assert.AreEqual(2, _game.Context.Counters.Get(LogisticsCounters.RouteCleared));

            // Dos secciones despejan dos bloqueos a la vez.
            _game.Context.Modifiers.SetSource("test.engineers", new[] { new StatModifier(StatKeys.LogisticsEngineers, ModifierKind.Add, 1) });
            RouteIncidents.Block(_game.Context, _routes, Edge("rt.ring"), 30, 1);
            RouteIncidents.Block(_game.Context, _routes, Edge("rt.landfill"), 30, 1);
            Minutes(2);
            Assert.AreEqual(2, _routes.Engineers);
            Assert.IsTrue(Edge("rt.ring").Clearing && Edge("rt.landfill").Clearing);
            Minutes(30);
            Assert.AreEqual(0, _routes.Count(RouteStatus.Blocked));

            // Firme dañado: más lento y más expuesto hasta que la cuadrilla de vías lo repara.
            double speed = RouteNetworkSystem.ReferenceSpeed(_routes);
            RouteEdgeState n2 = Edge("rt.n2");
            double hours = _routes.Hours(n2, speed);
            double risk = _routes.Risk(n2);
            Assert.IsTrue(RouteIncidents.Degrade(_game.Context, _routes, n2, 30, 0));
            Assert.AreEqual(hours / RouteNetworkState.DegradedSpeed, _routes.Hours(n2, speed), 1e-9);
            Assert.AreEqual(risk * RouteNetworkState.DegradedRisk, _routes.Risk(n2), 1e-12);
            Assert.IsTrue(n2.Passable);
            Minutes(31);
            Assert.AreEqual(RouteStatus.Open, n2.Status);
            Assert.IsTrue(Logged("CUADRILLA DE VÍAS REPARA EL FIRME DE NACIONAL SUR (BC–DIS)"));
        }

        [Test]
        public void RiskGrowsAtNightWithHostileActivityAndTheCriterionTradesTimeForSafety()
        {
            Grant();
            Minutes(2);
            RouteEdgeState containment = Edge("rt.containment");
            double day = _routes.Risk(containment, DayPhase.Day);
            Assert.AreEqual(0.07 * 1.8, day, 1e-12);
            Assert.AreEqual(day * 1.7, _routes.Risk(containment, DayPhase.Night), 1e-12);
            Assert.Greater(_routes.Risk(containment, DayPhase.Dusk), _routes.Risk(containment, DayPhase.Dawn));

            RouteIncidents.Sighting(_game.Context, _routes, containment, RouteNetworkState.SightingActivity);
            Assert.IsFalse(containment.Alerted);
            RouteIncidents.Sighting(_game.Context, _routes, containment, RouteNetworkState.SightingActivity);
            Assert.IsTrue(containment.Alerted);
            Assert.IsTrue(Logged("ACTIVIDAD HOSTIL ELEVADA EN CARRETERA DE CONTENCIÓN (ZI–CE)"));
            Assert.AreEqual(day * 2, _routes.Risk(containment, DayPhase.Day), 1e-12, "Actividad 0,5: riesgo × 2.");
            Assert.AreEqual(2, _game.Context.Counters.Get(LogisticsCounters.RouteSightings));

            // La actividad remite con constante de 6 h.
            double activity = containment.Activity;
            Minutes(360);
            Assert.Less(containment.Activity, activity * 0.5, "Remite salvo nuevos avistamientos.");

            // Con la ruta de contención muy activa, SEGURA prefiere otra entrada a CE.
            for (int i = 0; i < 4; i++) RouteIncidents.Sighting(_game.Context, _routes, containment, RouteNetworkState.SightingActivity);
            double speed = RouteNetworkSystem.ReferenceSpeed(_routes);
            RouteNodeDefinition ce = Node("node.outpost_ce");
            RoutePlan fast = RoutePlanner.Plan(_routes, _routes.Base, ce, speed, RouteCriterion.Fastest);
            RoutePlan safe = RoutePlanner.Plan(_routes, _routes.Base, ce, speed, RouteCriterion.Safest);
            Assert.AreEqual("BC › DIE › ZI › CE", fast.Path);
            Assert.AreNotEqual(fast.Path, safe.Path);
            Assert.Less(safe.Risk, fast.Risk);
            Assert.Greater(safe.Hours, fast.Hours);

            Assert.AreEqual(RouteOrderResult.Done, Run(new SetRouteCriterionCommand(RouteCriterion.Safest)).Result);
            Assert.AreEqual(RouteOrderResult.NoChange, Run(new SetRouteCriterionCommand(RouteCriterion.Safest)).Result);
            Assert.IsTrue(Logged("CRITERIO DE RUTA: SEGURA"));
            Assert.AreEqual(safe.Path, RoutePlanner.Plan(_routes, _routes.Base, ce, speed).Path);
            var model = new RouteMapModel();
            model.Refresh(_game);
            Assert.AreEqual(safe.Path, model.Sectors.Single(s => s.Callsign == "CE").Path);
            Assert.IsTrue(model.Edges.Single(e => e.Id == "rt.containment").Hostile);
            Assert.AreEqual(RiskBand.High, model.Edges.Single(e => e.Id == "rt.containment").Band);
            StringAssert.Contains("CRITERIO SEGURA", RouteMapModel.DashboardText(_game));

            // log.risk escala el riesgo de todas las rutas (factor compuesto con la bonificación de PN sostenido, 0.0.51).
            double before = _routes.Risk(Edge("rt.n1"));
            _game.Context.Modifiers.SetSource("test.risk", new[] { new StatModifier(StatKeys.LogisticsRisk, ModifierKind.Multiply, 0.5) });
            Minutes(1);
            Assert.AreEqual(before * 0.5, _routes.Risk(Edge("rt.n1")), 1e-12);
        }

        private static readonly string[] ControlKinds =
        {
            "CENTRO DE CONTROL DE RUTAS EN SERVICIO", "SECCIÓN DE ZAPADORES PASA A", "ZAPADORES DESPEJAN", "CUADRILLA DE VÍAS REPARA", "SECTOR ",
            "RUTA TERRESTRE A", "PARTE DE RUTAS", "ACTIVIDAD HOSTIL ELEVADA", "BLOQUEO EN", "FIRME DAÑADO EN", "EL MANDO CIERRA AL TRÁFICO",
            "EL MANDO REABRE AL TRÁFICO", "EL MANDO ORDENA DESPEJAR PRIMERO",
        };

        private static string ControlKind(string m)
        {
            foreach (string k in ControlKinds)
            {
                if (!m.StartsWith(k, StringComparison.Ordinal)) continue;
                if (k == "BLOQUEO EN") return m.Contains(" · ZAPADORES OCUPADOS: ") ? k + " OCUPADOS" : k;
                if (k == "ZAPADORES DESPEJAN") return m.Contains("LA RUTA SIGUE CERRADA POR EL MANDO") ? k + " CERRADA" : k;
                if (k != "PARTE DE RUTAS") return k.Trim();
                return k + (m.Contains(" CERRADAS POR EL MANDO") ? " CERRADAS" : string.Empty) + (m.Contains(". SIN RUTA TERRESTRE: ") ? " AISLADO" : string.Empty)
                    + (m.Contains(". MAYOR RIESGO: ") ? string.Empty : " SIN RIESGO");
            }

            int colon = m.IndexOf(':');
            return colon > 0 ? m.Substring(0, colon) : m;
        }

        /// <summary>
        /// 0.0.96: los partes del centro de control de rutas y los rótulos que deja en el plano dicen palabra por palabra lo
        /// que decía su concatenación: en tres días de red, con dos bloqueos en cola y uno priorizado por el mando, las tres
        /// rutas de PN y las dos de AD cerradas hasta aislarlos, un bloqueo despejado en una ruta cerrada, la reapertura del
        /// puente de PN y avistamientos en la carretera de contención hasta la alerta, los tres primeros de cada clase y
        /// cuántos hay de cada una.
        /// </summary>
        [Test]
        public void TheControlCentresReportsSayWordForWordWhatTheirConcatenationSaid()
        {
            var sink = new ListLogSink();
            _game.Log.AddSink(sink);
            MapIncidentLog map = _game.Context.Services.Get<MapIncidentLog>();
            var said = new List<string>();
            var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
            int seen = 0, number = map.NextNumber;
            void Take()
            {
                for (; seen < sink.Entries.Count; seen++)
                {
                    LogEntry e = sink.Entries[seen];
                    if (e.Origin != RouteNetworkSystem.ControlCallsign) continue;
                    string kind = ControlKind(e.Message);
                    counts.TryGetValue(kind, out int n);
                    counts[kind] = n + 1;
                    if (n < 3) said.Add(e.Precedence + " · " + e.Message);
                }

                foreach (MapIncident m in map.Incidents)
                {
                    if (m.Number < number) continue;
                    number = m.Number + 1;
                    string kind = "PLANO " + m.Kind;
                    counts.TryGetValue(kind, out int n);
                    counts[kind] = n + 1;
                    if (n < 3) said.Add("PLANO " + m.Kind + " " + m.Precedence + " " + m.EdgeId + m.NodeId + " · " + m.Text);
                }
            }

            void Go(int minutes)
            {
                for (int i = 0; i < minutes; i++)
                {
                    Minutes(1);
                    Take();
                }
            }

            Grant();
            Go(60 * 24 * 3);
            RouteIncidents.Block(_game.Context, _routes, Edge("rt.industrial"), 60, 0);
            Go(1);
            RouteIncidents.Block(_game.Context, _routes, Edge("rt.hospital"), 30, 2);
            Go(4);
            Run(new PrioritizeClearingCommand("rt.hospital"));
            Take();
            Go(1);
            Run(new SetRouteClosedCommand("rt.bridge", true));
            Run(new SetRouteClosedCommand("rt.canal", true));
            Run(new SetRouteClosedCommand("rt.riverside", true));
            Run(new SetRouteClosedCommand("rt.salt_flats", true));
            Run(new SetRouteClosedCommand("rt.airfield", true));
            Take();
            RouteIncidents.Block(_game.Context, _routes, Edge("rt.canal"), 30, 1);
            Take();
            Go(360);
            Run(new SetRouteClosedCommand("rt.bridge", false));
            Take();
            Go(2);
            for (int i = 0; i < 6 && !Edge("rt.containment").Alerted; i++) RouteIncidents.Sighting(_game.Context, _routes, Edge("rt.containment"), RouteNetworkState.SightingActivity);
            Take();
            CollectionAssert.AreEqual(new[]
            {
                "Routine · CENTRO DE CONTROL DE RUTAS EN SERVICIO: 17 RUTAS Y 6 PUESTOS AVANZADOS BAJO VIGILANCIA, 5 VÍAS SECUNDARIAS SIN ABRIR. CRITERIO DE "
                    + "RUTA EQUILIBRADA.",
                "PLANO Sighting Routine rt.salt_flats · AVISTAMIENTO EN PISTA DE LAS SALINAS (BC–AD)",
                "Routine · PARTE DE RUTAS: 17 ABIERTAS, 0 DEGRADADAS, 0 BLOQUEADAS. EN 6 H: 0 BLOQUEOS, 0 DESPEJES, 0 DAÑOS EN FIRME, 1 AVISTAMIENTOS. MAYOR "
                    + "RIESGO: CE 16.5 % POR BC › DIE › ZI › CE. CRITERIO EQUILIBRADA.",
                "PLANO Sighting Routine rt.landfill · AVISTAMIENTO EN CAMINO DEL VERTEDERO (HC–CE)",
                "PLANO Sighting Routine rt.hospital · AVISTAMIENTO EN AVENIDA DEL HOSPITAL (DIE–HC)",
                "Routine · PARTE DE RUTAS: 17 ABIERTAS, 0 DEGRADADAS, 0 BLOQUEADAS. EN 6 H: 0 BLOQUEOS, 0 DESPEJES, 0 DAÑOS EN FIRME, 4 AVISTAMIENTOS. MAYOR "
                    + "RIESGO: CE 21.9 % POR BC › DIE › ZI › CE. CRITERIO EQUILIBRADA.",
                "Routine · PARTE DE RUTAS: 17 ABIERTAS, 0 DEGRADADAS, 0 BLOQUEADAS. EN 6 H: 0 BLOQUEOS, 0 DESPEJES, 0 DAÑOS EN FIRME, 3 AVISTAMIENTOS. MAYOR "
                    + "RIESGO: CE 32.1 % POR BC › DIE › ZI › CE. CRITERIO EQUILIBRADA.",
                "Priority · BLOQUEO EN CARRETERA DE CONTENCIÓN (ZI–CE): ARRASTRE DE ESCOMBROS EN PASO INFERIOR. DESPEJE ESTIMADO 4 H 40 MIN DE ZAPADORES.",
                "PLANO Block Priority rt.containment · BLOQUEO EN CARRETERA DE CONTENCIÓN (ZI–CE): ARRASTRE DE ESCOMBROS EN PASO INFERIOR",
                "Routine · ZAPADORES DESPEJAN CARRETERA DE CONTENCIÓN (ZI–CE) TRAS 4 H 40 MIN DE CORTE. TRÁFICO RESTABLECIDO.",
                "Priority · BLOQUEO EN RONDA URBANA (HC–ZI): DERRUMBE DE ESTRUCTURA SOBRE LA VÍA. DESPEJE ESTIMADO 7 H DE ZAPADORES.",
                "PLANO Block Priority rt.ring · BLOQUEO EN RONDA URBANA (HC–ZI): DERRUMBE DE ESTRUCTURA SOBRE LA VÍA",
                "Routine · ZAPADORES DESPEJAN RONDA URBANA (HC–ZI) TRAS 7 H DE CORTE. TRÁFICO RESTABLECIDO.",
                "Routine · FIRME DAÑADO EN CAMINO DEL CANAL (BC–PN): CUNETA DESBORDADA. CIRCULACIÓN LENTA DURANTE 10 H 40 MIN.",
                "PLANO Damage Routine rt.canal · FIRME DAÑADO EN CAMINO DEL CANAL (BC–PN): CUNETA DESBORDADA",
                "Routine · FIRME DAÑADO EN PISTA DE LAS SALINAS (BC–AD): CUNETA DESBORDADA. CIRCULACIÓN LENTA DURANTE 9 H 10 MIN.",
                "PLANO Damage Routine rt.salt_flats · FIRME DAÑADO EN PISTA DE LAS SALINAS (BC–AD): CUNETA DESBORDADA",
                "Routine · CUADRILLA DE VÍAS REPARA EL FIRME DE CAMINO DEL CANAL (BC–PN). CIRCULACIÓN NORMAL.",
                "Priority · BLOQUEO EN CARRETERA INDUSTRIAL (DIE–ZI): VEHÍCULOS ABANDONADOS SOBRE LA CALZADA. DESPEJE ESTIMADO 1 H DE ZAPADORES.",
                "PLANO Block Priority rt.industrial · BLOQUEO EN CARRETERA INDUSTRIAL (DIE–ZI): VEHÍCULOS ABANDONADOS SOBRE LA CALZADA",
                "Priority · BLOQUEO EN AVENIDA DEL HOSPITAL (DIE–HC): DERRUMBE DE ESTRUCTURA SOBRE LA VÍA. DESPEJE ESTIMADO 30 MIN DE ZAPADORES · ZAPADORES "
                    + "OCUPADOS: 1 BLOQUEO(S) POR DELANTE.",
                "Routine · EL MANDO ORDENA DESPEJAR PRIMERO AVENIDA DEL HOSPITAL (DIE–HC): RESTAN 30 MIN DE TRABAJO.",
                "Routine · SECCIÓN DE ZAPADORES PASA A AVENIDA DEL HOSPITAL (DIE–HC): RESTAN 30 MIN DE DESPEJE.",
                "Routine · EL MANDO CIERRA AL TRÁFICO ACCESO AL PUENTE (DIN–PN). LOS ITINERARIOS SE CALCULAN SIN ELLA.",
                "Routine · EL MANDO CIERRA AL TRÁFICO CAMINO DEL CANAL (BC–PN). LOS ITINERARIOS SE CALCULAN SIN ELLA.",
                "Routine · EL MANDO CIERRA AL TRÁFICO RIBERA DEL RÍO (PN–DF). LOS ITINERARIOS SE CALCULAN SIN ELLA.",
                "Priority · BLOQUEO EN CAMINO DEL CANAL (BC–PN): CONCENTRACIÓN DE INFECTADOS SOBRE LA CALZADA. DESPEJE ESTIMADO 30 MIN DE ZAPADORES · "
                    + "ZAPADORES OCUPADOS: 2 BLOQUEO(S) POR DELANTE.",
                "Immediate · SECTOR PUENTE NORTE (PN) SIN RUTA TERRESTRE DESDE BASE CENTRAL. TODAS SUS RUTAS CORTADAS O CERRADAS.",
                "Immediate · SECTOR AERÓDROMO (AD) SIN RUTA TERRESTRE DESDE BASE CENTRAL. TODAS SUS RUTAS CORTADAS O CERRADAS.",
                "PLANO Isolated Immediate node.outpost_pn · PN SIN RUTA TERRESTRE DESDE BASE CENTRAL",
                "PLANO Isolated Immediate node.outpost_ad · AD SIN RUTA TERRESTRE DESDE BASE CENTRAL",
                "Routine · ZAPADORES DESPEJAN AVENIDA DEL HOSPITAL (DIE–HC) TRAS 34 MIN DE CORTE. TRÁFICO RESTABLECIDO.",
                "Routine · SECCIÓN DE ZAPADORES PASA A CARRETERA INDUSTRIAL (DIE–ZI): RESTAN 55 MIN DE DESPEJE.",
                "Routine · CUADRILLA DE VÍAS REPARA EL FIRME DE PISTA DE LAS SALINAS (BC–AD). CIRCULACIÓN NORMAL.",
                "Routine · SECCIÓN DE ZAPADORES PASA A CAMINO DEL CANAL (BC–PN): RESTAN 30 MIN DE DESPEJE.",
                "Routine · ZAPADORES DESPEJAN CAMINO DEL CANAL (BC–PN) TRAS 1 H 54 MIN DE CORTE. LA RUTA SIGUE CERRADA POR EL MANDO.",
                "Priority · PARTE DE RUTAS: 17 ABIERTAS, 0 DEGRADADAS, 0 BLOQUEADAS, 5 CERRADAS POR EL MANDO. EN 6 H: 3 BLOQUEOS, 3 DESPEJES, 0 DAÑOS EN "
                    + "FIRME, 3 AVISTAMIENTOS. MAYOR RIESGO: CE 16.8 % POR BC › DIE › ZI › CE. SIN RUTA TERRESTRE: PN, AD. CRITERIO EQUILIBRADA.",
                "Routine · EL MANDO REABRE AL TRÁFICO ACCESO AL PUENTE (DIN–PN).",
                "Priority · RUTA TERRESTRE A PUENTE NORTE RESTABLECIDA TRAS 6 H: BC › DIN › PN, 18 KM.",
                "Priority · ACTIVIDAD HOSTIL ELEVADA EN CARRETERA DE CONTENCIÓN (ZI–CE): AVISTAMIENTOS REPETIDOS. RIESGO EN RUTA 23.6 %.",
            }, said);
            Assert.AreEqual("ACTIVIDAD HOSTIL ELEVADA=1 BLOQUEO EN=3 BLOQUEO EN OCUPADOS=2 CENTRO DE CONTROL DE RUTAS EN SERVICIO=1 CUADRILLA DE VÍAS "
                + "REPARA=2 EL MANDO CIERRA AL TRÁFICO=5 EL MANDO ORDENA DESPEJAR PRIMERO=1 EL MANDO REABRE AL TRÁFICO=1 FIRME DAÑADO EN=2 PARTE DE RUTAS=12 "
                + "PARTE DE RUTAS CERRADAS AISLADO=1 PLANO Block=5 PLANO Damage=2 PLANO Isolated=2 PLANO Sighting=50 RUTA TERRESTRE A=1 SECCIÓN DE ZAPADORES "
                + "PASA A=3 SECTOR=2 ZAPADORES DESPEJAN=4 ZAPADORES DESPEJAN CERRADA=1", string.Join(" ", counts.Select(c => c.Key + "=" + c.Value)));
        }

        /// <summary>
        /// 0.0.96: con el riesgo logístico a cero todos los puestos avanzados empatan a 0 %, y el parte de rutas da como mayor
        /// riesgo el primero de la lista, PN, con su camino, como cuando se quedaba con el primer plan de mayor riesgo; también
        /// con AD aislado por el mando, que sale aparte sin ruta terrestre.
        /// </summary>
        [Test]
        public void WhenEveryOutpostTiesTheReportNamesTheFirstAsTheWorst()
        {
            var sink = new ListLogSink();
            _game.Log.AddSink(sink);
            _game.Context.Modifiers.SetSource("test.risk", new[] { new StatModifier(StatKeys.LogisticsRisk, ModifierKind.Multiply, 0) });
            Grant();
            Minutes(RouteNetworkState.ReportMinutes);
            Run(new SetRouteClosedCommand("rt.salt_flats", true));
            Run(new SetRouteClosedCommand("rt.airfield", true));
            Minutes(RouteNetworkState.ReportMinutes);
            string[] reports = sink.Entries.Where(e => e.Origin == RouteNetworkSystem.ControlCallsign && e.Message.StartsWith("PARTE DE RUTAS", StringComparison.Ordinal))
                .Select(e => e.Message.Substring(e.Message.IndexOf(". MAYOR RIESGO", StringComparison.Ordinal))).ToArray();
            CollectionAssert.AreEqual(new[]
            {
                ". MAYOR RIESGO: PN 0 % POR BC › DIN › PN. CRITERIO EQUILIBRADA.",
                ". MAYOR RIESGO: PN 0 % POR BC › DIN › PN. SIN RUTA TERRESTRE: AD. CRITERIO EQUILIBRADA.",
            }, reports);
        }

        /// <summary>
        /// 0.0.96: los avistamientos de una misma ruta comparten su rótulo en el plano, que se compone con el primero; los de
        /// otra ruta tienen el suyo.
        /// </summary>
        [Test]
        public void SightingsOfTheSameRouteShareTheirChartText()
        {
            Grant();
            Minutes(2);
            MapIncidentLog map = _game.Context.Services.Get<MapIncidentLog>();
            RouteEdgeState containment = Edge("rt.containment"), n1 = Edge("rt.n1");
            int from = map.NextNumber;
            RouteIncidents.Sighting(_game.Context, _routes, containment, 0.01);
            RouteIncidents.Sighting(_game.Context, _routes, n1, 0.01);
            RouteIncidents.Sighting(_game.Context, _routes, containment, 0.01);
            MapIncident[] sightings = map.Incidents.Where(m => m.Number >= from).ToArray();
            Assert.AreEqual(3, sightings.Length);
            Assert.IsTrue(sightings.All(m => m.Kind == MapIncidentKind.Sighting));
            Assert.AreEqual("AVISTAMIENTO EN CARRETERA DE CONTENCIÓN (ZI–CE)", sightings[0].Text);
            Assert.AreEqual("AVISTAMIENTO EN " + RouteNetworkSystem.Label(n1), sightings[1].Text);
            Assert.AreSame(sightings[0].Text, sightings[2].Text, "La misma ruta, el mismo rótulo.");
            Assert.AreNotEqual(sightings[0].Text, sightings[1].Text);
        }

        [Test]
        public void RandomIncidentsAreDeterministicAndSurviveSaveAndLoad()
        {
            Grant();
            Minutes(60 * 24 * 3);
            Assert.Greater(_routes.TotalSightings, 10, "Avistamientos en tres días de red.");
            Assert.Greater(_routes.TotalBlocks + _routes.TotalDamage, 0, "Alguna incidencia de calzada en tres días.");
            Assert.IsTrue(Logged("PARTE DE RUTAS: "));

            Run(new SetRouteClosedCommand("rt.salt_flats", true));
            Run(new SetRouteCriterionCommand(RouteCriterion.Fastest));
            RouteIncidents.Block(_game.Context, _routes, Edge("rt.airfield"), 300, 3);
            Run(new PrioritizeClearingCommand("rt.airfield"));
            Minutes(2);
            Assert.IsTrue(_routes.Outpost(Node("node.outpost_ad")).Isolated || Edge("rt.airfield").Status == RouteStatus.Blocked);

            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                RouteNetworkState loaded = load.Game.Context.Services.Get<RouteNetworkState>();
                Assert.AreEqual(RouteCriterion.Fastest, loaded.Criterion);
                Assert.AreEqual("rt.airfield", loaded.ClearingPriority.Definition.Id);
                Assert.IsTrue(loaded.Edge("rt.salt_flats").Closed);
                Assert.AreEqual(_routes.Outpost(Node("node.outpost_ad")).Isolated, loaded.Outposts.Single(o => o.Node.Id == "node.outpost_ad").Isolated);
                Assert.AreEqual(_routes.TotalSightings, loaded.TotalSightings);
                for (int i = 0; i < 24; i++)
                {
                    _game.Step(_tps * 60 * 2);
                    load.Game.Step(_tps * 60 * 2);
                }

                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "La red cargada evoluciona igual.");
                Assert.AreEqual(RouteStatus.Open, loaded.Edge("rt.airfield").Status);
            }
            finally
            {
                load.Game?.Dispose();
            }

            // Misma semilla, mismas incidencias.
            GameManager twin = GameComposition.CreateGame(TestGames.Config());
            try
            {
                twin.Start();
                twin.Context.Services.Get<UnlockState>().GrantSilently(RouteNetworkState.Unlock);
                twin.Step((long)60 * 24 * 3 * _tps);
                RouteNetworkState t = twin.Context.Services.Get<RouteNetworkState>();
                var reference = GameComposition.CreateGame(TestGames.Config());
                try
                {
                    reference.Start();
                    reference.Context.Services.Get<UnlockState>().GrantSilently(RouteNetworkState.Unlock);
                    reference.Step((long)60 * 24 * 3 * _tps);
                    RouteNetworkState r = reference.Context.Services.Get<RouteNetworkState>();
                    Assert.AreEqual(r.TotalBlocks, t.TotalBlocks);
                    Assert.AreEqual(r.TotalDamage, t.TotalDamage);
                    Assert.AreEqual(r.TotalSightings, t.TotalSightings);
                    Assert.AreEqual(reference.ComputeStateHash(), twin.ComputeStateHash());
                }
                finally
                {
                    reference.Dispose();
                }
            }
            finally
            {
                twin.Dispose();
            }
        }
    }
}
