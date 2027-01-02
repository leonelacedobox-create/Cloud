using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Events;
using Retaguardia.Core.Json;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Storage;
using Retaguardia.Industry.Manual;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    public sealed class StorageTests
    {
        private GameManager _game;
        private EconomyState _eco;
        private StorageState _storage;
        private StorageLayout _layout;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _eco = _game.Context.Services.Get<EconomyState>();
            _storage = _game.Context.Services.Get<StorageState>();
            _layout = _storage.LayoutOf(EconomyState.BaseLocationId);
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private ItemId Id(string key) => _eco.Catalog.Require(key);

        private Facility Facility(string id)
        {
            Facility f;
            Assert.IsTrue(_layout.TryGetFacility(id, out f), id);
            return f;
        }

        private void Run<T>(T command) where T : class, Core.Commands.ISimCommand
        {
            _game.Enqueue(command);
            _game.Step(1);
        }

        [Test]
        public void BaseCentralTreeHasEightFacilities()
        {
            Assert.IsNotNull(_layout);
            CollectionAssert.AreEqual(
                new[] { "fac.base.yard", "fac.base.tanks", "fac.base.fuel", "fac.base.magazine", "fac.base.store", "fac.base.commissary", "fac.base.dock", "fac.base.archive" },
                _layout.Facilities.Select(f => f.Id).ToArray());
            Assert.AreSame(Facility("fac.base.yard"), _layout.FacilityOf(Id(ItemKeys.Scrap)));
            Assert.AreSame(Facility("fac.base.magazine"), _layout.FacilityOf(Id(ItemKeys.Box9)));
            Assert.AreEqual(50, Facility("fac.base.yard").Used, 1e-9, "40 kg chatarra + 10 kg latón.");
            Assert.AreEqual(20, Facility("fac.base.tanks").Used, 1e-9, "Litros, no kilos: 20 L químicos.");
            Assert.AreEqual(60, Facility("fac.base.fuel").Used, 1e-9, "Parque de combustibles (0.0.22): 60 L de gasóleo.");
            Assert.AreSame(Facility("fac.base.fuel"), _layout.FacilityOf(Id(ItemKeys.Crude)));
            Assert.AreEqual(5 + 400 * 0.0004 + 4 * 13.5 + 6 * 11.58 + 3 * 11.5, Facility("fac.base.magazine").Used, 1e-9, "Incluye 400 fulminantes.");
            Assert.IsTrue(Facility("fac.base.archive").Unlimited);
            Assert.AreEqual(FillPriority.High, _layout.PriorityOf(Id(ItemKeys.Box9)), "Cajas cerradas: prioridad alta por defecto.");
            Assert.AreEqual(FillPriority.Normal, _layout.PriorityOf(Id(ItemKeys.Powder)));
        }

        [Test]
        public void SharedCapacityAndPriorityDecideWhoEnters()
        {
            Stockpile b = _eco.Base;
            b.SetAmount(Id(ItemKeys.Ammo127), 4000);
            b.SetAmount(Id(ItemKeys.Ammo762), 15000);
            Facility magazine = Facility("fac.base.magazine");
            double used = magazine.Used;
            Assert.AreEqual(163.14 + 460 + 375, used, 1e-9);

            double accepted = b.Add(Id(ItemKeys.Ammo9), 30000);
            Assert.AreEqual((1200 * 0.95 - used) / 0.012, accepted, 1e-6, "Prioridad normal: hasta el 95% del polvorín.");
            Assert.AreEqual(RoomLimit.Facility, b.NoRoomReason(Id(ItemKeys.Ammo9)));
            Assert.Less(b.Free(Id(ItemKeys.Ammo9)), 1e-6);
            Assert.Greater(b.BinFree(Id(ItemKeys.Ammo9)), 1000, "El hueco propio existe: lo que falta es depósito.");

            Run(new SetFillPriorityCommand(EconomyState.BaseLocationId, ItemKeys.Ammo9, FillPriority.High));
            Assert.AreEqual(60 / 0.012, b.Free(Id(ItemKeys.Ammo9)), 1e-6, "Alta: puede ocupar el 5% restante.");
            Assert.IsTrue(_game.Log.FindLatestContaining("PRIORIDAD DE LLENADO DE CARTUCHOS 9MM: ALTA (POLVORÍN, HASTA EL 100 %)").IsValid);

            Run(new SetFillPriorityCommand(EconomyState.BaseLocationId, ItemKeys.Powder, FillPriority.Low));
            Assert.AreEqual(0, b.Free(Id(ItemKeys.Powder)), 1e-9, "Baja: el polvorín ya supera el 80%.");
            Assert.AreEqual(b.Get(Id(ItemKeys.Ammo9)), b.EffectiveCapacity(Id(ItemKeys.Ammo9)) - b.Free(Id(ItemKeys.Ammo9)), 1e-9);
        }

        [Test]
        public void StockLimitStopsInflowWithoutDestroyingStock()
        {
            Stockpile b = _eco.Base;
            ItemId scrap = Id(ItemKeys.Scrap);
            b.SetAmount(scrap, 300);
            var cmd = new SetStockLimitCommand(EconomyState.BaseLocationId, ItemKeys.Scrap, 100);
            Run(cmd);
            Assert.IsTrue(cmd.Succeeded);
            Assert.AreEqual(300, b.Get(scrap), "El límite no destruye existencias.");
            Assert.AreEqual(0, b.Free(scrap));
            Assert.AreEqual(RoomLimit.StockLimit, b.NoRoomReason(scrap));
            Assert.IsTrue(_game.Log.FindLatestContaining("LÍMITE DE EXISTENCIAS DE CHATARRA FIJADO EN 100 KG").IsValid);

            b.SetAmount(scrap, 95);
            _game.Enqueue(new ManualOrderCommand("rec.manual.scrap", 3));
            _game.Step(6 * 10 + 1);
            Assert.AreEqual(100, b.Get(scrap), 1e-9, "La primera salida llena hasta el límite (el resto se pierde).");
            ManualStation station;
            _game.Context.Services.Get<ManualProductionState>().TryGet("rec.manual.scrap", out station);
            Assert.AreEqual(BlockReason.StorageFull, station.Block);
            StringAssert.Contains("LÍMITE DE EXISTENCIAS ALCANZADO EN CHATARRA", station.BlockDetail);

            Run(new SetStockLimitCommand(EconomyState.BaseLocationId, ItemKeys.Scrap, -1));
            Assert.IsFalse(b.HasLimit(scrap));
            Assert.IsTrue(_game.Log.FindLatestContaining("LÍMITE DE EXISTENCIAS DE CHATARRA RETIRADO").IsValid);
            _game.Step(10);
            Assert.AreNotEqual(BlockReason.StorageFull, station.Block, "Sin límite, el puesto reanuda.");
        }

        [Test]
        public void AlertsAt80And100WithHysteresis()
        {
            EventBuffer<StorageThresholdCrossed> events = _game.Context.Events.CreateBuffer<StorageThresholdCrossed>();
            Stockpile b = _eco.Base;
            ItemId scrap = Id(ItemKeys.Scrap);
            string key = StorageState.ItemKey(b, scrap);
            int tps = _game.Config.TicksPerSecond;

            b.SetAmount(scrap, 390);
            _game.Step(tps);
            Assert.AreEqual(FillAlert.Clear, _storage.AlertOf(key));
            b.SetAmount(scrap, 410);
            _game.Step(tps);
            Assert.AreEqual(FillAlert.Warning, _storage.AlertOf(key));
            Assert.IsTrue(_game.Log.FindLatestContaining("CHATARRA AL 82 % DE SU CAPACIDAD (410/500 KG) EN BASE CENTRAL").IsValid);
            b.SetAmount(scrap, 500);
            _game.Step(tps);
            Assert.AreEqual(FillAlert.Full, _storage.AlertOf(key));
            LogEntryAssert(Core.Logging.Precedence.Priority, "CHATARRA AL 100 % DE SU CAPACIDAD (500/500 KG)");

            b.SetAmount(scrap, 380);
            _game.Step(tps);
            Assert.AreEqual(FillAlert.Warning, _storage.AlertOf(key), "76%: sigue en aviso (histéresis).");
            b.SetAmount(scrap, 370);
            _game.Step(tps);
            Assert.AreEqual(FillAlert.Clear, _storage.AlertOf(key));

            var drained = new System.Collections.Generic.List<StorageThresholdCrossed>();
            events.Drain(drained);
            CollectionAssert.AreEqual(new[] { true, true, false, false },
                drained.Where(e => e.ItemKey == ItemKeys.Scrap).Select(e => e.Rising).ToArray());
        }

        [Test]
        public void FacilityAlertAndUpgradeRaiseSharedCapacity()
        {
            Stockpile b = _eco.Base;
            b.SetAmount(Id(ItemKeys.Ammo127), 4000);
            b.SetAmount(Id(ItemKeys.Ammo762), 15000);
            _game.Step(_game.Config.TicksPerSecond);
            Facility magazine = Facility("fac.base.magazine");
            Assert.AreEqual(FillAlert.Warning, _storage.AlertOf(StorageState.FacilityKey(magazine)));
            Assert.IsTrue(_game.Log.FindLatestContaining("POLVORÍN AL 83 % (997.98/1.2K KG). PRIORIDAD BAJA EN ESPERA").IsValid
                || _game.Log.FindLatestContaining("POLVORÍN AL 83 %").IsValid);

            _game.Context.Services.Get<UnlockState>().GrantSilently("unl.storage.works");
            b.SetAmount(Id(ItemKeys.Scrap), 200);
            var buy = new PurchaseUpgradeCommand("upg.magazine");
            Run(buy);
            Assert.IsTrue(buy.Succeeded, buy.Status.ToString());
            Assert.AreEqual(1500, magazine.Capacity, 1e-9, "Polvorín reforzado +25%: también el depósito compartido.");
            _game.Step(_game.Config.TicksPerSecond);
            Assert.AreEqual(FillAlert.Clear, _storage.AlertOf(StorageState.FacilityKey(magazine)), "997.98/1500 = 67 %.");
        }

        [Test]
        public void LimitsPrioritiesAndAlertsSurviveSaveAndLoad()
        {
            Stockpile b = _eco.Base;
            Run(new SetStockLimitCommand(EconomyState.BaseLocationId, ItemKeys.Brass, 150));
            Run(new SetFillPriorityCommand(EconomyState.BaseLocationId, ItemKeys.Scrap, FillPriority.Low));
            b.SetAmount(Id(ItemKeys.Scrap), 450);
            _game.Step(_game.Config.TicksPerSecond);

            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                EconomyState eco = load.Game.Context.Services.Get<EconomyState>();
                StorageState storage = load.Game.Context.Services.Get<StorageState>();
                Assert.AreEqual(150, eco.Base.Limit(Id(ItemKeys.Brass)));
                Assert.AreEqual(FillPriority.Low, storage.LayoutOf(EconomyState.BaseLocationId).PriorityOf(Id(ItemKeys.Scrap)));
                Assert.AreEqual(FillAlert.Warning, storage.AlertOf(StorageState.ItemKey(eco.Base, Id(ItemKeys.Scrap))));
                long before = load.Game.Log.FindLatestContaining("CHATARRA AL 90 %").Sequence;
                load.Game.Step(_game.Config.TicksPerSecond);
                Assert.AreEqual(before, load.Game.Log.FindLatestContaining("CHATARRA AL 90 %").Sequence, "Tras cargar no se repite la alerta ya emitida.");
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void CatalogRejectsInconsistentFacilities()
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Storage));
            JsonArray entries = doc.GetArray("entries");
            var kept = new JsonArray();
            foreach (JsonValue v in entries.Items)
            {
                var o = (JsonObject)v;
                if (o.GetString("id") == "fac.base.store") continue;
                if (o.GetString("id") == "fac.base.yard") o.Set("measure", "Volume");
                kept.Add(o);
            }

            doc.Set("entries", kept);
            src.Set(CatalogDocuments.Storage, JsonWriter.Write(doc));
            var ex = Assert.Throws<CatalogException>(() => CatalogLoader.Load(src));
            StringAssert.Contains("depósito por volumen con artículo 'res.scrap'", ex.Message);
            StringAssert.Contains("ningún depósito de Base Central admite la clase Crate", ex.Message);
        }

        private void LogEntryAssert(Core.Logging.Precedence precedence, string fragment)
        {
            Core.Logging.LogEntry e = _game.Log.FindLatestContaining(fragment);
            Assert.IsTrue(e.IsValid, fragment);
            Assert.AreEqual(precedence, e.Precedence);
        }
    }
}
