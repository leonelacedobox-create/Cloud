using System;
using System.Globalization;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Numerics;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Storage;
using Retaguardia.Industry;
using Retaguardia.Industry.Diagnostics;
using Retaguardia.Industry.Fuel;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Power;
using Retaguardia.Industry.Recycling;
using Retaguardia.Industry.Telemetry;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>Combustible y refinería de diésel (0.0.22).</summary>
    public sealed class FuelTests
    {
        private GameManager _game;
        private EconomyState _eco;
        private LineState _lines;
        private PowerGridState _grid;
        private FuelState _fuel;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _eco = _game.Context.Services.Get<EconomyState>();
            _lines = _game.Context.Services.Get<LineState>();
            _grid = _game.Context.Services.Get<PowerGridState>();
            _fuel = _game.Context.Services.Get<FuelState>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private double Amount(string key) => _eco.Base.Get(_eco.Catalog.Require(key));

        private void SetAmount(string key, double amount) => _eco.Base.SetAmount(_eco.Catalog.Require(key), amount);

        private double Counter(string key) => _game.Context.Counters.Get(key);

        /// <summary>Avanza en tramos cortos vaciando la chatarra del desguace para que las líneas no topen.</summary>
        private void Seconds(double seconds)
        {
            long ticks = (long)System.Math.Round(seconds * _tps);
            while (ticks > 0)
            {
                long step = System.Math.Min(ticks, 20);
                SetAmount(ItemKeys.Scrap, 0);
                _game.Step(step);
                ticks -= step;
            }
        }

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

        private void Funds()
        {
            SetAmount(ItemKeys.Scrap, 500);
            SetAmount(ItemKeys.Brass, 200);
            SetAmount(ItemKeys.Chemicals, 200);
            SetAmount(ItemKeys.SpareParts, 50);
        }

        private ProductionLine Build(string type, int machines = 1)
        {
            Funds();
            BuildLineCommand cmd = Run(new BuildLineCommand(type));
            Assert.AreEqual(LineOrderStatus.Done, cmd.Status, type);
            ProductionLine line;
            _lines.TryGet(cmd.LineKey, out line);
            for (int i = 1; i < machines; i++)
            {
                Funds();
                Assert.AreEqual(LineOrderStatus.Done, Run(new ExpandLineCommand(line.Key)).Status);
            }

            return line;
        }

        private void Priority(ProductionLine line, PowerPriority priority)
        {
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetLinePriorityCommand(line.Key, priority)).Status);
        }

        private bool Logged(string text) => _game.Log.FindLatestContaining(text).IsValid;

        /// <summary>El último parte del jefe de red que contiene <paramref name="text"/>, entero (0.0.96).</summary>
        private string GridSaid(string text)
        {
            var e = _game.Log.FindLatestContaining(text);
            Assert.IsTrue(e.IsValid, text);
            Assert.AreEqual(PowerSystem.GridCallsign, e.Origin, text);
            return e.Message;
        }

        /// <summary>
        /// Red autorizada con un grupo de 60 KW y tres líneas: fundición (45 KW, NORMAL),
        /// fundición (30 KW, BAJA) y refinería de fosfatos (10 KW, NORMAL). 85 KW sobre la
        /// acometida restringida de 45: el grupo carga 40 KW.
        /// </summary>
        private void GridLoad(out ProductionLine a, out ProductionLine b, out ProductionLine r)
        {
            Grant("unl.power.grid", "unl.lines.foundry", "unl.lines.refinery");
            Funds();
            Assert.AreEqual(LineOrderStatus.Done, Run(new BuildGeneratorCommand("gen.diesel.60")).Status);
            a = Build("line.foundry", 3);
            b = Build("line.foundry", 2);
            r = Build("line.refinery");
            Priority(b, PowerPriority.Low);
            SetAmount(ItemKeys.Fuel, 300);
            Seconds(25);
            Assert.AreEqual(85, _grid.DemandKw, 1e-9);
            Assert.AreEqual(12, _grid.FuelPerHour, 1e-9, "40 KW × 0,3 L/KWH.");
        }

        [Test]
        public void CatalogDefinesDieselRefineryFuelDepotAndMotorPool()
        {
            GameCatalog catalog = _game.Context.Services.Get<GameCatalog>();
            LineDefinition diesel = catalog.Lines.Require("line.diesel");
            Assert.AreEqual("REFINERÍA DE DIÉSEL", diesel.Name);
            Assert.AreEqual(RecipeStation.Distillery, diesel.Station);
            Assert.AreEqual(FuelState.Unlock, diesel.RequiredUnlock);
            Assert.AreEqual("rec.auto.crude.pump", diesel.DefaultRecipe);

            RecipeDefinition pump = catalog.Recipes.Require("rec.auto.crude.pump");
            RecipeDefinition distill = catalog.Recipes.Require("rec.auto.diesel");
            RecipeDefinition hydro = catalog.Recipes.Require("rec.auto.diesel.hydro");
            ItemId crude = _eco.Catalog.Require(ItemKeys.Crude);
            ItemId fuel = _eco.Catalog.Require(ItemKeys.Fuel);
            Assert.AreEqual(0, pump.Inputs.Count);
            Assert.AreEqual(crude, pump.Outputs[0].Item);
            Assert.AreEqual(6, pump.Outputs[0].Amount, 1e-12);
            Assert.AreEqual(fuel, distill.Outputs[0].Item);
            Assert.AreEqual(8, distill.Inputs[0].Amount, 1e-12);
            Assert.AreEqual(6.4, distill.Outputs[0].Amount, 1e-12);
            Assert.AreEqual(8.6, hydro.Outputs[0].Amount, 1e-12);
            Assert.IsTrue(8 * 0.88 >= 6.4 * 0.85, "La destilación no crea masa.");

            PlantDefinition plant = catalog.Plants.Require("plant.diesel");
            Assert.AreEqual("line.diesel", plant.Line.Id);
            Assert.AreEqual(4, plant.Milestones.Count);

            Assert.AreEqual(2, catalog.MotorPool.Count);
            MotorPoolDutyDefinition liaison = catalog.MotorPool.Require("duty.liaison");
            MotorPoolDutyDefinition casings = catalog.MotorPool.Require("duty.casings");
            Assert.AreEqual(DutyService.Ration, liaison.Service);
            Assert.AreEqual(16.8, liaison.Liters, 1e-9, "Camioneta 4x4: 14 L/100 KM × 120 KM.");
            Assert.AreEqual(DutyService.Casings, casings.Service);
            Assert.AreEqual(28, casings.Liters, 1e-9, "Camión 6x6: 35 L/100 KM × 80 KM.");

            Facility depot = _eco.Base.Layout.FacilityOf(fuel);
            Assert.AreEqual("fac.base.fuel", depot.Definition.Id);
            Assert.AreSame(depot, _eco.Base.Layout.FacilityOf(crude));
            Assert.AreEqual(800, depot.Capacity, 1e-9);
        }

        [Test]
        public void DieselRefineryPumpsCrudeAndDistillsFuel()
        {
            Funds();
            Assert.AreEqual(LineOrderStatus.Locked, Run(new BuildLineCommand("line.diesel")).Status);
            Grant(FuelState.Unlock);
            ProductionLine line = Build("line.diesel");
            SetAmount(ItemKeys.Fuel, 0);
            Seconds(120);
            double crude = Amount(ItemKeys.Crude);
            Assert.Greater(crude, 0, "El bombeo llena el parque de combustibles de crudo.");
            Assert.AreEqual(0, Amount(ItemKeys.Fuel), 1e-12);

            Assert.AreEqual(LineOrderStatus.Done, Run(new RetoolLineCommand(line.Key, "rec.auto.diesel")).Status);
            SetAmount(ItemKeys.Crude, 200);
            Seconds(200);
            Assert.Greater(Amount(ItemKeys.Fuel), 0, "La columna destila gasóleo del crudo.");
            Assert.Less(Amount(ItemKeys.Crude), 200);

            var model = new FuelModel();
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            StringAssert.StartsWith("REFINERÍA DE DIÉSEL: 1 LÍNEA, 1 MÁQUINA", model.RefineryText);
            StringAssert.Contains("L/H DE GASÓLEO", model.RefineryText);
        }

        [Test]
        public void FleetReserveIsAFloorForGenerators()
        {
            ProductionLine a, b, r;
            GridLoad(out a, out b, out r);
            SetAmount(ItemKeys.Fuel, 39);
            Seconds(1);
            Assert.IsFalse(_grid.FuelOut, "Sin autorización los grupos queman hasta el último litro.");
            Assert.Less(Amount(ItemKeys.Fuel), 39);

            Grant(FuelState.Unlock);
            SetAmount(ItemKeys.Fuel, 39);
            Seconds(1);
            Assert.IsTrue(_grid.FuelOut);
            Assert.AreEqual(39, Amount(ItemKeys.Fuel), 1e-9, "La reserva de flota no se quema.");
            Assert.AreEqual(FuelState.DefaultReserve, _grid.FuelFloor, 1e-12);
            Assert.AreEqual("GRUPOS ELECTRÓGENOS PARADOS: GASÓLEO EN RESERVA DE FLOTA (40 L). LA RED QUEDA CON LA ACOMETIDA CIVIL.", GridSaid("GRUPOS ELECTRÓGENOS PARADOS"));
            Assert.AreEqual(Precedence.Flash, _game.Log.FindLatestContaining("GRUPOS ELECTRÓGENOS PARADOS").Precedence);
            Assert.IsTrue(_fuel.ReserveBreached);
            Assert.IsTrue(Logged("GASÓLEO POR DEBAJO DE LA RESERVA DE FLOTA: 39 L DE 40 L"));

            SetAmount(ItemKeys.Fuel, 45);
            Seconds(1);
            Assert.IsFalse(_grid.FuelOut);
            Assert.IsFalse(_fuel.ReserveBreached);
            Assert.IsTrue(Logged("RESERVA DE FLOTA RESTABLECIDA"));
            Seconds(30);
            Assert.AreEqual(FuelRegime.Minimum, _fuel.Effective, "5 L sobre la reserva: el jefe de combustibles pasa a MÍNIMO.");
            Assert.AreEqual(45, Amount(ItemKeys.Fuel), 0.1, "Lo que queda cabe en la acometida: los grupos no queman.");

            Assert.AreEqual(LineOrderStatus.Done, Run(new SetFuelRegimeCommand(FuelRegime.Free)).Status);
            Seconds(30);
            Assert.AreEqual(40, Amount(ItemKeys.Fuel), 1e-6, "Régimen LIBRE por orden: el grupo para al tocar la reserva.");
        }

        [Test]
        public void RationedAndMinimumRegimesCutLowAndNormalLines()
        {
            ProductionLine a, b, r;
            GridLoad(out a, out b, out r);
            Assert.AreEqual(LineOrderStatus.Locked, Run(new SetFuelRegimeCommand(FuelRegime.Rationed)).Status);
            Grant(FuelState.Unlock);

            Assert.AreEqual(LineOrderStatus.Done, Run(new SetFuelRegimeCommand(FuelRegime.Rationed)).Status);
            Assert.IsFalse(_fuel.Auto);
            Assert.AreEqual(FuelRegime.Rationed, _fuel.Effective);
            Seconds(1);
            Assert.AreEqual(1, _grid.RationedLines);
            Assert.AreEqual(PowerCut.Rationed, b.Cut, "La línea de prioridad BAJA se queda sin grupos.");
            Assert.IsFalse(b.Powered);
            Assert.IsTrue(a.Powered);
            Assert.IsTrue(r.Powered);
            Assert.AreEqual(55, _grid.DemandKw, 1e-9);
            Assert.AreEqual(3, _grid.FuelPerHour, 1e-9, "10 KW sobre la acometida × 0,3 L/KWH.");
            Assert.AreEqual(12, _grid.ProjectedFuelPerHour, 1e-9, "La autonomía se mide al consumo sin racionar.");
            Assert.AreEqual("RACIONAMIENTO DE GASÓLEO: SIN GRUPOS PARA SU PRIORIDAD", b.Detail, "Texto de estado de la línea cortada.");

            Assert.AreEqual(LineOrderStatus.Done, Run(new SetFuelRegimeCommand(FuelRegime.Minimum)).Status);
            Seconds(1);
            Assert.AreEqual(2, _grid.RationedLines);
            Assert.AreEqual(PowerCut.Rationed, r.Cut, "En MÍNIMO cae también la NORMAL más reciente.");
            Assert.IsTrue(a.Powered, "Lo que queda cabe en la acometida civil.");
            Assert.AreEqual(45, _grid.DemandKw, 1e-9);
            Assert.AreEqual(0, _grid.FuelPerHour, 1e-9);

            Assert.AreEqual(LineOrderStatus.Done, Run(new SetFuelRegimeCommand(FuelRegime.Free)).Status);
            Seconds(1);
            Assert.AreEqual(0, _grid.RationedLines);
            Assert.IsTrue(b.Powered);
            Assert.AreEqual(PowerCut.None, b.Cut);
            Assert.AreEqual(LineOrderStatus.NoChange, Run(new SetFuelRegimeCommand(FuelRegime.Free)).Status);
        }

        [Test]
        public void AutoRegimeStepsWithHysteresis()
        {
            Assert.AreEqual(FuelRegime.Free, FuelSystem.Decide(FuelRegime.Free, 9));
            Assert.AreEqual(FuelRegime.Rationed, FuelSystem.Decide(FuelRegime.Free, 7.9));
            Assert.AreEqual(FuelRegime.Rationed, FuelSystem.Decide(FuelRegime.Free, 0), "Un escalón por ciclo.");
            Assert.AreEqual(FuelRegime.Rationed, FuelSystem.Decide(FuelRegime.Rationed, 12), "Histéresis: no sale hasta 16 H.");
            Assert.AreEqual(FuelRegime.Free, FuelSystem.Decide(FuelRegime.Rationed, 16.1));
            Assert.AreEqual(FuelRegime.Minimum, FuelSystem.Decide(FuelRegime.Rationed, 2.9));
            Assert.AreEqual(FuelRegime.Minimum, FuelSystem.Decide(FuelRegime.Minimum, 5));
            Assert.AreEqual(FuelRegime.Rationed, FuelSystem.Decide(FuelRegime.Minimum, 6.1));
            Assert.AreEqual(FuelRegime.Rationed, FuelSystem.Decide(FuelRegime.Minimum, double.PositiveInfinity));

            ProductionLine a, b, r;
            GridLoad(out a, out b, out r);
            Grant(FuelState.Unlock);
            SetAmount(ItemKeys.Fuel, 40 + 12 * 2.5);
            Seconds(0.3);
            Assert.AreEqual(FuelRegime.Minimum, _fuel.Effective, "2,5 H de autonomía sobre la reserva: dos escalones.");
            Assert.IsTrue(_fuel.Auto);
            Assert.IsTrue(_fuel.LowAutonomy);
            Assert.IsTrue(Logged("RACIONAMIENTO AUTOMÁTICO: RÉGIMEN MÍNIMO"));
            Assert.IsTrue(Logged("AUTONOMÍA DE GRUPOS ELECTRÓGENOS:"));
            Assert.AreEqual(2, _grid.RationedLines);

            SetAmount(ItemKeys.Fuel, 40 + 12 * 20);
            Seconds(0.3);
            Assert.AreEqual(FuelRegime.Free, _fuel.Effective);
            Assert.IsFalse(_fuel.LowAutonomy);
            Assert.AreEqual(4, _fuel.RegimeChanges);
        }

        [Test]
        public void LiaisonRunBurnsFleetFuelOrMissesTheQuota()
        {
            Grant("unl.power.grid");
            SetAmount(ItemKeys.Fuel, 100);
            _game.Step(4800);
            Assert.AreEqual(160, Amount(ItemKeys.Fuel), 1e-9, "Sin autorización la flota del Alto Mando trae el cupo.");
            Assert.AreEqual(0, _fuel.FleetFuel, 1e-12);

            Grant(FuelState.Unlock);
            SetAmount(ItemKeys.Fuel, 100);
            _game.Step(4800);
            Assert.AreEqual(100 - 16.8 + 30, Amount(ItemKeys.Fuel), 1e-9, "Con el racionamiento autorizado el cupo de los grupos baja a la mitad.");
            DutyRecord liaison = _fuel.Of(DutyService.Ration);
            Assert.AreEqual(1, liaison.Runs);
            Assert.AreEqual(16.8, liaison.Liters, 1e-9);
            Assert.AreEqual(16.8, Counter(ProductionCounters.FleetFuel), 1e-9);
            Assert.AreEqual(30, Counter(ProductionCounters.RationLiters) - 60, 1e-9);
            Assert.AreEqual("CUPO DE GASÓLEO DEL ALTO MANDO RECIBIDO: 30 L (ENLACE: 16.8 L).", GridSaid("CUPO DE GASÓLEO DEL ALTO MANDO RECIBIDO"));

            SetAmount(ItemKeys.Fuel, 10);
            double rations = Counter(ProductionCounters.FuelRations);
            _game.Step(4800);
            Assert.AreEqual(10, Amount(ItemKeys.Fuel), 1e-9, "Sin gasóleo para el viaje no se recoge el cupo.");
            Assert.AreEqual(rations, Counter(ProductionCounters.FuelRations), 1e-12);
            Assert.AreEqual(1, liaison.Missed);
            Assert.IsTrue(liaison.LastMissed);
            Assert.AreEqual(1, Counter(ProductionCounters.DutiesMissed), 1e-12);
            Assert.IsTrue(Logged("ENLACE CON EL ALTO MANDO CANCELADO: CAMIONETA 4X4 SIN GASÓLEO PARA 120 KM (FALTAN 6.8 L). CUPO DE GASÓLEO DEL ALTO MANDO NO RECOGIDO"));

            var model = new FuelModel();
            model.Refresh(_game);
            Assert.IsTrue(model.Duties[0].Alert);
            Assert.AreEqual("1 SALIDA · 1 CANCELADA · 16.8 L", model.Duties[0].StatsText);
            Assert.IsTrue(model.Alert);
        }

        [Test]
        public void PerimeterDepletesWithSiphonedFuel()
        {
            Assert.AreEqual(1, FuelState.PerimeterFactor(0), 1e-12);
            Assert.AreEqual(1, FuelState.PerimeterFactor(600), 1e-12);
            Assert.AreEqual(0.6, FuelState.PerimeterFactor(900), 1e-12);
            Assert.AreEqual(0.2, FuelState.PerimeterFactor(1200), 1e-12);
            Assert.AreEqual(0.2, FuelState.PerimeterFactor(5000), 1e-12);
            Assert.AreEqual(0.95, FuelState.PerimeterFactor(630), 1e-12, "Escalones de 5 puntos.");

            Grant("unl.power.grid");
            SetAmount(ItemKeys.Fuel, 0);
            Assert.AreEqual(Industry.Manual.OrderStatus.Accepted, Run(new Industry.Manual.ManualOrderCommand("rec.manual.fuel", 1)).Status);
            _game.Step(15 * _tps);
            Assert.AreEqual(5, Amount(ItemKeys.Fuel), 1e-9);
            Assert.AreEqual(5, _fuel.Siphoned, 1e-9, "El trasvase cuenta lo recuperado aunque el racionamiento no esté autorizado.");
            Assert.AreEqual(1, _game.Context.Modifiers.Factor(FuelState.PerimeterStat), 1e-12);

            // Partida con 900 L ya trasvasados: el perímetro rinde el 60 %.
            Core.Json.JsonObject saved = _fuel.CaptureState();
            saved.Set("siphoned", 900.0);
            _fuel.RestoreState(saved, new Core.Persistence.RestoreContext(_game.Context));
            Assert.AreEqual(0.6, _game.Context.Modifiers.Factor(FuelState.PerimeterStat), 1e-12);
            Run(new Industry.Manual.ManualOrderCommand("rec.manual.fuel", 1));
            _game.Step(15 * _tps);
            Assert.AreEqual(5 + 3, Amount(ItemKeys.Fuel), 1e-9);
            Assert.AreEqual(903, _fuel.Siphoned, 1e-9);

            saved.Set("siphoned", 1181.0);
            _fuel.RestoreState(saved, new Core.Persistence.RestoreContext(_game.Context));
            Assert.AreEqual(0.25, _game.Context.Modifiers.Factor(FuelState.PerimeterStat), 1e-12);
            Run(new Industry.Manual.ManualOrderCommand("rec.manual.fuel", 1));
            _game.Step(15 * _tps);
            Assert.AreEqual(0.2, _game.Context.Modifiers.Factor(FuelState.PerimeterStat), 1e-12);
            Assert.IsTrue(Logged("PERÍMETRO AGOTADO: 1182 L TRASVASADOS"));

            var model = new FuelModel();
            Grant(FuelState.Unlock);
            Seconds(0.1);
            model.Refresh(_game);
            Assert.AreEqual("TRASVASE DEL PERÍMETRO: 1182 L RECUPERADOS · RENDIMIENTO 20 % · PERÍMETRO AGOTADO", model.PerimeterText);
            Assert.IsTrue(model.PerimeterLow);
        }

        [Test]
        public void CasingsRemesaIsWithheldWithoutFuelForTheTruck()
        {
            Grant(RecyclingState.Unlock, FuelState.Unlock);
            RecyclingState recycling = _game.Context.Services.Get<RecyclingState>();
            SetAmount(ItemKeys.Fuel, 20);
            Seconds(480.2);
            Assert.AreEqual(0, recycling.Remesas);
            Assert.AreEqual(1, recycling.Withheld);
            Assert.AreEqual(0, Amount(ItemKeys.SpentLight), 1e-12);
            Assert.IsTrue(Logged("RECOGIDA DE VAINAS EN EL FRENTE CANCELADO: CAMIÓN 6X6 SIN GASÓLEO PARA 80 KM (FALTAN 8 L). REMESA DE VAINAS RETENIDA EN EL FRENTE"));

            SetAmount(ItemKeys.Fuel, 50);
            Seconds(480);
            Assert.AreEqual(1, recycling.Remesas);
            Assert.AreEqual(22, Amount(ItemKeys.Fuel), 1e-9);
            Assert.AreEqual(1, _fuel.Of(DutyService.Casings).Runs);
        }

        [Test]
        public void ReserveOrderRoundsClampsAndNeedsAuthorization()
        {
            Assert.AreEqual(LineOrderStatus.Locked, Run(new SetFleetReserveCommand(100)).Status);
            Assert.IsTrue(Logged("RESERVA DE FLOTA DENEGADA"));
            Assert.AreEqual(LineOrderStatus.Locked, Run(new SetFuelRegimeCommand(FuelRegime.Minimum)).Status);
            Assert.IsNull(FuelModel.StepReserve(null, 1));

            Grant(FuelState.Unlock);
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetFleetReserveCommand(107)).Status);
            Assert.AreEqual(100, _fuel.FleetReserve, 1e-12);
            Assert.IsTrue(Logged("RESERVA DE FLOTA FIJADA EN 100 L (5 SALIDAS DE ENLACE)"));
            Assert.AreEqual(LineOrderStatus.NoChange, Run(new SetFleetReserveCommand(95)).Status);
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetFleetReserveCommand(99999)).Status);
            double cap = _eco.Base.Capacity(_eco.Catalog.Require(ItemKeys.Fuel));
            Assert.AreEqual(System.Math.Floor(cap / 20) * 20, _fuel.FleetReserve, 1e-9);
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetFleetReserveCommand(-5)).Status);
            Assert.AreEqual(0, _fuel.FleetReserve, 1e-12);
            Assert.AreEqual(LineOrderStatus.Invalid, Run(new SetFleetReserveCommand(double.NaN)).Status);

            FuelModel.StepReserve(_game, 1);
            _game.Step(1);
            Assert.AreEqual(20, _fuel.FleetReserve, 1e-12);
            FuelModel.SetRegime(_game, FuelRegime.Rationed, false);
            _game.Step(1);
            Assert.AreEqual(FuelRegime.Rationed, _fuel.Regime);
            Assert.IsFalse(_fuel.Auto);
            FuelModel.SetRegime(_game, FuelRegime.Rationed, true);
            _game.Step(1);
            Assert.IsTrue(_fuel.Auto);
        }

        [Test]
        public void FuelStateSurvivesSaveLoadWithIdenticalHash()
        {
            ProductionLine a, b, r;
            GridLoad(out a, out b, out r);
            Grant(FuelState.Unlock);
            Run(new SetFleetReserveCommand(80));
            Run(new SetFuelRegimeCommand(FuelRegime.Rationed));
            SetAmount(ItemKeys.Fuel, 10);
            _game.Step(4800);
            Assert.AreEqual(1, _fuel.Missed);
            SetAmount(ItemKeys.Fuel, 200);
            Seconds(3);

            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                FuelState fuel = load.Game.Context.Services.Get<FuelState>();
                Assert.AreEqual(80, fuel.FleetReserve, 1e-12);
                Assert.IsFalse(fuel.Auto);
                Assert.AreEqual(FuelRegime.Rationed, fuel.Regime);
                Assert.AreEqual(FuelRegime.Rationed, fuel.Effective);
                Assert.AreEqual(1, fuel.Missed);
                Assert.AreEqual(1, fuel.Of(DutyService.Ration).Missed);
                Assert.IsTrue(fuel.Of(DutyService.Ration).LastMissed);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                EconomyState eco = load.Game.Context.Services.Get<EconomyState>();
                for (int i = 0; i < 30; i++)
                {
                    SetAmount(ItemKeys.Scrap, 0);
                    eco.Base.SetAmount(_eco.Catalog.Require(ItemKeys.Scrap), 0);
                    _game.Step(20);
                    load.Game.Step(20);
                }

                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Reserva, régimen y servicios se guardan con la partida.");
                Assert.AreEqual(1, load.Game.Context.Services.Get<PowerGridState>().RationedLines);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void ModelsReportFuelStateAndDashboardLine()
        {
            var model = new FuelModel();
            model.Refresh(_game);
            Assert.IsFalse(model.Visible, "Sin refinería ni autorización no hay panel.");

            ProductionLine a, b, r;
            GridLoad(out a, out b, out r);
            Grant(FuelState.Unlock);
            SetAmount(ItemKeys.Fuel, 40 + 12 * 6);
            Seconds(1);
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            Assert.IsTrue(model.Active);
            StringAssert.StartsWith("GASÓLEO 112/", model.StockText);
            StringAssert.Contains("PARQUE DE COMBUSTIBLES", model.StockText);
            Assert.AreEqual(FuelRegime.Rationed, model.Regime);
            Assert.IsTrue(model.Auto);
            StringAssert.StartsWith("RÉGIMEN RACIONADO (AUTOMÁTICO) · GRUPOS SOLO PARA PRIORIDAD NORMAL Y ALTA · 1 LÍNEA SIN GRUPOS", model.RegimeText);
            StringAssert.StartsWith("AUTONOMÍA DE GRUPOS 6.0 H SOBRE LA RESERVA · CONSUMO SIN RACIONAR 12.0 L/H", model.AutonomyText);
            Assert.AreEqual("RESERVA DE FLOTA 40 L · 2 SALIDAS DE ENLACE", model.ReserveText);
            Assert.AreEqual("SIN REFINERÍA DE DIÉSEL · CONSTRUIR EN LÍNEAS AUTOMÁTICAS", model.RefineryText);
            Assert.AreEqual(2, model.Duties.Count);
            Assert.AreEqual("ENLACE CON EL ALTO MANDO", model.Duties[0].Name);
            Assert.AreEqual("CAMIONETA 4X4 · 120 KM · 16.8 L POR SALIDA", model.Duties[0].VehicleText);
            StringAssert.StartsWith("PRÓXIMA SALIDA EN", model.Duties[0].NextText);
            Assert.AreEqual("PROGRAMA DE VAINAS NO AUTORIZADO", model.Duties[1].NextText);
            Assert.IsFalse(model.Alert);
            Assert.Greater(model.ReserveFill, 0);

            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(_game);
            StringAssert.StartsWith("COMBUSTIBLE: RÉGIMEN RACIONADO (AUTOMÁTICO) · AUTONOMÍA DE GRUPOS 6.0 H", dashboard.FuelText);
            Assert.IsFalse(dashboard.FuelAlert);
        }

        /// <summary>
        /// 0.0.96: el panel de combustible y las líneas del tablero componen sus textos y solo crean la cadena del que dice
        /// otra cosa. En cada minuto dicen lo mismo que unos recién creados y lo que no cambia es la misma cadena, con
        /// regímenes automáticos y por orden, reserva de flota, refinería, salidas y taller.
        /// </summary>
        [Test]
        public void TheFuelPanelSignsTheLitresAsTheyAreWritten()
        {
            // Antes de la 0.0.96 la firma anotaba Math.Round de los litros (al par) y el texto los escribe con "0" (lejos
            // de cero): de 244,4 a 244,5 L la firma seguía en 244 y el texto se quedaba en 244 cuando uno nuevo decía 245.
            // El porcentaje del parque no se anotaba: con los mismos litros redondeados podía pasar del 31 % al 30 %.
            ProductionLine a, b, r;
            GridLoad(out a, out b, out r);
            Grant(FuelState.Unlock);
            Build("line.diesel");
            var model = new FuelModel();
            int moved = 0;
            string last = null;
            foreach (double liters in new[] { 244.4, 244.5, 244.6, 245.5, 246.4, 246.5, 244.0, 244.4, 0.4, 0.5, 1.5, 2.5, 2.4, 120.5, 121.5, 80.0 })
            {
                SetAmount(ItemKeys.Fuel, liters);
                SetAmount(ItemKeys.Crude, liters / 2);
                model.Refresh(_game);
                var fresh = new FuelModel();
                fresh.Refresh(_game);
                string what = "combustible con " + liters.ToString(System.Globalization.CultureInfo.InvariantCulture) + " L: ";
                PanelTexts.AreEqual(PanelTexts.Of(fresh), PanelTexts.Of(model), what);
                if (last != null && last != model.StockText) moved++;
                last = model.StockText;
            }

            Assert.Greater(moved, 10, "Las existencias cambian con cada cantidad.");
        }

        [Test]
        public void ThePerimeterLineFollowsItsYieldStepByStep()
        {
            // El rendimiento del perímetro baja a escalones de 5 puntos que no caen en litros enteros: de 618,6 a 619,0 L el
            // texto de los litros sigue diciendo 619 y el rendimiento pasa del 100 % al 95 % («VEHÍCULOS AGOTÁNDOSE»). La firma
            // anota el rendimiento como se escribe y sus tramos (0.0.96); el texto, con la concatenación de siempre.
            ProductionLine a, b, r;
            GridLoad(out a, out b, out r);
            Grant(FuelState.Unlock);
            Seconds(1);
            var model = new FuelModel();
            var seen = new System.Collections.Generic.HashSet<string>();
            int yieldOnly = 0;
            string lastText = null;
            double lastYield = -1;
            for (double siphoned = 590; siphoned < 1230; siphoned += 0.37)
            {
                Core.Json.JsonObject saved = _fuel.CaptureState();
                saved.Set("siphoned", siphoned);
                _fuel.RestoreState(saved, new Core.Persistence.RestoreContext(_game.Context));
                model.Refresh(_game);
                var fresh = new FuelModel();
                fresh.Refresh(_game);
                string what = "trasvase de " + siphoned.ToString("0.00", CultureInfo.InvariantCulture) + " L: ";
                Assert.AreEqual(fresh.PerimeterText, model.PerimeterText, what);
                Assert.AreEqual(FuelAsBefore()[".PerimeterText"], model.PerimeterText, what + "como antes");
                if (lastText != null && _fuel.PerimeterYield != lastYield && L0(siphoned) == L0(siphoned - 0.37)) yieldOnly++;
                lastText = model.PerimeterText;
                lastYield = _fuel.PerimeterYield;
                seen.Add(model.PerimeterText.Substring(model.PerimeterText.IndexOf("RENDIMIENTO", StringComparison.Ordinal)));
            }

            Assert.IsTrue(seen.Contains("RENDIMIENTO 95 % · VEHÍCULOS AGOTÁNDOSE"), string.Join(" | ", seen));
            Assert.IsTrue(seen.Contains("RENDIMIENTO 20 % · PERÍMETRO AGOTADO"), string.Join(" | ", seen));
            Assert.Greater(yieldOnly, 0, "Algún escalón cae sin que cambien los litros escritos.");
        }

        [Test]
        public void WithoutTheAuthorizationTheDutiesRunOnHighCommandFuel()
        {
            // Una refinería sin la autorización (una partida guardada antes de concederla): el panel se ve, sin racionar, y
            // las salidas dicen que van con gasóleo del alto mando.
            ProductionLine a, b, r;
            GridLoad(out a, out b, out r);
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            Core.Json.JsonObject withoutIt = unlocks.CaptureState();
            Grant(FuelState.Unlock);
            Build("line.diesel");
            unlocks.RestoreState(withoutIt, new Core.Persistence.RestoreContext(_game.Context));
            Assert.IsFalse(FuelState.IsActive(_game.Context));
            var model = new FuelModel();
            for (int minute = 0; minute < 3; minute++)
            {
                Seconds(1);
                model.Refresh(_game);
                Assert.IsTrue(model.Visible);
                Assert.IsFalse(model.Active);
                var texts = PanelTexts.Of(model);
                foreach (var kv in FuelAsBefore()) Assert.AreEqual(kv.Value, texts[kv.Key], "minuto " + minute + ": " + kv.Key + " como antes");
                Assert.AreEqual(2, model.Duties.Count);
                for (int i = 0; i < model.Duties.Count; i++) StringAssert.EndsWith(" · GASÓLEO DEL ALTO MANDO", model.Duties[i].NextText);
            }
        }

        [Test]
        public void TheFuelPanelAndTheDashboardKeepWhatSaysTheSame()
        {
            ProductionLine a, b, r;
            GridLoad(out a, out b, out r);
            Grant(FuelState.Unlock, RecyclingState.Unlock, "unl.lines.workshop");
            ProductionLine diesel = Build("line.diesel");
            Build("line.workshop");
            var model = new FuelModel();
            var dashboard = new ProductionDashboardModel();
            var workshop = new WorkshopModel();
            var composer = new Core.Text.TextComposer();
            System.Collections.Generic.Dictionary<string, string> before = null, dashBefore = null;
            var moved = new System.Collections.Generic.HashSet<string>();
            int kept = 0, changed = 0;
            for (int minute = 0; minute < 300; minute++)
            {
                if (minute == 30) SetAmount(ItemKeys.Fuel, 40 + 12 * 2.5); // Autonomía baja: régimen automático.
                if (minute == 90) Run(new SetFuelRegimeCommand(FuelRegime.Free)); // Por orden.
                if (minute == 120) Run(new SetFleetReserveCommand(80));
                if (minute == 150)
                {
                    // La refinería pasa de bombear crudo a destilarlo.
                    Assert.AreEqual(LineOrderStatus.Done, Run(new RetoolLineCommand(diesel.Key, "rec.auto.diesel")).Status);
                    SetAmount(ItemKeys.Crude, 200);
                }

                if (minute == 180) Run(new SetFuelRegimeCommand(FuelRegime.Rationed, true));
                if (minute == 220) SetAmount(ItemKeys.Fuel, 400);
                Seconds(1);
                string what = "Combustible, minuto " + minute + ": ";
                var fresh = new FuelModel();
                var freshDashboard = new ProductionDashboardModel();
                model.Refresh(_game);
                dashboard.Refresh(_game);
                fresh.Refresh(_game);
                freshDashboard.Refresh(_game);
                var now = PanelTexts.Of(model);
                var dashNow = PanelTexts.Of(dashboard);
                var freshTexts = PanelTexts.Of(fresh);
                PanelTexts.AreEqual(freshTexts, now, what);
                foreach (var kv in FuelAsBefore()) Assert.AreEqual(kv.Value, freshTexts[kv.Key], what + kv.Key + " como antes");
                PanelTexts.AreEqual(PanelTexts.Of(freshDashboard), dashNow, "Tablero, minuto " + minute + ": ");
                PanelTexts.Kept(before, now, what, ref kept, ref changed);
                PanelTexts.Kept(dashBefore, dashNow, "Tablero, minuto " + minute + ": ", ref kept, ref changed);
                foreach (var kv in now)
                {
                    string previous;
                    if (before != null && before.TryGetValue(kv.Key, out previous) && previous != kv.Value) moved.Add(kv.Key);
                }

                foreach (var kv in dashNow)
                {
                    string previous;
                    if (dashBefore != null && dashBefore.TryGetValue(kv.Key, out previous) && previous != kv.Value) moved.Add("tablero" + kv.Key);
                }

                before = now;
                dashBefore = dashNow;
                workshop.Refresh(_game);
                Assert.AreEqual(workshop.DashboardText(_eco.Base), workshop.AddDashboardText(composer.Begin(), _eco.Base).ToString(), "Taller, minuto " + minute);
            }

            foreach (string text in new[] { ".StockText", ".BalanceText", ".AutonomyText", ".RegimeText", ".ReserveText", ".RefineryText", ".Duties[0].NextText", "tablero.FuelText" })
            {
                Assert.IsTrue(moved.Contains(text), text + " cambia en la prueba. Cambiaron: " + string.Join(", ", moved));
            }

            StringAssert.StartsWith("TALLER: ", dashboard.WorkshopText);
            Assert.Greater(kept, 10000, "Textos compuestos que se conservaron (13.515 al escribir la prueba).");
            Assert.Greater(changed, 900, "Textos que cambiaron (1.216 al escribir la prueba).");
        }

        private static string L0(double v) => v.ToString("0", CultureInfo.InvariantCulture);

        private static string L1(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);

        /// <summary>Los textos del panel de combustible con las concatenaciones de antes de la 0.0.96, leídos de la partida.</summary>
        private System.Collections.Generic.Dictionary<string, string> FuelAsBefore()
        {
            var x = new System.Collections.Generic.Dictionary<string, string>();
            ItemId fuel = _eco.Catalog.Require(ItemKeys.Fuel);
            Stockpile stock = _eco.Base;
            double liters = stock.Get(fuel), cap = stock.Capacity(fuel);
            ItemId crude;
            bool hasCrude = _eco.Catalog.TryGet(ItemKeys.Crude, out crude);
            Facility depot = stock.Layout.FacilityOf(fuel);
            x[".StockText"] = "GASÓLEO " + L0(liters) + "/" + L0(cap) + " L"
                + (hasCrude ? " · CRUDO " + L0(stock.Get(crude)) + "/" + L0(stock.Capacity(crude)) + " L" : string.Empty)
                + " · " + depot.Definition.Name + " " + L0(depot.Used) + "/" + L0(depot.Capacity) + " L (" + NumberFormatter.FormatPercent(depot.Fill) + ")";
            ProductionTelemetry telemetry = _game.Context.Services.Get<ProductionTelemetry>();
            if (telemetry.Samples >= 2)
            {
                double inflow = telemetry.InflowPerHour(fuel), outflow = telemetry.OutflowPerHour(fuel);
                double ration = telemetry.CounterPerHour(ProductionCounters.RationLiters), burned = telemetry.CounterPerHour(ProductionCounters.FuelBurned);
                double fleet = telemetry.CounterPerHour(ProductionCounters.FleetFuel), net = inflow - outflow;
                x[".BalanceText"] = "ÚLTIMA HORA: ENTRADAS +" + L1(inflow) + " L/H (CUPO +" + L1(ration) + " · PRODUCCIÓN Y TRASVASE +" + L1(Math.Max(0, inflow - ration))
                    + ") · SALIDAS −" + L1(outflow) + " L/H (GRUPOS −" + L1(Math.Min(burned, outflow)) + " · FLOTA −" + L1(fleet) + ") · NETO "
                    + (net >= 0 ? "+" : "−") + L1(Math.Abs(net)) + " L/H";
            }
            else
            {
                x[".BalanceText"] = "ÚLTIMA HORA: SIN MUESTRAS";
            }

            bool active = FuelState.IsActive(_game.Context);
            double projected = _grid.ProjectedFuelPerHour;
            x[".AutonomyText"] = "AUTONOMÍA DE GRUPOS " + FuelSystem.Hours(active ? _fuel.AutonomyHours : projected > 1e-9 ? liters / projected : double.PositiveInfinity)
                + (active ? " SOBRE LA RESERVA" : string.Empty) + " · CONSUMO SIN RACIONAR " + L1(projected) + " L/H · EN CURSO " + L1(_grid.FuelPerHour) + " L/H";
            DutyRecord liaison = _fuel.Of(DutyService.Ration);
            double perLiaison = liaison != null ? FuelState.LitersFor(liaison.Definition, _game.Context.Modifiers) : 0;
            x[".ReserveText"] = active
                ? "RESERVA DE FLOTA " + L0(_fuel.FleetReserve) + " L" + (perLiaison > 0 ? " · " + L0(Math.Floor(_fuel.FleetReserve / perLiaison + 1e-9)) + " SALIDAS DE ENLACE" : string.Empty)
                  + (_fuel.ReserveBreached ? " · COMPROMETIDA: GASÓLEO POR DEBAJO" : string.Empty)
                : "FLOTA ABASTECIDA POR EL ALTO MANDO · SIN RESERVA PROPIA";
            x[".RegimeText"] = !active
                ? "RÉGIMEN LIBRE · RACIONAMIENTO PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO"
                : "RÉGIMEN " + FuelState.Label(_fuel.Effective) + (_fuel.Auto ? " (AUTOMÁTICO)" : " (POR ORDEN)") + " · " + FuelState.Scope(_fuel.Effective)
                  + (_grid.RationedLines > 0 ? " · " + _grid.RationedLines + (_grid.RationedLines == 1 ? " LÍNEA SIN GRUPOS" : " LÍNEAS SIN GRUPOS") : string.Empty);
            int dieselLines = 0, dieselMachines = 0;
            double crudePerHour = 0, fuelPerHour = 0;
            for (int i = 0; i < _lines.Lines.Count; i++)
            {
                ProductionLine l = _lines.Lines[i];
                if (l.Definition.Station != RecipeStation.Distillery) continue;
                dieselLines++;
                dieselMachines += l.Machines;
                if (!l.Enabled) continue;
                double cycle = l.EffectiveCycleSeconds;
                double cyclesPerHour = cycle > 0 && !double.IsInfinity(cycle) ? 60.0 / cycle * l.Machines : 0;
                for (int k = 0; k < l.Recipe.Outputs.Count; k++)
                {
                    if (l.Recipe.Outputs[k].Item == fuel) fuelPerHour += l.Recipe.Outputs[k].Amount * l.YieldFactor * cyclesPerHour;
                    else if (_eco.Catalog[l.Recipe.Outputs[k].Item].Id == ItemKeys.Crude) crudePerHour += l.Recipe.Outputs[k].Amount * l.YieldFactor * cyclesPerHour;
                }
            }

            x[".RefineryText"] = dieselLines == 0
                ? "SIN REFINERÍA DE DIÉSEL · CONSTRUIR EN LÍNEAS AUTOMÁTICAS"
                : "REFINERÍA DE DIÉSEL: " + dieselLines + (dieselLines == 1 ? " LÍNEA, " : " LÍNEAS, ") + dieselMachines + (dieselMachines == 1 ? " MÁQUINA" : " MÁQUINAS")
                  + " · BOMBEO " + L1(crudePerHour) + " L/H DE CRUDO · DESTILACIÓN " + L1(fuelPerHour) + " L/H DE GASÓLEO";
            double perimeter = _fuel.PerimeterYield;
            x[".PerimeterText"] = "TRASVASE DEL PERÍMETRO: " + L0(_fuel.Siphoned) + " L RECUPERADOS · RENDIMIENTO " + L0(perimeter * 100) + " %"
                + (perimeter <= FuelState.PerimeterFloor ? " · PERÍMETRO AGOTADO" : perimeter < 1 ? " · VEHÍCULOS AGOTÁNDOSE" : string.Empty);
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            for (int i = 0; i < _fuel.Duties.Count; i++)
            {
                DutyRecord d = _fuel.Duties[i];
                double need = FuelState.LitersFor(d.Definition, _game.Context.Modifiers);
                bool selfSupplied = string.IsNullOrEmpty(d.Definition.RequiredUnlock) || unlocks.IsUnlocked(d.Definition.RequiredUnlock);
                string next = string.Empty;
                if (d.Definition.Service == DutyService.Ration)
                {
                    next = !unlocks.IsUnlocked(PowerGridState.GridUnlock) ? "SIN CUPO ASIGNADO"
                        : "PRÓXIMA SALIDA EN " + L1(Math.Max(0, PowerGridState.RationIntervalSeconds - _grid.RationSeconds) / 60.0) + " H · TRAE EL CUPO DE GASÓLEO";
                }
                else if (d.Definition.Service == DutyService.Casings)
                {
                    RecyclingState recycling = _game.Context.Services.Get<RecyclingState>();
                    next = !unlocks.IsUnlocked(RecyclingState.Unlock) ? "PROGRAMA DE VAINAS NO AUTORIZADO"
                        : !recycling.Accepting ? "REMESAS SUSPENDIDAS · SIN SALIDAS"
                        : "PRÓXIMA SALIDA EN " + L1(Math.Max(0, recycling.NextRemesaIn) / 60.0) + " H · TRAE LA REMESA DE VAINAS";
                }

                string row = ".Duties[" + i + "].";
                x[row + "VehicleText"] = d.Definition.Vehicle.Name + " · " + L0(d.Definition.DistanceKm) + " KM · " + L1(need) + " L POR SALIDA";
                x[row + "NextText"] = next + (selfSupplied ? string.Empty : " · GASÓLEO DEL ALTO MANDO");
                x[row + "StatsText"] = d.Runs + (d.Runs == 1 ? " SALIDA" : " SALIDAS") + " · " + d.Missed + (d.Missed == 1 ? " CANCELADA" : " CANCELADAS") + " · " + L1(d.Liters) + " L";
            }

            return x;
        }

        [Test]
        public void RationingRecommendsTheDieselChainAndItsProtectedPriority()
        {
            // 0.0.25: el corte por racionamiento se resuelve con la obra que repone el gasóleo.
            ProductionLine a, b, r;
            GridLoad(out a, out b, out r);
            Grant(FuelState.Unlock);
            DiagnosticsState diag = _game.Context.Services.Get<DiagnosticsState>();
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetFuelRegimeCommand(FuelRegime.Rationed)).Status);
            Seconds(90);
            LineDiagnosis d = diag.Of(b);
            Assert.AreEqual(LineBrake.Power, d.Brake);
            Assert.AreEqual(RootCause.Power, d.Root);
            Assert.AreEqual(PowerCut.Rationed, d.RootCut);
            Assert.AreEqual(RemedyKind.Build, d.Remedy, "Sin refinería de diésel: construirla con el utillaje que da gasóleo.");
            Assert.AreEqual("CONSTRUIR REFINERÍA DE DIÉSEL CON UTILLAJE DESTILACIÓN DE GASÓLEO", LinePanelTexts.Remedy(d, _eco.Catalog));
            Funds();
            Assert.AreEqual(LineOrderStatus.Done, Run(new ApplyRemedyCommand(b.Key)).Status);
            Assert.AreEqual(1, _lines.CountOf("line.diesel"));
            ProductionLine dsl = _lines.Lines[_lines.Lines.Count - 1];
            Assert.AreEqual("rec.auto.diesel", dsl.Recipe.Id);

            // En MÍNIMO la destilación (NORMAL) se queda sin grupos: la orden es su barra protegida.
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetFuelRegimeCommand(FuelRegime.Minimum)).Status);
            SetAmount(ItemKeys.Crude, 100);
            Seconds(120);
            Assert.AreEqual(PowerCut.Rationed, dsl.Cut);
            d = diag.Of(b);
            Assert.AreEqual(RemedyKind.Priority, d.Remedy);
            Assert.AreSame(dsl, d.RemedyLine);
            Assert.AreEqual("PRIORIDAD ELÉCTRICA ALTA PARA " + dsl.Callsign, LinePanelTexts.Remedy(d, _eco.Catalog));
            Assert.AreEqual(LineOrderStatus.Done, Run(new ApplyRemedyCommand(b.Key)).Status);
            Assert.AreEqual(PowerPriority.High, dsl.Priority);

            // Con barra ALTA destila hasta agotar el crudo: la obra sigue la cadena hasta el bombeo.
            SetAmount(ItemKeys.Crude, 0);
            Seconds(180);
            Assert.IsTrue(dsl.Powered);
            Assert.AreEqual(LineBrake.Material, diag.Of(dsl).Brake);
            d = diag.Of(b);
            Assert.AreEqual(RemedyKind.Build, d.Remedy);
            Assert.AreEqual("CONSTRUIR REFINERÍA DE DIÉSEL CON UTILLAJE BOMBEO DE CRUDO DE RECUPERACIÓN", LinePanelTexts.Remedy(d, _eco.Catalog));
        }
    }
}
