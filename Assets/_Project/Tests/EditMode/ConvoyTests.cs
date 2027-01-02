using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.28: despacho de convoyes, marcha por tramos, consumo, entrega en el puesto y regreso.</summary>
    public sealed class ConvoyTests
    {
        private GameManager _game;
        private ConvoyState _convoys;
        private FleetState _fleet;
        private RouteNetworkState _routes;
        private EconomyState _eco;
        private GameCatalog _catalog;
        private DockState _dock;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            Bind();
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private void Bind()
        {
            _convoys = _game.Context.Services.Get<ConvoyState>();
            _fleet = _game.Context.Services.Get<FleetState>();
            _routes = _game.Context.Services.Get<RouteNetworkState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _dock = _game.Context.Services.Get<DockState>();
            _tps = _game.Config.TicksPerSecond;
        }

        private void Grant(string unlock) => _game.Context.Services.Get<UnlockState>().GrantSilently(unlock);

        /// <summary>Constituye el centro de rutas y recibe la dotación del parque.</summary>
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

        private bool Logged(string text) => _game.Log.FindLatestContaining(text).IsValid;

        private ItemId Item(string key) => _eco.Catalog.Require(key);

        private double Amount(string key) => _eco.Base.Get(Item(key));

        private void SetStock(string key, double amount) => _eco.Base.SetAmount(Item(key), amount);

        private SectorDefinition Sector(string id) => _catalog.Sectors.Require(id);

        private Stockpile Depot(string sector) => _convoys.Depot(Sector(sector));

        private FleetUnit Unit(string callsign) => _fleet.Find(callsign);

        private static (string, double)[] Cargo(params (string, double)[] lines) => lines;

        /// <summary>Avanza minuto a minuto hasta que se cumple la condición (falla al agotar el plazo).</summary>
        private void Until(Func<bool> condition, int maxMinutes, string what)
        {
            for (int i = 0; i < maxMinutes; i++)
            {
                if (condition()) return;
                Minutes(1);
            }

            Assert.IsTrue(condition(), what);
        }

        [Test]
        public void OutpostDepotsAreRegisteredPerSector()
        {
            foreach (SectorDefinition sector in _catalog.Sectors)
            {
                Stockpile depot;
                Assert.IsTrue(_eco.TryGetLocation("loc." + sector.Id, out depot), sector.Id);
                Assert.AreSame(depot, _convoys.Depot(sector));
                StringAssert.StartsWith("PUESTO AVANZADO ", depot.DisplayName);
                ItemId box = Item("box.762");
                Assert.AreEqual(_eco.Catalog[box].BaseCapacity * ConvoyState.OutpostSupplyFactor, depot.Capacity(box), 1e-9);
                ItemId fuel = Item(ItemKeys.Fuel);
                Assert.AreEqual(_eco.Catalog[fuel].BaseCapacity * ConvoyState.OutpostFuelFactor, depot.Capacity(fuel), 1e-9);
                Assert.AreEqual(0, depot.Get(box));
            }
        }

        [Test]
        public void DispatchIsLockedUntilTheRouteCentreAndFleetAreFormed()
        {
            SetStock("plt.762", 4);
            var cmd = Run(new DispatchConvoyCommand("sec.north_bridge", new[] { 1 }, Cargo(("plt.762", 4))));
            Assert.AreEqual(ConvoyOrderResult.Locked, cmd.Result);
            Assert.AreEqual(ConvoyOrderResult.Locked, Run(new QuickConvoyCommand("sec.north_bridge", ConvoyKind.Pallets)).Result);
            Assert.AreEqual(4, Amount("plt.762"));
            Assert.AreEqual(0, _convoys.Convoys.Count);
        }

        [Test]
        public void PalletConvoyLoadsTravelsDeliversBoxesAndReturnsWithEmptyFrames()
        {
            TestGames.NoUpkeep(_game);
            Form();
            SetStock("plt.762", 6);
            SetStock("plt.9mm", 2);
            SetStock(ItemKeys.EmptyPallet, 0);
            FleetUnit truck = Unit("TTE-01");
            double startFuel = truck.Fuel;
            var cmd = Run(new DispatchConvoyCommand("sec.north_bridge", new[] { truck.Serial }, Cargo(("plt.762", 6), ("plt.9mm", 2))));
            Assert.AreEqual(ConvoyOrderResult.Done, cmd.Result);
            Assert.AreEqual(1, cmd.Number);
            Assert.AreEqual(0, Amount("plt.762"));
            Assert.AreEqual(0, Amount("plt.9mm"));
            Convoy c = _convoys.Find(1);
            Assert.IsNotNull(c);
            Assert.AreEqual(ConvoyPhase.Loading, c.Phase);
            Assert.AreEqual(8, c.Pallets);
            Assert.AreEqual(8 * 2, c.HandlingMinutes);
            Assert.AreEqual(ConvoyState.FormMinutes + 16, c.PhaseMinutes, 1e-9);
            Assert.AreEqual(truck.Definition.SpeedKmh, c.SpeedKmh);
            Assert.AreEqual(FleetUnitStatus.Assigned, truck.Status);
            Assert.AreEqual("CONVOY 1", truck.Assignment);
            Assert.AreSame(c, _convoys.Of(truck.Serial));
            Assert.IsTrue(c.Path.Count > 0, "Itinerario previsto desde el despacho.");
            Assert.IsTrue(Logged("CONVOY 1 EN FORMACIÓN PARA PUENTE NORTE (PN): TTE-01 · 8 PALÉS"));
            Assert.AreEqual(1, _game.Context.Counters.Get(LogisticsCounters.ConvoysDispatched));

            Until(() => c.Phase == ConvoyPhase.Outbound, 40, "El convoy sale tras la carga.");
            Assert.IsTrue(Logged("CONVOY 1 SALE DE BASE CENTRAL HACIA"));
            Until(() => c.Phase == ConvoyPhase.Unloading, 120, "El convoy llega al puesto.");
            Assert.AreEqual(_routes.Catalog.OutpostOf(Sector("sec.north_bridge")), c.At);
            Assert.IsTrue(c.Km >= 17.9, "Recorre al menos la ruta más corta: " + c.Km);
            Assert.IsTrue(c.Fuel > 0);
            Assert.IsTrue(Logged("CONVOY 1 EN "));
            Until(() => c.Phase == ConvoyPhase.Return, 30, "Descarga y emprende el regreso.");
            Stockpile depot = Depot("sec.north_bridge");
            Assert.AreEqual(6 * _dock.RuleForPallet(Item("plt.762")).BoxesPerPallet, depot.Get(Item("box.762")), 1e-9);
            Assert.AreEqual(2 * _dock.RuleForPallet(Item("plt.9mm")).BoxesPerPallet, depot.Get(Item("box.9mm")), 1e-9);
            Assert.AreEqual(8, c.Backload.Where(l => l.Item.Index == Item(ItemKeys.EmptyPallet).Index).Sum(l => l.Amount), 1e-9);
            Assert.IsTrue(Logged("CONVOY 1 DESCARGA EN PUESTO AVANZADO PUENTE NORTE"));
            Assert.IsTrue(Logged("CARGA DE VUELTA: 8 PALÉS VACÍOS"));
            Assert.IsTrue(c.UnitLoadKg[0] < 8 * 20, "Regresa casi en vacío.");

            Until(() => _convoys.Convoys.Count == 0, 120, "El convoy regresa a Base Central.");
            Assert.AreEqual(8, Amount(ItemKeys.EmptyPallet), 1e-9);
            Assert.AreEqual(FleetUnitStatus.InBase, truck.Status);
            Assert.AreEqual(1, truck.Trips);
            Assert.IsTrue(truck.Odometer >= 35.9, "Ida y vuelta: " + truck.Odometer);
            Assert.IsTrue(truck.Condition < 1);
            Assert.AreEqual(1, _convoys.TotalCompleted);
            Assert.AreEqual(8, _convoys.TotalPallets, 1e-9);
            Assert.AreEqual(6 * 24 + 2 * _dock.RuleForPallet(Item("plt.9mm")).BoxesPerPallet, _convoys.TotalBoxes, 1e-9);
            Assert.AreEqual(1, _game.Context.Counters.Get(LogisticsCounters.ConvoysCompleted));
            Assert.AreEqual(_convoys.TotalBoxes, _game.Context.Counters.Get(LogisticsCounters.DeliveredBoxes), 1e-6);
            Assert.IsTrue(Logged("CONVOY 1 DE REGRESO EN BASE CENTRAL"));

            // Consumo: entre el de ida y vuelta en vacío y el de plena carga.
            double perKm = truck.Definition.FuelPer100Km / 100;
            double burned = _convoys.TotalFuel;
            Assert.IsTrue(burned > _convoys.TotalKm * perKm * ConvoyState.EmptyFuelFactor, "Consumo mínimo en vacío.");
            Assert.IsTrue(burned < _convoys.TotalKm * perKm, "Menos que a plena carga.");
            Assert.AreEqual(burned, _game.Context.Counters.Get(LogisticsCounters.ConvoyFuel), 1e-6);
            Assert.IsTrue(truck.Fuel <= startFuel - burned + 1e-6 + truck.TankLiters, "El repostaje empieza al regresar.");
        }

        [Test]
        public void LoadedVehiclesBurnMoreThanEmptyOnes()
        {
            Form();
            SetStock("plt.762", 12);
            FleetUnit loaded = Unit("LIG-01");
            FleetUnit empty = Unit("LIG-02");
            // Dos convoyes de una camioneta al mismo puesto: uno con 2 palés (576 kg) y otro con uno solo.
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new DispatchConvoyCommand("sec.rail_depot", new[] { loaded.Serial }, Cargo(("plt.762", 2)))).Result);
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new DispatchConvoyCommand("sec.rail_depot", new[] { empty.Serial }, Cargo(("plt.762", 1)))).Result);
            Convoy a = _convoys.Find(1);
            Convoy b = _convoys.Find(2);
            Until(() => a.Phase == ConvoyPhase.Unloading && b.Phase == ConvoyPhase.Unloading, 200, "Ambos llegan.");
            Assert.AreEqual(a.Km, b.Km, 1e-6, "Mismo itinerario.");
            Assert.IsTrue(a.Fuel > b.Fuel, "Más carga, más gasóleo: " + a.Fuel + " / " + b.Fuel);
        }

        [Test]
        public void DispatchValidatesUnitsCargoStockAndLift()
        {
            Form();
            SetStock("plt.762", 10);
            FleetUnit pickup = Unit("LIG-01");
            FleetUnit truck = Unit("TTE-01");
            Assert.AreEqual(ConvoyOrderResult.Invalid, Run(new DispatchConvoyCommand("sec.nowhere", new[] { truck.Serial }, Cargo(("plt.762", 1)))).Result);
            Assert.AreEqual(ConvoyOrderResult.NoUnits, Run(new DispatchConvoyCommand("sec.north_bridge", new int[0], Cargo(("plt.762", 1)))).Result);
            Assert.AreEqual(ConvoyOrderResult.Invalid, Run(new DispatchConvoyCommand("sec.north_bridge", new[] { truck.Serial, truck.Serial }, Cargo(("plt.762", 1)))).Result);
            Assert.AreEqual(ConvoyOrderResult.Invalid, Run(new DispatchConvoyCommand("sec.north_bridge", new[] { 999 }, Cargo(("plt.762", 1)))).Result);
            Assert.AreEqual(ConvoyOrderResult.NoCargo, Run(new DispatchConvoyCommand("sec.north_bridge", new[] { truck.Serial }, Cargo())).Result);
            Assert.AreEqual(ConvoyOrderResult.Invalid, Run(new DispatchConvoyCommand("sec.north_bridge", new[] { truck.Serial }, Cargo(("plt.762", -1)))).Result);
            Assert.AreEqual(ConvoyOrderResult.NoStock, Run(new DispatchConvoyCommand("sec.north_bridge", new[] { truck.Serial }, Cargo(("plt.762", 11)))).Result);
            Assert.AreEqual(ConvoyOrderResult.NoLift, Run(new DispatchConvoyCommand("sec.north_bridge", new[] { pickup.Serial }, Cargo(("plt.762", 3)))).Result,
                "Tres palés de 288 kg superan los 800 kg de la camioneta.");
            Assert.AreEqual(ConvoyOrderResult.NotCargo, Run(new DispatchConvoyCommand("sec.north_bridge", new[] { truck.Serial }, Cargo(("res.scrap", 10)))).Result,
                "La chatarra no tiene embalaje de convoy.");
            Assert.AreEqual(ConvoyOrderResult.Invalid, Run(new DispatchConvoyCommand("sec.north_bridge", new[] { truck.Serial }, Cargo(("plt.762", 1.5)))).Result,
                "Los palés van enteros.");
            Assert.AreEqual(0, _convoys.Convoys.Count);
            Assert.AreEqual(10, Amount("plt.762"));

            Assert.AreEqual(ConvoyOrderResult.Done, Run(new DispatchConvoyCommand("sec.north_bridge", new[] { pickup.Serial }, Cargo(("plt.762", 2)))).Result);
            Assert.AreEqual(ConvoyOrderResult.UnitNotReady, Run(new DispatchConvoyCommand("sec.rail_depot", new[] { pickup.Serial }, Cargo(("plt.762", 1)))).Result,
                "La unidad ya está en convoy.");
            FleetUnit second = Unit("LIG-02");
            _fleet.Burn(second, second.Fuel * 0.6);
            Assert.IsFalse(second.Ready);
            Assert.AreEqual(ConvoyOrderResult.UnitNotReady, Run(new DispatchConvoyCommand("sec.rail_depot", new[] { second.Serial }, Cargo(("plt.762", 1)))).Result,
                "Depósito por debajo de la mitad.");
            Assert.AreEqual(8, Amount("plt.762"));
        }

        [Test]
        public void QuickPalletConvoyComposesMixedLoadWithTheFewestVehicles()
        {
            Form();
            SetStock("plt.762", 5);
            SetStock("plt.556", 5);
            SetStock("plt.9mm", 1);
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetConvoyLoadCommand(10, 3000)).Result);
            Assert.AreEqual(ConvoyOrderResult.NoChange, Run(new SetConvoyLoadCommand(10, 3000)).Result);
            var cmd = Run(new QuickConvoyCommand("sec.central_hospital", ConvoyKind.Pallets));
            Assert.AreEqual(ConvoyOrderResult.Done, cmd.Result);
            Convoy c = _convoys.Find(cmd.Number);
            Assert.AreEqual(10, c.Pallets);
            Assert.AreEqual(1, c.Serials.Length, "Un camión de 12 posiciones basta.");
            Assert.AreEqual(Unit("TTE-01").Serial, c.Serials[0]);
            Assert.AreEqual(1, c.Cargo.Count(l => l.Item.Index == Item("plt.9mm").Index), "Reparto por turno entre los tipos.");
            Assert.AreEqual(11 - 10, Amount("plt.762") + Amount("plt.556") + Amount("plt.9mm"), 1e-9);

            // Sin camión, la orden rápida se compone con las dos camionetas (sin exceder 800 kg cada una).
            SetStock("plt.762", 10);
            var second = Run(new QuickConvoyCommand("sec.north_bridge", ConvoyKind.Pallets));
            Assert.AreEqual(ConvoyOrderResult.Done, second.Result);
            Convoy d = _convoys.Find(second.Number);
            Assert.AreEqual(2, d.Serials.Length);
            Assert.AreEqual(4, d.Pallets, "Dos palés de 288 kg por camioneta.");
            Assert.AreEqual(ConvoyOrderResult.NoUnits, Run(new QuickConvoyCommand("sec.north_bridge", ConvoyKind.Pallets)).Result);
            Assert.AreEqual(ConvoyOrderResult.NoUnits, Run(new QuickConvoyCommand("sec.north_bridge", ConvoyKind.Fuel)).Result, "Sin cisternas.");
        }

        [Test]
        public void ATankerLoadViewComposesTheSameFuelAsTheStockAboveTheReserve()
        {
            TestGames.NoUpkeep(_game);
            Form();
            Grant("unl.lines.diesel");
            _eco.Base.SetCapacity(Item(ItemKeys.Scrap), 5000);
            SetStock(ItemKeys.Scrap, 5000);
            SetStock(ItemKeys.SpareParts, 100);
            _eco.Base.SetCapacity(Item(ItemKeys.Fuel), 6000);
            SetStock(ItemKeys.Fuel, 6000);
            Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.tanker")).Result);
            Until(() => _fleet.Count(_catalog.Vehicles.Require("veh.tanker")) == 1, 17 * 60, "Alta de la cisterna.");
            FleetUnit tanker = _fleet.Units.First(u => u.Definition.Id == "veh.tanker");
            Until(() => tanker.Ready, 60, "Cisterna repostada.");

            // Lo que compone ComposeFuel solo depende de lo disponible por la cuenta de la vista: el mismo resultado,
            // las mismas unidades y la misma carga, también en los límites de un litro y de la reserva.
            ItemId fuel = Item(ItemKeys.Fuel);
            var serials = new List<int>();
            var cargo = new List<ConvoyLoad>();
            var viewSerials = new List<int>();
            var viewCargo = new List<ConvoyLoad>();
            int compared = 0;
            foreach (double keep in new[] { 0, 150, 1500.5 })
            {
                foreach (double liters in new[] { 0, 0.5, 1, 700, 4000, 4000.25, 1e7 })
                {
                    foreach (double have in new[] { 0, 0.3, 1, keep - 0.5, keep, keep + 0.4, keep + 0.9999999995, keep + 1, keep + 1.5,
                                 keep + liters - 0.5, keep + liters, keep + liters + 10.7, 12345.678, 1e6 })
                    {
                        if (have < 0) continue;
                        double before = ConvoyPlanner.ComposeFuel(_fleet, Math.Max(0, have - keep), fuel, liters, serials, cargo);
                        double view = ConvoyPlanner.TankerLoad(have, keep, liters);
                        double now = ConvoyPlanner.ComposeFuel(_fleet, view, fuel, liters, viewSerials, viewCargo);
                        string at = "hay " + have + ", reserva " + keep + ", cisterna " + liters;
                        Assert.AreEqual(BitConverter.DoubleToInt64Bits(before), BitConverter.DoubleToInt64Bits(now), at);
                        CollectionAssert.AreEqual(serials, viewSerials, at);
                        Assert.AreEqual(cargo.Count, viewCargo.Count, at);
                        for (int k = 0; k < cargo.Count; k++)
                        {
                            Assert.AreEqual(cargo[k].Item, viewCargo[k].Item, at);
                            Assert.AreEqual(BitConverter.DoubleToInt64Bits(cargo[k].Amount), BitConverter.DoubleToInt64Bits(viewCargo[k].Amount), at);
                        }

                        compared++;
                    }
                }
            }

            Assert.Greater(compared, 250);
        }

        [Test]
        public void FuelConvoyDeliversDieselByTankerKeepingTheReserve()
        {
            TestGames.NoUpkeep(_game);
            Form();
            Grant("unl.lines.diesel");
            _eco.Base.SetCapacity(Item(ItemKeys.Scrap), 5000);
            SetStock(ItemKeys.Scrap, 5000);
            SetStock(ItemKeys.SpareParts, 100);
            _eco.Base.SetCapacity(Item(ItemKeys.Fuel), 6000);
            SetStock(ItemKeys.Fuel, 6000);
            Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.tanker")).Result);
            Until(() => _fleet.Count(_catalog.Vehicles.Require("veh.tanker")) == 1, 17 * 60, "Alta de la cisterna.");
            FleetUnit tanker = _fleet.Units.First(u => u.Definition.Id == "veh.tanker");
            Until(() => tanker.Ready, 60, "Cisterna repostada.");
            double fuel = Amount(ItemKeys.Fuel);
            var cmd = Run(new QuickConvoyCommand("sec.rail_depot", ConvoyKind.Fuel, fuel - 1500));
            Assert.AreEqual(ConvoyOrderResult.Done, cmd.Result);
            Convoy c = _convoys.Find(cmd.Number);
            Assert.AreEqual(1500, c.Liters, 1e-9, "Lleva lo que exceda de la reserva (por debajo de los litros por cisterna).");
            Assert.AreEqual(Math.Ceiling(1500 / ConvoyState.PumpLitersPerMinute), c.HandlingMinutes, 1e-9);
            Assert.AreEqual(1500 * ConvoyPlanner.FuelDensity, c.MassKg, 1e-6);
            Until(() => _convoys.Convoys.Count == 0, 300, "Entrega y regreso.");
            Assert.AreEqual(1500, Depot("sec.rail_depot").Get(Item(ItemKeys.Fuel)), 1e-6);
            Assert.AreEqual(1500, _convoys.TotalLiters, 1e-6);
            Assert.AreEqual(1500, _game.Context.Counters.Get(LogisticsCounters.DeliveredFuel), 1e-6);
            Assert.IsTrue(Logged("1500 L DE COMBUSTIBLE"));
        }

        [Test]
        public void FullOutpostDepotSendsTheSurplusBack()
        {
            TestGames.NoUpkeep(_game);
            Form();
            Stockpile depot = Depot("sec.north_bridge");
            ItemId box = Item("box.762");
            depot.SetAmount(box, depot.Capacity(box) - 2 * 24 - 5);
            SetStock("plt.762", 4);
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new DispatchConvoyCommand("sec.north_bridge", new[] { Unit("TTE-01").Serial }, Cargo(("plt.762", 4)))).Result);
            Convoy c = _convoys.Find(1);
            Until(() => c.Phase == ConvoyPhase.Return, 200, "Descarga.");
            Assert.AreEqual(depot.Capacity(box) - 5, depot.Get(box), 1e-9, "Solo palés completos que caben.");
            Assert.AreEqual(2, c.Backload.Where(l => l.Item.Index == Item("plt.762").Index).Sum(l => l.Amount), 1e-9);
            Assert.IsTrue(Logged("DEPÓSITO DEL PUESTO LLENO, REGRESA SIN DESCARGAR: 2 PALÉS 7.62MM"));
            Until(() => _convoys.Convoys.Count == 0, 200, "Regreso.");
            Assert.AreEqual(2, Amount("plt.762"), 1e-9, "Los palés vuelven al muelle.");
            Assert.AreEqual(2, Amount(ItemKeys.EmptyPallet), 1e-9);
        }

        [Test]
        public void ConvoyHaltsOnABlockedLegAndReroutesAroundClosures()
        {
            Form();
            SetStock("plt.762", 4);
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new DispatchConvoyCommand("sec.north_bridge", new[] { Unit("TTE-01").Serial }, Cargo(("plt.762", 2)))).Result);
            Convoy c = _convoys.Find(1);
            Until(() => c.Leg != null && c.LegKm > 1, 60, "En marcha por el primer tramo.");
            RouteEdgeState leg = c.Leg;
            Assert.IsTrue(RouteIncidents.Block(_game.Context, _routes, leg, 20, 1));
            Minutes(2);
            Assert.AreEqual(ConvoyHalt.LegBlocked, c.Halt);
            double km = c.LegKm;
            Minutes(5);
            Assert.AreEqual(km, c.LegKm, 1e-9, "Detenido mientras la vía está cortada.");
            Assert.IsTrue(Logged("CONVOY 1 DETENIDO EN " + leg.Definition.Name));
            Assert.AreEqual(1, _convoys.HaltedCount);
            Until(() => c.Halt == ConvoyHalt.None, 60, "Reanuda tras el despeje de los zapadores.");
            Assert.IsTrue(Logged("CONVOY 1 REANUDA LA MARCHA POR " + leg.Definition.Name));

            // En el puesto: se cierra la ruta de regreso prevista y reitinera por otra.
            Until(() => c.Phase == ConvoyPhase.Unloading, 120, "Llega.");
            Assert.AreEqual(RouteOrderResult.Done, Run(new SetRouteClosedCommand("rt.bridge", true)).Result);
            Until(() => c.Phase == ConvoyPhase.Return, 30, "Regresa.");
            Until(() => c.Leg != null, 5, "Toma el primer tramo de regreso.");
            Assert.AreNotEqual("rt.bridge", c.Leg.Definition.Id);
            Until(() => _convoys.Convoys.Count == 0, 400, "Regreso por el itinerario alternativo.");
        }

        [Test]
        public void EveryConvoyReportSaysWordForWordWhatItSaidWhenItWasConcatenated()
        {
            // 0.0.96: cada parte se redacta en el búfer del sistema y se publica con una sola cadena.
            TestGames.NoUpkeep(_game);
            Form();
            var sink = new ListLogSink();
            _game.Log.AddSink(sink);
            Stockpile depot = Depot("sec.north_bridge");
            ItemId box = Item("box.762");
            depot.SetAmount(box, depot.Capacity(box) - 2 * 24 - 5);
            ItemId frame = Item(ItemKeys.EmptyPallet);
            _eco.Base.SetAmount(frame, _eco.Base.Capacity(frame) - 1);
            SetStock("plt.762", 5);

            // El puesto, casi lleno, devuelve dos palés; en Base Central solo cabe uno de los vacíos.
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new DispatchConvoyCommand("sec.north_bridge", new[] { Unit("TTE-01").Serial }, Cargo(("plt.762", 4)))).Result);
            Until(() => _convoys.Convoys.Count == 0, 400, "Primer convoy.");

            // Vía cortada a la ida, sin gasóleo y a remolque, y al regreso el tramo siguiente cerrado.
            FleetUnit pickup = Unit("LIG-01");
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new DispatchConvoyCommand("sec.north_bridge", new[] { pickup.Serial }, Cargo(("plt.762", 1)))).Result);
            Convoy c = _convoys.Find(2);
            Until(() => c.Leg != null && c.LegKm > 1, 60, "En marcha.");
            Assert.IsTrue(RouteIncidents.Block(_game.Context, _routes, c.Leg, 20, 1));
            Until(() => c.Halt == ConvoyHalt.LegBlocked, 5, "Detenido.");
            Until(() => c.Halt == ConvoyHalt.None, 120, "Reanuda.");
            _fleet.Burn(pickup, pickup.Fuel);
            Until(() => c.Towing, 5, "A remolque.");
            Until(() => c.Phase == ConvoyPhase.Return && c.Leg != null, 400, "Regresa.");
            string ahead = c.Path[0].Definition.Id;
            Assert.AreEqual(RouteOrderResult.Done, Run(new SetRouteClosedCommand(ahead, true)).Result);
            Until(() => _convoys.Convoys.Count == 0, 600, "Segundo convoy.");

            string[] said = sink.Entries.Where(e => e.Origin == "CENTRO DE CONVOYES").Select(e => e.Precedence + " · " + e.Message).ToArray();
            string[] expected =
            {
                "Routine · CONVOY 1 EN FORMACIÓN PARA PUENTE NORTE (PN): TTE-01 · 4 PALÉS (1.2 T) · SALIDA EN 18 MIN POR BC › DIN › PN, 18 KM.",
                "Routine · CONVOY 1 SALE DE BASE CENTRAL HACIA PUESTO AVANZADO PUENTE NORTE POR BC › DIN › PN: 18 KM, LLEGADA ESTIMADA EN 21 MIN.",
                "Routine · CONVOY 1 EN PUESTO AVANZADO PUENTE NORTE (PN) TRAS 39 MIN Y 18 KM. DESCARGA EN 8 MIN.",
                "Priority · CONVOY 1 DESCARGA EN PUESTO AVANZADO PUENTE NORTE: 48 CAJAS (2 PALÉS). CARGA DE VUELTA: 2 PALÉS VACÍOS. DEPÓSITO DEL PUESTO LLENO, REGRESA SIN DESCARGAR: 2 PALÉS 7.62MM.",
                "Routine · CONVOY 1 INICIA EL REGRESO DESDE PUESTO AVANZADO PUENTE NORTE HACIA BASE CENTRAL POR PN › DIN › BC: 18 KM, LLEGADA ESTIMADA EN 21 MIN.",
                "Priority · CONVOY 1 DE REGRESO EN BASE CENTRAL TRAS 1 H 8 MIN: 36 KM, 9 L CONSUMIDOS. ENTREGADO EN PN: 48 CAJAS. UNIDADES AL PARQUE PARA REPOSTAJE. SIN ESPACIO EN BASE CENTRAL, PERDIDO: 1 U DE PALÉS VACÍOS.",
                "Routine · CONVOY 2 EN FORMACIÓN PARA PUENTE NORTE (PN): LIG-01 · 1 PALÉ (288 KG) · SALIDA EN 15 MIN POR BC › DIN › PN, 18 KM.",
                "Routine · CONVOY 2 SALE DE BASE CENTRAL HACIA PUESTO AVANZADO PUENTE NORTE POR BC › DIN › PN: 18 KM, LLEGADA ESTIMADA EN 16 MIN.",
                "Priority · CONVOY 2 DETENIDO EN NACIONAL NORTE A 1 KM DE BC: VÍA CORTADA. ESPERA AL DESPEJE DE LOS ZAPADORES.",
                "Routine · CONVOY 2 REANUDA LA MARCHA POR NACIONAL NORTE TRAS EL DESPEJE.",
                "Priority · CONVOY 2: LIG-01 SIN COMBUSTIBLE EN NACIONAL NORTE. CONTINÚA A REMOLQUE, MARCHA DEL CONVOY REDUCIDA A LA MITAD.",
                "Routine · CONVOY 2 EN PUESTO AVANZADO PUENTE NORTE (PN) TRAS 1 H 3 MIN Y 18 KM. DESCARGA EN 5 MIN.",
                "Priority · CONVOY 2 DESCARGA EN PUESTO AVANZADO PUENTE NORTE: NADA ENTREGADO. DEPÓSITO DEL PUESTO LLENO, REGRESA SIN DESCARGAR: 1 PALÉ 7.62MM.",
                "Routine · CONVOY 2 INICIA EL REGRESO DESDE PUESTO AVANZADO PUENTE NORTE HACIA BASE CENTRAL POR PN › DIN › BC: 18 KM, LLEGADA ESTIMADA EN 32 MIN.",
                "Priority · CONVOY 2 CAMBIA DE ITINERARIO EN DIN POR DIN › PN › BC: 29 KM HASTA BC.",
                "Priority · CONVOY 2 DE REGRESO EN BASE CENTRAL TRAS 2 H 40 MIN: 55 KM, 0 L CONSUMIDOS. ENTREGADO EN PN: NADA. UNIDADES AL PARQUE PARA REPOSTAJE (1 A REMOLQUE)."
            };
            Assert.AreEqual(expected, said, string.Join("\n", said));
        }

        [Test]
        public void IsolatedOutpostRefusesDispatch()
        {
            Form();
            SetStock("plt.762", 2);
            foreach (string id in new[] { "rt.bridge", "rt.canal", "rt.riverside" }) Assert.AreEqual(RouteOrderResult.Done, Run(new SetRouteClosedCommand(id, true)).Result);
            Assert.AreEqual(ConvoyOrderResult.NoRoute, Run(new DispatchConvoyCommand("sec.north_bridge", new[] { Unit("TTE-01").Serial }, Cargo(("plt.762", 2)))).Result);
            Assert.AreEqual(2, Amount("plt.762"));
        }

        [Test]
        public void ConvoyInTransitSurvivesSaveAndLoad()
        {
            Form();
            SetStock("plt.762", 6);
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new DispatchConvoyCommand("sec.central_hospital", new[] { Unit("TTE-01").Serial, Unit("LIG-01").Serial }, Cargo(("plt.762", 6)))).Result);
            Until(() => _convoys.Find(1).Leg != null && _convoys.Find(1).LegKm > 2, 60, "En marcha.");
            // HC guarnece una ametralladora de 7.62 sin sostenimiento asignado: el Alto Mando ya entregó su munición (0.0.45).
            double before = Depot("sec.central_hospital").LifetimeIn(Item("box.762"));
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
            Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
            Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
            _game.Dispose();
            _game = load.Game;
            Bind();
            Convoy c = _convoys.Find(1);
            Assert.IsNotNull(c);
            Assert.AreEqual(2, c.Serials.Length);
            Assert.AreEqual(ConvoyPhase.Outbound, c.Phase);
            Assert.AreSame(c, _convoys.Of(Unit("LIG-01").Serial));
            Until(() => _convoys.Convoys.Count == 0, 400, "Completa el ciclo tras cargar la partida.");
            Assert.AreEqual(6 * 24, Depot("sec.central_hospital").LifetimeIn(Item("box.762")) - before, 1e-9, "Seis palés entregados.");
            Assert.AreEqual(FleetUnitStatus.InBase, Unit("LIG-01").Status);
        }

        [Test]
        public void FuelUseModifierScalesConsumption()
        {
            Form();
            SetStock("plt.762", 2);
            _game.Context.Modifiers.SetSource("test.fuel", new[] { new StatModifier(StatKeys.LogisticsFuelUse, ModifierKind.Percent, -0.5) });
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new DispatchConvoyCommand("sec.north_bridge", new[] { Unit("LIG-01").Serial }, Cargo(("plt.762", 1)))).Result);
            Convoy c = _convoys.Find(1);
            Until(() => c.Phase == ConvoyPhase.Unloading, 120, "Llega.");
            double perKm = Unit("LIG-01").Definition.FuelPer100Km / 100;
            Assert.IsTrue(c.Fuel < c.Km * perKm * 0.5 + 1e-6, "Consumo reducido a la mitad: " + c.Fuel);
        }

        [Test]
        public void ModelShowsOutpostsDispatchOrdersAndConvoysInTransit()
        {
            TestGames.NoUpkeep(_game);
            var model = new ConvoyModel();
            model.Refresh(_game);
            Assert.IsFalse(model.Visible, "Oculto sin centro de rutas.");
            Assert.AreEqual(string.Empty, ConvoyModel.DashboardText(_game));
            Form();
            SetStock("plt.762", 3);
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            Assert.AreEqual(_catalog.Sectors.Count, model.Sectors.Count);
            ConvoySectorRow pn = model.Sectors.Single(r => r.SectorId == "sec.north_bridge");
            Assert.AreEqual("PN · PUENTE NORTE", pn.Name);
            StringAssert.StartsWith("BC › ", pn.RouteText);
            StringAssert.Contains("DE MARCHA", pn.RouteText);
            Assert.AreEqual("DEPÓSITO: 0 CAJAS · 0 L", pn.DepotText);
            Assert.IsTrue(pn.CanPallets, pn.PalletBlock);
            Assert.IsFalse(pn.CanFuel);
            Assert.AreEqual("SIN CISTERNAS EN EL PARQUE", pn.FuelBlock);
            StringAssert.Contains("EN MUELLE: 3 PALÉS · PRÓXIMO CONVOY: 3 PALÉS EN TTE-01", model.StockText);
            Assert.AreEqual("ORDEN RÁPIDA: 12 PALÉS POR CONVOY · 2000 L POR CISTERNA", model.LoadText);
            SetConvoyLoadCommand load = ConvoyModel.StepLoad(_game, model, -4, 2);
            _game.Step(1);
            Assert.AreEqual(ConvoyOrderResult.Done, load.Result);
            model.Refresh(_game);
            Assert.AreEqual(8, model.PalletsPerConvoy);
            Assert.AreEqual(3000, model.LitersPerTanker, 1e-9);

            QuickConvoyCommand cmd = ConvoyModel.DispatchPallets(_game, pn);
            _game.Step(1);
            Assert.AreEqual(ConvoyOrderResult.Done, cmd.Result);
            model.Refresh(_game);
            Assert.AreEqual(1, model.Convoys.Count);
            ConvoyRow row = model.Convoys[0];
            Assert.AreEqual("CONVOY 1 · PN", row.Title);
            StringAssert.StartsWith("CARGANDO EN EL MUELLE · SALIDA EN ", row.PhaseText);
            StringAssert.Contains("TTE-01 · 3 PALÉS", row.LoadText);
            StringAssert.Contains("1 CONVOY EN CAMINO", model.Sectors.Single(r => r.SectorId == "sec.north_bridge").DepotText);
            Assert.AreEqual("SIN PALÉS EN EL MUELLE", model.Sectors[0].PalletBlock);
            StringAssert.StartsWith("CONVOYES: 1 EN SERVICIO", ConvoyModel.DashboardText(_game));

            Until(() => _convoys.Find(1).Leg != null, 60, "En ruta.");
            model.Refresh(_game);
            StringAssert.StartsWith("EN RUTA A PN · ", model.Convoys[0].PhaseText);
            StringAssert.Contains("LLEGADA EN", model.Convoys[0].PhaseText);
            Assert.IsTrue(model.Convoys[0].Progress > 0 && model.Convoys[0].Progress < 1);
            RouteIncidents.Block(_game.Context, _routes, _convoys.Find(1).Leg, 30, 1);
            Minutes(1);
            model.Refresh(_game);
            Assert.IsTrue(model.Alert);
            Assert.IsTrue(model.Convoys[0].Halted);
            StringAssert.EndsWith(": VÍA CORTADA", model.Convoys[0].PhaseText);
            Assert.IsTrue(ConvoyModel.DashboardAlert(_game));
            StringAssert.Contains("1 DETENIDO", ConvoyModel.DashboardText(_game));
            Until(() => _convoys.Convoys.Count == 0, 400, "Ciclo completo.");
            model.Refresh(_game);
            Assert.AreEqual(0, model.Convoys.Count);
            StringAssert.Contains("DEPÓSITO: 72 CAJAS", model.Sectors.Single(r => r.SectorId == "sec.north_bridge").DepotText);
            StringAssert.Contains("1 DESPACHADOS · 1 DE REGRESO · 72 CAJAS", model.SummaryText);
        }

        [Test]
        public void ModelKeepsWhatItComposedUntilThePalletsAtTheDockChange()
        {
            TestGames.NoUpkeep(_game);
            Form();
            SetStock("plt.762", 3);
            var model = new ConvoyModel();
            model.Refresh(_game);
            string stock = model.StockText, status = model.StatusText;
            model.Refresh(_game);
            Assert.AreSame(stock, model.StockText, "Sin ciclo ni orden de por medio, el panel conserva lo que compuso.");
            Assert.AreSame(status, model.StatusText);

            // Los palés en muelle cambian fuera del minuto: el panel los cuenta.
            SetStock("plt.762", 5);
            model.Refresh(_game);
            StringAssert.Contains("EN MUELLE: 5 PALÉS", model.StockText);
        }

        [Test]
        public void ModelFuelDispatchKeepsTheFleetReserve()
        {
            Form();
            Grant("unl.lines.diesel");
            _eco.Base.SetCapacity(Item(ItemKeys.Scrap), 5000);
            SetStock(ItemKeys.Scrap, 5000);
            SetStock(ItemKeys.SpareParts, 100);
            _eco.Base.SetCapacity(Item(ItemKeys.Fuel), 4000);
            SetStock(ItemKeys.Fuel, 4000);
            Run(new OrderVehicleCommand("veh.tanker"));
            FleetUnit tanker = null;
            Until(() => (tanker = _fleet.Units.FirstOrDefault(u => u.Definition.Id == "veh.tanker")) != null && tanker.Ready, 18 * 60, "Cisterna lista.");
            var model = new ConvoyModel();
            model.Refresh(_game);
            double reserve = ConvoyModel.ReserveOf(_game);
            Assert.AreEqual(reserve, model.KeepLiters, 1e-9);
            StringAssert.Contains("PRÓXIMA CISTERNA: 2000 L EN CIS-01", model.FuelText);
            ConvoySectorRow ce = model.Sectors.Single(r => r.SectorId == "sec.east_containment");
            Assert.IsTrue(ce.CanFuel, ce.FuelBlock);
            SetStock(ItemKeys.Fuel, reserve + 300);
            QuickConvoyCommand fuel = ConvoyModel.DispatchFuel(_game, ce);
            _game.Step(1);
            Assert.AreEqual(ConvoyOrderResult.Done, fuel.Result);
            Assert.AreEqual(300, _convoys.Convoys.Single().Liters, 1e-6, "Solo lo que excede de la reserva.");
            Assert.AreEqual(reserve, Amount(ItemKeys.Fuel), 1e-6);
            model.Refresh(_game);
            Assert.AreEqual("SIN CISTERNAS LISTAS", model.Sectors[0].FuelBlock);
        }

        [Test]
        public void ModelDoesNotRecomposeForBaseFuelThatChangesNothingItShows()
        {
            Form();
            double keep = ConvoyModel.ReserveOf(_game);
            Assert.AreEqual(Math.Floor(keep), keep, "La reserva del parque es de litros enteros.");
            _eco.Base.SetCapacity(Item(ItemKeys.Fuel), 100000);
            SetStock(ItemKeys.Fuel, keep + 1234.125);
            var model = new ConvoyModel();
            model.Refresh(_game);
            string fuel = model.FuelText;
            StringAssert.StartsWith("GASÓLEO PARA CISTERNAS: 1234 L (RESERVA DEL PARQUE " + FleetSystem.L(keep) + " L)", fuel);
            ManifestRow row = model.Manifest.Single(r => r.Item == ItemKeys.Fuel);
            Assert.AreEqual(keep + 1234, row.Stock, "Unidades enteras, las de «EN BASE».");
            Assert.AreEqual("EN BASE: " + FleetSystem.L(keep + 1234), row.StockText);
            string stock = row.StockText;

            // Dentro del mismo litro escrito, el panel no recompone.
            SetStock(ItemKeys.Fuel, keep + 1234.375);
            model.Refresh(_game);
            Assert.AreSame(fuel, model.FuelText, "Los mismos litros escritos sobre la reserva.");
            Assert.AreSame(stock, model.Manifest.Single(r => r.Item == ItemKeys.Fuel).StockText);

            // Cambian los litros sobre la reserva que escribe, pero no las unidades enteras de «EN BASE».
            SetStock(ItemKeys.Fuel, keep + 1234.75);
            model.Refresh(_game);
            StringAssert.StartsWith("GASÓLEO PARA CISTERNAS: 1235 L", model.FuelText);
            Assert.AreEqual(stock, model.Manifest.Single(r => r.Item == ItemKeys.Fuel).StockText);
            fuel = model.FuelText;

            // Cambian las unidades enteras, y no los litros escritos.
            SetStock(ItemKeys.Fuel, keep + 1235);
            model.Refresh(_game);
            Assert.AreEqual(fuel, model.FuelText);
            Assert.AreEqual("EN BASE: " + FleetSystem.L(keep + 1235), model.Manifest.Single(r => r.Item == ItemKeys.Fuel).StockText);

            // En todo el barrido, lo mismo que con la cuenta exacta de siempre.
            int compared = 0;
            for (double have = keep - 3; have < keep + 60; have += 0.137)
            {
                SetStock(ItemKeys.Fuel, have);
                model.Refresh(_game);
                double exact = Amount(ItemKeys.Fuel);
                StringAssert.StartsWith("GASÓLEO PARA CISTERNAS: " + FleetSystem.L(Math.Max(0, exact - keep)) + " L (", model.FuelText, "Con " + exact);
                ManifestRow r = model.Manifest.SingleOrDefault(m => m.Item == ItemKeys.Fuel);
                if (exact < 1) Assert.IsNull(r);
                else Assert.AreEqual("EN BASE: " + FleetSystem.L(Math.Floor(exact + 1e-9)), r.StockText, "Con " + exact);
                compared++;
            }

            Assert.AreEqual(460, compared);
        }
    }
}
