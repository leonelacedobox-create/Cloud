using System.Collections.Generic;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Numerics;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Planning;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    public sealed class LineTests
    {
        private const string PressType = "line.press";
        private const string PackType = "line.pack";
        private const string Auto9 = "rec.auto.press.9mm";
        private const string Auto556 = "rec.auto.press.556";
        private const string AutoPrimer = "rec.auto.primer";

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

        private void Grant(params string[] unlocks)
        {
            UnlockState state = _game.Context.Services.Get<UnlockState>();
            foreach (string u in unlocks) state.GrantSilently(u);
        }

        private T Run<T>(T cmd) where T : Retaguardia.Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        /// <summary>Materia prima holgada para una prensa: no limita en las pruebas que no la miden.</summary>
        private void Stock(double brass = 150, double scrap = 400, double primer = 20000, double powder = 20)
        {
            SetAmount(ItemKeys.Brass, brass);
            SetAmount(ItemKeys.Scrap, scrap);
            SetAmount("cmp.primer", primer);
            SetAmount(ItemKeys.Powder, powder);
        }

        private ProductionLine BuildPress(string recipe = null)
        {
            Grant("unl.lines.press");
            BuildLineCommand cmd = Run(new BuildLineCommand(PressType, recipe));
            Assert.AreEqual(LineOrderStatus.Done, cmd.Status);
            ProductionLine line;
            Assert.IsTrue(_lines.TryGet(cmd.LineKey, out line));
            return line;
        }

        [Test]
        public void CatalogDefinesPressAndPackLinesWithGrowingMachineCost()
        {
            GameCatalog catalog = _game.Context.Services.Get<GameCatalog>();
            Assert.AreEqual(9, catalog.Lines.Count, "Prensa, empaquetadora, fundición, refinería, diésel, taller, calibre pesado, explosivos y reciclaje de vainas.");
            LineDefinition press = catalog.Lines.Require(PressType);
            Assert.AreEqual(RecipeStation.Press, press.Station);
            Assert.AreEqual(Auto9, press.DefaultRecipe);
            Assert.AreEqual(3, press.MaxInstances);
            ItemBundle second = press.CostForMachine(1), third = press.CostForMachine(2);
            Assert.AreEqual(140, second.AmountOf(_eco.Catalog.Require(ItemKeys.Scrap)), 1e-9);
            Assert.AreEqual(217, third.AmountOf(_eco.Catalog.Require(ItemKeys.Scrap)), 1e-9, "140 × 1.55 redondeado arriba.");
            Assert.AreEqual(19, third.AmountOf(_eco.Catalog.Require(ItemKeys.Brass)), 1e-9);
            var recipes = new List<RecipeDefinition>();
            _lines.RecipesFor(press, recipes);
            CollectionAssert.AreEqual(new[] { Auto9, "rec.auto.press.9mm.lean", "rec.auto.press.9mm.rc", Auto556, "rec.auto.press.556.rc", "rec.auto.press.556.lean", AutoPrimer },
                recipes.ConvertAll(r => r.Id), "Las de baja merma las autoriza la reforma de la planta de prensado (0.0.21).");
            StringAssert.Contains("9 TIPOS DE LÍNEA", catalog.Summary());
        }

        [Test]
        public void ManualRecipesStayPrimaryProducersInTheGraph()
        {
            RecipeGraph graph = _game.Context.Services.Get<ProductionPlanning>().Graph;
            ItemId ammo = _eco.Catalog.Require(ItemKeys.Ammo9);
            Assert.AreEqual("rec.manual.press.9mm", graph.PrimaryProducer(ammo, r => true).Id, "La línea no desplaza al puesto en el planificador.");
            Assert.AreEqual(3, graph.TierOf(ammo));
        }

        [Test]
        public void BuildRequiresAuthorizationResourcesAndFloorSpace()
        {
            Stock(brass: 200, scrap: 500);
            BuildLineCommand denied = Run(new BuildLineCommand(PressType));
            Assert.AreEqual(LineOrderStatus.Locked, denied.Status);
            StringAssert.Contains("PENDIENTE DE AUTORIZACIÓN", _game.Log.Latest.Message);

            Grant("unl.lines.press");
            SetAmount(ItemKeys.Scrap, 100);
            BuildLineCommand poor = Run(new BuildLineCommand(PressType));
            Assert.AreEqual(LineOrderStatus.InsufficientResources, poor.Status);
            Assert.IsTrue(_game.Log.FindLatestContaining("OBRA DENEGADA: LÍNEA DE PRENSA AUTOMÁTICA. FALTAN:").IsValid);

            SetAmount(ItemKeys.Scrap, 500);
            SetAmount("cmp.primer", 0);
            BuildLineCommand ok = Run(new BuildLineCommand(PressType));
            Assert.AreEqual(LineOrderStatus.Done, ok.Status);
            Assert.AreEqual("line.press#1", ok.LineKey);
            Assert.AreEqual(280, Amount(ItemKeys.Scrap), 1e-9);
            Assert.AreEqual(170, Amount(ItemKeys.Brass), 1e-9);
            Assert.IsTrue(_game.Log.FindLatestContaining("LÍNEA DE PRENSA AUTOMÁTICA PRN-1 CONSTRUIDA. UTILLAJE: PRENSA AUTOMÁTICA 9MM. 1 MÁQUINA").IsValid);

            SetAmount(ItemKeys.Scrap, 500);
            Assert.AreEqual(LineOrderStatus.Done, Run(new BuildLineCommand(PressType)).Status);
            SetAmount(ItemKeys.Scrap, 500);
            Assert.AreEqual(LineOrderStatus.Done, Run(new BuildLineCommand(PressType)).Status);
            SetAmount(ItemKeys.Scrap, 500);
            BuildLineCommand full = Run(new BuildLineCommand(PressType));
            Assert.AreEqual(LineOrderStatus.LimitReached, full.Status);
            Assert.AreEqual(3, _lines.Lines.Count);
            Assert.AreEqual("PRN-3", _lines.Lines[2].Callsign);
            Assert.AreEqual(3, _game.Context.Counters.Get(ProductionCounters.LinesBuilt), 1e-9);
        }

        [Test]
        public void PressLineTurnsRawMaterialIntoRoundsEveryCycle()
        {
            Stock();
            ProductionLine line = BuildPress();
            double brass0 = Amount(ItemKeys.Brass), scrap0 = Amount(ItemKeys.Scrap);
            Assert.AreEqual(LineStatus.Running, line.Status, "Carga el primer ciclo al salir de obra.");
            Assert.AreEqual(19800, Amount("cmp.primer"), 1e-9);

            Seconds(6);
            Assert.AreEqual(200, Amount(ItemKeys.Ammo9), 1e-9, "200 cartuchos por máquina y ciclo de 6 min.");
            Assert.AreEqual(1, line.CyclesCompleted);
            Seconds(12);
            Assert.AreEqual(600, Amount(ItemKeys.Ammo9), 1e-9);
            Assert.AreEqual(600, line.Produced, 1e-9);
            Assert.AreEqual(brass0 - 3.0, Amount(ItemKeys.Brass), 1e-9, "Tres ciclos completos más el cargado.");
            Assert.AreEqual(scrap0 - 5.4, Amount(ItemKeys.Scrap), 1e-9);
            Assert.AreEqual(600, _game.Context.Counters.Get(ProductionCounters.Rounds), 1e-9);
            Assert.AreEqual(3, _game.Context.Counters.Get(ProductionCounters.AutoCycles), 1e-9);
            Assert.AreEqual(2000, line.NominalPerHour, 1e-9, "200 × 60 / 6 por hora de campaña.");
        }

        [Test]
        public void MachinesMultiplyTheBatchAndLoadPartiallyWhenShort()
        {
            Stock();
            ProductionLine line = BuildPress();
            SetAmount(ItemKeys.Scrap, 500);
            Assert.AreEqual(LineOrderStatus.Done, Run(new ExpandLineCommand(line.Key)).Status);
            Assert.AreEqual(LineOrderStatus.Done, Run(new ExpandLineCommand(line.Key)).Status);
            Assert.AreEqual(3, line.Machines);
            Assert.IsTrue(_game.Log.FindLatestContaining("PRN-1: MÁQUINA 3/8 INSTALADA").IsValid);

            Seconds(6);
            // El primer ciclo se cargó con una máquina; el siguiente ya con tres.
            Assert.AreEqual(3, line.ActiveMachines);
            Seconds(6);
            Assert.AreEqual(800, Amount(ItemKeys.Ammo9), 1e-9);

            SetAmount("cmp.primer", 400);
            Seconds(6);
            Assert.AreEqual(LineStatus.Partial, line.Status);
            Assert.AreEqual("2/3 MÁQUINAS CARGADAS", line.Detail);
            Assert.AreEqual(2, line.ActiveMachines);
            Seconds(6);
            Assert.AreEqual(1800, Amount(ItemKeys.Ammo9), 1e-9);
            Assert.AreEqual(LineStatus.Starved, line.Status);
            Assert.AreEqual("FALTA FULMINANTES", line.Detail);
        }

        [Test]
        public void StarvedLineReportsOnceAfterTheThresholdAndThenResumes()
        {
            Stock(primer: 0);
            ProductionLine line = BuildPress();
            Assert.AreEqual(LineStatus.Starved, line.Status);
            Seconds(ProductionLine.StallReportSeconds - 1);
            Assert.IsFalse(_game.Log.FindLatestContaining("DETENIDA").IsValid, "Una espera corta no genera parte.");
            Seconds(2);
            LogEntry stop = _game.Log.FindLatestContaining("PRN-1 (PRENSA AUTOMÁTICA 9MM) DETENIDA: FALTA 200 FULMINANTES POR MÁQUINA");
            Assert.IsTrue(stop.IsValid);
            Assert.AreEqual(Precedence.Priority, stop.Precedence);
            Seconds(60);
            Assert.AreEqual(1, _game.Context.Counters.Get(ProductionCounters.LineStalls), 1e-9, "Un solo parte por episodio.");

            SetAmount("cmp.primer", 1000);
            _game.Step(1);
            Assert.AreEqual(LineStatus.Running, line.Status);
            Assert.IsTrue(_game.Log.FindLatestContaining("PRN-1 (PRENSA AUTOMÁTICA 9MM) REANUDA LA PRODUCCIÓN").IsValid);
            Assert.IsFalse(line.StallReported);
        }

        [Test]
        public void LineKeyIsComposedOnceAndKeepsItsForm()
        {
            Stock();
            ProductionLine line = BuildPress();
            Assert.AreEqual(line.Definition.Id + "#" + line.Serial, line.Key);
            Assert.AreSame(line.Key, line.Key, "Tipo y número no cambian: la clave no se recompone en cada lectura.");
        }

        [Test]
        public void StarvedTextsAreComposedOncePerRecipeAndMissingInputs()
        {
            // 0.0.77: «FALTA …» se compone una vez por receta y por entradas que faltan. Al alternar
            // lo que falta, o tras invalidar los textos, la línea vuelve a la misma cadena.
            Stock();
            ProductionLine line = BuildPress();
            SetAmount(ItemKeys.Brass, 0);
            Seconds(6);
            Assert.AreEqual(LineStatus.Starved, line.Status);
            string noBrass = line.Detail;
            Assert.AreEqual("FALTA " + Name(ItemKeys.Brass), noBrass);

            SetAmount(ItemKeys.Brass, 150);
            SetAmount("cmp.primer", 0);
            _game.Step(1);
            Assert.AreEqual("FALTA FULMINANTES", line.Detail);

            SetAmount(ItemKeys.Brass, 0);
            SetAmount("cmp.primer", 20000);
            _game.Step(1);
            Assert.AreSame(noBrass, line.Detail, "Misma receta y misma entrada: la cadena ya compuesta.");

            Run(new SetLineTargetCommand(line.Key, 5000));
            Assert.AreEqual(LineStatus.Starved, line.Status);
            Assert.AreSame(noBrass, line.Detail, "El tope invalida los textos, pero no cambia lo que falta.");

            SetAmount(ItemKeys.Brass, 150);
            SetAmount(ItemKeys.Scrap, 0);
            _game.Step(1);
            Assert.AreEqual("FALTA " + Name(ItemKeys.Scrap), line.Detail);

            // Con otra receta, la segunda entrada es otra: el texto no sale de la receta anterior.
            Assert.AreEqual(LineOrderStatus.Done, Run(new RetoolLineCommand(line.Key, AutoPrimer)).Status);
            SetAmount(ItemKeys.Chemicals, 0);
            Seconds(31);
            Assert.AreEqual(LineStatus.Starved, line.Status);
            Assert.AreEqual("FALTA " + Name(ItemKeys.Chemicals), line.Detail);
        }

        private string Name(string key) => _eco.Catalog[_eco.Catalog.Require(key)].Name;

        [Test]
        public void TargetStockHoldsTheLineWithoutFaultReports()
        {
            Stock();
            ProductionLine line = BuildPress();
            Assert.AreEqual(LineOrderStatus.Done, Run(new ExpandLineCommand(line.Key)).Status);
            Run(new SetLineTargetCommand(line.Key, 500));
            Seconds(60);
            Assert.AreEqual(LineStatus.AtTarget, line.Status);
            Assert.AreEqual("TOPE DE 500 CARTUCHOS 9MM ALCANZADO", line.Detail);
            Assert.AreEqual(600, Amount(ItemKeys.Ammo9), 1e-9, "Solo carga las máquinas que pide el tope: 200 + 400 en el segundo ciclo, 600 ≥ 500.");
            Assert.AreEqual(0, _game.Context.Counters.Get(ProductionCounters.LineStalls), 1e-9);
            Assert.AreEqual(0, line.StalledSeconds, 1e-9);

            SetAmount(ItemKeys.Ammo9, 300);
            Seconds(6.2);
            Assert.AreEqual(500, Amount(ItemKeys.Ammo9), 1e-9, "Rellena con una máquina hasta el tope.");
            Run(new SetLineTargetCommand(line.Key, double.PositiveInfinity));
            Assert.IsFalse(line.HasTarget);
            Assert.IsTrue(_game.Log.FindLatestContaining("PRN-1: TOPE DE CARTUCHOS 9MM ANULADO").IsValid);
        }

        [Test]
        public void RetoolReturnsTheLoadedCycleAndStopsForTheMountingTime()
        {
            Stock();
            ProductionLine line = BuildPress();
            Run(new SetLineTargetCommand(line.Key, 5000));
            double brassLoaded = Amount(ItemKeys.Brass);
            RetoolLineCommand locked = Run(new RetoolLineCommand(line.Key, Auto556));
            Assert.AreEqual(LineOrderStatus.Locked, locked.Status, "El 5.56 requiere autorización de calibre de fusil.");

            RetoolLineCommand retool = Run(new RetoolLineCommand(line.Key, AutoPrimer));
            Assert.AreEqual(LineOrderStatus.Done, retool.Status);
            Assert.AreEqual(brassLoaded + 1.0, Amount(ItemKeys.Brass), 1e-9, "El ciclo cargado vuelve a almacén.");
            Assert.AreEqual(LineStatus.Retooling, line.Status);
            Assert.IsFalse(line.HasTarget, "El tope era de otro artículo.");
            Assert.IsTrue(_game.Log.FindLatestContaining("PRN-1: CAMBIO DE UTILLAJE A CEBADORA AUTOMÁTICA. LÍNEA PARADA 30 MIN").IsValid);

            Seconds(29);
            Assert.AreEqual(LineStatus.Retooling, line.Status);
            Assert.AreEqual(20000, Amount("cmp.primer"), 1e-9);
            Seconds(1.1);
            Assert.IsTrue(_game.Log.FindLatestContaining("PRN-1: UTILLAJE DE CEBADORA AUTOMÁTICA MONTADO. LÍNEA EN SERVICIO").IsValid);
            Assert.AreEqual(LineStatus.Running, line.Status);
            Seconds(6);
            Assert.AreEqual(20200, Amount("cmp.primer"), 1e-9);
            Assert.AreEqual(1, _game.Context.Counters.Get(ProductionCounters.LineRetools), 1e-9);
            Assert.AreEqual(LineOrderStatus.NoChange, Run(new RetoolLineCommand(line.Key, AutoPrimer)).Status);
        }

        [Test]
        public void StopOrderPausesTheLoadedCycle()
        {
            Stock();
            ProductionLine line = BuildPress();
            Seconds(3);
            double progress = line.ProgressSeconds;
            Run(new ToggleLineCommand(line.Key, false));
            Seconds(30);
            Assert.AreEqual(LineStatus.Off, line.Status);
            Assert.AreEqual(progress, line.ProgressSeconds, 1e-9, "La orden se aplica antes del subsistema: el ciclo no avanza.");
            Assert.AreEqual(0, Amount(ItemKeys.Ammo9), 1e-9);
            Assert.AreEqual(0, _game.Context.Counters.Get(ProductionCounters.LineStalls), 1e-9, "Una parada ordenada no es una detención.");
            Run(new ToggleLineCommand(line.Key, true));
            Seconds(3);
            Assert.AreEqual(200, Amount(ItemKeys.Ammo9), 1e-9);
        }

        [Test]
        public void FullStorageBlocksTheLineWithTheReason()
        {
            Stock();
            ProductionLine line = BuildPress();
            _eco.Base.SetLimit(_eco.Catalog.Require(ItemKeys.Ammo9), 100);
            Seconds(6);
            Assert.AreEqual(100, Amount(ItemKeys.Ammo9), 1e-9);
            Assert.AreEqual(100, _game.Context.Counters.Get(ProductionCounters.Wasted), 1e-9, "El ciclo cargado se pierde por encima del límite.");
            Assert.AreEqual(LineStatus.OutputBlocked, line.Status);
            Assert.AreEqual("LÍMITE DE STOCK ALCANZADO EN CARTUCHOS 9MM", line.Detail);
            Seconds(ProductionLine.StallReportSeconds + 1);
            Assert.IsTrue(_game.Log.FindLatestContaining("PRN-1 (PRENSA AUTOMÁTICA 9MM) DETENIDA: LÍMITE DE STOCK ALCANZADO EN CARTUCHOS 9MM").IsValid);
        }

        [Test]
        public void PackingLineClosesBoxesFromRoundsAndCrates()
        {
            Grant("unl.lines.pack");
            Stock(brass: 100, scrap: 400);
            SetAmount(ItemKeys.Ammo9, 2500);
            SetAmount("cmp.crate", 5);
            BuildLineCommand cmd = Run(new BuildLineCommand(PackType));
            Assert.AreEqual(LineOrderStatus.Done, cmd.Status);
            Seconds(8);
            Assert.AreEqual(2, Amount(ItemKeys.Box9) - 4, 1e-9, "Dos cajas sobre las 4 iniciales.");
            Assert.AreEqual(500, Amount(ItemKeys.Ammo9), 1e-9);
            Assert.AreEqual(2, _game.Context.Counters.Get(ProductionCounters.Boxes), 1e-9);
            ProductionLine line;
            _lines.TryGet(cmd.LineKey, out line);
            Assert.AreEqual("EMP-1", line.Callsign);
            Assert.AreEqual(LineStatus.Starved, line.Status);
            Assert.AreEqual("FALTA CARTUCHOS 9MM", line.Detail);
        }

        [Test]
        public void StarvedLinesFeedTheBottleneckDiagnosis()
        {
            Stock(primer: 0);
            BuildPress();
            var results = new List<Bottleneck>();
            BottleneckAnalysis.Analyze(_game.Context.Services.Get<Industry.Manual.ManualProductionState>(), _lines, _eco.Base,
                _game.Context.Services.Get<ProductionPlanning>().Graph, results);
            Assert.AreEqual(1, results.Count);
            Assert.AreEqual(_eco.Catalog.Require("cmp.primer"), results[0].Item);
            Assert.AreEqual(200, results[0].Missing, 1e-9);
        }

        [Test]
        public void LinesUnlockFromBoxCountersInOrder()
        {
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            _game.Context.Counters.Add(ProductionCounters.Boxes, 3);
            Seconds(2);
            Assert.IsTrue(unlocks.IsUnlocked("unl.lines.press"));
            Assert.IsFalse(unlocks.IsUnlocked("unl.lines.pack"));
            Assert.IsTrue(_game.Log.FindLatestContaining("ALTO MANDO AUTORIZA LA INSTALACIÓN DE LÍNEAS DE PRENSA AUTOMÁTICAS").IsValid);
            _game.Context.Counters.Add(ProductionCounters.Boxes, 3);
            Seconds(2);
            Assert.IsTrue(unlocks.IsUnlocked("unl.lines.pack"));
        }

        [Test]
        public void SaveMidCycleAndMidRetoolContinuesIdentically()
        {
            Stock();
            ProductionLine a = BuildPress();
            SetAmount(ItemKeys.Scrap, 500);
            Run(new ExpandLineCommand(a.Key));
            SetAmount(ItemKeys.Scrap, 500);
            ProductionLine b = BuildPress();
            Run(new RetoolLineCommand(b.Key, AutoPrimer));
            Run(new SetLineTargetCommand(a.Key, 3000));
            Seconds(13.7);

            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                LineState restored = load.Game.Context.Services.Get<LineState>();
                Assert.AreEqual(2, restored.Lines.Count);
                Assert.AreEqual(2, restored.Lines[0].Machines);
                Assert.AreEqual(3000, restored.Lines[0].TargetStock, 1e-9);
                Assert.AreEqual(AutoPrimer, restored.Lines[1].Recipe.Id);
                Assert.AreEqual(b.RetoolRemaining, restored.Lines[1].RetoolRemaining, 1e-12);

                _game.Step(900);
                load.Game.Step(900);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void CatalogRejectsLineWithoutStationRecipeOrWithForeignDefault()
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Lines));
            JsonArray entries = doc.GetArray("entries");
            entries[1].AsObject().Set("defaultRecipe", Auto9);
            src.Set(CatalogDocuments.Lines, JsonWriter.Write(doc));
            CatalogException ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            StringAssert.Contains("es de otro puesto", ex.Message);

            src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Lines));
            var kept = new JsonArray();
            kept.Add(doc.GetArray("entries")[0]);
            doc.Set("entries", kept);
            src.Set(CatalogDocuments.Lines, JsonWriter.Write(doc));
            ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            StringAssert.Contains("ningún tipo de línea opera el puesto Packing", ex.Message);
        }

        [Test]
        public void LinesModelShowsWorksCardsToolingAndTargetSteps()
        {
            var model = new LinesModel();
            model.Refresh(_game);
            Assert.IsFalse(model.Visible, "Sin autorización ni líneas, la sección no se despliega.");

            Grant("unl.lines.press");
            Stock();
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            Assert.AreEqual(9, model.BuildOptions.Count);
            Assert.IsTrue(model.BuildOptions[0].CanBuild);
            Assert.AreEqual("0/3 LÍNEAS", model.BuildOptions[0].StatusText);
            Assert.IsFalse(model.BuildOptions[1].CanBuild);
            Assert.AreEqual("PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO", model.BuildOptions[1].StatusText);
            StringAssert.StartsWith("SIN LÍNEAS CONSTRUIDAS", model.SummaryText);

            Assert.IsNotNull(LinesModel.Build(_game, PressType));
            _game.Step(1);
            model.Refresh(_game);
            Assert.AreEqual(1, model.Cards.Count);
            LineCard card = model.Cards[0];
            Assert.AreEqual("PRN-1", card.Callsign);
            Assert.AreEqual("PRENSA AUTOMÁTICA 9MM", card.RecipeName);
            Assert.AreEqual("MÁQUINAS 1/8", card.MachinesText);
            Assert.AreEqual("EN MARCHA", card.StatusText);
            StringAssert.StartsWith("CAPACIDAD 2.00 k CARTUCHOS 9MM/H · CICLO 6.0 MIN", card.RateText);
            Assert.AreEqual(7, card.Tooling.Count);
            Assert.IsTrue(card.Tooling[0].Current);
            Assert.AreEqual("9MM", card.Tooling[0].Label);
            Assert.AreEqual("9MM BM", card.Tooling[1].Label);
            Assert.IsFalse(card.Tooling[1].Available, "Baja merma sin la reforma del nivel 25 de la planta.");
            Assert.AreEqual("9MM VR", card.Tooling[2].Label);
            Assert.IsFalse(card.Tooling[2].Available, "Vaina recuperada sin programa de reciclaje.");
            Assert.IsFalse(card.Tooling[3].Available, "5.56 sin autorización de fusil.");
            Assert.IsTrue(card.Tooling[6].Available);
            Assert.AreEqual("FULMINANTES", card.Tooling[6].Label);
            Assert.AreEqual("SIN TOPE DE EXISTENCIAS", card.TargetText);
            StringAssert.StartsWith("+ MÁQUINA · ", card.ExpandText);

            SetAmount(ItemKeys.Ammo9, 1200);
            LinesModel.StepTarget(_game, card.Key, +1);
            _game.Step(1);
            model.Refresh(_game);
            Assert.AreEqual(3000, _lines.Lines[0].TargetStock, 1e-9, "Primer escalón por encima de 1200 es 2000; subir añade 1000.");
            for (int i = 0; i < 3; i++)
            {
                LinesModel.StepTarget(_game, card.Key, -1);
                _game.Step(1);
            }

            Assert.AreEqual(1000, _lines.Lines[0].TargetStock, 1e-9, "Nunca por debajo de un escalón.");
            Seconds(6);
            model.Refresh(_game);
            StringAssert.StartsWith("TOPE 1000 · EN BASE ", model.Cards[0].TargetText);
            Assert.AreEqual(LineStatus.AtTarget, model.Cards[0].Status);
            StringAssert.StartsWith("EN ESPERA · TOPE DE 1000 CARTUCHOS 9MM ALCANZADO", model.Cards[0].StatusText);

            LinesModel.Toggle(_game, card.Key);
            _game.Step(1);
            model.Refresh(_game);
            Assert.IsFalse(model.Cards[0].Enabled);
            StringAssert.StartsWith("PARADA POR ORDEN", model.Cards[0].StatusText);
            StringAssert.Contains("LÍNEAS 1 · MÁQUINAS 1", model.SummaryText);

            LinesModel.Retool(_game, card.Key, AutoPrimer);
            LinesModel.Toggle(_game, card.Key);
            _game.Step(1);
            model.Refresh(_game);
            StringAssert.StartsWith("CAMBIO DE UTILLAJE · ", model.Cards[0].StatusText);
            Assert.IsTrue(model.Cards[0].Tooling[6].Current);
        }

        [Test]
        public void LinesModelKeepsWhatItComposedUntilACycleOrALineChanges()
        {
            Stock();
            ProductionLine line = BuildPress();
            var model = new LinesModel();
            model.Refresh(_game);
            LineCard card = model.Cards[0];
            string summary = model.SummaryText, rate = card.RateText, input = card.InputText, expand = card.ExpandText, cost = model.BuildOptions[0].CostText;
            Assert.AreEqual("MÁQUINAS 1/8", card.MachinesText);

            model.Refresh(_game);
            Assert.AreSame(summary, model.SummaryText, "Sin un ciclo de por medio, el panel conserva lo que compuso.");
            Assert.AreSame(rate, card.RateText);

            // Las existencias de Base cambian fuera de un ciclo: el tope muestra lo que hay.
            SetAmount(ItemKeys.Ammo9, 0);
            LinesModel.StepTarget(_game, card.Key, +1);
            _game.Step(1);
            model.Refresh(_game);
            StringAssert.Contains(" · EN BASE 0", card.TargetText);
            SetAmount(ItemKeys.Ammo9, 250);
            model.Refresh(_game);
            StringAssert.Contains(" · EN BASE 250", card.TargetText);

            // Un ciclo recompone el panel, pero el texto cuyos datos no cambiaron sigue siendo el mismo.
            double progress = card.Progress;
            _game.Step(1);
            model.Refresh(_game);
            Assert.Greater(card.Progress, progress, "El avance de la línea entra en cada ciclo.");
            Assert.AreSame(input, card.InputText, "Las entradas solo dependen de la receta y de las máquinas.");
            Assert.AreSame(expand, card.ExpandText);
            Assert.AreSame(cost, model.BuildOptions[0].CostText);

            // Una máquina más cambia las entradas, el coste de la siguiente y el resumen.
            Stock(brass: 1000, scrap: 1000);
            Assert.AreEqual(LineOrderStatus.Done, Run(new ExpandLineCommand(card.Key)).Status);
            model.Refresh(_game);
            Assert.AreEqual(2, line.Machines);
            Assert.AreEqual("MÁQUINAS 2/8", card.MachinesText);
            Assert.AreNotEqual(input, card.InputText);
            Assert.AreNotEqual(expand, card.ExpandText);
            StringAssert.Contains("MÁQUINAS 2", model.SummaryText);

            // Al cerrar un ciclo, lo entregado entra en el ritmo.
            double produced = line.Produced;
            string delivered = card.RateText;
            Seconds(6);
            model.Refresh(_game);
            Assert.Greater(line.Produced, produced);
            Assert.AreNotEqual(delivered, card.RateText);
            StringAssert.Contains("ENTREGADO " + NumberFormatter.Format(line.Produced), card.RateText);

            // Un contador escrito fuera de un ciclo también llega al resumen.
            double cycles = _game.Context.Counters.Get(ProductionCounters.AutoCycles);
            _game.Context.Counters.Add(ProductionCounters.AutoCycles, 5);
            model.Refresh(_game);
            StringAssert.Contains("CICLOS AUTOMÁTICOS " + (cycles + 5), model.SummaryText);
        }

        [Test]
        public void DashboardReportsLineStatesAndLineBottlenecks()
        {
            Stock(primer: 0);
            BuildPress();
            Seconds(1);
            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(_game);
            Assert.AreEqual("LÍNEAS: 0 EN MARCHA · 1 DETENIDA · 0 EN TOPE · 1 MÁQUINAS · DESGASTE MEDIO 0%", dashboard.LinesText);
            StringAssert.StartsWith("CUELLO DE BOTELLA: FULMINANTES", dashboard.BottleneckText);
        }
    }
}
