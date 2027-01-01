using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Air;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Depots;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Map;
using Retaguardia.Logistics.Orders;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Radio;
using Retaguardia.Logistics.Routes;
using Retaguardia.Logistics.Works;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;
using Retaguardia.Simulation.Weather;

namespace Retaguardia.Tests
{
    /// <summary>0.0.36: plano de operaciones, geometría de convoyes y vuelos, incidencias situadas y pestaña MAPA.</summary>
    public sealed class MapTests
    {
        private const string Pn = "sec.north_bridge";
        private const string PnNode = "node.outpost_pn";
        private const string Plt = "plt.762";

        private static GameCatalog _airCatalog;

        private GameManager _game;
        private ConvoyState _convoys;
        private FleetState _fleet;
        private RouteNetworkState _network;
        private EconomyState _eco;
        private GameCatalog _catalog;
        private MapIncidentLog _log;
        private int _tps;

        private static GameCatalog AirCatalog()
        {
            if (_airCatalog != null) return _airCatalog;
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Vehicles));
            JsonArray entries = doc.GetArray("entries");
            for (int i = 0; i < entries.Count; i++)
            {
                var o = (JsonObject)entries[i];
                if (o.GetString("id") != "veh.helo") continue;
                o.Set("issue", 2);
                o.Set("availableAtStart", true);
                o.Remove("unlock");
            }

            src.Set(CatalogDocuments.Vehicles, JsonWriter.Write(doc));
            _airCatalog = GameCatalog.Load(src);
            return _airCatalog;
        }

        [SetUp]
        public void SetUp() => Create(null);

        private void Create(GameCatalog catalog, GameConfig config = null)
        {
            _game?.Dispose();
            _game = GameComposition.CreateGame(config ?? TestGames.Config(), null, catalog);
            _game.Start();
            _convoys = _game.Context.Services.Get<ConvoyState>();
            _fleet = _game.Context.Services.Get<FleetState>();
            _network = _game.Context.Services.Get<RouteNetworkState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _log = _game.Context.Services.Get<MapIncidentLog>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private void Grant(string unlock) => _game.Context.Services.Get<UnlockState>().GrantSilently(unlock);

        private void Form()
        {
            Grant(RouteNetworkState.Unlock);
            Minutes(1);
            Assert.IsTrue(_fleet.Issued);
        }

        private void Minutes(int minutes) => _game.Step((long)minutes * _tps);

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private void Factor(string stat, double factor) =>
            _game.Context.Modifiers.SetSource("test." + stat, new[] { new StatModifier(stat, ModifierKind.Multiply, factor) });

        private void SetStock(string key, double amount)
        {
            ItemId item = _eco.Catalog.Require(key);
            if (_eco.Base.Capacity(item) < amount) _eco.Base.SetCapacity(item, amount);
            _eco.Base.SetAmount(item, amount);
        }

        private void Until(Func<bool> condition, int maxMinutes, string what)
        {
            for (int i = 0; i < maxMinutes; i++)
            {
                if (condition()) return;
                Minutes(1);
            }

            Assert.IsTrue(condition(), what);
        }

        private Convoy Dispatch(params (string, double)[] cargo)
        {
            DispatchConvoyCommand cmd = Run(new DispatchConvoyCommand(Pn, new[] { _fleet.Find("TTE-01").Serial }, cargo));
            Assert.AreEqual(ConvoyOrderResult.Done, cmd.Result, cmd.Detail);
            return _convoys.Find(cmd.Number);
        }

        private RouteNodeDefinition Node(string id) => _catalog.RouteNodes.Require(id);

        private double Counter() => _game.Context.Counters.Get(LogisticsCounters.MapIncidents);

        // ---------------------------------------------------------------- Geometría

        [Test]
        public void GeometryInterpolatesRoutesAndSpotsIncidentsDeterministically()
        {
            RouteDefinition d = _catalog.Routes.First();
            MapPoint a = MapGeometry.Of(d.From), b = MapGeometry.Of(d.To);
            Assert.AreEqual(d.From.X, a.X, 1e-12);
            Assert.AreEqual(d.From.Y, a.Y, 1e-12);
            Assert.AreEqual(a, MapGeometry.OnRoute(d, 0));
            Assert.AreEqual(b, MapGeometry.OnRoute(d, 1));
            MapPoint mid = MapGeometry.OnRoute(d, 0.5);
            Assert.AreEqual((a.X + b.X) / 2, mid.X, 1e-12);
            Assert.AreEqual(0, mid.DistanceToSegment(a, b), 1e-12);
            MapPoint q = MapGeometry.Along(d, d.To, d.DistanceKm * 0.25);
            Assert.AreEqual(MapGeometry.OnRoute(d, 0.75).X, q.X, 1e-9, "Desde el extremo final, a un cuarto del recorrido.");
            Assert.AreEqual(MapGeometry.OnRoute(d, 0.75).Y, q.Y, 1e-9);
            Assert.AreEqual(b, MapGeometry.Along(d, d.From, d.DistanceKm * 3), "Tope al final del tramo.");
            for (int salt = 0; salt < 50; salt++)
            {
                double s = MapGeometry.Spot(d, salt);
                Assert.That(s, Is.InRange(0.2, 0.8));
                Assert.AreEqual(s, MapGeometry.Spot(d, salt), "Sin azar: el mismo punto con la misma sal.");
            }

            Assert.AreNotEqual(MapGeometry.Spot(d, 1), MapGeometry.Spot(d, 2));
            Assert.AreEqual(5, new MapPoint(0, 0).DistanceTo(new MapPoint(3, 4)), 1e-12);
            Assert.AreEqual(1, new MapPoint(1, 1).DistanceToSegment(new MapPoint(0, 0), new MapPoint(4, 0)), 1e-12);
        }

        [Test]
        public void ConvoyMarkerRidesItsLegWithHeadingTowardTheNextNode()
        {
            TestGames.NoUpkeep(_game);
            Form();
            Factor(StatKeys.LogisticsRisk, 0);
            Factor(StatKeys.LogisticsBreakdown, 0);
            SetStock(Plt, 4);
            Convoy c = Dispatch((Plt, 4));
            Assert.AreEqual(ConvoyPhase.Loading, c.Phase);
            Assert.AreEqual(MapGeometry.Of(_network.Base), MapGeometry.Of(c), "En carga: en Base Central.");
            Until(() => c.Phase == ConvoyPhase.Outbound && c.LegKm > 0.5, 120, "En marcha por el primer tramo.");
            RouteDefinition leg = c.Leg.Definition;
            MapPoint p = MapGeometry.Of(c);
            Assert.AreEqual(0, p.DistanceToSegment(MapGeometry.Of(leg.From), MapGeometry.Of(leg.To)), 1e-9, "Sobre su tramo.");
            Assert.AreEqual(c.LegKm / leg.DistanceKm, MapGeometry.LegFraction(c), 1e-9);
            Assert.AreEqual(c.LegKm, MapGeometry.Of(c.At).DistanceTo(p) * leg.DistanceKm / MapGeometry.Of(leg.From).DistanceTo(MapGeometry.Of(leg.To)), 1e-6,
                "Avance proporcional al recorrido en km.");
            MapPoint h = MapGeometry.Heading(c);
            RouteNodeDefinition next = leg.From == c.At ? leg.To : leg.From;
            MapPoint toward = new MapPoint(MapGeometry.Of(next).X - p.X, MapGeometry.Of(next).Y - p.Y);
            Assert.Greater(h.X * toward.X + h.Y * toward.Y, 0, "Rumbo hacia el nodo siguiente.");

            var model = new LogisticsMapModel();
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            Assert.AreEqual(1, model.Convoys.Count);
            MapConvoyMark m = model.Convoys[0];
            Assert.AreEqual("C" + c.Number, m.Label);
            Assert.AreEqual(model.NX(p), m.X, 1e-12);
            Assert.AreEqual(model.NY(p), m.Y, 1e-12);
            Assert.That(m.X, Is.InRange(0.0, 1.0));
            Assert.That(m.Y, Is.InRange(0.0, 1.0));
            Assert.AreEqual(1, Math.Sqrt(m.Dx * m.Dx + m.Dy * m.Dy), 1e-9, "Rumbo normalizado en el plano.");
            MapEdgeMark edge = model.Edges.First(e => e.Id == leg.Id);
            Assert.AreEqual(1, edge.Traffic, "El tramo cuenta el convoy que lo recorre.");
            Assert.AreEqual(0, model.Edges.Where(e => e.Id != leg.Id).Sum(e => e.Traffic));
            MapNodeMark pn = model.Nodes.First(n => n.Id == PnNode);
            Assert.AreEqual(1, pn.Inbound);
            StringAssert.Contains("1 CONVOY EN MARCHA", model.StatusText);

            Until(() => c.Phase == ConvoyPhase.Unloading, 600, "Descarga en el puesto.");
            Assert.AreEqual(MapGeometry.Of(Node(PnNode)), MapGeometry.Of(c), "En descarga: en el puesto.");
        }

        [Test]
        public void SortieMarkerFliesTheStraightLineOutAndBack()
        {
            Create(AirCatalog());
            Form();
            Factor(StatKeys.AirThreat, 0);
            AirliftState air = _game.Context.Services.Get<AirliftState>();
            Stockpile post = _convoys.Depot(_catalog.Sectors.Require(Pn));
            SectorDefinition sector = _catalog.Sectors.Require(Pn);
            for (int i = 0; i < sector.Upkeep.Count; i++) post.SetAmount(sector.Upkeep[i].Item, 0);
            SetStock("plt.762", 10);
            SetStock("plt.9mm", 10);
            LaunchAirliftCommand cmd = Run(new LaunchAirliftCommand(Pn, AirMode.Land));
            Assert.AreEqual(AirliftResult.Done, cmd.Result, cmd.Detail);
            AirSortie s = air.Find(cmd.Number);
            MapPoint home = MapGeometry.Of(_network.Base), target = MapGeometry.Of(Node(PnNode));
            Assert.AreEqual(home, MapGeometry.Of(s, _network.Base));
            Until(() => s.Phase == AirPhase.Outbound && s.LegKm < s.DistanceKm - 0.5, 60, "En vuelo de ida.");
            MapPoint p = MapGeometry.Of(s, _network.Base);
            Assert.AreEqual(0, p.DistanceToSegment(home, target), 1e-9, "Sobre la recta Base Central–puesto.");
            double flown = 1 - s.LegKm / s.DistanceKm;
            Assert.AreEqual(flown, home.DistanceTo(p) / home.DistanceTo(target), 1e-9);
            MapPoint h = MapGeometry.Heading(s, _network.Base);
            Assert.Greater(h.X * (target.X - home.X) + h.Y * (target.Y - home.Y), 0, "Rumbo al puesto.");

            var model = new LogisticsMapModel();
            model.Refresh(_game);
            Assert.AreEqual(1, model.Sorties.Count);
            Assert.AreEqual("V" + s.Number, model.Sorties[0].Label);
            Assert.AreEqual(model.NX(home), model.Sorties[0].X1, 1e-12);
            Assert.AreEqual(model.NX(target), model.Sorties[0].X2, 1e-12);
            StringAssert.Contains("1 VUELO", model.StatusText);

            Until(() => s.Phase == AirPhase.OverTarget, 30, "Sobre el puesto.");
            Assert.AreEqual(target, MapGeometry.Of(s, _network.Base));
            Until(() => s.Phase == AirPhase.Return && s.LegKm < s.DistanceKm - 0.5, 120, "Regreso.");
            MapPoint back = MapGeometry.Of(s, _network.Base);
            Assert.AreEqual(0, back.DistanceToSegment(home, target), 1e-9);
            MapPoint hb = MapGeometry.Heading(s, _network.Base);
            Assert.Less(hb.X * (target.X - home.X) + hb.Y * (target.Y - home.Y), 0, "De regreso, rumbo a Base Central.");
        }

        // ---------------------------------------------------------------- Incidencias situadas

        [Test]
        public void AmbushIsChartedAtTheConvoyWithItsRouteAndPrecedence()
        {
            TestGames.NoUpkeep(_game);
            Form();
            Factor(StatKeys.LogisticsBreakdown, 0);
            Factor(StatKeys.LogisticsRisk, 1000);
            SetStock(Plt, 10);
            Convoy c = Dispatch((Plt, 10));
            Until(() => c.Ambushes > 0, 180, "Contacto en el primer tramo.");
            MapIncident inc = _log.Incidents.Last(i => i.Kind == MapIncidentKind.Ambush);
            Assert.AreEqual(c.Leg.Definition.Id, inc.EdgeId);
            Assert.AreEqual(Precedence.Immediate, inc.Precedence);
            StringAssert.StartsWith(c.Label + " EMBOSCADO EN " + c.Leg.Definition.Name, inc.Text);
            Assert.AreEqual(0, MapGeometry.Of(c).DistanceTo(inc.Point), 1e-9, "En la posición del convoy (detenido por el contacto).");
            Assert.AreEqual(_game.Context.Clock.CurrentTick, inc.Tick, _tps * 60.0);
            Assert.AreEqual(1, _log.Total(MapIncidentKind.Ambush));
            Assert.AreEqual(0, _log.Incidents.Count(i => i.Kind == MapIncidentKind.Sighting && i.EdgeId == inc.EdgeId && i.Tick == inc.Tick),
                "La emboscada no duplica el avistamiento en el plano.");
            Assert.AreEqual(_log.TotalAll, Counter(), 1e-9, "Contador de campaña de incidencias situadas.");
            Assert.AreEqual("EMBOSCADA", MapIncidents.Label(MapIncidentKind.Ambush));

            var model = new LogisticsMapModel();
            model.Refresh(_game);
            MapIncidentMark mark = model.Incidents.First(m => m.Number == inc.Number);
            Assert.AreEqual(model.NX(inc.Point), mark.X, 1e-12);
            Assert.AreEqual(Precedence.Immediate, mark.Precedence);
            StringAssert.Contains("EMBOSCADA · HACE ", mark.Title);
            Assert.AreEqual(model.IncidentRows[0].Number, _log.Incidents.Last().Number, "Lista de la más reciente a la más antigua.");
            Assert.IsTrue(model.Edges.First(e => e.Id == inc.EdgeId).Activity > 0, "Halo de actividad hostil en el tramo.");
            Assert.IsTrue(model.Convoys[0].Contact && model.Convoys[0].Halted);
            StringAssert.Contains("(1 DETENIDO)", model.StatusText);

            model.Select(MapSelectionKind.Incident, LogisticsMapModel.Id(inc.Number));
            model.Refresh(_game);
            Assert.AreEqual(MapSelectionKind.Incident, model.SelectionKind);
            StringAssert.StartsWith("EMBOSCADA · ", model.SelectionTitle);
            Assert.AreEqual(inc.Text, model.SelectionLines[0]);
            Assert.IsTrue(model.SelectionLines.Any(l => l.StartsWith("RUTA: " + c.Leg.Definition.Name)));
            Assert.IsTrue(model.Incidents.First(m => m.Number == inc.Number).Selected);
        }

        [Test]
        public void BreakdownBlockDamageSightingAndIsolationAreChartedWhereTheyHappen()
        {
            TestGames.NoUpkeep(_game);
            Form();
            Factor(StatKeys.LogisticsRisk, 0);
            Factor(StatKeys.LogisticsBreakdown, 1000);
            SetStock(Plt, 4);
            Convoy c = Dispatch((Plt, 4));
            Until(() => c.Breakdowns > 0, 240, "Avería en marcha.");
            MapIncident br = _log.Incidents.Last(i => i.Kind == MapIncidentKind.Breakdown);
            Assert.AreEqual(Precedence.Priority, br.Precedence);
            StringAssert.Contains(": AVERÍA", br.Text);
            Assert.AreEqual(c.Leg.Definition.Id, br.EdgeId);
            RouteDefinition leg = c.Leg.Definition;
            Assert.AreEqual(0, br.Point.DistanceToSegment(MapGeometry.Of(leg.From), MapGeometry.Of(leg.To)), 1e-9);

            RouteEdgeState e = _network.Edge("rt.n1");
            int before = _log.TotalAll;
            Assert.IsTrue(RouteIncidents.Block(_game.Context, _network, e, 120, 0, 0.25));
            MapIncident block = _log.Incidents.Last();
            Assert.AreEqual(MapIncidentKind.Block, block.Kind);
            Assert.AreEqual(Precedence.Priority, block.Precedence);
            Assert.AreEqual(MapGeometry.OnRoute(e.Definition, 0.25), block.Point);
            StringAssert.StartsWith("BLOQUEO EN ", block.Text);
            Assert.AreEqual(before + 1, _log.TotalAll);

            RouteEdgeState other = _network.Edges.First(x => x.Status == RouteStatus.Open && x != e);
            Assert.IsTrue(RouteIncidents.Degrade(_game.Context, _network, other, 60, 0));
            Assert.AreEqual(MapIncidentKind.Damage, _log.Incidents.Last().Kind);
            Assert.AreEqual(MapGeometry.OnRoute(other.Definition, 0.5), _log.Incidents.Last().Point, "Por omisión, a media ruta.");
            RouteIncidents.Sighting(_game.Context, _network, other, 0.3, 0.6);
            Assert.AreEqual(MapIncidentKind.Sighting, _log.Incidents.Last().Kind);
            Assert.AreEqual(Precedence.Routine, _log.Incidents.Last().Precedence);
            int count = _log.TotalAll;
            RouteIncidents.Sighting(_game.Context, _network, other, 0.3, 0.6, false);
            Assert.AreEqual(count, _log.TotalAll, "Avistamiento sin carta: no se sitúa.");

            Factor(StatKeys.LogisticsBreakdown, 0);
            foreach (string r in new[] { "rt.bridge", "rt.canal", "rt.riverside" }) Run(new SetRouteClosedCommand(r, true));
            Minutes(RouteNetworkState.EventMinutes + 1);
            MapIncident iso = _log.Incidents.Last(i => i.Kind == MapIncidentKind.Isolated);
            Assert.AreEqual(PnNode, iso.NodeId);
            Assert.AreEqual(Precedence.Immediate, iso.Precedence);
            Assert.AreEqual(MapGeometry.Of(Node(PnNode)), iso.Point);
            Assert.AreEqual("PN SIN RUTA TERRESTRE DESDE BASE CENTRAL", iso.Text);
            Assert.AreEqual(_log.TotalAll, Counter(), 1e-9);

            var model = new LogisticsMapModel();
            model.Refresh(_game);
            MapNodeMark pn = model.Nodes.First(n => n.Id == PnNode);
            Assert.IsTrue(pn.Isolated);
            Assert.AreEqual("PN · AISLADO", pn.Label);
            StringAssert.Contains("1 PUESTO AISLADO", model.StatusText);
            Assert.IsTrue(model.Alert);
            MapEdgeMark blocked = model.Edges.First(x => x.Id == "rt.n1");
            Assert.IsTrue(blocked.Blocked);
            Assert.IsTrue(model.Edges.First(x => x.Id == "rt.bridge").Closed);
        }

        [Test]
        public void LogKeepsTwentyFourHoursCapsAtSixtyFourAndSurvivesSaveAndLoad()
        {
            Form();
            var p = new MapPoint(1, 2);
            for (int i = 0; i < 70; i++) MapIncidents.Record(_game.Context, MapIncidentKind.Sighting, p, "rt.n1", string.Empty, "AVISTAMIENTO " + i, Precedence.Routine);
            Assert.AreEqual(MapIncidentLog.MaxIncidents, _log.Incidents.Count, "Tope de 64 en el plano.");
            Assert.AreEqual(70, _log.Total(MapIncidentKind.Sighting));
            Assert.AreEqual(70, _log.TotalAll);
            Assert.AreEqual(7, _log.Incidents[0].Number, "Se retiran las más antiguas.");
            Assert.AreEqual(71, _log.NextNumber);
            long tick = _game.Context.Clock.CurrentTick;
            Assert.AreEqual(64, _log.Active(MapIncidentKind.Sighting, tick, _tps));
            Assert.AreEqual(0, _log.Active(MapIncidentKind.Block, tick, _tps));

            MapIncidents.Record(_game.Context, MapIncidentKind.Block, MapGeometry.OnRoute(_network.Edge("rt.n1").Definition, 0.4), "rt.n1", string.Empty, "BLOQUEO", Precedence.Priority);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                MapIncidentLog copy = load.Game.Context.Services.Get<MapIncidentLog>();
                Assert.AreEqual(_log.Incidents.Count, copy.Incidents.Count);
                Assert.AreEqual(_log.TotalAll, copy.TotalAll);
                Assert.AreEqual(_log.NextNumber, copy.NextNumber);
                MapIncident a = _log.Incidents.Last(), b = copy.Incidents.Last();
                Assert.AreEqual(a.Number, b.Number);
                Assert.AreEqual(a.Kind, b.Kind);
                Assert.AreEqual(a.Tick, b.Tick);
                Assert.AreEqual(a.Point, b.Point);
                Assert.AreEqual(a.EdgeId, b.EdgeId);
                Assert.AreEqual(a.Text, b.Text);
                Assert.AreEqual(a.Precedence, b.Precedence);
                Assert.AreEqual(1, copy.Total(MapIncidentKind.Block));
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(120);
                load.Game.Step(120L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
            }
            finally
            {
                load.Game?.Dispose();
            }

            Minutes(MapIncidentLog.RetentionMinutes + 1);
            tick = _game.Context.Clock.CurrentTick;
            Assert.AreEqual(0, _log.Active(MapIncidentKind.Sighting, tick, _tps) - _log.Incidents.Count(i => i.Kind == MapIncidentKind.Sighting && MapIncidentLog.AgeMinutes(i, tick, _tps) <= MapIncidentLog.RetentionMinutes));
            var model = new LogisticsMapModel();
            model.Refresh(_game);
            Assert.IsTrue(model.Incidents.All(m => m.Text != "BLOQUEO"), "Pasadas 24 h, la incidencia sale del plano.");
            int total = _log.TotalAll;
            MapIncidents.Record(_game.Context, MapIncidentKind.Damage, p, "rt.n1", string.Empty, "FIRME", Precedence.Routine);
            Assert.IsTrue(_log.Incidents.All(i => MapIncidentLog.AgeMinutes(i, _game.Context.Clock.CurrentTick, _tps) <= MapIncidentLog.RetentionMinutes),
                "Al registrar se purgan las caducadas.");
            Assert.AreEqual(total + 1, _log.TotalAll, "El total de campaña no se purga.");
        }

        // ---------------------------------------------------------------- Modelo y pestaña

        [Test]
        public void ModelProjectsTheNetworkAtScaleAndShowsAutonomyRings()
        {
            var model = new LogisticsMapModel();
            model.Refresh(_game);
            Assert.IsFalse(model.Visible, "Sin centro de control de rutas, sin plano.");
            Form();
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            Assert.AreEqual(_catalog.RouteNodes.Count, model.Nodes.Count);
            Assert.AreEqual(_network.Edges.Count, model.Edges.Count);
            double minX = _catalog.RouteNodes.Min(n => n.X), maxX = _catalog.RouteNodes.Max(n => n.X);
            double minY = _catalog.RouteNodes.Min(n => n.Y), maxY = _catalog.RouteNodes.Max(n => n.Y);
            double spanX = maxX - minX + 2 * LogisticsMapModel.MarginKm, spanY = maxY - minY + 2 * LogisticsMapModel.MarginKm;
            Assert.AreEqual(spanX / spanY, model.Aspect, 1e-9, "Escala uniforme: la proporción del terreno.");
            Assert.AreEqual(10 / spanX, model.ScaleFraction, 1e-12);
            foreach (MapNodeMark n in model.Nodes)
            {
                Assert.That(n.X, Is.InRange(0.0, 1.0));
                Assert.That(n.Y, Is.InRange(0.0, 1.0));
            }

            RouteNodeDefinition top = _catalog.RouteNodes.OrderByDescending(n => n.Y).First();
            Assert.AreEqual(LogisticsMapModel.MarginKm / spanY, model.Nodes.First(n => n.Id == top.Id).Y, 1e-9, "Norte arriba.");
            MapNodeMark baseMark = model.Nodes.First(n => n.Kind == RouteNodeKind.Base);
            Assert.IsFalse(baseMark.HasRing);
            MapNodeMark pn = model.Nodes.First(n => n.Id == PnNode);
            Assert.IsTrue(pn.HasRing);
            StringAssert.StartsWith("PN · ", pn.Label);
            StringAssert.EndsWith(" D", pn.Label);

            Stockpile post = _convoys.Depot(_catalog.Sectors.Require(Pn));
            SectorDefinition sector = _catalog.Sectors.Require(Pn);
            for (int i = 0; i < sector.Upkeep.Count; i++) post.SetAmount(sector.Upkeep[i].Item, 0);
            model.Refresh(_game);
            pn = model.Nodes.First(n => n.Id == PnNode);
            Assert.AreEqual(MapBand.Critical, pn.Band);
            Assert.AreEqual(0, pn.Ring, 1e-12);
            Assert.AreEqual("PN · 0.0 D", pn.Label);
            StringAssert.Contains("PUESTO EN RESERVA CRÍTICA", model.StatusText);
            Assert.IsTrue(model.Alert);
            for (int i = 0; i < sector.Upkeep.Count; i++) post.SetAmount(sector.Upkeep[i].Item, post.Capacity(sector.Upkeep[i].Item));
            model.Refresh(_game);
            pn = model.Nodes.First(n => n.Id == PnNode);
            Assert.AreEqual(MapBand.Ok, pn.Band);
            Assert.Greater(pn.Ring, 0);
            Assert.AreEqual(11, LogisticsMapModel.Legend.Length, "Desde 0.0.81, color por saturación y por clima.");
            StringAssert.StartsWith(_game.Context.Calendar.TimeAtTick(_game.Context.Clock.CurrentTick).ToString(), model.ClockText);
            Assert.AreEqual("SIN INCIDENCIAS EN LAS ÚLTIMAS 24 H", model.IncidentsText);
        }

        [Test]
        public void MapAgesItsIncidentsEveryCycleButRecomposesOnlyWithTheMinuteOrTheMinuteOfAge()
        {
            TestGames.NoUpkeep(_game);
            Form();
            var model = new LogisticsMapModel();
            while (_game.Context.Clock.CurrentTick % _tps != _tps / 2) _game.Step(1);
            Assert.IsTrue(RouteIncidents.Block(_game.Context, _network, _network.Edge("rt.n1"), 120, 0, 0.25));
            model.Refresh(_game);
            Assert.AreEqual(1, model.Incidents.Count);

            // A mitad de minuto, la edad entera de la incidencia cambia aparte del minuto: dos recomposiciones por
            // minuto, y en cada ciclo, la misma edad y los mismos textos que un plano recién compuesto.
            // Desde la 0.0.91 los textos que no cambian conservan su cadena: el reloj cambia solo con el minuto.
            int compositions = model.Compositions, clocks = 0;
            string clock = model.ClockText;
            for (int c = 0; c < 3 * _tps; c++)
            {
                _game.Step(1);
                model.Refresh(_game);
                if (!ReferenceEquals(clock, model.ClockText)) clocks++;
                clock = model.ClockText;
                var fresh = new LogisticsMapModel();
                fresh.Refresh(_game);
                Assert.AreEqual(fresh.Incidents.Count, model.Incidents.Count, "Ciclo " + c);
                for (int i = 0; i < model.Incidents.Count; i++)
                {
                    Assert.AreEqual(fresh.Incidents[i].Age, model.Incidents[i].Age, "Ciclo " + c);
                    Assert.AreEqual(fresh.Incidents[i].Title, model.Incidents[i].Title, "Ciclo " + c);
                }

                Assert.AreEqual(fresh.IncidentRows.Count, model.IncidentRows.Count, "Ciclo " + c);
                for (int i = 0; i < model.IncidentRows.Count; i++) Assert.AreEqual(fresh.IncidentRows[i].Age, model.IncidentRows[i].Age, "Ciclo " + c);
                Assert.AreEqual(fresh.IncidentsText, model.IncidentsText);
                Assert.AreEqual(fresh.ClockText, model.ClockText, "Ciclo " + c);
            }

            Assert.AreEqual(6, model.Compositions - compositions, "Tres minutos y tres minutos de edad, y no los " + 3 * _tps + " ciclos.");
            Assert.AreEqual(3, clocks, "El reloj escribe otra hora tres veces.");

            // La ficha de la incidencia seleccionada dice su edad entera y cuándo se retira.
            model.Select(MapSelectionKind.Incident, LogisticsMapModel.Id(_log.Incidents.Last().Number));
            model.Refresh(_game);
            for (int c = 0; c < _tps; c++)
            {
                _game.Step(1);
                model.Refresh(_game);
                var fresh = new LogisticsMapModel();
                fresh.Select(MapSelectionKind.Incident, model.SelectionId);
                fresh.Refresh(_game);
                CollectionAssert.AreEqual(fresh.SelectionLines.ToList(), model.SelectionLines.ToList(), "Ciclo " + c);
            }

            // Se retira del plano en el ciclo en que pasa de 24 h, aunque no sea de minuto.
            model.ClearSelection();
            MapIncident incident = _log.Incidents.Last();
            Minutes((int)Math.Floor(MapIncidentLog.RetentionMinutes - 1 - MapIncidentLog.AgeMinutes(incident, _game.Context.Clock.CurrentTick, _tps)));
            model.Refresh(_game);
            Assert.IsTrue(model.Incidents.Any(m => m.Number == incident.Number));
            int shown = 0;
            for (int c = 0; c < 2 * _tps; c++)
            {
                _game.Step(1);
                model.Refresh(_game);
                var fresh = new LogisticsMapModel();
                fresh.Refresh(_game);
                bool live = MapIncidentLog.AgeMinutes(incident, _game.Context.Clock.CurrentTick, _tps) <= MapIncidentLog.RetentionMinutes;
                Assert.AreEqual(live, model.Incidents.Any(m => m.Number == incident.Number), "Ciclo " + c);
                Assert.AreEqual(fresh.Incidents.Count, model.Incidents.Count, "Ciclo " + c);
                for (int i = 0; i < model.Incidents.Count; i++)
                {
                    Assert.AreEqual(fresh.Incidents[i].Number, model.Incidents[i].Number, "Ciclo " + c);
                    Assert.AreEqual(fresh.Incidents[i].Age, model.Incidents[i].Age, "Ciclo " + c);
                }

                Assert.AreEqual(fresh.IncidentRows.Count, model.IncidentRows.Count, "Ciclo " + c);
                for (int i = 0; i < model.IncidentRows.Count; i++) Assert.AreEqual(fresh.IncidentRows[i].Number, model.IncidentRows[i].Number, "Ciclo " + c);
                Assert.AreEqual(fresh.IncidentsText, model.IncidentsText, "Ciclo " + c);
                if (live) shown++;
            }

            Assert.Greater(shown, 0);
            Assert.Less(shown, 2 * _tps, "Se retira dentro del barrido.");
            Assert.AreNotEqual(0, (incident.Tick + (long)MapIncidentLog.RetentionMinutes * _tps) % _tps, "Se retira a mitad de minuto.");
        }

        /// <summary>
        /// Sostenimiento para las pruebas del plano (0.0.91): tiempo cambiante, órdenes permanentes de palés y gasóleo a
        /// todos los puestos, helicóptero, radio de tránsito de alcance corto, obras de vías, depósitos y riesgo ×3.
        /// </summary>
        private void Sustain()
        {
            GameConfig config = TestGames.Config();
            config.DynamicWeather = true;
            Create(AirCatalog(), config);
            Form();
            Grant(RouteOrderState.Unlock);
            Grant(AirliftState.Unlock);
            Grant(TransitRadioState.Unlock);
            Grant(RoadWorksState.Unlock);
            Grant(DepotState.Unlock);
            Grant("unl.lines.diesel");
            SetStock(ItemKeys.Fuel, 6000);
            SetStock(ItemKeys.Scrap, 20000);
            SetStock(ItemKeys.SpareParts, 1000);
            SetStock(ItemKeys.Explosive, 500);
            Factor(StatKeys.LogisticsRisk, 3);
            Factor(StatKeys.AirThreat, 0);
            Factor(StatKeys.RadioRange, 0.35);
            foreach (SectorDefinition sector in _catalog.Sectors)
            {
                _game.Enqueue(new CreateRouteOrderCommand(string.Empty, sector.Id, ConvoyKind.Pallets));
                _game.Enqueue(new CreateRouteOrderCommand(string.Empty, sector.Id, ConvoyKind.Fuel));
            }

            // Dos obras de vías en cola: la ficha de su ruta ofrece priorizarlas, y el plano marca su avance.
            _game.Enqueue(new OrderRoadWorkCommand("rw.canal.pave"));
            _game.Enqueue(new OrderRoadWorkCommand("rw.dunes.open"));
            // Y el depósito avanzado norte, que el plano rotula en obra y luego operativo.
            _game.Enqueue(new BuildDepotCommand("dep.north"));
            Minutes(1);
            Assert.IsTrue(_game.Context.Services.Get<DepotState>().Depots.Any(d => d.Status == DepotStatus.Building), "El depósito en obra.");
            Assert.AreEqual(2, _game.Context.Services.Get<RoadWorksState>().Works.Count(w => w.Ordered), "Las dos obras ordenadas.");
        }

        private void ForceWeather(string current, long minutes, string next)
        {
            WeatherState weather = _game.Context.Services.Get<WeatherState>();
            JsonObject o = weather.CaptureState();
            o.Set("started", true).Set("current", current).Set("since", weather.Minute).Set("until", weather.Minute + minutes).Set("next", next).Set("warned", false);
            weather.RestoreState(JsonReader.ParseObject(JsonWriter.Write(o)), new RestoreContext(_game.Context));
        }

        /// <summary>
        /// Un minuto de <see cref="Sustain()"/>: cajas cada 3 h, un vuelo a PN cada 4 h, un corte, un daño, lluvia con
        /// previsión de tormenta y la tormenta, y PN aislado por el mando unas horas.
        /// </summary>
        private void Sustain(int minute)
        {
            if (minute % 180 == 4)
            {
                foreach (string key in new[] { "plt.762", "plt.9mm", "plt.556", "plt.mortar", "plt.rations" })
                {
                    if (_catalog.Items.Contains(key)) SetStock(key, 40);
                }
            }

            if (minute % 240 == 20) _game.Enqueue(new LaunchAirliftCommand(Pn, AirMode.Land));
            if (minute == 600) RouteIncidents.Block(_game.Context, _network, _network.Edge("rt.n1"), 300, 0);
            if (minute == 900) RouteIncidents.Degrade(_game.Context, _network, _network.Edge("rt.n2"), 600, 1);
            if (minute == 1100) ForceWeather("wx.rain", 100, "wx.storm");
            if (minute == 1200) ForceWeather("wx.storm", 240, "wx.rain");
            if (minute == 1300 || minute == 1700)
            {
                foreach (string id in new[] { "rt.bridge", "rt.canal", "rt.riverside" }) _game.Enqueue(new SetRouteClosedCommand(id, minute == 1300));
            }

            Minutes(1);
        }

        /// <summary>
        /// Los textos del plano, en orden: los del modelo, los de su ficha y los de cada marca. Con <paramref name="own"/>,
        /// solo los que compone el plano con lo que lee de la partida, sin los que toma de los paneles de convoyes, del
        /// puente aéreo y del salvamento: esos guardan el itinerario y el riesgo mientras la red no cambie de revisión
        /// (como en la 0.0.86 de la base), y un plano recién creado los calcula con el tráfico y el riesgo de ahora.
        /// </summary>
        private static List<string> MapTexts(LogisticsMapModel model, bool own = false)
        {
            var texts = new List<string>();
            void Strings(object o, string where)
            {
                foreach (System.Reflection.PropertyInfo p in o.GetType().GetProperties())
                {
                    if (p.PropertyType != typeof(string) || p.Name == "SelectionId" || p.GetIndexParameters().Length > 0) continue;
                    if (own && o is LogisticsMapModel && p.Name == "SelectionTitle") continue;
                    texts.Add(where + "." + p.Name + "=" + (string)p.GetValue(o));
                }
            }

            Strings(model, "M");
            bool rows = model.SelectionKind == MapSelectionKind.Convoy || model.SelectionKind == MapSelectionKind.Sortie
                || model.SelectionKind == MapSelectionKind.Site || model.SelectionKind == MapSelectionKind.Team;
            foreach (string line in model.SelectionLines)
            {
                if (own && (rows || line.StartsWith("POR TIERRA: ", StringComparison.Ordinal) || line.StartsWith("POR AIRE: ", StringComparison.Ordinal))) continue;
                texts.Add("FICHA=" + line);
            }

            foreach (string line in model.WeatherHistory) texts.Add("TIEMPO=" + line);
            foreach (MapNodeMark m in model.Nodes) Strings(m, "N");
            foreach (MapEdgeMark m in model.Edges) Strings(m, "E");
            foreach (MapRadioMark m in model.Radio) Strings(m, "R");
            foreach (MapIncidentMark m in model.Incidents) Strings(m, "I");
            foreach (MapIncidentMark m in model.IncidentRows) Strings(m, "F");
            if (own) return texts;
            foreach (MapConvoyMark m in model.Convoys) Strings(m, "C");
            foreach (MapSortieMark m in model.Sorties) Strings(m, "V");
            foreach (MapSalvageMark m in model.Salvage) Strings(m, "S");
            foreach (MapTeamMark m in model.Teams) Strings(m, "T");
            return texts;
        }

        /// <summary>Las cadenas del plano, en el mismo orden que <see cref="MapTexts"/>, para ver si son las mismas.</summary>
        private static List<string> MapStrings(LogisticsMapModel model)
        {
            var strings = new List<string>();
            void Strings(object o)
            {
                foreach (System.Reflection.PropertyInfo p in o.GetType().GetProperties())
                {
                    if (p.PropertyType != typeof(string) || p.Name == "SelectionId" || p.GetIndexParameters().Length > 0) continue;
                    strings.Add((string)p.GetValue(o));
                }
            }

            Strings(model);
            strings.AddRange(model.SelectionLines);
            strings.AddRange(model.WeatherHistory);
            foreach (MapNodeMark m in model.Nodes) Strings(m);
            foreach (MapEdgeMark m in model.Edges) Strings(m);
            foreach (MapRadioMark m in model.Radio) Strings(m);
            foreach (MapIncidentMark m in model.Incidents) Strings(m);
            foreach (MapIncidentMark m in model.IncidentRows) Strings(m);
            foreach (MapConvoyMark m in model.Convoys) Strings(m);
            foreach (MapSortieMark m in model.Sorties) Strings(m);
            foreach (MapSalvageMark m in model.Salvage) Strings(m);
            foreach (MapTeamMark m in model.Teams) Strings(m);
            return strings;
        }

        private static List<(MapSelectionKind, string)> Selectable(LogisticsMapModel model)
        {
            var all = new List<(MapSelectionKind, string)> { (MapSelectionKind.None, null) };
            foreach (MapNodeMark m in model.Nodes) all.Add((MapSelectionKind.Node, m.Id));
            foreach (MapEdgeMark m in model.Edges) all.Add((MapSelectionKind.Edge, m.Id));
            foreach (MapConvoyMark m in model.Convoys) all.Add((MapSelectionKind.Convoy, LogisticsMapModel.Id(m.Number)));
            foreach (MapSortieMark m in model.Sorties) all.Add((MapSelectionKind.Sortie, LogisticsMapModel.Id(m.Number)));
            foreach (MapSalvageMark m in model.Salvage) all.Add((MapSelectionKind.Site, LogisticsMapModel.Id(m.Number)));
            foreach (MapTeamMark m in model.Teams) all.Add((MapSelectionKind.Team, LogisticsMapModel.Id(m.Index)));
            foreach (MapIncidentMark m in model.IncidentRows) all.Add((MapSelectionKind.Incident, LogisticsMapModel.Id(m.Number)));
            return all;
        }

        private static string F(double v, string format) => v.ToString(format, System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>
        /// Los textos que compone el plano, como los concatenaba la 0.0.86, a partir de la partida y de los números de cada
        /// marca; y los del modelo en el mismo orden. La ficha, la de un nodo, una ruta o una incidencia, sin las líneas que
        /// toma de los paneles de convoyes y del puente aéreo.
        /// </summary>
        private (List<string> Old, List<string> Now) OldAndNow(LogisticsMapModel model)
        {
            var old = new List<string>();
            var now = new List<string>();
            void Pair(string key, string expected, string actual)
            {
                old.Add(key + "=" + expected);
                now.Add(key + "=" + actual);
            }

            SimulationContext context = _game.Context;
            long tick = context.Clock.CurrentTick;
            WeatherState weather = context.Services.Get<WeatherState>();
            WeatherDefinition wx = weather.Started ? weather.Current : null;
            Pair("RELOJ", context.Calendar.TimeAtTick(tick) + " · " + _network.Phase.ToLabel() + " · RIESGO ×" + F(RouteNetworkState.PhaseRisk(_network.Phase), "0.0#")
                + (wx != null ? " · " + wx.Name : string.Empty), model.ClockText);
            int saturated = model.SaturatedRoutes, dense = model.DenseRoutes;
            Pair("CARGA", saturated + dense == 0 ? "RED FLUIDA"
                : (saturated > 0 ? saturated + (saturated == 1 ? " RUTA SATURADA" : " RUTAS SATURADAS") : string.Empty)
                + (saturated > 0 && dense > 0 ? " · " : string.Empty)
                + (dense > 0 ? dense + (dense == 1 ? " RUTA DENSA" : " RUTAS DENSAS") : string.Empty), model.LoadText);

            // Rutas.
            foreach (MapEdgeMark m in model.Edges)
            {
                RouteEdgeState e = _network.Edge(m.Id);
                RouteDefinition d = e.Definition;
                int traffic = m.Traffic;
                Pair("RUTA " + m.Id, d.Name + " (" + d.From.Callsign + "–" + d.To.Callsign + ") · " + RoadClasses.Label(e.Road) + " · " + RouteNetworkSystem.Km(d.DistanceKm)
                    + " · " + RouteNetworkTests.OldStatusOf(e) + " · RIESGO " + RouteNetworkSystem.Percent(_network.Risk(e))
                    + (traffic > 0 ? " · " + traffic + (traffic == 1 ? " CONVOY EN LA RUTA" : " CONVOYES EN LA RUTA") : string.Empty)
                    + (m.LoadBand != MapLoadBand.Free ? " · " + LogisticsMapModel.LoadLabel(m.LoadBand) + " (" + e.Traffic + "/" + m.Capacity + ")" : string.Empty)
                    + (m.WeatherLevel > 0 ? " · " + model.WeatherCode + " MARCHA " + WeatherEffects.Percent(-m.WeatherSlow) : string.Empty)
                    + (m.Works ? " · OBRA DE VÍAS " + F(m.WorksFraction * 100, "0") + " %" : string.Empty), m.Hint);
            }

            // Nodos: el depósito sobre el aislamiento, y este sobre la autonomía.
            OutpostState outposts = context.Services.Get<OutpostState>();
            DepotState depots = context.Services.Get<DepotState>();
            double factor = OutpostSystem.Factor(context);
            ForwardDepot DepotOf(RouteNodeDefinition node) => node.Kind != RouteNodeKind.Depot ? null
                : depots.Depots.FirstOrDefault(x => x.Node == node && x.Status != DepotStatus.Planned);
            foreach (MapNodeMark m in model.Nodes)
            {
                RouteNodeDefinition d = Node(m.Id);
                string label = d.Callsign;
                Outpost o = d.Kind == RouteNodeKind.Outpost ? outposts.At(d) : null;
                if (o != null && o.Lines.Count > 0)
                {
                    double days = o.Autonomy(factor);
                    label = d.Callsign + " · " + (double.IsInfinity(days) ? "∞" : F(days, "0.0")) + " D";
                }

                if (m.Isolated) label = d.Callsign + " · AISLADO";
                ForwardDepot depot = DepotOf(d);
                if (depot != null) label = d.Callsign + (depot.Operational ? " · DEPÓSITO" : " · EN OBRA " + FleetSystem.Percent(depot.Progress));
                Pair("NODO " + m.Id, label, m.Label);
                Pair("NODO " + m.Id + " AYUDA", d.Name + (string.IsNullOrEmpty(d.Description) ? string.Empty : ": " + d.Description.ToUpperInvariant())
                    + (m.Inbound > 0 ? " · " + m.Inbound + " EN CAMINO" : string.Empty), m.Hint);
            }

            // Parte meteorológico.
            if (wx != null)
            {
                long minute = _network.Minute;
                Pair("TIEMPO", wx.Name + " · " + wx.Summary + " · DESDE LAS " + WeatherState.Clock(weather.Since) + " (" + WeatherState.Span(Math.Max(0, minute - weather.Since)) + ")", model.WeatherText);
                string effects = WeatherEffects.Text(wx);
                Pair("EFECTOS", (effects.Length > 0 ? effects : "SIN EFECTO SOBRE LAS OPERACIONES") + (weather.Grounded ? " · DESPEGUES DEL PUENTE AÉREO SUSPENDIDOS" : string.Empty),
                    model.WeatherEffectsText);
                Pair("PREVISIÓN", !weather.HasForecast || weather.Next == null ? "SIN CAMBIOS PREVISTOS"
                    : "PREVISTO " + weather.Next.Name + " HACIA LAS " + WeatherState.Clock(weather.Until) + " (EN " + WeatherState.Span(Math.Max(0, weather.Until - minute)) + ")"
                    + (weather.Next.Grounded ? " · SUSPENDERÁ LOS DESPEGUES" : string.Empty), model.ForecastText);
                var history = new List<string>();
                for (int i = weather.History.Count - 1; i >= 0 && history.Count < LogisticsMapModel.HistoryRows; i--)
                {
                    WeatherSpell spell = weather.History[i];
                    if (spell.Definition == null) continue;
                    history.Add(WeatherState.Stamp(spell.From) + "–" + WeatherState.Clock(spell.To) + " · " + spell.Definition.Name + " (" + WeatherState.Span(spell.Minutes) + ")");
                }

                Pair("HISTORIAL", string.Join(" | ", history), string.Join(" | ", model.WeatherHistory));
            }

            // Convoyes: el indicativo siempre; sin enlace, lo último que se sabe.
            TransitRadioState radio = context.Services.Get<TransitRadioState>();
            foreach (MapConvoyMark m in model.Convoys)
            {
                TransitTrack t = radio.ConvoyTrack(m.Number);
                Pair("CONVOY " + m.Number, "C" + m.Number + (m.Lost ? "?" : string.Empty), m.Label);
                if (!m.Lost) continue;
                Pair("CONVOY " + m.Number + " SIN ENLACE", t.Callsign + " · SIN ENLACE DESDE LAS " + (t.LostSince >= 0 ? TransitRadio.Clock(context, t.LostSince) : "—")
                    + " · ÚLTIMO PARTE: " + (t.KnownText.Length > 0 ? t.KnownText : "SIN PARTES") + (t.NoNews > 0 ? " · SIN NOTICIAS" : string.Empty), m.Hint);
            }

            double range = TransitRadio.RangeFactor(context);
            foreach (MapRadioMark m in model.Radio)
            {
                RadioSiteState site = radio.Sites.Single(x => x.Definition.Id == m.Id);
                string state = !site.Definition.Relay ? "ESTACIÓN FIJA" : site.Down ? "FUERA DE SERVICIO" : site.Installed ? "EN SERVICIO"
                    : site.Work == RelayWork.Install ? "INSTALACIÓN EN CURSO" : "SIN INSTALAR";
                Pair("RADIO " + m.Id, site.Definition.Name + " · " + state + " · ALCANCE " + TransitRadio.Km(site.Definition.RangeKm * range) + " KM", m.Hint);
            }

            // Incidencias: la misma marca en el plano y en la lista.
            int tps = context.Clock.TicksPerSecond;
            List<MapIncident> live = _log.Incidents.Where(x => MapIncidentLog.AgeMinutes(x, tick, tps) <= MapIncidentLog.RetentionMinutes).Reverse().ToList();
            string Title(MapIncident x) => context.Calendar.TimeAtTick(x.Tick) + " · " + MapIncidents.Label(x.Kind) + " · HACE "
                + RouteNetworkSystem.Hours(Math.Floor(MapIncidentLog.AgeMinutes(x, tick, tps)));
            for (int i = 0; i < model.Incidents.Count; i++) Pair("MARCA " + i, Title(live[i]), model.Incidents[i].Title);
            for (int i = 0; i < model.IncidentRows.Count; i++) Pair("FILA " + i, Title(live[i]), model.IncidentRows[i].Title);
            int rows = model.IncidentRows.Count;
            Pair("INCIDENCIAS", live.Count == 0 ? "SIN INCIDENCIAS EN LAS ÚLTIMAS 24 H"
                : live.Count + (live.Count == 1 ? " INCIDENCIA EN LAS ÚLTIMAS 24 H" : " INCIDENCIAS EN LAS ÚLTIMAS 24 H") + (live.Count > rows ? " · LAS " + rows + " MÁS RECIENTES" : string.Empty),
                model.IncidentsText);

            // Situación.
            ConvoyState convoys = _convoys;
            AirliftState air = context.Services.Get<AirliftState>();
            int moving = convoys.Convoys.Count(c => c.Moving), halted = convoys.Convoys.Count(c => c.Halt != ConvoyHalt.None), loading = convoys.Convoys.Count - moving;
            int flights = air.Sorties.Count;
            int critical = model.Nodes.Count(n => n.HasRing && n.Band == MapBand.Critical), low = model.Nodes.Count(n => n.HasRing && n.Band == MapBand.Low);
            int cut = _network.Count(RouteStatus.Blocked), isolated = _network.IsolatedCount;
            var sb = new System.Text.StringBuilder("SITUACIÓN: ").Append(moving).Append(moving == 1 ? " CONVOY EN MARCHA" : " CONVOYES EN MARCHA");
            if (halted > 0) sb.Append(" (").Append(halted).Append(halted == 1 ? " DETENIDO)" : " DETENIDOS)");
            if (loading > 0) sb.Append(" · ").Append(loading).Append(" EN CARGA O DESCARGA");
            sb.Append(" · ").Append(flights).Append(flights == 1 ? " VUELO" : " VUELOS");
            if (critical > 0) sb.Append(" · ").Append(critical).Append(critical == 1 ? " PUESTO EN RESERVA CRÍTICA" : " PUESTOS EN RESERVA CRÍTICA");
            if (low > 0) sb.Append(" · ").Append(low).Append(low == 1 ? " PUESTO BAJO MÍNIMOS" : " PUESTOS BAJO MÍNIMOS");
            if (cut > 0) sb.Append(" · ").Append(cut).Append(cut == 1 ? " RUTA CORTADA" : " RUTAS CORTADAS");
            if (isolated > 0) sb.Append(" · ").Append(isolated).Append(isolated == 1 ? " PUESTO AISLADO" : " PUESTOS AISLADOS");
            sb.Append(" · ").Append(live.Count).Append(" INCIDENCIAS EN 24 H");
            Pair("SITUACIÓN", sb.ToString(), model.StatusText.Contains("PUNTO") ? model.StatusText.Substring(0, model.StatusText.LastIndexOf(" · ", StringComparison.Ordinal)) : model.StatusText);

            // La ficha.
            var lines = new List<string>();
            string title = null;
            if (model.SelectionKind == MapSelectionKind.Node)
            {
                RouteNodeDefinition node = Node(model.SelectionId);
                title = node.Name + " (" + node.Callsign + ")";
                if (!string.IsNullOrEmpty(node.Description)) lines.Add(node.Description.ToUpperInvariant());
                int inbound = model.Nodes.Single(n => n.Id == node.Id).Inbound;
                if (node.Kind == RouteNodeKind.Base)
                {
                    lines.Add("ORIGEN DE CONVOYES Y VUELOS: " + convoys.Convoys.Count(c => c.Phase == ConvoyPhase.Loading) + " EN FORMACIÓN · "
                        + convoys.Convoys.Count(c => c.Phase == ConvoyPhase.Return) + " DE REGRESO");
                }
                else if (node.Kind == RouteNodeKind.Depot)
                {
                    ForwardDepot depot = DepotOf(node);
                    lines.Add(depot == null ? "SIN DEPÓSITO AVANZADO: NODO DE PASO"
                        : depot.Operational ? "DEPÓSITO AVANZADO OPERATIVO · " + depot.ConvoysIn + " CONVOYES RECIBIDOS · " + depot.ConvoysOut + " DESPACHADOS"
                        : "DEPÓSITO AVANZADO EN OBRA: " + FleetSystem.Percent(depot.Progress));
                    if (inbound > 0) lines.Add(inbound + " CONVOYES EN CAMINO");
                }
                else
                {
                    OutpostLink link = _network.Outpost(node);
                    Outpost o = outposts.At(node);
                    if (link != null && link.Isolated) lines.Add("SIN RUTA TERRESTRE DESDE BASE CENTRAL DESDE HACE " + RouteNetworkSystem.Hours(_network.Minute - link.IsolatedSince));
                    if (o != null && o.Lines.Count > 0)
                    {
                        OutpostUpkeepLine limit = o.Critical(factor);
                        lines.Add("AUTONOMÍA " + OutpostSystem.Days(o.Autonomy(factor)) + (limit != null ? " · LIMITA " + _catalog.Items[limit.Item].Name : string.Empty));
                        lines.Add("EXISTENCIAS: " + string.Join(" · ", o.Lines.Select(l => _catalog.Items[l.Item].Name + " " + OutpostSystem.Days(o.DaysOf(l, factor)))));
                    }

                    if (inbound > 0) lines.Add(inbound + (inbound == 1 ? " CONVOY O VUELO EN CAMINO" : " CONVOYES O VUELOS EN CAMINO"));
                }
            }
            else if (model.SelectionKind == MapSelectionKind.Edge)
            {
                RouteEdgeState e = _network.Edge(model.SelectionId);
                RouteDefinition d = e.Definition;
                title = d.Name + " (" + d.From.Callsign + "–" + d.To.Callsign + ")";
                lines.Add(RoadClasses.Label(e.Road) + " · " + RouteNetworkSystem.Km(d.DistanceKm) + (d.Secondary ? " · VÍA SECUNDARIA" : string.Empty)
                    + (e.Fortification < 1 - 1e-9 ? " · PUESTOS DE CONTROL" : string.Empty));
                lines.Add(RouteNetworkTests.OldStatusOf(e));
                lines.Add("RIESGO " + RouteNetworkSystem.Percent(_network.Risk(e)) + " · ACTIVIDAD HOSTIL " + F(e.Activity * 100, "0") + " %");
                lines.Add("CARGA " + e.Traffic + "/" + e.Capacity + (e.Capacity == 1 ? " CONVOY · " : " CONVOYES · ") + LogisticsMapModel.LoadLabel(LogisticsMapModel.LoadBandOf(e.Load))
                    + (e.Congestion < 1 - 1e-9 ? " · MARCHA ×" + F(e.Congestion, "0.00") + " POR CONGESTIÓN" : string.Empty));
                if (wx != null)
                {
                    double slow = LogisticsMapModel.WeatherSlowOf(wx, e.Road == RoadClass.Track);
                    double risk = wx.Effect(StatKeys.LogisticsRisk);
                    lines.Add("TIEMPO: " + wx.Name + (slow > 1e-9 ? " · MARCHA " + WeatherEffects.Percent(-slow) : " · SIN PÉRDIDA DE MARCHA")
                        + (Math.Abs(risk) > 1e-9 ? " · RIESGO " + WeatherEffects.Percent(risk) : string.Empty));
                }

                int traffic = model.Edges.Single(x => x.Id == d.Id).Traffic;
                if (traffic > 0) lines.Add(traffic + (traffic == 1 ? " CONVOY EN LA RUTA" : " CONVOYES EN LA RUTA"));
                int incidents = live.Count(x => x.EdgeId == d.Id);
                lines.Add(incidents == 0 ? "SIN INCIDENCIAS EN 24 H" : incidents + (incidents == 1 ? " INCIDENCIA EN 24 H" : " INCIDENCIAS EN 24 H"));
                int remains = context.Services.Get<Logistics.Salvage.SalvageState>().Sites.Count(x => x.Edge.Definition.Id == d.Id);
                if (remains > 0) lines.Add(remains + (remains == 1 ? " PUNTO CON RESTOS EN LA RUTA" : " PUNTOS CON RESTOS EN LA RUTA"));
                RoadWorksState works = context.Services.Get<RoadWorksState>();
                var onRoute = new List<RoadWork>();
                works.OnRoute(d, onRoute);
                RoadWork first = null;
                string action = null, block = null;
                foreach (RoadWork w in onRoute)
                {
                    string blocked = w.Status == RoadWorkStatus.Planned ? RoadWorksModel.BlockOf(context, works, _eco, w) : string.Empty;
                    lines.Add("OBRA " + RoadWorkKinds.Label(w.Definition.Kind) + ": " + RoadWorksModel.StateOf(works, w, blocked));
                    if (first != null || w.Done) continue;
                    first = w;
                    if (w.Ordered)
                    {
                        action = "PRIORIZAR OBRA";
                        block = works.PositionOf(w) > 1 ? w.Name + ": PASA AL PRIMER PUESTO DE LA COLA DE OBRAS" : "YA ES LA PRIMERA DE LA COLA";
                    }
                    else
                    {
                        action = "ORDENAR " + RoadWorkKinds.Label(w.Definition.Kind);
                        block = blocked.Length == 0 ? w.Name + ": " + w.Definition.Cost.Describe(_eco.Catalog) + ". " + w.Definition.EffectText : blocked;
                    }
                }

                if (first != null)
                {
                    Pair("ACCIÓN DE OBRA", action, model.WorkActionText);
                    Pair("BLOQUEO DE OBRA", block, model.WorkBlock);
                }
            }
            else if (model.SelectionKind == MapSelectionKind.Incident)
            {
                MapIncident inc = _log.Incidents.Single(x => LogisticsMapModel.Id(x.Number) == model.SelectionId);
                double age = MapIncidentLog.AgeMinutes(inc, tick, tps);
                title = MapIncidents.Label(inc.Kind) + " · " + context.Calendar.TimeAtTick(inc.Tick);
                lines.Add(inc.Text);
                RouteEdgeState e = inc.EdgeId.Length > 0 ? _network.Edge(inc.EdgeId) : null;
                if (e != null) lines.Add("RUTA: " + e.Definition.Name + " · " + RouteNetworkTests.OldStatusOf(e));
                if (inc.NodeId.Length > 0) lines.Add("NODO: " + Node(inc.NodeId).Name);
                lines.Add("HACE " + RouteNetworkSystem.Hours(Math.Floor(age)) + " · SE RETIRA DEL PLANO EN " + RouteNetworkSystem.Hours(Math.Ceiling(MapIncidentLog.RetentionMinutes - age)));
            }

            if (title != null) Pair("TÍTULO", title, model.SelectionTitle);
            for (int i = 0; i < lines.Count; i++) Pair("FICHA " + i, lines[i], i < model.SelectionLines.Count ? model.SelectionLines[i] : "(SIN LÍNEA)");
            if (model.SelectionKind == MapSelectionKind.Edge || model.SelectionKind == MapSelectionKind.Incident)
            {
                Pair("LÍNEAS", string.Join(" | ", lines), string.Join(" | ", model.SelectionLines));
            }

            return (old, now);
        }

        [Test]
        public void TheMapComposesWhatTheOldConcatenationsSaid()
        {
            // 0.0.91: el plano compone sus textos. En dos días de sostenimiento, para la red, los puestos, el tiempo, los
            // convoyes sin enlace, la radio, las incidencias, la situación y la ficha de cada nodo, ruta e incidencia,
            // dice lo mismo que las concatenaciones de la 0.0.86.
            Sustain();
            var model = new LogisticsMapModel();
            Assert.IsTrue(model.IsOn(MapLayer.Radio) && model.IsOn(MapLayer.Threat) && model.IsOn(MapLayer.Convoys), "Todas las capas a la vista.");
            int checks = 0, lost = 0, works = 0, isolated = 0, weather = 0, history = 0, radio = 0, building = 0, grounding = 0;
            var titles = new HashSet<MapSelectionKind>();
            void Check(string where)
            {
                foreach ((MapSelectionKind kind, string id) in Selectable(model))
                {
                    if (kind != MapSelectionKind.None && kind != MapSelectionKind.Node && kind != MapSelectionKind.Edge && kind != MapSelectionKind.Incident) continue;
                    model.Select(kind, id);
                    model.Refresh(_game);
                    (List<string> old, List<string> now) = OldAndNow(model);
                    CollectionAssert.AreEqual(old, now, where + " · " + kind + " " + id);
                    lost += model.Convoys.Count(c => c.Lost);
                    if (kind == MapSelectionKind.Edge && model.HasWorkAction) works++;
                    if (model.Nodes.Any(n => n.Isolated)) isolated++;
                    if (model.Edges.Any(e => e.WeatherLevel > 0)) weather++;
                    if (model.Edges.Any(e => e.Works)) building++;
                    if (model.ForecastText.EndsWith(" · SUSPENDERÁ LOS DESPEGUES", StringComparison.Ordinal)) grounding++;
                    history = Math.Max(history, model.WeatherHistory.Count);
                    radio += model.Radio.Count;
                    titles.Add(kind);
                    checks++;
                }

                model.ClearSelection();
                model.Refresh(_game);
            }

            bool unclocked = false;
            for (int minute = 1; minute <= 2 * 1440; minute++)
            {
                Sustain(minute);
                model.Refresh(_game);
                if (!unclocked && model.Convoys.Any(c => c.Lost))
                {
                    // Un convoy sin enlace de una partida que no guardaba desde cuándo: «SIN ENLACE DESDE LAS —».
                    TransitRadioState radioState = _game.Context.Services.Get<TransitRadioState>();
                    JsonObject o = radioState.CaptureState();
                    JsonArray tracks = o.GetArray("tracks", true);
                    for (int i = 0; i < tracks.Count; i++)
                    {
                        if (tracks[i].AsObject().GetInt("contact", 0) == (int)TransitContact.Lost) tracks[i].AsObject().Remove("lost");
                    }

                    radioState.RestoreState(JsonReader.ParseObject(JsonWriter.Write(o)), new RestoreContext(_game.Context));
                    model.Refresh(_game);
                    Assert.IsTrue(model.Convoys.Any(c => c.Lost && c.Hint.Contains(" · SIN ENLACE DESDE LAS — · ")), "Sin hora de pérdida.");
                    Check("Sin hora de pérdida, minuto " + minute);
                    unclocked = true;
                }

                if (minute % 53 == 0) Check("Minuto " + minute);
            }

            Assert.IsTrue(unclocked, "Algún convoy sin enlace.");

            // Lo que dos días no traen: una ruta saturada y otra densa a la vez.
            JsonObject net = _network.CaptureState();
            List<RouteEdgeState> passable = _network.Edges.Where(e => e.Passable).ToList();
            JsonArray edges = net.GetArray("edges", true);
            for (int i = 0; i < edges.Count; i++)
            {
                JsonObject o = edges[i].AsObject();
                if (o.GetString("id", string.Empty) == passable[0].Definition.Id) o.Set("traffic", passable[0].Capacity + 2);
                if (o.GetString("id", string.Empty) == passable[1].Definition.Id) o.Set("traffic", (passable[1].Capacity + 1) / 2 + 1);
            }

            _network.RestoreState(JsonReader.ParseObject(JsonWriter.Write(net)), new RestoreContext(_game.Context));
            model.Refresh(_game);
            Assert.IsTrue(model.SaturatedRoutes > 0 && model.DenseRoutes > 0, model.LoadText);
            Check("Tráfico");

            // Un historial del tiempo que se acorta (otra partida, o una guardada antes).
            WeatherState wx = _game.Context.Services.Get<WeatherState>();
            Assert.AreEqual(LogisticsMapModel.HistoryRows, model.WeatherHistory.Count);
            JsonObject spells = wx.CaptureState();
            JsonArray kept = spells.GetArray("history", true);
            var shorter = new JsonArray();
            for (int i = kept.Count - 2; i < kept.Count; i++) shorter.Add(kept[i]);
            spells.Set("history", shorter);
            wx.RestoreState(JsonReader.ParseObject(JsonWriter.Write(spells)), new RestoreContext(_game.Context));
            model.Refresh(_game);
            Assert.AreEqual(2, model.WeatherHistory.Count);
            Check("Historial corto");

            // Un depósito que ha recibido más convoyes de los que ha despachado.
            DepotState depotState = _game.Context.Services.Get<DepotState>();
            Assert.IsTrue(depotState.Depots.Any(d => d.Operational), "El depósito norte, ya operativo.");
            JsonObject stores = depotState.CaptureState();
            JsonArray list = stores.GetArray("depots", true);
            for (int i = 0; i < list.Count; i++) list[i].AsObject().Set("in", 5).Set("out", 2);
            depotState.RestoreState(JsonReader.ParseObject(JsonWriter.Write(stores)), new RestoreContext(_game.Context));
            model.Refresh(_game);
            Assert.IsTrue(depotState.Depots.Any(d => d.Operational && d.ConvoysIn == 5 && d.ConvoysOut == 2));
            Check("Depósito con convoyes");

            // Sin consumo en los puestos: autonomía infinita.
            Factor(StatKeys.OutpostUpkeep, 0);
            model.Refresh(_game);
            Assert.IsTrue(model.Nodes.Any(n => n.Label.EndsWith(" · ∞ D", StringComparison.Ordinal)), "Autonomía infinita.");
            Check("Sin consumo");

            Assert.Greater(checks, 1000);
            Assert.AreEqual(4, titles.Count);
            Assert.Greater(lost, 0, "Convoyes sin enlace.");
            Assert.Greater(works, 0, "Rutas con obras.");
            Assert.Greater(weather, 0, "Rutas que el tiempo frena.");
            Assert.Greater(history, 1, "Y un historial del tiempo.");
            Assert.Greater(radio, 0, "Y las estaciones de radio.");
            Assert.Greater(building, 0, "Rutas con obras en curso.");
            Assert.Greater(isolated, 0, "Un puesto aislado.");
            Assert.Greater(grounding, 0, "Una previsión que suspenderá los despegues.");
        }

        [Test]
        public void TheMapSaysWhatAFreshMapSaysForEverySelectionAndKeepsWhatItDoesNotRewrite()
        {
            // 0.0.91: el plano compone sus textos sobre los del refresco anterior y reutiliza las filas de la ficha y del
            // parte meteorológico. Dos días de sostenimiento con órdenes permanentes, puente aéreo, tiempo cambiante,
            // radio de alcance corto, cortes y amenaza. Para cada cosa que se puede seleccionar, la ficha de un plano que
            // viene de otra selección dice lo mismo que la de un plano que viene sin selección y se refresca en los mismos
            // momentos, y lo que compone el plano por sí mismo, lo mismo que un plano recién creado. Lo que dice lo mismo
            // que en el refresco anterior conserva su cadena.
            Sustain();
            var cycling = new LogisticsMapModel();
            var shadow = new LogisticsMapModel();
            var steady = new LogisticsMapModel();
            List<string> before = null;
            (MapSelectionKind, string) held = (MapSelectionKind.None, null);
            var renewed = new HashSet<string>();
            int checks = 0, kept = 0, changed = 0, selections = 0, fresh = 0, lost = 0, sorties = 0, history = 0, lines = 0;
            var kinds = new HashSet<MapSelectionKind>();
            for (int minute = 1; minute <= 2 * 1440; minute++)
            {
                Sustain(minute);
                cycling.Refresh(_game);
                shadow.Refresh(_game);

                // Un plano que mantiene su selección de un minuto a otro, como el de la pestaña: lo que dice lo mismo
                // que en el minuto anterior es la misma cadena.
                if (minute % 41 == 1)
                {
                    List<(MapSelectionKind, string)> all = Selectable(steady);
                    held = all[(minute / 41 * 5) % all.Count];
                    steady.Select(held.Item1, held.Item2);
                    before = null;
                }

                // Sin la capa de amenaza, las filas de incidencias no tienen marca de la que tomar su título.
                if (minute == 1500 || minute == 2100) steady.Toggle(MapLayer.Threat);
                steady.Refresh(_game);
                List<string> now = MapStrings(steady);
                if (before != null && before.Count == now.Count)
                {
                    List<string> named = null;
                    for (int i = 0; i < now.Count; i++)
                    {
                        if (now[i] == null || !string.Equals(before[i], now[i], StringComparison.Ordinal)) continue;
                        if (ReferenceEquals(before[i], now[i]))
                        {
                            kept++;
                            continue;
                        }

                        changed++;
                        named = named ?? MapTexts(steady);
                        renewed.Add(named[i].Substring(0, named[i].IndexOf('=')));
                    }
                }

                before = now;
                if (minute % 41 != 0) continue;

                // Cada cosa seleccionable: el plano que viene de la selección anterior, el que viene sin selección y,
                // en lo que compone por sí mismo, uno recién creado.
                foreach ((MapSelectionKind kind, string id) in Selectable(cycling))
                {
                    cycling.Select(kind, id);
                    cycling.Refresh(_game);
                    shadow.Select(kind, id);
                    shadow.Refresh(_game);
                    string where = "Minuto " + minute + " · " + kind + " " + id;
                    CollectionAssert.AreEqual(MapTexts(shadow), MapTexts(cycling), where);
                    var created = new LogisticsMapModel();
                    created.Select(kind, id);
                    created.Refresh(_game);
                    CollectionAssert.AreEqual(MapTexts(created, true), MapTexts(cycling, true), where);
                    fresh += MapTexts(created, true).Count;
                    shadow.ClearSelection();
                    shadow.Refresh(_game);
                    kinds.Add(kind);
                    lines = Math.Max(lines, cycling.SelectionLines.Count);
                    selections++;
                }

                cycling.Select(held.Item1, held.Item2);
                lost += cycling.Convoys.Count(c => c.Lost);
                sorties += cycling.Sorties.Count;
                history = Math.Max(history, cycling.WeatherHistory.Count);
                checks++;
            }

            Assert.Greater(selections, 500);
            Assert.Greater(fresh, 100000);
            Assert.IsTrue(kinds.Contains(MapSelectionKind.Convoy) && kinds.Contains(MapSelectionKind.Sortie) && kinds.Contains(MapSelectionKind.Incident)
                && kinds.Contains(MapSelectionKind.Node) && kinds.Contains(MapSelectionKind.Edge), string.Join(", ", kinds));
            Assert.Greater(lost, 0, "Con la radio corta algún convoy pierde el enlace.");
            Assert.Greater(sorties, 0, "Y vuela el puente aéreo.");
            Assert.Greater(history, 1, "Y el tiempo cambia.");
            Assert.Greater(lines, 4);
            Assert.Greater(kept, 100000, "Lo que dice lo mismo conserva su cadena.");
            // Las cadenas nuevas que dicen lo mismo son las que el plano toma tal cual: los bloqueos de las acciones y los
            // títulos y líneas de la ficha que dan los paneles de convoyes y del puente aéreo y las obras, y el texto de
            // cada incidencia, que es el del registro.
            Assert.Less(changed * 200, kept, "Casi todo lo que dice lo mismo es la misma cadena.");
            var taken = new HashSet<string> { "M.LandBlock", "M.DropBlock", "M.PalletBlock", "M.FuelBlock", "M.WorkBlock", "M.SalvageBlock", "M.SelectionTitle", "FICHA", "I.Text", "F.Text" };
            CollectionAssert.IsSubsetOf(renewed, taken, string.Join(", ", renewed));
        }

        [Test]
        public void MapKeepsWhatItComposedUntilAnIncidentAgesOrALayerOrTheSelectionChange()
        {
            TestGames.NoUpkeep(_game);
            Form();
            var model = new LogisticsMapModel();
            model.Refresh(_game);
            string status = model.StatusText, clock = model.ClockText, label = model.Nodes.First(n => n.Id == PnNode).Label;
            int compositions = model.Compositions;
            model.Refresh(_game);
            Assert.AreEqual(compositions, model.Compositions, "Sin ciclo ni orden de por medio no recompone.");
            Assert.AreSame(status, model.StatusText, "Sin ciclo ni orden de por medio se conserva lo compuesto.");
            Assert.AreSame(clock, model.ClockText);
            Assert.AreSame(label, model.Nodes.First(n => n.Id == PnNode).Label);

            // Una incidencia anotada fuera de un ciclo aparece, y su edad corre con cada ciclo, también entre minutos.
            Assert.IsTrue(RouteIncidents.Block(_game.Context, _network, _network.Edge("rt.n1"), 120, 0, 0.25));
            model.Refresh(_game);
            Assert.AreEqual(1, model.Incidents.Count);
            double age = model.Incidents[0].Age;
            clock = model.ClockText;
            string title = model.Incidents[0].Title;
            compositions = model.Compositions;
            _game.Step(1);
            Assert.AreNotEqual(0, _game.Context.Clock.CurrentTick % _tps, "Un ciclo que no es de minuto.");
            model.Refresh(_game);
            Assert.AreEqual(compositions, model.Compositions, "Solo corre la edad de la marca: el plano no recompone.");
            Assert.Greater(model.Incidents[0].Age, age);
            Assert.AreSame(clock, model.ClockText, "Solo corre la edad de la marca: el plano no recompone.");
            Assert.AreSame(title, model.Incidents[0].Title);

            // Las capas y la selección son del jugador: recomponen sin ciclo de por medio.
            model.Toggle(MapLayer.Threat);
            model.Refresh(_game);
            Assert.AreEqual(0, model.Incidents.Count);
            string row = model.IncidentRows.Single().Title;
            Assert.AreEqual(title, row);
            model.Select(MapSelectionKind.Node, PnNode);
            SetStock(Plt, 0);
            model.Refresh(_game);
            Assert.AreEqual(Node(PnNode).Name + " (" + Node(PnNode).Callsign + ")", model.SelectionTitle);
            Assert.AreSame(row, model.IncidentRows.Single().Title, "Sin marca de la que tomar el título, la fila conserva el suyo.");
            Assert.IsFalse(model.CanPallets, "Sin palés en Base no hay convoy de palés.");

            // Las existencias de Base cambian fuera de un ciclo: la ficha las sigue.
            SetStock(Plt, 8);
            model.Refresh(_game);
            Assert.IsTrue(model.CanPallets, model.PalletBlock);

            // Una capa recompone el mapa sin que cambie lo que leen sus paneles de dentro (los convoyes dicen si hay
            // palés): lo que leyeron la vez anterior sigue contando para el mapa.
            model.Toggle(MapLayer.Threat);
            model.Refresh(_game);
            SetStock(Plt, 0);
            model.Refresh(_game);
            Assert.IsFalse(model.CanPallets, "Sin palés en Base no hay convoy de palés.");
            SetStock(Plt, 8);
            model.Refresh(_game);
            Assert.IsTrue(model.CanPallets, model.PalletBlock);
            model.ClearSelection();
            model.Refresh(_game);
            Assert.AreEqual(MapSelectionKind.None, model.SelectionKind);
            Assert.IsFalse(model.Nodes.First(n => n.Id == PnNode).Selected);
        }

        [Test]
        public void SelectionDrivesTheInspectorAndOrdersFromTheMap()
        {
            TestGames.NoUpkeep(_game);
            Form();
            Factor(StatKeys.LogisticsRisk, 0);
            Factor(StatKeys.LogisticsBreakdown, 0);
            var model = new LogisticsMapModel();
            model.Refresh(_game);
            Assert.AreEqual(MapSelectionKind.None, model.SelectionKind);
            Assert.AreEqual("SIN SELECCIÓN", model.SelectionTitle);
            Assert.IsNull(LogisticsMapModel.DispatchPallets(_game, model), "Sin puesto seleccionado no hay orden.");

            SetStock(Plt, 8);
            model.Select(MapSelectionKind.Node, PnNode);
            model.Refresh(_game);
            Assert.AreEqual("PUESTO AVANZADO PUENTE NORTE (PN)", model.SelectionTitle);
            Assert.IsTrue(model.HasSectorActions);
            Assert.IsTrue(model.SelectionLines.Any(l => l.StartsWith("AUTONOMÍA ")));
            Assert.IsTrue(model.SelectionLines.Any(l => l.StartsWith("EXISTENCIAS: ")));
            Assert.IsTrue(model.SelectionLines.Any(l => l.StartsWith("POR TIERRA: ")));
            Assert.IsTrue(model.Nodes.First(n => n.Id == PnNode).Selected);
            Assert.IsTrue(model.CanPallets, model.PalletBlock);
            Assert.IsFalse(model.CanLand, "Sin helicópteros en el catálogo base.");
            QuickConvoyCommand quick = LogisticsMapModel.DispatchPallets(_game, model);
            Assert.IsNotNull(quick);
            _game.Step(1);
            Assert.AreEqual(1, _convoys.Convoys.Count, "Convoy de palés despachado desde el plano.");
            Convoy c = _convoys.Convoys[0];
            Assert.AreEqual(Node(PnNode), c.Target);

            model.Select(MapSelectionKind.Convoy, LogisticsMapModel.Id(c.Number));
            model.Refresh(_game);
            Assert.AreEqual(MapSelectionKind.Convoy, model.SelectionKind);
            StringAssert.Contains(c.Number.ToString(), model.SelectionTitle);
            Assert.IsFalse(model.HasSectorActions || model.HasRouteActions);
            Assert.IsTrue(model.Convoys[0].Selected);

            model.Toggle(MapLayer.Convoys);
            model.Refresh(_game);
            Assert.IsFalse(model.IsOn(MapLayer.Convoys));
            Assert.AreEqual(0, model.Convoys.Count, "Capa de convoyes apagada.");
            model.Toggle(MapLayer.Convoys);
            model.Refresh(_game);
            Assert.AreEqual(1, model.Convoys.Count);
            int structure = model.StructureRevision;
            model.Refresh(_game);
            Assert.AreEqual(structure, model.StructureRevision, "Mismo número de marcas: sin reconstrucción.");

            model.Select(MapSelectionKind.Edge, "rt.bridge");
            model.Refresh(_game);
            Assert.IsTrue(model.HasRouteActions);
            Assert.AreEqual("CERRAR RUTA", model.CloseText);
            Assert.IsFalse(model.CanPrioritize);
            Assert.AreEqual("LA RUTA NO ESTÁ BLOQUEADA", model.PrioritizeBlock);
            Assert.IsNull(LogisticsMapModel.Prioritize(_game, model));
            Assert.IsNotNull(LogisticsMapModel.ToggleRoute(_game, model));
            _game.Step(1);
            Assert.IsTrue(_network.Edge("rt.bridge").Closed, "Ruta cerrada desde el plano.");
            model.Refresh(_game);
            Assert.AreEqual("REABRIR RUTA", model.CloseText);
            Assert.IsTrue(model.Edges.First(e => e.Id == "rt.bridge").Closed);
            Assert.IsTrue(model.Edges.First(e => e.Id == "rt.bridge").Selected);

            RouteIncidents.Block(_game.Context, _network, _network.Edge("rt.n1"), 600, 0);
            model.Select(MapSelectionKind.Edge, "rt.n1");
            model.Refresh(_game);
            Assert.IsTrue(model.CanPrioritize, model.PrioritizeBlock);
            Assert.IsNotNull(LogisticsMapModel.Prioritize(_game, model));
            _game.Step(1);
            Assert.AreSame(_network.Edge("rt.n1"), _network.ClearingPriority);
            model.Refresh(_game);
            Assert.AreEqual("YA ES EL DESPEJE PRIORITARIO", model.PrioritizeBlock);
            Assert.IsTrue(model.SelectionLines.Any(l => l.StartsWith("1 INCIDENCIA EN 24 H")));

            model.Select(MapSelectionKind.Convoy, "999");
            model.Refresh(_game);
            Assert.AreEqual(MapSelectionKind.None, model.SelectionKind, "Una selección que ya no existe se retira.");
            Assert.AreEqual("SIN SELECCIÓN", model.SelectionTitle);
        }

        [Test]
        public void MapTabUnlocksWithTheRouteCenterOnF4()
        {
            var cc = new CommandCenterModel();
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            cc.Tabs.Refresh(unlocks);
            TabInfo tab = cc.Tabs.Get(CommandTab.Map);
            Assert.AreEqual("MAPA", tab.Label);
            Assert.AreEqual("F4", tab.Hotkey);
            Assert.AreEqual(RouteNetworkState.Unlock, tab.UnlockId);
            Assert.IsFalse(tab.Available);
            Assert.AreEqual("SIN CENTRO DE CONTROL DE RUTAS", tab.LockedReason);
            Assert.AreEqual(CommandTab.Map, cc.Tabs.Tabs[3].Tab, "Tras LOGÍSTICA.");
            Assert.AreEqual("ARCHIVO", cc.Tabs.Get(CommandTab.Archive).Label);
            Form();
            cc.Tabs.Refresh(unlocks);
            Assert.IsTrue(cc.Tabs.Get(CommandTab.Map).Available);
            Assert.IsTrue(cc.Tabs.Select(CommandTab.Map));
            cc.RefreshSlow(_game, null, null);
            Assert.IsTrue(cc.Map.Visible, "La pestaña MAPA refresca el plano.");
        }
    }
}
