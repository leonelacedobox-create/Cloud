using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Depots;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Repair;
using Retaguardia.Logistics.Orders;
using Retaguardia.Logistics.Air;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.32: depósitos avanzados y nodos de transbordo (obra, tronco, guarnición destacada, convoyes cortos).</summary>
    public sealed class ForwardDepotTests
    {
        private const string Plt = "plt.762";
        private const string Box = "box.762";
        private const string Pn = "sec.north_bridge";
        private const string Din = "node.depot_north";

        private GameManager _game;
        private ConvoyState _convoys;
        private FleetState _fleet;
        private DepotState _depots;
        private EconomyState _eco;
        private GameCatalog _catalog;
        private int _tps;

        [SetUp]
        public void SetUp() => Create(null);

        private void Create(GameCatalog catalog)
        {
            _game = GameComposition.CreateGame(TestGames.Config(), null, catalog);
            _game.Start();
            _convoys = _game.Context.Services.Get<ConvoyState>();
            _fleet = _game.Context.Services.Get<FleetState>();
            _depots = _game.Context.Services.Get<DepotState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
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

        private ItemId Item(string key) => _eco.Catalog.Require(key);

        private void SetStock(Stockpile stock, string key, double amount)
        {
            ItemId item = Item(key);
            if (stock.Capacity(item) < amount) stock.SetCapacity(item, amount);
            stock.SetAmount(item, amount);
        }

        private void SetStock(string key, double amount) => SetStock(_eco.Base, key, amount);

        private ForwardDepot North => _depots.Find(Din);

        private FleetUnit Unit(string callsign) => _fleet.Find(callsign);

        private LogEntry Latest(string text) => _game.Log.FindLatestContaining(text);

        private void Until(Func<bool> condition, int maxMinutes, string what)
        {
            for (int i = 0; i < maxMinutes; i++)
            {
                if (condition()) return;
                Minutes(1);
            }

            Assert.IsTrue(condition(), what);
        }

        /// <summary>Red y parque constituidos, autorización de depósitos y obra de DIN terminada.</summary>
        private ForwardDepot BuildNorth()
        {
            Form();
            Grant(DepotState.Unlock);
            SetStock(ItemKeys.Scrap, 700);
            SetStock(ItemKeys.SpareParts, 50);
            Assert.AreEqual(DepotOrderResult.Done, Run(new BuildDepotCommand("dep.north")).Result);
            Until(() => North.Operational, 19 * 60, "Depósito avanzado norte operativo.");
            return North;
        }

        /// <summary>Destaca la unidad en DIN y espera a que llegue.</summary>
        private void Station(FleetUnit unit)
        {
            StationUnitCommand cmd = Run(new StationUnitCommand(Din, StationKind.Cargo, unit.Serial));
            Assert.AreEqual(ConvoyOrderResult.Done, cmd.Result, cmd.Detail);
            Until(() => unit.Stationed && unit.Status == FleetUnitStatus.InBase, 240, "Unidad destacada en DIN.");
        }

        private static InMemoryCatalogSource ProjectCopy() => new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));

        private static InMemoryCatalogSource ChangeDepot(InMemoryCatalogSource src, string id, Action<JsonObject> change)
        {
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Depots));
            JsonArray entries = doc.GetArray("entries");
            for (int i = 0; i < entries.Count; i++)
            {
                var o = (JsonObject)entries[i];
                if (o.GetString("id") == id) change(o);
            }

            src.Set(CatalogDocuments.Depots, JsonWriter.Write(doc));
            return src;
        }

        private static string Rejects(string id, Action<JsonObject> change)
        {
            var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(ChangeDepot(ProjectCopy(), id, change)));
            return ex.Message;
        }

        [Test]
        public void Catalog_ThreeDepotsOnDepotNodes_WithUnlockAndServedOutposts()
        {
            Assert.AreEqual(3, _catalog.Depots.Count);
            Assert.IsTrue(_catalog.Depots.All(d => d.Node.Kind == RouteNodeKind.Depot && d.Unlock == DepotState.Unlock && !d.Cost.IsEmpty));
            CollectionAssert.AreEqual(new[] { "DIN", "DIE", "DIS" }, _catalog.Depots.Select(d => d.Node.Callsign).ToArray());
            Assert.AreEqual("PN, DF", DepotState.ServedText(_catalog, _catalog.Depots[0].Node));
            Assert.AreEqual("HC, DF, ZI", DepotState.ServedText(_catalog, _catalog.Depots[1].Node));
            Assert.AreEqual("AD, ZI", DepotState.ServedText(_catalog, _catalog.Depots[2].Node));
            Assert.AreSame(_catalog.Depots[1], _catalog.DepotAt(_catalog.RouteNodes.Require("node.depot_east")));
            Assert.IsTrue(_catalog.Unlocks.Contains(DepotState.Unlock));
            StringAssert.Contains("3 DEPÓSITOS AVANZADOS", _catalog.Summary());

            // Capacidad: palés y gasóleo por el factor del depósito; lo que no es carga de convoy, nada.
            Stockpile stock = North.Stock;
            Assert.AreEqual(24 * 3, stock.Capacity(Item(Plt)), 1e-9);
            Assert.AreEqual(400 * 15, stock.Capacity(Item(ItemKeys.Fuel)), 1e-9);
            Assert.AreEqual(60 * 2, stock.Capacity(Item(Box)), 1e-9);
            Assert.AreEqual(0, stock.Capacity(Item(ItemKeys.Scrap)), 1e-9);
            Assert.AreEqual(0, stock.Capacity(Item(ItemKeys.Crude)), 1e-9);
        }

        [Test]
        public void Catalog_RejectsBadDepots()
        {
            StringAssert.Contains("tipo depósito", Rejects("dep.north", o => o.Set("node", "node.outpost_pn")));
            StringAssert.Contains("ya tiene depósito avanzado", Rejects("dep.east", o => o.Set("node", Din)));
            StringAssert.Contains("autorización desconocida", Rejects("dep.south", o => o.Set("unlock", "unl.nope")));
            StringAssert.Contains("exige material", Rejects("dep.north", o => o.Set("cost", new JsonArray())));
            StringAssert.Contains("gasóleo", Rejects("dep.north", o => o.Set("fuelFactor", 0)));
        }

        [Test]
        public void Build_NeedsUnlockAndMaterial_TakesItsTime_AndGoesOperational()
        {
            Form();
            Assert.AreEqual(DepotOrderResult.Locked, Run(new BuildDepotCommand("dep.north")).Result);
            Grant(DepotState.Unlock);
            SetStock(ItemKeys.Scrap, 600);
            SetStock(ItemKeys.SpareParts, 50);
            BuildDepotCommand poor = Run(new BuildDepotCommand("DIN"));
            Assert.AreEqual(DepotOrderResult.NoMaterial, poor.Result);
            StringAssert.Contains("FALTAN 100 CHATARRA", poor.Detail);
            Assert.AreEqual(DepotOrderResult.Invalid, Run(new BuildDepotCommand("dep.nope")).Result);

            SetStock(ItemKeys.Scrap, 750);
            Assert.AreEqual(DepotOrderResult.Done, Run(new BuildDepotCommand(Din)).Result);
            Assert.AreEqual(50, _eco.Base.Get(Item(ItemKeys.Scrap)), 1e-9);
            Assert.AreEqual(0, _eco.Base.Get(Item(ItemKeys.SpareParts)), 1e-9);
            Assert.AreEqual(DepotStatus.Building, North.Status);
            Assert.AreEqual(DepotOrderResult.AlreadyBuilt, Run(new BuildDepotCommand("dep.north")).Result);
            StringAssert.Contains("OBRA ORDENADA: DEPÓSITO AVANZADO NORTE EN DIN", Latest("OBRA ORDENADA").Message);

            // Sin depósito operativo no salen ni llegan convoyes de depósito.
            SetStock(Plt, 4);
            Assert.AreEqual(ConvoyOrderResult.DepotNotReady, Run(new QuickConvoyCommand(Din, ConvoyKind.Pallets)).Result);
            Assert.AreEqual(ConvoyOrderResult.DepotNotReady, Run(new QuickConvoyCommand(Pn, ConvoyKind.Pallets, 0, Din)).Result);

            Minutes(9 * 60);
            Assert.AreEqual(0.5, North.Progress, 0.02);
            Until(() => North.Operational, 10 * 60, "Obra terminada.");
            Assert.AreEqual(1, _depots.TotalBuilt);
            Assert.AreEqual(1, _game.Context.Counters.Get(LogisticsCounters.DepotsBuilt), 1e-9);
            LogEntry done = Latest("OPERATIVO EN DIN");
            Assert.AreEqual(Precedence.Priority, done.Precedence);
            StringAssert.Contains("GUARNICIÓN 4 VEHÍCULOS", done.Message);
            StringAssert.Contains("72 PALÉS POR TIPO, 6000 L DE GASÓLEO", done.Message);
            StringAssert.Contains("SIRVE A PN, DF", done.Message);
            Assert.AreEqual("DEPÓSITO AVANZADO NORTE", _depots.PlaceName(North.Node));
        }

        [Test]
        public void Trunk_StoresPalletsAsIs_AndBringsEmptyFramesBack()
        {
            ForwardDepot din = BuildNorth();
            SetStock(Plt, 12);
            SetStock(din.Stock, ItemKeys.EmptyPallet, 30);
            double framesAtBase = _eco.Base.Get(Item(ItemKeys.EmptyPallet));
            QuickConvoyCommand trunk = Run(new QuickConvoyCommand(Din, ConvoyKind.Pallets));
            Assert.AreEqual(ConvoyOrderResult.Done, trunk.Result, trunk.Detail);
            Convoy c = _convoys.Find(trunk.Number);
            Assert.AreEqual(_catalog.BaseNode, c.Origin);
            Assert.AreEqual(din.Node, c.Target);
            Assert.IsNull(c.Sector);
            Assert.IsTrue(c.Transfer);
            StringAssert.Contains("EN FORMACIÓN PARA DEPÓSITO AVANZADO NORTE (DIN)", Latest(c.Label + " EN FORMACIÓN").Message);
            Assert.AreEqual(0, _eco.Base.Get(Item(Plt)), 1e-9);

            Until(() => c.Phase == ConvoyPhase.Return, 180, "Tronco descargado en DIN.");
            Assert.AreEqual(12, din.Stock.Get(Item(Plt)), 1e-9, "Los palés se almacenan sin despaletizar.");
            Assert.AreEqual(0, din.Stock.Get(Item(Box)), 1e-9);
            Assert.AreEqual(1, din.ConvoysIn);
            Assert.AreEqual(12 * 288, din.ReceivedKg, 1e-6);
            Assert.AreEqual(0, din.Stock.Get(Item(ItemKeys.EmptyPallet)), 1e-9, "El tronco recoge los palés vacíos.");
            StringAssert.Contains("TRANSBORDA EN DEPÓSITO AVANZADO NORTE: 12 PALÉS 7.62MM. CARGA DE VUELTA: 30 PALÉS VACÍOS", Latest(c.Label + " TRANSBORDA").Message);
            Assert.AreEqual(0, _convoys.TotalBoxes, 1e-9, "Un transbordo no cuenta como entrega en el frente.");

            Until(() => _convoys.Find(c.Number) == null, 180, "Tronco de regreso.");
            Assert.AreEqual(framesAtBase + 30, _eco.Base.Get(Item(ItemKeys.EmptyPallet)), 1e-9);
            LogEntry back = Latest(c.Label + " DE REGRESO EN BASE CENTRAL");
            StringAssert.Contains("TRANSBORDADO EN DIN: 12 PALÉS", back.Message);
            StringAssert.Contains("UNIDADES AL PARQUE PARA REPOSTAJE", back.Message);
            Assert.AreEqual(12 * 288, _game.Context.Counters.Get(LogisticsCounters.DepotReceivedKg), 1e-6);
        }

        [Test]
        public void EveryDepotConvoyReportSaysWordForWordWhatItSaidWhenItWasConcatenated()
        {
            // 0.0.96: los partes de traslado y transbordo se redactan en el búfer del centro de convoyes.
            TestGames.NoUpkeep(_game);
            ForwardDepot din = BuildNorth();
            var sink = new ListLogSink();
            _game.Log.AddSink(sink);
            int[] pair = { Unit("TTE-01").Serial, Unit("LIG-01").Serial };

            // Dos unidades destacadas en un mismo traslado.
            DispatchConvoyCommand move = Run(new DispatchConvoyCommand(null, Din, pair, new (string, double)[0], false, true));
            Assert.AreEqual(ConvoyOrderResult.Done, move.Result, move.Detail);
            Until(() => _convoys.Convoys.Count == 0, 120, "Traslado cumplido.");

            // Tronco a un depósito sin sitio para un palé más: no almacena nada y regresa con la carga.
            ItemId plt = Item(Plt);
            din.Stock.SetAmount(plt, din.Stock.Capacity(plt) - 0.5);
            SetStock(Plt, 2);
            DispatchConvoyCommand trunk = Run(new DispatchConvoyCommand(null, Din, new[] { Unit("LIG-02").Serial }, new[] { (Plt, 2.0) }, false, false));
            Assert.AreEqual(ConvoyOrderResult.Done, trunk.Result, trunk.Detail);
            Until(() => _convoys.Convoys.Count == 0, 240, "Tronco de regreso.");

            // Las dos, replegadas juntas en Base Central.
            Until(() => Unit("TTE-01").Ready && Unit("LIG-01").Ready, 120, "Repuestas en DIN.");
            DispatchConvoyCommand back = Run(new DispatchConvoyCommand(Din, "BC", pair, new (string, double)[0], false, true));
            Assert.AreEqual(ConvoyOrderResult.Done, back.Result, back.Detail);
            Until(() => _convoys.Convoys.Count == 0, 120, "Repliegue cumplido.");

            string[] said = sink.Entries.Where(e => e.Origin == "CENTRO DE CONVOYES").Select(e => e.Precedence + " · " + e.Message).ToArray();
            string[] expected =
            {
                "Routine · CONVOY 1 EN FORMACIÓN PARA DESTACAR EN DEPÓSITO AVANZADO NORTE (DIN): TTE-01, LIG-01 · SIN CARGA · SALIDA EN 15 MIN POR BC › DIN, 10 KM.",
                "Routine · CONVOY 1 SALE DE BASE CENTRAL HACIA DEPÓSITO INTERMEDIO NORTE POR BC › DIN: 10 KM, LLEGADA ESTIMADA EN 11 MIN.",
                "Routine · CONVOY 1 EN DEPÓSITO AVANZADO NORTE (DIN) TRAS 26 MIN Y 10 KM. RELEVO DE UNIDADES EN 5 MIN.",
                "Routine · CONVOY 1 CUMPLE EL TRASLADO TRAS 31 MIN Y 10 KM: TTE-01, LIG-01 DESTACADOS EN DEPÓSITO AVANZADO NORTE (DIN). GUARNICIÓN 2/4. REPOSTAN EN SU NUEVO PARQUE.",
                "Routine · CONVOY 2 EN FORMACIÓN PARA DEPÓSITO AVANZADO NORTE (DIN): LIG-02 · 2 PALÉS (576 KG) · SALIDA EN 15 MIN POR BC › DIN, 10 KM.",
                "Routine · CONVOY 2 SALE DE BASE CENTRAL HACIA DEPÓSITO INTERMEDIO NORTE POR BC › DIN: 10 KM, LLEGADA ESTIMADA EN 8 MIN.",
                "Routine · CONVOY 2 EN DEPÓSITO AVANZADO NORTE (DIN) TRAS 23 MIN Y 10 KM. DESCARGA EN 5 MIN.",
                "Priority · CONVOY 2 TRANSBORDA EN DEPÓSITO AVANZADO NORTE: NADA ALMACENADO. DEPÓSITO LLENO, REGRESA SIN DESCARGAR: 2 PALÉS 7.62MM.",
                "Routine · CONVOY 2 INICIA EL REGRESO DESDE DEPÓSITO INTERMEDIO NORTE HACIA BASE CENTRAL POR DIN › BC: 10 KM, LLEGADA ESTIMADA EN 8 MIN.",
                "Routine · CONVOY 2 DE REGRESO EN BASE CENTRAL TRAS 36 MIN: 20 KM, 3 L CONSUMIDOS. TRANSBORDADO EN DIN: NADA. UNIDADES AL PARQUE PARA REPOSTAJE.",
                "Routine · CONVOY 3 EN FORMACIÓN EN DIN PARA REPLEGAR EN BASE CENTRAL (BC): TTE-01, LIG-01 · SIN CARGA · SALIDA EN 15 MIN POR DIN › BC, 10 KM.",
                "Routine · CONVOY 3 SALE DE DEPÓSITO INTERMEDIO NORTE HACIA BASE CENTRAL POR DIN › BC: 10 KM, LLEGADA ESTIMADA EN 11 MIN.",
                "Routine · CONVOY 3 EN BASE CENTRAL (BC) TRAS 26 MIN Y 10 KM. RELEVO DE UNIDADES EN 5 MIN.",
                "Routine · CONVOY 3 CUMPLE EL TRASLADO TRAS 31 MIN Y 10 KM: TTE-01, LIG-01 REPLEGADOS EN BASE CENTRAL. REPOSTAN EN SU NUEVO PARQUE."
            };
            Assert.AreEqual(expected, said, string.Join("\n", said));
        }

        [Test]
        public void AStandingOrderForTheDepotReportsWordForWordWhatItsConcatenationSaid()
        {
            // 0.0.96: los partes de la orden y los de formación de sus convoyes se componen en un búfer y se publican con
            // una sola cadena. Son los de antes, palabra por palabra. Sin palés en Base Central, la primera salida lleva sus
            // cajas sueltas; agotadas, la orden espera y vence a las 6 h; con palés, sale otra vez.
            BuildNorth();
            Grant(RouteOrderState.Unlock);
            var sink = new ListLogSink();
            _game.Log.AddSink(sink);
            foreach (PalletRule rule in _game.Context.Services.Get<DockState>().Rules) _eco.Base.SetAmount(rule.Pallet, 0);
            CreateRouteOrderCommand create = Run(new CreateRouteOrderCommand(string.Empty, Din, ConvoyKind.Pallets));
            Assert.AreEqual(StandingOrderResult.Done, create.Result);
            StandingRouteOrder o = _game.Context.Services.Get<RouteOrderState>().Find(create.Id);
            Until(() => o.Escalated, 6 * 60 + 12, "Vencida 6 h sin palés que enviar.");
            SetStock(Plt, 6);
            Until(() => o.Dispatched == 2, 12, "Reintento con palés en Base Central.");

            string[] said = sink.Entries.Where(e => e.Origin == RouteOrderState.Callsign || (e.Origin == ConvoyState.Callsign && e.Message.Contains(" EN FORMACIÓN ")))
                .Select(e => e.Precedence + " · " + e.Message).ToArray();
            string[] expected =
            {
                "Routine · ORDEN PERMANENTE REGISTRADA: ORDEN 1 (BC › DIN · PALÉS). PALÉS DE LA ORDEN RÁPIDA CUANDO LA EXISTENCIA DE PALÉS DEL DEPÓSITO BAJE DEL 40 % · SIN LÍMITE DE RIESGO · 1 CONVOY EN MARCHA.",
                "Routine · CONVOY 1 EN FORMACIÓN PARA DEPÓSITO AVANZADO NORTE (DIN): LIG-02 · 13 CAJAS (158 KG) · SALIDA EN 15 MIN POR BC › DIN, 10 KM.",
                "Routine · ORDEN 1 (BC › DIN · PALÉS): CONVOY 1 EN FORMACIÓN POR PALÉS DE DIN AL 0 %, MÍNIMO 40 %.",
                "Routine · ORDEN 1 (BC › DIN · PALÉS) EN ESPERA: EXISTENCIAS INSUFICIENTES.",
                "Priority · ORDEN 1 (BC › DIN · PALÉS) VENCIDA Y SIN CUMPLIR DESDE HACE 6 H: EXISTENCIAS INSUFICIENTES. EL DEPÓSITO DIN NO SE REPONE.",
                "Routine · CONVOY 2 EN FORMACIÓN PARA DEPÓSITO AVANZADO NORTE (DIN): TTE-01 · 6 PALÉS (1.7 T) · SALIDA EN 22 MIN POR BC › DIN, 10 KM.",
                "Routine · ORDEN 1 (BC › DIN · PALÉS): CONVOY 2 EN FORMACIÓN POR PALÉS DE DIN AL 0 %, MÍNIMO 40 %."
            };
            Assert.AreEqual(expected, said, string.Join("\n", said));
        }

        [Test]
        public void Station_MovesUnitToDepot_AndDepotConvoysUseOnlyItsGarrisonAndStock()
        {
            TestGames.NoUpkeep(_game);
            ForwardDepot din = BuildNorth();
            FleetUnit tte = Unit("TTE-01");
            StationUnitCommand order = Run(new StationUnitCommand(Din, StationKind.Cargo));
            Assert.AreEqual(ConvoyOrderResult.Done, order.Result, order.Detail);
            Assert.AreEqual(tte.Serial, order.Serial, "Destaca el vehículo de carga de más capacidad.");
            Convoy move = _convoys.Find(order.Number);
            Assert.IsTrue(move.Relocate);
            Assert.AreEqual(0, move.Cargo.Count);
            StringAssert.Contains("PARA DESTACAR EN DEPÓSITO AVANZADO NORTE (DIN): TTE-01 · SIN CARGA", Latest(move.Label + " EN FORMACIÓN").Message);
            Until(() => _convoys.Find(move.Number) == null, 120, "Traslado cumplido.");
            Assert.AreSame(din.Node, tte.Home);
            Assert.AreEqual(FleetUnitStatus.InBase, tte.Status);
            Assert.AreEqual(1, _fleet.StationedCount(din.Node));
            StringAssert.Contains("TTE-01 DESTACADO EN DEPÓSITO AVANZADO NORTE (DIN). GUARNICIÓN 1/4", Latest(move.Label + " CUMPLE EL TRASLADO").Message);
            Assert.AreEqual(1, _game.Context.Counters.Get(LogisticsCounters.UnitsStationed), 1e-9);
            Assert.AreEqual(FleetOrderResult.NotInBase, Run(new DecommissionVehicleCommand(tte.Serial)).Result, "No se da de baja fuera de Base Central.");

            // Desde Base Central ya no se puede usar; desde DIN sí, con las existencias de DIN.
            SetStock(Plt, 8);
            DispatchConvoyCommand wrong = Run(new DispatchConvoyCommand(Pn, new[] { tte.Serial }, new[] { (Plt, 4.0) }));
            Assert.AreEqual(ConvoyOrderResult.UnitNotReady, wrong.Result);
            Assert.AreEqual("TTE-01 DESTACADO EN DIN", wrong.Detail);
            Assert.AreEqual(ConvoyOrderResult.NoStock, Run(new QuickConvoyCommand(Pn, ConvoyKind.Pallets, 0, Din)).Result);
            SetStock(din.Stock, Plt, 10);
            Until(() => tte.Ready, 60, "TTE-01 repuesto en DIN.");
            QuickConvoyCommand local = Run(new QuickConvoyCommand(Pn, ConvoyKind.Pallets, 0, Din));
            Assert.AreEqual(ConvoyOrderResult.Done, local.Result, local.Detail);
            Convoy c = _convoys.Find(local.Number);
            CollectionAssert.AreEqual(new[] { tte.Serial }, c.Serials, "Solo la guarnición de DIN.");
            Assert.AreSame(din.Node, c.Origin);
            Assert.AreEqual(8, _eco.Base.Get(Item(Plt)), 1e-9, "Base Central no aporta carga.");
            Assert.AreEqual(0, din.Stock.Get(Item(Plt)), 1e-9);
            Assert.AreEqual(1, din.ConvoysOut);
            Assert.AreEqual(10 * 288, din.ShippedKg, 1e-6);
            StringAssert.Contains("EN FORMACIÓN EN DIN PARA", Latest(c.Label + " EN FORMACIÓN").Message);
            Assert.AreEqual("CONVOY " + c.Number + " · DIN › PN", Presentation.ConvoyModel.TitleOf(c));
            Assert.AreEqual(8, c.Path.Sum(e => e.Definition.DistanceKm), 1e-9, "DIN–PN por el puente: 8 km.");

            Until(() => c.Phase == ConvoyPhase.Return, 120, "Descarga en PN.");
            Assert.AreEqual(240, _convoys.Depot(_catalog.Sectors.Require(Pn)).Get(Item(Box)), 1e-9, "En el puesto se despaletiza: 10 × 24 cajas.");
            Until(() => _convoys.Find(c.Number) == null, 120, "Regreso a DIN.");
            Assert.AreEqual(10, din.Stock.Get(Item(ItemKeys.EmptyPallet)), 1e-9, "Los palés vacíos vuelven al depósito de origen.");
            StringAssert.Contains(c.Label + " DE REGRESO EN DEPÓSITO AVANZADO NORTE", Latest(c.Label + " DE REGRESO").Message);
            StringAssert.Contains("UNIDADES AL DEPÓSITO AVANZADO PARA REPOSTAJE", Latest(c.Label + " DE REGRESO").Message);
            Assert.AreSame(din.Node, tte.Home);

            // Repliegue: vuelve a Base Central y deja de estar destacado.
            Until(() => tte.Ready, 60, "TTE-01 repuesto en DIN.");
            WithdrawUnitCommand withdraw = Run(new WithdrawUnitCommand(Din, StationKind.Cargo));
            Assert.AreEqual(ConvoyOrderResult.Done, withdraw.Result, withdraw.Detail);
            Until(() => !tte.Stationed && tte.Status == FleetUnitStatus.InBase, 120, "Replegado.");
            StringAssert.Contains("TTE-01 REPLEGADO EN BASE CENTRAL", Latest("CUMPLE EL TRASLADO").Message);
            Assert.AreEqual(1, _game.Context.Counters.Get(LogisticsCounters.UnitsWithdrawn), 1e-9);
        }

        [Test]
        public void Relocation_Rules_GarrisonNodesAndCargo()
        {
            GameCatalog small = GameCatalog.Load(ChangeDepot(ProjectCopy(), "dep.north", o => o.Set("garrison", 1)));
            _game.Dispose();
            Create(small);
            ForwardDepot din = BuildNorth();
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new StationUnitCommand(Din, StationKind.Cargo)).Result);
            StationUnitCommand full = Run(new StationUnitCommand(Din, StationKind.Cargo));
            Assert.AreEqual(ConvoyOrderResult.GarrisonFull, full.Result, "El traslado en marcha ocupa su plaza.");
            Assert.AreEqual("GUARNICIÓN 1/1 EN DIN", full.Detail);
            Assert.AreEqual(ConvoyOrderResult.NoUnits, Run(new StationUnitCommand(Din, StationKind.Tanker)).Result);
            Assert.AreEqual(ConvoyOrderResult.DepotNotReady, Run(new StationUnitCommand("dep.east", StationKind.Cargo)).Result);
            FleetUnit lig = Unit("LIG-01");
            Assert.AreEqual(ConvoyOrderResult.WrongNode, Run(new DispatchConvoyCommand(null, Pn, new[] { lig.Serial }, null, false, true)).Result, "No se destaca en un puesto.");
            Assert.AreEqual(ConvoyOrderResult.WrongNode, Run(new DispatchConvoyCommand(Pn, Din, new[] { lig.Serial }, new[] { (Plt, 1.0) }, false, false)).Result, "No se sale de un puesto.");
            Assert.AreEqual(ConvoyOrderResult.WrongNode, Run(new DispatchConvoyCommand(null, "node.base", new[] { lig.Serial }, new[] { (Plt, 1.0) }, false, false)).Result);
            SetStock(Plt, 2);
            DispatchConvoyCommand laden = Run(new DispatchConvoyCommand(null, "dep.north", new[] { lig.Serial }, new[] { (Plt, 1.0) }, false, true));
            Assert.AreEqual(ConvoyOrderResult.Invalid, laden.Result);
            Assert.AreEqual("EL TRASLADO DE UNIDADES VA SIN CARGA", laden.Detail);
            Assert.AreEqual(din.Node, ConvoyNodes.Resolve(_catalog, "DIN", false));
            Assert.AreEqual(_catalog.BaseNode, ConvoyNodes.Resolve(_catalog, null, true));
        }

        [Test]
        public void Garrison_RefuelsFromDepotFuel_AndAlertsWhenDry()
        {
            ForwardDepot din = BuildNorth();
            FleetUnit lig = Unit("LIG-01");
            SetStock(din.Stock, ItemKeys.Fuel, 100);
            Station(lig);
            Until(() => lig.FuelDeficit <= 1e-9, 5, "Repostado al llegar.");
            Assert.IsNull(Latest("SIN GASÓLEO PARA LA GUARNICIÓN").Message);
            double baseFuel = _eco.Base.Get(Item(ItemKeys.Fuel));
            double pumped = din.FuelPumped;
            _fleet.Burn(lig, lig.Fuel - 10);
            SetStock(din.Stock, ItemKeys.Fuel, 0);
            Minutes(2);
            Assert.AreEqual(10, lig.Fuel, 1e-9, "Sin gasóleo en el depósito no reposta.");
            Assert.IsFalse(lig.Ready);
            LogEntry dry = Latest("SIN GASÓLEO PARA LA GUARNICIÓN");
            StringAssert.Contains("DEPÓSITO AVANZADO NORTE (DIN) SIN GASÓLEO PARA LA GUARNICIÓN: 1 VEHÍCULO CON DEPÓSITO INCOMPLETO, FALTAN 70 L", dry.Message);
            Assert.IsTrue(din.DryAlerted);

            SetStock(din.Stock, ItemKeys.Fuel, 500);
            Minutes(1);
            Assert.AreEqual(25, lig.Fuel, 1e-9, "Surtidor del depósito: 15 L/min.");
            Assert.AreEqual(485, din.Stock.Get(Item(ItemKeys.Fuel)), 1e-9);
            Assert.IsFalse(din.DryAlerted);
            StringAssert.Contains("SE REANUDA EL REPOSTAJE DE LA GUARNICIÓN EN DEPÓSITO AVANZADO NORTE (DIN)", Latest("SE REANUDA EL REPOSTAJE DE LA GUARNICIÓN").Message);
            Until(() => lig.FuelDeficit <= 1e-9, 10, "Depósito lleno.");
            Assert.AreEqual(pumped + 70, din.FuelPumped, 1e-9);
            Assert.AreEqual(baseFuel, _eco.Base.Get(Item(ItemKeys.Fuel)), 1e-9, "Base Central no reposta a la guarnición.");
            Assert.AreEqual(pumped + 70, _game.Context.Counters.Get(LogisticsCounters.DepotFuel), 1e-9);
        }

        [Test]
        public void StationedEscort_RearmsFromDepot_AndEscortsDepotConvoys()
        {
            ForwardDepot din = BuildNorth();
            Grant("unl.fleet.escort");
            SetStock(ItemKeys.Scrap, 700);
            SetStock(ItemKeys.Brass, 60);
            SetStock(ItemKeys.SpareParts, 30);
            SetStock(Box, 4);
            Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.escort")).Result);
            Until(() => Unit("ESC-01") != null, 11 * 60, "Escolta de alta.");
            FleetUnit esc = Unit("ESC-01");
            Until(() => esc.Ready && esc.FuelDeficit <= 1e-9, 120, "Escolta lista con media dotación y el depósito lleno.");
            Assert.AreEqual(4, esc.Ammo, 1e-9);
            SetStock(din.Stock, Box, 0);
            SetStock(din.Stock, ItemKeys.Fuel, 500);
            StationUnitCommand move = Run(new StationUnitCommand(Din, StationKind.Escort));
            Assert.AreEqual(ConvoyOrderResult.Done, move.Result, move.Detail);
            Assert.AreEqual(esc.Serial, move.Serial);
            Until(() => esc.Stationed && esc.Status == FleetUnitStatus.InBase, 120, "Escolta destacada.");
            Station(Unit("TTE-01"));

            // Rearme con cajas del depósito, no de Base Central.
            double loaded = _fleet.AmmoLoaded;
            Minutes(1);
            Assert.AreEqual(4, esc.Ammo, 1e-9);
            StringAssert.Contains("SIN MUNICIÓN PARA LAS ESCOLTAS DESTACADAS: FALTAN CAJAS 7.62MM PARA ESC-01 (4/8)", Latest("SIN MUNICIÓN PARA LAS ESCOLTAS").Message);
            Assert.IsTrue(din.AmmoAlerted);
            SetStock(Box, 50);
            SetStock(din.Stock, Box, 10);
            Until(() => esc.Ammo >= esc.Loadout, 10, "Dotación completa en DIN.");
            Assert.AreEqual(6, din.Stock.Get(Item(Box)), 1e-9);
            Assert.AreEqual(50, _eco.Base.Get(Item(Box)), 1e-9);
            Assert.AreEqual(4, din.AmmoLoaded, 1e-9);
            Assert.AreEqual(loaded + 4, _fleet.AmmoLoaded, 1e-9);
            Assert.IsFalse(din.AmmoAlerted);
            StringAssert.Contains("SE REANUDA EL REARME DE LAS ESCOLTAS EN DEPÓSITO AVANZADO NORTE (DIN)", Latest("SE REANUDA EL REARME").Message);

            // La política Siempre toma la escolta del depósito de origen.
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetEscortPolicyCommand(EscortPolicy.Always, 1)).Result);
            SetStock(din.Stock, Plt, 4);
            Until(() => Unit("TTE-01").Ready && esc.Ready, 60, "Guarnición lista.");
            QuickConvoyCommand local = Run(new QuickConvoyCommand(Pn, ConvoyKind.Pallets, 0, Din));
            Assert.AreEqual(ConvoyOrderResult.Done, local.Result, local.Detail);
            Assert.AreEqual(1, local.AddedEscorts);
            CollectionAssert.Contains(_convoys.Find(local.Number).Serials, esc.Serial);
        }

        [Test]
        public void MissingShowsTheWholeUnitsThatLackLikeTheCountItReplaces()
        {
            Form();
            ItemBundle cost = ItemBundle.Of(_eco.Catalog, (ItemKeys.Scrap, 700), (ItemKeys.SpareParts, 12.5));
            int compared = 0;
            foreach (double scrap in new[] { 0, 0.4, 699, 699.0000000005, 699.9999999995, 700 - 1e-9, 700, 700.5, 1e4 })
            {
                foreach (double parts in new[] { 0, 0.5, 11.5, 12.4999999995, 12.5, 13 })
                {
                    SetStock(ItemKeys.Scrap, scrap);
                    SetStock(ItemKeys.SpareParts, parts);
                    // La cuenta de antes, leída la cantidad de cada artículo.
                    var expected = new System.Text.StringBuilder();
                    for (int i = 0; i < cost.Count; i++)
                    {
                        double gap = cost[i].Amount - _eco.Base.Get(cost[i].Item);
                        if (gap <= 1e-9) continue;
                        if (expected.Length > 0) expected.Append(", ");
                        expected.Append(Math.Ceiling(gap - 1e-9).ToString("0", System.Globalization.CultureInfo.InvariantCulture)).Append(' ').Append(_eco.Catalog[cost[i].Item].Name);
                    }

                    string want = expected.Length > 0 ? expected.ToString() : "NADA";
                    Assert.AreEqual(want, BuildDepotCommand.Missing(_eco, cost), scrap + " / " + parts);
                    Assert.AreEqual(want, BuildDepotCommand.AddMissing(new TextComposer(), _eco, cost).ToString(), scrap + " / " + parts);
                    compared++;
                }
            }

            Assert.AreEqual(54, compared);
            Assert.AreEqual(3, BuildDepotCommand.Shortfall(7.5, 10, 0));
            Assert.AreEqual(0, BuildDepotCommand.Shortfall(10, 10, 0));
            Assert.AreEqual(0, BuildDepotCommand.Shortfall(10 - 5e-10, 10, 0), "Dentro del margen, alcanza.");
            Assert.AreEqual(1, BuildDepotCommand.Shortfall(10 - 2e-9, 10, 0), "Fuera del margen falta una unidad.");
        }

        [Test]
        public void ModelDoesNotRecomposeForBaseFuelBeyondWhatATankerWouldLoad()
        {
            var model = new DepotModel();
            Form();
            Grant(DepotState.Unlock);
            SetStock(ItemKeys.Scrap, 0);
            double keep = ConvoyModel.ReserveOf(_game);
            double tanker = _convoys.LitersPerTanker;
            Assert.AreEqual(Math.Floor(tanker), tanker, "Las cisternas cargan litros enteros.");
            SetStock(ItemKeys.Fuel, keep + tanker + 100.5);
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            string block = model.Depots[0].BuildBlock;
            StringAssert.Contains("FALTAN 700 CHATARRA", block);
            int compositions = model.Compositions;

            // Por encima de una cisterna sobre la reserva, lo que se cargaría no cambia: el panel no recompone.
            SetStock(ItemKeys.Fuel, keep + tanker + 3.25);
            model.Refresh(_game);
            Assert.AreEqual(compositions, model.Compositions, "El gasóleo sobrante no cambia lo que se cargaría.");
            SetStock(ItemKeys.Fuel, keep + tanker);
            model.Refresh(_game);
            Assert.AreEqual(compositions, model.Compositions, "Justo una cisterna: la misma carga.");

            // Por debajo, la carga baja un litro entero y el panel recompone; dentro del mismo litro, no.
            SetStock(ItemKeys.Fuel, keep + tanker - 0.5);
            model.Refresh(_game);
            Assert.AreEqual(++compositions, model.Compositions, "Una cisterna saldría con un litro menos.");
            Assert.AreSame(block, model.Depots[0].BuildBlock, "Lo que dice lo mismo conserva su cadena (0.0.96).");
            SetStock(ItemKeys.Fuel, keep + tanker - 0.75);
            model.Refresh(_game);
            Assert.AreEqual(compositions, model.Compositions, "El mismo litro entero de carga.");
            SetStock(ItemKeys.Fuel, keep + 0.5);
            model.Refresh(_game);
            Assert.AreEqual(++compositions, model.Compositions, "Por debajo de un litro sobre la reserva no sale cisterna.");
        }

        [Test]
        public void TheDashboardWritesTheLogisticsLinesAsTheirPanelsAndKeepsWhatSaysTheSame()
        {
            // 0.0.96: el tablero compone sus líneas sin crear cadenas y solo crea la que dice otra cosa.
            var d = new ProductionDashboardModel();
            Dictionary<string, string> before = null;
            int kept = 0, changed = 0, cycles = 0;
            var seen = new HashSet<string>();
            void Check(string where)
            {
                d.Refresh(_game);
                var fresh = new ProductionDashboardModel();
                fresh.Refresh(_game);
                Dictionary<string, string> now = PanelTexts.Of(d);
                PanelTexts.AreEqual(PanelTexts.Of(fresh), now, where);
                Assert.AreEqual(DockModel.DashboardText(_game), d.DockText, where);
                Assert.AreEqual(RouteMapModel.DashboardText(_game), d.RoutesText, where);
                Assert.AreEqual(FleetModel.DashboardText(_game), d.FleetText, where);
                Assert.AreEqual(ConvoyModel.DashboardText(_game), d.ConvoyText, where);
                Assert.AreEqual(DepotModel.DashboardText(_game), d.DepotText, where);
                Assert.AreEqual(RouteOrderModel.DashboardText(_game), d.OrdersText, where);
                Assert.AreEqual(AirliftModel.DashboardText(_game), d.AirText, where);
                Assert.AreEqual(RepairModel.DashboardText(_game), d.RepairText, where);
                foreach (KeyValuePair<string, string> kv in now) if (kv.Value.Length > 0) seen.Add(kv.Key);
                PanelTexts.Kept(before, now, where, ref kept, ref changed);
                before = now;
                cycles++;
            }

            void Watch(int minutes)
            {
                for (int c = 0; c < minutes * _tps; c++)
                {
                    _game.Step(1);
                    Check("ciclo " + _game.CurrentTick);
                }
            }

            Check("inicio");
            Form();
            Watch(3);
            Grant(DepotState.Unlock);
            Grant(RouteOrderState.Unlock);
            Grant(AirliftState.Unlock);
            Grant(Retaguardia.Logistics.Dock.DockState.Unlock);
            SetStock(ItemKeys.Scrap, 700);
            SetStock(ItemKeys.SpareParts, 50);
            d.Refresh(_game);
            var depots = new DepotModel();
            depots.Refresh(_game);
            BuildDepotCommand build = DepotModel.Build(_game, depots.Depots[0]);
            Watch(5);
            Assert.AreEqual(DepotOrderResult.Done, build.Result);
            for (int i = 0; i < 20 * 60 && !North.Operational; i++)
            {
                Minutes(1);
                Check("minuto " + i);
            }

            Assert.IsTrue(North.Operational, "Depósito avanzado norte operativo.");
            depots.Refresh(_game);
            StationUnitCommand station = DepotModel.Station(_game, depots.Depots[0], StationKind.Cargo);
            Watch(30);
            Assert.AreEqual(ConvoyOrderResult.Done, station.Result, station.Detail);
            TestContext.WriteLine(cycles + " refrescos · conservó " + kept + ", cambió " + changed + " · con texto: " + string.Join(", ", seen.OrderBy(k => k)));
            foreach (string line in new[] { ".DockText", ".RoutesText", ".FleetText", ".ConvoyText", ".DepotText", ".OrdersText", ".RepairText", ".StationsText", ".ReadinessText", ".StorageText" })
                Assert.IsTrue(seen.Contains(line), line + ": el recorrido lo muestra.");
            Assert.Greater(kept, 20 * changed, "Lo que dice lo mismo sigue siendo la misma cadena.");
        }

        [Test]
        public void Model_ShowsWorksGarrisonOrdersAndBlocks_AndDrivesTheCommands()
        {
            var model = new DepotModel();
            Form();
            CheckDepots(model, "panel, paso 1");
            Assert.IsFalse(model.Visible, "Sin autorización no hay panel.");
            Assert.AreEqual(string.Empty, DepotModel.DashboardText(_game));

            Grant(DepotState.Unlock);
            SetStock(ItemKeys.Scrap, 0);
            CheckDepots(model, "panel, paso 2");
            Assert.IsTrue(model.Visible);
            Assert.AreEqual(3, model.Depots.Count);
            DepotRow row = model.Depots[0];
            Assert.AreEqual("dep.north", row.Id);
            Assert.AreEqual(DepotStatus.Planned, row.Status);
            StringAssert.StartsWith("PREVISTO", row.StatusText);
            StringAssert.Contains("SIRVE A PN, DF", row.ServedText);
            StringAssert.StartsWith("DESDE BASE CENTRAL: BC › DIN · 10 KM", row.RouteText);
            Assert.IsFalse(row.CanBuild);
            StringAssert.Contains("FALTAN 700 CHATARRA", row.BuildBlock);
            string block = row.BuildBlock;
            CheckDepots(model, "panel, paso 3");
            Assert.AreSame(block, row.BuildBlock, "Sin ciclo ni orden de por medio, el panel conserva lo que compuso.");
            StringAssert.Contains("DEPÓSITO NO OPERATIVO", row.StationBlock(StationKind.Cargo));
            Assert.IsFalse(row.CanSupplyPallets);
            Assert.AreEqual(2, row.Outposts.Count);
            Assert.AreEqual(Pn, row.Outposts[0].SectorId);
            StringAssert.StartsWith("DIN › PN · 8 KM", row.Outposts[0].RouteText);
            StringAssert.Contains("DEPÓSITO NO OPERATIVO", row.Outposts[0].PalletBlock);
            int structure = model.StructureRevision;

            SetStock(ItemKeys.Scrap, 700);
            SetStock(ItemKeys.SpareParts, 50);
            CheckDepots(model, "panel, paso 4");
            Assert.IsTrue(row.CanBuild, row.BuildBlock);
            BuildDepotCommand build = DepotModel.Build(_game, row);
            _game.Step(1);
            Assert.AreEqual(DepotOrderResult.Done, build.Result);
            Minutes(60);
            CheckDepots(model, "panel, paso 5");
            Assert.AreEqual(DepotStatus.Building, row.Status);
            StringAssert.StartsWith("EN OBRA ", row.StatusText);
            Assert.That(row.Progress, Is.GreaterThan(0).And.LessThan(1));
            Assert.AreEqual("OBRA EN CURSO", row.BuildBlock);
            StringAssert.StartsWith("DEPÓSITOS AVANZADOS: 0/3 OPERATIVOS · OBRA EN DIN ", DepotModel.DashboardText(_game), "Sin operativos no se abre la lista.");

            Until(() => North.Operational, 19 * 60, "Depósito avanzado norte operativo.");
            CheckDepots(model, "panel, paso 6");
            Assert.AreEqual(structure, model.StructureRevision, "Las filas no cambian al terminar la obra.");
            Assert.IsTrue(row.Operational);
            StringAssert.StartsWith("OPERATIVO", row.StatusText);
            StringAssert.StartsWith("EXISTENCIAS: ", row.StockText);
            StringAssert.StartsWith("GUARNICIÓN 0/4: SIN VEHÍCULOS", row.GarrisonText);
            Assert.IsTrue(row.CanStation(StationKind.Cargo), row.StationBlock(StationKind.Cargo));
            Assert.AreEqual("SIN ESCOLTA LISTO EN BASE CENTRAL", row.StationBlock(StationKind.Escort));
            Assert.AreEqual("SIN VEHÍCULO DE CARGA LISTO EN DIN", row.WithdrawBlock(StationKind.Cargo));
            Assert.AreEqual("SIN PALÉS EN EL MUELLE", row.SupplyPalletsBlock);
            Assert.AreEqual("SIN VEHÍCULOS DE CARGA LISTOS EN DIN", row.Outposts[0].PalletBlock);
            StringAssert.Contains("1/3 OPERATIVO (DIN)", DepotModel.DashboardText(_game));

            // Destaca el camión (la unidad de carga de más capacidad) y abastece el depósito por tronco.
            StationUnitCommand station = DepotModel.Station(_game, row, StationKind.Cargo);
            _game.Step(1);
            Assert.AreEqual(ConvoyOrderResult.Done, station.Result, station.Detail);
            Assert.AreEqual(Unit("TTE-01").Serial, station.Serial);
            SetStock(Plt, 4);
            CheckDepots(model, "panel, paso 7");
            Assert.IsTrue(row.CanSupplyPallets, row.SupplyPalletsBlock);
            StringAssert.Contains("1 EN TRASLADO", row.GarrisonText);
            QuickConvoyCommand trunk = DepotModel.SupplyPallets(_game, row);
            _game.Step(1);
            Assert.AreEqual(ConvoyOrderResult.Done, trunk.Result, trunk.Detail);
            Assert.IsTrue(_convoys.Find(trunk.Number).Transfer);

            Until(() => Unit("TTE-01").Stationed && North.Stock.Get(Item(Plt)) >= 4, 240, "Camión destacado y palés transbordados en DIN.");
            Minutes(1);
            CheckDepots(model, "panel, paso 8");
            StringAssert.Contains("1 TTE", row.GarrisonText);
            Assert.AreEqual(Unit("TTE-01").TankLiters, row.KeepLiters, 1e-9, "Reserva: el depósito completo de la guarnición.");
            Assert.IsTrue(row.Alert, "Guarnición sin gasóleo en el depósito.");
            StringAssert.Contains("SIN GASÓLEO PARA LA GUARNICIÓN", row.AlertText);
            Assert.IsTrue(DepotModel.DashboardAlert(_game));
            StringAssert.Contains("DIN SIN GASÓLEO", DepotModel.DashboardText(_game));
            Assert.IsTrue(row.CanWithdraw(StationKind.Cargo), row.WithdrawBlock(StationKind.Cargo));
            Assert.IsTrue(row.Outposts[0].CanPallets, row.Outposts[0].PalletBlock);
            StringAssert.Contains("SIN CISTERNAS LISTAS EN DIN", row.Outposts[0].FuelBlock);
            StringAssert.StartsWith("DEPÓSITO DEL PUESTO: ", row.Outposts[0].StockText);
            StringAssert.Contains("RIESGO DE CONTACTO", row.Outposts[0].RiskText);

            QuickConvoyCommand local = DepotModel.DispatchPallets(_game, row, row.Outposts[0]);
            _game.Step(1);
            Assert.AreEqual(ConvoyOrderResult.Done, local.Result, local.Detail);
            Convoy c = _convoys.Find(local.Number);
            Assert.AreEqual(Din, c.Origin.Id);
            CollectionAssert.AreEqual(new[] { Unit("TTE-01").Serial }, c.Serials);
            CheckDepots(model, "panel, paso 9");
            StringAssert.Contains("EXPEDIDO", row.RecordText);
            StringAssert.Contains("1 VEHÍCULO DESTACADO", model.StatusText);
            StringAssert.StartsWith("EN CAMPAÑA: 1 OBRA TERMINADA", model.SummaryText);
        }

        [Test]
        public void SaveLoad_PreservesWorksStockGarrisonAndDepotConvoys()
        {
            ForwardDepot din = BuildNorth();
            SetStock(ItemKeys.Scrap, 900);
            SetStock(ItemKeys.SpareParts, 70);
            Assert.AreEqual(DepotOrderResult.Done, Run(new BuildDepotCommand("dep.east")).Result);
            Station(Unit("TTE-01"));
            SetStock(din.Stock, Plt, 6);
            SetStock(din.Stock, ItemKeys.Fuel, 900);
            Until(() => Unit("TTE-01").Ready, 60, "TTE-01 listo en DIN.");
            QuickConvoyCommand local = Run(new QuickConvoyCommand(Pn, ConvoyKind.Pallets, 0, Din));
            Assert.AreEqual(ConvoyOrderResult.Done, local.Result);
            SetStock(Plt, 2);
            QuickConvoyCommand trunk = Run(new QuickConvoyCommand(Din, ConvoyKind.Pallets));
            Assert.AreEqual(ConvoyOrderResult.Done, trunk.Result, trunk.Detail);
            CollectionAssert.AreEqual(new[] { Unit("LIG-01").Serial }, _convoys.Find(trunk.Number).Serials);
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new StationUnitCommand(Din, StationKind.Cargo, Unit("LIG-02").Serial)).Result);
            Minutes(20);

            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                DepotState depots = load.Game.Context.Services.Get<DepotState>();
                ConvoyState convoys = load.Game.Context.Services.Get<ConvoyState>();
                FleetState fleet = load.Game.Context.Services.Get<FleetState>();
                Assert.AreEqual(DepotStatus.Operational, depots.Find(Din).Status);
                Assert.AreEqual(DepotStatus.Building, depots.Find("dep.east").Status);
                Assert.AreEqual(_depots.Find("dep.east").Remaining, depots.Find("dep.east").Remaining, 1e-9);
                Assert.AreEqual(din.Stock.Get(Item(ItemKeys.Fuel)), depots.Find(Din).Stock.Get(Item(ItemKeys.Fuel)), 1e-9);
                Assert.AreEqual(din.ShippedKg, depots.Find(Din).ShippedKg, 1e-9);
                Assert.AreSame(depots.Find(Din).Node, fleet.Find("TTE-01").Home);
                Assert.IsNull(fleet.Find("LIG-01").Home);
                Convoy c = convoys.Find(local.Number);
                Assert.AreEqual(Din, c.Origin.Id);
                Assert.AreEqual("node.outpost_pn", c.Target.Id);
                Convoy t = convoys.Find(trunk.Number);
                Assert.IsTrue(t.Transfer);
                Assert.IsTrue(convoys.Convoys.Any(x => x.Relocate && x.Target.Id == Din));
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(1);
                load.Game.Step(_tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
            }
            finally
            {
                load.Game?.Dispose();
            }
        }
    

        // ---------------------------------------------------------------- 0.0.96: el panel de convoyes compuesto en un búfer

        private int _checks;
        private int _kept;
        private int _changed;
        private Dictionary<string, string> _last;
        private readonly HashSet<string> _seen = new HashSet<string>();
        // 0.0.96: las filas que ha mostrado el panel, cuántos convoyes a la vez como mucho y qué artículos en el manifiesto.
        private readonly HashSet<object> _convoyRows = new HashSet<object>();
        private readonly HashSet<object> _manifestRows = new HashSet<object>();
        private readonly HashSet<string> _manifestItems = new HashSet<string>();
        private int _mostConvoys;

        /// <summary>Lo que el panel tiene que llegar a escribir a lo largo del recorrido.</summary>
        private static readonly string[] Marks =
        {
            "SIN VEHÍCULOS DE ESCOLTA", "ESCOLTAS LISTAS: ESC-01 (", "SIN ESCOLTAS LISTAS (1 EN PLANTILLA, 1 EN SERVICIO", "COMBATES DE ESCOLTA: ",
            "POLÍTICA DE ESCOLTA: SIEMPRE, 1 ESCOLTA POR CONVOY", "POLÍTICA DE ESCOLTA: NUNCA", "POLÍTICA DE ESCOLTA: CON RIESGO ALTO",
            " · PRÓXIMO CONVOY: 1 PALÉ EN ", " PALÉS EN ", " · PRÓXIMA CISTERNA: ", "EN MUELLE: 1 PALÉ",
            "CARGANDO EN EL MUELLE · SALIDA EN ", "CARGANDO EN DIN · SALIDA EN ", "EN RUTA A ", "REGRESO A ", "DESCARGANDO EN ", "TRANSBORDO EN DIN",
            "RELEVO DE UNIDADES EN DIN", "DETENIDO EN ", ": VÍA CORTADA", "CONTACTO EN ", "AVERÍA EN ", " · A REMOLQUE", "RETENIDO EN ", ": SIN RUTA HASTA ",
            " · TRASLADO A DIN", " · REPLIEGUE A BC", "DIN › ", "ESCOLTA: ESC-01 ", "SIN ESCOLTA · RIESGO RESTANTE ", " · SALE CON ESCOLTA", " · SIN ESCOLTA LISTA",
            "INCIDENCIAS EN RUTA: ", "SIN INCIDENCIAS EN RUTA", "ESCOLTA SIN MUNICIÓN: ESC-01 0/8 CAJAS", " EMBOSCADA", " AVERÍA", " LOTES DE REPUESTOS EN REPARACIONES", " CONVOY EN CAMINO",
            "MANIFIESTO EN BLANCO", "CABE EN ", "LA CARGA NO CABE EN LA FLOTA LISTA: ", "SIN VEHÍCULOS DE CARGA LISTOS", "FALTAN ", " EN BASE CENTRAL",
            " L A GRANEL · ", " POS · ", " · TARA ", "CISTERNA O ", " LOTES DE REPUESTOS", " DESDE EL DESPACHO", "SIN RUTA TERRESTRE DESDE BASE CENTRAL",
        };

        private void Factor(string stat, double factor) =>
            _game.Context.Modifiers.SetSource("test." + stat, new[] { new StatModifier(stat, ModifierKind.Multiply, factor) });

        /// <summary>
        /// Refresca el panel y lo compara con uno recién creado y con lo que escribía antes de componer en el búfer; lo que
        /// dice lo mismo que en el refresco anterior tiene que ser la misma cadena.
        /// </summary>
        private void Check(ConvoyModel model, string where)
        {
            model.Refresh(_game);
            var fresh = new ConvoyModel();
            fresh.Refresh(_game);
            Dictionary<string, string> now = PanelTexts.Of(model);
            // Los itinerarios de los puestos se guardan mientras no cambia la red (desde la 0.0.28): ni su hora de marcha ni el
            // camino elegido siguen al tiempo, a la noche o al tráfico, así que un panel recién creado puede escribir otra marcha
            // y otro riesgo. Esos los compara el oráculo, que guarda los itinerarios igual.
            Dictionary<string, string> expected = PanelTexts.Of(fresh);
            foreach (string key in expected.Keys.Where(k => k.EndsWith(".RouteText", StringComparison.Ordinal) || k.EndsWith(".RiskText", StringComparison.Ordinal)).ToList())
            {
                expected[key] = now[key];
            }

            PanelTexts.AreEqual(expected, now, where + " (recién creado) ");
            AsBefore(model, where);
            // Lo que conserva cada fila del manifiesto se mira por su artículo y lo de cada convoy por su número (0.0.96): así
            // también se ve que no recomponen al desplazarse cuando sale otro de la lista.
            Dictionary<string, string> owned = ByOwner(model, now);
            PanelTexts.Kept(_last, owned, where + " ", ref _kept, ref _changed);
            _last = owned;
            _checks++;
            _mostConvoys = Math.Max(_mostConvoys, model.Convoys.Count);
            foreach (ConvoyRow row in model.Convoys) _convoyRows.Add(row);
            foreach (ManifestRow row in model.Manifest)
            {
                _manifestRows.Add(row);
                _manifestItems.Add(row.Item);
            }

            foreach (string text in now.Values)
            {
                for (int i = 0; i < Marks.Length; i++)
                {
                    if (text.IndexOf(Marks[i], StringComparison.Ordinal) >= 0) _seen.Add(Marks[i]);
                }
            }
        }

        /// <summary>Los textos del panel con cada fila del manifiesto por su artículo y cada convoy por su número, no por su puesto.</summary>
        private static Dictionary<string, string> ByOwner(ConvoyModel model, Dictionary<string, string> texts)
        {
            var owned = new Dictionary<string, string>();
            foreach (KeyValuePair<string, string> kv in texts)
            {
                string key = Owner(kv.Key, ".Manifest[", i => model.Manifest[i].Item) ?? Owner(kv.Key, ".Convoys[", i => "#" + model.Convoys[i].Number) ?? kv.Key;
                owned.Add(key, kv.Value);
            }

            return owned;
        }

        private static string Owner(string key, string list, Func<int, string> owner)
        {
            if (!key.StartsWith(list, StringComparison.Ordinal)) return null;
            int close = key.IndexOf(']', list.Length);
            int index = int.Parse(key.Substring(list.Length, close - list.Length), CultureInfo.InvariantCulture);
            return list.Substring(0, list.Length - 1) + "<" + owner(index) + ">" + key.Substring(close + 1);
        }

        private void Watch(ConvoyModel model, int minutes, string where, Func<bool> until = null)
        {
            for (int i = 0; i < minutes; i++)
            {
                if (until != null && until()) return;
                Minutes(1);
                Check(model, where + " +" + (i + 1) + " MIN");
            }

            if (until != null) Assert.IsTrue(until(), where);
        }

        private RoutePlan[] _plansBefore;
        private int _plansRevision = -1;
        private RouteCriterion _plansCriterion;

        private static string F0(double v) => Math.Max(0, v).ToString("0", CultureInfo.InvariantCulture);

        private static string Callsigns(FleetState fleet, List<int> serials) =>
            string.Join(", ", serials.Select(s => fleet.Unit(s) != null ? fleet.Unit(s).Callsign : "#" + s));

        /// <summary>Los textos del panel como los concatenaba la 0.0.96 antes de componerlos en el búfer.</summary>
        private void AsBefore(ConvoyModel m, string where)
        {
            RouteNetworkState network = _game.Context.Services.Get<RouteNetworkState>();
            ConvoyState state = _convoys;
            FleetState fleet = _fleet;
            Stockpile stock = _eco.Base;
            DockState dock;
            _game.Context.Services.TryGet(out dock);
            GameCatalog catalog = state.Catalog;
            ItemCatalog items = catalog.Items;
            double keep = ConvoyModel.ReserveOf(_game);
            var serials = new List<int>();
            var cargo = new List<ConvoyLoad>();
            int pallets = ConvoyPlanner.ComposePallets(catalog, fleet, stock, dock, state.PalletsPerConvoy, serials, cargo);
            string palletPreview = pallets > 0 ? pallets + (pallets == 1 ? " PALÉ EN " : " PALÉS EN ") + Callsigns(fleet, serials) : string.Empty;
            double load = fleet.HasFuelItem ? stock.View(fleet.FuelItem, ConvoyPlanner.TankerLoad, keep, state.LitersPerTanker) : 0;
            double liters = fleet.HasFuelItem ? ConvoyPlanner.ComposeFuel(fleet, load, fleet.FuelItem, state.LitersPerTanker, serials, cargo) : 0;
            double spare = fleet.HasFuelItem ? TextComposer.PrintedWhole(Math.Max(0, stock.Get(fleet.FuelItem) - keep)) : 0;
            string fuelPreview = liters > 0 ? FleetSystem.L(liters) + " L EN " + Callsigns(fleet, serials) : string.Empty;
            int stocked = 0;
            if (dock != null)
            {
                for (int r = 0; r < dock.Rules.Count; r++) stocked += (int)Math.Floor(stock.Get(dock.Rules[r].Pallet) + 1e-9);
            }

            Assert.AreEqual("ORDEN RÁPIDA: " + state.PalletsPerConvoy + " PALÉS POR CONVOY · " + FleetSystem.L(state.LitersPerTanker) + " L POR CISTERNA", m.LoadText, where);
            Assert.AreEqual("EN MUELLE: " + stocked + (stocked == 1 ? " PALÉ" : " PALÉS") + (palletPreview.Length > 0 ? " · PRÓXIMO CONVOY: " + palletPreview : string.Empty),
                m.StockText, where);
            Assert.AreEqual(fleet.HasFuelItem
                ? "GASÓLEO PARA CISTERNAS: " + FleetSystem.L(spare) + " L (RESERVA DEL PARQUE " + FleetSystem.L(keep) + " L)"
                  + (fuelPreview.Length > 0 ? " · PRÓXIMA CISTERNA: " + fuelPreview : string.Empty)
                : string.Empty, m.FuelText, where);

            int moving = state.Count(ConvoyPhase.Outbound) + state.Count(ConvoyPhase.Return);
            int halted = state.HaltedCount;
            Assert.AreEqual("CENTRO DE CONVOYES: " + state.Convoys.Count + "/" + ConvoyState.MaxConvoys + " EN SERVICIO · " + state.Count(ConvoyPhase.Loading)
                + " CARGANDO · " + moving + " EN RUTA · " + state.Count(ConvoyPhase.Unloading) + " DESCARGANDO" + (halted > 0 ? " · " + halted + " DETENIDOS" : string.Empty),
                m.StatusText, where);
            Assert.AreEqual("EN CAMPAÑA: " + state.TotalDispatched + " DESPACHADOS · " + state.TotalCompleted + " DE REGRESO · " + F0(state.TotalBoxes)
                + " CAJAS, " + F0(state.TotalLiters) + " L Y " + F0(state.TotalParts) + " LOTES DE REPUESTOS ENTREGADOS (" + FleetSystem.Tonnes(state.TotalKg) + ") · "
                + F0(state.TotalKm) + " KM · " + F0(state.TotalFuel) + " L CONSUMIDOS EN RUTA", m.SummaryText, where);
            Assert.AreEqual(ConvoyModel.IncidentsOf(state), m.IncidentText, where);

            // Escoltas.
            double fire = Math.Max(0, _game.Context.Modifiers.Factor(StatKeys.EscortFirepower));
            List<FleetUnit> ready = ConvoyHazards.ReadyEscorts(fleet, 0, fire);
            bool escortReady = ready.Count > 0;
            Assert.AreEqual("POLÍTICA DE ESCOLTA: " + ConvoySystem.PolicyText(state.EscortPolicy, state.EscortsPerConvoy), m.PolicyText, where);
            string escortText;
            if (ready.Count > 0)
            {
                double power = ready.Sum(u => ConvoyHazards.UnitFirepower(u, 1, fire));
                escortText = "ESCOLTAS LISTAS: " + string.Join(", ", ready.Select(u => u.Callsign + " (" + ConvoyModel.AmmoOf(u) + ")"))
                    + " · POTENCIA DE FUEGO " + power.ToString("0.0", CultureInfo.InvariantCulture);
            }
            else
            {
                int owned = fleet.Units.Count(u => u.Definition.EscortOnly);
                int busy = fleet.Units.Count(u => u.Definition.EscortOnly && u.Status == FleetUnitStatus.Assigned);
                int dry = fleet.Units.Count(u => u.Definition.EscortOnly && u.Status != FleetUnitStatus.Assigned && u.AmmoFraction + 1e-9 < FleetState.ReadyAmmoFraction);
                string why = (busy > 0 ? ", " + busy + " EN SERVICIO" : string.Empty) + (dry > 0 ? ", " + dry + " SIN DOTACIÓN DE MUNICIÓN" : string.Empty);
                escortText = owned == 0
                    ? "SIN VEHÍCULOS DE ESCOLTA: LOS CONVOYES SALEN SIN ESCOLTA Y PIERDEN CARGA SI SON EMBOSCADOS"
                    : "SIN ESCOLTAS LISTAS (" + owned + " EN PLANTILLA" + why + "): LOS CONVOYES SALEN SIN ESCOLTA";
            }

            Assert.AreEqual(escortText, m.EscortText, where);
            int fights = state.TotalRepelled + state.TotalContained;
            Assert.AreEqual(fights == 0 && state.TotalEscortBoxes <= 1e-9
                ? string.Empty
                : "COMBATES DE ESCOLTA: " + fights + (fights == 1 ? " EMBOSCADA" : " EMBOSCADAS") + " · " + state.TotalRepelled
                  + (state.TotalRepelled == 1 ? " RECHAZADA" : " RECHAZADAS") + " · " + state.TotalContained + (state.TotalContained == 1 ? " CONTENIDA" : " CONTENIDAS")
                  + " · " + F0(state.TotalEscortBoxes) + (Math.Round(state.TotalEscortBoxes) == 1 ? " CAJA DE MUNICIÓN GASTADA" : " CAJAS DE MUNICIÓN GASTADAS"),
                m.EscortRecordText, where);

            // Filas del manifiesto.
            int n = 0;
            string shortText = string.Empty;
            foreach (CargoDefinition rule in catalog.Cargo)
            {
                for (int i = 0; i < items.DisplayOrder.Count; i++)
                {
                    ItemId id = items.DisplayOrder[i];
                    if (catalog.CargoOf(id) != rule) continue;
                    double amount = state.ManifestAmount(id);
                    double have = stock.Get(id);
                    if (amount <= 0 && have < 1) continue;
                    bool lacking = amount > have + 1e-9;
                    double whole = lacking && shortText.Length > 0 ? Stockpile.Whole(have, 0, 0) : Math.Floor(have + 1e-9);
                    Assert.Less(n, m.Manifest.Count, where);
                    ManifestRow row = m.Manifest[n++];
                    ItemDefinition def = items[id];
                    Assert.AreEqual(def.Id, row.Item, where);
                    Assert.AreEqual(lacking, row.Short, where);
                    Assert.AreEqual("EN BASE: " + F0(whole), row.StockText, where);
                    Assert.AreEqual(rule.Name + " · " + (rule.Liquid ? "CISTERNA O " : string.Empty) + F0(rule.PerPosition) + " POR POSICIÓN"
                        + (rule.TareKgPerUnit > 0 ? " · TARA " + rule.TareKgPerUnit.ToString("0.##", CultureInfo.InvariantCulture) + " KG/U" : string.Empty), row.PackingText, where);
                    Assert.AreEqual(amount > 0
                        ? ConvoyPlanner.AmountText(catalog, id, amount) + " · " + FleetSystem.Tonnes(amount * (def.UnitMassKg + rule.TareKgPerUnit)) + " · " + rule.PositionsFor(amount) + " POS"
                        : "—", row.AmountText, where);
                    if (lacking && shortText.Length == 0) shortText = "FALTAN " + ConvoyPlanner.AmountText(catalog, id, amount - have);
                }
            }

            Assert.AreEqual(n, m.Manifest.Count, where);

            // Composición del manifiesto.
            if (state.Manifest.Count == 0)
            {
                Assert.AreEqual("MANIFIESTO EN BLANCO: AÑADA CARGA CON LOS BOTONES DE CADA ARTÍCULO", m.ManifestText, where);
                Assert.AreEqual(string.Empty, m.ManifestFitText, where);
                Assert.AreEqual(0, m.ManifestUnits.Count, where);
            }
            else
            {
                var units = new List<FleetUnit>();
                LoadPlan plan = ConvoyPlanner.ComposeManifest(catalog, fleet, state.Manifest, units);
                double kg = 0;
                int positions = 0;
                foreach (ConvoyLoad line in state.Manifest)
                {
                    CargoDefinition rule = catalog.CargoOf(line.Item);
                    if (rule == null) continue;
                    kg += line.Amount * (items[line.Item].UnitMassKg + rule.TareKgPerUnit);
                    positions += rule.PositionsFor(line.Amount);
                }

                Assert.AreEqual("MANIFIESTO: " + state.Manifest.Count + (state.Manifest.Count == 1 ? " LÍNEA · " : " LÍNEAS · ") + FleetSystem.Tonnes(kg) + " · "
                    + positions + " POSICIONES EMBALADO"
                    + (plan != null && plan.Fits ? " · CARGA EN " + FleetSystem.Hours(Math.Max(ConvoyState.MinHandlingMinutes, plan.HandlingMinutes)) : string.Empty), m.ManifestText, where);
                string fit;
                if (plan == null)
                {
                    fit = "SIN VEHÍCULOS DE CARGA LISTOS";
                }
                else if (!plan.Fits)
                {
                    fit = "LA CARGA NO CABE EN LA FLOTA LISTA: " + ConvoyPlanner.ShortfallText(catalog, plan, state.Manifest);
                }
                else
                {
                    FleetUnit guard = ConvoyHazards.Escort(fleet, units.Select(u => u.Serial).ToArray());
                    fit = "CABE EN " + units.Count + (units.Count == 1 ? " VEHÍCULO LISTO: " : " VEHÍCULOS LISTOS: ") + string.Join(", ", units.Select(u => u.Callsign))
                        + (guard != null ? " · ESCOLTA: " + guard.Callsign : state.EscortPolicy != EscortPolicy.Never && escortReady ? " · ESCOLTA SEGÚN POLÍTICA" : " · SIN ESCOLTA")
                        + (shortText.Length > 0 ? " · " + shortText + " EN BASE CENTRAL" : string.Empty);
                }

                Assert.AreEqual(fit, m.ManifestFitText, where);
                int shown = plan == null ? 0 : Math.Min(units.Count, plan.Units);
                Assert.AreEqual(shown, m.ManifestUnits.Count, where);
                for (int u = 0; u < shown; u++)
                {
                    VehicleDefinition def = units[u].Definition;
                    ManifestUnitRow row = m.ManifestUnits[u];
                    var loads = new List<string>();
                    for (int c = 0; c < state.Manifest.Count; c++)
                    {
                        double a = plan.AmountOn(u, c);
                        if (a > 1e-9) loads.Add(ConvoyPlanner.AmountText(catalog, state.Manifest[c].Item, a));
                    }

                    Assert.AreEqual(units[u].Callsign + " · " + def.Name, row.Title, where);
                    Assert.AreEqual(loads.Count > 0 ? string.Join(" · ", loads) : "SIN CARGA", row.LoadText, where);
                    Assert.AreEqual(ConvoyPlanner.CarriesBulk(def), row.Tanker, where);
                    Assert.AreEqual(ConvoyPlanner.CarriesBulk(def)
                        ? FleetSystem.L(plan.LitersOn[u]) + " / " + FleetSystem.L(def.PayloadKg) + " L A GRANEL · " + FleetSystem.Hours(plan.HandlingOn[u])
                        : FleetSystem.Tonnes(plan.LoadKg[u]) + " / " + FleetSystem.Tonnes(def.PayloadKg) + " · " + plan.PositionsOn[u] + "/" + def.CargoSlots + " POS · "
                          + FleetSystem.Hours(plan.HandlingOn[u]), row.FillText, where);
                }
            }

            // Puestos.
            double speed = RouteNetworkSystem.ReferenceSpeed(network);
            string phase = network.Phase.ToLabel();
            if (_plansBefore == null || _plansRevision != network.Revision || _plansCriterion != network.Criterion)
            {
                _plansBefore = new RoutePlan[catalog.Sectors.Count];
                _plansRevision = network.Revision;
                _plansCriterion = network.Criterion;
                for (int s = 0; s < catalog.Sectors.Count; s++)
                {
                    RouteNodeDefinition outpost = catalog.OutpostOf(catalog.Sectors[s]);
                    _plansBefore[s] = outpost != null && network.HasNetwork ? RoutePlanner.Plan(network, network.Base, outpost, speed) : null;
                }
            }

            RoutePlan[] plans = _plansBefore;
            Assert.AreEqual(catalog.Sectors.Count, m.Sectors.Count, where);
            for (int s = 0; s < catalog.Sectors.Count; s++)
            {
                SectorDefinition sector = catalog.Sectors[s];
                RoutePlan plan = plans[s];
                ConvoySectorRow row = m.Sectors[s];
                bool reachable = plan != null && plan.Reachable;
                Assert.AreEqual(sector.Callsign + " · " + sector.Name, row.Name, where);
                Assert.AreEqual(reachable
                    ? plan.Path + " · " + F0(plan.DistanceKm) + " KM · " + FleetSystem.Hours(plan.Hours * 60) + " DE MARCHA"
                    : "SIN RUTA TERRESTRE DESDE BASE CENTRAL", row.RouteText, where);
                Stockpile depot = state.Depot(sector);
                double boxes = depot != null && dock != null ? dock.Rules.Sum(r => depot.Get(r.Box)) : 0;
                ItemId parts;
                int coming = state.Convoys.Count(c => c.Sector == sector && (c.Phase == ConvoyPhase.Loading || c.Phase == ConvoyPhase.Outbound || c.Phase == ConvoyPhase.Unloading));
                Assert.AreEqual("DEPÓSITO: " + F0(boxes) + " CAJAS"
                    + (depot != null && fleet.HasFuelItem ? " · " + FleetSystem.L(depot.Get(fleet.FuelItem)) + " L" : string.Empty)
                    + (depot != null && items.TryGet(ItemKeys.SpareParts, out parts) && depot.Get(parts) >= 1 ? " · " + F0(depot.Get(parts)) + " LOTES DE REPUESTOS" : string.Empty)
                    + (coming > 0 ? " · " + coming + (coming == 1 ? " CONVOY EN CAMINO" : " CONVOYES EN CAMINO") : string.Empty), row.DepotText, where);
                if (!reachable)
                {
                    Assert.AreEqual(string.Empty, row.RiskText, where);
                    continue;
                }

                double risk = ConvoyHazards.RoundTrip(ConvoyHazards.PathRisk(network, plan.Legs));
                bool auto = ConvoyModel.PolicyApplies(state.EscortPolicy, risk);
                string escort = auto ? (escortReady ? " · SALE CON ESCOLTA" : " · SIN ESCOLTA LISTA") : ConvoyHazards.HighRiskTrip(risk) ? " · ESCOLTA RECOMENDADA" : string.Empty;
                Assert.AreEqual("RIESGO DE CONTACTO " + RouteNetworkSystem.Percent(risk) + " IDA Y VUELTA · " + phase + escort, row.RiskText, where);
            }

            // Convoyes en marcha.
            Assert.AreEqual(state.Convoys.Count, m.Convoys.Count, where);
            for (int i = 0; i < state.Convoys.Count; i++)
            {
                Convoy c = state.Convoys[i];
                ConvoyRow row = m.Convoys[i];
                Assert.AreEqual(ConvoyModel.TitleOf(c), row.Title, where);
                Assert.AreEqual(ConvoyModel.PhaseOf(network, c), row.PhaseText, where);
                Assert.AreEqual(ConvoySystem.UnitsText(fleet, c) + " · " + ConvoySystem.CargoText(catalog, c), row.LoadText, where);
                Assert.AreEqual(F0(c.Km) + " KM · " + FleetSystem.L(c.Fuel) + " L · " + FleetSystem.Hours(state.Minute - c.Dispatched) + " DESDE EL DESPACHO", row.RecordText, where);
                Assert.AreEqual(ConvoySystem.IncidentsText(c), row.IncidentText, where);
                FleetUnit escort = ConvoyHazards.Escort(fleet, c.Serials);
                string guards = string.Join(", ", c.Serials.Select(fleet.Unit).Where(u => u != null && u.Definition.Escort != null).Select(u => u.Callsign + " " + ConvoyModel.AmmoOf(u)));
                Assert.AreEqual((escort != null ? "ESCOLTA: " + guards : guards.Length > 0 ? "ESCOLTA SIN MUNICIÓN: " + guards : "SIN ESCOLTA")
                    + " · RIESGO RESTANTE " + RouteNetworkSystem.Percent(RemainingBefore(state, network, c, plans)), row.RiskText, where);
            }
        }

        /// <summary>El riesgo que le queda a un convoy, como lo calculaba el panel antes de leer la vuelta sin componerla.</summary>
        private static double RemainingBefore(ConvoyState state, RouteNetworkState network, Convoy c, RoutePlan[] plans)
        {
            RoutePlan plan;
            if (c.Relocate) plan = null;
            else if (c.Origin.Kind == RouteNodeKind.Base && c.Sector != null) plan = plans[state.Catalog.Sectors.IndexOf(c.Sector.Id)];
            else plan = RoutePlanner.Plan(network, c.Target, c.Origin, c.SpeedKmh);
            double back = plan != null && plan.Reachable ? ConvoyHazards.PathRisk(network, plan.Legs) : 0;
            if (c.Phase == ConvoyPhase.Loading) return c.Relocate ? ConvoyHazards.PathRisk(network, c.Path) : ConvoyHazards.RoundTrip(back);
            if (c.Phase == ConvoyPhase.Unloading) return back;
            double clear = 1;
            if (c.Leg != null && c.Leg.Definition.DistanceKm > 0)
            {
                double left = Math.Max(0, c.Leg.Definition.DistanceKm - c.LegKm);
                clear *= 1 - ConvoyHazards.ContactChance(network.Risk(c.Leg), c.Leg.Definition.DistanceKm, left);
            }

            for (int i = 0; i < c.Path.Count; i++) clear *= 1 - network.Risk(c.Path[i]);
            if (c.Phase == ConvoyPhase.Outbound) clear *= 1 - back;
            return Math.Max(0, Math.Min(1, 1 - clear));
        }

        [Test]
        public void TheConvoyPanelWritesAsBeforeAndKeepsWhatItSays()
        {
            TestGames.NoUpkeep(_game);
            var model = new ConvoyModel();
            Form();
            Check(model, "formado");

            // Escolta, cisterna y depósito avanzado norte a la vez.
            Grant("unl.fleet.escort");
            Grant("unl.lines.diesel");
            Grant(DepotState.Unlock);
            SetStock(ItemKeys.Scrap, 9000);
            SetStock(ItemKeys.Brass, 60);
            SetStock(ItemKeys.SpareParts, 200);
            SetStock(Box, 20);
            SetStock(ItemKeys.Fuel, 6000);
            Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.escort")).Result);
            Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.tanker")).Result);
            Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.tanker")).Result);
            Assert.AreEqual(DepotOrderResult.Done, Run(new BuildDepotCommand("dep.north")).Result);
            for (int h = 0; h < 60 && !(North.Operational && _fleet.Units.Count(u => u.Definition.Id == "veh.tanker" && u.Ready) == 2 && Unit("ESC-01") != null && Unit("ESC-01").Ready); h++)
            {
                Minutes(59);
                Check(model, "obras, hora " + h);
            }

            Assert.IsTrue(North.Operational);
            FleetUnit esc = Unit("ESC-01");
            Assert.IsNotNull(esc);
            Watch(model, 120, "escolta lista", () => esc.Ready && esc.Ammo >= esc.Loadout);
            Assert.AreEqual(2, _fleet.Units.Count(u => u.Definition.Id == "veh.tanker"));
            Watch(model, 60, "cisternas listas", () => _fleet.Units.Where(u => u.Definition.Id == "veh.tanker").All(u => u.Ready));

            // Muelle: uno y tres palés, y el gasóleo de la próxima cisterna.
            SetStock(Plt, 1);
            Check(model, "un palé");
            SetStock(Plt, 3);
            SetStock(ItemKeys.Fuel, 6000.4);
            Check(model, "tres palés");

            // Manifiesto: dos líneas que faltan (la primera dice cuánto) y una de gasóleo que va en la cisterna.
            SetStock(ItemKeys.SpareParts, 10);
            SetStock(Box, 0);
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetManifestLineCommand(ItemKeys.SpareParts, 15)).Result);
            Check(model, "repuestos de más");
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetManifestLineCommand(Box, 30)).Result);
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetManifestLineCommand(ItemKeys.Fuel, 1500)).Result);
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetManifestLineCommand(Plt, 2)).Result);
            Check(model, "manifiesto corto");
            SetStock(ItemKeys.SpareParts, 15.6);
            SetStock(Box, 30);
            Check(model, "manifiesto completo");
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetManifestLineCommand(Box, ConvoyState.MaxManifestAmount)).Result);
            SetStock(Box, ConvoyState.MaxManifestAmount);
            Check(model, "manifiesto que no cabe");
            // Sin caber, el plan lleva toda la flota lista: el gasóleo cabe en la primera cisterna y la segunda va sin carga.
            Assert.IsTrue(model.ManifestUnits.Any(u => u.LoadText == "SIN CARGA") && model.ManifestUnits.Any(u => u.LoadText != "SIN CARGA"),
                string.Join(" | ", model.ManifestUnits.Select(u => u.Title + ": " + u.LoadText)));
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetManifestLineCommand(Box, 30)).Result);
            Check(model, "manifiesto que cabe");


            // Política: nunca, siempre y de vuelta a riesgo alto.
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetEscortPolicyCommand(EscortPolicy.Never, 1)).Result);
            Check(model, "política nunca");
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetEscortPolicyCommand(EscortPolicy.Always, 1)).Result);
            Check(model, "política siempre");

            // Convoy de palés escoltado a PN con contactos y averías, y cisterna a PN sin escolta.
            Factor(StatKeys.LogisticsRisk, 1000);
            Factor(StatKeys.LogisticsBreakdown, 0);
            QuickConvoyCommand pallets = Run(new QuickConvoyCommand(Pn, ConvoyKind.Pallets));
            Assert.AreEqual(ConvoyOrderResult.Done, pallets.Result, pallets.Detail);
            Assert.AreEqual(1, pallets.AddedEscorts);
            Check(model, "palés despachados");
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetEscortPolicyCommand(EscortPolicy.HighRisk, 1)).Result);
            QuickConvoyCommand fuel = Run(new QuickConvoyCommand(Pn, ConvoyKind.Fuel));
            Assert.AreEqual(ConvoyOrderResult.Done, fuel.Result, fuel.Detail);
            Convoy p = _convoys.Find(pallets.Number);
            Convoy f = _convoys.Find(fuel.Number);
            Watch(model, 2000, "contactos", () => p.Ambushes > 0 && f.Ambushes > 0);

            // La escolta del convoy de palés, la última de sus unidades, gasta en ruta toda su dotación.
            FleetUnit guard = _fleet.Unit(p.Serials[p.Serials.Length - 1]);
            Assert.IsNotNull(guard.Definition.Escort, "La escolta va la última.");
            Watch(model, 3000, "escolta sin munición", () => guard.Ammo <= 1e-9 && _convoys.Find(p.Number) != null && p.Phase != ConvoyPhase.Unloading);
            Factor(StatKeys.LogisticsRisk, 0);
            Watch(model, 60, "reagrupados", () => p.Halt != ConvoyHalt.Contact && f.Halt != ConvoyHalt.Contact);

            // Averías: un convoy con repuestos los gasta en sus reparaciones, y alguno va a remolque.
            Factor(StatKeys.LogisticsBreakdown, 1000);
            FleetUnit spare = _fleet.Units.First(u => u.Ready && !u.Definition.EscortOnly && u.Definition.Cargo == CargoRestriction.General);
            SetStock(Plt, 1);
            SetStock(ItemKeys.SpareParts, 50);
            DispatchConvoyCommand parts = Run(new DispatchConvoyCommand(Pn, new[] { spare.Serial }, new[] { (Plt, 1.0), (ItemKeys.SpareParts, 10.0) }));
            Assert.AreEqual(ConvoyOrderResult.Done, parts.Result, parts.Detail);
            Convoy r = _convoys.Find(parts.Number);
            bool towed = false;
            Watch(model, 1500, "averías y remolque", () =>
            {
                towed |= p.Towing || f.Towing || r.Towing;
                return towed && r.PartsUsed > 0;
            });
            Factor(StatKeys.LogisticsBreakdown, 0);

            // Una vía cortada delante de uno que va en marcha.
            Convoy[] out_ = { p, f, r };
            bool Moving(Convoy c) => _convoys.Find(c.Number) != null && c.Leg != null && c.Halt == ConvoyHalt.None && c.LegKm > 0.2;
            Watch(model, 600, "en marcha por un tramo", () => out_.Any(Moving));
            Convoy cut = out_.First(Moving);
            Assert.IsTrue(RouteIncidents.Block(_game.Context, _game.Context.Services.Get<RouteNetworkState>(), cut.Leg, 20, 1));
            Watch(model, 5, "vía cortada");
            Watch(model, 600, "despejada", () => cut.Halt != ConvoyHalt.LegBlocked);
            Assert.AreEqual(r.Label + " REPARADO EN RUTA: REANUDA LA MARCHA DESDE DIN CON UNIDADES A REMOLQUE.",
                Latest(" REPARADO EN RUTA: REANUDA LA MARCHA DESDE ").Message, "Reparado al llegar a un nudo, reanuda desde su indicativo.");

            int pn = pallets.Number, fn = fuel.Number, rn = parts.Number;
            Watch(model, 3000, "de regreso", () => _convoys.Find(pn) == null && _convoys.Find(fn) == null && _convoys.Find(rn) == null);

            // Tronco a DIN, traslado de TTE-01 y convoy corto de DIN a PN.
            Watch(model, 240, "flota lista", () => Unit("TTE-01").Ready && esc.Ready);
            SetStock(Plt, 6);
            QuickConvoyCommand trunk = Run(new QuickConvoyCommand(Din, ConvoyKind.Pallets));
            Assert.AreEqual(ConvoyOrderResult.Done, trunk.Result, trunk.Detail);
            int tn = trunk.Number;
            Watch(model, 600, "tronco", () => _convoys.Find(tn) == null);
            Watch(model, 240, "camión listo", () => Unit("TTE-01").Ready);
            StationUnitCommand station = Run(new StationUnitCommand(Din, StationKind.Cargo, Unit("TTE-01").Serial));
            Assert.AreEqual(ConvoyOrderResult.Done, station.Result, station.Detail);
            int sn = station.Number;
            Watch(model, 240, "traslado", () => _convoys.Find(sn) == null);
            SetStock(North.Stock, Plt, 4);
            Watch(model, 120, "repuesto en DIN", () => Unit("TTE-01").Ready);
            QuickConvoyCommand local = Run(new QuickConvoyCommand(Pn, ConvoyKind.Pallets, 0, Din));
            Assert.AreEqual(ConvoyOrderResult.Done, local.Result, local.Detail);
            int ln = local.Number;
            Convoy held = _convoys.Find(ln);

            // En PN se cierran sus rutas: el convoy corto que descarga queda retenido sin ruta de vuelta a DIN.
            Watch(model, 600, "descarga en PN", () => held.Phase == ConvoyPhase.Unloading);
            RouteNetworkState routes = _game.Context.Services.Get<RouteNetworkState>();
            List<string> closed = routes.EdgesOf(_catalog.OutpostOf(_catalog.Sectors.Require(Pn))).Select(e => e.Definition.Id).ToList();
            foreach (string id in closed) Assert.AreEqual(RouteOrderResult.Done, Run(new SetRouteClosedCommand(id, true)).Result);
            Watch(model, 120, "retenido sin ruta", () => held.Halt == ConvoyHalt.NoRoute);
            Watch(model, 3, "sin ruta");
            foreach (string id in closed) Assert.AreEqual(RouteOrderResult.Done, Run(new SetRouteClosedCommand(id, false)).Result);
            Watch(model, 600, "convoy corto", () => _convoys.Find(ln) == null);
            Watch(model, 120, "repuesto en DIN", () => Unit("TTE-01").Ready);
            WithdrawUnitCommand withdraw = Run(new WithdrawUnitCommand(Din, StationKind.Cargo));
            Assert.AreEqual(ConvoyOrderResult.Done, withdraw.Result, withdraw.Detail);
            int wn = withdraw.Number;
            Watch(model, 240, "repliegue", () => _convoys.Find(wn) == null);

            // El manifiesto sale con toda la flota y deja el panel sin vehículos de carga listos.
            Watch(model, 240, "flota lista para el manifiesto", () => _fleet.Units.All(u => u.Status != FleetUnitStatus.Assigned) && Unit("TTE-01").Ready);
            SetStock(ItemKeys.SpareParts, 15.6);
            SetStock(Box, 30);
            SetStock(Plt, 2);
            SetStock(ItemKeys.Fuel, 6000);
            ManifestConvoyCommand manifest = Run(new ManifestConvoyCommand(Pn));
            Assert.AreEqual(ConvoyOrderResult.Done, manifest.Result, manifest.Detail);
            Check(model, "manifiesto despachado");
            var all = new List<int>();
            foreach (FleetUnit u in _fleet.Units)
            {
                if (u.Ready && !u.Definition.EscortOnly && u.Definition.Cargo == CargoRestriction.General) all.Add(u.Serial);
            }

            SetStock(Plt, 40);
            if (all.Count > 0) Assert.AreEqual(ConvoyOrderResult.Done, Run(new DispatchConvoyCommand(Pn, all.ToArray(), new[] { (Plt, (double)all.Count) })).Result);
            Check(model, "sin vehículos listos");
            Watch(model, 3000, "todo de regreso", () => _convoys.Convoys.Count == 0);

            foreach (string mark in Marks) Assert.IsTrue(_seen.Contains(mark), "El panel no llegó a escribir «" + mark + "».");
            // Una fila por artículo y, para los convoyes, las que hicieron falta a la vez: las de los que terminan sirven a los nuevos.
            TestContext.WriteLine("FILAS: " + _convoyRows.Count + " de convoy para " + _mostConvoys + " a la vez · " + _manifestRows.Count + " del manifiesto para "
                + _manifestItems.Count + " artículos · " + _kept + " conservados · " + _changed + " cambiados");
            Assert.Greater(_mostConvoys, 1);
            Assert.AreEqual(_mostConvoys, _convoyRows.Count, "Filas de convoy creadas.");
            Assert.AreEqual(_manifestItems.Count, _manifestRows.Count, "Filas del manifiesto creadas.");
            Assert.Greater(_checks, 800);
            Assert.Greater(_kept, 10 * _changed, "Lo que dice lo mismo se conserva: " + _kept + " conservados, " + _changed + " cambiados.");
        }

        [Test]
        public void EachManifestItemKeepsItsRowWhenAnotherLeavesTheListAndReturnsWithoutAllocating()
        {
            TestGames.NoUpkeep(_game);
            var model = new ConvoyModel();
            Form();
            SetStock(ItemKeys.SpareParts, 40);
            SetStock(Box, 25);
            SetStock(Plt, 3);
            SetStock(ItemKeys.Fuel, 6000);
            model.Refresh(_game);
            List<string> listed = model.Manifest.Select(r => r.Item).ToList();
            Assert.Contains(ItemKeys.SpareParts, listed);
            Assert.Contains(Box, listed);
            int parts = listed.IndexOf(ItemKeys.SpareParts);
            int box = listed.IndexOf(Box);
            // Los repuestos salen de la lista y vuelven; las cajas, que van detrás o delante, no cambian.
            string leaving = parts < box ? ItemKeys.SpareParts : Box;
            string staying = parts < box ? Box : ItemKeys.SpareParts;
            Assert.Less(listed.IndexOf(leaving), listed.IndexOf(staying));
            double had = leaving == Box ? 25 : 40;
            ManifestRow kept = model.Manifest[listed.IndexOf(staying)];
            string packing = kept.PackingText, stock = kept.StockText, name = kept.Name;
            ManifestRow gone = model.Manifest[listed.IndexOf(leaving)];
            string gonePacking = gone.PackingText, goneStock = gone.StockText;
            long[] spent = new long[6];
            int shape = model.StructureRevision;
            for (int round = 0; round < 3; round++)
            {
                SetStock(leaving, 0.4);
                long before = GC.GetAllocatedBytesForCurrentThread();
                model.Refresh(_game);
                spent[2 * round] = GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.IsFalse(model.Manifest.Any(r => r.Item == leaving), "Con menos de una unidad y sin pedir, la fila no sale.");
                Assert.AreEqual(listed.Count - 1, model.Manifest.Count);
                ManifestRow moved = model.Manifest.First(r => r.Item == staying);
                Assert.AreSame(kept, moved, "La fila que se desplaza es la del mismo artículo.");
                Assert.AreSame(packing, moved.PackingText);
                Assert.AreSame(stock, moved.StockText);
                Assert.AreSame(name, moved.Name);
                Assert.AreNotEqual(shape, model.StructureRevision, "La vista rehace las filas.");
                shape = model.StructureRevision;

                SetStock(leaving, had);
                before = GC.GetAllocatedBytesForCurrentThread();
                model.Refresh(_game);
                spent[2 * round + 1] = GC.GetAllocatedBytesForCurrentThread() - before;
                CollectionAssert.AreEqual(listed, model.Manifest.Select(r => r.Item).ToList());
                Assert.AreSame(kept, model.Manifest[listed.IndexOf(staying)]);
                Assert.AreSame(gone, model.Manifest[listed.IndexOf(leaving)], "El artículo que vuelve recupera su fila.");
                Assert.AreSame(gonePacking, gone.PackingText);
                Assert.AreSame(goneStock, gone.StockText, "Vuelve con lo mismo que tenía.");
                Assert.AreSame(packing, kept.PackingText);
                Assert.AreSame(stock, kept.StockText);
                Assert.AreNotEqual(shape, model.StructureRevision);
                shape = model.StructureRevision;
            }

            // Como antes: lo que escribe un panel recién creado, con el artículo fuera y dentro.
            PanelTexts.AreEqual(PanelTexts.Of(Fresh()), PanelTexts.Of(model), "de vuelta ");
            SetStock(leaving, 0.4);
            model.Refresh(_game);
            PanelTexts.AreEqual(PanelTexts.Of(Fresh()), PanelTexts.Of(model), "fuera ");
            TestContext.WriteLine("MANIFIESTO: " + string.Join(", ", listed) + " · SALE " + leaving + " · QUEDA " + staying + " · BYTES " + string.Join(", ", spent));
            Assert.AreEqual(0, spent[4], "Sale de la lista sin asignar.");
            Assert.AreEqual(0, spent[5], "Vuelve a la lista sin asignar.");

            ConvoyModel Fresh()
            {
                var fresh = new ConvoyModel();
                fresh.Refresh(_game);
                return fresh;
            }
        }

        [Test]
        public void TheDepotPanelWritesAsBeforeAndKeepsWhatItSays()
        {
            // DIN con plaza para dos vehículos, para llenar su guarnición, y DIS con su propia autorización.
            InMemoryCatalogSource src = ChangeDepot(ProjectCopy(), "dep.north", o => o.Set("garrison", 2));
            GameCatalog catalog = GameCatalog.Load(ChangeDepot(src, "dep.south", o => o.Set("unlock", "unl.recycling")));
            _game.Dispose();
            Create(catalog);
            TestGames.NoUpkeep(_game);
            var model = new DepotModel();
            Form();
            CheckDepots(model, "sin autorización");

            Grant(DepotState.Unlock);
            SetStock(ItemKeys.Scrap, 0);
            CheckDepots(model, "sin material");
            Grant("unl.fleet.escort");
            SetStock(ItemKeys.Scrap, 9000);
            SetStock(ItemKeys.Brass, 60);
            SetStock(ItemKeys.SpareParts, 300);
            SetStock(ItemKeys.Fuel, 6000);
            SetStock(Box, 4); // La escolta sale con media dotación y se rearma en DIN.
            CheckDepots(model, "con material");
            Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.escort")).Result);
            Assert.AreEqual(DepotOrderResult.Done, Run(new BuildDepotCommand("dep.north")).Result);
            Assert.AreEqual(DepotOrderResult.Done, Run(new BuildDepotCommand("dep.east")).Result);
            CheckDepots(model, "obras ordenadas");
            for (int h = 0; h < 30 && !North.Operational; h++)
            {
                Minutes(59);
                CheckDepots(model, "obras, hora " + h);
            }

            Assert.IsTrue(North.Operational);
            WatchDepots(model, 3, "DIN operativo");

            // Sin cisternas en el parque, y con el muelle vacío.
            SetStock(Plt, 0);
            CheckDepots(model, "muelle vacío");

            // Tronco de palés a DIN, y existencias de uno y de varios palés, cajas, repuestos y palés vacíos.
            SetStock(Plt, 6);
            WatchDepots(model, 240, "camión listo", () => Unit("TTE-01").Ready);
            CheckDepots(model, "tronco posible");
            QuickConvoyCommand trunk = Run(new QuickConvoyCommand(Din, ConvoyKind.Pallets));
            Assert.AreEqual(ConvoyOrderResult.Done, trunk.Result, trunk.Detail);
            int tn = trunk.Number;
            WatchDepots(model, 600, "tronco", () => _convoys.Find(tn) == null);
            SetStock(North.Stock, Plt, 1);
            SetStock(North.Stock, ItemKeys.EmptyPallet, 1);
            CheckDepots(model, "un palé");
            SetStock(North.Stock, Plt, 3);
            SetStock(North.Stock, ItemKeys.EmptyPallet, 3);
            SetStock(North.Stock, Box, 2);
            SetStock(North.Stock, ItemKeys.SpareParts, 4);
            CheckDepots(model, "varios palés");

            // Guarnición: el camión y la escolta, sin gasóleo ni cajas en DIN (dos alertas), y llena.
            SetStock(North.Stock, Box, 0);
            SetStock(North.Stock, ItemKeys.Fuel, 0);
            FleetUnit esc = null;
            WatchDepots(model, 11 * 60, "escolta de alta", () => (esc = Unit("ESC-01")) != null && esc.Ready && Unit("TTE-01").Ready);
            StationUnitCommand cargo = Run(new StationUnitCommand(Din, StationKind.Cargo, Unit("TTE-01").Serial));
            Assert.AreEqual(ConvoyOrderResult.Done, cargo.Result, cargo.Detail);
            CheckDepots(model, "un traslado");
            StationUnitCommand guard = Run(new StationUnitCommand(Din, StationKind.Escort));
            Assert.AreEqual(ConvoyOrderResult.Done, guard.Result, guard.Detail);
            CheckDepots(model, "guarnición completa en traslado");
            WatchDepots(model, 240, "destacados", () => Unit("TTE-01").Stationed && esc.Stationed && _convoys.Convoys.Count == 0);
            _fleet.Burn(Unit("TTE-01"), 20);
            WatchDepots(model, 30, "dos alertas", () => North.DryAlerted && North.AmmoAlerted);
            SetStock(North.Stock, ItemKeys.Fuel, 900);
            SetStock(North.Stock, Box, 1);
            WatchDepots(model, 30, "una caja", () => North.AmmoLoaded >= 1);
            SetStock(North.Stock, Box, 20);
            WatchDepots(model, 30, "rearmada", () => esc.Ammo >= esc.Loadout);

            // Convoyes cortos de DIN a PN: uno y dos expedidos.
            SetStock(North.Stock, Plt, 4);
            WatchDepots(model, 120, "guarnición lista", () => Unit("TTE-01").Ready && esc.Ready);
            QuickConvoyCommand local = Run(new QuickConvoyCommand(Pn, ConvoyKind.Pallets, 0, Din));
            Assert.AreEqual(ConvoyOrderResult.Done, local.Result, local.Detail);
            int ln = local.Number;
            WatchDepots(model, 600, "convoy corto", () => _convoys.Find(ln) == null);
            SetStock(_convoys.Depot(_catalog.Sectors.Require(Pn)), ItemKeys.SpareParts, 5);
            SetStock(North.Stock, Plt, 4);
            WatchDepots(model, 120, "guarnición lista", () => Unit("TTE-01").Ready && esc.Ready);
            local = Run(new QuickConvoyCommand(Pn, ConvoyKind.Pallets, 0, Din));
            Assert.AreEqual(ConvoyOrderResult.Done, local.Result, local.Detail);
            ln = local.Number;
            WatchDepots(model, 600, "segundo convoy corto", () => _convoys.Find(ln) == null);

            // Riesgo alto, con y sin escolta por política.
            Factor(StatKeys.LogisticsRisk, 1000);
            Assert.AreEqual(EscortPolicy.HighRisk, _convoys.EscortPolicy, "La política de partida.");
            CheckDepots(model, "riesgo alto con escolta");
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetEscortPolicyCommand(EscortPolicy.Never, 1)).Result);
            CheckDepots(model, "riesgo alto sin escolta");
            Factor(StatKeys.LogisticsRisk, 1);

            // DIN aislado: sin ruta desde Base Central ni a sus puestos.
            RouteNetworkState routes = _game.Context.Services.Get<RouteNetworkState>();
            List<string> closed = routes.EdgesOf(North.Node).Where(e => e.Opened).Select(e => e.Definition.Id).ToList();
            foreach (string id in closed) Assert.AreEqual(RouteOrderResult.Done, Run(new SetRouteClosedCommand(id, true)).Result);
            CheckDepots(model, "DIN aislado");
            foreach (string id in closed) Assert.AreEqual(RouteOrderResult.Done, Run(new SetRouteClosedCommand(id, false)).Result);
            CheckDepots(model, "DIN de nuevo en la red");

            // Tanques y palés de DIN llenos; Base Central por debajo de la reserva.
            ItemId fuel = Item(ItemKeys.Fuel);
            North.Stock.SetAmount(fuel, North.Stock.Capacity(fuel));
            DockState dock = _game.Context.Services.Get<DockState>();
            foreach (PalletRule rule in dock.Rules) North.Stock.SetAmount(rule.Pallet, North.Stock.Capacity(rule.Pallet));
            SetStock(Plt, 4);
            CheckDepots(model, "DIN lleno");
            foreach (PalletRule rule in dock.Rules) North.Stock.SetAmount(rule.Pallet, 0);

            // Base Central sin vehículos de carga listos: todos salen con palés a PN.
            SetStock(Plt, 40);
            int[] all = _fleet.Units.Where(u => u.Ready && u.StationedAt(null) && !u.Definition.EscortOnly && u.Definition.Cargo == CargoRestriction.General).Select(u => u.Serial).ToArray();
            Assert.Greater(all.Length, 0);
            DispatchConvoyCommand away = Run(new DispatchConvoyCommand(Pn, all, new[] { (Plt, (double)all.Length) }));
            Assert.AreEqual(ConvoyOrderResult.Done, away.Result, away.Detail);
            int an = away.Number;
            CheckDepots(model, "Base Central sin vehículos de carga listos");
            WatchDepots(model, 600, "de vuelta", () => _convoys.Find(an) == null);

            // Una cisterna: primero en Base Central, después destacada en DIN en lugar de la escolta.
            Grant("unl.lines.diesel");
            SetStock(ItemKeys.Scrap, 9000);
            Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.tanker")).Result);
            WatchDepots(model, 40 * 60, "cisterna de alta", () => _fleet.Units.Any(u => u.Definition.Id == "veh.tanker" && u.Ready));
            SetStock(ItemKeys.Fuel, 10);
            CheckDepots(model, "Base Central por debajo de la reserva");
            SetStock(ItemKeys.Fuel, 6000);
            North.Stock.SetAmount(fuel, 900);
            CheckDepots(model, "cisterna posible");
            QuickConvoyCommand fuelTrunk = Run(new QuickConvoyCommand(Din, ConvoyKind.Fuel));
            Assert.AreEqual(ConvoyOrderResult.Done, fuelTrunk.Result, fuelTrunk.Detail);
            int fn = fuelTrunk.Number;
            WatchDepots(model, 600, "cisterna a DIN", () => _convoys.Find(fn) == null);
            WatchDepots(model, 120, "cisterna lista", () => _fleet.Units.Any(u => u.Definition.Id == "veh.tanker" && u.Ready));
            WithdrawUnitCommand back = Run(new WithdrawUnitCommand(Din, StationKind.Escort));
            Assert.AreEqual(ConvoyOrderResult.Done, back.Result, back.Detail);
            int bn = back.Number;
            WatchDepots(model, 240, "repliegue de la escolta", () => _convoys.Find(bn) == null);
            StationUnitCommand tanker = Run(new StationUnitCommand(Din, StationKind.Tanker));
            Assert.AreEqual(ConvoyOrderResult.Done, tanker.Result, tanker.Detail);
            int sn = tanker.Number;
            WatchDepots(model, 240, "cisterna destacada", () => _convoys.Find(sn) == null);
            North.Stock.SetAmount(fuel, 3000);
            WatchDepots(model, 60, "cisterna lista en DIN", () => _fleet.Units.Any(u => u.Definition.Id == "veh.tanker" && u.Ready && u.Stationed));
            CheckDepots(model, "gasóleo a los puestos");
            North.Stock.SetAmount(fuel, 10);
            CheckDepots(model, "DIN por debajo de la reserva de su guarnición");
            North.Stock.SetAmount(fuel, 3000);

            // Las obras de DIE, hasta tener dos depósitos operativos.
            WatchDepots(model, 24 * 60, "DIE operativo", () => _depots.Find("node.depot_east").Operational);
            WatchDepots(model, 3, "dos operativos");

            // Los vehículos de carga de Base Central, destacados en DIE: dos del mismo tipo, y Base Central sin carga lista.
            List<FleetUnit> cargoAtBase = _fleet.Units.Where(u => u.StationedAt(null) && !u.Definition.Airborne && !u.Definition.EscortOnly && u.Definition.Cargo == CargoRestriction.General).ToList();
            Assert.That(cargoAtBase.Count, Is.InRange(2, 6), "Caben en la guarnición de DIE.");
            WatchDepots(model, 240, "carga lista en Base Central", () => cargoAtBase.All(u => u.Ready));
            foreach (FleetUnit u in cargoAtBase)
            {
                StationUnitCommand toEast = Run(new StationUnitCommand("dep.east", StationKind.Cargo, u.Serial));
                Assert.AreEqual(ConvoyOrderResult.Done, toEast.Result, toEast.Detail);
                CheckDepots(model, "destaca " + u.Callsign + " en DIE");
            }

            WatchDepots(model, 240, "destacados en DIE", () => cargoAtBase.All(u => u.Stationed) && _convoys.Convoys.Count == 0);
            StringAssert.Contains(" LIG", model.Depots[1].GarrisonText);
            Assert.IsFalse(model.Depots[1].GarrisonText.Contains("1 LIG"), model.Depots[1].GarrisonText);

            // Doce convoyes en marcha: no se admite ninguno más.
            Factor(StatKeys.FleetCapacity, 4);
            Factor(StatKeys.FleetBays, 4);
            Minutes(1);
            Assert.GreaterOrEqual(_fleet.FreeSlots, 2 * FleetState.MaxQueue);
            for (int round = 0; round < 2; round++)
            {
                SetStock(ItemKeys.Scrap, 9000);
                SetStock(ItemKeys.SpareParts, 300);
                for (int i = 0; i < FleetState.MaxQueue; i++) Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.pickup")).Result);
                Until(() => _fleet.Queue.Count == 0, 24 * 60, "Camionetas de alta.");
            }

            SetStock(Plt, 40);
            Until(() => _fleet.Units.Count(u => u.Ready && u.StationedAt(null) && u.Definition.Id == "veh.pickup") >= ConvoyState.MaxConvoys, 240, "Camionetas listas.");
            foreach (FleetUnit u in _fleet.Units.Where(u => u.Ready && u.StationedAt(null) && u.Definition.Id == "veh.pickup").Take(ConvoyState.MaxConvoys).ToList())
            {
                DispatchConvoyCommand one = Run(new DispatchConvoyCommand(Pn, new[] { u.Serial }, new[] { (Plt, 1.0) }));
                Assert.AreEqual(ConvoyOrderResult.Done, one.Result, one.Detail);
            }

            Assert.AreEqual(ConvoyState.MaxConvoys, _convoys.Convoys.Count);
            CheckDepots(model, "doce convoyes en marcha");

            // Un vehículo destacado en DIE que se queda en reserva: deja de estar listo y reposta en el depósito.
            FleetUnit low = cargoAtBase[0];
            Assert.IsTrue(low.Ready && low.Stationed);
            Assert.IsTrue(_fleet.TryAssign(low, "PRUEBA"));
            _fleet.Burn(low, low.Fuel - 1);
            Assert.IsTrue(_fleet.Release(low, true));
            Assert.IsFalse(low.Ready);
            CheckDepots(model, "destacado en reserva");

            var required = new[]
            {
                "oculto", "previsto", "en obra", "operativo desde", "sin autorizar", "sin material", "obra posible", "ruta", "sin ruta desde BC",
                "puesto sin ruta", "riesgo bajo", "escolta si hay", "escolta recomendada", "un listo", "listos 2", "en traslado", "guarnición completa",
                "sin gasóleo", "sin munición", "dos alertas", "una caja", "cajas", "sin cajas", "un convoy recibido", "convoyes recibidos 2",
                "un convoy expedido", "convoyes expedidos 2", "repuestos en el puesto", "un operativo", "operativos 2", "obras en curso", "sin obras",
                "un destacado", "destacados 2", "una obra terminada", "obras terminadas 2",
                "tronco de palés: sale", "tronco de palés: obra en curso", "tronco de palés: DEPÓSITO NO OPERATIVO", "tronco de palés: SIN RUTA TERRESTRE",
                "tronco de palés: SIN PALÉS EN EL MUELLE", "tronco de palés: DEPÓSITO LLENO DE PALÉS", "tronco de palés: SIN VEHÍCULOS DE CARGA LISTOS EN BASE CENTRAL",
                "cisterna: sale", "cisterna: SIN CISTERNAS EN EL PARQUE", "cisterna: SIN CISTERNAS LISTAS EN BASE CENTRAL", "cisterna: TANQUES DEL DEPÓSITO LLENOS",
                "cisterna: GASÓLEO DE BASE CENTRAL POR DEBAJO DE LA RESERVA",
                "destacar Cargo", "destacar Escort", "destacar Tanker", "sin Cargo en BC", "sin Escort en BC", "sin Tanker en BC",
                "replegar Cargo", "replegar Escort", "replegar Tanker", "sin Cargo en el depósito", "sin Escort en el depósito", "sin Tanker en el depósito",
                "demasiados convoyes", "palés al puesto: salen", "palés al puesto: SIN PALÉS EN EL DEPÓSITO", "palés al puesto: SIN VEHÍCULOS DE CARGA LISTOS EN X",
                "palés al puesto: SIN RUTA TERRESTRE", "palés al puesto: obra en curso", "palés al puesto: DEPÓSITO NO OPERATIVO",
                "gasóleo al puesto: sale", "gasóleo al puesto: SIN CISTERNAS LISTAS EN X", "gasóleo al puesto: GASÓLEO DEL DEPÓSITO POR DEBAJO DE LA RESERVA DE LA GUARNICIÓN",
                "gasóleo al puesto: SIN RUTA TERRESTRE", "gasóleo al puesto: obra en curso", "gasóleo al puesto: DEPÓSITO NO OPERATIVO",
            };
            CollectionAssert.IsSubsetOf(required, _depotSeen, string.Join(", ", _depotSeen.OrderBy(x => x)));
            CollectionAssert.IsSubsetOf(new[] { "destacado", "listo destacado", "listo destacado repostando", "listo destacado remunicionando", "listo destacado repostando remunicionando", "sin estar listo destacado repostando" },
                _fleetCheck.Seen, "Parque: " + string.Join(", ", _fleetCheck.Seen.OrderBy(x => x)));
            Assert.Greater(_fleetCheck.Kept, 10 * _fleetCheck.Changed, "Parque: " + _fleetCheck.Kept + " conservados, " + _fleetCheck.Changed + " cambiados.");
            Assert.Greater(_depotChecks, 1000);
            Assert.Greater(_depotKept, 10 * _depotChanged, "Lo que dice lo mismo se conserva: " + _depotKept + " conservados, " + _depotChanged + " cambiados.");
        }

        [Test]
        public void TheDepotPanelRecomposesWithoutAllocatingWhenWhatItSaysHoldsStill()
        {
            ForwardDepot din = BuildNorth();
            DockState dock = _game.Context.Services.Get<DockState>();
            foreach (PalletRule rule in dock.Rules)
            {
                _eco.Base.SetAmount(rule.Pallet, 0);
                din.Stock.SetAmount(rule.Pallet, 0);
            }

            var model = new DepotModel();
            CheckDepots(model, "antes");
            RouteNetworkState network = _game.Context.Services.Get<RouteNetworkState>();
            RouteEdgeState edge = network.Edges[0];
            Dictionary<string, string> before = DepotTexts(model);
            int compositions = model.Compositions;
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
            {
                // Una actividad enemiga ínfima: el panel recompone y escribe lo mismo.
                network.RaiseActivity(edge, 1e-12);
                model.Refresh(_game);
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Assert.AreEqual(compositions + 200, model.Compositions, "Recompone en cada refresco.");
            Dictionary<string, string> now = DepotTexts(model);
            foreach (KeyValuePair<string, string> text in before) Assert.AreSame(text.Value, now[text.Key], text.Key);
            Assert.Less(bytes, 64, "Sin reservas al recomponer lo que dice lo mismo: " + bytes + " B en 200 recomposiciones.");
            CheckDepots(model, "después");
        }

        // ---------------------------------------------------------------- 0.0.96: composición de convoyes sin asignar

        private static readonly MethodInfo FillPlan = typeof(ConvoyPlanner).GetMethod("Fill", BindingFlags.Static | BindingFlags.NonPublic);
        private static readonly MethodInfo ReusePlan = typeof(LoadPlan).GetMethod("Reuse", BindingFlags.Instance | BindingFlags.NonPublic);

        private static void SamePlan(LoadPlan expected, LoadPlan actual, string where)
        {
            Assert.AreEqual(expected.Units, actual.Units, where);
            Assert.AreEqual(expected.Lines, actual.Lines, where);
            Assert.AreEqual(expected.Fits, actual.Fits, where);
            Assert.AreEqual(expected.Shortfall, actual.Shortfall, where);
            Assert.AreEqual(expected.ShortLine, actual.ShortLine, where);
            Assert.AreEqual(expected.ShortAmount, actual.ShortAmount, 0, where);
            Assert.AreEqual(expected.Pallets, actual.Pallets, 0, where);
            Assert.AreEqual(expected.Liters, actual.Liters, 0, where);
            Assert.AreEqual(expected.MassKg, actual.MassKg, 0, where);
            Assert.AreEqual(expected.TareKg, actual.TareKg, 0, where);
            Assert.AreEqual(expected.Positions, actual.Positions, where);
            for (int u = 0; u < expected.Units; u++)
            {
                Assert.AreEqual(expected.LoadKg[u], actual.LoadKg[u], 0, where + " · masa " + u);
                Assert.AreEqual(expected.PositionsOn[u], actual.PositionsOn[u], where + " · posiciones " + u);
                Assert.AreEqual(expected.LitersOn[u], actual.LitersOn[u], 0, where + " · litros " + u);
                Assert.AreEqual(expected.HandlingOn[u], actual.HandlingOn[u], 0, where + " · carga " + u);
                for (int c = 0; c < expected.Lines; c++) Assert.AreEqual(expected.AmountOn(u, c), actual.AmountOn(u, c), 0, where + " · línea " + c + " en " + u);
            }
        }

        /// <summary>
        /// El plan de trabajo con el que la composición mira si la carga cabe (0.0.96), reiniciado una y otra vez para
        /// repartos de todos los tamaños, dice lo mismo que un plan recién creado, aunque lo que queda de cada línea traiga
        /// lo de otro reparto.
        /// </summary>
        [Test]
        public void TheReusedPlanSaysWhatAFreshPlanSays()
        {
            BuildNorth();
            // Con el gasóleo propio el parque recibe una cisterna, que lleva el combustible a granel.
            Grant(FleetState.OwnFuelUnlock);
            Minutes(1);
            DockState dock = _game.Context.Services.Get<DockState>();
            List<FleetUnit> all = _fleet.Units.ToList();
            Assert.GreaterOrEqual(all.Count, 3);
            Assert.IsTrue(all.Any(u => u.Definition.Cargo == CargoRestriction.LiquidOnly), "Con gasóleo propio, el parque tiene cisterna.");
            ItemId[] items = { dock.Rules[0].Pallet, dock.Rules[dock.Rules.Count - 1].Pallet, Item(Box), Item("box.9mm"), Item(ItemKeys.SpareParts), Item(ItemKeys.Fuel), Item(ItemKeys.Scrap) };
            double[] amounts = { 1, 2, 2.5, 7, 40, 400, 3000 };
            var plan = (LoadPlan)Activator.CreateInstance(typeof(LoadPlan), BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { 0, 0 }, null);
            var left = new double[16];
            var rng = new Random(91);
            var reasons = new HashSet<CargoShortfall>();
            int fits = 0, grown = 0, shrunk = 0, last = 0, liquid = 0;
            for (int k = 0; k < 800; k++)
            {
                var units = all.Where(_ => rng.Next(3) > 0).Take(rng.Next(all.Count + 1)).ToList();
                var cargo = new List<ConvoyLoad>();
                int lines = rng.Next(5);
                for (int c = 0; c < lines; c++) cargo.Add(new ConvoyLoad(items[rng.Next(items.Length)], amounts[rng.Next(amounts.Length)]));
                bool airborne = rng.Next(10) == 0;
                for (int i = 0; i < left.Length; i++) left[i] = rng.Next(2) == 0 ? double.NaN : rng.Next(1000);
                string where = k + ": " + units.Count + " vehículos, " + string.Join(", ", cargo.Select(c => c.Amount + " × " + _catalog.Items[c.Item].Id)) + (airborne ? " por aire" : string.Empty);
                ReusePlan.Invoke(plan, new object[] { units.Count, cargo.Count });
                Assert.AreSame(plan, FillPlan.Invoke(null, new object[] { plan, left, _catalog, units, cargo, airborne }), where);
                LoadPlan fresh = ConvoyPlanner.Allocate(_catalog, units, cargo, airborne);
                SamePlan(fresh, plan, where);
                reasons.Add(fresh.Shortfall);
                if (fresh.Fits) fits++;
                if (fresh.Liters > 0) liquid++;
                if (units.Count * Math.Max(1, cargo.Count) > last) grown++;
                else shrunk++;
                last = units.Count * Math.Max(1, cargo.Count);
            }

            CollectionAssert.IsSubsetOf(new[] { CargoShortfall.None, CargoShortfall.NotCargo, CargoShortfall.Fractional, CargoShortfall.NoVehicle, CargoShortfall.Weight, CargoShortfall.Positions },
                reasons, string.Join(", ", reasons));
            Assert.Greater(fits, 100);
            Assert.Greater(liquid, 50, "Repartos con combustible a granel.");
            Assert.Greater(Math.Min(grown, shrunk), 100);
        }

        /// <summary>
        /// La composición de palés y la de cajas sueltas (0.0.96, con sus listas de trabajo) dan los mismos vehículos y la
        /// misma carga que la de siempre, en cientos de situaciones: existencias, cupos, carga suelta, parque, vehículos en
        /// misión o en el taller, y cuántos palés o cajas se piden, una tras otra sobre las mismas listas.
        /// </summary>
        [Test]
        public void ComposingPalletsAndLooseBoxesGivesWhatItGaveWhileReusingItsLists()
        {
            ForwardDepot din = BuildNorth();
            Station(Unit("TTE-01"));
            DockState dock = _game.Context.Services.Get<DockState>();
            var outposts = _game.Context.Services.Get<Logistics.Outposts.OutpostState>();
            List<ItemId> supply = ConvoyPlanner.LooseDemand(_eco, outposts, null);
            Assert.Greater(supply.Count, 1);
            // Artículos con embalaje de convoy que no pide nadie, para listas más largas que los vectores de trabajo.
            List<ItemId> more = Enumerable.Range(0, _catalog.Items.Count).Select(i => Item(_catalog.Items[i].Id))
                .Where(i => _catalog.CargoOf(i) != null && !supply.Contains(i)).ToList();
            Assert.GreaterOrEqual(more.Count, 8);
            var statuses = _fleet.Units.ToDictionary(u => u, u => u.Status);
            PropertyInfo status = typeof(FleetUnit).GetProperty("Status");
            void Put(Stockpile stock, ItemId item, double amount)
            {
                if (stock.Capacity(item) < amount) stock.SetCapacity(item, amount);
                stock.SetAmount(item, amount);
            }

            var rng = new Random(52);
            var serials = new List<int>();
            var cargo = new List<ConvoyLoad>();
            var serialsBefore = new List<int>();
            var cargoBefore = new List<ConvoyLoad>();
            double[] palletCounts = { 0, 0, 1, 2, 3.5, 6, 11, 30 };
            double[] boxCounts = { 0, 5, 24, 60, 200 };
            int pallets = 0, empty = 0, looseOnly = 0, boxes = 0, noBoxes = 0, fromDin = 0, longLists = 0;
            try
            {
                for (int k = 0; k < 500; k++)
                {
                    foreach (FleetUnit u in _fleet.Units)
                    {
                        int r = rng.Next(6);
                        status.SetValue(u, r == 0 ? FleetUnitStatus.Assigned : r == 1 ? FleetUnitStatus.Workshop : FleetUnitStatus.InBase);
                    }

                    bool atDin = rng.Next(3) == 0;
                    Stockpile stock = atDin ? din.Stock : _eco.Base;
                    RouteNodeDefinition home = atDin ? (rng.Next(5) == 0 ? null : din.Node) : (rng.Next(5) == 0 ? din.Node : null);
                    foreach (PalletRule rule in dock.Rules) Put(stock, rule.Pallet, palletCounts[rng.Next(palletCounts.Length)]);
                    foreach (ItemId item in supply) Put(stock, item, boxCounts[rng.Next(boxCounts.Length)]);
                    Put(stock, Item(ItemKeys.SpareParts), rng.Next(5));
                    int wanted = new[] { 0, 1, 2, 4, 6, 9, 12 }[rng.Next(7)];
                    int[] quota = rng.Next(3) == 0 ? null : Enumerable.Range(0, rng.Next(dock.Rules.Count + 1)).Select(_ => rng.Next(6)).ToArray();
                    int pick = rng.Next(5);
                    ConvoyLoad[] extras = pick == 0 ? new[] { new ConvoyLoad(Item(ItemKeys.SpareParts), new[] { 0.5, 1, 3 }[rng.Next(3)]) }
                        : pick == 1 ? new[] { new ConvoyLoad(supply[0], 30), new ConvoyLoad(Item(ItemKeys.SpareParts), 2) } : null;
                    string where = k + (atDin ? " en DIN" : " en Base Central") + (home == null ? " · parque de Base Central" : " · parque de DIN") + " · " + wanted + " palés"
                        + (quota == null ? string.Empty : " · cupo " + string.Join("/", quota)) + (extras == null ? string.Empty : " · con carga suelta");

                    int got = ConvoyPlanner.ComposePallets(_catalog, _fleet, stock, dock, wanted, serials, cargo, home, quota, extras);
                    int before = ConvoyCompositionBefore.ComposePallets(_catalog, _fleet, stock, dock, wanted, serialsBefore, cargoBefore, home, quota, extras);
                    Assert.AreEqual(before, got, where);
                    CollectionAssert.AreEqual(serialsBefore, serials, where);
                    CollectionAssert.AreEqual(cargoBefore.Select(c => c.Item.Index + ":" + c.Amount), cargo.Select(c => c.Item.Index + ":" + c.Amount), where);
                    if (got > 0) pallets++;
                    else if (cargo.Count > 0) looseOnly++;
                    else empty++;
                    if (atDin && serials.Count > 0) fromDin++;

                    var items = supply.Where(_ => rng.Next(3) > 0).ToList();
                    if (rng.Next(6) == 0) items.Add(Item(ItemKeys.SpareParts));
                    if (rng.Next(6) == 0) items.AddRange(more);
                    int maxBoxes = new[] { 0, 1, 10, 24, 48, 100 }[rng.Next(6)];
                    List<int> caps = rng.Next(3) == 0 ? null : Enumerable.Range(0, rng.Next(items.Count + 1)).Select(_ => rng.Next(-1, 40)).ToList();
                    where += " · " + items.Count + " artículos sueltos, hasta " + maxBoxes + " cajas" + (caps == null ? string.Empty : " · topes " + string.Join("/", caps));
                    got = ConvoyPlanner.ComposeLoose(_catalog, _fleet, stock, items, maxBoxes, serials, cargo, home, extras, caps);
                    before = ConvoyCompositionBefore.ComposeLoose(_catalog, _fleet, stock, items, maxBoxes, serialsBefore, cargoBefore, home, extras, caps);
                    Assert.AreEqual(before, got, where);
                    CollectionAssert.AreEqual(serialsBefore, serials, where);
                    CollectionAssert.AreEqual(cargoBefore.Select(c => c.Item.Index + ":" + c.Amount), cargo.Select(c => c.Item.Index + ":" + c.Amount), where);
                    if (got > 0) boxes++;
                    else noBoxes++;
                    if (items.Count > 8 && got > 0) longLists++;
                }
            }
            finally
            {
                foreach (KeyValuePair<FleetUnit, FleetUnitStatus> kv in statuses) status.SetValue(kv.Key, kv.Value);
            }

            string counts = pallets + " con palés, " + looseOnly + " solo con carga suelta, " + empty + " vacíos, " + fromDin + " desde DIN, " + boxes + " con cajas, " + noBoxes + " sin cajas, " + longLists + " con listas largas";
            Assert.Greater(pallets, 50, counts);
            Assert.Greater(looseOnly, 5, counts);
            Assert.Greater(empty, 50, counts);
            Assert.Greater(fromDin, 20, counts);
            Assert.Greater(boxes, 50, counts);
            Assert.Greater(noBoxes, 50, counts);
            Assert.Greater(longLists, 20, counts);
        }

        /// <summary>
        /// Con palés en el muelle de Base Central y de DIN, el panel de depósitos compone sus convoyes en cada recomposición
        /// (0.0.96): ya no asigna, porque la composición trabaja con sus listas, y componer un convoy de palés o de cajas
        /// sueltas, una vez caliente, tampoco.
        /// </summary>
        [Test]
        public void ComposingAConvoyAllocatesNothingOnceItHasItsLists()
        {
            ForwardDepot din = BuildNorth();
            Station(Unit("TTE-01"));
            DockState dock = _game.Context.Services.Get<DockState>();
            foreach (PalletRule rule in dock.Rules)
            {
                SetStock(_eco.Base, _catalog.Items[rule.Pallet].Id, 5);
                SetStock(din.Stock, _catalog.Items[rule.Pallet].Id, 3);
            }

            var serials = new List<int>();
            var cargo = new List<ConvoyLoad>();
            var extras = new[] { new ConvoyLoad(Item(ItemKeys.SpareParts), 1) };
            var outposts = _game.Context.Services.Get<Logistics.Outposts.OutpostState>();
            List<ItemId> supply = ConvoyPlanner.LooseDemand(_eco, outposts, null);
            foreach (ItemId item in supply) SetStock(_eco.Base, _catalog.Items[item].Id, 50);
            SetStock(ItemKeys.SpareParts, 10);
            // Con artículos que no pide nadie, la lista pasa del tamaño de los vectores de trabajo: crecen una vez y se quedan.
            List<ItemId> longer = supply.Concat(Enumerable.Range(0, _catalog.Items.Count).Select(i => Item(_catalog.Items[i].Id))
                .Where(i => _catalog.CargoOf(i) != null && !supply.Contains(i))).ToList();
            Assert.Greater(longer.Count, 8);
            int pallets = ConvoyPlanner.ComposePallets(_catalog, _fleet, _eco.Base, dock, _convoys.PalletsPerConvoy, serials, cargo, null, null, extras);
            int local = ConvoyPlanner.ComposePallets(_catalog, _fleet, din.Stock, dock, _convoys.PalletsPerConvoy, serials, cargo, din.Node);
            int loose = ConvoyPlanner.ComposeLoose(_catalog, _fleet, _eco.Base, supply, 48, serials, cargo, null, extras);
            int longLoose = ConvoyPlanner.ComposeLoose(_catalog, _fleet, _eco.Base, longer, 48, serials, cargo);
            Assert.Greater(pallets, 1);
            Assert.Greater(local, 0);
            Assert.Greater(loose, 1);
            Assert.Greater(longLoose, 1);
            int differ = 0;
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
            {
                if (ConvoyPlanner.ComposePallets(_catalog, _fleet, _eco.Base, dock, _convoys.PalletsPerConvoy, serials, cargo, null, null, extras) != pallets) differ++;
                if (ConvoyPlanner.ComposePallets(_catalog, _fleet, din.Stock, dock, _convoys.PalletsPerConvoy, serials, cargo, din.Node) != local) differ++;
                if (ConvoyPlanner.ComposeLoose(_catalog, _fleet, _eco.Base, supply, 48, serials, cargo, null, extras) != loose) differ++;
                if (ConvoyPlanner.ComposeLoose(_catalog, _fleet, _eco.Base, longer, 48, serials, cargo) != longLoose) differ++;
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Assert.AreEqual(0, differ, "Cada composición da lo mismo.");
            Assert.Less(bytes, 64, "Sin reservas al componer: " + bytes + " B en 800 composiciones.");

            var model = new DepotModel();
            CheckDepots(model, "con palés que expedir");
            Assert.AreEqual(string.Empty, model.Depots.First(r => r.Callsign == din.Callsign).SupplyPalletsBlock, "Base Central tiene palés que enviar a DIN.");
            RouteNetworkState network = _game.Context.Services.Get<RouteNetworkState>();
            RouteEdgeState edge = network.Edges[0];
            Dictionary<string, string> textsBefore = DepotTexts(model);
            int compositions = model.Compositions;
            start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
            {
                network.RaiseActivity(edge, 1e-12);
                model.Refresh(_game);
            }

            bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Assert.AreEqual(compositions + 200, model.Compositions, "Recompone en cada refresco.");
            Dictionary<string, string> now = DepotTexts(model);
            foreach (KeyValuePair<string, string> text in textsBefore) Assert.AreSame(text.Value, now[text.Key], text.Key);
            Assert.Less(bytes, 64, "Sin reservas al recomponer con convoyes que componer: " + bytes + " B en 200 recomposiciones.");
            CheckDepots(model, "después");
        }

        /// <summary>
        /// El panel del taller (0.0.96) no calcula el plan de un vehículo destacado, que no puede ir al taller: aunque su
        /// chasis cambie un pelo en cada refresco, recompone sin asignar memoria.
        /// </summary>
        [Test]
        public void TheRepairPanelDoesNotPlanAStationedVehicle()
        {
            BuildNorth();
            FleetUnit tte = Unit("TTE-01");
            Station(tte);
            _fleet.Drive(tte, 100, 2);
            Assert.Less(tte.Condition, 1);
            var check = new RepairPanelCheck();
            check.Check(_game, "destacado");
            RepairModel model = check.Model;
            RepairUnitRow row = model.Units.First(r => r.Serial == tte.Serial);
            StringAssert.StartsWith("AL TALLER NO DISPONIBLE: ", row.EstimateText);
            RouteNetworkState network = _game.Context.Services.Get<RouteNetworkState>();
            RouteEdgeState edge = network.Edges[0];
            Dictionary<string, string> before = PanelTexts.Of(model);
            int compositions = model.Compositions;
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
            {
                network.RaiseActivity(edge, 1e-12);
                _fleet.Drive(tte, 1e-6, 1);
                model.Refresh(_game);
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Assert.AreEqual(compositions + 200, model.Compositions, "Recompone en cada refresco.");
            Dictionary<string, string> now = PanelTexts.Of(model);
            foreach (KeyValuePair<string, string> text in before) Assert.AreSame(text.Value, now[text.Key], text.Key);
            Assert.Less(bytes, 64, "Sin reservas al recomponer lo que dice lo mismo: " + bytes + " B en 200 recomposiciones.");
            check.Check(_game, "después");
        }

        // ---------------------------------------------------------------- 0.0.96: el panel de depósitos compuesto en un búfer

        private int _depotChecks;
        private int _depotKept;
        private int _depotChanged;
        private Dictionary<string, string> _depotLast;
        private readonly HashSet<string> _depotSeen = new HashSet<string>();
        private RoutePlan[] _depotPlans;
        private RoutePlan[][] _outpostPlans;
        private int _depotPlansRevision = -1;
        private RouteCriterion _depotPlansCriterion;
        private DepotModel _depotModel;
        private GameManager _depotGame;
        private FleetPanelCheck _fleetCheck;

        private static readonly StationKind[] StationKinds = { StationKind.Cargo, StationKind.Tanker, StationKind.Escort };

        /// <summary>Los textos del panel de depósitos, con los motivos de destacar y replegar de cada clase.</summary>
        private static Dictionary<string, string> DepotTexts(DepotModel model)
        {
            Dictionary<string, string> texts = PanelTexts.Of(model);
            for (int i = 0; i < model.Depots.Count; i++)
            {
                foreach (StationKind kind in StationKinds)
                {
                    texts[".Depots[" + i + "].Station" + kind] = model.Depots[i].StationBlock(kind);
                    texts[".Depots[" + i + "].Withdraw" + kind] = model.Depots[i].WithdrawBlock(kind);
                }
            }

            return texts;
        }

        /// <summary>
        /// Refresca el panel de depósitos y lo compara con uno recién creado y con lo que escribía antes de componer en el
        /// búfer; lo que dice lo mismo que en el refresco anterior tiene que ser la misma cadena.
        /// </summary>
        private void CheckDepots(DepotModel model, string where)
        {
            // Una sola instancia para todas las pruebas de la clase: con otro panel u otra partida se empieza de cero.
            if (!ReferenceEquals(model, _depotModel) || !ReferenceEquals(_game, _depotGame))
            {
                _depotModel = model;
                _depotGame = _game;
                _depotLast = null;
                _depotPlans = null;
                _fleetCheck = new FleetPanelCheck();
            }

            // El parque, con las unidades destacadas en los depósitos (0.0.96).
            _fleetCheck.Check(_game, where + " (parque)");
            model.Refresh(_game);
            var fresh = new DepotModel();
            fresh.Refresh(_game);
            Assert.AreEqual(fresh.Visible, model.Visible, where);
            if (!model.Visible)
            {
                _depotSeen.Add("oculto");
                return;
            }

            Dictionary<string, string> now = DepotTexts(model);
            // Los itinerarios se guardan mientras no cambia la red (como en el panel de convoyes): un panel recién creado
            // puede escribir otra marcha y otro riesgo. Esos los compara el oráculo, que guarda los itinerarios igual.
            Dictionary<string, string> expected = DepotTexts(fresh);
            foreach (string key in expected.Keys.Where(k => k.EndsWith(".RouteText", StringComparison.Ordinal) || k.EndsWith(".RiskText", StringComparison.Ordinal)).ToList())
            {
                expected[key] = now[key];
            }

            PanelTexts.AreEqual(expected, now, where + " (recién creado) ");
            DepotsAsBefore(model, where);
            PanelTexts.Kept(_depotLast, now, where + " ", ref _depotKept, ref _depotChanged);
            _depotLast = now;
            _depotChecks++;
        }

        private void WatchDepots(DepotModel model, int minutes, string where, Func<bool> until = null)
        {
            for (int i = 0; i < minutes; i++)
            {
                if (until != null && until()) return;
                Minutes(1);
                CheckDepots(model, where + " +" + (i + 1) + " MIN");
            }

            if (until != null) Assert.IsTrue(until(), where);
        }

        private static string Whole(double v) => v.ToString("0", CultureInfo.InvariantCulture);

        private static bool AnyReadyBefore(FleetState fleet, CargoRestriction cargo, RouteNodeDefinition home) =>
            fleet.Units.Any(u => u.Ready && u.StationedAt(home) && !u.Definition.Airborne && u.Definition.Cargo == cargo);

        private static bool AnyOwnedBefore(FleetState fleet, CargoRestriction cargo) =>
            fleet.Units.Any(u => !u.Definition.Airborne && u.Definition.Cargo == cargo);

        private static string NotReadyBefore(ForwardDepot depot)
            => depot.Status == DepotStatus.Building ? "OBRA EN CURSO " + FleetSystem.Percent(depot.Progress) : "DEPÓSITO NO OPERATIVO";

        private string Tag(string tag, string text)
        {
            _depotSeen.Add(tag);
            return text;
        }

        /// <summary>Los textos del panel de depósitos como los concatenaba la 0.0.96 antes de componerlos en el búfer.</summary>
        private void DepotsAsBefore(DepotModel m, string where)
        {
            SimulationContext context = _game.Context;
            DepotState state = _depots;
            FleetState fleet = _fleet;
            ConvoyState convoys = _convoys;
            EconomyState economy = _eco;
            RouteNetworkState network = context.Services.Get<RouteNetworkState>();
            DockState dock;
            context.Services.TryGet(out dock);
            double speed = RouteNetworkSystem.ReferenceSpeed(network);
            if (_depotPlans == null || _depotPlansRevision != network.Revision || _depotPlansCriterion != network.Criterion)
            {
                _depotPlansRevision = network.Revision;
                _depotPlansCriterion = network.Criterion;
                _depotPlans = new RoutePlan[state.Depots.Count];
                _outpostPlans = new RoutePlan[state.Depots.Count][];
                for (int i = 0; i < state.Depots.Count; i++)
                {
                    RouteNodeDefinition node = state.Depots[i].Node;
                    _depotPlans[i] = network.HasNetwork ? RoutePlanner.Plan(network, network.Base, node, speed) : null;
                    _outpostPlans[i] = DepotState.Served(state.Catalog, node).Where(n => n.Sector != null)
                        .Select(n => network.HasNetwork ? RoutePlanner.Plan(network, node, n, speed) : null).ToArray();
                }
            }

            double keep = ConvoyModel.ReserveOf(_game);
            bool full = convoys.Convoys.Count >= ConvoyState.MaxConvoys;
            bool generalOwned = AnyOwnedBefore(fleet, CargoRestriction.General);
            bool tankerOwned = AnyOwnedBefore(fleet, CargoRestriction.LiquidOnly);
            bool generalReady = AnyReadyBefore(fleet, CargoRestriction.General, null);
            bool tankerReady = AnyReadyBefore(fleet, CargoRestriction.LiquidOnly, null);
            var serials = new List<int>();
            var cargo = new List<ConvoyLoad>();
            int basePallets = ConvoyPlanner.ComposePallets(state.Catalog, fleet, economy.Base, dock, convoys.PalletsPerConvoy, serials, cargo);
            double baseFuel = fleet.HasFuelItem ? economy.Base.View(fleet.FuelItem, ConvoyPlanner.TankerLoad, keep, convoys.LitersPerTanker) : 0;
            double baseLiters = fleet.HasFuelItem ? ConvoyPlanner.ComposeFuel(fleet, baseFuel, fleet.FuelItem, convoys.LitersPerTanker, serials, cargo) : 0;
            string phase = network.Phase.ToLabel();
            int stationed = 0;
            double received = 0;
            double shipped = 0;
            double pumped = 0;
            Assert.AreEqual(state.Depots.Count, m.Depots.Count, where);
            for (int i = 0; i < state.Depots.Count; i++)
            {
                ForwardDepot depot = state.Depots[i];
                DepotRow row = m.Depots[i];
                DepotDefinition def = depot.Definition;
                string w = where + " · " + depot.Callsign + " ";
                Assert.AreEqual(depot.Callsign + " · " + depot.Node.Name, row.PlaceText, w + "lugar");
                string status;
                switch (depot.Status)
                {
                    case DepotStatus.Building:
                        status = Tag("en obra", "EN OBRA " + FleetSystem.Percent(depot.Progress) + " · QUEDAN " + FleetSystem.Hours(depot.Remaining));
                        break;
                    case DepotStatus.Operational:
                        status = Tag(depot.Since >= 0 ? "operativo desde" : "operativo", "OPERATIVO" + (depot.Since >= 0 ? " DESDE HACE " + FleetSystem.Hours(Math.Max(0, state.Minute - depot.Since)) : string.Empty));
                        break;
                    default:
                        status = Tag("previsto", "PREVISTO · OBRA SIN ORDENAR");
                        break;
                }

                Assert.AreEqual(status, row.StatusText, w + "situación");
                Assert.AreEqual("GUARNICIÓN " + def.Garrison + " VEHÍCULOS · SURTIDOR " + Whole(def.PumpRate) + " L/MIN · " + DepotSystem.CapacityText(depot), row.SpecText, w + "ficha");
                Assert.AreEqual("SIRVE A " + DepotState.ServedText(state.Catalog, depot.Node), row.ServedText, w + "servidos");
                RoutePlan plan = _depotPlans[i];
                bool reachable = plan != null && plan.Reachable;
                string route = reachable
                    ? Tag("ruta", "DESDE BASE CENTRAL: " + plan.Path + " · " + Whole(plan.DistanceKm) + " KM · " + FleetSystem.Hours(plan.Hours * 60) + " DE MARCHA · RIESGO DE CONTACTO "
                        + RouteNetworkSystem.Percent(ConvoyHazards.RoundTrip(ConvoyHazards.PathRisk(network, plan.Legs))) + " IDA Y VUELTA · " + phase)
                    : Tag("sin ruta desde BC", "SIN RUTA TERRESTRE DESDE BASE CENTRAL");
                Assert.AreEqual(route, row.RouteText, w + "ruta");
                Assert.AreEqual(def.Cost.Describe(state.Catalog.Items) + " · OBRA " + FleetSystem.Hours(depot.TotalMinutes), row.CostText, w + "coste");
                string build;
                if (!DepotSystem.Authorized(context, def))
                {
                    UnlockDefinition unlock;
                    build = Tag("sin autorizar", "REQUIERE AUTORIZACIÓN: " + (state.Catalog.Unlocks.TryGet(def.Unlock, out unlock) ? unlock.Name : def.Unlock));
                }
                else if (depot.Status == DepotStatus.Building) build = "OBRA EN CURSO";
                else if (depot.Status == DepotStatus.Operational) build = "DEPÓSITO OPERATIVO";
                else if (!economy.Base.CanAfford(def.Cost)) build = Tag("sin material", "MATERIAL INSUFICIENTE: FALTAN " + BuildDepotCommand.Missing(economy, def.Cost));
                else build = Tag("obra posible", string.Empty);
                Assert.AreEqual(build, row.BuildBlock, w + "obra");
                Assert.AreEqual(build.Length == 0, row.CanBuild, w);
                Assert.AreEqual(depot.Operational ? "EXISTENCIAS: " + DepotSystem.StockSummary(depot) : string.Empty, row.StockText, w + "existencias");
                int garrison = fleet.StationedCount(depot.Node);
                int incoming = ConvoyNodes.Incoming(convoys, depot.Node);
                int ready = DepotSystem.ReadyAt(fleet, depot.Node);
                if (garrison > 0) Tag(ready == 1 ? "un listo" : "listos " + Math.Min(ready, 2), null);
                if (incoming > 0) Tag("en traslado", null);
                Assert.AreEqual(depot.Status == DepotStatus.Planned && garrison == 0 && incoming == 0
                    ? string.Empty
                    : "GUARNICIÓN " + garrison + "/" + def.Garrison + ": " + Garrisons.Composition(fleet, depot.Node) + (garrison > 0 ? " · " + ready + (ready == 1 ? " LISTO" : " LISTOS") : string.Empty)
                        + (incoming > 0 ? " · " + incoming + " EN TRASLADO" : string.Empty), row.GarrisonText, w + "guarnición");
                if (depot.Operational)
                {
                    Tag(depot.ConvoysIn == 1 ? "un convoy recibido" : "convoyes recibidos " + Math.Min(depot.ConvoysIn, 2), null);
                    Tag(depot.ConvoysOut == 1 ? "un convoy expedido" : "convoyes expedidos " + Math.Min(depot.ConvoysOut, 2), null);
                    Tag(Math.Round(depot.AmmoLoaded) == 1 ? "una caja" : depot.AmmoLoaded > 0 ? "cajas" : "sin cajas", null);
                }

                Assert.AreEqual(depot.Operational
                    ? "RECIBIDO " + FleetSystem.Tonnes(depot.ReceivedKg) + " EN " + depot.ConvoysIn + (depot.ConvoysIn == 1 ? " CONVOY" : " CONVOYES") + " · EXPEDIDO "
                        + FleetSystem.Tonnes(depot.ShippedKg) + " EN " + depot.ConvoysOut + (depot.ConvoysOut == 1 ? " CONVOY" : " CONVOYES") + " · " + FleetSystem.L(depot.FuelPumped)
                        + " L REPOSTADOS · " + Whole(depot.AmmoLoaded) + (Math.Round(depot.AmmoLoaded) == 1 ? " CAJA A LAS ESCOLTAS" : " CAJAS A LAS ESCOLTAS")
                    : string.Empty, row.RecordText, w + "registro");
                var alert = new System.Text.StringBuilder();
                if (depot.Operational && depot.DryAlerted) alert.Append(Tag("sin gasóleo", "SIN GASÓLEO PARA LA GUARNICIÓN"));
                if (depot.Operational && depot.AmmoAlerted) alert.Append(alert.Length > 0 ? " · " : string.Empty).Append(Tag("sin munición", "SIN MUNICIÓN PARA LAS ESCOLTAS"));
                if (depot.Operational && depot.DryAlerted && depot.AmmoAlerted) Tag("dos alertas", null);
                Assert.AreEqual(alert.ToString(), row.AlertText, w + "alerta");
                double keepLiters = DepotModel.GarrisonReserve(fleet, depot.Node);
                Assert.AreEqual(keepLiters, row.KeepLiters, 1e-9, w);

                string SupplyBefore(bool owned, bool isReady, string noStock, string noOwned, string noReady, string noRoom)
                {
                    if (!depot.Operational) return NotReadyBefore(depot);
                    if (full) return Tag("demasiados convoyes", "DEMASIADOS CONVOYES EN MARCHA");
                    if (!reachable) return "SIN RUTA TERRESTRE";
                    if (!owned) return noOwned;
                    if (!isReady) return noReady;
                    if (noStock.Length > 0) return noStock;
                    return noRoom;
                }

                bool palletRoom = dock == null || dock.Rules.Any(r => depot.Stock.Free(r.Pallet) >= 1);
                string pallets = SupplyBefore(generalOwned, generalReady, basePallets > 0 ? string.Empty : "SIN PALÉS EN EL MUELLE",
                    "SIN VEHÍCULOS DE CARGA", "SIN VEHÍCULOS DE CARGA LISTOS EN BASE CENTRAL", palletRoom ? string.Empty : "DEPÓSITO LLENO DE PALÉS");
                Tag("tronco de palés: " + (pallets.Length == 0 ? "sale" : pallets.StartsWith("OBRA EN CURSO ", StringComparison.Ordinal) ? "obra en curso" : pallets), null);
                Assert.AreEqual(pallets, row.SupplyPalletsBlock, w + "tronco de palés");
                string fuel = !fleet.HasFuelItem ? "SIN COMBUSTIBLE EN CATÁLOGO"
                    : SupplyBefore(tankerOwned, tankerReady, baseLiters > 0 ? string.Empty : "GASÓLEO DE BASE CENTRAL POR DEBAJO DE LA RESERVA",
                        "SIN CISTERNAS EN EL PARQUE", "SIN CISTERNAS LISTAS EN BASE CENTRAL",
                        depot.Stock.Free(fleet.FuelItem) >= 1 ? string.Empty : "TANQUES DEL DEPÓSITO LLENOS");
                Tag("cisterna: " + (fuel.Length == 0 ? "sale" : fuel.StartsWith("OBRA EN CURSO ", StringComparison.Ordinal) ? "obra en curso" : fuel), null);
                Assert.AreEqual(fuel, row.SupplyFuelBlock, w + "cisterna");

                bool room = garrison + incoming < def.Garrison;
                foreach (StationKind kind in StationKinds)
                {
                    string common = !depot.Operational ? NotReadyBefore(depot) : full ? "DEMASIADOS CONVOYES EN MARCHA" : !reachable ? "SIN RUTA TERRESTRE" : string.Empty;
                    string station = common.Length > 0 ? common
                        : !room ? Tag("guarnición completa", "GUARNICIÓN COMPLETA (" + (garrison + incoming) + "/" + def.Garrison + ")")
                        : StationUnitCommand.Pick(fleet, null, kind) == null ? Tag("sin " + kind + " en BC", "SIN " + DepotModel.KindLabel(kind) + " LISTO EN BASE CENTRAL")
                        : Tag("destacar " + kind, string.Empty);
                    Assert.AreEqual(station, row.StationBlock(kind), w + "destacar " + kind);
                    string withdraw = common.Length > 0 ? common
                        : StationUnitCommand.Pick(fleet, depot.Node, kind) == null ? Tag("sin " + kind + " en el depósito", "SIN " + DepotModel.KindLabel(kind) + " LISTO EN " + depot.Callsign)
                        : Tag("replegar " + kind, string.Empty);
                    Assert.AreEqual(withdraw, row.WithdrawBlock(kind), w + "replegar " + kind);
                }

                int local = depot.Operational ? ConvoyPlanner.ComposePallets(state.Catalog, fleet, depot.Stock, dock, convoys.PalletsPerConvoy, serials, cargo, depot.Node) : 0;
                double available = depot.Operational && fleet.HasFuelItem ? Math.Max(0, depot.Stock.Get(fleet.FuelItem) - keepLiters) : 0;
                double liters = available > 0 ? ConvoyPlanner.ComposeFuel(fleet, available, fleet.FuelItem, convoys.LitersPerTanker, serials, cargo, depot.Node) : 0;
                bool localGeneral = AnyReadyBefore(fleet, CargoRestriction.General, depot.Node);
                bool localTanker = AnyReadyBefore(fleet, CargoRestriction.LiquidOnly, depot.Node);
                Assert.AreEqual(_outpostPlans[i].Length, row.Outposts.Count, w + "puestos");
                for (int o = 0; o < row.Outposts.Count; o++)
                {
                    DepotOutpostRow outpost = row.Outposts[o];
                    RouteNodeDefinition node = DepotState.Served(state.Catalog, depot.Node).Where(n => n.Sector != null).ElementAt(o);
                    SectorDefinition sector = node.Sector;
                    string ow = w + sector.Callsign + " ";
                    Assert.AreEqual(sector.Callsign + " · " + sector.Name, outpost.Name, ow + "nombre");
                    RoutePlan op = _outpostPlans[i][o];
                    bool opReachable = op != null && op.Reachable;
                    if (opReachable)
                    {
                        double risk = ConvoyHazards.RoundTrip(ConvoyHazards.PathRisk(network, op.Legs));
                        bool high = ConvoyHazards.HighRiskTrip(risk);
                        Assert.AreEqual(op.Path + " · " + Whole(op.DistanceKm) + " KM · " + FleetSystem.Hours(op.Hours * 60) + " DE MARCHA", outpost.RouteText, ow + "ruta");
                        Assert.AreEqual("RIESGO DE CONTACTO " + RouteNetworkSystem.Percent(risk) + " IDA Y VUELTA · " + phase
                            + (high ? (ConvoyModel.PolicyApplies(convoys.EscortPolicy, risk) ? Tag("escolta si hay", " · ESCOLTA DE " + depot.Callsign + " SI HAY LISTA") : Tag("escolta recomendada", " · ESCOLTA RECOMENDADA")) : Tag("riesgo bajo", string.Empty)),
                            outpost.RiskText, ow + "riesgo");
                    }
                    else
                    {
                        Assert.AreEqual(Tag("puesto sin ruta", "SIN RUTA TERRESTRE DESDE " + depot.Callsign), outpost.RouteText, ow + "ruta");
                        Assert.AreEqual(string.Empty, outpost.RiskText, ow + "riesgo");
                    }

                    Stockpile there = convoys.Depot(sector);
                    var sb = new System.Text.StringBuilder("DEPÓSITO DEL PUESTO: ");
                    double boxes = 0;
                    if (there != null && dock != null)
                    {
                        for (int r = 0; r < dock.Rules.Count; r++) boxes += there.Get(dock.Rules[r].Box);
                    }

                    sb.Append(Whole(boxes)).Append(" CAJAS");
                    if (there != null && fleet.HasFuelItem) sb.Append(" · ").Append(FleetSystem.L(there.Get(fleet.FuelItem))).Append(" L");
                    ItemId parts;
                    if (there != null && economy.Catalog.TryGet(ItemKeys.SpareParts, out parts) && there.Get(parts) >= 1)
                    {
                        sb.Append(" · ").Append(Whole(there.Get(parts))).Append(" LOTES DE REPUESTOS");
                        Tag("repuestos en el puesto", null);
                    }

                    Assert.AreEqual(sb.ToString(), outpost.StockText, ow + "existencias");
                    string common = !depot.Operational ? NotReadyBefore(depot) : full ? "DEMASIADOS CONVOYES EN MARCHA" : !opReachable ? "SIN RUTA TERRESTRE" : string.Empty;
                    string palletBlock = common.Length > 0 ? common
                        : !localGeneral ? "SIN VEHÍCULOS DE CARGA LISTOS EN " + depot.Callsign
                        : local <= 0 ? "SIN PALÉS EN EL DEPÓSITO" : string.Empty;
                    string fuelBlock = !fleet.HasFuelItem ? "SIN COMBUSTIBLE EN CATÁLOGO"
                        : common.Length > 0 ? common
                        : !localTanker ? "SIN CISTERNAS LISTAS EN " + depot.Callsign
                        : liters <= 0 ? "GASÓLEO DEL DEPÓSITO POR DEBAJO DE LA RESERVA DE LA GUARNICIÓN" : string.Empty;
                    Tag("palés al puesto: " + (palletBlock.Length == 0 ? "salen" : palletBlock.StartsWith("OBRA EN CURSO ", StringComparison.Ordinal) ? "obra en curso" : palletBlock.Replace(depot.Callsign, "X")), null);
                    Tag("gasóleo al puesto: " + (fuelBlock.Length == 0 ? "sale" : fuelBlock.StartsWith("OBRA EN CURSO ", StringComparison.Ordinal) ? "obra en curso" : fuelBlock.Replace(depot.Callsign, "X")), null);
                    Assert.AreEqual(palletBlock, outpost.PalletBlock, ow + "palés");
                    Assert.AreEqual(fuelBlock, outpost.FuelBlock, ow + "gasóleo");
                }

                stationed += fleet.StationedCount(depot.Node);
                received += depot.ReceivedKg;
                shipped += depot.ShippedKg;
                pumped += depot.FuelPumped;
            }

            int operational = state.OperationalCount;
            int building = state.Depots.Count(d => d.Status == DepotStatus.Building);
            Tag(operational == 1 ? "un operativo" : "operativos " + Math.Min(operational, 2), null);
            Tag(building > 0 ? "obras en curso" : "sin obras", null);
            Tag(stationed == 1 ? "un destacado" : "destacados " + Math.Min(stationed, 2), null);
            Tag(state.TotalBuilt == 1 ? "una obra terminada" : "obras terminadas " + Math.Min(state.TotalBuilt, 2), null);
            Assert.AreEqual("DEPÓSITOS AVANZADOS: " + operational + "/" + state.Depots.Count + (operational == 1 ? " OPERATIVO" : " OPERATIVOS")
                + (building > 0 ? " · " + building + " EN OBRA" : string.Empty) + " · " + stationed + (stationed == 1 ? " VEHÍCULO DESTACADO" : " VEHÍCULOS DESTACADOS"), m.StatusText, where + " situación");
            Assert.AreEqual("ABASTECIMIENTO DESDE BASE CENTRAL: " + convoys.PalletsPerConvoy + " PALÉS POR CONVOY · " + FleetSystem.L(convoys.LitersPerTanker)
                + " L POR CISTERNA · RESERVA DEL PARQUE " + FleetSystem.L(keep) + " L", m.OrderText, where + " abastecimiento");
            Assert.AreEqual("EN CAMPAÑA: " + state.TotalBuilt + (state.TotalBuilt == 1 ? " OBRA TERMINADA · " : " OBRAS TERMINADAS · ") + FleetSystem.Tonnes(received)
                + " RECIBIDAS · " + FleetSystem.Tonnes(shipped) + " EXPEDIDAS · " + FleetSystem.L(pumped) + " L REPOSTADOS A GUARNICIONES", m.SummaryText, where + " resumen");
        }
    }

    /// <summary>La composición de palés y de cajas sueltas de la 0.0.96 antes de sus listas de trabajo, tal cual.</summary>
    internal static class ConvoyCompositionBefore
    {
        public static int ComposePallets(GameCatalog catalog, FleetState fleet, Stockpile stock, DockState dock, int wanted, List<int> serials, List<ConvoyLoad> cargo,
            RouteNodeDefinition home = null, int[] quota = null, IReadOnlyList<ConvoyLoad> extras = null)
        {
            serials.Clear();
            cargo.Clear();
            if (catalog == null || fleet == null || stock == null || dock == null || wanted <= 0) return 0;
            List<ConvoyLoad> loose = null;
            if (extras != null)
            {
                for (int i = 0; i < extras.Count; i++)
                {
                    double have = Math.Floor(stock.Get(extras[i].Item) + 1e-9);
                    double amount = Math.Min(Math.Floor(extras[i].Amount + 1e-9), have);
                    if (amount < 1) continue;
                    if (loose == null) loose = new List<ConvoyLoad>();
                    loose.Add(new ConvoyLoad(extras[i].Item, amount));
                }
            }

            // Sin carga suelta hace falta al menos un palé y una posición de carga: si no, no hay convoy y
            // se sale sin crear listas (las órdenes permanentes reintentan con el muelle vacío; 0.0.96).
            if (loose == null && (TotalAvailable(stock, dock, quota) < 1 || Lift(fleet, home) < 1)) return 0;

            var candidates = new List<FleetUnit>();
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                FleetUnit u = fleet.Units[i];
                if (u.Ready && u.StationedAt(home) && ConvoyPlanner.CarriesPacked(u.Definition)) candidates.Add(u);
            }

            candidates.Sort((a, b) => a.Definition.CargoSlots != b.Definition.CargoSlots ? b.Definition.CargoSlots.CompareTo(a.Definition.CargoSlots) : a.Serial.CompareTo(b.Serial));
            int lift = 0;
            for (int i = 0; i < candidates.Count; i++) lift += candidates[i].Definition.CargoSlots;
            var available = new int[dock.Rules.Count];
            int total = 0;
            for (int r = 0; r < dock.Rules.Count; r++)
            {
                available[r] = Available(stock, dock, quota, r);
                total += available[r];
            }

            int target = Math.Min(wanted, Math.Min(total, lift));
            var units = new List<FleetUnit>();
            int floor = loose != null ? 0 : 1;
            for (; target >= floor; target--)
            {
                var take = new int[dock.Rules.Count];
                int picked = 0;
                while (picked < target)
                {
                    bool any = false;
                    for (int r = 0; r < dock.Rules.Count && picked < target; r++)
                    {
                        if (take[r] >= available[r]) continue;
                        take[r]++;
                        picked++;
                        any = true;
                    }

                    if (!any) break;
                }

                // Con carga suelta (repuestos; 0.0.33) se prueba primero con ella y después sin ella.
                for (int withLoose = loose != null ? 1 : 0; withLoose >= 0; withLoose--)
                {
                    if (target == 0 && withLoose == 0) break;
                    cargo.Clear();
                    for (int r = 0; r < dock.Rules.Count; r++)
                    {
                        if (take[r] > 0) cargo.Add(new ConvoyLoad(dock.Rules[r].Pallet, take[r]));
                    }

                    if (withLoose == 1) cargo.AddRange(loose);
                    if (!Fit(catalog, candidates, units, cargo, target == 0)) continue;
                    for (int i = 0; i < units.Count; i++) serials.Add(units[i].Serial);
                    return target;
                }
            }

            cargo.Clear();
            return 0;
        }

        private static int Available(Stockpile stock, DockState dock, int[] quota, int r)
        {
            int have = (int)Math.Floor(stock.Get(dock.Rules[r].Pallet) + 1e-9);
            if (quota == null) return have;
            return r < quota.Length ? Math.Max(0, Math.Min(have, quota[r])) : 0;
        }

        private static int TotalAvailable(Stockpile stock, DockState dock, int[] quota)
        {
            int total = 0;
            for (int r = 0; r < dock.Rules.Count; r++) total += Available(stock, dock, quota, r);
            return total;
        }

        private static int Lift(FleetState fleet, RouteNodeDefinition home)
        {
            int lift = 0;
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                FleetUnit u = fleet.Units[i];
                if (u.Ready && u.StationedAt(home) && ConvoyPlanner.CarriesPacked(u.Definition)) lift += u.Definition.CargoSlots;
            }

            return lift;
        }

        public static int ComposeLoose(GameCatalog catalog, FleetState fleet, Stockpile stock, IReadOnlyList<ItemId> items, int maxBoxes, List<int> serials,
            List<ConvoyLoad> cargo, RouteNodeDefinition home = null, IReadOnlyList<ConvoyLoad> extras = null, IReadOnlyList<int> caps = null)
        {
            serials.Clear();
            cargo.Clear();
            if (catalog == null || fleet == null || stock == null || items == null || items.Count == 0 || maxBoxes <= 0) return 0;
            var candidates = new List<FleetUnit>();
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                FleetUnit u = fleet.Units[i];
                if (u.Ready && u.StationedAt(home) && ConvoyPlanner.CarriesPacked(u.Definition)) candidates.Add(u);
            }

            if (candidates.Count == 0) return 0;
            candidates.Sort((a, b) => a.Definition.CargoSlots != b.Definition.CargoSlots ? b.Definition.CargoSlots.CompareTo(a.Definition.CargoSlots) : a.Serial.CompareTo(b.Serial));
            var available = new int[items.Count];
            int total = 0;
            for (int i = 0; i < items.Count; i++)
            {
                available[i] = (int)Math.Max(0, Math.Floor(stock.Get(items[i]) + 1e-9));
                if (caps != null && i < caps.Count) available[i] = Math.Min(available[i], Math.Max(0, caps[i]));
                total += available[i];
            }

            var loose = new List<ConvoyLoad>();
            if (extras != null)
            {
                for (int i = 0; i < extras.Count; i++)
                {
                    double amount = Math.Min(Math.Floor(extras[i].Amount + 1e-9), Math.Floor(stock.Get(extras[i].Item) + 1e-9));
                    if (amount >= 1) loose.Add(new ConvoyLoad(extras[i].Item, amount));
                }
            }

            var units = new List<FleetUnit>();
            for (int target = Math.Min(total, maxBoxes); target >= 1; target--)
            {
                var take = new int[items.Count];
                int picked = 0;
                while (picked < target)
                {
                    bool any = false;
                    for (int i = 0; i < items.Count && picked < target; i++)
                    {
                        if (take[i] >= available[i]) continue;
                        take[i]++;
                        picked++;
                        any = true;
                    }

                    if (!any) break;
                }

                for (int withLoose = loose.Count > 0 ? 1 : 0; withLoose >= 0; withLoose--)
                {
                    cargo.Clear();
                    for (int i = 0; i < items.Count; i++)
                    {
                        if (take[i] > 0) cargo.Add(new ConvoyLoad(items[i], take[i]));
                    }

                    if (withLoose == 1) cargo.AddRange(loose);
                    if (!Fit(catalog, candidates, units, cargo, true)) continue;
                    for (int i = 0; i < units.Count; i++) serials.Add(units[i].Serial);
                    return picked;
                }
            }

            cargo.Clear();
            return 0;
        }

        private static bool Fit(GameCatalog catalog, List<FleetUnit> candidates, List<FleetUnit> units, List<ConvoyLoad> cargo, bool smallest)
        {
            units.Clear();
            if (smallest)
            {
                for (int i = candidates.Count - 1; i >= 0; i--)
                {
                    units.Clear();
                    units.Add(candidates[i]);
                    if (ConvoyPlanner.Allocate(catalog, units, cargo).Fits) return true;
                }

                units.Clear();
            }

            for (int i = 0; i < candidates.Count; i++)
            {
                units.Add(candidates[i]);
                if (ConvoyPlanner.Allocate(catalog, units, cargo).Fits) break;
            }

            if (!ConvoyPlanner.Allocate(catalog, units, cargo).Fits) return false;

            // Sobra un vehículo si sin él también cabe (empezando por el último añadido).
            for (int i = units.Count - 1; i >= 0 && units.Count > 1; i--)
            {
                FleetUnit removed = units[i];
                units.RemoveAt(i);
                if (!ConvoyPlanner.Allocate(catalog, units, cargo).Fits) units.Insert(i, removed);
            }

            return true;
        }
    }
}
