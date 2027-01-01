using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Systems;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Repair;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.27: parque móvil, altas en naves de preparación, repostaje, bajas y asignaciones.</summary>
    public sealed class FleetTests
    {
        private GameManager _game;
        private FleetState _fleet;
        private EconomyState _eco;
        private GameCatalog _catalog;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _fleet = _game.Context.Services.Get<FleetState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private void Grant(string unlock) => _game.Context.Services.Get<UnlockState>().GrantSilently(unlock);

        /// <summary>Constituye el parque y recibe la dotación inicial.</summary>
        private void Form()
        {
            Grant(FleetState.Unlock);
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

        private bool Logged(string text) => _game.Log.FindLatestContaining(text).IsValid;

        private int Count(string fragment)
        {
            int n = 0;
            for (int i = 0; i < _game.Log.Count; i++)
            {
                if (_game.Log[i].Message.Contains(fragment)) n++;
            }

            return n;
        }

        private ItemId Item(string key) => _eco.Catalog.Require(key);

        private double Amount(string key) => _eco.Base.Get(Item(key));

        private void SetStock(string key, double amount)
        {
            ItemId item = Item(key);
            if (_eco.Base.Capacity(item) < amount) _eco.Base.SetCapacity(item, amount);
            _eco.Base.SetAmount(item, amount);
        }

        private VehicleDefinition Type(string id) => _catalog.Vehicles.Require(id);

        private void Modifier(string source, string stat, ModifierKind kind, double value)
        {
            _game.Context.Modifiers.SetSource(source, new[] { new StatModifier(stat, kind, value) });
        }

        private static InMemoryCatalogSource ProjectCopy() => new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));

        [Test]
        public void CatalogDefinesFleetTypesWithCodesIssueAndAuthorizations()
        {
            CollectionAssert.AreEqual(new[] { "LIG", "TTE", "ESC", "BLD", "CIS", "HEL" }, _catalog.Vehicles.Select(v => v.Code).ToArray());
            Assert.AreEqual(2, Type("veh.pickup").Issue);
            Assert.AreEqual(1, Type("veh.truck6x6").Issue);
            Assert.AreEqual(3, _catalog.Vehicles.Sum(v => v.Issue));
            foreach (VehicleDefinition v in _catalog.Vehicles)
            {
                Assert.AreEqual(v.AvailableAtStart, v.Unlock.Length == 0, v.Id);
                if (v.Unlock.Length > 0) Assert.IsTrue(_catalog.Unlocks.Contains(v.Unlock), v.Id);
            }

            Assert.AreEqual("unl.fleet.armored", Type("veh.armored").Unlock);
            Assert.AreEqual("unl.lines.diesel", Type("veh.tanker").Unlock);
            Assert.AreEqual("unl.fleet.air", Type("veh.helo").Unlock);
            UnlockDefinition armored = _catalog.Unlocks.Require("unl.fleet.armored");
            Assert.IsTrue(armored.Conditions.Any(c => c.Kind == ConditionKind.Unlock && c.Key == FleetState.Unlock));
            Assert.IsTrue(armored.Conditions.Any(c => c.Key == LogisticsCounters.RouteBlocks));
            UnlockDefinition air = _catalog.Unlocks.Require("unl.fleet.air");
            Assert.IsTrue(air.Conditions.Any(c => c.Kind == ConditionKind.Unlock && c.Key == "unl.fleet.armored"));
            foreach (string id in new[] { "upg.fleet.yard", "upg.fleet.bays", "upg.fleet.pump" })
            {
                UpgradeDefinition u = _catalog.Upgrades.Require(id);
                Assert.AreEqual(FleetState.Unlock, u.RequiredUnlock, id);
            }
        }

        [Test]
        public void CatalogRejectsBrokenFleetData()
        {
            InMemoryCatalogSource src = ProjectCopy();
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Vehicles));
            JsonArray entries = doc.GetArray("entries");
            for (int i = 0; i < entries.Count; i++)
            {
                var o = (JsonObject)entries[i];
                string id = o.GetString("id");
                if (id == "veh.truck6x6") o.Set("code", "LIG");
                if (id == "veh.tanker") o.Set("unlock", "unl.fleet.nonexistent");
            }

            src.Set(CatalogDocuments.Vehicles, JsonWriter.Write(doc));
            var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            Assert.IsTrue(ex.Errors.Any(e => e.Contains("código de tipo duplicado 'LIG'")), ex.Message);
            Assert.IsTrue(ex.Errors.Any(e => e.Contains("veh.tanker") && e.Contains("autorización desconocida")), ex.Message);

            Assert.IsTrue(Rejects("veh.pickup", o => o.Set("code", "L1G"), "tres letras"));
            Assert.IsTrue(Rejects("veh.armored", o => o.Set("availableAtStart", true), "exige autorización"));
            Assert.IsTrue(Rejects("veh.armored", o => o.Set("issue", 1), "dotación inicial"));
            Assert.IsTrue(Rejects(null, o => o.Set("issue", 0), "no recibe dotación inicial"));
        }

        /// <summary>Carga un catálogo con un vehículo alterado (todos si <paramref name="id"/> es null) y comprueba el rechazo.</summary>
        private static bool Rejects(string id, System.Action<JsonObject> change, string error)
        {
            InMemoryCatalogSource src = ProjectCopy();
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Vehicles));
            JsonArray entries = doc.GetArray("entries");
            for (int i = 0; i < entries.Count; i++)
            {
                var o = (JsonObject)entries[i];
                if (id == null || o.GetString("id") == id) change(o);
            }

            src.Set(CatalogDocuments.Vehicles, JsonWriter.Write(doc));
            try
            {
                GameCatalog.Load(src);
                return false;
            }
            catch (CatalogException ex)
            {
                return ex.Errors.Any(e => e.Contains(error)) || ex.Message.Contains(error);
            }
        }

        [Test]
        public void FleetFormsWithRouteControlAndReceivesInitialIssue()
        {
            Minutes(5);
            Assert.IsFalse(_fleet.Issued);
            Assert.AreEqual(0, _fleet.Units.Count);
            Assert.AreEqual(FleetOrderResult.Locked, Run(new OrderVehicleCommand("veh.pickup")).Result);
            Assert.AreEqual(string.Empty, FleetModel.DashboardText(_game));

            Form();
            CollectionAssert.AreEqual(new[] { "LIG-01", "LIG-02", "TTE-01" }, _fleet.Units.Select(u => u.Callsign).ToArray());
            foreach (FleetUnit u in _fleet.Units)
            {
                Assert.AreEqual(u.TankLiters, u.Fuel, 1e-9, u.Callsign);
                Assert.AreEqual(1.0, u.Condition, 1e-12);
                Assert.IsTrue(u.Ready, u.Callsign);
            }

            Assert.AreEqual(0, _fleet.TotalAcquired, "La dotación inicial no cuenta como alta.");
            Assert.AreEqual(6, _fleet.Capacity);
            Assert.AreEqual(1, _fleet.Bays);
            Assert.AreEqual(FleetState.BasePumpRate, _fleet.PumpRate, 1e-12);
            Assert.IsTrue(Logged("EL PARQUE MÓVIL RECIBE SU DOTACIÓN INICIAL: 2 × CAMIONETA 4X4 (LIG-01, LIG-02), 1 × CAMIÓN 6X6 (TTE-01)"));
            Minutes(30);
            Assert.AreEqual(3, _fleet.Units.Count, "La dotación se recibe una sola vez.");

            double payload;
            int slots;
            _fleet.ReadyLift(out payload, out slots);
            Assert.AreEqual(800 * 2 + 5000, payload, 1e-9);
            Assert.AreEqual(4 * 2 + 12, slots);
            Assert.AreEqual("FLOTA: 3 VEHÍCULOS (2 LIG, 1 TTE) · 3 LISTOS", FleetModel.DashboardText(_game));
            Assert.IsFalse(FleetModel.DashboardAlert(_game));

            var model = new FleetModel();
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            Assert.AreEqual(3, model.Units.Count);
            Assert.AreEqual(6, model.Types.Count);
            StringAssert.StartsWith("PARQUE MÓVIL: 3/6 PLAZAS · 1 NAVE DE PREPARACIÓN · SURTIDOR 20 L/MIN", model.StatusText);
            StringAssert.Contains("ALTO MANDO", model.FuelText);
            Assert.AreEqual("LISTO", model.Units[0].StatusText);
            Assert.AreEqual("DEPÓSITO 80/80 L · AUTONOMÍA 571 KM", model.Units[0].FuelText);
            FleetTypeRow armored = model.Types.Single(t => t.Id == "veh.armored");
            Assert.IsFalse(armored.CanOrder);
            Assert.AreEqual("REQUIERE AUTORIZACIÓN: CAMIONES BLINDADOS", armored.BlockText);
        }

        [Test]
        public void ModelKeepsWhatItComposedUntilAVehicleOrTheBaseStockChanges()
        {
            Form();
            var model = new FleetModel();
            model.Refresh(_game);
            FleetUnitRow row = model.Units[0];
            string status = model.StatusText, fuel = row.FuelText;
            model.Refresh(_game);
            Assert.AreSame(status, model.StatusText, "Sin ciclo ni orden de por medio, el panel conserva lo que compuso.");
            Assert.AreSame(fuel, row.FuelText);

            // El combustible de un vehículo baja sin revisión del parque: la ficha lo sigue.
            FleetUnit unit = _fleet.Units.Single(u => u.Serial == row.Serial);
            _fleet.Burn(unit, 10);
            model.Refresh(_game);
            StringAssert.StartsWith("DEPÓSITO 70/80 L", model.Units[0].FuelText);

            // El material de Base Central cambia fuera del minuto: el alta deja de poder ordenarse.
            SetStock(ItemKeys.Scrap, 1000);
            SetStock(ItemKeys.SpareParts, 50);
            model.Refresh(_game);
            Assert.IsTrue(model.Types.Single(t => t.Id == "veh.truck6x6").CanOrder, model.Types.Single(t => t.Id == "veh.truck6x6").BlockText);
            SetStock(ItemKeys.Scrap, 0);
            model.Refresh(_game);
            Assert.AreEqual("MATERIAL INSUFICIENTE", model.Types.Single(t => t.Id == "veh.truck6x6").BlockText);
        }

        [Test]
        public void ModelShowsTheWholeLitresOfBaseFuelAndKeepsItsTextWhileTheyStayTheSame()
        {
            Form();
            Grant(FleetState.OwnFuelUnlock);
            Minutes(1);
            Assert.IsTrue(_fleet.OwnFuel);
            SetStock(ItemKeys.Fuel, 500.4);
            var model = new FleetModel();
            model.Refresh(_game);
            string fuel = model.FuelText;
            StringAssert.StartsWith("REPOSTAJE DEL DEPÓSITO DE BASE CENTRAL: 500 L DISPONIBLES", fuel);

            // Los grupos electrógenos queman fracciones de litro: mientras quedan los mismos litros enteros, nada cambia.
            SetStock(ItemKeys.Fuel, 500.05);
            model.Refresh(_game);
            Assert.AreSame(fuel, model.FuelText, "Los mismos litros enteros: el panel conserva lo que compuso.");
            SetStock(ItemKeys.Fuel, 499.9999999995);
            model.Refresh(_game);
            Assert.AreSame(fuel, model.FuelText, "Con el margen de siempre, siguen siendo 500.");

            SetStock(ItemKeys.Fuel, 499.9);
            model.Refresh(_game);
            StringAssert.StartsWith("REPOSTAJE DEL DEPÓSITO DE BASE CENTRAL: 499 L DISPONIBLES", model.FuelText);
            SetStock(ItemKeys.Fuel, 1200);
            model.Refresh(_game);
            StringAssert.StartsWith("REPOSTAJE DEL DEPÓSITO DE BASE CENTRAL: 1200 L DISPONIBLES", model.FuelText);
        }

        [Test]
        public void OrderedVehicleIsBuiltInBayCommissionedEmptyAndRefuelled()
        {
            Form();
            SetStock(ItemKeys.Scrap, 1000);
            SetStock(ItemKeys.SpareParts, 50);
            OrderVehicleCommand cmd = Run(new OrderVehicleCommand("veh.truck6x6"));
            Assert.AreEqual(FleetOrderResult.Done, cmd.Result);
            Assert.AreEqual(100, Amount(ItemKeys.Scrap), 1e-9, "Material entregado a la nave.");
            Assert.AreEqual(10, Amount(ItemKeys.SpareParts), 1e-9);
            Assert.AreEqual(1, _fleet.Queue.Count);
            Assert.AreEqual(4, _fleet.Occupied, "El alta en preparación ocupa plaza.");
            Assert.IsTrue(Logged("ORDEN DE ALTA N.º " + cmd.Ticket + ": CAMIÓN 6X6"));

            Minutes(12 * 60 - 1);
            Assert.AreEqual(1, _fleet.Queue.Count);
            Assert.IsTrue(_fleet.Queue[0].InBay);
            Assert.AreEqual(1.0, _fleet.Queue[0].Remaining, 1e-9);
            double supplied = _fleet.FuelSupplied;
            Minutes(1);
            Assert.AreEqual(0, _fleet.Queue.Count);
            FleetUnit unit = _fleet.Find("TTE-02");
            Assert.IsNotNull(unit, "Alta con indicativo correlativo del tipo.");
            Assert.AreEqual(1, _fleet.TotalAcquired);
            Assert.AreEqual(1, _game.Context.Counters.Get(LogisticsCounters.FleetAcquired), 1e-9);
            Assert.AreEqual(20, unit.Fuel, 1e-9, "Primer minuto de surtidor: el depósito se entrega vacío.");
            Assert.IsFalse(unit.Ready);
            Assert.IsTrue(Logged("ALTA EN EL PARQUE MÓVIL: CAMIÓN 6X6 TTE-02 TRAS 12 H DE PREPARACIÓN"));

            Minutes(7);
            Assert.IsTrue(unit.Ready, "Sale con medio depósito.");
            Minutes(7);
            Assert.AreEqual(300, unit.Fuel, 1e-9);
            Assert.AreEqual(300, _fleet.FuelSupplied - supplied, 1e-9, "Antes de la refinería, el Alto Mando abastece al parque.");
            Assert.AreEqual(0, _game.Context.Counters.Get(LogisticsCounters.FleetFuel), 1e-9);
            Assert.AreSame(_fleet.Find("TTE-01"), _fleet.Available(Type("veh.truck6x6")), "A igual depósito y chasis, el registro más antiguo.");
        }

        [Test]
        public void OrdersAreRefusedForAuthorizationCapacityQueueAndMaterial()
        {
            Form();
            Assert.AreEqual(FleetOrderResult.Invalid, Run(new OrderVehicleCommand("veh.none")).Result);
            SetStock(ItemKeys.Scrap, 5000);
            SetStock(ItemKeys.SpareParts, 500);
            SetStock(ItemKeys.Brass, 500);
            Assert.AreEqual(FleetOrderResult.Unauthorized, Run(new OrderVehicleCommand("veh.armored")).Result);
            Assert.AreEqual(FleetOrderResult.Unauthorized, Run(new OrderVehicleCommand("veh.helo")).Result);
            Grant("unl.fleet.armored");
            Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.armored")).Result);
            Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.pickup")).Result);
            Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.pickup")).Result);
            Assert.AreEqual(6, _fleet.Occupied);
            Assert.AreEqual(FleetOrderResult.NoCapacity, Run(new OrderVehicleCommand("veh.pickup")).Result);
            var model = new FleetModel();
            model.Refresh(_game);
            Assert.AreEqual("PARQUE COMPLETO (6/6 PLAZAS)", model.Types.Single(t => t.Id == "veh.pickup").BlockText);

            Modifier("test.yard", StatKeys.FleetCapacity, ModifierKind.Add, 10);
            Minutes(1);
            Assert.AreEqual(16, _fleet.Capacity);
            SetStock(ItemKeys.Scrap, 5000);
            SetStock(ItemKeys.SpareParts, 500);
            Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.pickup")).Result);
            Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.pickup")).Result);
            Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.pickup")).Result);
            Assert.AreEqual(FleetState.MaxQueue, _fleet.Queue.Count);
            Assert.AreEqual(FleetOrderResult.QueueFull, Run(new OrderVehicleCommand("veh.pickup")).Result);

            Assert.AreEqual(FleetOrderResult.Done, Run(new CancelVehicleOrderCommand(_fleet.Queue[5].Ticket)).Result);
            SetStock(ItemKeys.Scrap, 100);
            Assert.AreEqual(FleetOrderResult.NoMaterial, Run(new OrderVehicleCommand("veh.pickup")).Result);
            Assert.AreEqual(100, Amount(ItemKeys.Scrap), 1e-9, "Un alta rechazada no consume material.");
            Assert.AreEqual(FleetOrderResult.Invalid, Run(new CancelVehicleOrderCommand(999)).Result);
        }

        [Test]
        public void CancellingReturnsUnbuiltMaterialAndBaysWorkInParallel()
        {
            Form();
            SetStock(ItemKeys.Scrap, 450);
            SetStock(ItemKeys.SpareParts, 30);
            OrderVehicleCommand first = Run(new OrderVehicleCommand("veh.pickup"));
            Minutes(60);
            Assert.AreEqual(0.25, _fleet.Queue[0].Progress, 1e-9);
            SetStock(ItemKeys.Scrap, 0);
            SetStock(ItemKeys.SpareParts, 0);
            Assert.AreEqual(FleetOrderResult.Done, Run(new CancelVehicleOrderCommand(first.Ticket)).Result);
            Assert.AreEqual(112.5, Amount(ItemKeys.Scrap), 1e-9, "Se recupera lo no montado: 75 % del material.");
            Assert.AreEqual(7.5, Amount(ItemKeys.SpareParts), 1e-9);
            Assert.AreEqual(0, _fleet.Queue.Count);
            Assert.IsTrue(Logged("ALTA N.º " + first.Ticket + " (CAMIONETA 4X4) CANCELADA CON EL MONTAJE AL 25 %"));

            Modifier("test.bays", StatKeys.FleetBays, ModifierKind.Add, 1);
            Minutes(1);
            Assert.AreEqual(2, _fleet.Bays);
            SetStock(ItemKeys.Scrap, 450);
            SetStock(ItemKeys.SpareParts, 30);
            Run(new OrderVehicleCommand("veh.pickup"));
            Run(new OrderVehicleCommand("veh.pickup"));
            OrderVehicleCommand third = Run(new OrderVehicleCommand("veh.pickup"));
            Assert.IsTrue(Logged("EN ESPERA DE NAVE (1 POR DELANTE)"));
            Minutes(2);
            Assert.IsTrue(_fleet.Queue[0].InBay && _fleet.Queue[1].InBay);
            Assert.IsFalse(_fleet.Queue[2].InBay);
            var model = new FleetModel();
            model.Refresh(_game);
            StringAssert.StartsWith("EN ESPERA DE NAVE · ALTA ESTIMADA EN 7 H 58 MIN", model.Orders[2].Text);
            Minutes(4 * 60 - 2);
            Assert.AreEqual(1, _fleet.Queue.Count, "Dos naves: dos altas a la vez.");
            Minutes(1);
            Assert.AreEqual(third.Ticket, _fleet.Queue[0].Ticket);
            Assert.IsTrue(Logged("NAVE DE PREPARACIÓN LIBRE. COMIENZA EL MONTAJE DEL ALTA N.º " + third.Ticket));
            CollectionAssert.AreEqual(new[] { "LIG-01", "LIG-02", "TTE-01", "LIG-03", "LIG-04" }, _fleet.Units.Select(u => u.Callsign).ToArray());
        }

        [Test]
        public void RefuelQueueSortsLikeListSortWithTiesBrokenBySerial()
        {
            Form();
            FleetUnit a = _fleet.Find("LIG-01"), b = _fleet.Find("LIG-02"), t = _fleet.Find("TTE-01");
            var units = new System.Collections.Generic.List<FleetUnit> { a, b, t };
            // 50/80 y 187,5/300: los tres al 62,5 % exacto, y solo el número de unidad desempata.
            Burn(a, 30);
            Burn(b, 30);
            Burn(t, 112.5);
            Assert.AreEqual(1, units.Select(u => u.FuelFraction).Distinct().Count());
            AssertSortsLikeListSort(units);

            Burn(b, 10);
            Burn(t, 15);
            Assert.AreEqual(3, units.Select(u => u.FuelFraction).Distinct().Count());
            AssertSortsLikeListSort(units);
        }

        private void Burn(FleetUnit unit, double liters)
        {
            Assert.IsTrue(_fleet.TryAssign(unit, "PRUEBA"));
            Assert.AreEqual(liters, _fleet.Burn(unit, liters), 1e-9);
            Assert.IsTrue(_fleet.Release(unit, true));
        }

        private static void AssertSortsLikeListSort(System.Collections.Generic.List<FleetUnit> units)
        {
            var rng = new System.Random(7);
            for (int round = 0; round < 40; round++)
            {
                var sorted = units.OrderBy(_ => rng.Next()).ToList();
                var expected = new System.Collections.Generic.List<FleetUnit>(sorted);
                FleetState.SortForRefuel(sorted);
                expected.Sort(FleetState.RefuelCompare);
                CollectionAssert.AreEqual(expected, sorted);
                for (int i = 1; i < sorted.Count; i++) Assert.Less(FleetState.RefuelCompare(sorted[i - 1], sorted[i]), 0);
            }
        }

        [Test]
        public void OwnFuelRefuelsLowestTankFirstAndWarnsWhenDepotIsDry()
        {
            Form();
            Grant(FleetState.OwnFuelUnlock);
            Minutes(1);
            Assert.IsTrue(_fleet.OwnFuel);
            Assert.IsTrue(Logged("EL ALTO MANDO DEJA DE ABASTECER AL PARQUE MÓVIL"));

            FleetUnit a = _fleet.Find("LIG-01");
            FleetUnit b = _fleet.Find("LIG-02");
            Assert.IsTrue(_fleet.TryAssign(a, "PRUEBA"));
            Assert.AreEqual(60, _fleet.Burn(a, 60), 1e-9);
            Assert.IsTrue(_fleet.Release(a, true));
            Assert.IsTrue(_fleet.TryAssign(b, "PRUEBA"));
            _fleet.Burn(b, 30);
            Assert.IsTrue(_fleet.Release(b, true));
            SetStock(ItemKeys.Fuel, 10);
            Minutes(1);
            Assert.Greater(a.Fuel, 20, "El depósito más bajo reposta primero.");
            Assert.AreEqual(50, b.Fuel, 1e-9);
            Assert.AreEqual(0, Amount(ItemKeys.Fuel), 1e-9);
            Assert.IsTrue(_fleet.DryAlerted);
            Assert.IsTrue(Logged("DEPÓSITO DE BASE CENTRAL SIN GASÓLEO PARA EL PARQUE MÓVIL: 2 VEHÍCULOS CON DEPÓSITO INCOMPLETO"));
            Assert.IsTrue(FleetModel.DashboardAlert(_game));
            StringAssert.EndsWith("SIN GASÓLEO PARA REPOSTAR", FleetModel.DashboardText(_game));
            int alerts = Count("SIN GASÓLEO PARA EL PARQUE MÓVIL");
            Minutes(5);
            Assert.AreEqual(alerts, Count("SIN GASÓLEO PARA EL PARQUE MÓVIL"), "Un solo aviso.");

            double drawn = _game.Context.Counters.Get(LogisticsCounters.FleetFuel);
            SetStock(ItemKeys.Fuel, 300);
            Minutes(5);
            Assert.IsFalse(_fleet.DryAlerted);
            Assert.IsTrue(Logged("SE REANUDA EL REPOSTAJE DEL PARQUE MÓVIL"));
            Assert.AreEqual(80, a.Fuel, 1e-9);
            Assert.AreEqual(80, b.Fuel, 1e-9);
            Assert.Greater(_game.Context.Counters.Get(LogisticsCounters.FleetFuel), drawn);
            Assert.Greater(_fleet.FuelDrawn, 0);
        }

        [Test]
        public void AssignmentWearAndDecommissionFollowTheUnitRecord()
        {
            Form();
            VehicleDefinition pickup = Type("veh.pickup");
            FleetUnit a = _fleet.Find("LIG-01");
            FleetUnit b = _fleet.Find("LIG-02");
            Assert.IsTrue(_fleet.TryAssign(b, "CONVOY 1"));
            Assert.IsFalse(_fleet.TryAssign(b, "CONVOY 2"), "Una unidad asignada no se reasigna.");
            Assert.AreSame(a, _fleet.Available(pickup));
            Assert.AreEqual(FleetOrderResult.NotInBase, Run(new DecommissionVehicleCommand(b.Serial)).Result);
            _fleet.Drive(b, 1000, 2);
            _fleet.Burn(b, 70);
            Assert.AreEqual(1000, b.Odometer, 1e-9);
            Assert.AreEqual(1 - 0.012 * 10 * 2, b.Condition, 1e-12, "Desgaste por 100 km × factor de firme.");
            Minutes(3);
            Assert.AreEqual(10, b.Fuel, 1e-9, "Fuera del parque no reposta.");
            var model = new FleetModel();
            model.Refresh(_game);
            Assert.AreEqual("EN SERVICIO: CONVOY 1", model.Units[1].StatusText);
            Assert.IsFalse(model.Units[1].CanDecommission);
            StringAssert.Contains("1 EN SERVICIO", FleetModel.DashboardText(_game));
            Assert.IsTrue(_fleet.Release(b, true));
            Assert.AreEqual(1, b.Trips);
            Assert.IsFalse(b.Ready, "Vuelve con el depósito en reserva.");
            Minutes(2);
            Assert.IsTrue(b.Ready);

            SetStock(ItemKeys.Scrap, 0);
            SetStock(ItemKeys.SpareParts, 0);
            Assert.AreEqual(FleetOrderResult.Done, Run(new DecommissionVehicleCommand(b.Serial)).Result);
            Assert.IsNull(_fleet.Find("LIG-02"));
            Assert.AreEqual(150 * 0.5 * 0.76, Amount(ItemKeys.Scrap), 1e-9, "Mitad del coste por el estado del chasis.");
            Assert.AreEqual(10 * 0.5 * 0.76, Amount(ItemKeys.SpareParts), 1e-9);
            Assert.AreEqual(1, _fleet.TotalDecommissioned);
            Assert.IsTrue(Logged("BAJA DEL VEHÍCULO LIG-02 (CAMIONETA 4X4) CON 1000 KM Y CHASIS AL 76 %"));

            _fleet.Drive(a, 5000, 2);
            Assert.IsTrue(a.Unserviceable);
            Assert.IsFalse(a.Ready);
            Assert.IsNull(_fleet.Available(pickup), "Chasis fuera de servicio: no sale.");
            Assert.IsFalse(_fleet.TryAssign(a, "CONVOY 3"));

            SetStock(ItemKeys.Scrap, 200);
            SetStock(ItemKeys.SpareParts, 20);
            Run(new OrderVehicleCommand("veh.pickup"));
            Minutes(4 * 60 + 1);
            Assert.IsNotNull(_fleet.Find("LIG-03"), "Los indicativos no se reutilizan.");
            Assert.IsNull(_fleet.Find("LIG-02"));
        }

        [Test]
        public void FleetSurvivesSaveAndLoadAndEvolvesDeterministically()
        {
            Form();
            Grant(FleetState.OwnFuelUnlock);
            UpgradeState upgrades = _game.Context.Services.Get<UpgradeState>();
            upgrades.SetLevel("upg.fleet.bays", 1, _game.Context.Modifiers);
            upgrades.SetLevel("upg.fleet.pump", 1, _game.Context.Modifiers);
            upgrades.SetLevel("upg.fleet.yard", 1, _game.Context.Modifiers);
            Minutes(1);
            Assert.AreEqual(2, _fleet.Bays, "Mejora de nave de preparación.");
            Assert.AreEqual(30, _fleet.PumpRate, 1e-9, "Surtidor de alto caudal: +50 %.");
            Assert.AreEqual(9, _fleet.Capacity, "Ampliación del parque: +3 plazas.");
            SetStock(ItemKeys.Scrap, 1400);
            SetStock(ItemKeys.SpareParts, 70);
            SetStock(ItemKeys.Fuel, 400);
            Run(new OrderVehicleCommand("veh.truck6x6"));
            Run(new OrderVehicleCommand("veh.pickup"));
            Run(new OrderVehicleCommand("veh.pickup"));
            Assert.AreEqual(3, _fleet.Queue.Count);
            _eco.Base.SetCapacity(Item(ItemKeys.Scrap), 500); // capacidad de catálogo: la partida cargada la recalcula.
            FleetUnit t = _fleet.Find("TTE-01");
            _fleet.TryAssign(t, "RECONOCIMIENTO 7");
            _fleet.Drive(t, 140, 1);
            _fleet.Burn(t, 49);
            FleetUnit l = _fleet.Find("LIG-02");
            _fleet.TryAssign(l, "ENLACE");
            _fleet.Burn(l, 70);
            _fleet.Release(l, true);
            Minutes(90);
            Run(new DecommissionVehicleCommand(_fleet.Find("LIG-01").Serial));

            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                FleetState loaded = load.Game.Context.Services.Get<FleetState>();
                CollectionAssert.AreEqual(_fleet.Units.Select(u => u.Callsign).ToArray(), loaded.Units.Select(u => u.Callsign).ToArray());
                FleetUnit lt = loaded.Find("TTE-01");
                Assert.AreEqual(FleetUnitStatus.Assigned, lt.Status);
                Assert.AreEqual("RECONOCIMIENTO 7", lt.Assignment);
                Assert.AreEqual(140, lt.Odometer, 1e-9);
                Assert.AreEqual(t.Condition, lt.Condition, 1e-12);
                Assert.AreEqual(_fleet.Queue.Count, loaded.Queue.Count);
                Assert.AreEqual(_fleet.Queue[0].Remaining, loaded.Queue[0].Remaining, 1e-9);
                Assert.AreEqual(_fleet.NextSerial, loaded.NextSerial);
                Assert.AreEqual(1, loaded.TotalDecommissioned);
                for (int i = 0; i < 12; i++)
                {
                    _game.Step(_tps * 60);
                    load.Game.Step(_tps * 60);
                }

                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "El parque cargado evoluciona igual.");
                Assert.AreEqual(_fleet.Units.Count, loaded.Units.Count);
                Assert.IsNotNull(loaded.Find("TTE-02"));
                Assert.IsNotNull(loaded.Find("LIG-03"));
                Assert.IsTrue(Logged("PARTE DE FLOTA: "));
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void ThePanelWritesAsBeforeAndKeepsWhatItSays()
        {
            var check = new FleetPanelCheck();
            void Check(string where) => check.Check(_game, where);
            void Watch(int minutes, string where, Func<bool> until = null)
            {
                for (int i = 0; i < minutes; i++)
                {
                    if (until != null && until()) return;
                    Minutes(1);
                    Check(where + " +" + (i + 1) + " MIN");
                }

                if (until != null) Assert.IsTrue(until(), where);
            }

            Check("sin parque");
            Form();
            Check("parque constituido");
            SetStock(ItemKeys.Scrap, 0);
            SetStock(ItemKeys.SpareParts, 0);
            Check("sin material");
            SetStock(ItemKeys.Scrap, 20000);
            SetStock(ItemKeys.SpareParts, 2000);
            SetStock(ItemKeys.Brass, 2000);
            Check("con material");

            // Altas: una en la nave y dos en espera; la última se cancela a medias.
            for (int i = 0; i < 3; i++) Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.pickup")).Result);
            Check("tres altas");
            Watch(90, "montaje");
            Assert.AreEqual(FleetOrderResult.Done, Run(new CancelVehicleOrderCommand(_fleet.Queue[2].Ticket)).Result);
            Check("alta cancelada");
            Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.truck6x6")).Result);
            Assert.AreEqual(0, _fleet.FreeSlots);
            Check("parque completo");

            // Dos naves y la cola de altas completa.
            Modifier("test.yard", StatKeys.FleetCapacity, ModifierKind.Add, 10);
            Modifier("test.bays", StatKeys.FleetBays, ModifierKind.Add, 1);
            Minutes(1);
            Check("dos naves");
            while (_fleet.Queue.Count < FleetState.MaxQueue) Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.pickup")).Result);
            Check("cola completa");
            Watch(24 * 60, "altas", () => _fleet.Queue.Count == 0);

            // Dos salidas de servicio de una camioneta.
            FleetUnit a = _fleet.Find("LIG-01");
            for (int trip = 0; trip < 2; trip++)
            {
                Assert.IsTrue(_fleet.TryAssign(a, "CONVOY " + (trip + 1)));
                _fleet.Drive(a, 150, 1);
                _fleet.Burn(a, 20);
                Check("en servicio " + trip);
                Assert.IsTrue(_fleet.Release(a, true));
                Watch(20, "de vuelta " + trip, () => a.Ready && !a.Refueling);
            }

            // Gasóleo propio, sin gasóleo en el depósito y de nuevo con él.
            Grant(FleetState.OwnFuelUnlock);
            Minutes(1);
            Check("gasóleo propio");
            SetStock(ItemKeys.Fuel, 0);
            FleetUnit b = _fleet.Find("LIG-02");
            Assert.IsTrue(_fleet.TryAssign(b, "PRUEBA"));
            _fleet.Burn(b, 70);
            Assert.IsTrue(_fleet.Release(b, true));
            Watch(5, "sin gasóleo", () => _fleet.DryAlerted);
            SetStock(ItemKeys.Fuel, 5000);
            Assert.IsTrue(_fleet.TryAssign(a, "PRUEBA"));
            _fleet.Burn(a, 30);
            Assert.IsTrue(_fleet.Release(a, true));
            Watch(30, "repostando", () => !a.Refueling && !b.Refueling);

            // Una escolta sin cajas: repostando y remunicionando.
            Grant("unl.fleet.escort");
            ItemId ammo = Type("veh.escort").Escort.Ammo;
            _eco.Base.SetAmount(ammo, 0);
            Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.escort")).Result);
            Watch(11 * 60, "alta de la escolta", () => _fleet.Find("ESC-01") != null);
            FleetUnit esc = _fleet.Find("ESC-01");
            Watch(30, "escolta sin cajas", () => !esc.Refueling);
            if (_eco.Base.Capacity(ammo) < 20) _eco.Base.SetCapacity(ammo, 20);
            _eco.Base.SetAmount(ammo, 20);
            Watch(30, "escolta remunicionada", () => !esc.Rearming);
            // Una camioneta de alta tras la escolta: con la baja de LIG-02, su fila pasa a ser la que tenía la escolta.
            Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.pickup")).Result);
            Watch(5 * 60, "camioneta tras la escolta", () => _fleet.Queue.Count == 0);

            // Taller, chasis fuera de servicio y bajas.
            FleetUnit t = _fleet.Find("TTE-01");
            _fleet.Drive(t, 100, (t.Condition - 0.5) / (t.Definition.WearPer100Km));
            SetStock("cmp.bearing", 40);
            SetStock("cmp.filter", 40);
            RepairResult sent = Run(new SendToWorkshopCommand(t.Serial)).Result;
            Assert.AreEqual(RepairResult.Done, sent);
            Watch(24 * 60, "en el taller", () => t.Status != FleetUnitStatus.Workshop);
            _fleet.Drive(b, 5000, 2);
            Assert.IsTrue(b.Unserviceable);
            Check("fuera de servicio");
            Assert.AreEqual(FleetOrderResult.Done, Run(new DecommissionVehicleCommand(b.Serial)).Result);
            Check("una baja");
            Assert.AreEqual(FleetOrderResult.Done, Run(new DecommissionVehicleCommand(_fleet.Find("LIG-03").Serial)).Result);
            Check("dos bajas");

            var required = new[]
            {
                "oculto", "gasóleo del Alto Mando", "gasóleo propio", "sin gasóleo", "sin adscritos", "varios adscritos", "una nave", "varias naves",
                "sin autorizar", "sin material", "parque completo", "cola completa", "alta posible", "en preparación", "en nave 1", "en nave 2", "en espera de nave",
                "en servicio", "en taller", "fuera de servicio en base", "listo en base", "listo en base repostando", "listo en base remunicionando",
                "sin estar listo en base repostando", "sin estar listo en base remunicionando", "sin estar listo en base repostando remunicionando",
                "autonomía", "escolta", "una salida", "salidas 2", "un alta", "altas 2", "una baja", "bajas 2",
            };
            CollectionAssert.IsSubsetOf(required, check.Seen, string.Join(", ", check.Seen.OrderBy(x => x)));
            Assert.Greater(check.Checks, 2000);
            Assert.Greater(check.Kept, 10 * check.Changed, "Lo que dice lo mismo se conserva: " + check.Kept + " conservados, " + check.Changed + " cambiados.");
        }

        [Test]
        public void ThePanelRecomposesWithoutAllocatingWhenWhatItSaysHoldsStill()
        {
            Form();
            Grant(FleetState.OwnFuelUnlock);
            Grant("unl.fleet.escort");
            SetStock(ItemKeys.Fuel, 2000);
            SetStock(ItemKeys.Scrap, 5000);
            SetStock(ItemKeys.SpareParts, 500);
            Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.pickup")).Result);
            Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.pickup")).Result);
            FleetUnit a = _fleet.Find("LIG-01");
            Assert.IsTrue(_fleet.TryAssign(a, "CONVOY 1"));
            Minutes(30);
            var check = new FleetPanelCheck();
            check.Check(_game, "antes");
            FleetModel model = check.Model;
            RouteNetworkState network = _game.Context.Services.Get<RouteNetworkState>();
            RouteEdgeState edge = network.Edges[0];
            Dictionary<string, string> before = PanelTexts.Of(model);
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
            Dictionary<string, string> now = PanelTexts.Of(model);
            foreach (KeyValuePair<string, string> text in before) Assert.AreSame(text.Value, now[text.Key], text.Key);
            Assert.Less(bytes, 64, "Sin reservas al recomponer lo que dice lo mismo: " + bytes + " B en 200 recomposiciones.");
            check.Check(_game, "después");
        }

        [Test]
        public void AnEscortWithoutConsumptionAndWithPartBoxesWritesAsBefore()
        {
            // Dos escoltas de una caja sin consumo (autonomía infinita) y, restauradas de una partida, con cajas a medias: con
            // 0,4 no está lista y no remuniciona (le falta menos de una caja); con 0,6 está lista.
            InMemoryCatalogSource src = ProjectCopy();
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Vehicles));
            JsonArray entries = doc.GetArray("entries");
            for (int i = 0; i < entries.Count; i++)
            {
                var o = (JsonObject)entries[i];
                if (o.GetString("id") != "veh.escort") continue;
                o.Set("issue", 2);
                o.Set("availableAtStart", true);
                o.Remove("unlock");
                o.Set("fuelPer100Km", 0);
                o.GetObject("escort").Set("loadout", 1).Set("boxesPerContact", 1);
            }

            src.Set(CatalogDocuments.Vehicles, JsonWriter.Write(doc));
            using GameManager game = GameComposition.CreateGame(TestGames.Config(), null, GameCatalog.Load(src));
            game.Start();
            game.Context.Services.Get<UnlockState>().GrantSilently(FleetState.Unlock);
            game.Step(60L * game.Config.TicksPerSecond);
            FleetState fleet = game.Context.Services.Get<FleetState>();
            FleetUnit esc = fleet.Find("ESC-01");
            Assert.IsNotNull(esc);
            Assert.IsTrue(double.IsInfinity(esc.RangeKm));
            var check = new FleetPanelCheck();
            check.Check(game, "escolta sin consumo");
            int row = fleet.Units.ToList().IndexOf(esc);
            Assert.AreEqual("DEPÓSITO " + esc.Fuel.ToString("0", CultureInfo.InvariantCulture) + "/" + esc.TankLiters.ToString("0", CultureInfo.InvariantCulture) + " L",
                check.Model.Units[row].FuelText, "Sin consumo no escribe la autonomía.");

            JsonObject state = fleet.CaptureState();
            JsonArray units = state.GetArray("units");
            int second = fleet.Find("ESC-02").Serial;
            for (int i = 0; i < units.Count; i++)
            {
                var u = (JsonObject)units[i];
                if (u.GetInt("serial") == esc.Serial) u.Set("ammo", 0.4);
                if (u.GetInt("serial") == second) u.Set("ammo", 0.6);
            }

            fleet.RestoreState(state, new RestoreContext(game.Context));
            esc = fleet.Find("ESC-01");
            FleetUnit ready = fleet.Find("ESC-02");
            Assert.IsFalse(esc.Ready || esc.Rearming || esc.Refueling || esc.Unserviceable);
            Assert.IsTrue(ready.Ready);
            var restored = new FleetPanelCheck(); // Como al cargar la partida: los vehículos restaurados son otros.
            restored.Check(game, "cajas a medias");
            Assert.AreEqual("EN BASE", restored.Model.Units[row].StatusText);
            StringAssert.StartsWith("DOTACIÓN 0/1 ", restored.Model.Units[row].AmmoText);
            StringAssert.StartsWith("DOTACIÓN 0/1 ", restored.Model.Units[fleet.Units.ToList().IndexOf(ready)].AmmoText, "Las cajas enteras, hacia abajo.");
            CollectionAssert.IsSubsetOf(new[] { "sin autonomía", "escolta" }, check.Seen);
            CollectionAssert.Contains(restored.Seen, "sin estar listo en base");
        }

        [Test]
        public void SaveWithUnknownVehicleTypeOrDuplicateSerialIsSanitized()
        {
            Form();
            JsonObject state = _fleet.CaptureState();
            JsonArray units = state.GetArray("units");
            units.Add(new JsonObject().Set("serial", 50).Set("type", "veh.retired").Set("number", 1));
            units.Add(new JsonObject().Set("serial", 1).Set("type", "veh.pickup").Set("number", 9));
            units.Add(new JsonObject().Set("serial", 7).Set("type", "veh.truck6x6").Set("number", 4).Set("status", 9).Set("fuel", 1e9).Set("condition", -3.0));
            state.GetArray("queue").Add(new JsonObject().Set("ticket", 3).Set("type", "veh.retired"));
            var context = new RestoreContext(_game.Context);
            _fleet.RestoreState(state, context);
            Assert.AreEqual(4, _fleet.Units.Count);
            FleetUnit t = _fleet.Find("TTE-04");
            Assert.AreEqual(FleetUnitStatus.InBase, t.Status);
            Assert.AreEqual(t.TankLiters, t.Fuel, 1e-9);
            Assert.AreEqual(0, t.Condition, 1e-12);
            Assert.AreEqual(8, _fleet.NextSerial, "El registro sigue al mayor número restaurado.");
            Assert.AreEqual(4, _fleet.LastNumber(Type("veh.truck6x6")));
            Assert.AreEqual(3, context.Warnings.Count, string.Join(" | ", context.Warnings));
        }
    }

    /// <summary>
    /// 0.0.90: refresca un panel del parque y lo compara con uno recién creado y con lo que escribía antes de componer en el
    /// búfer; lo que dice lo mismo que en el refresco anterior tiene que ser la misma cadena.
    /// </summary>
    internal sealed class FleetPanelCheck
    {
        private Dictionary<string, string> _last;
        private readonly double[] _bayFree = new double[FleetState.MaxBays];
        public int Checks;
        public int Kept;
        public int Changed;
        public readonly HashSet<string> Seen = new HashSet<string>();

        public FleetModel Model { get; } = new FleetModel();

        private static string F0(double v) => v.ToString("0", CultureInfo.InvariantCulture);

        private string Tag(string tag, string text)
        {
            Seen.Add(tag);
            return text;
        }

        public void Check(GameManager game, string where)
        {
            Model.Refresh(game);
            var fresh = new FleetModel();
            fresh.Refresh(game);
            Assert.AreEqual(fresh.Visible, Model.Visible, where);
            if (!Model.Visible)
            {
                Seen.Add("oculto");
                return;
            }

            Dictionary<string, string> now = PanelTexts.Of(Model);
            PanelTexts.AreEqual(PanelTexts.Of(fresh), now, where + " (recién creado) ");
            AsBefore(game, where);
            PanelTexts.Kept(_last, now, where + " ", ref Kept, ref Changed);
            _last = now;
            Checks++;
        }

        /// <summary>La situación de un vehículo como la concatenaba la 0.0.90 (<c>FleetModel.StatusOf</c>, que usaban el parque y el taller).</summary>
        internal static string StatusText(FleetUnit u)
        {
            switch (u.Status)
            {
                case FleetUnitStatus.Assigned: return "EN SERVICIO: " + u.Assignment;
                case FleetUnitStatus.Workshop: return "EN TALLER";
            }

            string at = u.Stationed ? "EN " + u.Home.Callsign : "EN BASE";
            if (u.Unserviceable) return at + " · CHASIS FUERA DE SERVICIO";
            if (!u.Refueling && !u.Rearming) return u.Ready ? (u.Stationed ? "LISTO EN " + u.Home.Callsign : "LISTO") : at;
            var sb = new StringBuilder(u.Ready ? (u.Stationed ? "LISTO EN " + u.Home.Callsign + " · " : "LISTO · ") : u.Stationed ? at + " · " : string.Empty);
            if (u.Refueling) sb.Append("REPOSTANDO ").Append(FleetSystem.Percent(u.FuelFraction));
            if (u.Rearming) sb.Append(u.Refueling ? " · " : string.Empty).Append("REMUNICIONANDO ").Append(ConvoyModel.AmmoOf(u));
            return sb.ToString();
        }

        private string StatusBefore(FleetUnit u)
        {
            string place = u.Stationed ? " destacado" : " en base";
            if (u.Status == FleetUnitStatus.Assigned) Tag("en servicio", null);
            else if (u.Status == FleetUnitStatus.Workshop) Tag("en taller", null);
            else if (u.Unserviceable) Tag("fuera de servicio" + place, null);
            else Tag((u.Ready ? "listo" : "sin estar listo") + place + (u.Refueling ? " repostando" : string.Empty) + (u.Rearming ? " remunicionando" : string.Empty), null);
            return StatusText(u);
        }

        /// <summary>Los textos del parque como los concatenaba la 0.0.90 antes de componerlos en el búfer.</summary>
        private void AsBefore(GameManager game, string where)
        {
            SimulationContext context = game.Context;
            FleetState state = context.Services.Get<FleetState>();
            EconomyState economy = context.Services.Get<EconomyState>();
            ItemCatalog items = state.Catalog.Items;
            FleetModel m = Model;
            Assert.AreEqual(state.Units.Count, m.Units.Count, where);
            for (int i = 0; i < state.Units.Count; i++)
            {
                FleetUnit u = state.Units[i];
                FleetUnitRow row = m.Units[i];
                string w = where + " · " + u.Callsign + " ";
                Assert.AreEqual(StatusBefore(u), row.StatusText, w + "situación");
                string range = double.IsInfinity(u.RangeKm) ? Tag("sin autonomía", string.Empty) : Tag("autonomía", " · AUTONOMÍA " + F0(u.RangeKm) + " KM");
                Assert.AreEqual("DEPÓSITO " + F0(u.Fuel) + "/" + F0(u.TankLiters) + " L" + range, row.FuelText, w + "depósito");
                Tag(u.Trips == 1 ? "una salida" : "salidas " + Math.Min(u.Trips, 2), null);
                Assert.AreEqual(F0(u.Odometer) + " KM · " + u.Trips + (u.Trips == 1 ? " SALIDA" : " SALIDAS") + " · CHASIS " + FleetSystem.Percent(u.Condition), row.RecordText, w + "registro");
                EscortProfile escort = u.Definition.Escort;
                Assert.AreEqual(escort != null
                    ? Tag("escolta", "DOTACIÓN " + F0(Math.Floor(u.Ammo + 1e-9)) + "/" + u.Loadout + " " + items[escort.Ammo].Name + " · POTENCIA DE FUEGO "
                        + escort.Firepower.ToString("0.0", CultureInfo.InvariantCulture))
                    : string.Empty, row.AmmoText, w + "dotación");
                Assert.AreEqual(u.Stationed ? Tag("destacado", "DESTACADO EN " + u.Home.Callsign) : "PARQUE DE BASE CENTRAL", row.HomeText, w + "parque");
                Assert.AreEqual("EL DESGUACE RECUPERA: " + FleetState.Salvage(u).Describe(items), row.SalvageText, w + "desguace");
            }

            Assert.AreEqual(state.Catalog.Vehicles.Count, m.Types.Count, where);
            for (int i = 0; i < m.Types.Count; i++)
            {
                VehicleDefinition v = state.Catalog.Vehicles[i];
                FleetTypeRow row = m.Types[i];
                string w = where + " · " + v.Code + " ";
                Assert.AreEqual(FleetModel.SpecOf(v), row.SpecText, w + "ficha");
                Assert.AreEqual(v.Cost.Describe(items) + " · MONTAJE " + FleetSystem.Hours(Math.Max(1, v.BuildHours * 60)), row.CostText, w + "coste");
                int count = state.Count(v);
                int ordered = state.Ordered(v);
                Assert.AreEqual("EN PARQUE " + count + (ordered > 0 ? Tag("en preparación", " · EN PREPARACIÓN " + ordered) : string.Empty), row.CountText, w + "cuenta");
                string block;
                if (!FleetSystem.Authorized(context, v))
                {
                    UnlockDefinition unlock;
                    block = Tag("sin autorizar", "REQUIERE AUTORIZACIÓN: " + (state.Catalog.Unlocks.TryGet(v.Unlock, out unlock) ? unlock.Name : v.Unlock));
                }
                else if (state.FreeSlots <= 0) block = Tag("parque completo", "PARQUE COMPLETO (" + state.Occupied + "/" + state.Capacity + " PLAZAS)");
                else if (state.Queue.Count >= FleetState.MaxQueue) block = Tag("cola completa", "COLA DE ALTAS COMPLETA");
                else if (!economy.Base.CanAfford(v.Cost)) block = Tag("sin material", "MATERIAL INSUFICIENTE");
                else block = Tag("alta posible", string.Empty);
                Assert.AreEqual(block, row.BlockText, w + "bloqueo");
            }

            Assert.AreEqual(state.Queue.Count, m.Orders.Count, where);
            int bays = Math.Max(1, Math.Min(_bayFree.Length, state.Bays));
            for (int b = 0; b < _bayFree.Length; b++) _bayFree[b] = 0;
            for (int i = 0; i < state.Queue.Count; i++)
            {
                FleetOrder q = state.Queue[i];
                FleetOrderRow row = m.Orders[i];
                Assert.AreEqual("SE RECUPERA: " + FleetState.Refund(q).Describe(items), row.RefundText, where + " · alta " + q.Ticket + " devolución");
                int bay = 0;
                for (int b = 1; b < bays; b++)
                {
                    if (_bayFree[b] < _bayFree[bay]) bay = b;
                }

                double eta = _bayFree[bay] + q.Remaining;
                _bayFree[bay] = eta;
                Assert.AreEqual(i < bays
                    ? Tag("en nave " + Math.Min(bay + 1, 2), "NAVE " + (bay + 1) + " · " + FleetSystem.Percent(q.Progress) + " · QUEDAN " + FleetSystem.Hours(q.Remaining))
                    : Tag("en espera de nave", "EN ESPERA DE NAVE · ALTA ESTIMADA EN " + FleetSystem.Hours(eta)), row.Text, where + " · alta " + q.Ticket);
            }

            Assert.AreEqual("PARQUE MÓVIL: " + state.Occupied + "/" + state.Capacity + " PLAZAS · " + state.Bays
                + (state.Bays == 1 ? Tag("una nave", " NAVE DE PREPARACIÓN") : Tag("varias naves", " NAVES DE PREPARACIÓN")) + " · SURTIDOR " + F0(state.PumpRate) + " L/MIN",
                m.StatusText, where + " situación");
            double liters, capacity;
            state.TankTotals(out liters, out capacity);
            string tanks = "EN DEPÓSITOS " + F0(liters) + "/" + F0(capacity) + " L";
            Assert.AreEqual(state.OwnFuel
                ? Tag("gasóleo propio", "REPOSTAJE DEL DEPÓSITO DE BASE CENTRAL: " + F0(economy.Base.View(state.FuelItem, Stockpile.Whole)) + " L DISPONIBLES · " + tanks
                    + (state.DryAlerted ? Tag("sin gasóleo", " · SIN GASÓLEO PARA REPOSTAR") : string.Empty))
                : Tag("gasóleo del Alto Mando", "REPOSTAJE ABASTECIDO POR EL ALTO MANDO · " + tanks), m.FuelText, where + " repostaje");
            double payload;
            int slots;
            state.ReadyLift(out payload, out slots);
            Assert.AreEqual("LISTOS " + state.ReadyCount + "/" + state.Units.Count + " · CAPACIDAD LISTA " + FleetSystem.Tonnes(payload) + " / " + slots + " POSICIONES",
                m.LiftText, where + " capacidad lista");
            IUnlockQuery unlocks;
            context.Services.TryGet(out unlocks);
            var attached = new StringBuilder();
            foreach (MotorPoolDutyDefinition d in state.Catalog.MotorPool)
            {
                if (!string.IsNullOrEmpty(d.RequiredUnlock) && (unlocks == null || !unlocks.IsUnlocked(d.RequiredUnlock))) continue;
                attached.Append(attached.Length == 0 ? string.Empty : Tag("varios adscritos", ", ")).Append(d.Name).Append(" (").Append(d.Vehicle.Name).Append(')');
            }

            Assert.AreEqual(attached.Length == 0 ? Tag("sin adscritos", string.Empty) : "ADSCRITOS A SERVICIOS FIJOS, FUERA DE LA FLOTA DE CONVOYES: " + attached,
                m.AttachedText, where + " adscritos");
            Tag(state.TotalAcquired == 1 ? "un alta" : "altas " + Math.Min(state.TotalAcquired, 2), null);
            Tag(state.TotalDecommissioned == 1 ? "una baja" : "bajas " + Math.Min(state.TotalDecommissioned, 2), null);
            Assert.AreEqual("EN CAMPAÑA: " + state.TotalAcquired + (state.TotalAcquired == 1 ? " ALTA · " : " ALTAS · ") + state.TotalDecommissioned
                + (state.TotalDecommissioned == 1 ? " BAJA · " : " BAJAS · ") + F0(state.FuelDrawn) + " L DEL DEPÓSITO PROPIO · "
                + F0(state.FuelSupplied) + " L DEL ALTO MANDO", m.SummaryText, where + " resumen");
        }
    }
}
