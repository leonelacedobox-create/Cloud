using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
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
    public sealed class ExplosivesTests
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

        /// <summary>Fuerza el riesgo de la planta (0,4 % × factor).</summary>
        private void RiskFactor(double factor)
        {
            _game.Context.Modifiers.SetSource("test.risk", new[] { new StatModifier(StatKeys.ExplosivesRisk, ModifierKind.Multiply, factor) });
        }

        private ProductionLine Build(string recipe = null, string type = "line.explosives")
        {
            SetAmount(ItemKeys.Scrap, 500);
            SetAmount(ItemKeys.Brass, 200);
            SetAmount(ItemKeys.Chemicals, 200);
            BuildLineCommand cmd = Run(new BuildLineCommand(type, recipe));
            Assert.AreEqual(LineOrderStatus.Done, cmd.Status, type);
            ProductionLine line;
            _lines.TryGet(cmd.LineKey, out line);
            return line;
        }

        private void Expand(ProductionLine line)
        {
            SetAmount(ItemKeys.Scrap, 500);
            SetAmount(ItemKeys.Brass, 200);
            Assert.AreEqual(LineOrderStatus.Done, Run(new ExpandLineCommand(line.Key)).Status);
        }

        [Test]
        public void CatalogDefinesExplosivesPlantAndOrdnanceChain()
        {
            GameCatalog catalog = _game.Context.Services.Get<GameCatalog>();
            LineDefinition plant = catalog.Lines.Require("line.explosives");
            Assert.AreEqual(RecipeStation.Explosives, plant.Station);
            Assert.AreEqual(0.004, plant.IncidentRate, 1e-12);
            Assert.AreEqual(45, plant.SafetyHoldSeconds, 1e-12);
            Assert.IsTrue(plant.HasHazard);
            Assert.IsFalse(catalog.Lines.Require("line.heavy").HasHazard);
            Assert.AreEqual("unl.lines.explosives", plant.RequiredUnlock);
            Assert.AreEqual(3, catalog.Lines.Require("line.pack").MaxInstances);
            Assert.AreEqual(4, catalog.Lines.Require("line.foundry").MaxInstances);
            Assert.AreEqual("unl.ordnance.mortar", catalog.Recipes.Require("rec.auto.mortar").RequiredUnlock);
            Assert.AreEqual(RecipeStation.Foundry, catalog.Recipes.Require("rec.auto.mortar.body").Station);
            Assert.AreEqual(1, LineDefinition.HazardFactor(0.3), 1e-12);
            Assert.AreEqual(1, LineDefinition.HazardFactor(0.6), 1e-12);
            Assert.AreEqual(1.75, LineDefinition.HazardFactor(0.8), 1e-12);
            Assert.AreEqual(2.5, LineDefinition.HazardFactor(1.0), 1e-12);
        }

        [Test]
        public void CatalogRejectsHazardWithoutSafetyHold()
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Lines));
            JsonArray entries = doc.GetArray("entries");
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].AsObject().GetString("id", string.Empty) == "line.explosives") entries[i].AsObject().Set("safetyHoldSeconds", 0);
            }

            src.Set(CatalogDocuments.Lines, JsonWriter.Write(doc));
            CatalogException ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            StringAssert.Contains("parada de seguridad", ex.Message);
        }

        [Test]
        public void PlantRequiresAuthorizationAndCastsTnt()
        {
            SetAmount(ItemKeys.Scrap, 500);
            SetAmount(ItemKeys.Brass, 200);
            SetAmount(ItemKeys.Chemicals, 200);
            Assert.AreEqual(LineOrderStatus.Locked, Run(new BuildLineCommand("line.explosives")).Status);

            Grant("unl.lines.explosives");
            RiskFactor(0);
            ProductionLine line = Build();
            Assert.AreEqual("rec.auto.tnt", line.Recipe.Id);
            Assert.AreEqual("EXP-1", line.Callsign);
            Assert.AreEqual(500 - 380, Amount(ItemKeys.Scrap), 1e-9);
            Assert.IsTrue(line.Running, "Carga el primer ciclo en el mismo minuto de la obra.");
            Assert.AreEqual(200 - 80 - 2.4, Amount(ItemKeys.Chemicals), 1e-9);
            SetAmount(ItemKeys.Chemicals, 100);
            SetAmount(ItemKeys.Powder, 10);
            Seconds(12);
            Assert.AreEqual(2, Amount(ItemKeys.Explosive), 1e-9, "2 kg de TNT por ciclo.");
            Assert.AreEqual(100 - 2.4, Amount(ItemKeys.Chemicals), 1e-9, "Segundo ciclo ya cargado.");
            Assert.AreEqual(10 - 0.4, Amount(ItemKeys.Powder), 1e-9);
        }

        [Test]
        public void AntiTankChainAssemblesRocketsAndAuthorizesMortar()
        {
            Grant("unl.lines.explosives", "unl.lines.pack");
            RiskFactor(0);
            SetAmount(ItemKeys.Explosive, 20);
            SetAmount(ItemKeys.Powder, 30);
            ProductionLine warheads = Build("rec.auto.warhead");
            ProductionLine motors = Build("rec.auto.rocket.motor");
            ProductionLine assembly = Build("rec.auto.at");
            Assert.AreEqual(LineStatus.Starved, assembly.Status);
            SetAmount(ItemKeys.Scrap, 500);
            SetAmount(ItemKeys.Brass, 200);
            Seconds(10);
            Assert.AreEqual(1, warheads.Produced, 1e-9);
            Assert.AreEqual(1, motors.Produced, 1e-9);
            Seconds(6.2);
            Assert.AreEqual(1, assembly.Produced, 1e-9, "Ojiva + motor → cohete AT.");
            Assert.AreEqual(1, _game.Context.Counters.Get(ProductionCounters.Ordnance), 1e-9);

            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            Assert.IsFalse(unlocks.IsUnlocked("unl.ordnance.mortar"));
            _game.Context.Counters.Add(ProductionCounters.Ordnance, 29);
            Seconds(2);
            Assert.IsTrue(unlocks.IsUnlocked("unl.ordnance.mortar"), "30 cohetes AT autorizan la carga de 81 mm.");

            SetAmount(ItemKeys.AmmoAT, 3);
            SetAmount(ItemKeys.EmptyCrate, 5);
            SetAmount(ItemKeys.Scrap, 500);
            SetAmount(ItemKeys.Brass, 200);
            ProductionLine pack = Build("rec.auto.pack.at", "line.pack");
            Seconds(6);
            Assert.GreaterOrEqual(Amount(ItemKeys.BoxAT), 1 - 1e-9, "Caja de 3 cohetes AT.");
            Assert.AreEqual("rec.auto.pack.at", pack.Recipe.Id);
        }

        [Test]
        public void MortarShellsNeedCastBodiesFromTheFoundry()
        {
            Grant("unl.lines.explosives", "unl.lines.foundry", "unl.ordnance.mortar");
            RiskFactor(0);
            ProductionLine bodies = Build("rec.auto.mortar.body", "line.foundry");
            Assert.AreEqual("rec.auto.mortar.body", bodies.Recipe.Id);
            ProductionLine shells = Build("rec.auto.mortar");
            SetAmount(ItemKeys.Explosive, 10);
            SetAmount(ItemKeys.Powder, 10);
            SetAmount(ItemKeys.Primer, 100);
            Assert.AreEqual(LineStatus.Starved, shells.Status);
            StringAssert.Contains("CUERPOS DE GRANADA", shells.Detail);
            SetAmount(ItemKeys.Scrap, 500);
            SetAmount(ItemKeys.Brass, 200);
            Seconds(120);
            Assert.Greater(bodies.Produced, 0, "La fundición cuela cuerpos de granada (en frío al 25 %).");
            Assert.Greater(shells.Produced, 0);
            Assert.AreEqual(shells.Produced, Amount(ItemKeys.AmmoMortar), 1e-9);
        }

        [Test]
        public void AccidentDestroysBatchMachineAndOpensSafetyHold()
        {
            Grant("unl.lines.explosives");
            RiskFactor(0);
            ProductionLine line = Build();
            Expand(line);
            Assert.AreEqual(2, line.Machines);
            SetAmount(ItemKeys.Chemicals, 100);
            SetAmount(ItemKeys.Powder, 10);
            Seconds(12);
            Assert.AreEqual(2, line.ActiveMachines, "El segundo ciclo carga las dos máquinas.");
            Assert.AreEqual(2, Amount(ItemKeys.Explosive), 1e-9);
            SetAmount(ItemKeys.Explosive, 0);
            RiskFactor(250);
            Seconds(0.2);
            Assert.AreEqual(1, line.IncidentRisk, 1e-12, "0,4 % × 250 = certeza.");
            Seconds(12);

            Assert.AreEqual(1, line.Incidents);
            Assert.AreEqual(4, line.Lost, 1e-9, "Lote de 2 máquinas × 2 kg perdido.");
            Assert.AreEqual(2, line.Produced, 1e-9);
            Assert.AreEqual(0, Amount(ItemKeys.Explosive), 1e-9);
            Assert.AreEqual(1, line.Machines, "Una máquina destruida.");
            Assert.AreEqual(LineStatus.SafetyHold, line.Status);
            Assert.AreEqual(1, _game.Context.Counters.Get(ProductionCounters.Incidents), 1e-9);
            Assert.AreEqual(1, _game.Context.Counters.Get(ProductionCounters.MachinesLost), 1e-9);
            LogEntry flash = _game.Log.FindLatestContaining("ACCIDENTE EN EXP-1 (FUSIÓN DE TNT): DEFLAGRACIÓN DURANTE EL CICLO. LOTE PERDIDO: 4 KG EXPLOSIVO. MÁQUINA DESTRUIDA, QUEDAN 1/4. PARADA DE SEGURIDAD 45 MIN");
            Assert.IsTrue(flash.IsValid, _game.Log.Latest.Message);
            Assert.AreEqual(Precedence.Flash, flash.Precedence);
            StringAssert.StartsWith("PARADA DE SEGURIDAD · INVESTIGACIÓN DE ACCIDENTE · ", LinesModel.StatusText(line));

            double chem = Amount(ItemKeys.Chemicals);
            RiskFactor(0);
            Seconds(30);
            Assert.AreEqual(LineStatus.SafetyHold, line.Status);
            Assert.AreEqual(chem, Amount(ItemKeys.Chemicals), 1e-9, "Sin cargas durante la investigación.");
            Seconds(16);
            Assert.IsTrue(_game.Log.FindLatestContaining("EXP-1: INVESTIGACIÓN DE ACCIDENTE CONCLUIDA").IsValid);
            Assert.IsTrue(line.IsProducing);
            Seconds(12);
            Assert.AreEqual(line.MachineCycles * 2, line.Produced + line.Lost + line.Spilled, 1e-9, "Entregado + perdido + merma = lote.");
        }

        [Test]
        public void SingleMachineAccidentKeepsTheMachine()
        {
            Grant("unl.lines.explosives");
            RiskFactor(250);
            ProductionLine line = Build();
            SetAmount(ItemKeys.Chemicals, 100);
            SetAmount(ItemKeys.Powder, 10);
            Seconds(12.2);
            Assert.AreEqual(1, line.Incidents);
            Assert.AreEqual(1, line.Machines);
            Assert.AreEqual(0, _game.Context.Counters.Get(ProductionCounters.MachinesLost), 1e-9);
            Assert.IsFalse(_game.Log.FindLatestContaining("MÁQUINA DESTRUIDA").IsValid);
        }

        [Test]
        public void SaturatedMagazineRaisesRiskAndSafetyProtocolLowersIt()
        {
            Grant("unl.lines.explosives");
            ProductionLine line = Build();
            RiskFactor(0.0001);
            Seconds(0.2);
            _game.Context.Modifiers.ClearSource("test.risk");
            Seconds(0.2);
            Assert.AreEqual(0.004, line.IncidentRisk, 1e-12);
            StringAssert.StartsWith("SEGURIDAD: RIESGO 0.40 % POR MÁQUINA Y CICLO · POLVORÍN ×1.0 · SIN ACCIDENTES", LinesModel.SafetyText(line));

            // Polvorín lleno de cajas y munición suelta: el riesgo crece hasta ×2,5.
            Stockpile b = _eco.Base;
            string[] keys = { ItemKeys.BoxMortar, ItemKeys.BoxAT, ItemKeys.Box9, ItemKeys.Box556, ItemKeys.Box762, ItemKeys.Box127, ItemKeys.AmmoMortar, ItemKeys.AmmoAT, ItemKeys.Ammo127 };
            foreach (string key in keys)
            {
                ItemId id = _eco.Catalog.Require(key);
                b.SetAmount(id, b.Get(id) + b.Free(id));
            }

            double fill = b.Layout.FacilityOf(_eco.Catalog.Require(ItemKeys.Explosive)).Fill;
            Assert.Greater(fill, 0.94);
            Seconds(0.2);
            Assert.AreEqual(LineDefinition.HazardFactor(fill), line.HazardFactor, 1e-9);
            Assert.Greater(line.HazardFactor, 2.2);
            Assert.AreEqual(0.004 * line.HazardFactor, line.IncidentRisk, 1e-12);

            foreach (string key in keys) SetAmount(key, 0);
            SetAmount(ItemKeys.Scrap, 500);
            SetAmount(ItemKeys.Brass, 200);
            SetAmount(ItemKeys.Chemicals, 200);
            PurchaseUpgradeCommand buy = Run(new PurchaseUpgradeCommand("upg.explosives.safety"));
            Assert.IsTrue(buy.Succeeded, buy.Status.ToString());
            Seconds(0.2);
            Assert.AreEqual(0.0032, line.IncidentRisk, 1e-12, "−20 % por nivel de protocolo.");
        }

        [Test]
        public void AccidentsAreDeterministicAndSurviveSaveLoad()
        {
            Grant("unl.lines.explosives");
            RiskFactor(25);
            ProductionLine line = Build();
            Expand(line);
            SetAmount(ItemKeys.Chemicals, 300);
            SetAmount(ItemKeys.Powder, 100);
            Seconds(200);
            Assert.Greater(line.Incidents, 0, "Riesgo del 10 % por máquina y ciclo.");
            SetAmount(ItemKeys.Chemicals, 300);
            SetAmount(ItemKeys.Powder, 100);
            RiskFactor(250);
            for (int i = 0; i < 2000 && line.Status != LineStatus.SafetyHold; i++) _game.Step(1);
            Assert.AreEqual(LineStatus.SafetyHold, line.Status, "Se guarda en plena investigación.");
            RiskFactor(25);
            Seconds(10);

            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                load.Game.Context.Modifiers.SetSource("test.risk", _game.Context.Modifiers.GetSource("test.risk"));
                ProductionLine restored = load.Game.Context.Services.Get<LineState>().Lines[0];
                Assert.AreEqual(line.SafetyRemaining, restored.SafetyRemaining, 1e-12);
                Assert.AreEqual(line.Incidents, restored.Incidents);
                Assert.AreEqual(line.Lost, restored.Lost, 1e-12);
                _game.Step(3000);
                load.Game.Step(3000);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "El flujo de accidentes se guarda con la partida.");
                Assert.AreEqual(line.Incidents, restored.Incidents);
                Assert.AreEqual(line.Lost, restored.Lost, 1e-12);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void ModelsShowSafetyAndCountHoldAsOutOfService()
        {
            Grant("unl.lines.explosives");
            RiskFactor(250);
            Build();
            SetAmount(ItemKeys.Chemicals, 100);
            SetAmount(ItemKeys.Powder, 10);
            Seconds(12.2);

            var model = new LinesModel();
            LinePanelTexts.Refresh(model, _game);
            LineCard card = model.Cards[0];
            StringAssert.StartsWith("SEGURIDAD: RIESGO 100.00 % POR MÁQUINA Y CICLO", card.SafetyLine);
            StringAssert.Contains("1 ACCIDENTE · PERDIDO 2", card.SafetyLine);
            StringAssert.EndsWith("ACCIDENTES 1", model.SummaryText);
            Assert.AreEqual(LineStatus.SafetyHold, card.Status);

            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(_game);
            StringAssert.Contains("1 FUERA DE SERVICIO", dashboard.LinesText);
        }
    }
}
