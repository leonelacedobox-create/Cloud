using System;
using System.Collections.Generic;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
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
        public void CheckGivesTheStatusAndLevelOfEvaluateWithoutTheCost()
        {
            // Check (0.0.95) da el estado y el nivel de Evaluate sin crear el coste ni lo que falta, y el detalle de una obra
            // previa que falta se compone igual. Barrido: sin y con autorizaciones, cada obra en varios niveles, sus obras
            // previas por debajo y a su nivel, y cada entrada del coste por debajo, justo en el margen y por encima.
            var unlocks = _game.Context.Services.Get<UnlockState>();
            var t = new TextComposer();
            var seen = new Dictionary<PurchaseStatus, int>();
            double[] shares = { 0, 0.5, 1 - 1e-6, 1 - 1e-12, 1, 1 + 1e-6, 3 };
            int compared = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 1)
                {
                    foreach (UnlockDefinition u in unlocks.Definitions) unlocks.GrantSilently(u.Id);
                }

                foreach (UpgradeDefinition def in _upgrades.Definitions)
                {
                    var levels = new SortedSet<int> { 0, 1, def.MaxLevel / 2, Math.Max(0, def.MaxLevel - 1), def.MaxLevel };
                    foreach (int level in levels)
                    {
                        for (int met = 0; met < 2; met++)
                        {
                            for (int i = 0; i < def.Requires.Count; i++)
                            {
                                UpgradeRequirement req = def.Requires[i];
                                // La primera obra previa a su nivel solo cuando met es 1; las demás, siempre a su nivel: así
                                // falta la primera, o ninguna.
                                _upgrades.SetLevel(req.UpgradeId, i == 0 && met == 0 ? req.Level - 1 : req.Level, _game.Context.Modifiers);
                            }

                            _upgrades.SetLevel(def.Id, level, _game.Context.Modifiers);
                            ItemBundle cost = def.CostForNextLevel(level);
                            for (int c = 0; c < cost.Count; c++) _eco.Base.SetCapacity(cost[c].Item, cost[c].Amount * 4 + 10);
                            foreach (double share in shares)
                            {
                                for (int short_ = -1; short_ < cost.Count; short_++)
                                {
                                    // Todas las entradas a la misma parte, o solo una a esa parte y las demás de sobra.
                                    for (int c = 0; c < cost.Count; c++) _eco.Base.SetAmount(cost[c].Item, cost[c].Amount * (short_ < 0 || short_ == c ? share : 3));
                                    PurchaseCheck check = _upgrades.Evaluate(def.Id, _eco.Base);
                                    PurchaseStatus status = _upgrades.Check(def.Id, _eco.Base, out int got, out UpgradeRequirement requirement);
                                    string what = def.Id + " nivel " + level + " previa " + met + " parte " + share + " entrada " + short_ + " paso " + pass;
                                    Assert.AreEqual(check.Status, status, what);
                                    Assert.AreEqual(check.CurrentLevel, got, what);
                                    if (status == PurchaseStatus.RequirementMissing) Assert.AreEqual(check.Detail, _upgrades.AddRequirementText(t.Begin(), requirement).ToString(), what);
                                    else Assert.AreEqual(default(UpgradeRequirement).UpgradeId, requirement.UpgradeId, what);
                                    if (status != PurchaseStatus.MaxLevel)
                                    {
                                        // El coste que escribe el panel; con la obra completa escribe «—».
                                        Assert.AreEqual(check.Cost.Describe(_eco.Catalog),
                                            def.BaseCost.AddDescribeScaled(t.Begin(), _eco.Catalog, Math.Pow(def.CostGrowth, got)).ToString(), what);
                                    }

                                    seen[status] = seen.TryGetValue(status, out int n) ? n + 1 : 1;
                                    compared++;
                                }
                            }

                            if (def.Requires.Count == 0) break;
                        }
                    }

                    foreach (UpgradeDefinition other in _upgrades.Definitions) _upgrades.SetLevel(other.Id, 0, _game.Context.Modifiers);
                }
            }

            foreach (PurchaseStatus s in new[] { PurchaseStatus.Locked, PurchaseStatus.MaxLevel, PurchaseStatus.RequirementMissing, PurchaseStatus.InsufficientResources, PurchaseStatus.Available })
            {
                Assert.IsTrue(seen.ContainsKey(s), "Sin " + s);
            }

            Assert.AreEqual(PurchaseStatus.Unknown, _upgrades.Check("upg.no.such", _eco.Base, out int none, out _));
            Assert.AreEqual(0, none);
            Assert.Greater(compared, 2000);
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
