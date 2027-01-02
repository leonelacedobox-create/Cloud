using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Diagnostics;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Planning;
using Retaguardia.Industry.Plants;
using Retaguardia.Industry.Power;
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
            Assert.IsTrue(_game.Log.FindLatestContaining("OBRA DENEGADA: LÍNEA DE PRENSA AUTOMÁTICA").IsValid);
            StringAssert.Contains("PENDIENTE DE AUTORIZACIÓN", _game.Log.FindLatestContaining("OBRA DENEGADA: LÍNEA DE PRENSA AUTOMÁTICA").Message);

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
            // 0.0.96: «FALTA …» se compone una vez por receta y por entradas que faltan. Al alternar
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
            Assert.AreEqual("LÍMITE DE EXISTENCIAS ALCANZADO EN CARTUCHOS 9MM", line.Detail);
            Seconds(ProductionLine.StallReportSeconds + 1);
            Assert.IsTrue(_game.Log.FindLatestContaining("PRN-1 (PRENSA AUTOMÁTICA 9MM) DETENIDA: LÍMITE DE EXISTENCIAS ALCANZADO EN CARTUCHOS 9MM").IsValid);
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
            LinePanelTexts.Refresh(model, _game);
            Assert.IsFalse(model.Visible, "Sin autorización ni líneas, la sección no se despliega.");

            Grant("unl.lines.press");
            Stock();
            LinePanelTexts.Refresh(model, _game);
            Assert.IsTrue(model.Visible);
            Assert.AreEqual(9, model.BuildOptions.Count);
            Assert.IsTrue(model.BuildOptions[0].CanBuild);
            Assert.AreEqual("0/3 LÍNEAS", model.BuildOptions[0].StatusText);
            Assert.IsFalse(model.BuildOptions[1].CanBuild);
            Assert.AreEqual("PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO", model.BuildOptions[1].StatusText);
            StringAssert.StartsWith("SIN LÍNEAS CONSTRUIDAS", model.SummaryText);

            Assert.IsNotNull(LinesModel.Build(_game, PressType));
            _game.Step(1);
            LinePanelTexts.Refresh(model, _game);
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
            LinePanelTexts.Refresh(model, _game);
            Assert.AreEqual(3000, _lines.Lines[0].TargetStock, 1e-9, "Primer escalón por encima de 1200 es 2000; subir añade 1000.");
            for (int i = 0; i < 3; i++)
            {
                LinesModel.StepTarget(_game, card.Key, -1);
                _game.Step(1);
            }

            Assert.AreEqual(1000, _lines.Lines[0].TargetStock, 1e-9, "Nunca por debajo de un escalón.");
            Seconds(6);
            LinePanelTexts.Refresh(model, _game);
            StringAssert.StartsWith("TOPE 1000 · EN BASE ", model.Cards[0].TargetText);
            Assert.AreEqual(LineStatus.AtTarget, model.Cards[0].Status);
            StringAssert.StartsWith("EN ESPERA · TOPE DE 1000 CARTUCHOS 9MM ALCANZADO", model.Cards[0].StatusText);

            LinesModel.Toggle(_game, card.Key);
            _game.Step(1);
            LinePanelTexts.Refresh(model, _game);
            Assert.IsFalse(model.Cards[0].Enabled);
            StringAssert.StartsWith("PARADA POR ORDEN", model.Cards[0].StatusText);
            StringAssert.Contains("LÍNEAS 1 · MÁQUINAS 1", model.SummaryText);

            LinesModel.Retool(_game, card.Key, AutoPrimer);
            LinesModel.Toggle(_game, card.Key);
            _game.Step(1);
            LinePanelTexts.Refresh(model, _game);
            StringAssert.StartsWith("CAMBIO DE UTILLAJE · ", model.Cards[0].StatusText);
            Assert.IsTrue(model.Cards[0].Tooling[6].Current);
        }

        /// <summary>Lo que necesitan las seis líneas del recorrido para no pararse por falta de material.</summary>
        private void Feed(double parts = 30)
        {
            SetAmount(ItemKeys.Brass, 400);
            SetAmount(ItemKeys.Scrap, 1500);
            SetAmount(ItemKeys.Primer, 40000);
            SetAmount(ItemKeys.Powder, 120);
            SetAmount(ItemKeys.Chemicals, 120);
            SetAmount("cmp.crate", 40);
            SetAmount("res.parts", parts);
        }

        [Test]
        public void ThePanelComposesWhatTheOldConcatenationsSaidAndKeepsWhatItSays()
        {
            LinePanelTexts.Reset();
            var model = new LinesModel();
            LinePanelTexts.Refresh(model, _game);
            Grant("unl.lines.press", "unl.lines.pack", "unl.lines.foundry", "unl.lines.refinery", "unl.lines.heavy", "unl.lines.explosives", "unl.press.rifle");
            SetAmount(ItemKeys.Scrap, 0);
            _game.Step(1);
            LinePanelTexts.Refresh(model, _game);

            var built = new Dictionary<string, ProductionLine>();
            foreach (string type in new[] { PressType, PackType, "line.foundry", "line.refinery", "line.heavy", "line.explosives" })
            {
                Feed();
                BuildLineCommand cmd = Run(new BuildLineCommand(type));
                Assert.AreEqual(LineOrderStatus.Done, cmd.Status, type);
                ProductionLine line;
                Assert.IsTrue(_lines.TryGet(cmd.LineKey, out line));
                built[type] = line;
                LinePanelTexts.Refresh(model, _game);
            }

            ProductionLine press = built[PressType], pack = built[PackType], foundry = built["line.foundry"], refinery = built["line.refinery"];
            ProductionLine heavy = built["line.heavy"], explosives = built["line.explosives"];
            int steps = 0;
            bool drain = false;
            double parts = 30;

            void Minutes(int n, bool feed = true)
            {
                for (int i = 0; i < n; i++)
                {
                    if (feed) Feed(parts);
                    for (int k = 0; k < 4; k++)
                    {
                        if (drain) SetAmount(ItemKeys.Scrap, 0); // Las fundiciones de desguace no topan.
                        _game.Step(System.Math.Max(1, _tps / 4));
                        LinePanelTexts.Refresh(model, _game);
                        steps++;
                    }
                }
            }

            void Until(System.Func<bool> condition, int max)
            {
                for (int i = 0; i < max && !condition(); i++) Minutes(1);
                Assert.IsTrue(condition(), "Condición no alcanzada en " + max + " min.");
            }

            Minutes(6);
            // La refinería, a mitad de ciclo, deja el mantenimiento ordenado hasta que lo acabe; la empaquetadora, por orden.
            Run(new MaintainLineCommand(refinery.Key));
            Run(new SetMaintenancePolicyCommand(pack.Key, 0));
            Minutes(1);

            // La prensa rinde la mitad más (cambia su salida) y luego, además, gana un pelo de cadencia que no
            // cambia lo que dice su capacidad.
            _game.Context.Modifiers.SetSource("test.press", new[] { new StatModifier(StatKeys.PressYield, ModifierKind.Multiply, 1.5) });
            Minutes(1);
            _game.Context.Modifiers.SetSource("test.press", new[]
            {
                new StatModifier(StatKeys.PressYield, ModifierKind.Multiply, 1.5),
                new StatModifier(StatKeys.PressSpeed, ModifierKind.Multiply, 1.0000001),
            });
            Minutes(1);
            _game.Context.Modifiers.SetSource("test.press", System.Array.Empty<StatModifier>());
            Minutes(1);

            // Accidentes de planta en la de explosivos, que rinde un décimo más (lotes perdidos con decimales): parada de
            // seguridad, lotes perdidos y el resumen con accidentes. Después, un riesgo que cambia un pelo no cambia lo que dice
            // su seguridad, y un rechazo del calibre pesado que se dobla sí cambia su banco de pruebas.
            _game.Context.Modifiers.SetSource("test.risk", new[]
            {
                new StatModifier(StatKeys.ExplosivesRisk, ModifierKind.Multiply, 300),
                new StatModifier(StatKeys.ExplosivesYield, ModifierKind.Multiply, 1.1),
            });
            Until(() => explosives.Incidents >= 2, 240);
            _game.Context.Modifiers.SetSource("test.risk", new[] { new StatModifier(StatKeys.ExplosivesRisk, ModifierKind.Multiply, 1.0000001) });
            Minutes(1);
            _game.Context.Modifiers.SetSource("test.risk", new[] { new StatModifier(StatKeys.HeavyReject, ModifierKind.Multiply, 2) });
            Minutes(1);
            _game.Context.Modifiers.SetSource("test.risk", System.Array.Empty<StatModifier>());

            // Cola de fabricación en la prensa, con su tope permanente: un lote de 5.56, existencias de 9mm y fulminantes en continua.
            LinesModel.StepTarget(_game, press.Key, +1);
            // Rinde un pelo más: lo entregado y las existencias llevan decimales, que las filas redondean hacia abajo.
            _game.Context.Modifiers.SetSource("test.press", new[] { new StatModifier(StatKeys.PressYield, ModifierKind.Multiply, 1.0035) });
            Run(new QueueOrderCommand(press.Key, Auto556, QueueMode.Lot, 1000));
            Run(new QueueOrderCommand(press.Key, Auto9, QueueMode.Stock, 2000));
            Run(new QueueOrderCommand(press.Key, AutoPrimer, QueueMode.Continuous, 0));
            Minutes(2);
            // Montado el utillaje, las existencias de 5.56 cambian sin que cambie lo entregado del lote; después, sin pólvora,
            // la orden vigente espera.
            Until(() => press.Status != LineStatus.Retooling, 240);
            SetAmount("ammo.556", 7.5);
            Minutes(1);
            for (int i = 0; i < 80 && !LinePanelTexts.Seen.Contains("orden vigente"); i++)
            {
                SetAmount(ItemKeys.Powder, 0);
                _game.Step(System.Math.Max(1, _tps / 4));
                LinePanelTexts.Refresh(model, _game);
                steps++;
            }

            Until(() => press.LotsCompleted >= 1 && press.QueueSwitches >= 2, 240);
            Run(new ClearQueueCommand(press.Key));
            _game.Context.Modifiers.SetSource("test.press", System.Array.Empty<StatModifier>());
            LinesModel.ClearTarget(_game, press.Key);
            Run(new QueueOrderCommand(press.Key, Auto9, QueueMode.Lot, 1000));
            Minutes(1);
            Run(new ClearQueueCommand(press.Key));

            // Topes, prioridades y dos fundiciones de tres máquinas (90 KW), que sobrecargan la acometida de 80 hasta abrir el disyuntor.
            LinesModel.StepTarget(_game, heavy.Key, +1);
            SetAmount("ammo.762", 5000); // Por encima del tope: la pesada espera al acabar su ciclo.
            Until(() => heavy.Status == LineStatus.AtTarget, 120);
            Run(new SetLinePriorityCommand(explosives.Key, PowerPriority.High));
            Run(new SetLinePriorityCommand(pack.Key, PowerPriority.Low));
            Feed();
            BuildLineCommand second = Run(new BuildLineCommand("line.foundry"));
            Assert.AreEqual(LineOrderStatus.Done, second.Status);
            foreach (string key in new[] { foundry.Key, second.LineKey, foundry.Key, second.LineKey })
            {
                Feed();
                Assert.AreEqual(LineOrderStatus.Done, Run(new ExpandLineCommand(key)).Status);
            }

            drain = true;
            Minutes(2);
            LinesModel.ClearTarget(_game, heavy.Key);
            Until(() => foundry.Status == LineStatus.NoPower, 60);
            Minutes(12);
            Run(new ToggleLineCommand(second.LineKey, false)); // Sin ella, la red ya no se sobrecarga.

            // Desgaste y averías: sin repuestos, con mantenimiento automático en la prensa y una orden de mantenimiento.
            Run(new SetMaintenancePolicyCommand(press.Key, 0.7));
            parts = 0; // Sin repuestos, el mantenimiento se aplaza.
            _game.Context.Modifiers.SetSource("test.wear", new[]
            {
                new StatModifier(StatKeys.IndustryWear, ModifierKind.Multiply, 40),
                new StatModifier(StatKeys.BreakdownRisk, ModifierKind.Multiply, 40),
            });
            Until(() =>
            {
                int n = 0;
                foreach (ProductionLine l in _lines.Lines) n += l.Breakdowns;
                return n >= 3 && foundry.Breakdowns + heavy.Breakdowns > 0;
            }, 240);
            // Con repuestos, la prensa entra en su mantenimiento automático y alguna línea vuelve a averiarse.
            parts = 30;
            Until(() => LinePanelTexts.Seen.Contains("estado Maintenance") && LinePanelTexts.Seen.Contains("varias averías"), 240);
            _game.Context.Modifiers.SetSource("test.wear", System.Array.Empty<StatModifier>());
            Minutes(20);
            drain = false;

            // Sin material: la pesada sin fulminantes ni pólvora; y la refinería parada por orden con su ciclo a medias.
            Run(new ToggleLineCommand(refinery.Key, false));
            SetAmount(ItemKeys.Primer, 0);
            SetAmount(ItemKeys.Powder, 0);
            for (int k = 0; k < 8; k++)
            {
                SetAmount(ItemKeys.Primer, 0);
                SetAmount(ItemKeys.Powder, 0);
                _game.Step(System.Math.Max(1, _tps / 4));
                LinePanelTexts.Refresh(model, _game);
                steps++;
            }

            Run(new ToggleLineCommand(refinery.Key, true));
            // La prensa monta el utillaje de vainas recalibradas, con etiqueta propia en su régimen permanente.
            _game.Context.Services.Get<UnlockState>().GrantSilently("unl.recycling");
            Assert.AreEqual(LineOrderStatus.Done, Run(new RetoolLineCommand(press.Key, "rec.auto.press.9mm.rc")).Status);
            Minutes(10);

            // La segunda fundición vuelve fría y acaba su ciclo en pausa; el lote, que cuenta desde el siguiente, le deja
            // una sola carga, y va a media carga mientras precalienta.
            ProductionLine cold = null;
            foreach (ProductionLine l in _lines.Lines) if (l.Key == second.LineKey) cold = l;
            Run(new QueueOrderCommand(second.LineKey, "rec.auto.salvage", QueueMode.Lot, 12));
            Run(new ToggleLineCommand(foundry.Key, false)); // Las dos a la vez sobrecargan la red.
            Run(new ToggleLineCommand(second.LineKey, true));
            drain = true;
            Until(() => cold.Status == LineStatus.Partial && cold.WarmingUp, 240);
            Minutes(1);
            drain = false;
            Run(new ToggleLineCommand(second.LineKey, false));
            Run(new ToggleLineCommand(foundry.Key, true));

            // Reforma de la planta de prensado: la prensa y la empaquetadora quedan en reforma, con los minutos que faltan.
            PlantState plants = _game.Context.Services.Get<PlantState>();
            PlantRecord record;
            Assert.IsTrue(plants.TryGet("plant.press", out record));
            plants.SetHours("plant.press", record.Definition.HoursForLevel(10) + 0.01);
            Feed();
            SetAmount(ItemKeys.SpareParts, 60);
            Assert.AreEqual(ReformOrderStatus.Done, Run(new PlantReformCommand(PressType)).Status);
            Until(() => !record.InReform, 120);

            // La segunda línea de calibre pesado llena su nave, con y sin material para otra.
            Feed();
            Assert.AreEqual(LineOrderStatus.Done, Run(new BuildLineCommand("line.heavy")).Status);
            Minutes(1);
            drain = true;
            Minutes(1);
            drain = false;

            var required = new[]
            {
                "obra sin autorizar", "nave completa", "etiqueta propia", "estado Refit", "resumen en reforma", "reforma con minutos a medias", "estado Partial precalentando", "orden vigente", "obra sin recursos", "obra posible", "hornos", "reactores", "rechazados", "sin accidentes", "un accidente",
                "varios accidentes", "resumen con accidentes", "prioridad High", "prioridad Low", "prioridad Normal", "cadencia reducida",
                "mantenimiento ordenado", "faltan repuestos", "una avería", "varias averías", "mantenimiento automático", "mantenimiento por orden",
                "tope", "sin tope", "tope permanente", "sin tope permanente", "orden Lot", "orden Stock", "orden Continuous", "orden montando",
                "orden en curso", "cola vigente", "un cambio", "cambios 2", "un lote cumplido", "etiqueta recortada", "resumen sin energía",
                "resumen averiadas", "resumen en mantenimiento", "estado Running", "estado Running precalentando", "estado Starved", "faltan varios",
                "estado Off precalentando con ciclo", "estado NoPower", "estado Broken en reparación", "estado Maintenance", "estado SafetyHold", "estado Retooling",
                "estado AtTarget", "diagnóstico sin freno", "diagnóstico con freno", "merma", "sin consumo", "banco sin rechazos", "cola despachando",
                "cambios 0", "orden Blocked", "orden Ready", "falta nada", "estado OutputBlocked precalentando", "estado NoPower con ciclo",
                "estado Broken precalentando en reparación", "cuello sin freno", "cuello con freno", "raíz None", "raíz Capacity", "raíz NoProducer",
                "raíz Storage", "raíz Power", "raíz Maintenance", "raíz Order", "raíz Transient", "remedio None", "remedio Expand", "remedio Build",
                "remedio Storage", "remedio FillPriority", "remedio Priority", "remedio Start", "remedio Wait",
            };
            CollectionAssert.IsSubsetOf(required, LinePanelTexts.Seen, string.Join(", ", LinePanelTexts.Seen));
            Assert.AreNotEqual(System.Math.Round(explosives.Lost), explosives.Lost, "Lotes perdidos con decimales.");
            Assert.Greater(steps, 1000);
            Assert.Greater(LinePanelTexts.Checks, 100000);
            Assert.Greater(LinePanelTexts.Kept, LinePanelTexts.Renewed * 10, "Casi siempre, lo que se recompone dice lo mismo.");
            Assert.Greater(LinePanelTexts.Renewed, 1000);
        }

        /// <summary>Todas las cadenas que muestra el panel, en orden.</summary>
        private static void TextsOf(LinesModel model, List<string> into)
        {
            into.Clear();
            into.Add(model.SummaryText);
            foreach (LineBuildOption o in model.BuildOptions)
            {
                into.Add(o.CostText);
                into.Add(o.StatusText);
            }

            foreach (LineCard c in model.Cards)
            {
                into.Add(c.MachinesText);
                into.Add(c.PlantText);
                into.Add(c.InputText);
                into.Add(c.OutputText);
                into.Add(c.StatusText);
                into.Add(c.RateText);
                into.Add(c.TargetText);
                into.Add(c.ExpandText);
                into.Add(c.HeatLine);
                into.Add(c.QualityLine);
                into.Add(c.SafetyLine);
                into.Add(c.PowerLine);
                into.Add(c.WearLine);
                into.Add(c.MaintainText);
                into.Add(c.PolicyText);
                into.Add(c.DiagnosisText);
                into.Add(c.BrakeItemName);
                into.Add(c.QueueLine);
                foreach (ToolingOption t in c.Tooling) into.Add(t.Label);
                foreach (QueueRow r in c.QueueRows)
                {
                    into.Add(r.Text);
                    into.Add(r.StateText);
                }
            }
        }

        [Test]
        public void ThePanelAllocatesOnlyWhenWhatItSaysChanges()
        {
            Grant("unl.lines.press", "unl.lines.foundry", "unl.lines.refinery", "unl.lines.heavy", "unl.lines.explosives");
            foreach (string type in new[] { PressType, "line.foundry", "line.refinery", "line.heavy", "line.explosives" })
            {
                Feed();
                Assert.AreEqual(LineOrderStatus.Done, Run(new BuildLineCommand(type)).Status, type);
            }

            ProductionLine press = _lines.Lines[0];
            Run(new QueueOrderCommand(press.Key, Auto9, QueueMode.Lot, 100000));
            Run(new QueueOrderCommand(press.Key, AutoPrimer, QueueMode.Continuous, 0));
            var model = new LinesModel();
            for (int i = 0; i < 40 * _tps; i++)
            {
                if (i % _tps == 0) Feed();
                _game.Step(1);
                model.Refresh(_game);
            }

            var before = new List<string>(256);
            var after = new List<string>(256);
            int quiet = 0, changed = 0, compositions = model.Compositions;
            const int rounds = 600;
            for (int i = 0; i < rounds; i++)
            {
                if (i % _tps == 0) Feed();
                _game.Step(1);
                TextsOf(model, before);
                long start = GC.GetAllocatedBytesForCurrentThread();
                model.Refresh(_game);
                long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
                TextsOf(model, after);
                bool same = before.Count == after.Count;
                for (int k = 0; same && k < before.Count; k++) same = ReferenceEquals(before[k], after[k]);
                if (same)
                {
                    Assert.AreEqual(0, bytes, "Ciclo " + i + ": el panel recompone sin que cambie lo que dice y no asigna.");
                    quiet++;
                }
                else
                {
                    changed++;
                }
            }

            Assert.AreEqual(compositions + rounds, model.Compositions, "Recompone en cada ciclo.");
            Assert.Greater(quiet, rounds / 2, "La mayoría de los ciclos no cambia lo que dice el panel.");
            Assert.Greater(changed, 20, "Lo que sí cambia se sigue escribiendo.");
        }

        [Test]
        public void TheComposedTargetsAndAmountsSayWhatTheStringsSay()
        {
            var t = new TextComposer(16);
            foreach (double v in new[] { 0, 1, 999, 1000, 2500, 999999, 1e6, 1.5e6, 2.25e7, 1e9, 2.5, 1000.25, 1234567.891, 3.333333 })
            {
                string at = v.ToString(CultureInfo.InvariantCulture);
                Assert.AreEqual(LineTargets.Format(v), LineTargets.AddFormat(t.Begin(), v).ToString(), at);
                Assert.AreEqual("A " + LineTargets.Format(v), LineTargets.AddFormat(t.Begin().Add("A "), v).ToString(), at);
            }

            Stock();
            ProductionLine line = BuildPress();
            Assert.Throws<ArgumentNullException>(() => LineTargets.AddFormat(null, 1));
            Assert.Throws<ArgumentNullException>(() => LinesModel.AddStatusText(null, line));
            Assert.Throws<ArgumentNullException>(() => LinesModel.AddHeatText(null, line));
            Assert.Throws<ArgumentNullException>(() => LinesModel.AddQualityText(null, line, _game.Context.Modifiers));
            Assert.Throws<ArgumentNullException>(() => LinesModel.AddSafetyText(null, line));
            Assert.Throws<ArgumentNullException>(() => LinesModel.AddPowerText(null, line));
            Assert.Throws<ArgumentNullException>(() => LinesModel.AddWearText(null, line));
        }

        [Test]
        public void LinesModelKeepsWhatItComposedUntilACycleOrALineChanges()
        {
            Stock();
            ProductionLine line = BuildPress();
            var model = new LinesModel();
            LinePanelTexts.Refresh(model, _game);
            LineCard card = model.Cards[0];
            string summary = model.SummaryText, rate = card.RateText, input = card.InputText, expand = card.ExpandText, cost = model.BuildOptions[0].CostText;
            Assert.AreEqual("MÁQUINAS 1/8", card.MachinesText);

            LinePanelTexts.Refresh(model, _game);
            Assert.AreSame(summary, model.SummaryText, "Sin un ciclo de por medio, el panel conserva lo que compuso.");
            Assert.AreSame(rate, card.RateText);

            // Las existencias de Base cambian fuera de un ciclo: el tope muestra lo que hay.
            SetAmount(ItemKeys.Ammo9, 0);
            LinesModel.StepTarget(_game, card.Key, +1);
            _game.Step(1);
            LinePanelTexts.Refresh(model, _game);
            StringAssert.Contains(" · EN BASE 0", card.TargetText);
            SetAmount(ItemKeys.Ammo9, 250);
            LinePanelTexts.Refresh(model, _game);
            StringAssert.Contains(" · EN BASE 250", card.TargetText);

            // Un ciclo recompone el panel, pero el texto cuyos datos no cambiaron sigue siendo el mismo.
            double progress = card.Progress;
            _game.Step(1);
            LinePanelTexts.Refresh(model, _game);
            Assert.Greater(card.Progress, progress, "El avance de la línea entra en cada ciclo.");
            Assert.AreSame(input, card.InputText, "Las entradas solo dependen de la receta y de las máquinas.");
            Assert.AreSame(expand, card.ExpandText);
            Assert.AreSame(cost, model.BuildOptions[0].CostText);

            // Una máquina más cambia las entradas, el coste de la siguiente y el resumen.
            Stock(brass: 1000, scrap: 1000);
            Assert.AreEqual(LineOrderStatus.Done, Run(new ExpandLineCommand(card.Key)).Status);
            LinePanelTexts.Refresh(model, _game);
            Assert.AreEqual(2, line.Machines);
            Assert.AreEqual("MÁQUINAS 2/8", card.MachinesText);
            Assert.AreNotEqual(input, card.InputText);
            Assert.AreNotEqual(expand, card.ExpandText);
            StringAssert.Contains("MÁQUINAS 2", model.SummaryText);

            // Al cerrar un ciclo, lo entregado entra en el ritmo.
            double produced = line.Produced;
            string delivered = card.RateText;
            Seconds(6);
            LinePanelTexts.Refresh(model, _game);
            Assert.Greater(line.Produced, produced);
            Assert.AreNotEqual(delivered, card.RateText);
            StringAssert.Contains("ENTREGADO " + NumberFormatter.Format(line.Produced), card.RateText);

            // Un contador escrito fuera de un ciclo también llega al resumen.
            double cycles = _game.Context.Counters.Get(ProductionCounters.AutoCycles);
            _game.Context.Counters.Add(ProductionCounters.AutoCycles, 5);
            LinePanelTexts.Refresh(model, _game);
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
            Assert.AreEqual("LÍNEAS: 0 EN MARCHA · 1 DETENIDA · 0 EN TOPE · 1 MÁQUINAS · DESGASTE MEDIO 0 %", dashboard.LinesText);
            StringAssert.StartsWith("CUELLO DE BOTELLA: FULMINANTES", dashboard.BottleneckText);
        }
    }
    /// <summary>
    /// Lo que escribían las concatenaciones del panel de líneas y del diagnóstico hasta la 0.0.96, para comparar con lo que
    /// componen (0.0.96): cada prueba del panel lo comprueba campo por campo, y que conserve la cadena cuando dice lo mismo.
    /// </summary>
    internal static class LinePanelTexts
    {
        private sealed class Memory
        {
            public int Compositions = -1;
            public readonly Dictionary<string, string> Last = new Dictionary<string, string>();
        }

        private static readonly ConditionalWeakTable<LinesModel, Memory> Memories = new ConditionalWeakTable<LinesModel, Memory>();
        private static readonly TextComposer Composer = new TextComposer(64);

        /// <summary>Casos vistos desde que se vació (cada prueba que exige casos lo vacía antes).</summary>
        internal static readonly HashSet<string> Seen = new HashSet<string>();

        internal static int Checks, Kept, Renewed;

        internal static void Reset()
        {
            Seen.Clear();
            Checks = Kept = Renewed = 0;
        }

        internal static void Refresh(LinesModel model, GameManager game)
        {
            model.Refresh(game);
            Check(model, game);
        }

        /// <summary>La causa raíz y la recomendación compuestas dicen lo que sus cadenas, solas y tras lo ya compuesto.</summary>
        internal static void Diagnoses(GameManager game)
        {
            DiagnosticsState diag;
            if (!game.Context.Services.TryGet(out diag)) return;
            ItemCatalog items = game.Context.Services.Get<EconomyState>().Catalog;
            for (int i = 0; i < diag.Lines.Count; i++) Diagnosis(diag.Lines[i], items);
        }

        /// <summary>Lo mismo para un diagnóstico.</summary>
        internal static void Diagnosis(LineDiagnosis d, ItemCatalog items)
        {
            string root = DiagnosisText.Root(d, items), remedy = DiagnosisText.Remedy(d, items);
            Assert.AreEqual(root, DiagnosisText.AddRoot(Composer.Begin(), d, items).ToString(), d.Line.Callsign);
            Assert.AreEqual("· " + root, DiagnosisText.AddRoot(Composer.Begin().Add("· "), d, items).ToString(), d.Line.Callsign);
            Assert.AreEqual(remedy, DiagnosisText.AddRemedy(Composer.Begin(), d, items).ToString(), d.Line.Callsign);
            Assert.AreEqual("· " + remedy, DiagnosisText.AddRemedy(Composer.Begin().Add("· "), d, items).ToString(), d.Line.Callsign);
            Seen.Add("raíz " + d.Root);
            Seen.Add("remedio " + d.Remedy);
            Checks += 4;
        }

        /// <summary><see cref="DiagnosisText.Root"/>, comprobando antes que las versiones compuestas dicen lo mismo.</summary>
        internal static string Root(LineDiagnosis d, ItemCatalog items)
        {
            Diagnosis(d, items);
            return DiagnosisText.Root(d, items);
        }

        /// <summary><see cref="DiagnosisText.Remedy"/>, comprobando antes que las versiones compuestas dicen lo mismo.</summary>
        internal static string Remedy(LineDiagnosis d, ItemCatalog items)
        {
            Diagnosis(d, items);
            return DiagnosisText.Remedy(d, items);
        }

        internal static void Check(LinesModel model, GameManager game)
        {
            Diagnoses(game);
            Memory m = Memories.GetOrCreateValue(model);
            if (model.Compositions == m.Compositions) return;
            m.Compositions = model.Compositions;
            LineState lines = game.Context.Services.Get<LineState>();
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            ItemCatalog items = eco.Catalog;
            Stockpile stock = eco.Base;
            PlantState plants;
            game.Context.Services.TryGet(out plants);
            DiagnosticsState diag;
            game.Context.Services.TryGet(out diag);
            UnlockState unlocks;
            game.Context.Services.TryGet(out unlocks);
            ModifierRegistry modifiers = game.Context.Modifiers;

            int b = 0;
            foreach (LineDefinition def in lines.Definitions)
            {
                LineBuildOption o = model.BuildOptions[b++];
                bool unlocked = def.RequiredUnlock == null || (unlocks != null && unlocks.IsUnlocked(def.RequiredUnlock));
                int built = lines.CountOf(def.Id);
                bool room = built < def.MaxInstances;
                bool affordable = stock.CanAfford(def.BuildCost);
                Same(m, "obra " + def.Id, !unlocked ? "PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO"
                    : !room ? "NAVE COMPLETA · " + built + "/" + def.MaxInstances + " LÍNEAS"
                    : built + "/" + def.MaxInstances + " LÍNEAS" + (o.Commissioned ? " · ENCARGADA A LA DIRECCIÓN DE PRODUCCIÓN"
                        : affordable ? string.Empty : o.CanCommission ? " · RECURSOS INSUFICIENTES: SE PUEDE ENCARGAR A LA DIRECCIÓN" : " · RECURSOS INSUFICIENTES"),
                    o.StatusText);
                Seen.Add(!unlocked ? "obra sin autorizar" : !room ? "nave completa" : o.Commissioned ? "obra encargada" : affordable ? "obra posible"
                    : o.CanCommission ? "obra encargable" : "obra sin recursos");
            }

            int producing = 0, stalled = 0, held = 0, unpowered = 0, broken = 0, service = 0, refit = 0;
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                ProductionLine line = lines.Lines[i];
                Card(m, model.Cards[i], line, items, stock, plants, diag, modifiers);
                if (line.IsProducing) producing++;
                else if (line.Status == LineStatus.Starved || line.Status == LineStatus.OutputBlocked || line.Status == LineStatus.Locked) stalled++;
                else if (line.Status == LineStatus.AtTarget) held++;
                else if (line.Status == LineStatus.NoPower) unpowered++;
                else if (line.Status == LineStatus.Broken) broken++;
                else if (line.Status == LineStatus.Maintenance) service++;
                else if (line.Status == LineStatus.Refit) refit++;
            }

            double cycles = game.Context.Counters.Get(ProductionCounters.AutoCycles);
            double accidents = game.Context.Counters.Get(ProductionCounters.Incidents);
            Same(m, "resumen", lines.Lines.Count == 0
                ? "SIN LÍNEAS CONSTRUIDAS · LA OBRA INCLUYE LA PRIMERA MÁQUINA"
                : "LÍNEAS " + lines.Lines.Count + " · MÁQUINAS " + lines.TotalMachines + " · EN MARCHA " + producing
                    + " · DETENIDAS " + stalled + " · EN TOPE " + held
                    + (unpowered > 0 ? " · SIN ENERGÍA " + unpowered : string.Empty)
                    + (broken > 0 ? " · AVERIADAS " + broken : string.Empty)
                    + (service > 0 ? " · EN MANTENIMIENTO " + service : string.Empty)
                    + (refit > 0 ? " · EN REFORMA " + refit : string.Empty)
                    + " · CICLOS AUTOMÁTICOS " + cycles.ToString("0", CultureInfo.InvariantCulture)
                    + (accidents > 0 ? " · ACCIDENTES " + accidents.ToString("0", CultureInfo.InvariantCulture) : string.Empty), model.SummaryText);
            if (unpowered > 0) Seen.Add("resumen sin energía");
            if (broken > 0) Seen.Add("resumen averiadas");
            if (service > 0) Seen.Add("resumen en mantenimiento");
            if (refit > 0) Seen.Add("resumen en reforma");
            if (accidents > 0) Seen.Add("resumen con accidentes");
        }

        private static void Card(Memory m, LineCard c, ProductionLine line, ItemCatalog items, Stockpile stock, PlantState plants, DiagnosticsState diag, ModifierRegistry modifiers)
        {
            string k = line.Key + " ";
            RecipeDefinition r = line.Recipe;
            LineDefinition def = line.Definition;
            ItemDefinition primary = items[r.Outputs[0].Item];
            Same(m, k + "máquinas", "MÁQUINAS " + line.Machines + "/" + line.MaxMachines, c.MachinesText);
            Same(m, k + "consumo", r.Inputs.IsEmpty ? "SIN CONSUMO" : r.Inputs.Scale(line.Machines).Describe(items), c.InputText);
            Same(m, k + "salida", r.Outputs.Scale(line.YieldFactor * line.Machines).Describe(items), c.OutputText);
            Same(m, k + "capacidad", "CAPACIDAD " + NumberFormatter.Format(line.NominalPerHour) + " " + primary.Name + "/H · CICLO "
                + line.EffectiveCycleSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " MIN · ENTREGADO " + NumberFormatter.Format(line.Produced)
                + (line.Spilled > 0 ? " · MERMA " + NumberFormatter.Format(line.Spilled) : string.Empty), c.RateText);
            if (line.Spilled > 0) Seen.Add("merma");
            if (r.Inputs.IsEmpty) Seen.Add("sin consumo");

            RecipeDefinition basis = line.HasQueue && line.StandingRecipe != null ? line.StandingRecipe : r;
            double inBase = Math.Floor(stock.Get(basis.Outputs[0].Item) + 1e-9);
            Same(m, k + "tope", line.HasQueue
                ? (line.HasTarget ? "TOPE PERMANENTE " + LineTargets.Format(line.TargetStock) : "SIN TOPE PERMANENTE") + " · RIGE AL AGOTAR LA COLA"
                : line.HasTarget
                    ? (line.DirectedTarget ? "TOPE DE EQUILIBRIO " : "TOPE ") + LineTargets.Format(line.TargetStock) + " · EN BASE " + LineTargets.Format(inBase)
                      + (line.DirectedTarget ? " · LO FIJA LA DIRECCIÓN DE PRODUCCIÓN" : string.Empty)
                    : "SIN TOPE DE EXISTENCIAS", c.TargetText);
            Seen.Add(line.HasQueue ? (line.HasTarget ? "tope permanente" : "sin tope permanente") : line.HasTarget ? (line.DirectedTarget ? "tope de equilibrio" : "tope") : "sin tope");

            Same(m, k + "ampliación", line.CanExpand ? "+ MÁQUINA · " + def.CostForMachine(line.Machines).Describe(items) : "LÍNEA AL MÁXIMO DE MÁQUINAS", c.ExpandText);
            if (!line.CanExpand) Seen.Add("al máximo de máquinas");
            Same(m, k + "calor", def.HasHeat ? LinesModel.HeatText(line) : string.Empty, c.HeatLine);
            if (def.HasHeat) Seen.Add(def.Station == RecipeStation.Refinery ? "reactores" : "hornos");
            Same(m, k + "banco", def.RejectRate > 0 ? LinesModel.QualityText(line, modifiers) : string.Empty, c.QualityLine);
            if (def.RejectRate > 0) Seen.Add(line.Rejected > 0 ? "rechazados" : "banco sin rechazos");
            Same(m, k + "seguridad", def.HasHazard ? LinesModel.SafetyText(line) : string.Empty, c.SafetyLine);
            if (def.HasHazard) Seen.Add(line.Incidents == 0 ? "sin accidentes" : line.Incidents == 1 ? "un accidente" : "varios accidentes");
            Same(m, k + "red", def.PowerKw > 0 ? LinesModel.PowerText(line) : string.Empty, c.PowerLine);
            Seen.Add("prioridad " + line.Priority);
            Same(m, k + "desgaste", def.HasWear ? LinesModel.WearText(line) : string.Empty, c.WearLine);
            if (def.HasWear)
            {
                if (1 - line.WearFactor > 1e-9) Seen.Add("cadencia reducida");
                if (line.MaintenanceOrdered) Seen.Add("mantenimiento ordenado");
                if (line.PartsShortReported && !line.InService) Seen.Add("faltan repuestos");
                if (line.Breakdowns > 0) Seen.Add(line.Breakdowns == 1 ? "una avería" : "varias averías");
                Seen.Add(line.MaintenancePolicy > 0 ? "mantenimiento automático" : "mantenimiento por orden");
            }

            Same(m, k + "política", line.MaintenancePolicy > 0 ? "AUTO " + NumberFormatter.FormatPercent(line.MaintenancePolicy) : "AUTO NO", c.PolicyText);
            Same(m, k + "mantenimiento", line.Broken ? "AVERIADA"
                : line.InService ? "EN MANTENIMIENTO"
                : line.MaintenanceOrdered ? "MANTENIMIENTO ORDENADO"
                : "MANTENIMIENTO · " + line.PartsForService.ToString(CultureInfo.InvariantCulture) + " REPUESTOS", c.MaintainText);

            PlantRecord plant = plants != null ? plants.Of(def) : null;
            Same(m, k + "estado", line.Status == LineStatus.Starved
                ? "SIN MATERIAL · FALTA " + Shortfall(stock, r.Inputs).Describe(items) + " POR MÁQUINA"
                : line.Status == LineStatus.Refit && plant != null && plant.Reforming != null
                    ? "EN REFORMA · " + plant.Reforming.Name + " · " + NumberFormatter.FormatPercent(plant.ReformProgress) + " · "
                        + Math.Ceiling(plant.ReformRemaining).ToString("0", CultureInfo.InvariantCulture) + " MIN"
                    : LinesModel.StatusText(line), c.StatusText);
            Seen.Add("estado " + line.Status + (line.WarmingUp ? " precalentando" : string.Empty)
                + (line.Status == LineStatus.Broken && line.InService ? " en reparación" : string.Empty)
                + ((line.Status == LineStatus.Off || line.Status == LineStatus.NoPower) && line.Running ? " con ciclo" : string.Empty));
            if (line.Status == LineStatus.Refit && plant != null && plant.Reforming != null
                && Math.Ceiling(plant.ReformRemaining) != Math.Round(plant.ReformRemaining)) Seen.Add("reforma con minutos a medias");
            if (line.Status == LineStatus.Starved && Shortfall(stock, r.Inputs).Count > 1) Seen.Add("faltan varios");
            if (line.Status == LineStatus.Starved && Shortfall(stock, r.Inputs).Count == 0) Seen.Add("falta nada");

            // Utillajes montables en cola: el texto de cada orden y de la cola entera.
            IReadOnlyList<QueueEntry> q = line.Queue;
            for (int j = 0; j < q.Count; j++)
            {
                QueueEntry e = q[j];
                QueueRow row = c.QueueRows[j];
                string item = items[e.Recipe.Outputs[0].Item].Name;
                Same(m, k + "orden " + j, e.Mode == QueueMode.Lot
                    ? (j + 1) + " · LOTE " + LineTargets.Format(Math.Floor(e.Delivered + 1e-9)) + "/" + LineTargets.Format(e.Amount) + " " + item
                    : e.Mode == QueueMode.Stock
                        ? (j + 1) + " · EXISTENCIAS " + LineTargets.Format(Math.Floor(e.Stock + 1e-9)) + "/" + LineTargets.Format(e.Amount) + " " + item
                        : (j + 1) + " · CONTINUA · " + item, row.Text);
                bool active = j == line.QueueActive;
                bool retooling = active && line.Status == LineStatus.Retooling;
                bool working = active && (line.IsProducing || line.Running);
                Same(m, k + "estado de la orden " + j, retooling ? "MONTANDO UTILLAJE"
                    : working ? "EN CURSO"
                    : active ? "VIGENTE · " + LineQueue.StateLabel(e.State)
                    : LineQueue.StateLabel(e.State), row.StateText);
                Seen.Add("orden " + e.Mode);
                Seen.Add(retooling ? "orden montando" : working ? "orden en curso" : active ? "orden vigente" : "orden " + e.State);
            }

            RecipeDefinition permanent = line.StandingRecipe ?? line.Recipe;
            string standing = ShortLabel(permanent, items);
            Same(m, k + "cola", q.Count == 0
                ? "SIN COLA DE FABRICACIÓN · RÉGIMEN PERMANENTE " + standing + (line.LotsCompleted > 0 ? " · " + Lots(line.LotsCompleted) : string.Empty)
                : "COLA " + q.Count + "/" + LineQueue.MaxEntries + (line.QueueActive >= 0 ? " · VIGENTE " + (line.QueueActive + 1) : " · DESPACHANDO")
                    + " · " + line.QueueSwitches.ToString(CultureInfo.InvariantCulture) + (line.QueueSwitches == 1 ? " CAMBIO" : " CAMBIOS")
                    + (line.LotsCompleted > 0 ? " · " + Lots(line.LotsCompleted) : string.Empty) + " · PERMANENTE " + standing, c.QueueLine);
            if (q.Count > 0) Seen.Add(line.QueueActive >= 0 ? "cola vigente" : "cola despachando");
            if (q.Count > 0) Seen.Add(line.QueueSwitches == 1 ? "un cambio" : "cambios " + Math.Min(2, line.QueueSwitches));
            if (line.LotsCompleted > 0) Seen.Add(line.LotsCompleted == 1 ? "un lote cumplido" : "varios lotes cumplidos");
            if (permanent.ShortLabel == null && items[permanent.Outputs[0].Item].Name.StartsWith("CARTUCHOS ", StringComparison.Ordinal)) Seen.Add("etiqueta recortada");
            if (permanent.ShortLabel != null && permanent.ShortLabel != items[permanent.Outputs[0].Item].Name) Seen.Add("etiqueta propia");

            LineDiagnosis d = diag != null ? diag.Of(line) : null;
            string diagnosis = string.Empty;
            if (d != null && d.Minutes > 0)
            {
                string head = "DIAGNÓSTICO 1H: UTILIZACIÓN " + DiagnosisText.Percent(d.Working);
                diagnosis = d.Brake == LineBrake.None
                    ? head + " · SIN FRENO" + (d.Constraint ? " · CUELLO DE BOTELLA DE " + DiagnosisText.Count(d.Constrains, "LÍNEA", "LÍNEAS") : string.Empty)
                    : head + " · FRENO: " + DiagnosisText.BrakeWithShare(d, items) + " · CAUSA RAÍZ: " + DiagnosisText.Root(d, items)
                        + " · RECOMENDACIÓN: " + DiagnosisText.Remedy(d, items)
                        + (d.Constraint ? " · CUELLO DE BOTELLA DE " + DiagnosisText.Count(d.Constrains, "LÍNEA", "LÍNEAS") : string.Empty);
                Seen.Add(d.Brake == LineBrake.None ? "diagnóstico sin freno" : "diagnóstico con freno");
                if (d.Constraint) Seen.Add(d.Brake == LineBrake.None ? "cuello sin freno" : "cuello con freno");
            }

            Same(m, k + "diagnóstico", diagnosis, c.DiagnosisText);
        }

        private static string Lots(int n) => n + (n == 1 ? " LOTE CUMPLIDO" : " LOTES CUMPLIDOS");

        private static string ShortLabel(RecipeDefinition r, ItemCatalog items)
        {
            if (r.ShortLabel != null) return r.ShortLabel;
            string name = items[r.Outputs[0].Item].Name;
            return name.StartsWith("CARTUCHOS ", StringComparison.Ordinal) ? name.Substring(10) : name;
        }

        private static ItemBundle Shortfall(Stockpile stock, ItemBundle inputs)
        {
            var missing = new List<ItemAmount>(inputs.Count);
            for (int i = 0; i < inputs.Count; i++)
            {
                double gap = inputs[i].Amount - stock.Get(inputs[i].Item);
                if (gap > 1e-9) missing.Add(new ItemAmount(inputs[i].Item, gap));
            }

            return new ItemBundle(missing);
        }

        private static void Same(Memory m, string key, string expected, string actual)
        {
            Checks++;
            Assert.AreEqual(expected, actual, key);
            string last;
            if (m.Last.TryGetValue(key, out last) && last == expected)
            {
                Assert.AreSame(last, actual, key + ": dice lo mismo y conserva la cadena");
                Kept++;
            }
            else if (last != null)
            {
                Renewed++;
            }

            m.Last[key] = actual;
        }
    }
}
