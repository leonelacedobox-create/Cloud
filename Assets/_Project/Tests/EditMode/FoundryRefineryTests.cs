using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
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
    public sealed class FoundryRefineryTests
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

        private ProductionLine Build(string type, string unlock, string recipe = null)
        {
            _game.Context.Services.Get<UnlockState>().GrantSilently(unlock);
            SetAmount(ItemKeys.Scrap, 500);
            SetAmount(ItemKeys.Brass, 150);
            SetAmount(ItemKeys.Chemicals, 200);
            BuildLineCommand cmd = Run(new BuildLineCommand(type, recipe));
            Assert.AreEqual(LineOrderStatus.Done, cmd.Status);
            ProductionLine line;
            _lines.TryGet(cmd.LineKey, out line);
            return line;
        }

        [Test]
        public void CatalogDefinesHotLinesRecipesUnlocksAndUpgrades()
        {
            GameCatalog catalog = _game.Context.Services.Get<GameCatalog>();
            LineDefinition foundry = catalog.Lines.Require("line.foundry");
            Assert.AreEqual(RecipeStation.Foundry, foundry.Station);
            Assert.AreEqual(40, foundry.WarmupSeconds, 1e-9);
            Assert.AreEqual(60, foundry.CooldownSeconds, 1e-9);
            Assert.AreEqual("rec.auto.salvage", foundry.DefaultRecipe);
            LineDefinition refinery = catalog.Lines.Require("line.refinery");
            Assert.IsTrue(refinery.HasHeat);
            Assert.IsFalse(catalog.Lines.Require("line.press").HasHeat);
            Assert.AreEqual(RecipeStation.Refinery, catalog.Recipes.Require("rec.auto.powder").Station);
            Assert.IsTrue(catalog.Upgrades.Contains("upg.press.tooling"));
            Assert.IsTrue(catalog.Upgrades.Contains("upg.foundry.refractory"));
            Assert.IsTrue(catalog.Upgrades.Contains("upg.refinery.catalyst"));
            StringAssert.Contains("68 RECETAS", catalog.Summary());
        }

        [Test]
        public void CatalogRejectsWarmupWithoutCooldown()
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Lines));
            doc.GetArray("entries")[2].AsObject().Set("cooldownSeconds", 0);
            src.Set(CatalogDocuments.Lines, JsonWriter.Write(doc));
            CatalogException ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            StringAssert.Contains("tiempo de enfriamiento", ex.Message);
        }

        [Test]
        public void ColdFurnaceStartsAtQuarterSpeedAndReachesRegime()
        {
            ProductionLine line = Build("line.foundry", "unl.lines.foundry");
            SetAmount(ItemKeys.Scrap, 100);
            SetAmount(ItemKeys.Brass, 50);
            Assert.AreEqual(0, line.Heat, 1e-9, "Sale de obra en frío.");
            Assert.AreEqual(0.25, line.HeatFactor, 1e-9);
            Seconds(15);
            Assert.AreEqual(100, Amount(ItemKeys.Scrap), 1e-9, "En frío el primer ciclo de 10 min no ha terminado a los 15.");
            StringAssert.StartsWith("PRECALENTANDO · HORNOS AL 38 %", LinesModel.StatusText(line));

            // ∫(0.25 + 0.75·t/40) dt = 10  →  t ≈ 21.9 min.
            Seconds(7.5);
            Assert.AreEqual(112, Amount(ItemKeys.Scrap), 1e-9, "Primer desguace: 12 kg de chatarra.");
            Assert.AreEqual(50.4, Amount(ItemKeys.Brass), 1e-9, "Y 0,4 kg de latón recuperado.");

            Seconds(20);
            Assert.AreEqual(1, line.Heat, 1e-9);
            Assert.IsFalse(line.WarmingUp);
            Assert.AreEqual("EN MARCHA", LinesModel.StatusText(line));
            double before = Amount(ItemKeys.Scrap);
            Seconds(10);
            Assert.AreEqual(before + 12, Amount(ItemKeys.Scrap), 1e-9, "En régimen, un ciclo cada 10 min.");
        }

        [Test]
        public void StoppedFurnaceCoolsDown()
        {
            ProductionLine line = Build("line.foundry", "unl.lines.foundry");
            SetAmount(ItemKeys.Scrap, 100);
            Seconds(45);
            Assert.AreEqual(1, line.Heat, 1e-9);
            Run(new ToggleLineCommand(line.Key, false));
            Seconds(30);
            Assert.AreEqual(0.5, line.Heat, 0.01, "60 min para enfriarse por completo.");
            Run(new ToggleLineCommand(line.Key, true));
            Assert.AreEqual(0.625, line.HeatFactor, 0.01);
            Seconds(60);
            Assert.AreEqual(1, line.Heat, 1e-9);
        }

        [Test]
        public void BrassFurnaceYieldsFortyPercentWithFlux()
        {
            ProductionLine line = Build("line.foundry", "unl.lines.foundry", "rec.auto.smelt.brass");
            Assert.AreEqual("rec.auto.smelt.brass", line.Recipe.Id);
            SetAmount(ItemKeys.Brass, 0);
            SetAmount(ItemKeys.Scrap, 165);
            SetAmount(ItemKeys.Chemicals, 100);
            // Primer ciclo cargado al construir (15 kg + 0,5 L ya retirados del almacén anterior).
            Seconds(80);
            double brass = Amount(ItemKeys.Brass);
            double cycles = brass / 6.0;
            Assert.AreEqual(System.Math.Round(cycles), cycles, 1e-9, "6 kg de latón por ciclo.");
            Assert.AreEqual(165 - 15 * (cycles - 1 + (line.Running ? 1 : 0)), Amount(ItemKeys.Scrap), 1e-9);
            Assert.AreEqual(100 - 0.5 * (cycles - 1 + (line.Running ? 1 : 0)), Amount(ItemKeys.Chemicals), 1e-9);
            Assert.Greater(cycles, 6);
        }

        [Test]
        public void RefineryDistilsReagentsAndCatalystRaisesYield()
        {
            ProductionLine line = Build("line.refinery", "unl.lines.refinery");
            SetAmount(ItemKeys.Chemicals, 0);
            Seconds(30);
            Assert.AreEqual(1, line.Heat, 1e-9, "30 min de marcha para régimen.");
            double chem = Amount(ItemKeys.Chemicals);
            Assert.AreEqual(0, chem % 4, 1e-9, "4 L por ciclo.");

            _game.Context.Services.Get<UnlockState>().GrantSilently("unl.lines.refinery");
            SetAmount(ItemKeys.Scrap, 300);
            SetAmount(ItemKeys.Chemicals, 100);
            PurchaseUpgradeCommand buy = Run(new PurchaseUpgradeCommand("upg.refinery.catalyst"));
            Assert.IsTrue(buy.Succeeded, buy.Status.ToString());
            Assert.AreEqual(1.08, _game.Context.Modifiers.Factor(StatKeys.RefineryYield), 1e-9);
            double start = Amount(ItemKeys.Chemicals);
            Seconds(10.05);
            Assert.AreEqual(start + 4.32, Amount(ItemKeys.Chemicals), 1e-9, "+8% de rendimiento.");
        }

        [Test]
        public void NitrationNeedsChemicalsAndRetoolsFromDistillation()
        {
            ProductionLine line = Build("line.refinery", "unl.lines.refinery");
            Assert.AreEqual(LineOrderStatus.Done, Run(new RetoolLineCommand(line.Key, "rec.auto.powder")).Status);
            SetAmount(ItemKeys.Powder, 0);
            SetAmount(ItemKeys.Chemicals, 30);
            Seconds(60 + 30 + 12);
            double powder = Amount(ItemKeys.Powder);
            Assert.Greater(powder, 0);
            Assert.AreEqual(0, System.Math.Round(powder / 1.4, 6) % 1, 1e-6, "1,4 kg de pólvora por ciclo.");
        }

        [Test]
        public void PressToolingUpgradeSpeedsPressLines()
        {
            _game.Context.Services.Get<UnlockState>().GrantSilently("unl.lines.press");
            SetAmount(ItemKeys.Scrap, 500);
            SetAmount(ItemKeys.Brass, 150);
            PurchaseUpgradeCommand buy = Run(new PurchaseUpgradeCommand("upg.press.tooling"));
            Assert.IsTrue(buy.Succeeded, buy.Status.ToString());
            BuildLineCommand build = Run(new BuildLineCommand("line.press"));
            ProductionLine line;
            _lines.TryGet(build.LineKey, out line);
            Assert.AreEqual(1.1, line.SpeedFactor, 1e-9);
            Assert.AreEqual(6 / 1.1, line.EffectiveCycleSeconds, 1e-9);
        }

        [Test]
        public void LinesUnlockFromRoundCounters()
        {
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            _game.Context.Counters.Add(ProductionCounters.Rounds, 10000);
            Seconds(2);
            Assert.IsTrue(unlocks.IsUnlocked("unl.lines.foundry"));
            Assert.IsFalse(unlocks.IsUnlocked("unl.lines.refinery"));
            _game.Context.Counters.Add(ProductionCounters.Rounds, 10000);
            Seconds(2);
            Assert.IsTrue(unlocks.IsUnlocked("unl.lines.refinery"));
            Assert.IsTrue(_game.Log.FindLatestContaining("AUTORIZADA LA REFINERÍA QUÍMICA").IsValid);
        }

        [Test]
        public void SaveDuringWarmupContinuesIdentically()
        {
            ProductionLine foundry = Build("line.foundry", "unl.lines.foundry");
            ProductionLine refinery = Build("line.refinery", "unl.lines.refinery", "rec.auto.powder");
            SetAmount(ItemKeys.Scrap, 100);
            Seconds(17.3);
            Assert.IsTrue(foundry.WarmingUp && refinery.WarmingUp);

            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Assert.AreEqual(foundry.Heat, load.Game.Context.Services.Get<LineState>().Lines[0].Heat, 1e-12);
                _game.Step(600);
                load.Game.Step(600);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
            }
            finally
            {
                load.Game?.Dispose();
            }
        }
    }
}
