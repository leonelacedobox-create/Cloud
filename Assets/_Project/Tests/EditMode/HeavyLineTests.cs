using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Lines;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    public sealed class HeavyLineTests
    {
        private GameManager _game;
        private EconomyState _eco;
        private LineState _lines;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _eco = _game.Context.Services.Get<EconomyState>();
            _lines = _game.Context.Services.Get<LineState>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private double Amount(string key) => _eco.Base.Get(_eco.Catalog.Require(key));

        private void SetAmount(string key, double amount) => _eco.Base.SetAmount(_eco.Catalog.Require(key), amount);

        private void Seconds(double seconds) => _game.Step((long)System.Math.Round(seconds * _tps));

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private void Grant(params string[] ids)
        {
            UnlockState u = _game.Context.Services.Get<UnlockState>();
            foreach (string id in ids) u.GrantSilently(id);
        }

        private void Stock()
        {
            SetAmount(ItemKeys.Scrap, 500);
            SetAmount(ItemKeys.Brass, 200);
            SetAmount(ItemKeys.Primer, 30000);
            SetAmount(ItemKeys.Powder, 100);
            SetAmount(ItemKeys.Chemicals, 200);
        }

        private ProductionLine Build(string type, string recipe = null)
        {
            BuildLineCommand cmd = Run(new BuildLineCommand(type, recipe));
            Assert.AreEqual(LineOrderStatus.Done, cmd.Status, type);
            ProductionLine line;
            _lines.TryGet(cmd.LineKey, out line);
            return line;
        }

        [Test]
        public void CatalogDefinesHeavyLineWithProofBenchAndBeltedBoxes()
        {
            GameCatalog catalog = _game.Context.Services.Get<GameCatalog>();
            LineDefinition heavy = catalog.Lines.Require("line.heavy");
            Assert.AreEqual(RecipeStation.HeavyPress, heavy.Station);
            Assert.AreEqual(0.03, heavy.RejectRate, 1e-12);
            Assert.AreEqual(0, catalog.Lines.Require("line.press").RejectRate, 1e-12);
            RecipeDefinition belt = catalog.Recipes.Require("rec.auto.pack.762");
            Assert.AreEqual(400, belt.Inputs.AmountOf(_eco.Catalog.Require(ItemKeys.Ammo762)), 1e-9);
            Assert.AreEqual(400, belt.Inputs.AmountOf(_eco.Catalog.Require(ItemKeys.BeltLinks)), 1e-9, "Un eslabón por cartucho.");
            Assert.AreEqual("unl.press.127", catalog.Recipes.Require("rec.auto.press.127").RequiredUnlock);
            Assert.AreEqual(RecipeStation.Foundry, catalog.Recipes.Require("rec.auto.link").Station);
        }

        [Test]
        public void ProofBenchRejectsWholeRoundsAndReturnsScrap()
        {
            Grant("unl.lines.heavy");
            Stock();
            ProductionLine line = Build("line.heavy");
            Assert.AreEqual("rec.auto.press.762", line.Recipe.Id);
            SetAmount(ItemKeys.Scrap, 200);
            double scrap0 = Amount(ItemKeys.Scrap);

            // 100 cartuchos por ciclo × 3% = 3 rechazados por ciclo.
            Seconds(8);
            Assert.AreEqual(97, Amount(ItemKeys.Ammo762), 1e-9);
            Assert.AreEqual(3, line.Rejected, 1e-9);
            Assert.AreEqual(3, _game.Context.Counters.Get(ProductionCounters.Rejected), 1e-9);
            Assert.AreEqual(scrap0 - 1.4 + 3 * 0.025 * 0.8, Amount(ItemKeys.Scrap), 1e-9, "Segundo ciclo cargado; el metal rechazado vuelve como chatarra.");
            Assert.AreEqual(100, line.Produced + line.Rejected, 1e-9);
            StringAssert.StartsWith("BANCO DE PRUEBAS: RECHAZO 3.0 % · 3 RECHAZADOS", LinesModel.QualityText(line, _game.Context.Modifiers));
        }

        [Test]
        public void FractionalRejectsCarryToTheNextBatch()
        {
            Grant("unl.lines.heavy", "unl.press.127");
            Stock();
            ProductionLine line = Build("line.heavy", "rec.auto.press.127");
            // 20 cartuchos × 3% = 0,6 por ciclo: rechazo entero cada dos ciclos aprox.
            Seconds(10);
            Assert.AreEqual(20, Amount(ItemKeys.Ammo127), 1e-9);
            Assert.AreEqual(0.6, line.RejectCarry, 1e-9);
            Seconds(10);
            Assert.AreEqual(39, Amount(ItemKeys.Ammo127), 1e-9);
            Assert.AreEqual(1, line.Rejected, 1e-9);
            Assert.AreEqual(0.2, line.RejectCarry, 1e-9);
            Seconds(30);
            Assert.AreEqual(line.MachineCycles * 20, line.Produced + line.Rejected, 1e-9, "Nada se pierde: aceptados + rechazados = lote.");
        }

        [Test]
        public void ProofBenchUpgradeLowersRejection()
        {
            Grant("unl.lines.heavy");
            Stock();
            for (int i = 0; i < 2; i++)
            {
                SetAmount(ItemKeys.Scrap, 500);
                SetAmount(ItemKeys.Brass, 200);
                PurchaseUpgradeCommand buy = Run(new PurchaseUpgradeCommand("upg.heavy.proof"));
                Assert.IsTrue(buy.Succeeded, buy.Status.ToString());
            }

            Assert.AreEqual(0.7, _game.Context.Modifiers.Factor(StatKeys.HeavyReject), 1e-9);
            SetAmount(ItemKeys.Scrap, 500);
            SetAmount(ItemKeys.Brass, 200);
            ProductionLine line = Build("line.heavy");
            Seconds(8 * 10);
            Assert.AreEqual(0.021, line.RejectFraction, 1e-12, "3 % × (1 − 2 × 15 %).");
            Assert.AreEqual(System.Math.Floor(line.MachineCycles * 100 * 0.021 + 1e-9), line.Rejected, 1e-9);
        }

        [Test]
        public void BeltedPackingNeedsLinksAndClosesHeavyBoxes()
        {
            Grant("unl.lines.pack", "unl.lines.foundry", "unl.press.127");
            Stock();
            SetAmount(ItemKeys.Ammo762, 800);
            SetAmount(ItemKeys.Ammo127, 100);
            SetAmount(ItemKeys.EmptyCrate, 10);
            ProductionLine pack = Build("line.pack", "rec.auto.pack.762");
            Assert.AreEqual(LineStatus.Starved, pack.Status);
            Assert.AreEqual("FALTA ESLABONES DE CINTA", pack.Detail);

            SetAmount(ItemKeys.Scrap, 500);
            SetAmount(ItemKeys.Brass, 200);
            ProductionLine stamp = Build("line.foundry", "rec.auto.link");
            Assert.AreEqual("rec.auto.link", stamp.Recipe.Id);
            Seconds(60);
            Assert.Greater(Amount(ItemKeys.Box762), 3 - 1e-9, "Dos cajas de 7.62 sobre las 3 iniciales... al menos una más.");
            double boxes762 = Amount(ItemKeys.Box762);
            Assert.AreEqual(800 - (boxes762 - 3) * 400, Amount(ItemKeys.Ammo762), 1e-9, "400 cartuchos por caja.");

            Run(new RetoolLineCommand(pack.Key, "rec.auto.pack.127"));
            Seconds(15 + 6.1);
            Assert.AreEqual(1, Amount(ItemKeys.Box127), 1e-9, "Caja de 100 × 12.7 en cinta.");
        }

        [Test]
        public void FullMagazineSpillsIsAccountedPerLine()
        {
            Grant("unl.lines.heavy");
            Stock();
            ProductionLine line = Build("line.heavy");
            Stockpile b = _eco.Base;
            ItemId ammo = _eco.Catalog.Require(ItemKeys.Ammo762);
            double room = b.Free(ammo);
            Assert.Greater(room, 100, "Hay sitio para cargar el primer lote.");
            SetAmount(ItemKeys.Ammo762, b.Get(ammo) + room - 40);
            Assert.AreEqual(40, b.Free(ammo), 1e-6);
            Seconds(8);
            Assert.AreEqual(1, line.MachineCycles);
            Assert.AreEqual(40, line.Produced, 1e-6, "Solo entran 40 cartuchos.");
            Assert.AreEqual(100, line.Produced + line.Rejected + line.Spilled, 1e-6, "Aceptados + rechazados + merma = lote.");
            var model = new LinesModel();
            LinePanelTexts.Refresh(model, _game);
            StringAssert.EndsWith("MERMA 57", model.Cards[0].RateText);
        }

        [Test]
        public void HeavyLinesUnlockFromRoundCounters()
        {
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            _game.Context.Counters.Add(ProductionCounters.Rounds, 35000);
            Seconds(2);
            Assert.IsTrue(unlocks.IsUnlocked("unl.lines.heavy"));
            Assert.IsFalse(unlocks.IsUnlocked("unl.press.127"));
            _game.Context.Counters.Add(ProductionCounters.Rounds, 35000);
            Seconds(2);
            Assert.IsTrue(unlocks.IsUnlocked("unl.press.127"));
        }

        [Test]
        public void SaveWithRejectCarryContinuesIdentically()
        {
            Grant("unl.lines.heavy", "unl.press.127");
            Stock();
            Build("line.heavy", "rec.auto.press.127");
            Seconds(17.3);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                ProductionLine restored = load.Game.Context.Services.Get<LineState>().Lines[0];
                Assert.AreEqual(_lines.Lines[0].RejectCarry, restored.RejectCarry, 1e-12);
                Assert.AreEqual(_lines.Lines[0].MachineCycles, restored.MachineCycles);
                _game.Step(700);
                load.Game.Step(700);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
            }
            finally
            {
                load.Game?.Dispose();
            }
        }
    }
}
