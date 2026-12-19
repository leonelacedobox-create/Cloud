using System.Collections.Generic;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Events;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Manual;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    public sealed class IndustryTests
    {
        private const string Scrap = "rec.manual.scrap";
        private const string Crate = "rec.manual.crate";
        private const string Press9 = "rec.manual.press.9mm";
        private const string Press556 = "rec.manual.press.556";
        private const string Pack9 = "rec.manual.pack.9mm";

        private GameManager _game;
        private EconomyState _eco;
        private ManualProductionState _manual;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _eco = _game.Context.Services.Get<EconomyState>();
            _manual = _game.Context.Services.Get<ManualProductionState>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private double Amount(string key) => _eco.Base.Get(_eco.Catalog.Require(key));

        private void SetAmount(string key, double amount) => _eco.Base.SetAmount(_eco.Catalog.Require(key), amount);

        private ManualStation Station(string id)
        {
            ManualStation s;
            Assert.IsTrue(_manual.TryGet(id, out s), id);
            return s;
        }

        private ManualOrderCommand Order(string id, int cycles)
        {
            var cmd = new ManualOrderCommand(id, cycles);
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private void Seconds(double seconds) => _game.Step((long)System.Math.Round(seconds * _tps));

        [Test]
        public void CatalogDefinesTheManualTransformationChain()
        {
            Assert.AreEqual(17, _manual.Stations.Count, "Recuperación (con trasvase de gasóleo), taller de repuestos, fundición/química, subcomponentes, prensas, empaquetado y recalibrado de vainas.");
            Assert.AreEqual(Scrap, _manual.Stations[0].Id, "Orden del catálogo.");
            Assert.IsTrue(Station(Scrap).Unlocked);
            Assert.IsFalse(Station(Press556).Unlocked, "El calibre de fusil requiere autorización.");
            StringAssert.Contains("68 RECETAS", GameCatalog.LoadDefault().Summary());
        }

        [Test]
        public void ScrapCollectionDeliversEachCycleAndReportsTheBatch()
        {
            EventBuffer<ProductionCompleted> produced = _game.Context.Events.CreateBuffer<ProductionCompleted>();
            ManualOrderCommand cmd = Order(Scrap, 3);
            Assert.AreEqual(OrderStatus.Accepted, cmd.Status);
            Assert.AreEqual(3, cmd.Accepted);
            ManualStation s = Station(Scrap);
            Assert.AreEqual(StationStatus.Running, s.Status);
            Assert.AreEqual(2, s.Queued);
            Assert.IsTrue(_game.Log.FindLatestContaining("RECOLECCIÓN DE CHATARRA: LOTE DE 3 CICLO(S) ORDENADO").IsValid);

            Seconds(6);
            Assert.AreEqual(48, Amount(ItemKeys.Scrap), 1e-9, "Primera salida a los 6 s.");
            Assert.AreEqual(10.25, Amount(ItemKeys.Brass), 1e-9);
            Assert.AreEqual(2, produced.Count, "Un evento por salida (chatarra y latón).");

            Seconds(12);
            Assert.AreEqual(64, Amount(ItemKeys.Scrap), 1e-9);
            Assert.AreEqual(StationStatus.Idle, s.Status);
            Assert.AreEqual(3, s.CyclesCompleted);
            Assert.AreEqual(24, _game.Context.Counters.Get(ProductionCounters.ScrapCollected), 1e-9);
            Assert.AreEqual(3, _game.Context.Counters.Get(ProductionCounters.ManualCycles));
            Assert.IsTrue(_game.Log.FindLatestContaining("LOTE COMPLETADO, 3 CICLO(S). ENTREGADO EN BASE CENTRAL: 24 KG CHATARRA, 0.75 KG LATÓN").IsValid,
                _game.Log.FindLatestContaining("LOTE COMPLETADO").Message);
        }

        [Test]
        public void PressConsumesAtStartAndDeliversAtEnd()
        {
            Order(Press9, 1);
            Assert.AreEqual(200, Amount("cmp.casing.light"), 1e-9, "Entradas retiradas al empezar.");
            Assert.AreEqual(200, Amount("cmp.bullet.light"), 1e-9);
            Assert.AreEqual(300, Amount("cmp.primer"), 1e-9);
            Assert.AreEqual(4.96, Amount(ItemKeys.Powder), 1e-9);
            Assert.AreEqual(0, Amount(ItemKeys.Ammo9));
            Seconds(7.8);
            Assert.AreEqual(0, Amount(ItemKeys.Ammo9), "El ciclo de 8 s no ha terminado.");
            Assert.Greater(Station(Press9).Progress, 0.95);
            Seconds(0.2);
            Assert.AreEqual(100, Amount(ItemKeys.Ammo9), 1e-9);
            Assert.AreEqual(100, _game.Context.Counters.Get(ProductionCounters.Rounds), 1e-9);
        }

        [Test]
        public void MissingInputBlocksThenResumesAutomatically()
        {
            SetAmount(ItemKeys.Powder, 0);
            ManualOrderCommand cmd = Order(Press9, 2);
            Assert.AreEqual(OrderStatus.Accepted, cmd.Status);
            ManualStation s = Station(Press9);
            Assert.AreEqual(StationStatus.Blocked, s.Status);
            Assert.AreEqual(BlockReason.MissingInputs, s.Block);
            StringAssert.Contains("PÓLVORA", s.BlockDetail);
            Assert.IsTrue(_game.Log.FindLatestContaining("PRENSA MANUAL 9MM DETENIDO: FALTA").IsValid);
            Assert.AreEqual(300, Amount("cmp.casing.light"), 1e-9, "Detenido no consume nada.");

            SetAmount(ItemKeys.Powder, 1);
            Seconds(0.1);
            Assert.AreEqual(StationStatus.Running, s.Status, "Reanuda solo al llegar el material.");
            Seconds(16);
            Assert.AreEqual(200, Amount(ItemKeys.Ammo9), 1e-9);
        }

        [Test]
        public void StorageFullBlocksWithoutConsuming()
        {
            SetAmount(ItemKeys.Scrap, 500);
            SetAmount(ItemKeys.Brass, 50);
            Order(Scrap, 1);
            ManualStation s = Station(Scrap);
            Assert.AreEqual(BlockReason.StorageFull, s.Block);
            StringAssert.Contains("ALMACÉN LLENO", s.BlockDetail);
            SetAmount(ItemKeys.Scrap, 495);
            Seconds(6.1);
            Assert.AreEqual(1, s.CyclesCompleted, "Con hueco en la salida principal arranca; lo que no cabe se pierde.");
            Assert.AreEqual(3, _game.Context.Counters.Get(ProductionCounters.Wasted), 1e-9, "Entran 5 kg de chatarra; se pierden 3.");
            Assert.AreEqual(50.25, Amount(ItemKeys.Brass), 1e-9, "Las vainas sí tienen hueco.");
        }

        [Test]
        public void QueueIsLimitedAndExtendedByShifts()
        {
            ManualOrderCommand first = Order(Crate, 15);
            Assert.AreEqual(10, first.Accepted, "Cola base de 10 ciclos.");
            Assert.AreEqual(OrderStatus.QueueFull, Order(Crate, 1).Status);
            _game.Context.Modifiers.SetSource("test", new[] { new StatModifier(StatKeys.ManualQueue, ModifierKind.Add, 5) });
            Assert.AreEqual(5, Order(Crate, 9).Accepted);

            var cancel = new ManualCancelCommand(Crate);
            _game.Enqueue(cancel);
            _game.Step(1);
            Assert.AreEqual(14, cancel.Dropped);
            Assert.IsTrue(Station(Crate).Running, "El ciclo en curso se completa.");
            Seconds(5);
            Assert.AreEqual(1, Amount(ItemKeys.EmptyCrate), 1e-9);
            Assert.AreEqual(StationStatus.Idle, Station(Crate).Status);
        }

        [Test]
        public void SpeedAndYieldModifiersApply()
        {
            _game.Context.Modifiers.SetSource("test", new[]
            {
                new StatModifier(StatKeys.ManualSpeed, ModifierKind.Percent, 1.0),
                new StatModifier(StatKeys.ManualScrapYield, ModifierKind.Percent, 0.5),
            });
            Order(Scrap, 2);
            Assert.AreEqual(3, Station(Scrap).EffectiveCycleSeconds, 1e-9, "Cadencia +100%: ciclo de 3 s.");
            Seconds(5.9);
            Assert.AreEqual(40 + 24, Amount(ItemKeys.Scrap), 1e-9, "Dos ciclos de 12 kg (rendimiento +50%).");
        }

        [Test]
        public void PackingNeedsExactlyOneBoxOfRoundsAndAuthorizesRifle()
        {
            SetAmount(ItemKeys.Ammo9, 999);
            SetAmount(ItemKeys.EmptyCrate, 3);
            Order(Pack9, 1);
            Assert.AreEqual(BlockReason.MissingInputs, Station(Pack9).Block);
            StringAssert.Contains("1 CARTUCHOS 9MM", Station(Pack9).BlockDetail);

            SetAmount(ItemKeys.Ammo9, 2000);
            Order(Pack9, 1);
            Seconds(12);
            Assert.AreEqual(4 + 2, Amount(ItemKeys.Box9), 1e-9);
            Assert.AreEqual(0, Amount(ItemKeys.Ammo9), 1e-9);
            Assert.AreEqual(1, Amount(ItemKeys.EmptyCrate), 1e-9);
            Assert.AreEqual(2, _game.Context.Counters.Get(ProductionCounters.Boxes), 1e-9);

            Assert.AreEqual(OrderStatus.Locked, Order(Press556, 1).Status);
            Seconds(1);
            Assert.IsTrue(_game.Log.FindLatestContaining("AUTORIZACIÓN CONCEDIDA: PRENSA DE CALIBRE DE FUSIL").IsValid);
            SetAmount("cmp.casing.rifle", 100);
            SetAmount("cmp.bullet.rifle", 100);
            Assert.AreEqual(OrderStatus.Accepted, Order(Press556, 1).Status);
            Seconds(10);
            Assert.AreEqual(100, Amount(ItemKeys.Ammo556), 1e-9);
        }

        [Test]
        public void ShiftsUpgradeRaisesQueue()
        {
            SetAmount(ItemKeys.Scrap, 100);
            var buy = new PurchaseUpgradeCommand("upg.work.shifts");
            _game.Enqueue(buy);
            _game.Step(1);
            Assert.IsTrue(buy.Succeeded, buy.Status.ToString());
            Assert.AreEqual(15, ManualProductionState.QueueLimit(_game.Context.Modifiers));
        }

        [Test]
        public void SaveMidCycleContinuesIdentically()
        {
            Order(Scrap, 4);
            Order(Press9, 3);
            Seconds(7.3);

            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                ManualStation restored;
                load.Game.Context.Services.Get<ManualProductionState>().TryGet(Press9, out restored);
                Assert.AreEqual(Station(Press9).Queued, restored.Queued);
                Assert.AreEqual(Station(Press9).ProgressSeconds, restored.ProgressSeconds, 1e-12);

                _game.Step(400);
                load.Game.Step(400);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Assert.AreEqual(300, load.Game.Context.Services.Get<EconomyState>().Base.Get(_eco.Catalog.Require(ItemKeys.Ammo9)), 1e-9);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void CatalogRejectsMassCreationAndWrongBoxCounts()
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Recipes));
            foreach (JsonValue v in doc.GetArray("entries").Items)
            {
                var o = (JsonObject)v;
                if (o.GetString("id") == Press9)
                {
                    o.Set("outputs", new JsonArray().Add(new JsonObject().Set("item", ItemKeys.Ammo9).Set("amount", 500)));
                }

                if (o.GetString("id") == Pack9)
                {
                    o.Set("inputs", new JsonArray()
                        .Add(new JsonObject().Set("item", ItemKeys.Ammo9).Set("amount", 900))
                        .Add(new JsonObject().Set("item", ItemKeys.EmptyCrate).Set("amount", 1)));
                }
            }

            src.Set(CatalogDocuments.Recipes, JsonWriter.Write(doc));
            var ex = Assert.Throws<CatalogException>(() => CatalogLoader.Load(src));
            Assert.AreEqual(3, ex.Errors.Count, "Prensa y caja crean masa; la caja además lleva 900 cartuchos. " + ex.Message);
            StringAssert.Contains("crea masa (6 kg de salida con 1.38 kg de entrada)", ex.Message);
            StringAssert.Contains("exactamente 1000 cartuchos", ex.Message);
        }
    }
}
