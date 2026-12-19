using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Data;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;

namespace Retaguardia.Tests
{
    public sealed class UpgradeTests
    {
        private GameManager _game;
        private EconomyState _eco;
        private UpgradeState _upgrades;
        private ItemId _scrap;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _eco = _game.Context.Services.Get<EconomyState>();
            _upgrades = _game.Context.Services.Get<UpgradeState>();
            _scrap = _eco.Catalog.Require(ItemKeys.Scrap);
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private PurchaseUpgradeCommand Buy(string id)
        {
            var cmd = new PurchaseUpgradeCommand(id);
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        [Test]
        public void PurchaseSpendsResourcesAndRaisesCapacity()
        {
            Assert.AreEqual(500, _eco.Base.Capacity(_scrap));
            _eco.Base.SetAmount(_scrap, 200);
            PurchaseUpgradeCommand cmd = Buy("upg.yard.bulk");
            Assert.IsTrue(cmd.Succeeded);
            Assert.AreEqual(1, cmd.NewLevel);
            Assert.AreEqual(140, _eco.Base.Get(_scrap), 1e-9);
            Assert.AreEqual(625, _eco.Base.Capacity(_scrap), 1e-9, "Capacidad +25% aplicada en el mismo ciclo.");
            Assert.AreEqual(250, _eco.Base.Capacity(_eco.Catalog.Require(ItemKeys.Brass)), 1e-9, "El latón es granel: también crece.");
            Assert.AreEqual(300, _eco.Base.Capacity(_eco.Catalog.Require(ItemKeys.Chemicals)), 1e-9, "Los líquidos no cambian.");
            Assert.IsTrue(_game.Log.FindLatestContaining("OBRA COMPLETADA: PATIO DE ACOPIO AMPLIADO, NIVEL 1/20").IsValid, "OBRA COMPLETADA: PATIO DE ACOPIO AMPLIADO, NIVEL 1/20");
        }

        [Test]
        public void DeniesWhenShortAndReportsShortfall()
        {
            _eco.Base.SetAmount(_scrap, 10);
            Assert.AreEqual(PurchaseStatus.Locked, Buy("upg.yard.bulk").Status, "Sin 60 kg de chatarra no hay autorización de obras.");
            _game.Context.Services.Get<UnlockState>().GrantSilently("unl.storage.works");
            PurchaseUpgradeCommand cmd = Buy("upg.yard.bulk");
            Assert.IsFalse(cmd.Succeeded);
            Assert.AreEqual(PurchaseStatus.InsufficientResources, cmd.Status);
            Assert.AreEqual(10, _eco.Base.Get(_scrap));
            Assert.IsTrue(_game.Log.FindLatestContaining("FALTAN: 50 KG CHATARRA").IsValid, "FALTAN: 50 KG CHATARRA");
        }

        [Test]
        public void RequirementsAndMaxLevelAreEnforced()
        {
            _eco.Base.SetAmount(_scrap, 500);
            _eco.Base.SetAmount(_eco.Catalog.Require(ItemKeys.Brass), 200);
            Assert.AreEqual(PurchaseStatus.Locked, Buy("upg.salvage.crews").Status, "Sin 150 kg recibidos no hay cuadrillas.");
            _game.Context.Services.Get<UnlockState>().GrantSilently("unl.salvage.crews");
            Assert.AreEqual(PurchaseStatus.RequirementMissing, Buy("upg.manual.press").Status);
            Assert.IsTrue(Buy("upg.salvage.crews").Succeeded);
            Assert.IsTrue(Buy("upg.salvage.crews").Succeeded);
            Assert.IsTrue(Buy("upg.manual.press").Succeeded);
            Assert.AreEqual(0.10, _game.Context.Modifiers.PercentOf("manual.speed"), 1e-12);
            Assert.AreEqual(0.30, _game.Context.Modifiers.PercentOf("manual.scrap.yield"), 1e-12);

            _upgrades.SetLevel("upg.shelving", 20, _game.Context.Modifiers);
            Assert.AreEqual(PurchaseStatus.MaxLevel, _upgrades.Evaluate("upg.shelving", _eco.Base).Status);
            Assert.AreEqual(PurchaseStatus.Unknown, Buy("upg.inexistente").Status);
        }

        [Test]
        public void ApplyAllRebuildsModifiersFromLevels()
        {
            _upgrades.SetLevel("upg.magazine", 3, _game.Context.Modifiers);
            _game.Context.Modifiers.ClearSourcesWithPrefix(UpgradeState.SourcePrefix);
            Assert.AreEqual(0, _game.Context.Modifiers.PercentOf("storage.cap.munitions"));
            _upgrades.ApplyAll(_game.Context.Modifiers);
            Assert.AreEqual(0.75, _game.Context.Modifiers.PercentOf("storage.cap.munitions"), 1e-12);
            _game.Step(1);
            ItemId powder = _eco.Catalog.Require(ItemKeys.Powder);
            Assert.AreEqual(150 * 1.75, _eco.Base.Capacity(powder), 1e-9);
        }

        [Test]
        public void UpgradeLevelsChangeStateHash()
        {
            ulong before = _game.ComputeStateHash();
            _upgrades.SetLevel("upg.magazine", 1, _game.Context.Modifiers);
            Assert.AreNotEqual(before, _game.ComputeStateHash());
        }
    }
}
