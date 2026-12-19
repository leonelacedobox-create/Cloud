using System;
using System.Collections.Generic;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Events;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    public sealed class EventBusTests
    {
        private struct Ping
        {
            public int Value;
        }

        private struct Pong
        {
            public int Value;
        }

        [Test]
        public void SubscribersRunInOrderAndBuffersQueue()
        {
            var bus = new EventBus();
            var order = new List<string>();
            bus.Subscribe<Ping>(p => order.Add("A" + p.Value));
            bus.Subscribe<Ping>(p => order.Add("B" + p.Value));
            EventBuffer<Ping> buffer = bus.CreateBuffer<Ping>(2);
            bus.Publish(new Ping { Value = 1 });
            bus.Publish(new Ping { Value = 2 });
            bus.Publish(new Ping { Value = 3 });
            CollectionAssert.AreEqual(new[] { "A1", "B1", "A2", "B2", "A3", "B3" }, order);
            Assert.AreEqual(2, buffer.Count);
            Assert.AreEqual(1, buffer.Dropped, "El búfer lleno descarta lo más antiguo.");
            var drained = new List<Ping>();
            buffer.Drain(drained);
            Assert.AreEqual(2, drained[0].Value);
            Assert.AreEqual(3, drained[1].Value);
            Assert.AreEqual(3, bus.PublishedCount<Ping>());
            Assert.AreEqual(0, bus.PublishedCount<Pong>());
            buffer.Detach();
            bus.Publish(new Ping { Value = 4 });
            Assert.AreEqual(0, buffer.Count);
        }

        [Test]
        public void NestedPublishIsAllowedButRunawayCascadeIsStopped()
        {
            var bus = new EventBus();
            int pongs = 0;
            bus.Subscribe<Ping>(p => bus.Publish(new Pong { Value = p.Value }));
            bus.Subscribe<Pong>(p => pongs++);
            bus.Publish(new Ping { Value = 1 });
            Assert.AreEqual(1, pongs);

            bus.Subscribe<Pong>(p => bus.Publish(new Pong { Value = p.Value + 1 }));
            Assert.Throws<InvalidOperationException>(() => bus.Publish(new Pong { Value = 0 }));
        }

        [Test]
        public void SubscriberAddedDuringDispatchWaitsForNextEvent()
        {
            var bus = new EventBus();
            int late = 0;
            bus.Subscribe<Ping>(p =>
            {
                if (p.Value == 1) bus.Subscribe<Ping>(_ => late++);
            });
            bus.Publish(new Ping { Value = 1 });
            Assert.AreEqual(0, late);
            bus.Publish(new Ping { Value = 2 });
            Assert.AreEqual(1, late);
        }

        [Test]
        public void GameSystemsPublishDomainEvents()
        {
            GameManager game = GameComposition.CreateGame(TestGames.Config());
            EventBuffer<DayPhaseChanged> phases = game.Context.Events.CreateBuffer<DayPhaseChanged>();
            EventBuffer<UpgradeCompleted> upgrades = game.Context.Events.CreateBuffer<UpgradeCompleted>();
            EventBuffer<ResourceWasted> waste = game.Context.Events.CreateBuffer<ResourceWasted>();
            game.Start();
            game.Step(game.Calendar.TicksForCampaignSeconds(CampaignTime.SecondsPerDay));
            var list = new List<DayPhaseChanged>();
            phases.Drain(list);
            Assert.AreEqual(4, list.Count, "Día, crepúsculo, noche y amanecer.");
            Assert.AreEqual(DayPhase.Dawn, list[3].Phase);
            Assert.AreEqual(1, game.Context.Counters.Get("cal.nights"));
            Assert.AreEqual(1, game.Context.Counters.Get("cal.days"));

            EconomyState eco = game.Context.Services.Get<EconomyState>();
            ItemId scrap = eco.Catalog.Require(ItemKeys.Scrap);
            game.Enqueue(new GrantItemsCommand(EconomyState.BaseLocationId, ItemBundle.Single(scrap, 600), "PRUEBA"));
            game.Enqueue(new PurchaseUpgradeCommand("upg.shelving"));
            game.Step(1);
            Assert.AreEqual(1, waste.Count);
            Assert.IsTrue(waste.TryDequeue(out ResourceWasted w));
            Assert.AreEqual(ItemKeys.Scrap, w.ItemKey);
            Assert.AreEqual(140, w.Amount, 1e-9);
            Assert.IsTrue(upgrades.TryDequeue(out UpgradeCompleted u));
            Assert.AreEqual("upg.shelving", u.UpgradeId);
            Assert.AreEqual(1, u.Level);
        }
    }

    public sealed class UnlockTests
    {
        private GameManager _game;
        private UnlockState _unlocks;
        private EconomyState _eco;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _unlocks = _game.Context.Services.Get<UnlockState>();
            _eco = _game.Context.Services.Get<EconomyState>();
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        [Test]
        public void UnconditionalUnlocksAreGrantedAtStartSilently()
        {
            Assert.IsTrue(_unlocks.IsUnlocked("unl.base.command"));
            Assert.IsFalse(_unlocks.IsUnlocked("unl.storage.works"));
            Assert.IsFalse(_game.Log.FindLatestContaining("AUTORIZACIÓN CONCEDIDA").IsValid);
        }

        [Test]
        public void ConditionsAreEvaluatedEverySecondAndAnnounced()
        {
            EventBuffer<UnlockGranted> granted = _game.Context.Events.CreateBuffer<UnlockGranted>();
            ItemId scrap = _eco.Catalog.Require(ItemKeys.Scrap);
            UnlockDefinitionProbe(out var storage);
            Assert.AreEqual(40.0 / 60.0, _unlocks.Progress(storage.Conditions[0], _game.Context), 1e-9);
            _game.Enqueue(new GrantItemsCommand(EconomyState.BaseLocationId, ItemBundle.Single(scrap, 200), "PRUEBA"));
            _game.Step(10);
            Assert.IsTrue(_unlocks.IsUnlocked("unl.storage.works"));
            Assert.IsTrue(_unlocks.IsUnlocked("unl.salvage.crews"));
            Assert.AreEqual(3, granted.Count, "Obras, cuadrillas y, encadenada a las obras, la sección LOGÍSTICA.");
            Assert.IsTrue(_unlocks.IsUnlocked("unl.tab.logistics"));
            Assert.IsTrue(_game.Log.FindLatestContaining("AUTORIZACIÓN CONCEDIDA: CUADRILLAS DE RECUPERACIÓN").IsValid);
            Assert.AreEqual(3, _game.Context.Counters.Get("prog.unlocks"));
            Assert.IsTrue(_game.Context.Services.Get<UpgradeState>().IsOffered(_game.Context.Services.Get<UpgradeState>().Definitions.Require("upg.yard.bulk")));
        }

        [Test]
        public void NightWatchFollowsFirstNight()
        {
            _game.Step(_game.Calendar.TicksForCampaignSeconds(CampaignTime.SecondsPerDay));
            Assert.IsTrue(_unlocks.IsUnlocked("unl.night.watch"));
        }

        [Test]
        public void UnlocksAndCountersSurviveSaveLoad()
        {
            ItemId scrap = _eco.Catalog.Require(ItemKeys.Scrap);
            _game.Enqueue(new GrantItemsCommand(EconomyState.BaseLocationId, ItemBundle.Single(scrap, 200), "PRUEBA"));
            _game.Step(20);
            var storage = new MemorySaveStorage();
            var service = new SaveGameService(storage, new SaveOptions { ApplyOfflineProgress = false });
            service.Save(_game, SaveReason.Manual);
            GameManager loaded = service.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config()).Game;
            UnlockState restored = loaded.Context.Services.Get<UnlockState>();
            Assert.IsTrue(restored.IsUnlocked("unl.storage.works"));
            Assert.AreEqual(3, loaded.Context.Counters.Get("prog.unlocks"));
            Assert.AreEqual(_game.ComputeStateHash(), loaded.ComputeStateHash());
        }

        private void UnlockDefinitionProbe(out Retaguardia.Data.Definitions.UnlockDefinition storage)
        {
            storage = _unlocks.Definitions.Require("unl.storage.works");
        }
    }
}
