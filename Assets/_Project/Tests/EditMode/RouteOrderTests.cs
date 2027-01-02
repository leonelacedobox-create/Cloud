using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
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
using Retaguardia.Logistics.Orders;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.33: sostenimiento de los puestos avanzados y órdenes permanentes de ruta.</summary>
    public sealed class RouteOrderTests
    {
        private const string Pn = "sec.north_bridge";
        private const string PnNode = "node.outpost_pn";
        private const string BaseNode = "node.base";

        private GameManager _game;
        private ConvoyState _convoys;
        private FleetState _fleet;
        private OutpostState _outposts;
        private RouteOrderState _orders;
        private EconomyState _eco;
        private DockState _dock;
        private GameCatalog _catalog;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _convoys = _game.Context.Services.Get<ConvoyState>();
            _fleet = _game.Context.Services.Get<FleetState>();
            _outposts = _game.Context.Services.Get<OutpostState>();
            _orders = _game.Context.Services.Get<RouteOrderState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _dock = _game.Context.Services.Get<DockState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private void Grant(string unlock) => _game.Context.Services.Get<UnlockState>().GrantSilently(unlock);

        /// <summary>Constituye el centro de rutas y recibe la dotación del parque (y la de los puestos).</summary>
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

        private Stockpile PnStock => _convoys.Depot(_catalog.Sectors.Require(Pn));

        private Outpost PnOutpost => _outposts.Of(_catalog.Sectors.Require(Pn));

        private static void SetStock(Stockpile stock, ItemId item, double amount)
        {
            if (stock.Capacity(item) < amount) stock.SetCapacity(item, amount);
            stock.SetAmount(item, amount);
        }

        private void SetBase(string key, double amount) => SetStock(_eco.Base, Item(key), amount);

        /// <summary>0.0.86: sin muelle, una orden de palés carga cajas sueltas; vaciar el polvorín deja la orden sin carga.</summary>
        private void NoBoxesAtBase()
        {
            foreach (string box in new[] { ItemKeys.Box9, ItemKeys.Box556, ItemKeys.Box762, ItemKeys.Box127, ItemKeys.BoxAT, ItemKeys.BoxMortar }) SetBase(box, 0);
        }

        private void SetPn(string key, double amount) => SetStock(PnStock, Item(key), amount);

        private void Factor(string stat, double factor) =>
            _game.Context.Modifiers.SetSource("test." + stat, new[] { new StatModifier(stat, ModifierKind.Multiply, factor) });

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

        private double UpkeepOf(SectorDefinition sector, string key)
        {
            double n = 0;
            for (int i = 0; i < sector.Upkeep.Count; i++)
            {
                if (sector.Upkeep[i].Item == Item(key)) n += sector.Upkeep[i].Amount;
            }

            return n;
        }

        private PalletRule Rule(string box) => _dock.Rules.First(r => r.Box == Item(box));

        /// <summary>Alta autorizada de una orden permanente; devuelve la orden registrada.</summary>
        private StandingRouteOrder Create(string origin, string target, ConvoyKind kind, RouteOrderTrigger trigger = RouteOrderTrigger.Threshold)
        {
            CreateRouteOrderCommand cmd = Run(new CreateRouteOrderCommand(origin, target, kind, trigger));
            Assert.AreEqual(StandingOrderResult.Done, cmd.Result);
            return _orders.Find(cmd.Id);
        }

        private StandingOrderResult Configure(StandingRouteOrder o, RouteOrderSetting setting, int steps = 1)
            => Run(new ConfigureRouteOrderCommand(o.Id, setting, steps)).Result;

        // ---------------------------------------------------------------- Sostenimiento

        [Test]
        public void CatalogGivesEachSectorItsDailyUpkeepAndOrdersNeedFifteenServices()
        {
            SectorDefinition pn = _catalog.Sectors.Require(Pn);
            Assert.AreEqual(4, pn.Upkeep.Count);
            Assert.AreEqual(8, UpkeepOf(pn, "box.762"), 1e-9, "0.0.87: asignación de rutina; el gasto de combate medido manda por encima.");
            Assert.AreEqual(3, UpkeepOf(pn, "box.9mm"), 1e-9);
            Assert.AreEqual(30, UpkeepOf(pn, ItemKeys.Fuel), 1e-9);
            Assert.AreEqual(2, UpkeepOf(pn, ItemKeys.SpareParts), 1e-9);
            foreach (SectorDefinition s in _catalog.Sectors) Assert.Greater(s.Upkeep.Count, 0, s.Id);
            Assert.AreEqual(8, UpkeepOf(_catalog.Sectors.Require("sec.east_containment"), "box.mortar"), 1e-9);

            UnlockDefinition unlock = _catalog.Unlocks.Require(RouteOrderState.Unlock);
            Assert.AreEqual(UnlockKind.Feature, unlock.Kind);
            Assert.IsTrue(unlock.Conditions.Any(c => c.Key == LogisticsCounters.ConvoysCompleted && Math.Abs(c.AtLeast - RouteOrderModel.OrdersRequirement) < 1e-9));
            Assert.AreEqual("CONSUMO DE LOS PUESTOS AVANZADOS", StatLabels.NameOf(StatKeys.OutpostUpkeep));
        }

        [Test]
        public void CatalogRejectsUpkeepOutsideSupplyFuelAndPartsNullAmountsAndRepeats()
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Sectors));
            JsonArray entries = doc.GetArray("entries");
            for (int i = 0; i < entries.Count; i++)
            {
                var o = (JsonObject)entries[i];
                if (o.GetString("id") == Pn)
                {
                    o.Set("upkeep", new JsonArray()
                        .Add(new JsonObject().Set("item", "res.scrap").Set("amount", 5.0))
                        .Add(new JsonObject().Set("item", "box.762").Set("amount", 10.0))
                        .Add(new JsonObject().Set("item", "box.762").Set("amount", 10.0)));
                }
                else if (o.GetString("id") == "sec.airfield")
                {
                    o.Set("upkeep", new JsonArray().Add(new JsonObject().Set("item", "res.fuel").Set("amount", 0.0)));
                }
            }

            src.Set(CatalogDocuments.Sectors, JsonWriter.Write(doc));
            var ex = Assert.Throws<CatalogException>(() => CatalogLoader.Load(src));
            StringAssert.Contains("el sostenimiento solo admite", ex.Message);
            StringAssert.Contains("artículo de sostenimiento repetido", ex.Message);
            StringAssert.Contains("consumo de sostenimiento nulo", ex.Message);
        }

        [Test]
        public void HighCommandEndowsThreeDaysAndOutpostsConsumeTheirDailyUpkeep()
        {
            Assert.IsTrue(_outposts.HasUpkeep);
            Assert.IsFalse(_outposts.Initialized, "Sin centro de convoyes no corre el sostenimiento.");
            Minutes(30);
            Assert.AreEqual(0, PnStock.Get(Item("box.762")));
            Form();
            Assert.IsTrue(_outposts.Initialized);
            StringAssert.StartsWith("EL ALTO MANDO ENTREGA LOS PUESTOS AVANZADOS CON 3 DÍAS DE SOSTENIMIENTO", Latest("EL ALTO MANDO ENTREGA").Message);
            StringAssert.Contains("PN 30 L DE COMBUSTIBLE · 2 LOTES DE REPUESTOS · 3 CAJAS 9MM · 8 CAJAS 7.62MM, DF ", Latest("EL ALTO MANDO ENTREGA").Message);
            Assert.AreEqual(24, PnStock.Get(Item("box.762")), 1e-9, "3 días de 8 cajas.");
            Assert.AreEqual(9, PnStock.Get(Item("box.9mm")), 1e-9);
            Assert.AreEqual(6, PnStock.Get(Item(ItemKeys.SpareParts)), 1e-9);
            Assert.AreEqual(90, PnStock.Get(Item(ItemKeys.Fuel)), 1e-9, "Sin gasóleo propio, el combustible de los puestos corre a cargo del Alto Mando.");
            Assert.IsFalse(_outposts.FuelCharged);
            Assert.IsFalse(PnOutpost.LineOf(Item(ItemKeys.Fuel)).Charged);
            Assert.AreEqual(3, PnOutpost.Autonomy(1), 0.01);

            Minutes(1440);
            OutpostUpkeepLine pn762 = PnOutpost.LineOf(Item("box.762"));
            double used762 = 24 - PnStock.Get(Item("box.762"));
            Assert.That(used762, Is.InRange(8 - 1.0001, 13), "Un día de consumo en unidades enteras: la asignación de 8 cajas o el gasto medido de la guarnición, el mayor.");
            Assert.AreEqual(Math.Max(8, pn762.CombatPerDay), PnOutpost.RateOf(pn762, 1), 1e-9);
            Assert.LessOrEqual(PnStock.Get(Item("box.9mm")), 6 + 1.0001);
            Assert.AreEqual(90, PnStock.Get(Item(ItemKeys.Fuel)), 1e-9);
            Assert.AreEqual(4, PnStock.Get(Item(ItemKeys.SpareParts)), 1.0001);
            Assert.AreEqual(PnStock.Get(Item("box.762")) / PnOutpost.RateOf(pn762, 1), PnOutpost.DaysOf(pn762, 1), 1e-9);
            Assert.LessOrEqual(PnOutpost.DaysOf(pn762, 1), 2.05);
            Assert.LessOrEqual(PnOutpost.Autonomy(1), 2.05, "La munición que gasta la guarnición sin sostenimiento asignado también cuenta (0.0.45).");
            Assert.Greater(_outposts.TotalBoxes, 6 * 10, "Un día de los seis puestos: 90 cajas de asignación.");
            Assert.AreEqual(_outposts.TotalBoxes, _game.Context.Counters.Get(LogisticsCounters.OutpostBoxes), 1e-6);
            Assert.AreEqual(_outposts.TotalLiters, _game.Context.Counters.Get(LogisticsCounters.OutpostFuel), 1e-6);
            Assert.AreEqual(0, _outposts.DryDays);
            StringAssert.StartsWith("PARTE DE SOSTENIMIENTO DE PUESTOS: ", Latest("PARTE DE SOSTENIMIENTO").Message);

            Grant("unl.lines.diesel");
            Minutes(1);
            Assert.IsTrue(_outposts.FuelCharged, "Con gasóleo propio, el combustible de los puestos pasa a Base Central.");
            Assert.IsTrue(PnOutpost.LineOf(Item(ItemKeys.Fuel)).Charged);
            StringAssert.StartsWith("GASÓLEO PROPIO AUTORIZADO: EL ALTO MANDO DEJA DE REPONER EL COMBUSTIBLE DE LOS PUESTOS", Latest("GASÓLEO PROPIO AUTORIZADO").Message);
            double fuel = PnStock.Get(Item(ItemKeys.Fuel));
            Minutes(1440);
            Assert.AreEqual(fuel - 30, PnStock.Get(Item(ItemKeys.Fuel)), 1e-6, "Desde entonces se consume por minuto.");
            Assert.AreEqual(_outposts.TotalLiters, _game.Context.Counters.Get(LogisticsCounters.OutpostFuel), 1e-6);
        }

        [Test]
        public void ConsumptionFactorScalesEndowmentAndDailyUpkeep()
        {
            Factor(StatKeys.OutpostUpkeep, 0.5);
            Form();
            Assert.AreEqual(12, PnStock.Get(Item("box.762")), 1e-9, "Dotación de 3 días al consumo reducido.");
            OutpostUpkeepLine l762 = PnOutpost.LineOf(Item("box.762"));
            Assert.AreEqual(4, l762.PerDay * 0.5, 1e-9);
            Minutes(1440);
            Assert.AreEqual(Math.Max(4, l762.CombatPerDay), PnOutpost.RateOf(l762, 0.5), 1e-9, "La asignación reducida o el gasto medido, el mayor.");
            Assert.LessOrEqual(PnStock.Get(Item("box.762")), 8 + 1.0001, "Un día: al menos la asignación reducida de 4 cajas.");
            Assert.AreEqual(45, PnStock.Get(Item(ItemKeys.Fuel)), 1e-9, "Combustible a cargo del Alto Mando hasta el gasóleo propio.");
        }

        [Test]
        public void LowAndDryOutpostRaisesPriorityAlertsAndRestockClearsThem()
        {
            Form();
            ItemId box = Item("box.762");
            SetPn("box.762", 6);
            Minutes(1);
            OutpostUpkeepLine line = PnOutpost.LineOf(box);
            Assert.IsTrue(line.Low);
            LogEntry low = Latest("MENOS DE 1 DÍA");
            Assert.AreEqual(Precedence.Priority, low.Precedence);
            StringAssert.StartsWith("PUESTO PN (PUENTE NORTE) CON 6 CAJAS 7.62MM: MENOS DE 1 DÍA AL CONSUMO DE 8 CAJAS 7.62MM POR DÍA", low.Message);

            SetPn("box.762", 0);
            Until(() => line.Dry, 200, "Una caja cada 3 horas: el puesto se queda seco.");
            LogEntry dry = Latest("AGOTA");
            Assert.AreEqual(Precedence.Priority, dry.Precedence);
            Assert.AreEqual("PUESTO PN (PUENTE NORTE) AGOTA CAJAS 7.62MM: CONSUMO DE 8 CAJAS 7.62MM POR DÍA DESATENDIDO. DESPACHE CONVOY DE INMEDIATO.", dry.Message);
            Minutes(720);
            Assert.GreaterOrEqual(line.Unmet, 4);
            Assert.Greater(_outposts.DryDays, 0);
            Assert.AreEqual(line.Unmet, _game.Context.Counters.Get(LogisticsCounters.OutpostUnmet), 1e-6);

            SetPn("box.762", 36);
            Minutes(1);
            Assert.IsFalse(line.Dry);
            Assert.IsFalse(line.Low, "Más de 1.5 días: sin aviso pendiente.");
            StringAssert.StartsWith("PUESTO PN REPUESTO: 36 CAJAS 7.62MM, 4.5 DÍAS DE CONSUMO", Latest("REPUESTO").Message);
        }

        // ---------------------------------------------------------------- Órdenes: alta y ajuste

        [Test]
        public void OrdersNeedAuthorizationValidNodesNoDuplicatesAndRespectTheCap()
        {
            Form();
            SetBase(ItemKeys.SpareParts, 0);
            NoBoxesAtBase();
            Assert.AreEqual(StandingOrderResult.Locked, Run(new CreateRouteOrderCommand(string.Empty, Pn, ConvoyKind.Pallets)).Result);
            Grant(RouteOrderState.Unlock);
            Assert.AreEqual(StandingOrderResult.WrongNode, Run(new CreateRouteOrderCommand(Pn, "sec.rail_depot", ConvoyKind.Pallets)).Result, "Un puesto no es origen.");
            Assert.AreEqual(StandingOrderResult.WrongNode, Run(new CreateRouteOrderCommand(string.Empty, BaseNode, ConvoyKind.Pallets)).Result, "Base Central no es destino.");
            Assert.AreEqual(StandingOrderResult.WrongNode, Run(new CreateRouteOrderCommand("dep.north", "dep.north", ConvoyKind.Fuel)).Result);
            Assert.AreEqual(StandingOrderResult.Invalid, Run(new CreateRouteOrderCommand(string.Empty, "sec.inexistente", ConvoyKind.Pallets)).Result);

            StandingRouteOrder first = Create(string.Empty, Pn, ConvoyKind.Pallets);
            Assert.AreEqual(1, first.Id);
            Assert.AreEqual("ORDEN 1 (BC › PN · PALÉS)", first.Label);
            Assert.AreEqual(RouteOrderState.DefaultThreshold, first.Threshold, 1e-9);
            Assert.AreEqual(0, first.ReserveLiters);
            StringAssert.StartsWith("ORDEN PERMANENTE REGISTRADA: ORDEN 1 (BC › PN · PALÉS). PALÉS SEGÚN NECESIDAD Y REPUESTOS PARA 7 DÍAS CUANDO EL SUMINISTRO DEL PUESTO BAJE DEL 40 %",
                Latest("ORDEN PERMANENTE REGISTRADA").Message);
            Assert.AreEqual(StandingOrderResult.Duplicate, Run(new CreateRouteOrderCommand(BaseNode, PnNode, ConvoyKind.Pallets)).Result, "Mismo origen, destino y carga.");
            StandingRouteOrder fuel = Create(string.Empty, Pn, ConvoyKind.Fuel);
            Assert.AreEqual(RouteOrderState.DefaultBaseReserve, fuel.ReserveLiters, "Las cisternas de Base Central guardan 200 L.");
            StandingRouteOrder fromDepot = Create("dep.north", Pn, ConvoyKind.Fuel, RouteOrderTrigger.Interval);
            Assert.AreEqual(0, fromDepot.ReserveLiters, "Un depósito guarda los tanques de su guarnición.");
            Assert.AreEqual(RouteOrderTrigger.Interval, fromDepot.Trigger);

            string[] targets = { "sec.rail_depot", "sec.central_hospital", "sec.industrial_zone", "sec.airfield", "sec.east_containment" };
            foreach (string t in targets)
            {
                if (_orders.Orders.Count < RouteOrderState.MaxOrders) Create(string.Empty, t, ConvoyKind.Pallets);
                if (_orders.Orders.Count < RouteOrderState.MaxOrders) Create(string.Empty, t, ConvoyKind.Fuel);
            }

            Assert.AreEqual(RouteOrderState.MaxOrders, _orders.Orders.Count);
            Assert.AreEqual(StandingOrderResult.Full, Run(new CreateRouteOrderCommand("dep.east", Pn, ConvoyKind.Pallets)).Result);
            Assert.AreEqual(StandingOrderResult.Done, Run(new DeleteRouteOrderCommand(first.Id)).Result);
            Assert.AreEqual(StandingOrderResult.NotFound, Run(new DeleteRouteOrderCommand(first.Id)).Result);
            StringAssert.StartsWith("ORDEN PERMANENTE ANULADA: ORDEN 1 (BC › PN · PALÉS) TRAS 0 CONVOYES DESPACHADOS", Latest("ANULADA").Message);
            Assert.AreEqual(RouteOrderState.MaxOrders + 1, Create(string.Empty, Pn, ConvoyKind.Pallets).Id, "Los números no se reutilizan.");
        }

        [Test]
        public void SettingsStepWithinTheirLimitsAndPriorityMovesTheOrder()
        {
            Form();
            Grant(RouteOrderState.Unlock);
            StandingRouteOrder a = Create(string.Empty, Pn, ConvoyKind.Pallets);
            StandingRouteOrder b = Create(string.Empty, Pn, ConvoyKind.Fuel);
            Assert.AreEqual(StandingOrderResult.Done, Configure(a, RouteOrderSetting.Threshold, -10));
            Assert.AreEqual(RouteOrderState.MinThreshold, a.Threshold, 1e-9);
            Assert.AreEqual(StandingOrderResult.NoChange, Configure(a, RouteOrderSetting.Threshold, -1));
            Assert.AreEqual(StandingOrderResult.Done, Configure(a, RouteOrderSetting.Threshold, 20));
            Assert.AreEqual(RouteOrderState.MaxThreshold, a.Threshold, 1e-9);
            Assert.AreEqual("ORDEN 1 (BC › PN · PALÉS): MÍNIMO 90 %.", Latest("MÍNIMO 90").Message);

            Assert.AreEqual(StandingOrderResult.Done, Configure(a, RouteOrderSetting.Interval, -2));
            Assert.AreEqual(3, a.IntervalHours);
            Assert.AreEqual(StandingOrderResult.Done, Configure(a, RouteOrderSetting.Interval, 10));
            Assert.AreEqual(48, a.IntervalHours);
            Assert.AreEqual(StandingOrderResult.Done, Configure(a, RouteOrderSetting.MaxRisk, 3));
            Assert.AreEqual(0.15, a.MaxRisk, 1e-9);
            Assert.AreEqual(StandingOrderResult.Done, Configure(a, RouteOrderSetting.MaxRisk, 50));
            Assert.AreEqual(RouteOrderState.MaxRiskLimit, a.MaxRisk, 1e-9);
            Assert.AreEqual(StandingOrderResult.Done, Configure(a, RouteOrderSetting.MaxRisk, -50));
            Assert.AreEqual(0, a.MaxRisk);
            Assert.AreEqual("ORDEN 1 (BC › PN · PALÉS): SIN LÍMITE DE RIESGO.", Latest("SIN LÍMITE DE RIESGO").Message);
            Assert.AreEqual(StandingOrderResult.Done, Configure(a, RouteOrderSetting.MaxInFlight, 9));
            Assert.AreEqual(RouteOrderState.MaxInFlightLimit, a.MaxInFlight);
            Assert.AreEqual(StandingOrderResult.NoChange, Configure(a, RouteOrderSetting.Reserve, 1), "Una orden de palés no tiene reserva de gasóleo.");
            Assert.AreEqual(StandingOrderResult.Done, Configure(b, RouteOrderSetting.Reserve, 40));
            Assert.AreEqual(RouteOrderState.MaxReserve, b.ReserveLiters, 1e-9);
            Assert.AreEqual("ORDEN 2 (BC › PN · GASÓLEO): RESERVA EN BC 2000 L.", Latest("RESERVA EN BC").Message);

            Assert.AreEqual(StandingOrderResult.Done, Configure(a, RouteOrderSetting.DaylightOnly));
            Assert.IsTrue(a.DaylightOnly);
            Assert.AreEqual(StandingOrderResult.Done, Configure(a, RouteOrderSetting.RequireEscort));
            Assert.IsTrue(a.RequireEscort);
            Assert.AreEqual(StandingOrderResult.Done, Configure(a, RouteOrderSetting.Trigger));
            Assert.AreEqual(RouteOrderTrigger.Interval, a.Trigger);
            Assert.AreEqual(StandingOrderResult.Done, Configure(a, RouteOrderSetting.Active));
            Assert.IsFalse(a.Active);
            Assert.AreEqual("ORDEN 1 (BC › PN · PALÉS): SUSPENDIDA.", Latest(": SUSPENDIDA").Message);

            Assert.AreSame(a, _orders.Orders[0]);
            Assert.AreEqual(StandingOrderResult.NoChange, Configure(a, RouteOrderSetting.Priority, 1), "Ya es la primera.");
            Assert.AreEqual(StandingOrderResult.Done, Configure(b, RouteOrderSetting.Priority, 1));
            Assert.AreSame(b, _orders.Orders[0]);
            Assert.AreEqual("ORDEN 2 (BC › PN · GASÓLEO): PRIORIDAD 1 DE 2.", Latest("PRIORIDAD 1 DE 2").Message);
            Assert.AreEqual(StandingOrderResult.NotFound, Run(new ConfigureRouteOrderCommand(99, RouteOrderSetting.Active)).Result);
        }

        // ---------------------------------------------------------------- Órdenes: disparo y despacho

        [Test]
        public void ThresholdOrderDispatchesNeedBasedPalletsWhenTheOutpostRunsLow()
        {
            Form();
            Grant(RouteOrderState.Unlock);
            PalletRule r762 = Rule("box.762");
            PalletRule r9 = Rule("box.9mm");
            PalletRule r556 = Rule("box.556");
            SetStock(_eco.Base, r762.Pallet, 12);
            SetStock(_eco.Base, r9.Pallet, 12);
            SetStock(_eco.Base, r556.Pallet, 12);
            SetBase(ItemKeys.SpareParts, 50);
            SetPn("box.9mm", 2);
            StandingRouteOrder o = Create(string.Empty, Pn, ConvoyKind.Pallets);
            Minutes(1);
            Assert.AreEqual(RouteOrderHold.None, o.Hold, "PN con 2 cajas de 9MM, el 10 % de 7 días de consumo: la orden vence y despacha.");
            Assert.AreEqual(1, o.Dispatched);
            Convoy c = _convoys.Find(o.LastConvoy);
            Assert.IsNotNull(c);
            Assert.AreEqual(PnNode, c.Target.Id);
            Assert.IsFalse(c.Cargo.Any(l => l.Item == r556.Pallet), "PN no consume 5.56: no se le envía.");
            Assert.AreEqual(14 - 6, c.Cargo.Where(l => l.Item == Item(ItemKeys.SpareParts)).Sum(l => l.Amount), 1e-9, "Repuestos para 7 días de consumo.");
            double p762 = c.Cargo.Where(l => l.Item == r762.Pallet).Sum(l => l.Amount);
            double p9 = c.Cargo.Where(l => l.Item == r9.Pallet).Sum(l => l.Amount);
            Assert.Greater(p762 + p9, 0);
            Assert.LessOrEqual(p762 * r762.BoxesPerPallet, PnStock.Capacity(r762.Box) - 24 + 1e-6, "No se envía más de lo que cabe.");
            Assert.LessOrEqual(p9 * r9.BoxesPerPallet, PnStock.Capacity(r9.Box) - 2 + 1e-6);
            // 0.0.87: cuota por días: palés enteros hasta 7 días del consumo vigente (56 cajas 7.62MM, 21 de 9MM), no hasta llenar el depósito.
            Assert.AreEqual(2, p762, 1e-9, "32 cajas que faltan a 7 días: 2 palés.");
            Assert.AreEqual(1, p9, 1e-9, "19 cajas que faltan a 7 días: 1 palé.");
            Assert.AreEqual("ORDEN 1 (BC › PN · PALÉS): CONVOY " + c.Number + " EN FORMACIÓN POR CAJAS 9MM DE PN AL 10 %, MÍNIMO 40 %.", Latest("EN FORMACIÓN POR").Message);
            Assert.AreEqual("CONVOY " + c.Number + " EN FORMACIÓN PARA PUENTE NORTE (PN): TTE-01 · 3 PALÉS · 8 LOTES DE REPUESTOS (944 KG) · SALIDA EN 17 MIN POR BC › DIN › PN, 18 KM.", Latest(c.Label + " EN FORMACIÓN PARA").Message, "El parte de formación, palabra por palabra como antes de componerse en un búfer (0.0.96).");
            Assert.AreEqual(1, _game.Context.Counters.Get(LogisticsCounters.OrdersDispatched));

            Minutes(1);
            Assert.Greater(o.Fill, 0.1, "Lo que va en camino cuenta para el mínimo.");
            Assert.AreEqual(1, o.Dispatched, "Un convoy en marcha a la vez.");
            Assert.That(o.Hold, Is.EqualTo(RouteOrderHold.InFlight).Or.EqualTo(RouteOrderHold.NotDue));
            Until(() => c.Phase == ConvoyPhase.Return, 240, "Descarga en PN.");
            Assert.Greater(PnStock.Get(r9.Box), 2 + r9.BoxesPerPallet - 1);
            CollectionAssert.DoesNotContain(o.Convoys, c.Number, "El convoy de regreso deja de contar para la orden.");
        }

        [Test]
        public void IntervalOrderServesOnScheduleRegardlessOfStock()
        {
            Form();
            Grant(RouteOrderState.Unlock);
            PalletRule r762 = Rule("box.762");
            SetStock(_eco.Base, r762.Pallet, 24);
            SetPn("box.9mm", PnStock.Capacity(Item("box.9mm")));
            StandingRouteOrder o = Create(string.Empty, Pn, ConvoyKind.Pallets, RouteOrderTrigger.Interval);
            Minutes(1);
            Assert.AreEqual(1, o.Dispatched, "Vence al registrarse.");
            Assert.AreEqual(o.LastDispatch + 6 * 60, o.NextDue);
            Assert.AreEqual("ORDEN 1 (BC › PN · PALÉS): CONVOY " + o.LastConvoy + " EN FORMACIÓN POR SERVICIO CADA 6 H.", Latest("EN FORMACIÓN POR").Message);
            Minutes(120);
            Assert.AreEqual(RouteOrderHold.NotDue, o.Hold);
            Assert.AreEqual(StandingOrderResult.Done, Configure(o, RouteOrderSetting.Interval, -4));
            Assert.AreEqual(1, o.IntervalHours);
            SetPn("box.762", 0);
            Minutes(1);
            Assert.AreEqual(2, o.Dispatched, "Acortado el intervalo, el servicio ya está vencido.");
            long second = o.LastDispatch;
            Assert.AreEqual(second + 60, o.NextDue);
            Minutes(30);
            Assert.AreEqual(2, o.Dispatched);
            SetPn("box.762", 0);
            SetStock(_eco.Base, r762.Pallet, 24);
            Until(() => o.Dispatched == 3, 120, "Servicio a la hora o al descargar el convoy anterior.");
            Assert.GreaterOrEqual(o.LastDispatch, second + 60, "No sale antes de la hora del servicio.");

            Until(() => o.Convoys.Count == 0, 120, "El convoy descarga.");
            SetPn("box.762", PnStock.Capacity(Item("box.762")));
            SetPn("box.9mm", PnStock.Capacity(Item("box.9mm")));
            SetPn(ItemKeys.SpareParts, PnStock.Capacity(Item(ItemKeys.SpareParts)));
            // Calibres de las armas de dotación sin asignación (0.0.45): también a tope.
            foreach (OutpostUpkeepLine line in PnOutpost.Lines.Where(l => l.CombatOnly)) SetStock(PnStock, line.Item, PnStock.Capacity(line.Item));
            long due = o.NextDue;
            Until(() => _orders.Minute >= due + 1, 120, "Vence el servicio siguiente.");
            Assert.AreEqual(3, o.Dispatched, "Puesto lleno: no sale convoy.");
            Assert.AreEqual(RouteOrderHold.NotDue, o.Hold);
            Assert.AreEqual("ORDEN 1 (BC › PN · PALÉS): SERVICIO OMITIDO, PUESTO PN SIN HUECO PARA LOS CALIBRES QUE CONSUME. PRÓXIMO EN 1 H.", Latest("SERVICIO OMITIDO").Message);
            Assert.Greater(o.NextDue, _orders.Minute + 50);
        }

        [Test]
        public void ConditionsHoldTheOrderWithTheirReasonAndEscalateAfterSixHours()
        {
            Form();
            Grant(RouteOrderState.Unlock);
            SetBase(ItemKeys.SpareParts, 0);
            NoBoxesAtBase();
            SetPn("box.9mm", 2);
            StandingRouteOrder o = Create(string.Empty, Pn, ConvoyKind.Pallets);
            Minutes(1);
            Assert.AreEqual(RouteOrderHold.Refused, o.Hold, "Sin muelle y sin cajas en el polvorín.");
            Assert.AreEqual("SIN CAJAS DE LOS CALIBRES QUE CONSUME EL PUESTO EN BC", o.HoldDetail);
            Assert.AreEqual("ORDEN 1 (BC › PN · PALÉS) EN ESPERA: SIN CAJAS DE LOS CALIBRES QUE CONSUME EL PUESTO EN BC.", Latest("EN ESPERA").Message);
            Assert.AreEqual(1, o.Refusals);
            long attempt = o.LastAttempt;
            Minutes(5);
            Assert.AreEqual(attempt, o.LastAttempt, "Reintento cada 10 minutos.");
            Minutes(6);
            Assert.Greater(o.LastAttempt, attempt);
            Assert.AreEqual(1, o.Refusals, "Una negativa por episodio: el reintento con el mismo motivo no cuenta.");
            Assert.AreEqual(1, _orders.TotalRefused);
            Assert.IsFalse(o.Escalated);
            Until(() => o.Escalated, 6 * 60 + 2, "Aviso prioritario a las 6 h vencida.");
            LogEntry esc = Latest("VENCIDA Y SIN CUMPLIR");
            Assert.AreEqual(Precedence.Priority, esc.Precedence);
            Assert.AreEqual("ORDEN 1 (BC › PN · PALÉS) VENCIDA Y SIN CUMPLIR DESDE HACE 6 H: SIN CAJAS DE LOS CALIBRES QUE CONSUME EL PUESTO EN BC. EL PUESTO PN SIGUE CONSUMIENDO.", esc.Message);

            SetStock(_eco.Base, Rule("box.9mm").Pallet, 12);
            Factor(StatKeys.LogisticsRisk, 30);
            Assert.AreEqual(StandingOrderResult.Done, Configure(o, RouteOrderSetting.MaxRisk, 1));
            Minutes(11);
            Assert.AreEqual(RouteOrderHold.Risk, o.Hold);
            Assert.Greater(o.Risk, 0.05);
            StringAssert.EndsWith("SOBRE EL LÍMITE DE 5 %", o.HoldDetail);
            Assert.AreEqual(StandingOrderResult.Done, Configure(o, RouteOrderSetting.MaxRisk, -1));
            Assert.AreEqual(StandingOrderResult.Done, Configure(o, RouteOrderSetting.RequireEscort));
            Minutes(1);
            Assert.AreEqual(RouteOrderHold.NoEscort, o.Hold, "Sin escoltas en el parque.");
            Assert.AreEqual("NINGUNA ESCOLTA LISTA EN BC", o.HoldDetail);
            Assert.AreEqual(StandingOrderResult.Done, Configure(o, RouteOrderSetting.RequireEscort));
            Assert.AreEqual(StandingOrderResult.Done, Configure(o, RouteOrderSetting.Active));
            Minutes(1);
            Assert.AreEqual(RouteOrderHold.Suspended, o.Hold);
            Assert.AreEqual(0, o.Dispatched);
            Assert.AreEqual(StandingOrderResult.Done, Configure(o, RouteOrderSetting.Active));
            Minutes(1);
            Assert.AreEqual(RouteOrderHold.None, o.Hold, "Sin condiciones pendientes: despacha.");
            Assert.AreEqual(1, o.Dispatched);
            Assert.GreaterOrEqual(_game.Context.Counters.Get(LogisticsCounters.OrdersHeld), 3);
        }

        [Test]
        public void HeldOrdersKeepTheirReasonTextAcrossEvaluationsAndRetries()
        {
            Form();
            Grant(RouteOrderState.Unlock);
            SetBase(ItemKeys.SpareParts, 0);
            NoBoxesAtBase();
            // 0.0.88 de la base: el llenado se mide en días de consumo; con 2 cajas de 9MM en PN la orden vence.
            SetPn("box.9mm", 2);
            StandingRouteOrder o = Create(string.Empty, Pn, ConvoyKind.Pallets);
            Minutes(1);
            Assert.AreEqual("SIN CAJAS DE LOS CALIBRES QUE CONSUME EL PUESTO EN BC", o.HoldDetail, "Sin muelle y sin cajas en el polvorín.");
            string refused = o.HoldDetail;
            long attempt = o.LastAttempt;
            Minutes(2 * RouteOrderState.RetryMinutes + 1);
            Assert.Greater(o.LastAttempt, attempt, "Reintenta el despacho.");
            Assert.AreSame(refused, o.HoldDetail, "Mismo motivo en los reintentos: el texto no se vuelve a componer.");
            Assert.AreEqual(1, o.Refusals);

            SetStock(_eco.Base, Rule("box.9mm").Pallet, 12);
            Assert.AreEqual(StandingOrderResult.Done, Configure(o, RouteOrderSetting.RequireEscort));
            Until(() => o.Hold == RouteOrderHold.NoEscort, RouteOrderState.RetryMinutes + 2, "Sin escoltas en el parque.");
            string noEscort = o.HoldDetail;
            double held = _game.Context.Counters.Get(LogisticsCounters.OrdersHeld);
            Minutes(5);
            Assert.AreEqual("NINGUNA ESCOLTA LISTA EN BC", o.HoldDetail);
            Assert.AreSame(noEscort, o.HoldDetail, "Evaluada cada minuto sin componer el texto.");
            Assert.AreEqual(held, _game.Context.Counters.Get(LogisticsCounters.OrdersHeld), 1e-9, "Sin cambio de motivo no hay nueva espera.");

            Assert.AreEqual(StandingOrderResult.Done, Configure(o, RouteOrderSetting.RequireEscort));
            Factor(StatKeys.LogisticsRisk, 30);
            Assert.AreEqual(StandingOrderResult.Done, Configure(o, RouteOrderSetting.MaxRisk, 1));
            Until(() => o.Hold == RouteOrderHold.Risk, 2, "Riesgo de contacto sobre el límite.");
            string risk = o.HoldDetail;
            StringAssert.StartsWith("RIESGO DE CONTACTO ", risk);
            StringAssert.EndsWith(" % SOBRE EL LÍMITE DE 5 %", risk);
            int same = 0;
            for (int i = 0; i < 5; i++)
            {
                Minutes(1);
                Assert.AreEqual(RouteOrderHold.Risk, o.Hold);
                // El riesgo puede moverse de un minuto a otro; con el mismo porcentaje redondeado, el texto es el mismo objeto.
                if (o.HoldDetail == risk)
                {
                    Assert.AreSame(risk, o.HoldDetail, "Mismo porcentaje: el texto no se vuelve a componer.");
                    same++;
                }

                risk = o.HoldDetail;
            }

            Assert.Greater(same, 0);
        }

        [Test]
        public void PalletQuotaCanBeWrittenIntoAReusedBuffer()
        {
            Form();
            RouteNodeDefinition pn = _catalog.RouteNodes.Require(PnNode);
            int[] fresh = RouteOrderSystem.Gauge.PalletQuota(_convoys, _dock, pn, _outposts);
            Assert.IsNotNull(fresh);
            Assert.Greater(fresh.Sum(), 0, "PN tiene hueco para los calibres que consume.");
            Assert.IsTrue(fresh.Contains(0), "Y ningún cupo para los que no consume.");
            int[] buffer = Enumerable.Repeat(-7, fresh.Length).ToArray();
            int[] reused = RouteOrderSystem.Gauge.PalletQuota(_convoys, _dock, pn, _outposts, buffer);
            Assert.AreSame(buffer, reused, "Tabla de la medida: se reutiliza.");
            CollectionAssert.AreEqual(fresh, reused, "El mismo cupo que en una tabla nueva, con las casillas sin cupo a cero.");
            int[] other = RouteOrderSystem.Gauge.PalletQuota(_convoys, _dock, pn, _outposts, new int[fresh.Length + 1]);
            CollectionAssert.AreEqual(fresh, other, "Tabla de otra medida: se usa una nueva.");
        }

        [Test]
        public void PalletOrderFiresWhenSparePartsRunLowAndSendsThemAlone()
        {
            Form();
            Grant(RouteOrderState.Unlock);
            SetPn("box.762", 400);
            SetPn("box.9mm", 400);
            SetPn(ItemKeys.SpareParts, 1);
            SetBase(ItemKeys.SpareParts, 0);
            NoBoxesAtBase();
            StandingRouteOrder o = Create(string.Empty, Pn, ConvoyKind.Pallets);
            Minutes(1);
            Assert.Greater(o.Fill, o.Threshold, "Cajas sobradas.");
            Assert.AreEqual(RouteOrderHold.Refused, o.Hold, "Vence por repuestos para menos de 1 día.");
            Assert.AreEqual("SIN REPUESTOS EN BC PARA PN", o.HoldDetail);

            SetBase(ItemKeys.SpareParts, 50);
            Until(() => o.Dispatched == 1, 11, "Reintento con repuestos en Base Central.");
            Assert.AreEqual(1, o.Refusals);
            Convoy c = _convoys.Find(o.LastConvoy);
            Assert.AreEqual(1, c.Cargo.Count, "Sin palés que enviar: los repuestos salen solos.");
            Assert.AreEqual(Item(ItemKeys.SpareParts), c.Cargo[0].Item);
            Assert.AreEqual(13, c.Cargo[0].Amount, 1e-9, "Hasta 7 días de 2 lotes.");
            Assert.AreEqual(1, c.Serials.Count());
            int smallest = _fleet.Units.Where(u => ConvoyPlanner.CarriesPacked(u.Definition)).Min(u => u.Definition.CargoSlots);
            Assert.AreEqual(smallest, _fleet.Unit(c.Serials.First()).Definition.CargoSlots, "En el vehículo menor que la lleva.");
            Assert.AreEqual("ORDEN 1 (BC › PN · PALÉS): CONVOY " + c.Number + " EN FORMACIÓN POR REPUESTOS DE PN PARA 0.5 DÍAS, MÍNIMO 1 DÍA.", Latest("EN FORMACIÓN POR").Message);
            Assert.AreEqual("CONVOY " + c.Number + " EN FORMACIÓN PARA PUENTE NORTE (PN): LIG-02 · 13 LOTES DE REPUESTOS (52 KG) · SALIDA EN 15 MIN POR BC › DIN › PN, 18 KM.", Latest(c.Label + " EN FORMACIÓN PARA").Message);
            Until(() => c.Phase == ConvoyPhase.Return, 240, "Descarga en PN.");
            Assert.Greater(PnStock.Get(Item(ItemKeys.SpareParts)), 13);
        }

        [Test]
        public void DaylightOnlyOrderWaitsForDawnAndDepotOrderWaitsForTheWorks()
        {
            Form();
            Grant(RouteOrderState.Unlock);
            SetStock(_eco.Base, Rule("box.9mm").Pallet, 12);
            SetPn("box.9mm", 2);
            StandingRouteOrder depot = Create("dep.north", Pn, ConvoyKind.Pallets);
            StandingRouteOrder o = Create(string.Empty, Pn, ConvoyKind.Pallets);
            Assert.AreEqual(StandingOrderResult.Done, Configure(o, RouteOrderSetting.DaylightOnly));
            Assert.AreEqual(StandingOrderResult.Done, Configure(o, RouteOrderSetting.Active));
            Minutes(1);
            Assert.AreEqual(RouteOrderHold.Closed, depot.Hold);
            Assert.AreEqual("DEPÓSITO AVANZADO DE DIN NO OPERATIVO", depot.HoldDetail);
            RouteNetworkState network = _game.Context.Services.Get<RouteNetworkState>();
            Until(() => network.Phase == DayPhase.Night, 24 * 60, "Llega la noche.");
            Assert.AreEqual(StandingOrderResult.Done, Configure(o, RouteOrderSetting.Active));
            Minutes(1);
            Assert.AreEqual(RouteOrderHold.Night, o.Hold);
            Assert.AreEqual("SALIDA SOLO DE DÍA", o.HoldDetail);
            Until(() => network.Phase != DayPhase.Night, 12 * 60, "Amanece.");
            Minutes(1);
            Assert.AreEqual(1, o.Dispatched, "Sale al amanecer.");
        }

        [Test]
        public void FuelOrderFillsOnlyTheRoomAndNeverDrainsTheReserve()
        {
            Form();
            Grant(RouteOrderState.Unlock);
            Grant("unl.lines.diesel");
            _eco.Base.SetCapacity(Item(ItemKeys.Scrap), 5000);
            SetBase(ItemKeys.Scrap, 5000);
            SetBase(ItemKeys.SpareParts, 100);
            _eco.Base.SetCapacity(Item(ItemKeys.Fuel), 8000);
            SetBase(ItemKeys.Fuel, 8000);
            Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.tanker")).Result);
            Until(() => _fleet.Units.Any(u => u.Definition.Id == "veh.tanker" && u.Ready), 17 * 60 + 60, "Cisterna lista.");
            SetBase(ItemKeys.Fuel, 1000);
            SetPn(ItemKeys.Fuel, 3000);
            StandingRouteOrder o = Create(string.Empty, Pn, ConvoyKind.Fuel);
            Minutes(1);
            Assert.AreEqual(RouteOrderHold.NotDue, o.Hold, "PN al 75 %: sin vencer.");
            SetPn(ItemKeys.Fuel, 1000);
            Minutes(1);
            Assert.AreEqual(RouteOrderHold.None, o.Hold);
            Convoy c = _convoys.Find(o.LastConvoy);
            Assert.That(c.Liters, Is.GreaterThan(0).And.LessThanOrEqualTo(800 + 1e-6), "Base Central guarda 200 L de reserva.");
            Assert.GreaterOrEqual(_eco.Base.Get(Item(ItemKeys.Fuel)), RouteOrderState.DefaultBaseReserve - 1e-6);
            Assert.AreEqual("ORDEN 1 (BC › PN · GASÓLEO): CONVOY " + c.Number + " EN FORMACIÓN POR GASÓLEO DE PN AL 25 %, MÍNIMO 40 %.", Latest("EN FORMACIÓN POR").Message);
            Assert.AreEqual("CONVOY " + c.Number + " EN FORMACIÓN PARA PUENTE NORTE (PN): CIS-01 · 760 L DE COMBUSTIBLE (646 KG) · SALIDA EN 18 MIN POR BC › DIN › PN, 18 KM.", Latest(c.Label + " EN FORMACIÓN PARA").Message);
            Until(() => c.Phase == ConvoyPhase.Return, 240, "Descarga en PN.");

            Assert.AreEqual(StandingOrderResult.Done, Configure(o, RouteOrderSetting.Active));
            SetBase(ItemKeys.Fuel, 8000);
            SetPn(ItemKeys.Fuel, 2550);
            Until(() => _fleet.Units.First(u => u.Definition.Id == "veh.tanker").Ready, 240, "Cisterna de vuelta.");
            Assert.AreEqual(StandingOrderResult.Done, Configure(o, RouteOrderSetting.Threshold, 3));
            Assert.AreEqual(StandingOrderResult.Done, Configure(o, RouteOrderSetting.Active));
            Minutes(1);
            Assert.AreEqual(2, o.Dispatched);
            Convoy second = _convoys.Find(o.LastConvoy);
            Assert.LessOrEqual(second.Liters, PnStock.Capacity(Item(ItemKeys.Fuel)) - 2550 + 100, "Solo lo que le falta al puesto (en múltiplos de 100 L).");
            Assert.AreEqual(1500, second.Liters, 1e-6);

            Until(() => second.Phase == ConvoyPhase.Return, 240, "Descarga.");
            SetBase(ItemKeys.Fuel, 150);
            SetPn(ItemKeys.Fuel, 0);
            Until(() => _fleet.Units.First(u => u.Definition.Id == "veh.tanker").Ready, 240, "Cisterna de vuelta.");
            Minutes(11);
            Assert.AreEqual(RouteOrderHold.Refused, o.Hold);
            Assert.AreEqual("GASÓLEO DE BC POR DEBAJO DE LA RESERVA (200 L)", o.HoldDetail);
        }

        // ---------------------------------------------------------------- Guardado y presentación

        [Test]
        public void SaveAndLoadKeepOutpostsAndOrdersWithIdenticalEvolution()
        {
            Form();
            Grant(RouteOrderState.Unlock);
            SetStock(_eco.Base, Rule("box.9mm").Pallet, 12);
            SetStock(_eco.Base, Rule("box.762").Pallet, 12);
            StandingRouteOrder o = Create(string.Empty, Pn, ConvoyKind.Pallets);
            Create(string.Empty, "sec.airfield", ConvoyKind.Fuel, RouteOrderTrigger.Interval);
            Assert.AreEqual(StandingOrderResult.Done, Configure(o, RouteOrderSetting.MaxInFlight, 1));
            SetPn("box.762", 0);
            Minutes(45);
            Assert.Greater(PnOutpost.LineOf(Item("box.762")).Unmet, 0);

            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                RouteOrderState orders = load.Game.Context.Services.Get<RouteOrderState>();
                OutpostState outposts = load.Game.Context.Services.Get<OutpostState>();
                Assert.AreEqual(2, orders.Orders.Count);
                StandingRouteOrder copy = orders.Find(o.Id);
                Assert.AreEqual(o.MaxInFlight, copy.MaxInFlight);
                Assert.AreEqual(o.Dispatched, copy.Dispatched);
                CollectionAssert.AreEqual(o.Convoys, copy.Convoys);
                Assert.AreEqual(o.Hold, copy.Hold);
                Assert.AreEqual(_orders.NextId, orders.NextId);
                Assert.IsTrue(outposts.Initialized);
                OutpostUpkeepLine line = outposts.Of(_catalog.Sectors.Require(Pn)).LineOf(Item("box.762"));
                Assert.AreEqual(PnOutpost.LineOf(Item("box.762")).Unmet, line.Unmet, 1e-9);
                Assert.AreEqual(PnOutpost.LineOf(Item("box.762")).Pending, line.Pending, 1e-9);
                Assert.AreEqual(_outposts.TotalBoxes, outposts.TotalBoxes, 1e-9);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(90);
                load.Game.Step(90L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void ModelShowsSustainmentAndOrdersAndRegistersTheDraft()
        {
            var model = new RouteOrderModel();
            model.Refresh(_game);
            Assert.IsFalse(model.Visible, "Oculto sin centro de convoyes.");
            Assert.AreEqual(string.Empty, RouteOrderModel.DashboardText(_game));
            Form();
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            Assert.IsFalse(model.OrdersUnlocked);
            Assert.AreEqual("ÓRDENES PERMANENTES SIN AUTORIZAR: 0/15 SERVICIOS DE CONVOY CUMPLIDOS", model.LockedText);
            Assert.AreEqual(_catalog.Sectors.Count, model.Outposts.Count);
            SustainmentRow pn = model.Outposts.Single(r => r.SectorId == Pn);
            Assert.AreEqual("PN · PUENTE NORTE", pn.Name);
            StringAssert.StartsWith("AUTONOMÍA 3 DÍAS · LIMITA ", pn.AutonomyText);
            Assert.AreEqual("CONSUMO DIARIO: 30 L DE COMBUSTIBLE · 2 LOTES DE REPUESTOS · 3 CAJAS 9MM · 8 CAJAS 7.62MM", pn.DailyText);
            Assert.AreEqual("SIN ORDEN PERMANENTE", pn.OrdersText);
            Assert.IsFalse(pn.Low);
            StringAssert.StartsWith("SOSTENIMIENTO: 6 PUESTOS · AUTONOMÍA MÍNIMA 3 DÍAS", model.StatusText);
            StringAssert.StartsWith("SOSTENIMIENTO: AUTONOMÍA MÍNIMA 3 DÍAS", RouteOrderModel.DashboardText(_game));
            Assert.IsFalse(RouteOrderModel.DashboardAlert(_game));
            Assert.IsFalse(model.CanCreate);

            Grant(RouteOrderState.Unlock);
            model.Refresh(_game);
            Assert.IsTrue(model.OrdersUnlocked);
            Assert.AreEqual("ORIGEN: BC · BASE CENTRAL", model.DraftOriginText);
            Assert.AreEqual("DESTINO: PN · PUENTE NORTE", model.DraftTargetText);
            Assert.IsTrue(model.CanCreate, model.CreateBlock);
            model.CycleTarget(1);
            model.ToggleKind();
            model.ToggleTrigger();
            model.Refresh(_game);
            Assert.AreEqual("DESTINO: DF · DEPÓSITO FERROVIARIO", model.DraftTargetText);
            Assert.AreEqual("CARGA: GASÓLEO", model.DraftKindText);
            Assert.AreEqual("DISPARO: SERVICIO CADA 6 H", model.DraftTriggerText);
            CreateRouteOrderCommand cmd = RouteOrderModel.Create(_game, model);
            _game.Step(1);
            Assert.AreEqual(StandingOrderResult.Done, cmd.Result);
            model.Refresh(_game);
            Assert.AreEqual("YA EXISTE LA ORDEN 1 (BC › DF · GASÓLEO)", model.CreateBlock);
            Assert.AreEqual(1, model.Orders.Count);
            RouteOrderRow row = model.Orders[0];
            Assert.AreEqual("ORDEN 1", row.Title);
            Assert.AreEqual("BC › DF · GASÓLEO", row.RouteText);
            Assert.AreEqual("SERVICIO CADA 6 H", row.TriggerText);
            Assert.AreEqual("GASÓLEO HASTA LLENAR · RESERVA EN BC 200 L", row.LoadText);
            Assert.IsTrue(row.IsFuel);
            Assert.AreEqual("PRIORIDAD 1 DE 1", row.PriorityText);
            Assert.AreEqual("ÓRDENES: 1 (BC GASÓLEO)", model.Outposts.Single(r => r.SectorId == "sec.rail_depot").OrdersText);

            model.CycleOrigin(1);
            model.Refresh(_game);
            Assert.AreEqual("ORIGEN: DIN · DEPÓSITO INTERMEDIO NORTE", model.DraftOriginText);
            Assert.AreEqual("DESTINO: DF · DEPÓSITO FERROVIARIO", model.DraftTargetText, "El destino se conserva al cambiar de origen.");

            RouteOrderModel.Configure(_game, row, RouteOrderSetting.Active);
            _game.Step(1);
            Minutes(1);
            model.Refresh(_game);
            Assert.AreEqual("SUSPENDIDA", model.Orders[0].HoldText);
            Assert.IsFalse(model.Orders[0].Active);
            RouteOrderModel.Delete(_game, model.Orders[0]);
            _game.Step(1);
            model.Refresh(_game);
            Assert.AreEqual(0, model.Orders.Count);
            StringAssert.StartsWith("ÓRDENES PERMANENTES: 0/12 · 0 ACTIVAS", model.OrdersStatusText);
        }

        // ---------------------------------------------------------------- Textos compuestos (0.0.96)

        /// <summary>Lo que el panel decía con sus concatenaciones de siempre (antes de la 0.0.96), comprobado texto a texto.</summary>
        private int OldAndNow(RouteOrderModel m, string where)
        {
            SimulationContext context = _game.Context;
            GameCatalog catalog = _outposts.Catalog;
            double factor = OutpostSystem.Factor(context);
            int checks = 0;
            void Same(string expected, string actual, string what)
            {
                Assert.AreEqual(expected, actual, where + " · " + what);
                checks++;
            }

            int row = 0, low = 0;
            double minDays = double.PositiveInfinity;
            string minAt = string.Empty;
            foreach (Outpost o in _outposts.Outposts)
            {
                if (o.Lines.Count == 0) continue;
                SustainmentRow r = m.Outposts[row++];
                Same(o.Callsign + " · " + o.Sector.Name, r.Name, "nombre");
                OutpostUpkeepLine critical = o.Critical(factor);
                double autonomy = o.Autonomy(factor);
                Same("AUTONOMÍA " + OutpostSystem.Days(autonomy)
                    + (critical != null && !double.IsInfinity(autonomy) ? " · LIMITA " + catalog.Items[critical.Item].Name : string.Empty), r.AutonomyText, o.Callsign + " autonomía");
                Same(factor > 1e-9 ? "CONSUMO DIARIO: " + OutpostSystem.DailyText(catalog, o, factor) : "SIN CONSUMO", r.DailyText, o.Callsign + " consumo");
                var lines = new StringBuilder();
                var unmet = new StringBuilder();
                bool lowLine = false, dry = false;
                for (int k = 0; k < o.Lines.Count; k++)
                {
                    OutpostUpkeepLine line = o.Lines[k];
                    if (lines.Length > 0) lines.Append(" · ");
                    lines.Append(OutpostSystem.Amount(catalog, line, o.Stock.Get(line.Item))).Append(" (").Append(OutpostSystem.Days(o.DaysOf(line, factor))).Append(')');
                    if (line.Unmet > 1e-6) unmet.Append(unmet.Length > 0 ? ", " : string.Empty).Append(OutpostSystem.Amount(catalog, line, line.Unmet));
                    lowLine |= line.Low;
                    dry |= line.Dry;
                }

                Same(lines.ToString(), r.LinesText, o.Callsign + " líneas");
                Same(unmet.Length > 0 ? "DEMANDA DESATENDIDA EN CAMPAÑA: " + unmet : string.Empty, r.UnmetText, o.Callsign + " desatendida");
                var sb = new StringBuilder();
                for (int i = 0; i < _orders.Orders.Count; i++)
                {
                    StandingRouteOrder so = _orders.Orders[i];
                    if (so.Target != o.Node) continue;
                    sb.Append(sb.Length > 0 ? ", " : "ÓRDENES: ").Append(so.Id).Append(" (").Append(so.Origin.Callsign).Append(' ').Append(so.KindText)
                        .Append(so.Active ? string.Empty : ", SUSPENDIDA").Append(')');
                }

                Same(o.Node == null ? "SIN PUESTO EN LA RED DE RUTAS" : sb.Length > 0 ? sb.ToString() : "SIN ORDEN PERMANENTE", r.OrdersText, o.Callsign + " órdenes");
                if (lowLine || autonomy < OutpostState.LowDays || dry) low++;
                if (autonomy < minDays)
                {
                    minDays = autonomy;
                    minAt = o.Callsign;
                }
            }

            Same("SOSTENIMIENTO: " + row + (row == 1 ? " PUESTO" : " PUESTOS")
                + (minAt.Length > 0 ? " · AUTONOMÍA MÍNIMA " + OutpostSystem.Days(minDays) + " (" + minAt + ")" : string.Empty)
                + (low > 0 ? " · " + low + " BAJO MÍNIMO" : string.Empty)
                + (factor > 1e-9 && Math.Abs(factor - 1) > 1e-9 ? " · CONSUMO AL " + (factor * 100).ToString("0", CultureInfo.InvariantCulture) + " %" : string.Empty), m.StatusText, "situación");
            Same("CONSUMIDO EN CAMPAÑA: " + _outposts.TotalBoxes.ToString("0", CultureInfo.InvariantCulture) + " CAJAS · " + FleetSystem.L(_outposts.TotalLiters) + " L · "
                + _outposts.TotalParts.ToString("0", CultureInfo.InvariantCulture) + " LOTES DE REPUESTOS · " + _outposts.DryDays.ToString("0.#", CultureInfo.InvariantCulture)
                + " DÍAS CON CONSUMO DESATENDIDO", m.SustainmentSummary, "consumido");

            DepotState depots;
            context.Services.TryGet(out depots);
            int waiting = 0;
            for (int i = 0; i < _orders.Orders.Count; i++)
            {
                StandingRouteOrder o = _orders.Orders[i];
                RouteOrderRow r = m.Orders[i];
                string w = "orden " + o.Id;
                Same("ORDEN " + o.Id, r.Title, w);
                Same(o.Origin.Callsign + " › " + o.Target.Callsign + " · " + o.KindText, r.RouteText, w + " ruta");
                Same(RouteOrders.TriggerText(o), r.TriggerText, w + " disparo");
                Same(RouteOrders.ConditionsText(o), r.ConditionsText, w + " condiciones");
                Same(o.Kind == ConvoyKind.Fuel
                    ? "GASÓLEO HASTA LLENAR · RESERVA EN " + o.Origin.Callsign + " " + FleetSystem.L(o.ReserveLiters) + " L"
                        + (o.Origin.Kind == RouteNodeKind.Depot ? " MÁS LA DE LA GUARNICIÓN" : string.Empty)
                    : o.Target.Kind == RouteNodeKind.Outpost ? "PALÉS SEGÚN NECESIDAD Y REPUESTOS PARA " + RouteOrderState.PartsDays + " DÍAS" : "PALÉS DE LA ORDEN RÁPIDA", r.LoadText, w + " carga");
                ItemId critical;
                double fill = RouteOrderSystem.Gauge.Measure(_convoys, depots, _dock, _fleet, o.Target, o.Kind, out critical, _outposts);
                string reading = "EXISTENCIA CON LO QUE VA EN CAMINO: " + FleetSystem.Percent(fill)
                    + (o.Kind == ConvoyKind.Pallets && o.Target.Kind == RouteNodeKind.Outpost && critical.IsValid ? " (" + _orders.Catalog.Items[critical].Name + ")" : string.Empty);
                Same(o.Trigger == RouteOrderTrigger.Interval
                    ? reading + " · " + (o.Active ? (_orders.Minute >= o.NextDue ? "SERVICIO VENCIDO" : "PRÓXIMO SERVICIO EN " + FleetSystem.Hours(o.NextDue - _orders.Minute)) : "SIN SERVICIO")
                    : o.Trigger == RouteOrderTrigger.Endurance
                        ? (double.IsNaN(o.Endurance)
                            ? reading + " · TIEMPO DE COMBATE SIN SEGUIMIENTO: DISPARA POR EXISTENCIAS BAJO EL " + RouteOrders.Percent(o.Threshold)
                            : "TIEMPO RESTANTE DE COMBATE DE " + o.Target.Sector.Callsign + " CON LO QUE VA EN CAMINO: " + RouteOrders.Hours(o.Endurance) + " · MÍNIMO "
                                + RouteOrders.Hours(o.CombatHours) + " · " + reading)
                        : reading + " · MÍNIMO " + RouteOrders.Percent(o.Threshold), r.GaugeText, w + " lectura");
                Same(RouteOrders.HoldText(o) + (o.DueSince >= 0 && RouteOrderState.IsBlocking(o.Hold) ? " · VENCIDA HACE " + FleetSystem.Hours(Math.Max(0, _orders.Minute - o.DueSince)) : string.Empty),
                    r.HoldText, w + " espera");
                Same(o.Dispatched + (o.Dispatched == 1 ? " CONVOY DESPACHADO" : " CONVOYES DESPACHADOS")
                    + (o.Refusals > 0 ? " · " + o.Refusals + (o.Refusals == 1 ? " NEGATIVA" : " NEGATIVAS") : string.Empty)
                    + (o.LastDispatch >= 0 ? " · ÚLTIMO HACE " + FleetSystem.Hours(Math.Max(0, _orders.Minute - o.LastDispatch)) : string.Empty), r.RecordText, w + " registro");
                Same("PRIORIDAD " + (i + 1) + " DE " + _orders.Orders.Count, r.PriorityText, w + " prioridad");
                if (o.Active && RouteOrderState.IsBlocking(o.Hold)) waiting++;
            }

            Same("ÓRDENES PERMANENTES: " + _orders.Orders.Count + "/" + RouteOrderState.MaxOrders + " · " + _orders.ActiveCount
                + (_orders.ActiveCount == 1 ? " ACTIVA" : " ACTIVAS") + (waiting > 0 ? " · " + waiting + " EN ESPERA" : string.Empty) + " · " + _orders.TotalDispatched
                + (_orders.TotalDispatched == 1 ? " CONVOY DESPACHADO" : " CONVOYES DESPACHADOS"), m.OrdersStatusText, "órdenes");
            bool unlocked = RouteOrderSystem.IsUnlocked(context);
            double completed = context.Counters.Get(LogisticsCounters.ConvoysCompleted);
            Same(unlocked ? string.Empty : "ÓRDENES PERMANENTES SIN AUTORIZAR: " + Math.Min(completed, RouteOrderModel.OrdersRequirement).ToString("0", CultureInfo.InvariantCulture) + "/"
                + RouteOrderModel.OrdersRequirement.ToString("0", CultureInfo.InvariantCulture) + " SERVICIOS DE CONVOY CUMPLIDOS", m.LockedText, "autorización");

            string Node(RouteNodeDefinition n) => n == null ? "—" : n.Sector != null ? n.Callsign + " · " + n.Sector.Name : n.Callsign + " · " + n.Name;
            RouteNodeDefinition origin = m.DraftOrigin, target = m.DraftTarget;
            Same("ORIGEN: " + Node(origin), m.DraftOriginText, "origen");
            Same("DESTINO: " + Node(target), m.DraftTargetText, "destino");
            Same("CARGA: " + (m.DraftKind == ConvoyKind.Fuel ? "GASÓLEO" : "PALÉS"), m.DraftKindText, "carga");
            bool combatCapable = m.DraftKind == ConvoyKind.Pallets && target != null && target.Kind == RouteNodeKind.Outpost && target.Sector != null;
            Same("DISPARO: " + (m.DraftTrigger == RouteOrderTrigger.Interval ? "SERVICIO CADA " + RouteOrderState.DefaultInterval + " H"
                : m.DraftTrigger == RouteOrderTrigger.Endurance
                    ? (combatCapable ? "TIEMPO RESTANTE DE COMBATE BAJO " + RouteOrders.Hours(RouteOrderState.DefaultCombatHours)
                        : "TIEMPO DE COMBATE SOLO CON PALÉS A UN PUESTO: SE REGISTRA POR EXISTENCIAS BAJO EL " + RouteOrders.Percent(RouteOrderState.DefaultThreshold))
                    : "EXISTENCIAS BAJO EL " + RouteOrders.Percent(RouteOrderState.DefaultThreshold)), m.DraftTriggerText, "disparo");
            StandingRouteOrder same = origin != null && target != null ? _orders.Same(origin, target, m.DraftKind) : null;
            Same(!unlocked ? "ÓRDENES PERMANENTES SIN AUTORIZAR"
                : origin == null || target == null ? "SIN ORIGEN O DESTINO VÁLIDO"
                : _orders.Orders.Count >= RouteOrderState.MaxOrders ? "TOPE DE " + RouteOrderState.MaxOrders + " ÓRDENES PERMANENTES"
                : same != null ? "YA EXISTE LA " + same.Label
                : m.DraftKind == ConvoyKind.Fuel && !_fleet.HasFuelItem ? "SIN COMBUSTIBLE EN CATÁLOGO"
                : string.Empty, m.CreateBlock, "alta");
            return checks;
        }

        /// <summary>Todos los textos del panel, en orden, para compararlos con los de otro panel.</summary>
        private static List<string> TextsOf(RouteOrderModel m, bool draft)
        {
            var texts = new List<string> { m.StatusText, m.SustainmentSummary, m.OrdersStatusText, m.LockedText };
            if (draft) texts.AddRange(new[] { m.DraftOriginText, m.DraftTargetText, m.DraftKindText, m.DraftTriggerText, m.CreateBlock });
            foreach (SustainmentRow r in m.Outposts) texts.AddRange(new[] { r.Name, r.AutonomyText, r.DailyText, r.LinesText, r.UnmetText, r.OrdersText });
            foreach (RouteOrderRow r in m.Orders)
                texts.AddRange(new[] { r.Title, r.RouteText, r.TriggerText, r.ConditionsText, r.LoadText, r.GaugeText, r.HoldText, r.RecordText, r.PriorityText });
            return texts;
        }

        /// <summary>Recorre todas las órdenes en preparación posibles comprobando cada una contra la concatenación de siempre.</summary>
        private int DraftSweep(RouteOrderModel m, string where)
        {
            int checks = 0;
            int origins = 0;
            RouteNodeDefinition first = m.DraftOrigin;
            do
            {
                RouteNodeDefinition t0 = m.DraftTarget;
                do
                {
                    for (int kind = 0; kind < 2; kind++)
                    {
                        for (int trigger = 0; trigger < 3; trigger++)
                        {
                            m.Refresh(_game);
                            checks += OldAndNow(m, where + " · alta " + m.DraftOriginText + " " + m.DraftTargetText + " " + m.DraftKindText + " " + m.DraftTriggerText);
                            m.ToggleTrigger();
                        }

                        m.ToggleKind();
                    }

                    m.CycleTarget(1);
                }
                while (m.DraftTarget != t0);

                m.CycleOrigin(1);
                origins++;
            }
            while (m.DraftOrigin != first && origins < 10);

            return checks;
        }

        [Test]
        public void TheOrderTextsComposeWhatTheirStringsSayInEveryState()
        {
            Form();
            Grant(RouteOrderState.Unlock);
            Create(string.Empty, Pn, ConvoyKind.Pallets);
            Create(string.Empty, "sec.rail_depot", ConvoyKind.Fuel, RouteOrderTrigger.Interval);
            Create("node.depot_north", Pn, ConvoyKind.Fuel);
            Create(string.Empty, "node.depot_north", ConvoyKind.Pallets);
            Create(string.Empty, "sec.rail_depot", ConvoyKind.Pallets, RouteOrderTrigger.Endurance);
            JsonObject saved = JsonReader.ParseObject(JsonWriter.Write(_orders.CaptureState()));
            var t = new TextComposer();
            var model = new RouteOrderModel();
            int checks = 0, states = 0;
            bool single = false, atZero = false;
            var holds = (RouteOrderHold[])Enum.GetValues(typeof(RouteOrderHold));
            double[] fractions = { 0, 0.004, 0.005, 0.05, 0.123, 0.4, 0.995, 1, 1.5, -0.2 };
            double[] hours = { double.NaN, double.PositiveInfinity, double.NegativeInfinity, 0, 0.01, 0.999, 1, 1.0 / 60, 59.0 / 60, 1.5, 7 + 20.0 / 60, 9.99, 10, 31.7, 1e9, -5 };
            for (int v = 0; v < 24; v++)
            {
                JsonObject state = JsonReader.ParseObject(JsonWriter.Write(saved));
                JsonArray list = state.GetArray("orders", true);
                for (int k = 0; k < list.Count; k++)
                {
                    JsonObject e = list[k].AsObject();
                    int n = v * 5 + k;
                    e.Set("hold", (int)holds[n % holds.Length]);
                    e.Set("holdDetail", n % 3 == 0 ? string.Empty : "SIN ESCOLTAS EN EL PARQUE");
                    e.Set("lastConvoy", n / holds.Length % 2 == 0 ? 0 : 7 + n);
                    var convoys = new JsonArray();
                    for (int c = 0; c < n % 3; c++) convoys.Add(100 + c);
                    e.Set("convoys", convoys);
                    e.Set("trigger", n % 3);
                    e.Set("threshold", fractions[n % fractions.Length]);
                    e.Set("maxRisk", fractions[(n + 3) % fractions.Length]);
                    e.Set("daylight", n % 4 == 1);
                    e.Set("escort", n % 5 == 2);
                    e.Set("inFlight", 1 + n % 3);
                    e.Set("interval", 1 + n % 24);
                    e.Set("combat", hours[n % hours.Length] is double h && !double.IsNaN(h) && !double.IsInfinity(h) ? Math.Max(1, Math.Abs(h)) : 24);
                    if (n % 4 == 0) e.Remove("trc");
                    else e.Set("trc", n % 4 == 1 ? -1 : Math.Abs(hours[n % hours.Length] is double x && !double.IsNaN(x) && !double.IsInfinity(x) ? x : 3));
                    // En el último estado solo queda activa la primera orden.
                    e.Set("active", v == 23 ? k == 0 : n % 7 != 3);
                    e.Set("count", n % 4);
                    e.Set("refusals", n % 3);
                    e.Set("lastDispatch", n % 2 == 0 ? -1 : n % 3 == 1 ? 0 : 5);
                    e.Set("dueSince", n % 3 == 0 ? -1 : 2);
                    e.Set("reserve", 200 + 37.5 * n);
                    e.Set("nextDue", n % 2 == 0 ? 0 : _orders.Minute + 25 * n);
                }

                _orders.RestoreState(state, new RestoreContext(_game.Context));
                foreach (StandingRouteOrder o in _orders.Orders)
                {
                    string w = "estado " + v + " orden " + o.Id;
                    Assert.AreEqual(RouteOrders.TriggerText(o), RouteOrders.AddTriggerText(t.Begin(), o).ToString(), w);
                    Assert.AreEqual(RouteOrders.ConditionsText(o), RouteOrders.AddConditionsText(t.Begin(), o).ToString(), w);
                    Assert.AreEqual(RouteOrders.HoldText(o), RouteOrders.AddHoldText(t.Begin(), o).ToString(), w);
                    Assert.AreEqual(RouteOrders.Subject(o), RouteOrders.AddSubject(t.Begin(), o).ToString(), w);
                    Assert.AreEqual("» " + RouteOrders.HoldText(o), RouteOrders.AddHoldText(t.Begin().Add("» "), o).ToString(), "Detrás de otro texto.");
                    checks += 5;
                }

                model.Refresh(_game);
                checks += OldAndNow(model, "estado " + v);
                single |= _orders.ActiveCount == 1;
                atZero |= _orders.Orders.Any(o => o.LastDispatch == 0);
                states++;
            }

            foreach (double h in hours)
            {
                foreach (double d in new[] { 0, 1e-9, 0.5 / 60, 1.0 / 120 })
                {
                    Assert.AreEqual(RouteOrders.Hours(h + d), RouteOrders.AddHours(t.Begin(), h + d).ToString(), "Horas " + (h + d).ToString("R", CultureInfo.InvariantCulture));
                    Assert.AreEqual("A " + RouteOrders.Hours(h - d), RouteOrders.AddHours(t.Begin().Add("A "), h - d).ToString());
                    checks += 2;
                }
            }

            for (int i = -20; i <= 1200; i++)
            {
                double f = i / 1000.0 + (i % 7 == 0 ? 0.0005 : 0);
                Assert.AreEqual(RouteOrders.Percent(f), RouteOrders.AddPercent(t.Begin(), f).ToString(), f.ToString("R", CultureInfo.InvariantCulture));
                checks++;
            }

            // Consumo diario y cantidades de cada línea de los puestos, con varios factores y cantidades en los límites del redondeo.
            foreach (Outpost o in _outposts.Outposts)
            {
                foreach (double factor in new[] { 0, 0.25, 0.5, 1, 1.37, 3 })
                {
                    Assert.AreEqual(OutpostSystem.DailyText(_outposts.Catalog, o, factor), OutpostSystem.AddDailyText(t.Begin(), _outposts.Catalog, o, factor).ToString(), o.Callsign);
                    checks++;
                }

                foreach (OutpostUpkeepLine line in o.Lines)
                {
                    foreach (double amount in new[] { 0, 0.4, 0.5, 1 - 1e-10, 1, 1.5, 2.5, 12.5, 999.5, 1e6, -3 })
                    {
                        Assert.AreEqual(OutpostSystem.Amount(_outposts.Catalog, line, amount), OutpostSystem.AddAmount(t.Begin(), _outposts.Catalog, line, amount).ToString(), o.Callsign);
                        checks++;
                    }
                }
            }

            Assert.AreEqual(24, states);
            Assert.IsTrue(single, "Algún estado deja una sola orden activa.");
            Assert.IsTrue(atZero, "Alguna orden despachó en el minuto 0.");
            Assert.Greater(checks, 3000);
        }

        [Test]
        public void TheOrdersPanelComposesWhatTheOldConcatenationsSaidAndKeepsWhatItSays()
        {
            Form();
            SetBase(ItemKeys.SpareParts, 400);
            SetBase(ItemKeys.Fuel, 20000);
            foreach (PalletRule rule in _dock.Rules) SetStock(_eco.Base, rule.Pallet, 40);
            Grant("unl.lines.diesel");
            SetBase(ItemKeys.Scrap, 5000);
            Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.tanker")).Result, "Una cisterna para las órdenes de gasóleo.");
            var steady = new RouteOrderModel();
            steady.Refresh(_game);
            int checks = OldAndNow(steady, "sin autorizar");
            Grant(RouteOrderState.Unlock);
            Create(string.Empty, Pn, ConvoyKind.Pallets);
            Create(string.Empty, "sec.rail_depot", ConvoyKind.Fuel, RouteOrderTrigger.Interval);
            Create("node.depot_north", Pn, ConvoyKind.Fuel);
            Create(string.Empty, "node.depot_north", ConvoyKind.Pallets);
            StandingRouteOrder combat = Create(string.Empty, "sec.rail_depot", ConvoyKind.Pallets, RouteOrderTrigger.Endurance);
            StandingRouteOrder pn = _orders.Orders[0];
            Assert.AreEqual(StandingOrderResult.Done, Configure(pn, RouteOrderSetting.MaxRisk, 3));
            Assert.AreEqual(StandingOrderResult.Done, Configure(pn, RouteOrderSetting.DaylightOnly));
            Assert.AreEqual(StandingOrderResult.Done, Configure(pn, RouteOrderSetting.MaxInFlight));
            Assert.AreEqual(StandingOrderResult.Done, Configure(_orders.Orders[3], RouteOrderSetting.Active));
            Assert.AreEqual(StandingOrderResult.Done, Configure(_orders.Orders[2], RouteOrderSetting.RequireEscort));
            int kept = 0, changed = 0, fresh = 0, compositions = steady.Compositions;
            bool unmet = false, next = false;
            Outpost ad = _outposts.Of(_catalog.Sectors.Require("sec.airfield"));
            List<string> before = TextsOf(steady, true);
            for (int minute = 0; minute <= 2 * 1440; minute += 37)
            {
                Minutes(37);
                if (minute == 37 * 8) Factor(StatKeys.OutpostUpkeep, 0.5);
                if (minute == 37 * 12) Factor(StatKeys.OutpostUpkeep, 0);
                if (minute == 37 * 14) Factor(StatKeys.OutpostUpkeep, 1);
                if (minute == 37 * 20)
                {
                    // PN y AD sin existencias: AD, sin orden que lo sirva, deja consumo desatendido.
                    SetPn("box.762", 0);
                    foreach (OutpostUpkeepLine line in ad.Lines) ad.Stock.SetAmount(line.Item, 0);
                }

                if (minute == 37 * 30)
                {
                    // Hasta el tope de doce órdenes.
                    foreach (SectorDefinition sector in _catalog.Sectors)
                    {
                        foreach (ConvoyKind kind in new[] { ConvoyKind.Pallets, ConvoyKind.Fuel })
                        {
                            if (_orders.Orders.Count < RouteOrderState.MaxOrders) Run(new CreateRouteOrderCommand(string.Empty, sector.Id, kind, RouteOrderTrigger.Threshold));
                        }
                    }

                    Assert.AreEqual(RouteOrderState.MaxOrders, _orders.Orders.Count);
                }

                steady.Refresh(_game);
                checks += OldAndNow(steady, "minuto " + minute);
                unmet |= steady.Outposts.Any(r => r.UnmetText.Length > 0);
                next |= steady.Orders.Any(r => r.GaugeText.Contains("PRÓXIMO SERVICIO EN"));
                List<string> now = TextsOf(steady, true);
                if (now.Count == before.Count)
                {
                    for (int i = 0; i < now.Count; i++)
                    {
                        if (now[i] == before[i])
                        {
                            Assert.AreSame(before[i], now[i], "Lo que dice lo mismo sigue siendo la misma cadena (" + i + ").");
                            kept++;
                        }
                        else changed++;
                    }
                }

                var created = new RouteOrderModel();
                created.Refresh(_game);
                CollectionAssert.AreEqual(TextsOf(created, false), TextsOf(steady, false), "Minuto " + minute + ": como un panel recién creado.");
                fresh++;
                int c = steady.Compositions;
                steady.Refresh(_game);
                Assert.AreEqual(c, steady.Compositions, "Sin ciclo de por medio no recompone.");
                Assert.Greater(c, compositions);
                compositions = c;
                if (minute % (37 * 16) == 0) checks += DraftSweep(steady, "minuto " + minute);
                before = TextsOf(steady, true);
            }

            Assert.IsFalse(double.IsNaN(combat.Endurance) && combat.Hold == RouteOrderHold.None, "La orden por tiempo de combate se sigue.");
            Assert.Greater(_orders.TotalDispatched, 3, "Las órdenes despachan.");
            Assert.IsTrue(unmet, "Algún puesto deja consumo desatendido.");
            Assert.IsTrue(next, "La orden por intervalo espera su próximo servicio.");
            Assert.Greater(checks, 3000);
            Assert.Greater(kept, changed * 3);
            Assert.Greater(fresh, 70);
        }

        [Test]
        public void ModelKeepsWhatItComposedUntilAnOutpostStockOrACounterChanges()
        {
            Form();
            var model = new RouteOrderModel();
            model.Refresh(_game);
            SustainmentRow pn = model.Outposts.Single(r => r.SectorId == Pn);
            string lines = pn.LinesText, status = model.StatusText, locked = model.LockedText, draft = model.DraftTargetText;
            model.Refresh(_game);
            Assert.AreSame(lines, pn.LinesText, "Sin ciclo ni orden de por medio, el panel conserva lo que compuso.");
            Assert.AreSame(status, model.StatusText);
            Assert.AreSame(draft, model.DraftTargetText);

            // Las existencias de un puesto cambian fuera del minuto: el sostenimiento las muestra.
            PnOutpost.Stock.SetAmount(Item("box.762"), 0);
            model.Refresh(_game);
            Assert.AreNotEqual(lines, pn.LinesText);
            StringAssert.StartsWith("AUTONOMÍA 0 DÍAS", pn.AutonomyText);

            // Un contador escrito fuera del minuto llega a la autorización de las órdenes.
            _game.Context.Counters.Add(LogisticsCounters.ConvoysCompleted, 4);
            model.Refresh(_game);
            Assert.AreEqual("ÓRDENES PERMANENTES SIN AUTORIZAR: 4/15 SERVICIOS DE CONVOY CUMPLIDOS", model.LockedText);
            Assert.AreNotEqual(locked, model.LockedText);
            _game.Context.Counters.Add(LogisticsCounters.ConvoysCompleted, 16);
            model.Refresh(_game);
            Assert.AreEqual("ÓRDENES PERMANENTES SIN AUTORIZAR: 15/15 SERVICIOS DE CONVOY CUMPLIDOS", model.LockedText, "Sin autorizar, la cuenta no pasa del requisito.");

            // Cada elección de la orden en preparación recompone por sí sola.
            model.CycleTarget(1);
            model.Refresh(_game);
            Assert.AreEqual("DESTINO: DF · DEPÓSITO FERROVIARIO", model.DraftTargetText);
            model.ToggleKind();
            model.Refresh(_game);
            Assert.AreEqual("CARGA: GASÓLEO", model.DraftKindText);
            model.ToggleTrigger();
            model.Refresh(_game);
            Assert.AreEqual("DISPARO: SERVICIO CADA 6 H", model.DraftTriggerText);
            model.CycleOrigin(1);
            model.Refresh(_game);
            Assert.AreEqual("ORIGEN: DIN · DEPÓSITO INTERMEDIO NORTE", model.DraftOriginText);
        }
    }
}
