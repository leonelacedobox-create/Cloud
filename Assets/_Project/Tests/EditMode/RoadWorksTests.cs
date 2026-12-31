using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Map;
using Retaguardia.Logistics.Routes;
using Retaguardia.Logistics.Works;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.37: vías secundarias, obras de vías (apertura, afirmado, puestos de control) y redundancia de la red.</summary>
    public sealed class RoadWorksTests
    {
        private GameManager _game;
        private RouteNetworkState _network;
        private RoadWorksState _works;
        private EconomyState _eco;
        private GameCatalog _catalog;
        private int _tps;

        [SetUp]
        public void SetUp() => _game = Create(out _network, out _works, out _eco, out _catalog);

        [TearDown]
        public void TearDown() => _game.Dispose();

        private GameManager Create(out RouteNetworkState network, out RoadWorksState works, out EconomyState eco, out GameCatalog catalog)
        {
            GameManager game = GameComposition.CreateGame(TestGames.Config());
            game.Start();
            network = game.Context.Services.Get<RouteNetworkState>();
            works = game.Context.Services.Get<RoadWorksState>();
            eco = game.Context.Services.Get<EconomyState>();
            catalog = game.Context.Services.Get<GameCatalog>();
            _tps = game.Config.TicksPerSecond;
            return game;
        }

        private static void Grant(GameManager game, string unlock) => game.Context.Services.Get<UnlockState>().GrantSilently(unlock);

        private void Grant(string unlock) => Grant(_game, unlock);

        private void Minutes(int minutes) => _game.Step((long)minutes * _tps);

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private static void Modifier(GameManager game, string stat, ModifierKind kind, double value) =>
            game.Context.Modifiers.SetSource("test." + stat, new[] { new StatModifier(stat, kind, value) });

        private void Modifier(string stat, ModifierKind kind, double value) => Modifier(_game, stat, kind, value);

        private static void Stock(EconomyState eco, string key, double amount)
        {
            ItemId item = eco.Catalog.Require(key);
            if (eco.Base.Capacity(item) < amount) eco.Base.SetCapacity(item, amount);
            eco.Base.SetAmount(item, amount);
        }

        /// <summary>Material de sobra para cualquier obra del catálogo.</summary>
        private static void Supply(EconomyState eco)
        {
            Stock(eco, ItemKeys.Scrap, 20000);
            Stock(eco, ItemKeys.SpareParts, 1000);
            Stock(eco, ItemKeys.Explosive, 500);
            Stock(eco, ItemKeys.Fuel, 8000);
            Stock(eco, ItemKeys.Box762, 100);
        }

        /// <summary>Red y obras autorizadas, material en Base Central.</summary>
        private void Ready(bool supply = true)
        {
            Grant(RouteNetworkState.Unlock);
            Grant(RoadWorksState.Unlock);
            // Tres minutos: las bonificaciones de los sectores sostenidos (0.0.51) entran en vigor con el enlace
            // y la red de rutas las recoge al minuto siguiente; las medidas de referencia ya las incluyen.
            Minutes(3);
            if (supply) Supply(_eco);
        }

        private bool Logged(string text) => _game.Log.FindLatestContaining(text).IsValid;

        private RoadWork Work(string id) => _works.Find(id);

        private RouteNodeDefinition Node(string id) => _catalog.RouteNodes.Require(id);

        private void Until(Func<bool> condition, int maxMinutes, string what)
        {
            for (int i = 0; i < maxMinutes; i++)
            {
                if (condition()) return;
                Minutes(1);
            }

            Assert.IsTrue(condition(), what);
        }

        private OrderRoadWorkCommand Order(string id) => Run(new OrderRoadWorkCommand(id));

        private static InMemoryCatalogSource ProjectCopy() => new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));

        private static string Rejects(string document, Action<JsonArray> change)
        {
            InMemoryCatalogSource src = ProjectCopy();
            JsonObject doc = JsonReader.ParseObject(src.Get(document));
            change(doc.GetArray("entries"));
            src.Set(document, JsonWriter.Write(doc));
            var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            return ex.Message;
        }

        private static JsonObject Entry(JsonArray entries, string id)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                var o = (JsonObject)entries[i];
                if (o.GetString("id") == id) return o;
            }

            throw new ArgumentException(id);
        }

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void CatalogDefinesSecondaryRoutesEachWithItsOpeningWork()
        {
            List<RouteDefinition> secondary = _catalog.Routes.Where(r => r.Secondary).ToList();
            CollectionAssert.AreEqual(new[] { "rt.north_cross", "rt.viaduct", "rt.gravel", "rt.reservoir", "rt.dunes" }, secondary.Select(r => r.Id).ToArray());
            Assert.AreEqual(13, _catalog.RoadWorks.Count);
            Assert.AreEqual(5, _catalog.RoadWorks.Count(w => w.Kind == RoadWorkKind.Open));
            Assert.AreEqual(4, _catalog.RoadWorks.Count(w => w.Kind == RoadWorkKind.Pave));
            Assert.AreEqual(4, _catalog.RoadWorks.Count(w => w.Kind == RoadWorkKind.Fortify));
            foreach (RouteDefinition r in secondary)
            {
                Assert.AreEqual(1, _catalog.RoadWorks.Count(w => w.Kind == RoadWorkKind.Open && w.Route == r), r.Id);
                Assert.LessOrEqual(r.From.StraightKm(r.To), r.DistanceKm + 0.5, "La recta del plano no supera la carretera: " + r.Id);
            }

            Assert.IsTrue(_catalog.RoadWorks.All(w => !w.Cost.IsEmpty && w.BuildHours > 0));
            Assert.AreEqual("rw.gravel.open", _catalog.RoadWorks.Require("rw.gravel.pave").Requires.Id);
            Assert.AreEqual(0.6, _catalog.RoadWorks.Require("rw.ring.fort").RiskFactor, 1e-12);
            Assert.AreEqual("unl.fleet.escort", _catalog.RoadWorks.Require("rw.ring.fort").Unlock);
            StringAssert.StartsWith("ABRE DIE–CE · CARRETERA · 43 KM", _catalog.RoadWorks.Require("rw.reservoir.open").EffectText);
            StringAssert.StartsWith("PISTA → CARRETERA EN BC–PN: MARCHA ×1.45", _catalog.RoadWorks.Require("rw.canal.pave").EffectText);
            StringAssert.Contains("17 RUTAS Y 5 VÍAS SECUNDARIAS", _catalog.Summary());
            StringAssert.Contains("13 OBRAS DE VÍAS", _catalog.Summary());

            // Sin abrir no cuentan: el mapa las tiene, el planificador no las usa.
            Assert.AreEqual(5, _network.UnopenedCount);
            Assert.IsTrue(_network.Edges.Where(e => e.Definition.Secondary).All(e => !e.Opened && !e.Passable));
            Assert.AreEqual(17, _network.Count(RouteStatus.Open));
            RoutePlan ce = RoutePlanner.Plan(_network, _network.Base, Node("node.outpost_ce"), 55);
            Assert.AreEqual("BC › DIE › ZI › CE", ce.Path);
            Assert.AreEqual("HC, DF, ZI", Logistics.Depots.DepotState.ServedText(_catalog, Node("node.depot_east")), "El depósito sirve por la red principal.");
        }

        [Test]
        public void CatalogRejectsInconsistentWorksAndSecondaryRoutes()
        {
            StringAssert.Contains("solo se abren vías secundarias", Rejects(CatalogDocuments.RoadWorks, e => Entry(e, "rw.gravel.open").Set("route", "rt.canal")));
            StringAssert.Contains("una autovía no admite afirmado", Rejects(CatalogDocuments.RoadWorks, e => Entry(e, "rw.canal.pave").Set("route", "rt.n1")));
            StringAssert.Contains("exige antes su apertura", Rejects(CatalogDocuments.RoadWorks, e => Entry(e, "rw.gravel.pave").Remove("requires")));
            StringAssert.Contains("obra previa desconocida", Rejects(CatalogDocuments.RoadWorks, e => Entry(e, "rw.canal.pave").Set("requires", "rw.nada")));
            StringAssert.Contains("ciclo", Rejects(CatalogDocuments.RoadWorks, e =>
            {
                Entry(e, "rw.canal.pave").Set("requires", "rw.riverside.pave");
                Entry(e, "rw.riverside.pave").Set("requires", "rw.canal.pave");
            }));
            StringAssert.Contains("ya tiene puestos de control", Rejects(CatalogDocuments.RoadWorks, e => Entry(e, "rw.containment.fort").Set("route", "rt.ring")));
            StringAssert.Contains("ya tiene obra de apertura", Rejects(CatalogDocuments.RoadWorks, e => Entry(e, "rw.dunes.open").Set("route", "rt.gravel")));
            StringAssert.Contains("vía secundaria sin obra de apertura", Rejects(CatalogDocuments.RoadWorks, e =>
            {
                JsonObject dunes = Entry(e, "rw.dunes.open");
                dunes.Set("kind", "pave");
                dunes.Set("route", "rt.riverside");
                Entry(e, "rw.riverside.pave").Set("route", "rt.salt_flats");
                Entry(e, "rw.salt.pave").Set("route", "rt.canal");
                Entry(e, "rw.canal.pave").Set("route", "rt.viaduct");
                Entry(e, "rw.canal.pave").Set("requires", "rw.viaduct.open");
            }));
        }

        // ---------------------------------------------------------------- Autorización y órdenes

        [Test]
        public void RoadWorksUnlockAfterThreeClearedBlocksAndAnnounceTheCatalog()
        {
            Grant(RouteNetworkState.Unlock);
            Minutes(2);
            Assert.AreEqual(RoadWorkOrderResult.Locked, Order("rw.north_cross.open").Result);
            for (int i = 0; i < 3; i++) _game.Context.Counters.Increment(LogisticsCounters.RouteCleared);
            Minutes(3);
            Assert.IsTrue(_game.Context.Services.Get<UnlockState>().IsUnlocked(RoadWorksState.Unlock), "Tres despejes de zapadores autorizan las obras de vías.");
            Minutes(1);
            Assert.IsTrue(_works.Announced);
            Assert.IsTrue(Logged("SECCIÓN DE OBRAS DE VÍAS EN SERVICIO: 13 OBRAS EN CATÁLOGO, 5 VÍAS SECUNDARIAS SIN ABRIR"));
        }

        [Test]
        public void OrdersPayMaterialAndRespectPrerequisitesQueueAndAuthorization()
        {
            Ready();
            Stock(_eco, ItemKeys.Scrap, 100);
            OrderRoadWorkCommand poor = Order("rw.north_cross.open");
            Assert.AreEqual(RoadWorkOrderResult.NoMaterial, poor.Result);
            StringAssert.Contains("CHATARRA", poor.Detail);
            Supply(_eco);

            Assert.AreEqual(RoadWorkOrderResult.NotReady, Order("rw.gravel.pave").Result, "El afirmado de las graveras exige su apertura.");
            Assert.AreEqual(RoadWorkOrderResult.Locked, Order("rw.ring.fort").Result, "Los puestos de control exigen las secciones de escolta.");

            double scrap = _eco.Base.Get(_eco.Catalog.Require(ItemKeys.Scrap));
            OrderRoadWorkCommand ok = Order("rw.viaduct.open");
            Assert.AreEqual(RoadWorkOrderResult.Done, ok.Result, ok.Detail);
            Assert.AreEqual(scrap - 900, _eco.Base.Get(_eco.Catalog.Require(ItemKeys.Scrap)), 1e-9, "Material entregado al ordenar.");
            Assert.AreEqual(RoadWorkStatus.Ordered, Work("rw.viaduct.open").Status);
            Assert.AreEqual(RoadWorkOrderResult.AlreadyOrdered, Order("rw.viaduct.open").Result);
            Assert.IsTrue(Logged("OBRA ORDENADA: TABLERO PROVISIONAL DEL VIADUCTO (APERTURA) EN PASO DEL VIADUCTO (DF–HC)"));

            foreach (string id in new[] { "rw.north_cross.open", "rw.gravel.open", "rw.reservoir.open", "rw.dunes.open", "rw.canal.pave" })
            {
                Assert.AreEqual(RoadWorkOrderResult.Done, Order(id).Result, id);
            }

            Assert.AreEqual(RoadWorksState.MaxOrdered, _works.OrderedCount);
            Assert.AreEqual(RoadWorkOrderResult.QueueFull, Order("rw.salt.pave").Result);
            Assert.AreEqual(1, _works.PositionOf(Work("rw.viaduct.open")));
            Assert.AreEqual(6, _works.PositionOf(Work("rw.canal.pave")));

            Assert.AreEqual(RoadWorkOrderResult.Done, Run(new PrioritizeRoadWorkCommand("rw.canal.pave")).Result);
            Assert.AreEqual(1, _works.PositionOf(Work("rw.canal.pave")));
            Assert.AreEqual(RoadWorkOrderResult.NoChange, Run(new PrioritizeRoadWorkCommand("rw.canal.pave")).Result);

            Grant("unl.fleet.escort");
            Assert.AreEqual(RoadWorkOrderResult.Done, Run(new CancelRoadWorkCommand("rw.dunes.open")).Result);
            Assert.AreEqual(RoadWorkOrderResult.Done, Order("rw.ring.fort").Result, "Autorizadas las escoltas, los puestos de control se ordenan.");
        }

        [Test]
        public void CancelRefundsAllBeforeStartingAndHalfOnceStarted()
        {
            // Material justo: la capacidad de granel es compartida y un exceso de existencias la ocupa.
            Ready(false);
            ItemId scrap = _eco.Catalog.Require(ItemKeys.Scrap);
            Stock(_eco, ItemKeys.Fuel, 320);
            Stock(_eco, ItemKeys.Scrap, 300);
            Assert.AreEqual(RoadWorkOrderResult.Done, Order("rw.north_cross.open").Result);
            Stock(_eco, ItemKeys.Scrap, 400);
            Assert.AreEqual(RoadWorkOrderResult.Done, Order("rw.gravel.open").Result);
            // Una sola sección: la primera obra trabaja, la segunda espera sin empezar.
            Minutes(5);
            Assert.Greater(Work("rw.north_cross.open").Progress, 0);
            Assert.AreEqual(0, Work("rw.gravel.open").Progress);
            Assert.AreEqual(RoadWorkHold.NoSection, Work("rw.gravel.open").Hold);

            // La recogida de chatarra de la industria también ingresa: se descuenta con su contador.
            Stock(_eco, ItemKeys.Scrap, 0);
            double collected = _game.Context.Counters.Get(Industry.ProductionCounters.ScrapCollected);
            CancelRoadWorkCommand idle = Run(new CancelRoadWorkCommand("rw.gravel.open"));
            Assert.AreEqual(1.0, idle.Refunded);
            Assert.AreEqual(400, _eco.Base.Get(scrap) - (_game.Context.Counters.Get(Industry.ProductionCounters.ScrapCollected) - collected), 1e-9, "Sin empezar: todo el material.");
            Stock(_eco, ItemKeys.Scrap, 0);
            collected = _game.Context.Counters.Get(Industry.ProductionCounters.ScrapCollected);
            CancelRoadWorkCommand started = Run(new CancelRoadWorkCommand("rw.north_cross.open"));
            Assert.AreEqual(RoadWorksState.StartedRefund, started.Refunded);
            Assert.AreEqual(300 * RoadWorksState.StartedRefund, _eco.Base.Get(scrap) - (_game.Context.Counters.Get(Industry.ProductionCounters.ScrapCollected) - collected), 1e-9,
                "Empezada: la mitad.");
            Assert.AreEqual(0, started.Wasted);
            Assert.AreEqual(RoadWorkStatus.Planned, Work("rw.north_cross.open").Status);
            Assert.AreEqual(0, Work("rw.north_cross.open").Progress);
            Assert.AreEqual(2, _works.TotalCanceled);
            Assert.AreEqual(RoadWorkOrderResult.Invalid, Run(new CancelRoadWorkCommand("rw.north_cross.open")).Result);
            Assert.IsTrue(Logged("OBRA CANCELADA: APERTURA DE LA TRAVESÍA NORTE. MATERIAL RECUPERADO DE LA TRAZA"));

            // Con el almacén lleno, lo que no cabe se pierde y se informa.
            Stock(_eco, ItemKeys.Scrap, 300);
            Stock(_eco, ItemKeys.Fuel, 120);
            Assert.AreEqual(RoadWorkOrderResult.Done, Order("rw.north_cross.open").Result);
            Stock(_eco, ItemKeys.Scrap, _eco.Base.EffectiveCapacity(scrap));
            CancelRoadWorkCommand full = Run(new CancelRoadWorkCommand("rw.north_cross.open"));
            Assert.AreEqual(300, full.Wasted, 1e-9);
            Assert.IsTrue(Logged("SIN CAPACIDAD EN ALMACÉN PARA 300 UNIDADES: SE PIERDEN"));
        }

        // ---------------------------------------------------------------- Avance de la obra

        [Test]
        public void SectionsClearBlocksFirstAndWorkAtThePhaseRate()
        {
            Ready();
            Order("rw.north_cross.open");
            Minutes(1);
            RoadWork w = Work("rw.north_cross.open");
            Assert.IsTrue(w.Working);
            Assert.AreEqual(1, _network.Engineers);

            // Un bloqueo en cualquier ruta se lleva la única sección.
            Assert.IsTrue(RouteIncidents.Block(_game.Context, _network, _network.Edge("rt.salt_flats"), 600, 0));
            Minutes(1);
            Assert.AreEqual(0, _network.IdleEngineers);
            Assert.IsFalse(w.Working);
            Assert.AreEqual(RoadWorkHold.NoSection, w.Hold);
            double frozen = w.Progress;
            Minutes(10);
            Assert.AreEqual(frozen, w.Progress, 1e-12, "Sin sección la obra no avanza.");

            // Una segunda sección vuelve a la obra mientras la primera despeja.
            Modifier(StatKeys.LogisticsEngineers, ModifierKind.Add, 1);
            Minutes(1);
            Assert.AreEqual(2, _network.Engineers);
            Assert.IsTrue(w.Working);
            double p0 = w.Progress;
            Minutes(1);
            double expected = RoadWorksState.PhaseRate(_network.Phase);
            Assert.AreEqual(expected, w.Progress - p0, 1e-9, "Un minuto de sección al ritmo de la fase del día.");

            Assert.AreEqual(1.0, RoadWorksState.PhaseRate(DayPhase.Day));
            Assert.AreEqual(0.8, RoadWorksState.PhaseRate(DayPhase.Dusk));
            Assert.AreEqual(0.5, RoadWorksState.PhaseRate(DayPhase.Night));

            Modifier(StatKeys.RoadWorksSpeed, ModifierKind.Multiply, 2);
            Minutes(1);
            double p1 = w.Progress;
            Minutes(1);
            Assert.AreEqual(2 * RoadWorksState.PhaseRate(_network.Phase), w.Progress - p1, 1e-9, "La maquinaria de obra multiplica el ritmo.");
        }

        [Test]
        public void ABlockedRouteHoldsItsOwnWorks()
        {
            Ready();
            Modifier(StatKeys.LogisticsEngineers, ModifierKind.Add, 1);
            _game.Step(1);
            Supply(_eco);
            Order("rw.canal.pave");
            Minutes(2);
            RoadWork w = Work("rw.canal.pave");
            Assert.IsTrue(w.Working);
            Assert.IsTrue(RouteIncidents.Block(_game.Context, _network, _network.Edge("rt.canal"), 600, 0));
            Minutes(1);
            Assert.AreEqual(RoadWorkHold.RouteBlocked, w.Hold, "Con la ruta cortada no se afirma.");
            Assert.AreEqual(1, _network.IdleEngineers, "La otra sección queda libre: una despeja el camino del canal.");
        }

        [Test]
        public void OpeningTheReservoirRoadShortensCeAndRemovesWeakPoints()
        {
            Ready();
            Modifier(StatKeys.RoadWorksSpeed, ModifierKind.Multiply, 20);
            _game.Step(1);
            Supply(_eco);
            RouteNodeDefinition ce = Node("node.outpost_ce");
            RoutePlan before = RoutePlanner.Plan(_network, _network.Base, ce, 55, RouteCriterion.Fastest);
            int weakBefore = RouteRedundancy.WeakPoints(_network).Count;
            RouteEdgeState reservoir = _network.Edge("rt.reservoir");
            RouteVariant variant = RouteVariant.After(reservoir, _catalog.RoadWorks.Require("rw.reservoir.open"));
            RoutePlan supposed = RoutePlanner.Plan(_network, _network.Base, ce, 55, RouteCriterion.Fastest, variant);
            Assert.AreEqual("BC › DIE › CE", supposed.Path, "El supuesto de la obra ya muestra el atajo.");
            Assert.IsFalse(reservoir.Opened, "El supuesto no toca el estado.");

            Order("rw.reservoir.open");
            RoadWork w = Work("rw.reservoir.open");
            Until(() => w.ReconDone, 60, "Reconocimiento terminado.");
            Assert.IsTrue(w.Finding >= 0 ? w.Extra > 0 && Logged("RECONOCIMIENTO DE CARRETERA DEL EMBALSE (DIE–CE): " + RoadWorksState.Findings[w.Finding])
                : w.Extra == 0 && Logged("RECONOCIMIENTO DE CARRETERA DEL EMBALSE (DIE–CE) SIN OBSTÁCULOS"));
            if (w.Finding >= 0) Assert.AreEqual(Math.Round(28 * 60 * RoadWorksState.FindingSurcharge[w.Finding] / 10.0) * 10.0, w.Extra, 1e-9);
            Until(() => w.Done, 600, "Obra terminada.");

            Assert.IsTrue(reservoir.Opened);
            Assert.IsTrue(reservoir.Passable);
            Assert.AreEqual(4, _network.UnopenedCount);
            Assert.AreEqual(1, _works.TotalOpened);
            Assert.AreEqual(1, _game.Context.Counters.Get(LogisticsCounters.WorksOpened));
            RoutePlan after = RoutePlanner.Plan(_network, _network.Base, ce, 55, RouteCriterion.Fastest);
            Assert.AreEqual("BC › DIE › CE", after.Path);
            Assert.AreEqual(58, after.DistanceKm, 1e-9);
            Assert.Less(after.Hours, before.Hours);
            Assert.AreEqual(supposed.Hours, after.Hours, 1e-9, "El supuesto coincide con la red real.");
            Assert.Less(RouteRedundancy.WeakPoints(_network).Count, weakBefore + 1);
            Assert.IsTrue(Logged("VÍA SECUNDARIA ABIERTA AL TRÁFICO: CARRETERA DEL EMBALSE (DIE–CE), CARRETERA DE 43 KM"));
            Assert.IsTrue(Logged("ITINERARIOS MEJORADOS: CE "));

            // Ya abierta, la vía tiene tráfico: se puede cerrar y sufre incidencias como las demás.
            Assert.AreEqual(RouteOrderResult.Done, Run(new SetRouteClosedCommand("rt.reservoir", true)).Result);
            Assert.AreEqual(RouteOrderResult.Invalid, Run(new SetRouteClosedCommand("rt.dunes", true)).Result, "Una vía sin abrir no se cierra.");
        }

        [Test]
        public void PavingAndCheckpointsChangeSpeedAndRisk()
        {
            Ready();
            Grant("unl.fleet.escort");
            Modifier(StatKeys.RoadWorksSpeed, ModifierKind.Multiply, 20);
            Modifier(StatKeys.LogisticsEngineers, ModifierKind.Add, 1);
            _game.Step(1);
            Supply(_eco);
            RouteEdgeState canal = _network.Edge("rt.canal");
            RouteEdgeState ring = _network.Edge("rt.ring");
            double slow = _network.Hours(canal, 55);
            double risky = _network.Risk(ring, DayPhase.Day);
            Order("rw.canal.pave");
            Order("rw.ring.fort");
            Until(() => Work("rw.canal.pave").Done && Work("rw.ring.fort").Done, 600, "Obras terminadas.");
            Assert.AreEqual(RoadClass.Road, canal.Road);
            Assert.AreEqual(RoadClass.Track, canal.Definition.Road, "El catálogo no cambia.");
            Assert.AreEqual(slow * 0.55 / 0.8, _network.Hours(canal, 55), 1e-9);
            Assert.AreEqual(0.6, ring.Fortification, 1e-12);
            Assert.AreEqual(risky * 0.6, _network.Risk(ring, DayPhase.Day), 1e-9);
            Assert.AreEqual(risky, _network.Risk(ring, DayPhase.Day, 1), 1e-9);
            Assert.IsTrue(Logged("AFIRMADO TERMINADO EN CAMINO DEL CANAL (BC–PN): FIRME DE CARRETERA"));
            Assert.IsTrue(Logged("PUESTOS DE CONTROL OPERATIVOS EN RONDA URBANA (HC–ZI): RIESGO BASE ×0.60"));
            Assert.AreEqual(2, _game.Context.Counters.Get(LogisticsCounters.WorksCompleted));
        }

        [Test]
        public void AttacksSetTheWorksBackAndAreChartedOnTheMap()
        {
            Ready();
            Order("rw.dunes.open");
            Modifier(StatKeys.LogisticsRisk, ModifierKind.Multiply, 10000);
            _game.Step(1);
            Supply(_eco);
            RoadWork w = Work("rw.dunes.open");
            Until(() => w.Attacks > 0, 30, "Con amenaza extrema la obra sufre un ataque en la primera evaluación.");
            Assert.AreEqual(RoadWorkHold.Halted, w.Hold);
            Assert.IsFalse(w.Working);
            Assert.AreEqual(_works.Minute + RoadWorksState.HaltMinutes, w.HaltedUntil);
            Assert.Greater(_network.Edge("rt.dunes").Activity, 0.15, "El ataque deja actividad hostil en la vía.");
            MapIncidentLog log = _game.Context.Services.Get<MapIncidentLog>();
            MapIncident inc = log.Incidents.Last(i => i.Kind == MapIncidentKind.WorksAttack);
            Assert.AreEqual("rt.dunes", inc.EdgeId);
            Assert.AreEqual("ATAQUE A OBRA", MapIncidents.Label(MapIncidentKind.WorksAttack));
            Assert.Less(MapGeometry.Of(_network.Edge("rt.dunes").Definition.From).DistanceTo(inc.Point) + MapGeometry.Of(_network.Edge("rt.dunes").Definition.To).DistanceTo(inc.Point),
                58 + 1e-6, "Situado sobre la traza.");
            Assert.IsTrue(Logged("ATAQUE CONTRA BALIZADO DE LA PISTA DE LAS DUNAS EN PISTA DE LAS DUNAS (AD–ZI)"));
            Assert.AreEqual(1, _game.Context.Counters.Get(LogisticsCounters.WorksAttacks));
            double held = w.Progress;
            Modifier(StatKeys.LogisticsRisk, ModifierKind.Multiply, 1);
            _game.Step(1);
            Supply(_eco);
            Minutes(30);
            Assert.AreEqual(held, w.Progress, 1e-12, "Repliegue: sin avance.");
            Until(() => w.Working, RoadWorksState.HaltMinutes + 5, "La sección vuelve a la obra.");
            Assert.IsTrue(Logged("SE REANUDA BALIZADO DE LA PISTA DE LAS DUNAS"));
        }

        [Test]
        public void OpeningARouteDoesNotReshuffleIncidentsOfTheMainNetwork()
        {
            Ready();
            Modifier(StatKeys.RoadWorksSpeed, ModifierKind.Multiply, 50);
            _game.Step(1);
            Supply(_eco);
            RouteNetworkState otherNet;
            RoadWorksState otherWorks;
            EconomyState otherEco;
            GameCatalog otherCatalog;
            GameManager other = Create(out otherNet, out otherWorks, out otherEco, out otherCatalog);
            try
            {
                Grant(other, RouteNetworkState.Unlock);
                Grant(other, RoadWorksState.Unlock);
                other.Step(_tps);
                Order("rw.north_cross.open");
                Until(() => Work("rw.north_cross.open").Done, 120, "Travesía norte abierta.");
                long target = _game.Context.Clock.CurrentTick + 24L * 60 * _tps;
                _game.Step(target - _game.Context.Clock.CurrentTick);
                other.Step(target - other.Context.Clock.CurrentTick);
                Assert.IsTrue(_network.Edge("rt.north_cross").Opened);
                Assert.IsFalse(otherNet.Edge("rt.north_cross").Opened);
                for (int i = 0; i < _network.Edges.Count; i++)
                {
                    RouteEdgeState a = _network.Edges[i];
                    if (a.Definition.Secondary) continue;
                    RouteEdgeState b = otherNet.Edges[i];
                    Assert.AreEqual(b.Status, a.Status, a.Definition.Id);
                    Assert.AreEqual(b.Since, a.Since, a.Definition.Id);
                    Assert.AreEqual(b.Activity, a.Activity, 1e-12, a.Definition.Id);
                }

            }
            finally
            {
                other.Dispose();
            }
        }

        // ---------------------------------------------------------------- Guardado

        [Test]
        public void SaveAndLoadMidWorkKeepTheSameEvolution()
        {
            Ready();
            // Sin modificadores de prueba (no se guardan): una sola sección de zapadores.
            foreach (string id in new[] { "rw.north_cross.open", "rw.viaduct.open", "rw.canal.pave" })
            {
                OrderRoadWorkCommand cmd = Order(id);
                Assert.AreEqual(RoadWorkOrderResult.Done, cmd.Result, id + ": " + cmd.Detail);
            }

            Until(() => Work("rw.north_cross.open").Done, 2000, "Primera obra terminada.");
            Minutes(37);
            Assert.IsTrue(Work("rw.viaduct.open").Progress > 0);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                RoadWorksState copy = load.Game.Context.Services.Get<RoadWorksState>();
                RouteNetworkState net = load.Game.Context.Services.Get<RouteNetworkState>();
                Assert.IsTrue(net.Edge("rt.north_cross").Opened, "La vía abierta se conserva.");
                Assert.AreEqual(Work("rw.viaduct.open").Progress, copy.Find("rw.viaduct.open").Progress, 1e-12);
                Assert.AreEqual(Work("rw.viaduct.open").Hold, copy.Find("rw.viaduct.open").Hold);
                Assert.AreEqual(_works.PositionOf(Work("rw.canal.pave")), copy.PositionOf(copy.Find("rw.canal.pave")));
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(600);
                load.Game.Step(600L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        // ---------------------------------------------------------------- Presentación

        [Test]
        public void ModelShowsTheCatalogImpactAndWeakPoints()
        {
            var model = new RoadWorksModel();
            model.Refresh(_game);
            Assert.IsFalse(model.Visible, "Sin autorización no hay panel.");
            Ready();
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            Assert.AreEqual(13, model.Rows.Count);
            Assert.AreEqual(0, model.WeakPoints, "La red principal es redundante: ningún tramo aísla por sí solo un puesto.");
            Assert.AreEqual("SIN PUNTOS ÚNICOS DE FALLO: TODO PUESTO CONECTADO CONSERVA RUTA SI CAE CUALQUIER TRAMO", model.RedundancyText);

            // Cerrada la pista de las salinas, el aeródromo cuelga de un solo itinerario.
            Assert.AreEqual(RouteOrderResult.Done, Run(new SetRouteClosedCommand("rt.salt_flats", true)).Result);
            model.Refresh(_game);
            StringAssert.StartsWith("OBRAS DE VÍAS: EN COLA 0/6 · TERMINADAS 0 · VÍAS SECUNDARIAS ABIERTAS 0 DE 5", model.StatusText);
            StringAssert.StartsWith("SECCIONES DE ZAPADORES 1 · EN DESPEJE 0 · EN OBRA 0 · LIBRES 1", model.EngineersText);
            Assert.AreEqual(1, model.WeakPoints, string.Join(" | ", model.WeakLines));
            CollectionAssert.AreEqual(new[] { "ACCESO AL AERÓDROMO (DIS–AD) → AD" }, model.WeakLines.ToArray());
            Assert.AreEqual("PUNTOS ÚNICOS DE FALLO: 1 RUTA · PUESTOS EXPUESTOS: AD", model.RedundancyText);
            StringAssert.Contains("PUNTOS ÚNICOS DE FALLO 1 → 0 (CUBRE AD)", model.Rows.Single(r => r.Id == "rw.dunes.open").ImpactText);

            RoadWorkRow reservoir = model.Rows.Single(r => r.Id == "rw.reservoir.open");
            Assert.IsTrue(reservoir.CanOrder);
            Assert.AreEqual("DISPONIBLE", reservoir.StateText);
            StringAssert.Contains("CE ", reservoir.ImpactText);
            StringAssert.Contains("PUNTOS ÚNICOS DE FALLO 1", reservoir.ImpactText);
            StringAssert.DoesNotContain("CUBRE", reservoir.ImpactText);
            StringAssert.Contains("SIN ABRIR", reservoir.RouteText);
            RoadWorkRow ring = model.Rows.Single(r => r.Id == "rw.ring.fort");
            Assert.IsFalse(ring.CanOrder);
            StringAssert.StartsWith("REQUIERE AUTORIZACIÓN: SECCIONES DE ESCOLTA", ring.StateText);
            StringAssert.StartsWith("IMPACTO: RIESGO POR TRÁNSITO ", ring.ImpactText);
            RoadWorkRow gravelPave = model.Rows.Single(r => r.Id == "rw.gravel.pave");
            Assert.AreEqual("EXIGE ANTES APERTURA DEL CAMINO DE LAS GRAVERAS", gravelPave.OrderBlock);

            Assert.IsNotNull(RoadWorksModel.Order(_game, reservoir));
            _game.Step(1);
            Minutes(2);
            model.Refresh(_game);
            reservoir = model.Rows.Single(r => r.Id == "rw.reservoir.open");
            Assert.AreEqual(RoadWorkStatus.Ordered, reservoir.Status);
            Assert.IsTrue(reservoir.Working);
            StringAssert.StartsWith("EN COLA 1 · RECONOCIMIENTO ", reservoir.StateText);
            Assert.Greater(reservoir.Progress, 0);
            StringAssert.Contains("EN OBRA 1", model.EngineersText);
            Assert.IsTrue(reservoir.CanCancel);
            Assert.IsFalse(reservoir.CanPrioritize);
        }

        [Test]
        public void ModelKeepsWhatItComposedUntilTheBaseStockChanges()
        {
            Ready();
            var model = new RoadWorksModel();
            model.Refresh(_game);
            RoadWorkRow reservoir = model.Rows.Single(r => r.Id == "rw.reservoir.open");
            string status = model.StatusText, summary = model.SummaryText, state = reservoir.StateText;
            Assert.IsTrue(reservoir.CanOrder);
            model.Refresh(_game);
            Assert.AreSame(status, model.StatusText, "Sin ciclo ni orden de por medio, el panel conserva lo que compuso.");
            Assert.AreSame(summary, model.SummaryText);
            Assert.AreSame(state, reservoir.StateText);

            // Un artículo que las obras no leen no las recompone.
            _eco.Base.Add(_eco.Catalog.Require("res.rations"), 5);
            model.Refresh(_game);
            Assert.AreSame(status, model.StatusText, "Lo que no se leyó al componer no cuenta.");

            // El material de Base Central cambia entre minutos: la obra deja de poder ordenarse.
            ItemBundle cost = _catalog.RoadWorks.Require("rw.reservoir.open").Cost;
            var before = new double[cost.Count];
            for (int i = 0; i < cost.Count; i++)
            {
                before[i] = _eco.Base.Get(cost[i].Item);
                _eco.Base.SetAmount(cost[i].Item, 0);
            }

            model.Refresh(_game);
            Assert.IsFalse(reservoir.CanOrder);
            StringAssert.StartsWith("FALTAN ", reservoir.OrderBlock);

            // Lo que falta se muestra en unidades enteras: mientras faltan las mismas, el panel no recompone.
            string block = reservoir.OrderBlock;
            ItemAmount first = cost[0];
            Assert.GreaterOrEqual(first.Amount, 2);
            _eco.Base.SetAmount(first.Item, 0.4);
            model.Refresh(_game);
            Assert.AreSame(block, reservoir.OrderBlock, "Faltan las mismas unidades enteras.");
            _eco.Base.SetAmount(first.Item, 1.5);
            model.Refresh(_game);
            Assert.AreNotSame(block, reservoir.OrderBlock);
            StringAssert.Contains(((long)Math.Ceiling(first.Amount - 1.5 - 1e-9)) + " " + _eco.Catalog[first.Item].Name, reservoir.OrderBlock);
            for (int i = 0; i < cost.Count; i++) _eco.Base.SetAmount(cost[i].Item, before[i]);
            model.Refresh(_game);
            Assert.IsTrue(reservoir.CanOrder, reservoir.OrderBlock);
        }

        [Test]
        public void MapShowsUnopenedRoutesAndOrdersWorksFromTheFicha()
        {
            Ready();
            var map = new LogisticsMapModel();
            map.Refresh(_game);
            MapEdgeMark dunes = map.Edges.Single(e => e.Id == "rt.dunes");
            Assert.IsTrue(dunes.Unopened);
            Assert.IsFalse(dunes.Works);
            map.Select(MapSelectionKind.Edge, "rt.dunes");
            map.Refresh(_game);
            Assert.IsFalse(map.HasRouteActions, "Sin abrir no hay tráfico que cerrar.");
            Assert.IsTrue(map.HasWorkAction);
            Assert.AreEqual("ORDENAR APERTURA", map.WorkActionText);
            Assert.IsTrue(map.CanWork, map.WorkBlock);
            Assert.IsTrue(map.SelectionLines.Any(l => l.StartsWith("VÍA SECUNDARIA SIN ABRIR", StringComparison.Ordinal)));
            Assert.IsTrue(map.SelectionLines.Any(l => l == "OBRA APERTURA: DISPONIBLE"));
            Assert.IsNotNull(LogisticsMapModel.Work(_game, map));
            _game.Step(1);
            Minutes(1);
            map.Refresh(_game);
            Assert.AreEqual(RoadWorkStatus.Ordered, Work("rw.dunes.open").Status);
            Assert.IsTrue(map.Edges.Single(e => e.Id == "rt.dunes").Works);
            Assert.AreEqual("PRIORIZAR OBRA", map.WorkActionText);
            Assert.IsFalse(map.CanWork, "Única obra de la cola: ya es la primera.");

            var routes = new RouteMapModel();
            routes.Refresh(_game);
            RouteEdgeView view = routes.Edges.Single(e => e.Id == "rt.dunes");
            Assert.IsTrue(view.Unopened);
            Assert.AreEqual(RiskBand.Cut, view.Band);
            Assert.AreEqual("VÍA SECUNDARIA SIN ABRIR: PENDIENTE DE OBRA DE APERTURA", view.StatusText);
            StringAssert.Contains("5 VÍAS SECUNDARIAS SIN ABRIR", routes.StatusText);
            StringAssert.StartsWith("RUTAS: 17/17 TRANSITABLES", RouteMapModel.DashboardText(_game));
        }
    }
}
