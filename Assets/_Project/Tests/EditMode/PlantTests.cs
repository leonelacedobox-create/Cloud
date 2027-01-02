using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Plants;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>Plantas de producción con niveles por horas-máquina y reformas en los hitos 10/25/50/100 (0.0.21).</summary>
    public sealed class PlantTests
    {
        private const string Press = "line.press";
        private const string PressPlant = "plant.press";

        private GameManager _game;
        private EconomyState _eco;
        private LineState _lines;
        private PlantState _plants;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _eco = _game.Context.Services.Get<EconomyState>();
            _lines = _game.Context.Services.Get<LineState>();
            _plants = _game.Context.Services.Get<PlantState>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private void SetAmount(string key, double amount) => _eco.Base.SetAmount(_eco.Catalog.Require(key), amount);

        private double Amount(string key) => _eco.Base.Get(_eco.Catalog.Require(key));

        private void Seconds(double seconds) => _game.Step((long)System.Math.Round(seconds * _tps));

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private PlantRecord PressRecord
        {
            get
            {
                PlantRecord record;
                Assert.IsTrue(_plants.TryGet(PressPlant, out record));
                return record;
            }
        }

        /// <summary>Material de prensa holgado y lo justo para pagar cualquier reforma de nivel 50 o inferior.</summary>
        private void Stock()
        {
            SetAmount(ItemKeys.Brass, 150);
            SetAmount(ItemKeys.Scrap, 500);
            SetAmount("cmp.primer", 20000);
            SetAmount(ItemKeys.Powder, 20);
            SetAmount(ItemKeys.SpareParts, 60);
        }

        private ProductionLine BuildPress()
        {
            _game.Context.Services.Get<UnlockState>().GrantSilently("unl.lines.press");
            Stock();
            BuildLineCommand cmd = Run(new BuildLineCommand(Press));
            Assert.AreEqual(LineOrderStatus.Done, cmd.Status);
            ProductionLine line;
            Assert.IsTrue(_lines.TryGet(cmd.LineKey, out line));
            return line;
        }

        private void SetLevel(int level) => _plants.SetHours(PressPlant, PressRecord.Definition.HoursForLevel(level) + 0.01);

        /// <summary>Ordena y deja concluir la reforma pendiente de la planta de prensado.</summary>
        private void Reform()
        {
            PlantMilestone m = PressRecord.PendingMilestone;
            Stock();
            PlantReformCommand cmd = Run(new PlantReformCommand(Press));
            Assert.AreEqual(ReformOrderStatus.Done, cmd.Status, m.Name);
            Seconds(m.Minutes + 1);
            Assert.AreEqual(m.Level, PressRecord.ReformedLevel);
        }

        [Test]
        public void CatalogDefinesOnePlantPerLineWithMilestonesAndReformTooling()
        {
            GameCatalog catalog = _game.Context.Services.Get<GameCatalog>();
            Assert.AreEqual(9, catalog.Plants.Count);
            StringAssert.Contains("9 PLANTAS, 2 SERVICIOS DE FLOTA", catalog.Summary());
            foreach (LineDefinition line in catalog.Lines)
            {
                Assert.IsNotNull(line.Plant, line.Id);
                Assert.AreSame(line, line.Plant.Line);
                CollectionAssert.AreEqual(PlantDefinition.MilestoneLevels, line.Plant.Milestones.Select(m => m.Level).ToArray(), line.Id);
                Assert.AreEqual(line.StatPrefix + ".power", line.PowerStat);
                foreach (PlantMilestone m in line.Plant.Milestones)
                {
                    Assert.IsFalse(m.Cost.IsEmpty);
                    Assert.IsTrue(m.Effects.Count > 0 || m.Recipes.Count > 0, m.Name);
                    Assert.IsTrue(m.Effects.All(e => e.Stat.StartsWith(line.StatPrefix + ".")), m.Name);
                }
            }

            RecipeDefinition lean = catalog.Recipes.Require("rec.auto.press.9mm.lean");
            Assert.AreSame(catalog.Plants.Require(PressPlant), lean.RequiredPlant);
            Assert.AreEqual(25, lean.RequiredPlantLevel);
            Assert.AreEqual(50, catalog.Recipes.Require("rec.auto.press.762.lean").RequiredPlantLevel);
            Assert.AreEqual("ind.recycling.speed", catalog.Recipes.Require("rec.auto.recondition.light").SpeedStat);
            ItemCatalog items = catalog.Items;
            double brassBase = catalog.Recipes.Require("rec.auto.press.9mm").Inputs.AmountOf(items.Require(ItemKeys.Brass));
            Assert.Less(lean.Inputs.AmountOf(items.Require(ItemKeys.Brass)), brassBase, "La baja merma ahorra latón.");
        }

        [Test]
        public void CatalogRejectsReformsOutsideTheirLineOrStation()
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Plants));
            JsonArray entries = doc.GetArray("entries");
            var press = (JsonObject)entries[0];
            var first = (JsonObject)press.GetArray("milestones")[0];
            first.GetArray("effects").Add(new JsonObject().Set("stat", "ind.foundry.speed").Set("kind", "Percent").Set("value", 0.5));
            var foundry = (JsonObject)((JsonObject)entries[2]).GetArray("milestones")[1];
            foundry.GetArray("recipes").Add("rec.auto.tnt.cast");
            var refinery = (JsonObject)((JsonObject)entries[3]).GetArray("milestones")[2];
            refinery.Set("level", 5);
            ((JsonObject)entries[1]).Set("line", "line.press");
            src.Set(CatalogDocuments.Plants, JsonWriter.Write(doc));
            var ex = Assert.Throws<CatalogException>(() => CatalogLoader.Load(src));
            StringAssert.Contains("ind.foundry.speed", ex.Message);
            StringAssert.Contains("rec.auto.tnt.cast", ex.Message);
            StringAssert.Contains("orden creciente", ex.Message);
            StringAssert.Contains("line.pack no tiene planta", ex.Message);
        }

        [Test]
        public void LevelCurveGrowsGeometricallyToLevelHundred()
        {
            PlantDefinition def = PressRecord.Definition;
            Assert.AreEqual(1, def.LevelFor(0));
            Assert.AreEqual(22.51, def.HoursForLevel(10), 0.01, "2 h el primer tramo, ×1.055 cada nivel.");
            Assert.AreEqual(95.2, def.HoursForLevel(25), 0.2);
            Assert.AreEqual(465.6, def.HoursForLevel(50), 1);
            Assert.AreEqual(7252.5, def.HoursForLevel(100), 1);
            for (int level = 2; level <= PlantDefinition.MaxLevel; level++)
            {
                Assert.Greater(def.HoursForLevel(level), def.HoursForLevel(level - 1));
                Assert.AreEqual(level, def.LevelFor(def.HoursForLevel(level)));
                Assert.AreEqual(level - 1, def.LevelFor(def.HoursForLevel(level) - 1e-3));
            }

            Assert.AreEqual(100, def.LevelFor(1e9));
        }

        [Test]
        public void CompletedCyclesAccrueMachineHoursAndAnnounceTheMilestoneOnce()
        {
            ProductionLine line = BuildPress();
            _plants.SetHours(PressPlant, PressRecord.Definition.HoursForLevel(10) - 0.05);
            Assert.AreEqual(9, PressRecord.Level);
            double before = PressRecord.Hours;
            long cycles = line.MachineCycles;
            Seconds(7);
            Assert.AreEqual(cycles + 1, line.MachineCycles);
            Assert.AreEqual(before + 0.1, PressRecord.Hours, 1e-9, "Un ciclo de una máquina de 6 min suma 0.1 h-máquina.");
            Assert.AreEqual(10, PressRecord.Level);
            Assert.IsTrue(PressRecord.ReformAvailable);
            Assert.IsTrue(_game.Log.FindLatestContaining("PLANTA DE PRENSADO ALCANZA NIVEL 10").IsValid);
            StringAssert.Contains("REFORMA DISPONIBLE: MATRICES DE CARBURO", _game.Log.FindLatestContaining("ALCANZA NIVEL 10").Message);
            Assert.AreEqual(1, _game.Context.Counters.Get(ProductionCounters.PlantMilestones));
            Stock();
            Seconds(30);
            Assert.AreEqual(1, _game.Context.Counters.Get(ProductionCounters.PlantMilestones), "Cada hito se anuncia una sola vez.");
        }

        [Test]
        public void ReformIsDeniedBelowItsLevelWithoutResourcesOrWhileInProgress()
        {
            _game.Context.Services.Get<UnlockState>().GrantSilently("unl.lines.press");
            Assert.AreEqual(ReformOrderStatus.NotReached, Run(new PlantReformCommand(Press)).Status);
            StringAssert.Contains("REQUIERE NIVEL 10", _game.Log.FindLatestContaining("REFORMA DENEGADA").Message);
            SetLevel(10);
            SetAmount(ItemKeys.Scrap, 100);
            Assert.AreEqual(ReformOrderStatus.InsufficientResources, Run(new PlantReformCommand(PressPlant)).Status);
            StringAssert.Contains("FALTAN", _game.Log.FindLatestContaining("OBRA DENEGADA: REFORMA MATRICES DE CARBURO").Message);
            Assert.AreEqual(100, Amount(ItemKeys.Scrap), 1e-9, "Sin pago parcial.");
            Stock();
            Assert.AreEqual(ReformOrderStatus.Done, Run(new PlantReformCommand(PressPlant)).Status);
            Assert.AreEqual(500 - 120, Amount(ItemKeys.Scrap), 1e-9);
            Assert.AreEqual(60 - 3, Amount(ItemKeys.SpareParts), 1e-9);
            Assert.AreEqual(ReformOrderStatus.InProgress, Run(new PlantReformCommand(PressPlant)).Status);
            Seconds(31);
            Assert.AreEqual(ReformOrderStatus.NotReached, Run(new PlantReformCommand(PressPlant)).Status, "La de nivel 25 espera su nivel.");
            Assert.AreEqual(ReformOrderStatus.Invalid, Run(new PlantReformCommand("plant.inexistente")).Status);
        }

        [Test]
        public void ReformStopsThePlantLinesFreezesTheCycleAndAppliesItsEffects()
        {
            ProductionLine line = BuildPress();
            SetLevel(10);
            Seconds(3);
            Assert.AreEqual(LineStatus.Running, line.Status);
            Assert.AreEqual(1, line.SpeedFactor, 1e-9);
            Stock();
            Run(new PlantReformCommand(Press));
            _game.Step(1);
            Assert.AreEqual(LineStatus.Refit, line.Status);
            Assert.IsTrue(line.Refitting);
            Assert.AreEqual(0, line.LoadKw, 1e-12, "Sin demanda eléctrica durante la reforma.");
            double frozen = line.ProgressSeconds;
            long cycles = line.CyclesCompleted;
            Seconds(20);
            Assert.AreEqual(frozen, line.ProgressSeconds, 1e-12, "El ciclo cargado queda congelado.");
            Assert.AreEqual(cycles, line.CyclesCompleted);
            Seconds(11);
            Assert.IsFalse(PressRecord.InReform);
            Assert.AreEqual(LineStatus.Running, line.Status);
            Assert.AreEqual(1.15, line.SpeedFactor, 1e-9, "MATRICES DE CARBURO: cadencia de prensa +15%.");
            Assert.AreEqual(1.15, _game.Context.Modifiers.Factor("ind.press.speed"), 1e-9);
            Assert.IsTrue(_game.Log.FindLatestContaining("REFORMA MATRICES DE CARBURO CONCLUIDA").IsValid);
            Assert.AreEqual(1, _game.Context.Counters.Get(ProductionCounters.PlantReforms));
            Stock();
            Seconds(12);
            Assert.Greater(line.CyclesCompleted, cycles);
        }

        [Test]
        public void ReformsAuthorizeAlternateToolingThenMachinePlacesAndLowerPower()
        {
            ProductionLine line = BuildPress();
            SetLevel(50);
            Reform();
            RetoolLineCommand denied = Run(new RetoolLineCommand(line.Key, "rec.auto.press.9mm.lean"));
            Assert.AreEqual(LineOrderStatus.Locked, denied.Status);
            StringAssert.Contains("PENDIENTE DE REFORMA ALIMENTADOR DE DOBLE CARRIL", _game.Log.FindLatestContaining("CAMBIO DE UTILLAJE DENEGADO").Message);
            Reform();
            Assert.IsTrue(_plants.IsAvailable(_lines.Recipes.Require("rec.auto.press.556.lean")));
            Assert.AreEqual(LineOrderStatus.Done, Run(new RetoolLineCommand(line.Key, "rec.auto.press.9mm.lean")).Status);
            Assert.AreEqual(8, line.MaxMachines);
            Reform();
            _game.Step(1);
            Assert.AreEqual(10, line.MaxMachines, "SEGUNDA BANCADA: dos plazas de máquina más.");
            Assert.AreEqual(0.85, line.PowerFactor, 1e-9);
            Assert.AreEqual(6 * 0.85, line.KwPerMachine, 1e-9);
            Assert.AreEqual(100, PressRecord.PendingMilestone.Level);
            Assert.AreEqual(ReformOrderStatus.NotReached, PlantReformCommand.Check(_game.Context, Press, false));
        }

        [Test]
        public void PlantWearStatScalesWearPerCycle()
        {
            ProductionLine line = BuildPress();
            Seconds(7);
            double perCycle = line.Wear / line.CyclesCompleted;
            _game.Context.Modifiers.SetSource("test.plant.wear", new[] { new StatModifier("ind.press.wear", ModifierKind.Multiply, 0.5) });
            double wear = line.Wear;
            long cycles = line.CyclesCompleted;
            Stock();
            Seconds(12);
            Assert.AreEqual(perCycle * 0.5, (line.Wear - wear) / (line.CyclesCompleted - cycles), 1e-9);
        }

        [Test]
        public void PlantStateSurvivesSaveAndLoadInTheMiddleOfAReform()
        {
            BuildPress();
            SetLevel(25);
            Reform();
            Stock();
            Run(new PlantReformCommand(Press));
            Seconds(20);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                PlantRecord restored;
                Assert.IsTrue(load.Game.Context.Services.Get<PlantState>().TryGet(Press, out restored));
                Assert.AreEqual(PressRecord.Hours, restored.Hours, 1e-12);
                Assert.AreEqual(25, restored.Level);
                Assert.AreEqual(10, restored.ReformedLevel);
                Assert.AreEqual(25, restored.Reforming.Level);
                Assert.AreEqual(PressRecord.ReformRemaining, restored.ReformRemaining, 1e-9);
                Assert.AreEqual(1.15, load.Game.Context.Modifiers.Factor("ind.press.speed"), 1e-9, "Las reformas concluidas se reaplican al cargar.");
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Seconds(60);
                load.Game.Step(60 * _tps);
                Assert.AreEqual(25, restored.ReformedLevel);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "La reforma concluye igual en las dos partidas.");
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void AReformShortOfMaterialNamesEachMissingItem()
        {
            // Antes de la 0.0.96 la clave de lo que falta contaba como una unidad una falta de hasta 1e-9, que el texto no
            // escribe: cuando después faltaba un kilo de verdad la clave no cambiaba y el texto seguía sin nombrar el latón.
            var model = new PlantsModel();
            BuildPress();
            SetLevel(10);
            Stock();
            SetAmount(ItemKeys.SpareParts, 0);
            PlantMilestone m = PressRecord.PendingMilestone;
            double brass = 0;
            for (int i = 0; i < m.Cost.Count; i++)
            {
                if (m.Cost[i].Item == _eco.Catalog.Require(ItemKeys.Brass)) brass = m.Cost[i].Amount;
            }

            Assert.Greater(brass, 1, "La reforma pide latón.");
            double[] steps = { brass + 5, brass - 5e-10, brass - 0.4, brass - 0.6, brass - 1.2, brass, brass - 2e-10, brass - 3 };
            foreach (double amount in steps)
            {
                SetAmount(ItemKeys.Brass, amount);
                model.Refresh(_game);
                var fresh = new PlantsModel();
                fresh.Refresh(_game);
                string what = "latón " + amount.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + ": ";
                StringAssert.StartsWith("RECURSOS INSUFICIENTES · FALTAN ", fresh.Cards[0].ReformStatus, what);
                Assert.AreEqual(fresh.Cards[0].ReformStatus, model.Cards[0].ReformStatus, what);
            }

            StringAssert.Contains("LATÓN", model.Cards[0].ReformStatus, "Al final falta latón y lo nombra.");
        }

        private static readonly string[] Cultures = { "", "de-CH", "ar-SA", "fa-IR" };

        private static long SizeOf(string text) => (22 + 2 * text.Length + 7) / 8 * 8;

        /// <summary>Lo que asigna un refresco si solo crea las cadenas de los textos de la tarjeta y del resumen que cambian.</summary>
        private static long NewStrings(PlantsModel model, PlantCard card, string level, string progress, string status, string summary)
        {
            long bytes = 0;
            if (!ReferenceEquals(level, card.LevelText)) bytes += SizeOf(card.LevelText);
            if (!ReferenceEquals(progress, card.ProgressText)) bytes += SizeOf(card.ProgressText);
            if (!ReferenceEquals(status, card.ReformStatus)) bytes += SizeOf(card.ReformStatus);
            if (!ReferenceEquals(summary, model.SummaryText)) bytes += SizeOf(model.SummaryText);
            return bytes;
        }

        /// <summary>
        /// El aviso de las horas que faltan para el hito (0.0.96: compuesto en el búfer) dice lo que decía la concatenación en
        /// cada tramo (décimas, centenas y miles) y en cada cultura; conserva su cadena si la hora cambia y el texto no, y un
        /// refresco en que solo avanzan las horas no asigna más que las cadenas de los textos que cambian. Antes asignaba
        /// además el número de horas y la lista de la concatenación cada vez que faltaba una hora menos.
        /// </summary>
        [Test]
        public void TheHoursToTheMilestoneReadAsTheyAlwaysDidWithoutAllocatingTheirPieces()
        {
            BuildPress();
            PlantDefinition def = PressRecord.Definition;
            var model = new PlantsModel();
            double[] lefts =
            {
                1299.9, 1299.2, 1298.6, 1297.1, 1244.9, 1243.2, 1236.7, 1235.2, 1234.5, 1051.9, 1050.5, 1049.5, 1048.2, 1000.4,
                1000, 999.9, 999.2, 512.4, 100.8, 100.2, 100, 99.96, 99.04, 64.5, 23, 22.99, 7.55, 7.45, 1.0001, 1, 0.95, 0.3, 0.01,
            };
            var bands = new System.Collections.Generic.HashSet<int>();
            int compared = 0, kept = 0;
            long bytes = 0, expected = 0;
            System.Globalization.CultureInfo culture = System.Threading.Thread.CurrentThread.CurrentCulture;
            try
            {
                foreach (int reformed in new[] { 0, 10, 25, 50 })
                {
                    if (reformed > 0)
                    {
                        SetLevel(reformed);
                        Reform();
                    }

                    PlantMilestone m = PressRecord.PendingMilestone;
                    double target = def.HoursForLevel(m.Level), start = reformed > 0 ? def.HoursForLevel(reformed) + 0.01 : 0;
                    model.Refresh(_game); // la reforma nueva compone su título y su coste: no se mide
                    string previous = null, previousText = null;
                    double previousLeft = -1;
                    foreach (double left in lefts)
                    {
                        if (target - left < start) continue;
                        _plants.SetHours(PressPlant, target - left);
                        foreach (string name in Cultures)
                        {
                            System.Threading.Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo(name);
                            PlantCard card = model.Cards[0];
                            string level = card.LevelText, progress = card.ProgressText, status = card.ReformStatus, summary = model.SummaryText;
                            long before = System.GC.GetAllocatedBytesForCurrentThread();
                            model.Refresh(_game);
                            bytes += System.GC.GetAllocatedBytesForCurrentThread() - before;
                            expected += NewStrings(model, card, level, progress, status, summary);

                            double missing = System.Math.Ceiling(System.Math.Max(0, target - PressRecord.Hours));
                            string old = "REQUIERE NIVEL " + m.Level.ToString(System.Globalization.CultureInfo.InvariantCulture) + " · FALTAN "
                                + PlantsModel.Hours(missing) + " H-MÁQUINA";
                            string what = "hito " + m.Level + ", faltan " + left.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + " H, cultura «" + name + "»";
                            Assert.AreEqual(PressPlant, card.PlantId, what);
                            Assert.AreEqual(old, card.ReformStatus, what);
                            var fresh = new PlantsModel();
                            fresh.Refresh(_game);
                            Assert.AreEqual(old, fresh.Cards[0].ReformStatus, what);
                            compared++;
                            bands.Add(missing < 100 ? 0 : missing < 1000 ? 1 : 2);
                            if (previous != null && missing != previousLeft && old == previousText)
                            {
                                Assert.AreSame(previous, card.ReformStatus, what + ": la hora cambia y el texto no");
                                kept++;
                            }

                            previous = card.ReformStatus;
                            previousText = old;
                            previousLeft = missing;
                        }
                    }
                }
            }
            finally
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = culture;
            }

            Assert.AreEqual(3, bands.Count, "Décimas, centenas y miles.");
            Assert.Greater(compared, 3 * Cultures.Length * 6, "Comparados en las cuatro reformas.");
            Assert.Greater(kept, 6, "Hay horas distintas que se escriben igual.");
            Assert.LessOrEqual(bytes, expected, "Solo las cadenas de los textos que cambian.");
        }

        /// <summary>
        /// Lo que falta para la reforma (0.0.96: compuesto sin crear el lote de lo que falta) dice lo que decía el lote en
        /// cada mezcla de faltas (ninguna, una o varias, de menos de una unidad, de una, de varias, por debajo del margen) y en
        /// cada cultura, y un refresco no asigna más que las cadenas de los textos que cambian.
        /// </summary>
        [Test]
        public void TheMissingMaterialReadsAsTheBundleOfWhatIsMissingWithoutBuildingIt()
        {
            BuildPress();
            SetLevel(10);
            Stock();
            var model = new PlantsModel();
            model.Refresh(_game);
            PlantMilestone m = PressRecord.PendingMilestone;
            ItemBundle cost = m.Cost;
            Assert.Greater(cost.Count, 1, "La reforma pide varios artículos.");
            double[] gaps = { -5, 0, 5e-10, 2e-9, 0.4, 0.6, 1, 1.2, 3, 17.5 };
            int compared = 0, several = 0, single = 0;
            long bytes = 0, expected = 0;
            System.Globalization.CultureInfo culture = System.Threading.Thread.CurrentThread.CurrentCulture;
            try
            {
                for (int round = 0; round < 40; round++)
                {
                    for (int i = 0; i < cost.Count; i++)
                    {
                        double gap = System.Math.Min(cost[i].Amount, gaps[(round * (i + 3) + i * 5 + round / gaps.Length) % gaps.Length]);
                        _eco.Base.SetAmount(cost[i].Item, cost[i].Amount - gap);
                    }

                    foreach (string name in Cultures)
                    {
                        System.Threading.Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo(name);
                        PlantCard card = model.Cards[0];
                        string level = card.LevelText, progress = card.ProgressText, status = card.ReformStatus, summary = model.SummaryText;
                        long before = System.GC.GetAllocatedBytesForCurrentThread();
                        model.Refresh(_game);
                        bytes += System.GC.GetAllocatedBytesForCurrentThread() - before;
                        expected += NewStrings(model, card, level, progress, status, summary);
                        if (!card.ReformStatus.StartsWith("RECURSOS INSUFICIENTES", System.StringComparison.Ordinal)) continue;

                        // El texto de antes: el lote de lo que falta, en unidades enteras, descrito.
                        var list = new System.Collections.Generic.List<ItemAmount>();
                        for (int i = 0; i < cost.Count; i++)
                        {
                            double missing = cost[i].Amount - _eco.Base.Get(cost[i].Item);
                            if (missing > 1e-9) list.Add(new ItemAmount(cost[i].Item, System.Math.Ceiling(missing)));
                        }

                        string old = "RECURSOS INSUFICIENTES · FALTAN " + new ItemBundle(list).Describe(_eco.Catalog);
                        string what = "ronda " + round + ", cultura «" + name + "»";
                        Assert.AreEqual(old, card.ReformStatus, what);
                        var fresh = new PlantsModel();
                        fresh.Refresh(_game);
                        Assert.AreEqual(old, fresh.Cards[0].ReformStatus, what);
                        compared++;
                        if (list.Count > 1) several++;
                        else if (list.Count == 1) single++;
                    }
                }
            }
            finally
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = culture;
            }

            Assert.Greater(several, 8, "Faltan varios.");
            Assert.Greater(single, 8, "Falta uno.");
            Assert.Greater(compared, 60);
            Assert.LessOrEqual(bytes, expected, "Solo las cadenas de los textos que cambian.");
        }

        [Test]
        public void HoursChangeTheStateHash()
        {
            BuildPress();
            ulong before = _game.ComputeStateHash();
            _plants.SetHours(PressPlant, 3);
            Assert.AreNotEqual(before, _game.ComputeStateHash());
        }

        [Test]
        public void PlantsModelShowsLevelTrackReformCardAndDashboardAlert()
        {
            var model = new PlantsModel();
            model.Refresh(_game);
            Assert.IsFalse(model.Visible, "Sin tipos de línea autorizados no hay plantas que mostrar.");
            ProductionLine line = BuildPress();
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            PlantCard card = model.Cards[0];
            Assert.AreEqual("PRN", card.Code);
            Assert.AreEqual("PLANTA DE PRENSADO", card.Title);
            Assert.AreEqual("NIVEL 1", card.LevelText);
            Assert.AreEqual(4, card.Marks.Count);
            Assert.IsTrue(card.Marks.All(m => m.Mark == MilestoneMark.Pending));
            Assert.AreEqual("REFORMA NV 10 · MATRICES DE CARBURO", card.ReformTitle);
            Assert.AreEqual("CADENCIA DE PRENSA +15 %", card.ReformEffects);
            StringAssert.StartsWith("REQUIERE NIVEL 10 · FALTAN 23.0 H-MÁQUINA", card.ReformStatus);
            StringAssert.Contains("30 MIN CON LAS LÍNEAS PRN PARADAS", card.ReformCost);
            Assert.AreEqual("SIN REFORMAS", card.AppliedText);
            StringAssert.Contains("1 LÍNEA, 1 MÁQUINA", card.ProgressText);
            StringAssert.Contains(" H-MÁQUINA AL NIVEL 2 · TOTAL ", card.ProgressText, "El avance cuenta hacia el nivel siguiente.");
            Assert.IsFalse(card.CanReform);

            SetLevel(10);
            model.Refresh(_game);
            StringAssert.Contains(" H-MÁQUINA AL NIVEL 11 · TOTAL ", model.Cards[0].ProgressText);
            Assert.AreEqual("NIVEL 10", card.LevelText);
            Assert.AreEqual(MilestoneMark.Reached, card.Marks[0].Mark);
            Assert.IsTrue(card.ReformDue);
            Assert.IsTrue(card.CanReform);
            StringAssert.StartsWith("DISPONIBLE", card.ReformStatus);
            StringAssert.Contains("REFORMAS DISPONIBLES 1", model.SummaryText);
            var lines = new LinesModel();
            LinePanelTexts.Refresh(lines, _game);
            Assert.AreEqual("PLANTA NV 10 · REFORMA DISPONIBLE", lines.Cards[0].PlantText);
            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(_game);
            Assert.IsTrue(dashboard.PlantsAlert);
            StringAssert.StartsWith("PLANTAS 1 · NIVEL MEDIO 10", dashboard.PlantsText);

            SetAmount(ItemKeys.SpareParts, 0);
            model.Refresh(_game);
            Assert.IsFalse(card.CanReform);
            StringAssert.StartsWith("RECURSOS INSUFICIENTES · FALTAN 3", card.ReformStatus);

            Stock();
            PlantsModel.Reform(_game, card.PlantId);
            Seconds(10);
            model.Refresh(_game);
            LinePanelTexts.Refresh(lines, _game);
            Assert.IsTrue(card.InReform);
            Assert.AreEqual(MilestoneMark.Reforming, card.Marks[0].Mark);
            StringAssert.StartsWith("EN CURSO ", card.ReformStatus);
            StringAssert.StartsWith("EN REFORMA · MATRICES DE CARBURO", lines.Cards[0].StatusText);
            Assert.AreEqual(LineStatus.Refit, line.Status);

            Seconds(25);
            model.Refresh(_game);
            Assert.AreEqual(MilestoneMark.Done, card.Marks[0].Mark);
            Assert.AreEqual("VIGENTE: CADENCIA DE PRENSA +15 %", card.AppliedText);
            Assert.AreEqual("REFORMA NV 25 · ALIMENTADOR DE DOBLE CARRIL", card.ReformTitle);
            Assert.AreEqual("UTILLAJE 9MM BM, 5.56 BM", card.ReformEffects);
            Assert.IsFalse(card.ReformDue);
        }

        [Test]
        public void TheDashboardComposesItsPlantsLineFromTheStateAsThePanelSaysIt()
        {
            // El cuadro de mando compone su línea desde el estado (0.0.96), sin refrescar un panel de plantas entero: dice lo que diría
            // un panel recién creado, con las mismas plantas a la vista, conserva la cadena que dice lo mismo y solo asigna la nueva.
            var t = new Core.Text.TextComposer();
            var dashboard = new ProductionDashboardModel();
            var seen = new System.Collections.Generic.HashSet<string>();
            string line = string.Empty;
            int kept = 0, composed = 0, alerts = 0;
            Assert.AreEqual(0, PlantsModel.AddDashboardText(t.Begin(), null).Length);
            Assert.IsFalse(PlantsModel.DashboardAlert(null));

            void Check(string what)
            {
                // Un ciclo de por medio: la puerta del cuadro de mando no recompone lo que cambia fuera de un ciclo.
                _game.Step(1);
                var panel = new PlantsModel();
                panel.Refresh(_game);
                string expected = panel.Visible ? panel.SummaryText : string.Empty;
                long before = System.GC.GetAllocatedBytesForCurrentThread();
                string now = PlantsModel.AddDashboardText(t.Begin(), _game).Text(line);
                bool alert = PlantsModel.DashboardAlert(_game);
                long bytes = System.GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.AreEqual(expected, now, what);
                Assert.AreEqual(panel.DueCount > 0, alert, what + ": la alerta");
                if (ReferenceEquals(now, line))
                {
                    Assert.AreEqual(0, bytes, what + ": sin cambios no asigna");
                    kept++;
                }
                else
                {
                    Assert.LessOrEqual(bytes, System.Math.Max(24, SizeOf(now)), what + ": solo la cadena nueva");
                    composed++;
                }

                line = now;
                string shown = dashboard.PlantsText;
                dashboard.Refresh(_game);
                Assert.AreEqual(expected, dashboard.PlantsText, what + ": el cuadro de mando");
                Assert.AreEqual(alert, dashboard.PlantsAlert, what + ": la alerta del cuadro de mando");
                if (shown == expected) Assert.AreSame(shown, dashboard.PlantsText, what + ": conserva la cadena");
                if (alert) alerts++;
                seen.Add(expected);
            }

            Check("Sin tipos de línea autorizados");
            Assert.AreEqual(string.Empty, line);
            _game.Context.Services.Get<UnlockState>().GrantSilently("unl.lines.press");
            Check("Prensa autorizada sin líneas");
            Check("Otra vez sin cambios");
            BuildPress();
            Check("Con una prensa");
            Seconds(120);
            Check("Con horas de prensa");
            SetLevel(10);
            Check("Hito de nivel 10 alcanzado");
            Stock();
            Assert.AreEqual(ReformOrderStatus.Done, Run(new PlantReformCommand(Press)).Status);
            Check("En reforma");
            Seconds(10);
            Check("En reforma, más tarde");
            Seconds(25);
            Check("Reforma concluida");
            SetLevel(27);
            Check("Nivel 27, con la reforma de 25 pendiente");
            Reform();
            Check("Dos reformas concluidas en la misma planta");
            _plants.SetHours("plant.foundry", 0.5);
            Check("Una fundición sin autorizar con horas");
            _plants.SetHours("plant.foundry", PressRecord.Definition.HoursForLevel(1));
            Check("La fundición sin horas ni autorización");
            _game.Context.Services.Get<UnlockState>().GrantSilently("unl.lines.foundry");
            Check("La fundición autorizada");
            _plants.SetHours("plant.foundry", 2000);
            Check("La fundición con horas de sobra");
            Check("Y sin cambios");

            Assert.Greater(kept, 2);
            Assert.Greater(composed, 8);
            Assert.Greater(alerts, 2);
            Assert.Greater(seen.Count, 8, string.Join(" | ", seen));
        }

        [Test]
        public void ACardThatGoesOverToAnotherPlantNamesItsMilestones()
        {
            // Antes de la 0.0.96, cada hito guardaba su nombre mientras no cambiara el nivel: si al autorizar una línea
            // anterior la tarjeta pasaba a otra planta con los mismos niveles de hito, seguía con los nombres de la otra.
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            PlantRecord first = _plants.Plants[0];
            PlantRecord later = _plants.Plants.Skip(1).First(p => p.Definition.Milestones.Select(m => m.Level).SequenceEqual(first.Definition.Milestones.Select(m => m.Level)));
            Assert.IsNotNull(first.Line.RequiredUnlock);
            Assert.IsNotNull(later.Line.RequiredUnlock);
            Assert.AreNotEqual(first.Definition.Milestones[0].Name, later.Definition.Milestones[0].Name, "Hitos de mismo nivel y distinto nombre.");
            var model = new PlantsModel();
            unlocks.GrantSilently(later.Line.RequiredUnlock);
            model.Refresh(_game);
            Assert.AreEqual(1, model.Cards.Count);
            Assert.AreEqual(later.Definition.Id, model.Cards[0].PlantId);
            CollectionAssert.AreEqual(later.Definition.Milestones.Select(m => m.Name).ToList(), model.Cards[0].Marks.Select(m => m.Name).ToList());

            unlocks.GrantSilently(first.Line.RequiredUnlock);
            model.Refresh(_game);
            Assert.AreEqual(2, model.Cards.Count);
            Assert.AreEqual(first.Definition.Id, model.Cards[0].PlantId, "La primera tarjeta pasa a la planta autorizada ahora.");
            CollectionAssert.AreEqual(first.Definition.Milestones.Select(m => m.Name).ToList(), model.Cards[0].Marks.Select(m => m.Name).ToList(), "Con los nombres de sus hitos.");
            CollectionAssert.AreEqual(later.Definition.Milestones.Select(m => m.Name).ToList(), model.Cards[1].Marks.Select(m => m.Name).ToList());
            var fresh = new PlantsModel();
            fresh.Refresh(_game);
            PanelTexts.AreEqual(PanelTexts.Of(fresh), PanelTexts.Of(model), "plantas tras autorizar una línea anterior");
        }

        [Test]
        public void TheProgressReadsTheHoursAsTheyAreWritten()
        {
            // Antes de la 0.0.96 el progreso se recomponía al cambiar las décimas enteras de horas, pero el texto las redondea:
            // de 0,75 a 0,8 la tarjeta seguía diciendo 0.7 mientras una recién creada decía 0.8.
            BuildPress();
            var model = new PlantsModel();
            foreach (double h in new[] { 0.74, 0.76, 0.79, 0.81, 0.849, 0.851, 1.949, 1.951, 2.04, 2.06, 99.94, 99.96, 100.4, 100.6, 101.2 })
            {
                _plants.SetHours(PressPlant, h);
                model.Refresh(_game);
                var fresh = new PlantsModel();
                fresh.Refresh(_game);
                PanelTexts.AreEqual(PanelTexts.Of(fresh), PanelTexts.Of(model), "plantas con " + h.ToString(System.Globalization.CultureInfo.InvariantCulture) + " H");
                if (h == 0.76) StringAssert.Contains("TOTAL 0.8 H", model.Cards.First(c => c.PlantId == PressPlant).ProgressText);
            }
        }

        [Test]
        public void AReformInProgressReadsItsPercentEveryTenth()
        {
            // Antes de la 0.0.96 el estado de la reforma en curso solo se recomponía al cambiar el minuto que falta, y el
            // porcentaje avanza varias veces por minuto: la tarjeta decía «EN CURSO 0 %» mientras una nueva decía 3 %.
            BuildPress();
            SetLevel(10);
            Stock();
            Assert.AreEqual(ReformOrderStatus.Done, Run(new PlantReformCommand(Press)).Status);
            var model = new PlantsModel();
            var percents = new System.Collections.Generic.HashSet<string>();
            for (int i = 0; i < 40; i++)
            {
                _game.Step(1);
                model.Refresh(_game);
                var fresh = new PlantsModel();
                fresh.Refresh(_game);
                PanelTexts.AreEqual(PanelTexts.Of(fresh), PanelTexts.Of(model), "reforma, ciclo " + i);
                PlantCard card = model.Cards.First(c => c.PlantId == PressPlant);
                StringAssert.StartsWith("EN CURSO ", card.ReformStatus);
                percents.Add(card.ReformStatus);
            }

            Assert.Greater(percents.Count, 4, "El porcentaje avanza más de una vez por minuto.");
        }

        [Test]
        public void EffectsReadAsNetChangesInCommandLanguage()
        {
            Assert.AreEqual("CONSUMO ELÉCTRICO DE PRENSA −15 %", StatLabels.DescribeEffect(new StatModifier("ind.press.power", ModifierKind.Multiply, 0.85)));
            Assert.AreEqual("PLAZAS DE MÁQUINA DE PRENSA +2", StatLabels.DescribeEffect(new StatModifier("ind.press.machines", ModifierKind.Add, 2)));
            Assert.AreEqual("RECHAZO EN BANCO DE CALIBRE PESADO −30 %", StatLabels.DescribeEffect(new StatModifier("ind.heavy.reject", ModifierKind.Multiply, 0.7)));
            Assert.AreEqual("RENDIMIENTO DE RECALIBRADO +5 %", StatLabels.DescribeEffect(new StatModifier("ind.recycling.yield", ModifierKind.Percent, 0.05)));
            Assert.AreEqual("CADENCIA DE RECICLAJE +15 %", StatLabels.DescribeEffect(new StatModifier("ind.recycling.speed", ModifierKind.Percent, 0.15)));
        }

        /// <summary>
        /// Los nombres de las estadísticas de línea (0.0.96: de una tabla compuesta una vez) dicen lo mismo que la
        /// concatenación de siempre para cada familia y cada clase, son siempre la misma cadena y no asignan memoria; lo que
        /// no es una estadística de línea sigue cayendo en su nombre en mayúsculas.
        /// </summary>
        [Test]
        public void LineStatNamesSayWhatTheyAlwaysSaidWithoutAllocating()
        {
            string[] families = { "press", "pack", "foundry", "refinery", "diesel", "workshop", "heavy", "explosives", "recycling" };
            string[] familyNames = { "PRENSA", "EMPAQUETADO", "FUNDICIÓN", "REFINERÍA", "DIÉSEL", "TALLER", "CALIBRE PESADO", "EXPLOSIVOS", "RECICLAJE" };
            string[] kinds = { "speed", "yield", "power", "wear", "machines", "reject", "risk" };
            string[] kindNames = { "CADENCIA DE ", "RENDIMIENTO DE ", "CONSUMO ELÉCTRICO DE ", "DESGASTE DE ", "PLAZAS DE MÁQUINA DE ", "RECHAZO EN BANCO DE ", "RIESGO DE ACCIDENTE DE " };
            var stats = new System.Collections.Generic.List<string>();
            int table = 0;
            for (int f = 0; f < families.Length; f++)
            {
                for (int k = 0; k < kinds.Length; k++)
                {
                    string stat = "ind." + families[f] + "." + kinds[k];
                    string name = StatLabels.NameOf(stat);
                    stats.Add(stat);
                    Assert.AreSame(name, StatLabels.NameOf(stat), stat);

                    // Algunas tienen nombre propio en el catálogo de rótulos (el rendimiento del reciclaje es el del recalibrado).
                    if (name != kindNames[k] + familyNames[f]) continue;
                    table++;
                }
            }

            Assert.Greater(table, 55);
            Assert.AreEqual("RENDIMIENTO DE RECALIBRADO", StatLabels.NameOf("ind.recycling.yield"));
            foreach (string other in new[] { "ind.heavy.reject.x", "ind.heavy", "ind.heavy.", "ind..speed", "ind.unknown.speed", "ind.press.speedy", "ind.pres.speed", "ind.press.Speed", "xind.press.speed", "IND.PRESS.SPEED" })
            {
                Assert.AreEqual(other.ToUpperInvariant(), StatLabels.NameOf(other), other);
            }

            for (int round = 0; round < 200; round++)
            {
                foreach (string stat in stats) StatLabels.NameOf(stat);
            }

            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int round = 0; round < 20; round++)
            {
                foreach (string stat in stats) StatLabels.NameOf(stat);
            }

            long bytes = System.GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0, bytes, "Los nombres de línea no crean cadenas.");
        }
    }
}
