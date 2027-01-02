using System;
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
using Retaguardia.Industry.Directorate;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Manual;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    public sealed class MaintenanceTests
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

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private bool Logged(string text) => _game.Log.FindLatestContaining(text).IsValid;

        /// <summary>Fuerza desgaste y riesgo de avería con multiplicadores (fuente "test.wear").</summary>
        private void Factors(double wear, double breakdown)
        {
            _game.Context.Modifiers.SetSource("test.wear", new[]
            {
                new StatModifier(StatKeys.IndustryWear, ModifierKind.Multiply, wear),
                new StatModifier(StatKeys.BreakdownRisk, ModifierKind.Multiply, breakdown),
            });
        }

        /// <summary>Fundición de desguace (sin insumos). La chatarra que entrega se retira para que no tope.</summary>
        private ProductionLine Foundry()
        {
            _game.Context.Services.Get<UnlockState>().GrantSilently("unl.lines.foundry");
            SetAmount(ItemKeys.Scrap, 500);
            SetAmount(ItemKeys.Brass, 200);
            BuildLineCommand cmd = Run(new BuildLineCommand("line.foundry"));
            Assert.AreEqual(LineOrderStatus.Done, cmd.Status);
            SetAmount(ItemKeys.Scrap, 0);
            ProductionLine line;
            _lines.TryGet(cmd.LineKey, out line);
            return line;
        }

        /// <summary>Avanza tick a tick hasta que se cumpla la condición (con tope) vaciando la chatarra.</summary>
        private void Until(System.Func<bool> condition, int maxSeconds = 2000)
        {
            for (int i = 0; i < maxSeconds * _tps && !condition(); i++)
            {
                if (i % 50 == 0) SetAmount(ItemKeys.Scrap, 0);
                _game.Step(1);
            }

            Assert.IsTrue(condition(), "Condición no alcanzada en " + maxSeconds + " min.");
        }

        private void Seconds(double seconds)
        {
            long ticks = (long)System.Math.Round(seconds * _tps);
            for (long i = 0; i < ticks; i++)
            {
                if (i % 50 == 0) SetAmount(ItemKeys.Scrap, 0);
                _game.Step(1);
            }
        }

        [Test]
        public void CatalogDefinesWearCurvesAndMaintenanceCosts()
        {
            GameCatalog catalog = _game.Context.Services.Get<GameCatalog>();
            LineDefinition press = catalog.Lines.Require("line.press");
            Assert.AreEqual(0.003, press.WearPerCycle, 1e-12);
            Assert.AreEqual(0.04, press.BreakdownRate, 1e-12);
            Assert.AreEqual(1, press.MaintenanceParts);
            Assert.AreEqual(10, press.MaintenanceSeconds, 1e-12);
            Assert.AreEqual(15, press.MaintenanceSecondsFor(3), 1e-12, "+25 % por máquina adicional.");
            Assert.AreEqual(3, press.MaintenancePartsFor(3));
            LineDefinition foundry = catalog.Lines.Require("line.foundry");
            Assert.AreEqual(2, foundry.MaintenanceParts);
            Assert.AreEqual(20, foundry.MaintenanceSeconds, 1e-12);
            foreach (LineDefinition def in catalog.Lines) Assert.IsTrue(def.HasWear, def.Id);

            Assert.AreEqual(1, LineDefinition.WearSpeed(0.5), 1e-12);
            Assert.AreEqual(0.85, LineDefinition.WearSpeed(0.75), 1e-12);
            Assert.AreEqual(0.7, LineDefinition.WearSpeed(1), 1e-12);
            Assert.AreEqual(0, LineDefinition.BreakdownCurve(0.4), 1e-12);
            Assert.AreEqual(0.25, LineDefinition.BreakdownCurve(0.7), 1e-12);
            Assert.AreEqual(1, LineDefinition.BreakdownCurve(1), 1e-12);

            RecipeDefinition parts = catalog.Recipes.Require("rec.manual.parts");
            Assert.AreEqual(RecipeStation.Manual, parts.Station);
            Assert.AreEqual(ItemKeys.SpareParts, _eco.Catalog.KeyOf(parts.Outputs[0].Item));
            Assert.AreEqual(StatKeys.IndustryWear, catalog.Upgrades.Require("upg.maintenance.lube").EffectsPerLevel[0].Stat);
            Assert.AreEqual(StatKeys.MaintenanceTime, catalog.Upgrades.Require("upg.maintenance.workshop").EffectsPerLevel[0].Stat);
        }

        [Test]
        public void CatalogRejectsWearWithoutMaintenance()
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Lines));
            JsonArray entries = doc.GetArray("entries");
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].AsObject().GetString("id", string.Empty) == "line.press") entries[i].AsObject().Set("maintenanceSeconds", 0);
            }

            src.Set(CatalogDocuments.Lines, JsonWriter.Write(doc));
            CatalogException ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            StringAssert.Contains("necesita tiempo de mantenimiento y repuestos", ex.Message);
        }

        [Test]
        public void WearAccruesPerCycleAndSlowsTheLine()
        {
            Factors(12, 0);
            ProductionLine line = Foundry();
            Assert.AreEqual(0.7, line.MaintenancePolicy, 1e-12, "Las líneas nuevas salen con mantenimiento automático al 70 %.");
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetMaintenancePolicyCommand(line.Key, 0)).Status);
            Until(() => line.CyclesCompleted >= 12);
            Assert.AreEqual(System.Math.Min(1, 0.06 * line.CyclesCompleted), line.Wear, 1e-9, "0,005 por ciclo × 12.");
            Assert.AreEqual(LineDefinition.WearSpeed(line.Wear), line.WearFactor, 1e-12);
            Assert.Less(line.WearFactor, 1, "Por encima del 50 % la cadencia cae.");
            Assert.AreEqual(0, line.BreakdownRisk, 1e-12, "Riesgo forzado a cero.");
            Until(() => line.CyclesCompleted >= 20);
            Assert.AreEqual(1, line.Wear, 1e-12, "El desgaste satura al 100 %.");
            Assert.AreEqual(0.7, line.WearFactor, 1e-12);
            Assert.AreEqual(0, line.Maintenances, "Sin política automática no hay mantenimiento.");
            double before = line.ProgressSeconds;
            _game.Step(1);
            double heat = line.HeatFactor;
            Assert.AreEqual(0.1 * line.SpeedFactor * heat * 0.7, line.ProgressSeconds - before, 1e-6, "El ciclo avanza al 70 %.");
        }

        [Test]
        public void AutomaticMaintenanceConsumesPartsAndResetsWear()
        {
            Factors(12, 0);
            ProductionLine line = Foundry();
            SetAmount(ItemKeys.SpareParts, 10);
            Until(() => line.Status == LineStatus.Maintenance);
            Assert.AreEqual(0.72, line.Wear, 1e-9, "Doce ciclos de 6 %: supera el 70 % al término del ciclo.");
            Assert.AreEqual(8, Amount(ItemKeys.SpareParts), 1e-9, "Dos repuestos por máquina de fundición.");
            Assert.AreEqual(2, line.PartsUsed, 1e-9);
            Assert.AreEqual(20, line.ServiceTotal, 1e-9);
            Assert.IsFalse(line.Running);
            Assert.AreEqual(0, line.LoadKw, 1e-12, "En mantenimiento no carga la red.");
            Assert.IsTrue(Logged("FUN-1: MANTENIMIENTO PREVENTIVO CON DESGASTE 72 %: 2 REPUESTOS, 20 MIN"));
            double cycles = line.CyclesCompleted;
            _game.Step(19 * _tps);
            Assert.AreEqual(LineStatus.Maintenance, line.Status);
            Assert.AreEqual(cycles, line.CyclesCompleted, "Sin ciclos durante el mantenimiento.");
            _game.Step(_tps + 1);
            Assert.AreEqual(0, line.Wear, 1e-12);
            Assert.AreEqual(1, line.Maintenances);
            Assert.AreEqual(1, _game.Context.Counters.Get(ProductionCounters.Maintenances), 1e-9);
            Assert.AreEqual(2, _game.Context.Counters.Get(ProductionCounters.PartsUsed), 1e-9);
            Assert.IsTrue(Logged("FUN-1: MANTENIMIENTO PREVENTIVO CONCLUIDO. MAQUINARIA A PUNTO"));
            Assert.IsTrue(line.Running, "Vuelve a cargar ciclo al concluir.");

            _game.Context.Services.Get<UnlockState>().GrantSilently("unl.lines.press");
            SetAmount(ItemKeys.Scrap, 500);
            SetAmount(ItemKeys.Brass, 200);
            Assert.IsTrue(Run(new PurchaseUpgradeCommand("upg.maintenance.workshop")).Succeeded);
            SetAmount(ItemKeys.Scrap, 0);
            Until(() => line.Status == LineStatus.Maintenance);
            Assert.AreEqual(17, line.ServiceTotal, 1e-9, "Taller de mantenimiento: −15 %.");
        }

        [Test]
        public void MissingPartsDeferMaintenanceWithoutStoppingTheLine()
        {
            Factors(12, 0);
            ProductionLine line = Foundry();
            SetAmount(ItemKeys.SpareParts, 1);
            Until(() => line.Wear >= 0.7);
            _game.Step(2);
            Assert.IsTrue(Logged("FUN-1: MANTENIMIENTO APLAZADO POR FALTA DE REPUESTOS. FALTAN 1 DE 2"));
            Assert.IsTrue(line.Running, "Sin repuestos la línea sigue produciendo.");
            Assert.AreEqual(1, Amount(ItemKeys.SpareParts), 1e-9);
            var model = new LinesModel();
            LinePanelTexts.Refresh(model, _game);
            StringAssert.Contains("FALTAN REPUESTOS", model.Cards[0].WearLine);
            Assert.IsTrue(model.Cards[0].WearAlert);

            SetAmount(ItemKeys.SpareParts, 5);
            Until(() => line.Status == LineStatus.Maintenance, 60);
            Assert.AreEqual(3, Amount(ItemKeys.SpareParts), 1e-9);
        }

        [Test]
        public void BreakdownStopsTheLineAndRepairCostsDouble()
        {
            ProductionLine line = Foundry();
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetMaintenancePolicyCommand(line.Key, 0)).Status);
            SetAmount(ItemKeys.SpareParts, 10);
            Factors(20, 25);
            Until(() => line.Broken);
            Assert.AreEqual(1, line.Breakdowns);
            Assert.AreEqual(1, _game.Context.Counters.Get(ProductionCounters.Breakdowns), 1e-9);
            Assert.IsTrue(Logged("AVERÍA EN FUN-1 (DESGUACE MECANIZADO): DESGASTE"));
            Assert.IsTrue(Logged("LÍNEA PARADA. REPARACIÓN: 4 REPUESTOS, 60 MIN"));
            Assert.AreEqual(LineStatus.Broken, line.Status);
            Assert.AreEqual(6, Amount(ItemKeys.SpareParts), 1e-9, "Reparación: el doble de repuestos, iniciada en el acto.");
            Assert.AreEqual(60, line.ServiceTotal, 1e-9, "Reparación: el triple de tiempo.");
            Assert.IsTrue(Logged("FUN-1: REPARACIÓN INICIADA: 4 REPUESTOS, 60 MIN"));
            Assert.AreEqual(12 * line.CyclesCompleted, line.Produced, 1e-9, "El lote del ciclo de la avería se entregó.");

            Factors(0, 0);
            _game.Step(59 * _tps);
            Assert.IsTrue(line.Broken);
            Assert.AreEqual(0, line.LoadKw, 1e-12);
            _game.Step(_tps + 1);
            Assert.IsFalse(line.Broken);
            Assert.AreEqual(LineDefinition.RepairWear, line.Wear, 1e-12, "La reparación deja la máquina con desgaste del 35 %.");
            Assert.IsTrue(Logged("FUN-1: REPARACIÓN CONCLUIDA. LÍNEA EN SERVICIO CON DESGASTE 35 %"));
            Assert.AreEqual(0, line.Maintenances, "Una reparación no cuenta como mantenimiento.");
        }

        [Test]
        public void BrokenLineWaitsForSpareParts()
        {
            ProductionLine line = Foundry();
            Run(new SetMaintenancePolicyCommand(line.Key, 0));
            SetAmount(ItemKeys.SpareParts, 0);
            Factors(20, 25);
            Until(() => line.Broken);
            _game.Step(2);
            Assert.AreEqual(LineStatus.Broken, line.Status);
            Assert.AreEqual("SIN REPUESTOS: FALTAN 4", line.Detail);
            Assert.AreEqual("AVERIADA · SIN REPUESTOS: FALTAN 4", LinesModel.StatusText(line));
            Assert.IsTrue(Logged("FUN-1 AVERIADA SIN REPUESTOS. FALTAN 4 DE 4"));
            Assert.IsFalse(line.InService);
            long cycles = line.CyclesCompleted;
            _game.Step(30 * _tps);
            Assert.AreEqual(cycles, line.CyclesCompleted, "Averiada no carga ciclos.");

            SetAmount(ItemKeys.SpareParts, 4);
            _game.Step(1);
            Assert.IsTrue(line.InService);
            Assert.AreEqual(0, Amount(ItemKeys.SpareParts), 1e-9);
            StringAssert.StartsWith("AVERIADA · REPARACIÓN", LinesModel.StatusText(line));
        }

        [Test]
        public void MaintenanceOrdersAndPolicyCommands()
        {
            ProductionLine line = Foundry();
            SetAmount(ItemKeys.SpareParts, 10);
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetMaintenancePolicyCommand(line.Key, 0.5)).Status);
            Assert.AreEqual(LineOrderStatus.NoChange, Run(new SetMaintenancePolicyCommand(line.Key, 0.5)).Status);
            Assert.AreEqual(LineOrderStatus.Invalid, Run(new SetMaintenancePolicyCommand(line.Key, 0.6)).Status);
            Assert.AreEqual(LineOrderStatus.Invalid, Run(new MaintainLineCommand("line.none#1")).Status);
            Assert.IsTrue(Logged("FUN-1: MANTENIMIENTO AUTOMÁTICO AL 50 % DE DESGASTE"));
            Assert.AreEqual(0.7, SetMaintenancePolicyCommand.Next(0.5), 1e-12);
            Assert.AreEqual(0, SetMaintenancePolicyCommand.Next(0.9), 1e-12);
            Assert.AreEqual(0.5, SetMaintenancePolicyCommand.Next(0), 1e-12);

            Assert.IsTrue(line.Running);
            Assert.AreEqual(LineOrderStatus.Done, Run(new MaintainLineCommand(line.Key)).Status);
            Assert.AreEqual(LineOrderStatus.NoChange, Run(new MaintainLineCommand(line.Key)).Status);
            Assert.IsTrue(Logged("FUN-1: MANTENIMIENTO PREVENTIVO ORDENADO CON DESGASTE 0 %. SE INICIA AL TÉRMINO DEL CICLO"));
            Assert.IsTrue(line.MaintenanceOrdered);
            Until(() => line.Status == LineStatus.Maintenance, 60);
            Assert.IsFalse(line.MaintenanceOrdered);
            Assert.AreEqual(8, Amount(ItemKeys.SpareParts), 1e-9);

            LinesModel.CyclePolicy(_game, line.Key);
            _game.Step(1);
            Assert.AreEqual(0.7, line.MaintenancePolicy, 1e-12);
        }

        [Test]
        public void SparePartsWorkshopAndLubricationProgram()
        {
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            var locked = Run(new ManualOrderCommand("rec.manual.parts", 1));
            Assert.AreEqual(OrderStatus.Locked, locked.Status);
            unlocks.GrantSilently("unl.lines.press");
            SetAmount(ItemKeys.Scrap, 100);
            SetAmount(ItemKeys.Brass, 10);
            SetAmount(ItemKeys.SpareParts, 0);
            Assert.AreEqual(OrderStatus.Accepted, Run(new ManualOrderCommand("rec.manual.parts", 1)).Status);
            Assert.AreEqual(95, Amount(ItemKeys.Scrap), 1e-9);
            Assert.AreEqual(9.2, Amount(ItemKeys.Brass), 1e-9);
            _game.Step(20 * _tps);
            Assert.AreEqual(1, Amount(ItemKeys.SpareParts), 1e-9);

            SetAmount(ItemKeys.Scrap, 500);
            SetAmount(ItemKeys.Chemicals, 100);
            Assert.IsTrue(Run(new PurchaseUpgradeCommand("upg.maintenance.lube")).Succeeded);
            Assert.AreEqual(0.9, _game.Context.Modifiers.Factor(StatKeys.IndustryWear), 1e-12);
            ProductionLine line = Foundry();
            Run(new SetMaintenancePolicyCommand(line.Key, 0));
            Until(() => line.CyclesCompleted >= 5);
            Assert.AreEqual(0.005 * 0.9 * line.CyclesCompleted, line.Wear, 1e-9, "Programa de engrase: −10 % de desgaste por ciclo.");
        }

        [Test]
        public void RepairSurvivesSaveLoadWithIdenticalHash()
        {
            ProductionLine line = Foundry();
            Run(new SetMaintenancePolicyCommand(line.Key, 0.9));
            SetAmount(ItemKeys.SpareParts, 10);
            Factors(20, 25);
            Until(() => line.Broken);
            _game.Step(10 * _tps);
            Assert.IsTrue(line.InService);

            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                load.Game.Context.Modifiers.SetSource("test.wear", _game.Context.Modifiers.GetSource("test.wear"));
                ProductionLine restored = load.Game.Context.Services.Get<LineState>().Lines[0];
                Assert.IsTrue(restored.Broken);
                Assert.AreEqual(line.ServiceRemaining, restored.ServiceRemaining, 1e-12);
                Assert.AreEqual(line.ServiceTotal, restored.ServiceTotal, 1e-12);
                Assert.AreEqual(line.Wear, restored.Wear, 1e-12);
                Assert.AreEqual(0.9, restored.MaintenancePolicy, 1e-12);
                Assert.AreEqual(line.Breakdowns, restored.Breakdowns);
                Assert.AreEqual(line.PartsUsed, restored.PartsUsed, 1e-12);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                EconomyState eco = load.Game.Context.Services.Get<EconomyState>();
                for (int i = 0; i < 100; i++)
                {
                    SetAmount(ItemKeys.Scrap, 0);
                    eco.Base.SetAmount(eco.Catalog.Require(ItemKeys.Scrap), 0);
                    SetAmount(ItemKeys.SpareParts, 10);
                    eco.Base.SetAmount(eco.Catalog.Require(ItemKeys.SpareParts), 10);
                    _game.Step(50);
                    load.Game.Step(50);
                }

                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Desgaste, averías y reparaciones se guardan con la partida.");
                Assert.AreEqual(line.Breakdowns, restored.Breakdowns);
                Assert.Greater(line.Breakdowns, 1);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void ModelsReportWearBreakdownsAndService()
        {
            ProductionLine line = Foundry();
            Run(new SetMaintenancePolicyCommand(line.Key, 0));
            SetAmount(ItemKeys.SpareParts, 10);
            Factors(20, 0);
            Until(() => line.Wear >= 0.75);
            var model = new LinesModel();
            LinePanelTexts.Refresh(model, _game);
            LineCard card = model.Cards[0];
            StringAssert.StartsWith("DESGASTE ", card.WearLine);
            StringAssert.Contains("CADENCIA −", card.WearLine);
            StringAssert.Contains("MANTENIMIENTO POR ORDEN", card.WearLine);
            Assert.IsTrue(card.WearAlert);
            Assert.IsTrue(card.CanMaintain);
            Assert.AreEqual("MANTENIMIENTO · 2 REPUESTOS", card.MaintainText);
            Assert.AreEqual("AUTO NO", card.PolicyText);

            Factors(20, 25);
            Until(() => line.Broken);
            LinePanelTexts.Refresh(model, _game);
            card = model.Cards[0];
            Assert.AreEqual(LineStatus.Broken, card.Status);
            StringAssert.StartsWith("AVERIADA · REPARACIÓN", card.StatusText);
            StringAssert.Contains("1 AVERÍA", card.WearLine);
            Assert.IsFalse(card.CanMaintain);
            Assert.AreEqual("AVERIADA", card.MaintainText);
            StringAssert.Contains("AVERIADAS 1", model.SummaryText);
            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(_game);
            StringAssert.Contains("1 AVERIADA", dashboard.LinesText);
            StringAssert.Contains("DESGASTE MEDIO", dashboard.LinesText);
        }

        /// <summary>Avanza ciclo a ciclo hasta que la dirección de producción cuente ese minuto.</summary>
        private void UntilDirectorateMinute(DirectorateState dir, long minute)
        {
            for (int i = 0; i < 1000 * _tps && dir.Minute < minute; i++) _game.Step(1);
            Assert.AreEqual(minute, dir.Minute);
        }

        private static string[] CrewNotes(DirectorateState dir)
            => dir.Journal.Where(e => e.Text.StartsWith("ORDEN: RESERVA DE REPUESTOS", StringComparison.Ordinal)).Select(e => e.Minute + " " + e.Text).ToArray();

        /// <summary>
        /// La reserva de repuestos de la dirección (base 0.0.95) anota sus cuadrillas palabra por palabra como antes de componer la nota en
        /// un búfer (0.0.96), con la línea averiada y con la recolección que da los insumos de toda la cola. Cuando vuelve a mandar
        /// cuadrillas dentro del plazo de anotación las cuenta sin anotarlas, y pasado el plazo anota otra vez.
        /// </summary>
        [Test]
        public void TheSparePartsReserveNotesItsCrewsWordForWordOncePerInterval()
        {
            ProductionLine line = Foundry();
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetMaintenancePolicyCommand(line.Key, 0)).Status);
            SetAmount(ItemKeys.SpareParts, 0);
            Factors(20, 25);
            Until(() => line.Broken);
            Factors(0, 0);
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            unlocks.GrantSilently("unl.lines.press");
            unlocks.GrantSilently(DirectorateState.Unlock);
            DirectorateState dir = _game.Context.Services.Get<DirectorateState>();

            // 10 kg de chatarra dan para un ciclo de repuestos (5 kg) pero no para los 4 de la cola: la recolección sale por la cola entera.
            SetAmount(ItemKeys.Scrap, 10);
            SetAmount(ItemKeys.Brass, 200);
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetDelegationCommand(Delegation.Orders, true)).Status);
            UntilDirectorateMinute(dir, DirectorateState.EvaluationMinutes);
            Assert.AreEqual(new[] { "10 ORDEN: RESERVA DE REPUESTOS: 0 DE 4 CON 1 LÍNEA AVERIADA. CUADRILLAS A FABRICACIÓN DE REPUESTOS, RECOLECCIÓN DE CHATARRA" },
                CrewNotes(dir));
            Assert.AreEqual(1, _game.Context.Counters.Get(ProductionCounters.DirectorateCrews), 1e-9);
            JsonArray orders = dir.CaptureState().GetArray("lastOrders");
            Assert.AreEqual(1, orders.Count, orders.ToString());
            Assert.AreEqual("crew|" + _eco.Catalog.Require(ItemKeys.SpareParts).Index, orders[0].AsObject().GetString("key"), "El plazo se guarda con la misma clave.");
            Assert.AreEqual(10, orders[0].AsObject().GetLong("at", -1));

            // Con la cola anulada antes de cada evaluación, la dirección vuelve a mandar cuadrillas: las cuenta, pero dentro del
            // plazo no las anota. En el minuto 80 hay 3 repuestos y uno en curso, que cubren la falta: esa vez no manda a nadie.
            int applied = dir.OrdersApplied;
            for (long m = 2 * DirectorateState.EvaluationMinutes; m <= 120; m += DirectorateState.EvaluationMinutes)
            {
                UntilDirectorateMinute(dir, m - 1);
                Run(new ManualCancelCommand("rec.manual.parts"));
                UntilDirectorateMinute(dir, m);
            }

            Assert.AreEqual(11, _game.Context.Counters.Get(ProductionCounters.DirectorateCrews), 1e-9);
            Assert.AreEqual(applied + 10, dir.OrdersApplied);
            Assert.AreEqual(1, CrewNotes(dir).Length, string.Join(" | ", CrewNotes(dir)));

            UntilDirectorateMinute(dir, 129);
            Run(new ManualCancelCommand("rec.manual.parts"));
            UntilDirectorateMinute(dir, 130);
            string[] notes = CrewNotes(dir);
            Assert.AreEqual(2, notes.Length, string.Join(" | ", notes));
            StringAssert.StartsWith("130 ORDEN: RESERVA DE REPUESTOS: ", notes[1], "Pasado el plazo de 120 minutos, otra nota con lo que hay entonces.");
        }

        /// <summary>Con dos líneas averiadas, la nota lo dice en plural y la reserva cubre las dos reparaciones (0.0.96).</summary>
        [Test]
        public void TheSparePartsReserveCountsEveryBrokenLineInItsNote()
        {
            ProductionLine first = Foundry();
            ProductionLine second = Foundry();
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetMaintenancePolicyCommand(first.Key, 0)).Status);
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetMaintenancePolicyCommand(second.Key, 0)).Status);
            SetAmount(ItemKeys.SpareParts, 0);
            Factors(20, 25);
            Until(() => first.Broken && second.Broken);
            Factors(0, 0);
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            unlocks.GrantSilently("unl.lines.press");
            unlocks.GrantSilently(DirectorateState.Unlock);
            DirectorateState dir = _game.Context.Services.Get<DirectorateState>();

            // Sin chatarra ni latón: la recolección da los dos; la fundición manual gasta la chatarra que falta y no sale.
            SetAmount(ItemKeys.Scrap, 0);
            SetAmount(ItemKeys.Brass, 0);
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetDelegationCommand(Delegation.Orders, true)).Status);
            UntilDirectorateMinute(dir, DirectorateState.EvaluationMinutes);
            Assert.AreEqual(new[] { "10 ORDEN: RESERVA DE REPUESTOS: 0 DE 8 CON 2 LÍNEAS AVERIADAS. CUADRILLAS A FABRICACIÓN DE REPUESTOS, RECOLECCIÓN DE CHATARRA" },
                CrewNotes(dir));
        }
    }
}
