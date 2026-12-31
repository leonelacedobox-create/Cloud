using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.29: capacidad y peso de carga, embalajes, carga mixta y manifiesto de carga.</summary>
    public sealed class CargoTests
    {
        private GameManager _game;
        private ConvoyState _convoys;
        private FleetState _fleet;
        private EconomyState _eco;
        private GameCatalog _catalog;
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
            _eco = _game.Context.Services.Get<EconomyState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _tps = _game.Config.TicksPerSecond;
        }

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

        private bool Logged(string text) => _game.Log.FindLatestContaining(text).IsValid;

        private ItemId Item(string key) => _eco.Catalog.Require(key);

        private double Amount(string key) => _eco.Base.Get(Item(key));

        private void SetStock(string key, double amount) => _eco.Base.SetAmount(Item(key), amount);

        private FleetUnit Unit(string callsign) => _fleet.Find(callsign);

        private Stockpile Depot(string sector) => _convoys.Depot(_catalog.Sectors.Require(sector));

        private static ConvoyLoad[] Loads(params ConvoyLoad[] lines) => lines;

        private ConvoyLoad Load(string key, double amount) => new ConvoyLoad(Item(key), amount);

        private void Until(Func<bool> condition, int maxMinutes, string what)
        {
            for (int i = 0; i < maxMinutes; i++)
            {
                if (condition()) return;
                Minutes(1);
            }

            Assert.IsTrue(condition(), what);
        }

        private FleetUnit BuildTanker()
        {
            Grant("unl.lines.diesel");
            _eco.Base.SetCapacity(Item(ItemKeys.Scrap), 5000);
            SetStock(ItemKeys.Scrap, 5000);
            SetStock(ItemKeys.SpareParts, 100);
            _eco.Base.SetCapacity(Item(ItemKeys.Fuel), 9000);
            SetStock(ItemKeys.Fuel, 9000);
            Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.tanker")).Result);
            Until(() => _fleet.Count(_catalog.Vehicles.Require("veh.tanker")) == 1, 17 * 60, "Alta de la cisterna.");
            FleetUnit tanker = _fleet.Units.First(u => u.Definition.Id == "veh.tanker");
            Until(() => tanker.Ready, 60, "Cisterna repostada.");
            return tanker;
        }

        [Test]
        public void CatalogDefinesPackingPerItemAndCategory()
        {
            Assert.AreEqual(4, _catalog.Cargo.Count);
            StringAssert.Contains("4 EMBALAJES DE CARGA", _catalog.Summary());
            CargoDefinition pallet = _catalog.CargoOf(Item("plt.762"));
            Assert.AreEqual("crg.pallet", pallet.Id);
            Assert.AreSame(pallet, _catalog.CargoOf(Item("plt.mortar")));
            Assert.AreEqual(1, pallet.PerPosition);
            Assert.AreEqual("crg.box", _catalog.CargoOf(Item("box.9mm")).Id);
            Assert.AreEqual("crg.parts", _catalog.CargoOf(Item(ItemKeys.SpareParts)).Id);
            CargoDefinition fuel = _catalog.CargoOf(Item(ItemKeys.Fuel));
            Assert.IsTrue(fuel.Liquid);
            Assert.IsFalse(fuel.Discrete);
            Assert.AreEqual(0.2, fuel.TareKgPerUnit, 1e-12);
            Assert.IsNull(_catalog.CargoOf(Item(ItemKeys.Scrap)), "La chatarra no viaja en convoy.");
            Assert.IsNull(_catalog.CargoOf(Item(ItemKeys.EmptyPallet)), "Los palés vacíos solo vuelven como carga de vuelta.");
            Assert.IsNull(_catalog.CargoOf(Item("ammo.762")), "Los cartuchos viajan en caja.");
            CargoDefinition box = _catalog.CargoOf(Item("box.762"));
            Assert.AreEqual(0, box.PositionsFor(0));
            Assert.AreEqual(1, box.PositionsFor(20));
            Assert.AreEqual(2, box.PositionsFor(21));
            Assert.AreEqual("PALÉ", pallet.UnitFor(1));
            Assert.AreEqual("PALÉS", pallet.UnitFor(3));
        }

        [Test]
        public void CatalogRejectsInvalidPacking()
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Cargo));
            JsonArray entries = doc.GetArray("entries");
            ((JsonObject)entries[0]).Set("perPosition", 1.5);
            ((JsonObject)entries[2]).Set("liquid", true);
            entries.Add(new JsonObject().Set("id", "crg.dup").Set("name", "DUPLICADO").Set("category", "Supply").Set("perPosition", 10).Set("minutesPerUnit", 1)
                .Set("unit", "CAJAS").Set("unitOne", "CAJA").Set("step", 1).Set("order", 90));
            entries.Add(new JsonObject().Set("id", "crg.both").Set("name", "AMBOS").Set("item", ItemKeys.Scrap).Set("category", "Raw").Set("perPosition", 10)
                .Set("minutesPerUnit", 1).Set("unit", "KG").Set("unitOne", "KG").Set("step", 1).Set("order", 91));
            src.Set(CatalogDocuments.Cargo, JsonWriter.Write(doc));
            var ex = Assert.Throws<CatalogException>(() => CatalogLoader.Load(src));
            Assert.AreEqual(4, ex.Errors.Count, ex.Message);
            StringAssert.Contains("posiciones y paso enteros", ex.Message);
            StringAssert.Contains("la categoría Supply ya tiene embalaje", ex.Message);
            StringAssert.Contains("la carga líquida exige", ex.Message);
            StringAssert.Contains("no a ambos", ex.Message);
        }

        [Test]
        public void AllocationRespectsPayloadPositionsAndOneItemPerPosition()
        {
            Form();
            FleetUnit pickup = Unit("LIG-01");
            FleetUnit truck = Unit("TTE-01");

            // Camioneta: 80 cajas de 9mm por posiciones, 59 por peso (13.5 kg cada una).
            LoadPlan plan = ConvoyPlanner.Allocate(_catalog, new[] { pickup }, Loads(Load("box.9mm", 59)));
            Assert.IsTrue(plan.Fits);
            Assert.AreEqual(3, plan.PositionsOn[0]);
            Assert.AreEqual(59 * 13.5, plan.LoadKg[0], 1e-9);
            Assert.AreEqual(59 * 0.25, plan.HandlingOn[0], 1e-9);
            var loads = Loads(Load("box.9mm", 60));
            plan = ConvoyPlanner.Allocate(_catalog, new[] { pickup }, loads);
            Assert.IsFalse(plan.Fits);
            Assert.AreEqual(CargoShortfall.Weight, plan.Shortfall);
            Assert.AreEqual(1, plan.ShortAmount, 1e-9);
            Assert.AreEqual("CARGA ÚTIL AGOTADA: NO CABEN 1 CAJA 9MM", ConvoyPlanner.ShortfallText(_catalog, plan, loads));

            // Camión: 12 palés llenan las 12 posiciones con 1.5 t libres.
            loads = Loads(Load("plt.762", 12), Load("box.762", 1));
            plan = ConvoyPlanner.Allocate(_catalog, new[] { truck }, loads);
            Assert.IsFalse(plan.Fits);
            Assert.AreEqual(CargoShortfall.Positions, plan.Shortfall);
            Assert.AreEqual(1, plan.ShortLine);
            StringAssert.StartsWith("POSICIONES DE CARGA AGOTADAS", ConvoyPlanner.ShortfallText(_catalog, plan, loads));

            // Cada posición lleva un solo artículo: 21 cajas (2) + 1 lote de repuestos (1).
            plan = ConvoyPlanner.Allocate(_catalog, new[] { truck }, Loads(Load("box.9mm", 21), Load(ItemKeys.SpareParts, 1)));
            Assert.IsTrue(plan.Fits);
            Assert.AreEqual(3, plan.PositionsOn[0]);
            Assert.AreEqual(3, plan.Positions);

            // Primer hueco: lo que no cabe en el primer vehículo pasa al siguiente.
            plan = ConvoyPlanner.Allocate(_catalog, new[] { pickup, truck }, Loads(Load("plt.762", 4)));
            Assert.IsTrue(plan.Fits);
            Assert.AreEqual(2, plan.AmountOn(0, 0), 1e-9, "Dos palés de 288 kg en la camioneta.");
            Assert.AreEqual(2, plan.AmountOn(1, 0), 1e-9);
            Assert.AreEqual(4, plan.Pallets, 1e-9);

            // Gasóleo sin cisterna: en bidones, 600 L por posición y 0.2 kg de tara por litro.
            plan = ConvoyPlanner.Allocate(_catalog, new[] { pickup }, Loads(Load(ItemKeys.Fuel, 500)));
            Assert.IsTrue(plan.Fits);
            Assert.AreEqual(1, plan.PositionsOn[0]);
            Assert.AreEqual(500 * 1.05, plan.LoadKg[0], 1e-9);
            Assert.AreEqual(100, plan.TareKg, 1e-9);
            Assert.AreEqual(500, plan.Liters, 1e-9);
            Assert.AreEqual(10, plan.HandlingMinutes, 1e-9);

            plan = ConvoyPlanner.Allocate(_catalog, new[] { truck }, Loads(Load(ItemKeys.Scrap, 10)));
            Assert.AreEqual(CargoShortfall.NotCargo, plan.Shortfall);
            plan = ConvoyPlanner.Allocate(_catalog, new[] { truck }, Loads(Load("box.9mm", 2.5)));
            Assert.AreEqual(CargoShortfall.Fractional, plan.Shortfall);
        }

        [Test]
        public void MixedConvoyCarriesPalletsLooseBoxesPartsAndJerrycans()
        {
            TestGames.NoUpkeep(_game);
            Form();
            SetStock("plt.762", 4);
            SetStock("box.9mm", 40);
            SetStock(ItemKeys.SpareParts, 50);
            _eco.Base.SetCapacity(Item(ItemKeys.Fuel), 1000);
            SetStock(ItemKeys.Fuel, 700);
            SetStock(ItemKeys.EmptyPallet, 0);
            FleetUnit truck = Unit("TTE-01");
            var cmd = Run(new DispatchConvoyCommand("sec.north_bridge", new[] { truck.Serial },
                new[] { ("plt.762", 4.0), ("box.9mm", 40.0), (ItemKeys.SpareParts, 50.0), (ItemKeys.Fuel, 600.0) }));
            Assert.AreEqual(ConvoyOrderResult.Done, cmd.Result, cmd.Detail);
            Convoy c = _convoys.Find(cmd.Number);
            double mass = 4 * 288 + 40 * 13.5 + 50 * 4 + 600 * (0.85 + 0.2);
            Assert.AreEqual(mass, c.MassKg, 1e-6);
            Assert.AreEqual(mass, c.UnitLoadKg[0], 1e-6);
            Assert.AreEqual(8, c.Positions, "4 palés, 2 de cajas sueltas, 1 de repuestos y 1 de bidones.");
            Assert.AreEqual(120, c.TareKg, 1e-9);
            Assert.AreEqual(Math.Ceiling(4 * 2 + 40 * 0.25 + 50 * 0.05 + 600 * 0.02), c.HandlingMinutes, 1e-9);
            Assert.AreEqual(4, c.Pallets, 1e-9);
            Assert.AreEqual(600, c.Liters, 1e-9);
            Assert.AreEqual("4 PALÉS · 40 CAJAS · 50 LOTES DE REPUESTOS · 600 L DE COMBUSTIBLE (2.5 T)", ConvoySystem.CargoText(_catalog, c));
            Assert.AreEqual(0, Amount("box.9mm"));
            Assert.AreEqual(100, Amount(ItemKeys.Fuel), 1e-9);

            Until(() => c.Phase == ConvoyPhase.Return, 300, "Entrega en el puesto.");
            Stockpile depot = Depot("sec.north_bridge");
            Assert.AreEqual(96, depot.Get(Item("box.762")), 1e-9);
            Assert.AreEqual(40, depot.Get(Item("box.9mm")), 1e-9);
            Assert.AreEqual(50, depot.Get(Item(ItemKeys.SpareParts)), 1e-9);
            Assert.AreEqual(600, depot.Get(Item(ItemKeys.Fuel)), 1e-9);
            Assert.AreEqual(4 * 12 + 120, c.UnitLoadKg[0], 1e-6, "Vuelven los palés vacíos y la tara de los bidones.");
            Assert.AreEqual(136, c.DeliveredBoxes, 1e-9);
            Assert.AreEqual(50, c.DeliveredParts, 1e-9);
            Assert.IsTrue(Logged("CONVOY 1 DESCARGA EN PUESTO AVANZADO PUENTE NORTE: 96 CAJAS (4 PALÉS), 40 CAJAS 9MM, 50 LOTES DE REPUESTOS, 600 L DE COMBUSTIBLE"));
            Assert.IsTrue(Logged("CARGA DE VUELTA: 4 PALÉS VACÍOS, BIDONES VACÍOS"));
            Until(() => _convoys.Convoys.Count == 0, 300, "Regreso.");
            Assert.AreEqual(4, Amount(ItemKeys.EmptyPallet), 1e-9);
            double delivered = 4 * 288 + 40 * 13.5 + 50 * 4 + 600 * 0.85 - 4 * 12;
            Assert.AreEqual(delivered, _convoys.TotalKg, 1e-6);
            Assert.AreEqual(50, _convoys.TotalParts, 1e-9);
            Assert.AreEqual(50, _game.Context.Counters.Get(LogisticsCounters.DeliveredParts), 1e-9);
            Assert.AreEqual(delivered, _game.Context.Counters.Get(LogisticsCounters.DeliveredKg), 1e-6);
            Assert.IsTrue(Logged("ENTREGADO EN PN: 136 CAJAS, 50 LOTES DE REPUESTOS, 600 L"));
        }

        [Test]
        public void ManifestLinesAreValidatedRoundedCappedAndSaved()
        {
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetManifestLineCommand("plt.762", 3)).Result);
            Assert.AreEqual(ConvoyOrderResult.NoChange, Run(new SetManifestLineCommand("plt.762", 3)).Result);
            Assert.AreEqual(ConvoyOrderResult.NotCargo, Run(new SetManifestLineCommand(ItemKeys.Scrap, 3)).Result);
            Assert.AreEqual(ConvoyOrderResult.Invalid, Run(new SetManifestLineCommand("art.inexistente", 3)).Result);
            Assert.AreEqual(ConvoyOrderResult.Invalid, Run(new SetManifestLineCommand("box.9mm", -1)).Result);
            Assert.AreEqual(ConvoyOrderResult.Invalid, Run(new SetManifestLineCommand("box.9mm", double.NaN)).Result);
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetManifestLineCommand("box.9mm", 12.6)).Result);
            Assert.AreEqual(13, _convoys.ManifestAmount(Item("box.9mm")), 1e-9, "Cajas enteras.");
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetManifestLineCommand(ItemKeys.Fuel, 250.57)).Result);
            Assert.AreEqual(250.6, _convoys.ManifestAmount(Item(ItemKeys.Fuel)), 1e-9);
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetManifestLineCommand(ItemKeys.SpareParts, 1e9)).Result);
            Assert.AreEqual(ConvoyState.MaxManifestAmount, _convoys.ManifestAmount(Item(ItemKeys.SpareParts)), 1e-9);
            Assert.AreEqual(4, _convoys.Manifest.Count);
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetManifestLineCommand(ItemKeys.SpareParts, 0)).Result, "Cero retira la línea.");
            Assert.AreEqual(3, _convoys.Manifest.Count);

            foreach (string key in new[] { "plt.9mm", "plt.556", "plt.127", "plt.at", "plt.mortar" })
            {
                Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetManifestLineCommand(key, 1)).Result, key);
            }

            Assert.AreEqual(ConvoyState.MaxManifestLines, _convoys.Manifest.Count);
            Assert.AreEqual(ConvoyOrderResult.ManifestFull, Run(new SetManifestLineCommand("box.762", 10)).Result);
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetManifestLineCommand("plt.762", 5)).Result, "Una línea existente se puede cambiar.");

            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
            Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
            Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
            _game.Dispose();
            _game = load.Game;
            Bind();
            Assert.AreEqual(ConvoyState.MaxManifestLines, _convoys.Manifest.Count);
            Assert.AreEqual(5, _convoys.ManifestAmount(Item("plt.762")), 1e-9);
            Assert.AreEqual(250.6, _convoys.ManifestAmount(Item(ItemKeys.Fuel)), 1e-9);

            Assert.AreEqual(ConvoyOrderResult.Done, Run(new ClearManifestCommand()).Result);
            Assert.AreEqual(0, _convoys.Manifest.Count);
            Assert.AreEqual(ConvoyOrderResult.NoChange, Run(new ClearManifestCommand()).Result);
        }

        [Test]
        public void ManifestConvoyComposesTheVehiclesThatTheLoadNeeds()
        {
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetManifestLineCommand("plt.762", 2)).Result);
            Assert.AreEqual(ConvoyOrderResult.Locked, Run(new ManifestConvoyCommand("sec.north_bridge")).Result);
            Form();
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new ClearManifestCommand()).Result);
            Assert.AreEqual(ConvoyOrderResult.NoCargo, Run(new ManifestConvoyCommand("sec.north_bridge")).Result);

            // Dos palés: basta la camioneta más pequeña.
            SetStock("plt.762", 24);
            SetStock("box.762", 60);
            Run(new SetManifestLineCommand("plt.762", 2));
            var first = Run(new ManifestConvoyCommand("sec.north_bridge"));
            Assert.AreEqual(ConvoyOrderResult.Done, first.Result, first.Detail);
            Convoy a = _convoys.Find(first.Number);
            CollectionAssert.AreEqual(new[] { Unit("LIG-01").Serial }, a.Serials);
            Assert.AreEqual(22, Amount("plt.762"));
            Assert.AreEqual(2, _convoys.ManifestAmount(Item("plt.762")), 1e-9, "El manifiesto queda como plantilla.");

            // Doce palés y cuarenta cajas: el camión con las posiciones llenas y la otra camioneta para las cajas.
            Run(new SetManifestLineCommand("plt.762", 12));
            Run(new SetManifestLineCommand("box.762", 40));
            var second = Run(new ManifestConvoyCommand("sec.rail_depot"));
            Assert.AreEqual(ConvoyOrderResult.Done, second.Result, second.Detail);
            Convoy b = _convoys.Find(second.Number);
            CollectionAssert.AreEquivalent(new[] { Unit("TTE-01").Serial, Unit("LIG-02").Serial }, b.Serials);
            Assert.AreEqual(14, b.Positions);
            Assert.AreEqual(12 * 288 + 40 * 11.5, b.MassKg, 1e-6);

            Run(new SetManifestLineCommand("plt.762", 1));
            Run(new SetManifestLineCommand("box.762", 0));
            Assert.AreEqual(ConvoyOrderResult.NoUnits, Run(new ManifestConvoyCommand("sec.north_bridge")).Result, "Toda la flota en convoy.");
            Until(() => _convoys.Convoys.Count == 0, 600, "Regresan.");
            Until(() => _fleet.Units.All(u => u.Ready), 120, "Repostan.");

            // Más de lo que hay en Base Central.
            Run(new SetManifestLineCommand("box.762", 40));
            SetStock("box.762", 10);
            var shortStock = Run(new ManifestConvoyCommand("sec.north_bridge"));
            Assert.AreEqual(ConvoyOrderResult.NoStock, shortStock.Result);
            Assert.AreEqual("FALTAN 30 CAJAS 7.62MM", shortStock.Detail);

            // Más de lo que cabe en la flota lista: 24 palés (16 caben por peso) y 60 cajas.
            SetStock("plt.762", 24);
            SetStock("box.762", 60);
            Run(new SetManifestLineCommand("plt.762", 24));
            Run(new SetManifestLineCommand("box.762", 60));
            var noLift = Run(new ManifestConvoyCommand("sec.north_bridge"));
            Assert.AreEqual(ConvoyOrderResult.NoLift, noLift.Result);
            Assert.AreEqual("CARGA ÚTIL AGOTADA: NO CABEN 8 PALÉS 7.62MM", noLift.Detail);
            Assert.AreEqual(24, Amount("plt.762"), "Nada sale si no cabe todo.");
        }

        [Test]
        public void FuelFillsTheTankerFirstAndTheRestTravelsInJerrycans()
        {
            Form();
            FleetUnit tanker = BuildTanker();
            Until(() => _fleet.Units.All(u => u.Ready), 120, "Flota lista.");
            LoadPlan plan = ConvoyPlanner.Allocate(_catalog, new[] { tanker }, Loads(Load("box.9mm", 10)));
            Assert.AreEqual(CargoShortfall.NoVehicle, plan.Shortfall, "La cisterna solo lleva líquido a granel.");

            SetStock(ItemKeys.Fuel, 8000);
            Run(new SetManifestLineCommand(ItemKeys.Fuel, 7500));
            var cmd = Run(new ManifestConvoyCommand("sec.rail_depot"));
            Assert.AreEqual(ConvoyOrderResult.Done, cmd.Result, cmd.Detail);
            Convoy c = _convoys.Find(cmd.Number);
            CollectionAssert.AreEqual(new[] { tanker.Serial, Unit("TTE-01").Serial }, c.Serials);
            Assert.AreEqual(7000 * 0.85, c.UnitLoadKg[0], 1e-6, "Cisterna llena a granel.");
            Assert.AreEqual(500 * 1.05, c.UnitLoadKg[1], 1e-6, "El resto en bidones.");
            Assert.AreEqual(1, c.Positions);
            Assert.AreEqual(100, c.TareKg, 1e-9);
            Assert.AreEqual(7500, c.Liters, 1e-9);
            Assert.AreEqual(70, c.HandlingMinutes, 1e-9, "Trasiego de 7000 L a 100 L/min.");

            // Lo que cabe en un solo vehículo sale en el menor que lo lleva.
            Until(() => _convoys.Convoys.Count == 0, 600, "Regreso.");
            Until(() => _fleet.Units.All(u => u.Ready), 120, "Repostan.");
            SetStock(ItemKeys.Fuel, 8000);
            Run(new SetManifestLineCommand(ItemKeys.Fuel, 500));
            var small = Run(new ManifestConvoyCommand("sec.rail_depot"));
            Assert.AreEqual(ConvoyOrderResult.Done, small.Result, small.Detail);
            CollectionAssert.AreEqual(new[] { Unit("LIG-01").Serial }, _convoys.Find(small.Number).Serials, "500 L en bidones en la camioneta.");
        }

        [Test]
        public void ModelEditsTheManifestAndShowsTheVehicleSplit()
        {
            Form();
            SetStock("plt.762", 2);
            SetStock("box.9mm", 30);
            var model = new ConvoyModel();
            model.Refresh(_game);
            ConvoySectorRow pn = model.Sectors.Single(r => r.SectorId == "sec.north_bridge");
            Assert.IsFalse(pn.CanManifest);
            Assert.AreEqual("MANIFIESTO EN BLANCO", pn.ManifestBlock);
            StringAssert.StartsWith("MANIFIESTO EN BLANCO", model.ManifestText);
            ManifestRow pallets = model.Manifest.Single(r => r.Item == "plt.762");
            Assert.AreEqual("—", pallets.AmountText);
            Assert.AreEqual("EN BASE: 2", pallets.StockText);
            Assert.AreEqual(1, pallets.Step);
            StringAssert.StartsWith("CARGA PALETIZADA · 1 POR POSICIÓN", pallets.PackingText);
            Assert.IsFalse(model.Manifest.Any(r => r.Item == "plt.at"), "Sin existencias ni manifiesto, sin fila.");
            Assert.Less(model.Manifest.ToList().IndexOf(pallets), model.Manifest.ToList().FindIndex(r => r.Item == "box.9mm"), "Palés antes que cajas.");

            SetManifestLineCommand step = ConvoyModel.StepManifest(_game, pallets, 2);
            _game.Step(1);
            Assert.AreEqual(ConvoyOrderResult.Done, step.Result);
            model.Refresh(_game);
            pallets = model.Manifest.Single(r => r.Item == "plt.762");
            Assert.AreEqual("2 PALÉS 7.62MM · 576 KG · 2 POS", pallets.AmountText);
            Assert.AreEqual("MANIFIESTO: 1 LÍNEA · 576 KG · 2 POSICIONES EMBALADO · CARGA EN 5 MIN", model.ManifestText);
            Assert.AreEqual("CABE EN 1 VEHÍCULO LISTO: LIG-01 · SIN ESCOLTA", model.ManifestFitText);
            Assert.IsTrue(model.ManifestReady);
            Assert.AreEqual(1, model.ManifestUnits.Count);
            Assert.AreEqual("576 KG / 800 KG · 2/4 POS · 4 MIN", model.ManifestUnits[0].FillText);
            Assert.AreEqual(0.72, model.ManifestUnits[0].Mass, 1e-9);
            Assert.AreEqual(0.5, model.ManifestUnits[0].Positions, 1e-9);
            Assert.IsTrue(model.Sectors.Single(r => r.SectorId == "sec.north_bridge").CanManifest);

            ManifestRow boxes = model.Manifest.Single(r => r.Item == "box.9mm");
            ConvoyModel.ManifestAll(_game, boxes);
            _game.Step(1);
            model.Refresh(_game);
            Assert.AreEqual(30, _convoys.ManifestAmount(Item("box.9mm")), 1e-9);
            Assert.AreEqual("CABE EN 1 VEHÍCULO LISTO: TTE-01 · SIN ESCOLTA", model.ManifestFitText, "981 kg no caben en la camioneta.");
            StringAssert.Contains("2 PALÉS 7.62MM · 30 CAJAS 9MM", model.ManifestUnits[0].LoadText);

            ConvoyModel.StepManifest(_game, model.Manifest.Single(r => r.Item == "box.9mm"), 1);
            _game.Step(1);
            model.Refresh(_game);
            Assert.IsTrue(model.Manifest.Single(r => r.Item == "box.9mm").Short);
            Assert.IsTrue(model.ManifestAlert);
            StringAssert.EndsWith("FALTAN 10 CAJAS 9MM EN BASE CENTRAL", model.ManifestFitText);
            Assert.AreEqual("FALTAN 10 CAJAS 9MM", model.Sectors.Single(r => r.SectorId == "sec.north_bridge").ManifestBlock);
            ConvoyModel.StepManifest(_game, model.Manifest.Single(r => r.Item == "box.9mm"), -1);
            _game.Step(1);
            model.Refresh(_game);

            ManifestConvoyCommand dispatch = ConvoyModel.DispatchManifest(_game, model.Sectors.Single(r => r.SectorId == "sec.north_bridge"));
            _game.Step(1);
            Assert.AreEqual(ConvoyOrderResult.Done, dispatch.Result, dispatch.Detail);
            model.Refresh(_game);
            Assert.AreEqual("TTE-01 · 2 PALÉS · 30 CAJAS (981 KG)", model.Convoys[0].LoadText);
            ClearManifestCommand clear = ConvoyModel.ClearManifest(_game);
            _game.Step(1);
            Assert.AreEqual(ConvoyOrderResult.Done, clear.Result);
            model.Refresh(_game);
            StringAssert.StartsWith("MANIFIESTO EN BLANCO", model.ManifestText);
            Assert.AreEqual(0, model.ManifestUnits.Count);
        }

        [Test]
        public void ManifestRowsShowWholeUnitsAndTheFirstShortLineSaysExactlyWhatIsMissing()
        {
            Form();
            _eco.Base.SetCapacity(Item(ItemKeys.Fuel), 100000);
            SetStock(ItemKeys.Fuel, 8000.25);
            SetStock("box.9mm", 30);
            SetStock("plt.762", 1 - 5e-10);
            var model = new ConvoyModel();
            model.Refresh(_game);
            Assert.IsFalse(model.Manifest.Any(r => r.Item == "plt.762"), "Menos de una unidad y nada pedido: sin fila, aunque «EN BASE» diría 1.");
            SetStock("plt.762", 1);
            model.Refresh(_game);
            Assert.AreEqual("EN BASE: 1", model.Manifest.Single(r => r.Item == "plt.762").StockText);
            ManifestRow fuel = model.Manifest.Single(r => r.Item == ItemKeys.Fuel);
            Assert.AreEqual(8000, fuel.Stock, "Unidades enteras.");
            Assert.AreEqual("EN BASE: 8000", fuel.StockText);
            ConvoyModel.ManifestAll(_game, fuel);
            _game.Step(1);
            Assert.AreEqual(8000, _convoys.ManifestAmount(Item(ItemKeys.Fuel)), 1e-9, "«TODO» pone las unidades enteras, como antes.");

            // Falta con el margen de 1e-9 de siempre: medio litro de menos falta; menos que el margen, no.
            Run(new SetManifestLineCommand(ItemKeys.Fuel, 500));
            SetStock(ItemKeys.Fuel, 499.5);
            model.Refresh(_game);
            Assert.IsTrue(model.Manifest.Single(r => r.Item == ItemKeys.Fuel).Short);
            Assert.AreEqual("FALTAN " + ConvoyPlanner.AmountText(_catalog, Item(ItemKeys.Fuel), 0.5),
                model.Sectors.Single(r => r.SectorId == "sec.north_bridge").ManifestBlock);
            SetStock(ItemKeys.Fuel, 500 - 5e-10);
            model.Refresh(_game);
            Assert.IsFalse(model.Manifest.Single(r => r.Item == ItemKeys.Fuel).Short, "Dentro del margen, alcanza.");
            Assert.AreEqual("EN BASE: 500", model.Manifest.Single(r => r.Item == ItemKeys.Fuel).StockText);
            Assert.AreEqual(string.Empty, model.Sectors.Single(r => r.SectorId == "sec.north_bridge").ManifestBlock);

            // La línea que pide más de lo que hay dice cuánto falta con lo que hay exacto.
            Run(new SetManifestLineCommand(ItemKeys.Fuel, 900));
            SetStock(ItemKeys.Fuel, 400.6);
            model.Refresh(_game);
            Assert.IsTrue(model.Manifest.Single(r => r.Item == ItemKeys.Fuel).Short);
            ConvoySectorRow pn = model.Sectors.Single(r => r.SectorId == "sec.north_bridge");
            Assert.AreEqual("FALTAN " + ConvoyPlanner.AmountText(_catalog, Item(ItemKeys.Fuel), 900 - 400.6), pn.ManifestBlock);
            StringAssert.StartsWith("FALTAN 499 ", pn.ManifestBlock);
            SetStock(ItemKeys.Fuel, 500.6);
            model.Refresh(_game);
            StringAssert.StartsWith("FALTAN 399 ", model.Sectors.Single(r => r.SectorId == "sec.north_bridge").ManifestBlock);
            Assert.AreEqual("EN BASE: 500", model.Manifest.Single(r => r.Item == ItemKeys.Fuel).StockText);

            // Con dos líneas que faltan, la primera dice cuánto, y las dos muestran sus unidades enteras.
            Run(new SetManifestLineCommand("box.9mm", 40));
            SetStock(ItemKeys.Fuel, 500.6);
            SetStock("box.9mm", 30.5);
            model.Refresh(_game);
            ManifestRow boxes = model.Manifest.Single(r => r.Item == "box.9mm");
            fuel = model.Manifest.Single(r => r.Item == ItemKeys.Fuel);
            Assert.IsTrue(boxes.Short);
            Assert.IsTrue(fuel.Short);
            Assert.AreEqual("EN BASE: 30", boxes.StockText);
            Assert.AreEqual(30, boxes.Stock);
            Assert.AreEqual("EN BASE: 500", fuel.StockText);
            Assert.AreEqual(500, fuel.Stock);
            ManifestRow first = model.Manifest.First(r => r.Short);
            double missing = first == fuel ? 900 - 500.6 : 40 - 30.5;
            Assert.AreEqual("FALTAN " + ConvoyPlanner.AmountText(_catalog, Item(first.Item), missing),
                model.Sectors.Single(r => r.SectorId == "sec.north_bridge").ManifestBlock);
        }
    }
}
