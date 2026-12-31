using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Air;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Map;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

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

        private void Create(GameCatalog catalog)
        {
            _game?.Dispose();
            _game = GameComposition.CreateGame(TestGames.Config(), null, catalog);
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
            Assert.AreEqual(9, LogisticsMapModel.Legend.Length, "Desde 0.0.39, alcance de radio y unidades sin enlace.");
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
            int recomposed = 0;
            string clock = model.ClockText;
            for (int c = 0; c < 3 * _tps; c++)
            {
                _game.Step(1);
                model.Refresh(_game);
                if (!ReferenceEquals(clock, model.ClockText)) recomposed++;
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

            Assert.AreEqual(6, recomposed, "Tres minutos y tres minutos de edad, y no los " + 3 * _tps + " ciclos.");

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

        [Test]
        public void MapKeepsWhatItComposedUntilAnIncidentAgesOrALayerOrTheSelectionChange()
        {
            TestGames.NoUpkeep(_game);
            Form();
            var model = new LogisticsMapModel();
            model.Refresh(_game);
            string status = model.StatusText, clock = model.ClockText, label = model.Nodes.First(n => n.Id == PnNode).Label;
            model.Refresh(_game);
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
            _game.Step(1);
            Assert.AreNotEqual(0, _game.Context.Clock.CurrentTick % _tps, "Un ciclo que no es de minuto.");
            model.Refresh(_game);
            Assert.Greater(model.Incidents[0].Age, age);
            Assert.AreSame(clock, model.ClockText, "Solo corre la edad de la marca: el plano no recompone.");
            Assert.AreSame(title, model.Incidents[0].Title);

            // Las capas y la selección son del jugador: recomponen sin ciclo de por medio.
            model.Toggle(MapLayer.Threat);
            model.Refresh(_game);
            Assert.AreEqual(0, model.Incidents.Count);
            model.Select(MapSelectionKind.Node, PnNode);
            SetStock(Plt, 0);
            model.Refresh(_game);
            Assert.AreEqual(Node(PnNode).Name + " (" + Node(PnNode).Callsign + ")", model.SelectionTitle);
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
