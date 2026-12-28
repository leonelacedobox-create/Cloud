using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Retaguardia.Combat;
using Retaguardia.Combat.Ammunition;
using Retaguardia.Combat.Endurance;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Orders;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.48: tiempo restante de combate por sector, niveles con histéresis, partes, lo que va en camino y disparo de órdenes permanentes.</summary>
    public sealed class EnduranceTests
    {
        private const string Pn = "sec.north_bridge";

        private GameManager _game;
        private PerimeterState _perimeter;
        private AmmunitionState _ammo;
        private EnduranceState _endurance;
        private OutpostState _outposts;
        private ConvoyState _convoys;
        private EconomyState _eco;
        private GameCatalog _catalog;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _perimeter = _game.Context.Services.Get<PerimeterState>();
            _ammo = _game.Context.Services.Get<AmmunitionState>();
            _endurance = _game.Context.Services.Get<EnduranceState>();
            _outposts = _game.Context.Services.Get<OutpostState>();
            _convoys = _game.Context.Services.Get<ConvoyState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private void Grant(string unlock) => _game.Context.Services.Get<UnlockState>().GrantSilently(unlock);

        /// <summary>Enlace, puestos dotados y tiempo de combate asentado (sin amenaza: solo fuego de posición).</summary>
        private void Link(bool settle = true)
        {
            Threat(0);
            Grant(RouteNetworkState.Unlock);
            Grant(PerimeterState.Unlock);
            Until(() => _endurance.Active && _outposts.Initialized && _outposts.CombatSeeded, 5, "Enlace y tiempo restante de combate en seguimiento.");
            if (settle) Until(() => _endurance.Minute > EnduranceState.SettleMinutes, EnduranceState.SettleMinutes + 2, "Asentamiento.");
        }

        private void Minutes(int minutes) => _game.Step((long)minutes * _tps);

        private void Until(Func<bool> condition, int maxMinutes, string what)
        {
            for (int i = 0; i < maxMinutes; i++)
            {
                if (condition()) return;
                Minutes(1);
            }

            Assert.IsTrue(condition(), what);
        }

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private void Threat(double factor) => _game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, factor) });

        private ItemId Item(string key) => _eco.Catalog.Require(key);

        private FrontSector Sector(string id) => _perimeter.Find(id);

        private SectorEndurance Of(string id) => _endurance.Of(Sector(id));

        private Outpost OutpostOf(string id) => _outposts.Of(_catalog.Sectors.Require(id));

        private EnduranceLine Line(string sector, string caliber) => Of(sector).Lines.Single(l => l.Definition.Id == caliber);

        private Squad SquadOf(string sector, string def) => Sector(sector).Squads.First(q => q.Definition.Id == def);

        private LogEntry Latest(string text) => _game.Log.FindLatestContaining(text);

        private void Depot(Outpost o, string box, double amount)
        {
            if (o.Stock.Capacity(Item(box)) < amount) o.Stock.SetCapacity(Item(box), amount);
            o.Stock.SetAmount(Item(box), amount);
        }

        private int CountOf(string text)
        {
            int n = 0;
            for (int i = 0; i < _game.Log.Count; i++) if (_game.Log[i].Message != null && _game.Log[i].Message.Contains(text)) n++;
            return n;
        }

        /// <summary>Contactos a corta distancia contra el acceso de la ametralladora de PN hasta dejarla sin 7.62 (la pesada del mismo acceso también gasta).</summary>
        private void DrainMg()
        {
            Squad mg = SquadOf(Pn, "sqd.mg");
            var alerts = new StringBuilder();
            InfectedDefinition walker = _catalog.InfectedOf(InfectedKind.Walker);
            for (int i = 0; i < 40 && mg.Ammo != AmmoStatus.Dry; i++) _ammo.Engage(mg.Sector, mg.Post, walker, 20, true, alerts);
            Assert.AreEqual(AmmoStatus.Dry, mg.Ammo, "Ametralladora sin munición.");
        }

        private static string Rejects(Action<JsonArray> change)
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Endurance));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.Endurance, JsonWriter.Write(doc));
            var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            return ex.Message;
        }

        private static JsonObject Entry(JsonArray entries, string id)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                JsonObject o = entries[i].AsObject();
                if (o.GetString("id", string.Empty) == id) return o;
            }

            throw new AssertionException("Sin entrada " + id);
        }

        // ---------------------------------------------------------------- Catálogo y niveles

        [Test]
        public void CatalogDefinesFiveLevelsWithFallingFloorsMarginsAndPrecedence()
        {
            var levels = _catalog.EnduranceLevels;
            Assert.AreEqual(5, levels.Count);
            CollectionAssert.AreEqual(new[] { "SOSTENIDO", "AJUSTADO", "BAJO", "CRÍTICO", "AGOTÁNDOSE" }, levels.Select(l => l.Name).ToArray());
            CollectionAssert.AreEqual(new[] { 48.0, 24.0, 8.0, 2.0, 0.0 }, levels.Select(l => l.FloorHours).ToArray());
            CollectionAssert.AreEqual(new[] { 12.0, 4.0, 2.0, 1.0, 0.0 }, levels.Select(l => l.MarginHours).ToArray());
            CollectionAssert.AreEqual(new[] { 0, 0, 1, 2, 3 }, levels.Select(l => l.Precedence).ToArray());
            for (int i = 0; i < levels.Count; i++)
            {
                Assert.AreEqual((EnduranceLevel)i, levels[i].Level);
                Assert.AreSame(levels[i], _catalog.LevelOf((EnduranceLevel)i));
                Assert.IsNotEmpty(levels[i].Description);
            }

            Assert.AreEqual(EnduranceLevel.Sustained, _endurance.LevelFor(double.PositiveInfinity), "Sin consumo o con reposición del Alto Mando.");
            Assert.AreEqual(EnduranceLevel.Sustained, _endurance.LevelFor(double.NaN), "Sin escuadras en posición.");
            Assert.AreEqual(EnduranceLevel.Sustained, _endurance.LevelFor(48));
            Assert.AreEqual(EnduranceLevel.Tight, _endurance.LevelFor(47.9));
            Assert.AreEqual(EnduranceLevel.Low, _endurance.LevelFor(23.9));
            Assert.AreEqual(EnduranceLevel.Critical, _endurance.LevelFor(7.9));
            Assert.AreEqual(EnduranceLevel.Exhausted, _endurance.LevelFor(1.9));

            Assert.AreEqual(EnduranceLevel.Low, _endurance.ImproveTo(27.9, EnduranceLevel.Low), "Para volver a AJUSTADO hacen falta 24 + 4 h.");
            Assert.AreEqual(EnduranceLevel.Tight, _endurance.ImproveTo(28, EnduranceLevel.Low));
            Assert.AreEqual(EnduranceLevel.Tight, _endurance.ImproveTo(59.9, EnduranceLevel.Critical), "SOSTENIDO exige 48 + 12 h.");
            Assert.AreEqual(EnduranceLevel.Sustained, _endurance.ImproveTo(60, EnduranceLevel.Exhausted));
            Assert.AreEqual(EnduranceLevel.Sustained, _endurance.ImproveTo(double.PositiveInfinity, EnduranceLevel.Critical));
            Assert.AreEqual(EnduranceLevel.Sustained, _endurance.ImproveTo(500, EnduranceLevel.Tight));
            Assert.AreEqual(EnduranceLevel.Sustained, _endurance.ImproveTo(5, EnduranceLevel.Sustained), "Mejorar nunca empeora: eso lo decide LevelFor.");
        }

        [Test]
        public void CatalogRejectsMalformedEnduranceLevels()
        {
            StringAssert.Contains("nivel repetido Tight", Rejects(e => Entry(e, "trc.low").Set("level", "Tight")));
            StringAssert.Contains("falta el nivel Low", Rejects(e => Entry(e, "trc.low").Set("level", "Tight")));
            StringAssert.Contains("el peor nivel empieza en 0 horas", Rejects(e => Entry(e, "trc.exhausted").Set("floorHours", 1)));
            StringAssert.Contains("el suelo tiene que quedar por debajo del de AJUSTADO", Rejects(e => Entry(e, "trc.low").Set("floorHours", 30)));
            StringAssert.Contains("el margen lleva la vuelta al nivel por encima del suelo de BAJO", Rejects(e => Entry(e, "trc.critical").Set("marginHours", 7)));
            StringAssert.Contains("menos precedencia que BAJO", Rejects(e => Entry(e, "trc.critical").Set("precedence", 0)));
            StringAssert.Contains("necesitan margen de histéresis", Rejects(e => Entry(e, "trc.tight").Set("marginHours", 0)));
        }

        // ---------------------------------------------------------------- Proyección

        [Test]
        public void ProjectionCountsLotsAtTheirArrivalAndIgnoresThoseThatArriveTooLate()
        {
            var none = new List<InboundLot>();
            Assert.AreEqual(1.0, EnduranceState.Project(600, 10, none), 1e-9, "600 disparos a 10 por minuto: una hora.");
            Assert.AreEqual(double.PositiveInfinity, EnduranceState.Project(600, 0, none), "Sin consumo no se agota.");
            Assert.AreEqual(double.PositiveInfinity, EnduranceState.Project(double.PositiveInfinity, 10, none), "Reposición del Alto Mando.");
            var early = new List<InboundLot> { new InboundLot(default(ItemId), 600, 30, false, 7) };
            Assert.AreEqual(2.0, EnduranceState.Project(600, 10, early), 1e-9, "A los 30 min quedan 300 y entran 600: 90 min más.");
            var late = new List<InboundLot> { new InboundLot(default(ItemId), 6000, 90, true, 3) };
            Assert.AreEqual(1.0, EnduranceState.Project(600, 10, late), 1e-9, "Lo que llega después del agotamiento no alarga el tiempo.");
            var two = new List<InboundLot> { new InboundLot(default(ItemId), 300, 20, false, 1), new InboundLot(default(ItemId), 300, 50, false, 2) };
            Assert.AreEqual(2.0, EnduranceState.Project(600, 10, two), 1e-9, "Los lotes se encadenan por orden de llegada.");

            Assert.AreEqual("SIN ESCUADRAS EN POSICIÓN", EnduranceState.Duration(double.NaN));
            Assert.AreEqual("SIN LÍMITE", EnduranceState.Duration(double.PositiveInfinity));
            Assert.AreEqual("45 MIN", EnduranceState.Duration(0.75));
            Assert.AreEqual("3 H 20 MIN", EnduranceState.Duration(3 + 1.0 / 3 + 1e-9));
            Assert.AreEqual("31 H", EnduranceState.Duration(31.7));
            Assert.AreEqual("MÁS DE 72 H", EnduranceState.ForecastText(double.PositiveInfinity));
            Assert.AreEqual("7.62 MM", EnduranceState.CaliberText(_catalog.Calibers.Require("cal.762")));
            Assert.AreEqual("9 MM", EnduranceState.CaliberText(_catalog.Calibers.Require("cal.9mm")));
            Assert.AreEqual("GRANADAS", EnduranceState.RoundsWord(_catalog.Calibers.Require("cal.mortar")));
        }

        // ---------------------------------------------------------------- Seguimiento

        [Test]
        public void TrackingStartsAtLinkAndReportsTheFrontAfterSettling()
        {
            Assert.IsFalse(_endurance.Active);
            Link(settle: false);
            Assert.IsTrue(_endurance.Active);
            StringAssert.Contains("SUBSISTEMA EN LÍNEA: TIEMPO RESTANTE DE COMBATE", Latest("SUBSISTEMA EN LÍNEA: TIEMPO RESTANTE DE COMBATE").Message);
            Assert.IsFalse(Latest("TIEMPO RESTANTE DE COMBATE EN SEGUIMIENTO").IsValid, "El resumen llega al terminar el asentamiento.");
            Until(() => _endurance.Minute > EnduranceState.SettleMinutes, EnduranceState.SettleMinutes + 2, "Asentamiento.");
            Assert.AreEqual(0, CountOf(": TIEMPO RESTANTE DE COMBATE "), "Durante el asentamiento los niveles cambian sin parte.");
            LogEntry summary = Latest("TIEMPO RESTANTE DE COMBATE EN SEGUIMIENTO: ");
            Assert.IsTrue(summary.IsValid);
            StringAssert.Contains("PN ", summary.Message);
            StringAssert.Contains("LIMITA EL CALIBRE QUE ANTES SE AGOTA", summary.Message);

            for (int i = 0; i < _endurance.Sectors.Count; i++)
            {
                SectorEndurance e = _endurance.Sectors[i];
                Assert.IsTrue(e.Tracked, e.Front.Callsign + " con escuadras en posición.");
                Assert.IsNotNull(e.Limiting);
                Assert.Greater(e.Hours, 1, e.Front.Callsign);
                Assert.IsFalse(double.IsInfinity(e.Hours), e.Front.Callsign + ": con depósito propio el tiempo es finito.");
                Assert.AreEqual(e.Limiting.Hours, e.Hours, 1e-9);
                Assert.AreEqual(e.Lines.Where(l => l.InUse).Min(l => l.Hours), e.Hours, 1e-9, "Limita el calibre que antes se agota.");
                Assert.AreEqual(_endurance.LevelFor(e.Hours), e.Level, "Tras el asentamiento el nivel sigue al tiempo.");
                Assert.AreEqual(e.Front.Squads.Where(q => q.Status == SquadStatus.Posted && q.Definition.Caliber == e.Limiting.Definition).Sum(q => (double)q.Rounds), e.Limiting.OnHand, 1e-9);
            }

            StringAssert.StartsWith("TIEMPO RESTANTE DE COMBATE: PN ", _endurance.SitrepClause());
        }

        [Test]
        public void HoursCombineHandDepotAndRateWithPositionFireAsFloor()
        {
            Link();
            EnduranceLine l = Line(Pn, "cal.762");
            Outpost pn = OutpostOf(Pn);
            Squad mg = SquadOf(Pn, "sqd.mg");
            Assert.IsTrue(l.Main);
            Assert.AreEqual(1, l.Squads);
            double posture = PerimeterState.UpkeepFactor(Sector(Pn).Posture);
            double night = _endurance.Night ? AmmunitionState.NightWatch : 1;
            Assert.AreEqual(mg.Definition.WatchRounds / 60.0 * night * posture * mg.Manning, l.Floor, 1e-9, "Fuego de posición de la ametralladora.");
            Assert.GreaterOrEqual(l.Rate, l.Floor - 1e-12);
            Assert.AreEqual(Math.Max(l.Measured, l.Floor), l.Rate, 1e-12);
            Assert.AreEqual(pn.Stock.Get(Item("box.762")) * 400, l.Depot, 1e-6, "Depósito del puesto en disparos (cajas de 400).");
            Assert.AreEqual(0, l.InboundLots);
            Assert.AreEqual((l.OnHand + l.Depot) / l.Rate / 60, l.OnSiteHours, 1e-9);
            Assert.AreEqual(l.OnSiteHours, l.Hours, 1e-9, "Sin nada en camino, el tiempo es el del sector.");
            Assert.IsTrue(l.Hours < EnduranceState.HorizonHours || double.IsPositiveInfinity(l.ForecastHours), "Más allá de 72 h la previsión no se agota.");

            EnduranceLine side = Line(Pn, "cal.9mm");
            Assert.IsFalse(side.Main, "El 9 mm es el arma personal de las dotaciones.");
            Assert.AreEqual(0, side.Floor, 1e-12, "El arma personal no hace fuego de posición.");

            double before = l.Hours;
            pn.Stock.SetAmount(Item("box.762"), 0);
            Minutes(1);
            Assert.Less(l.Hours, before, "Sin depósito queda solo la munición a mano.");
            Assert.AreEqual(l.OnHand / l.Rate / 60, l.Hours, 1e-9);
            Assert.Less(l.Hours, EnduranceState.HorizonHours);
            Assert.LessOrEqual(l.ForecastHours, l.Hours + 1e-9, "La previsión usa el mayor entre el consumo actual y el del perfil horario.");
            double minutes = _endurance.SquadMinutes(mg);
            Assert.AreEqual(mg.Rounds / l.Rate, minutes, 1e-6, "Única escuadra del calibre: todo el consumo es suyo.");
        }

        // ---------------------------------------------------------------- Niveles y partes

        [Test]
        public void LevelWorsensAtOnceWithFlashReportAndRecoversAfterTheHysteresis()
        {
            Link();
            SectorEndurance e = Of(Pn);
            Assert.AreEqual(EnduranceLevel.Sustained, e.Level);
            Outpost pn = OutpostOf(Pn);
            pn.Stock.SetAmount(Item("box.762"), 0);
            DrainMg();
            Minutes(1);
            Assert.AreEqual(EnduranceLevel.Exhausted, e.Level, "Sin 7.62 a mano ni en el depósito: agotándose al momento.");
            Assert.AreSame(Line(Pn, "cal.762"), e.Limiting);
            Assert.Less(e.Hours * 60, 1);
            LogEntry flash = Latest("PN: TIEMPO RESTANTE DE COMBATE AGOTÁNDOSE");
            Assert.IsTrue(flash.IsValid);
            Assert.AreEqual(Precedence.Flash, flash.Precedence);
            StringAssert.Contains("LIMITA 7.62 MM: " + SquadOf(Pn, "sqd.mg").Rounds + " DISPAROS A MANO Y 0 EN EL DEPÓSITO DEL PUESTO", flash.Message);
            Assert.Less(SquadOf(Pn, "sqd.mg").Rounds, SquadOf(Pn, "sqd.mg").Definition.Burst, "Lo que queda no alcanza para una ráfaga.");
            StringAssert.Contains("DISPAROS/H EN LAS ÚLTIMAS 3 H. NADA EN CAMINO. MUNICIÓN DE 7.62 AGOTADA EN EL SECTOR", flash.Message);
            Assert.AreEqual(1, e.Alerts);
            Assert.AreEqual(1, e.CriticalEntries);
            Assert.AreEqual(EnduranceLevel.Exhausted, e.Worst);
            Assert.AreEqual(1, _endurance.TotalExhausted);
            Assert.AreEqual(1, _game.Context.Counters.Get(CombatCounters.EnduranceAlerts), 1e-9);
            Assert.AreEqual(1, _game.Context.Counters.Get(CombatCounters.EnduranceCritical), 1e-9);
            StringAssert.Contains("PN 0 MIN AGOTÁNDOSE (7.62)", _endurance.SitrepClause());

            Depot(pn, "box.762", 300);
            Depot(pn, "box.127", 300);
            Minutes(1);
            Assert.Greater(e.Hours, 60, "Con 120.000 disparos de 7.62 y 30.000 de 12.7 en el depósito el tiempo se recupera.");
            Assert.AreEqual(EnduranceLevel.Exhausted, e.Level, "La mejora espera " + EnduranceState.ImproveMinutes + " min.");
            Minutes(EnduranceState.ImproveMinutes - 3);
            Assert.AreEqual(EnduranceLevel.Exhausted, e.Level);
            Until(() => e.Level == EnduranceLevel.Sustained, 4, "Vuelve a sostenido tras la histéresis.");
            LogEntry back = Latest("PN: TIEMPO RESTANTE DE COMBATE SOSTENIDO, ");
            Assert.IsTrue(back.IsValid);
            Assert.AreEqual(Precedence.Routine, back.Precedence);
            StringAssert.Contains(" AL CONSUMO ACTUAL (LIMITA ", back.Message);
            Assert.AreEqual(1, e.Alerts, "Las mejoras no cuentan como aviso.");
            Assert.AreEqual(EnduranceLevel.Exhausted, e.Worst);
        }

        // ---------------------------------------------------------------- En camino y órdenes permanentes

        [Test]
        public void CombatTriggeredStandingOrderDispatchesAndTheConvoyCountsAsInbound()
        {
            Link();
            Grant(RouteOrderState.Unlock);
            DockState dock = _game.Context.Services.Get<DockState>();
            PalletRule r127 = dock.Rules.First(r => r.Box == Item("box.127"));
            if (_eco.Base.Capacity(r127.Pallet) < 20) _eco.Base.SetCapacity(r127.Pallet, 20);
            _eco.Base.SetAmount(r127.Pallet, 20);
            Outpost pn = OutpostOf(Pn);
            pn.Stock.SetAmount(Item("box.127"), 0);
            Minutes(1);
            SectorEndurance e = Of(Pn);
            EnduranceLine l127 = Line(Pn, "cal.127");
            Assert.AreSame(l127, e.Limiting, "Sin cajas de 12.7 limita la pesada.");
            Assert.Less(e.Hours, 24);

            var create = Run(new CreateRouteOrderCommand(string.Empty, Pn, ConvoyKind.Pallets, RouteOrderTrigger.Endurance));
            Assert.AreEqual(StandingOrderResult.Done, create.Result);
            RouteOrderState orders = _game.Context.Services.Get<RouteOrderState>();
            StandingRouteOrder o = orders.Orders.Single();
            Assert.AreEqual(RouteOrderTrigger.Endurance, o.Trigger);
            Assert.IsTrue(o.CombatCapable);
            Assert.AreEqual(RouteOrderState.DefaultCombatHours, o.CombatHours);
            Assert.AreEqual("CUANDO EL TIEMPO RESTANTE DE COMBATE DE PN BAJE DE 24 H", RouteOrders.TriggerText(o));
            Until(() => o.Dispatched == 1, 3, "El tiempo de combate por debajo de 24 h dispara la orden.");
            Assert.Less(o.Endurance, RouteOrderState.DefaultCombatHours, "La orden leyó el tiempo del sector antes de despachar.");
            Assert.Greater(o.Endurance, 0);
            StringAssert.Contains("EN FORMACIÓN POR TIEMPO RESTANTE DE COMBATE DE PN ", Latest("EN FORMACIÓN POR TIEMPO RESTANTE DE COMBATE").Message);
            StringAssert.Contains("(LIMITA 12.7), MÍNIMO 24 H", Latest("EN FORMACIÓN POR TIEMPO RESTANTE DE COMBATE").Message);
            Convoy c = _convoys.Find(o.LastConvoy);
            Assert.IsNotNull(c);
            double pallets = c.Cargo.Where(x => x.Item == r127.Pallet).Sum(x => x.Amount);
            Assert.Greater(pallets, 0, "Lleva palés de 12.7.");

            Minutes(1);
            Assert.AreEqual(1, l127.InboundLots, "El convoy cuenta como munición en camino.");
            Assert.AreEqual(c.Number, l127.FirstNumber);
            Assert.IsFalse(l127.FirstAir);
            Assert.AreEqual(pallets * r127.BoxesPerPallet * 100, l127.Inbound, 1e-6, "Palés a cajas y cajas a disparos.");
            Assert.Greater(l127.FirstEta, 0);
            Assert.Greater(e.Hours, e.OnSiteHours, "Lo que va en camino alarga el tiempo.");
            StringAssert.StartsWith("EN CAMINO: ", EnduranceState.InboundText(l127));
            StringAssert.Contains("EN EL CONVOY " + c.Number + ", LLEGADA EN ", EnduranceState.InboundText(l127));

            Until(() => c.Phase == ConvoyPhase.Return, 300, "El convoy descarga en PN.");
            Minutes(1);
            Assert.AreEqual(0, l127.InboundLots, "Descargado, ya no va en camino.");
            Assert.Greater(l127.Depot, 0, "Las cajas están en el depósito del puesto.");
            Assert.AreEqual(1, o.Dispatched, "Repuesto el tiempo, la orden no vuelve a disparar.");
        }

        [Test]
        public void CombatTriggerFallsBackToStockWhenTheSectorHasNoTracking()
        {
            Grant(RouteNetworkState.Unlock);
            Grant(RouteOrderState.Unlock);
            Minutes(1);
            var create = Run(new CreateRouteOrderCommand(string.Empty, Pn, ConvoyKind.Pallets, RouteOrderTrigger.Endurance));
            Assert.AreEqual(StandingOrderResult.Done, create.Result);
            StandingRouteOrder o = _game.Context.Services.Get<RouteOrderState>().Orders.Single();
            Assert.AreEqual(RouteOrderTrigger.Endurance, o.Trigger);
            Minutes(1);
            Assert.IsTrue(double.IsNaN(o.Endurance), "Sin perímetro no hay tiempo de combate: dispara por existencias.");
            var fuel = Run(new CreateRouteOrderCommand(string.Empty, Pn, ConvoyKind.Fuel, RouteOrderTrigger.Endurance));
            Assert.AreEqual(StandingOrderResult.Done, fuel.Result);
            StandingRouteOrder f = _game.Context.Services.Get<RouteOrderState>().Orders.Last();
            Assert.IsFalse(f.CombatCapable);
            Assert.AreEqual(RouteOrderTrigger.Threshold, f.Trigger, "Las cisternas no pueden disparar por tiempo de combate.");
            Assert.AreEqual(StandingOrderResult.Done, Run(new ConfigureRouteOrderCommand(o.Id, RouteOrderSetting.CombatHours, 2)).Result);
            Assert.AreEqual(36, o.CombatHours);
            Assert.AreEqual(StandingOrderResult.Done, Run(new ConfigureRouteOrderCommand(o.Id, RouteOrderSetting.CombatHours, 20)).Result);
            Assert.AreEqual(RouteOrderState.MaxCombatHours, o.CombatHours);
            Assert.AreEqual(StandingOrderResult.Done, Run(new ConfigureRouteOrderCommand(o.Id, RouteOrderSetting.Trigger, 1)).Result);
            Assert.AreEqual(RouteOrderTrigger.Threshold, o.Trigger, "Combate → existencias.");
            Assert.AreEqual(StandingOrderResult.Done, Run(new ConfigureRouteOrderCommand(f.Id, RouteOrderSetting.Trigger, 1)).Result);
            Assert.AreEqual(StandingOrderResult.Done, Run(new ConfigureRouteOrderCommand(f.Id, RouteOrderSetting.Trigger, 1)).Result);
            Assert.AreEqual(RouteOrderTrigger.Threshold, f.Trigger, "Sin palés el ciclo salta el disparo por combate.");
        }

        // ---------------------------------------------------------------- Presentación

        [Test]
        public void FrontModelShowsTheEndurancePanelAndSectorChips()
        {
            Link();
            OutpostOf(Pn).Stock.SetAmount(Item("box.762"), 0);
            DrainMg();
            Minutes(1);
            var model = new PerimeterModel();
            model.Select(Pn);
            model.Refresh(_game);
            Assert.IsTrue(model.Alert);
            StringAssert.StartsWith("TIEMPO RESTANTE DE COMBATE: ", model.EnduranceSummary);
            StringAssert.Contains("MENOR TIEMPO PN 0 MIN", model.EnduranceSummary);
            PerimeterSectorRow row = model.Sectors.First(r => r.Id == Pn);
            Assert.AreEqual("TRC 0 MIN · AGOTÁNDOSE", row.EnduranceText);
            Assert.AreEqual(EnduranceLevel.Exhausted, row.Endurance);
            Assert.IsTrue(model.Sectors.Where(r => r.Id != Pn).All(r => r.EnduranceText.StartsWith("TRC ")));

            EndurancePanel p = model.Endurance;
            Assert.IsTrue(p.Visible);
            Assert.IsTrue(p.Tracked);
            Assert.IsTrue(p.Alert);
            Assert.AreEqual("AGOTÁNDOSE", p.LevelLabel);
            Assert.AreEqual("0 MIN", p.HoursText);
            StringAssert.StartsWith("LIMITA 7.62 MM: " + SquadOf(Pn, "sqd.mg").Rounds + " DISPAROS A MANO", p.LimitText);
            StringAssert.StartsWith("PREVISIÓN CON EL PERFIL DE FUEGO DE 24 H: ", p.ForecastText);
            Assert.AreEqual(Of(Pn).Lines.Count(l => l.InUse), p.Calibers.Count);
            EnduranceCaliberRow c762 = p.Calibers.Single(c => c.Title.StartsWith("7.62 MM"));
            Assert.IsTrue(c762.Limiting);
            Assert.IsTrue(c762.Alert);
            StringAssert.Contains("· LIMITA", c762.HoursText);
            Assert.AreEqual("A MANO " + SquadOf(Pn, "sqd.mg").Rounds + " · DEPÓSITO 0", c762.StockText);
            StringAssert.StartsWith("9 MM · ARMA PERSONAL · ", p.Calibers.Single(c => c.Title.StartsWith("9 MM")).Title);
            Assert.AreEqual(Sector(Pn).Squads.Count(q => q.Status == SquadStatus.Posted), p.Squads.Count);
            EnduranceSquadRow mgRow = p.Squads.Single(s => s.Callsign == SquadOf(Pn, "sqd.mg").Callsign);
            Assert.IsTrue(mgRow.Low, "Sin munición a mano.");
            Assert.AreEqual(_endurance.Sectors.Count, p.Front.Count);
            Assert.IsTrue(p.Front.Single(f => f.Callsign == "PN").Selected);
            StringAssert.Contains("1 AGOTÁNDOSE", p.FrontText);
            StringAssert.StartsWith("SOSTENIDO DESDE 48 H (VUELVE CON 60 H) · AJUSTADO DESDE 24 H (VUELVE CON 28 H)", p.ThresholdText);
            StringAssert.EndsWith("AGOTÁNDOSE POR DEBAJO", p.ThresholdText);
            Assert.AreEqual(24.0 / 72, p.TightMark, 1e-9);
            Assert.AreEqual(EnduranceState.TrendHours, p.Trend.Count);
            StringAssert.StartsWith("ÚLTIMAS 24 H: MÍNIMO ", p.TrendText, "Hay al menos una hora cerrada tras el asentamiento.");
            StringAssert.StartsWith("DESDE EL ENLACE: 1 AVISO · 1 VEZ EN CRÍTICO O PEOR · PEOR NIVEL AGOTÁNDOSE", p.HistoryText);
        }

        // ---------------------------------------------------------------- Guardado

        [Test]
        public void SaveAndLoadKeepTimesLevelsHistoryAndEvolveIdentically()
        {
            Link();
            OutpostOf(Pn).Stock.SetAmount(Item("box.762"), 0);
            DrainMg();
            Minutes(1);
            Threat(1);
            Minutes(137);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                load.Game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, 1) });
                EnduranceState twin = load.Game.Context.Services.Get<EnduranceState>();
                Assert.IsTrue(twin.Active);
                Assert.AreEqual(_endurance.Minute, twin.Minute);
                Assert.AreEqual(_endurance.TotalAlerts, twin.TotalAlerts);
                Assert.AreEqual(_endurance.TotalExhausted, twin.TotalExhausted);
                for (int i = 0; i < _endurance.Sectors.Count; i++)
                {
                    SectorEndurance a = _endurance.Sectors[i], b = twin.Sectors[i];
                    Assert.AreEqual(a.Level, b.Level, a.Front.Callsign);
                    Assert.AreEqual(a.LevelSince, b.LevelSince);
                    Assert.AreEqual(a.Worst, b.Worst);
                    Assert.AreEqual(a.Alerts, b.Alerts);
                    Assert.AreEqual(a.Tracked, b.Tracked);
                    Assert.AreEqual(a.Hours, b.Hours, 1e-6, a.Front.Callsign + ": la logística lee el mismo tiempo tras cargar.");
                    Assert.AreEqual(a.Limiting?.Definition.Id, b.Limiting?.Definition.Id);
                    CollectionAssert.AreEqual(_endurance.TrendOf(a, _endurance.Minute / 60 - 1), twin.TrendOf(b, twin.Minute / 60 - 1));
                }

                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(360);
                load.Game.Step(360L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                for (int i = 0; i < _endurance.Sectors.Count; i++) Assert.AreEqual(_endurance.Sectors[i].Hours, twin.Sectors[i].Hours, 1e-9);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }
    }
}
