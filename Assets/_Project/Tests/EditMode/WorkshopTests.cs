using System;
using System.Collections.Generic;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Fuel;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Power;
using Retaguardia.Industry.Workshop;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>Taller de fabricación y servicio técnico de grupos y vehículos (0.0.23).</summary>
    public sealed class WorkshopTests
    {
        private const string Ge1 = "gen.diesel.60#1";
        private const string Liaison = "duty.liaison";

        private GameManager _game;
        private EconomyState _eco;
        private LineState _lines;
        private PowerGridState _grid;
        private ServiceState _service;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _eco = _game.Context.Services.Get<EconomyState>();
            _lines = _game.Context.Services.Get<LineState>();
            _grid = _game.Context.Services.Get<PowerGridState>();
            _service = _game.Context.Services.Get<ServiceState>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private double Amount(string key) => _eco.Base.Get(_eco.Catalog.Require(key));

        private void SetAmount(string key, double amount) => _eco.Base.SetAmount(_eco.Catalog.Require(key), amount);

        private double Counter(string key) => _game.Context.Counters.Get(key);

        private bool Logged(string text) => _game.Log.FindLatestContaining(text).IsValid;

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

        private void Material(double parts, double bearings, double filters)
        {
            SetAmount(ItemKeys.SpareParts, parts);
            SetAmount(ItemKeys.Bearings, bearings);
            SetAmount(ItemKeys.Filters, filters);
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

        /// <summary>
        /// Red autorizada con un grupo de 60 KW y 85 KW de demanda (fundición NORMAL 45 KW,
        /// fundición BAJA 30 KW, refinería 10 KW) sobre la acometida restringida de 45: el grupo
        /// carga 40 KW y quema 12 L/H.
        /// </summary>
        private void GridLoad()
        {
            Grant("unl.power.grid", "unl.lines.foundry", "unl.lines.refinery");
            Funds();
            Assert.AreEqual(LineOrderStatus.Done, Run(new BuildGeneratorCommand("gen.diesel.60")).Status);
            Build("line.foundry", 3);
            ProductionLine b = Build("line.foundry", 2);
            Build("line.refinery");
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetLinePriorityCommand(b.Key, PowerPriority.Low)).Status);
            SetAmount(ItemKeys.Fuel, 300);
            Seconds(25);
            Assert.AreEqual(85, _grid.DemandKw, 1e-9);
            Assert.AreEqual(12, _grid.FuelPerHour, 1e-9);
        }

        /// <summary>Partida con el uso de una ficha cambiado (guardar, retocar y restaurar).</summary>
        private void SetUsage(string key, double usage, bool overdueReported = false)
        {
            JsonObject saved = _service.CaptureState();
            bool found = false;
            foreach (JsonValue v in saved.GetArray("records", true).Items)
            {
                JsonObject o = v.AsObject();
                if (o.GetString("key", string.Empty) != key) continue;
                o.Set("usage", usage).Set("total", usage).Set("overdue", overdueReported);
                found = true;
            }

            Assert.IsTrue(found, key);
            _service.RestoreState(saved, new RestoreContext(_game.Context));
        }

        private Generator Generator(string key)
        {
            Generator g;
            Assert.IsTrue(_grid.TryGet(key, out g), key);
            return g;
        }

        [Test]
        public void CatalogDefinesWorkshopLineComponentsAndServiceIntervals()
        {
            GameCatalog catalog = _game.Context.Services.Get<GameCatalog>();
            LineDefinition workshop = catalog.Lines.Require("line.workshop");
            Assert.AreEqual("TALLER DE FABRICACIÓN", workshop.Name);
            Assert.AreEqual(RecipeStation.Workshop, workshop.Station);
            Assert.AreEqual(ServiceState.Unlock, workshop.RequiredUnlock);
            Assert.AreEqual("rec.auto.parts", workshop.DefaultRecipe);
            var recipes = new List<RecipeDefinition>();
            _lines.RecipesFor(workshop, recipes);
            CollectionAssert.AreEqual(new[] { "rec.auto.parts", "rec.auto.bearings", "rec.auto.filters", "rec.auto.parts.forged" }, recipes.ConvertAll(r => r.Id));
            Assert.AreEqual(6, catalog.Recipes.Require("rec.auto.bearings").Outputs[0].Amount, 1e-12);
            Assert.AreEqual(ItemKeys.Filters, catalog.Items[catalog.Recipes.Require("rec.auto.filters").Outputs[0].Item].Id);
            Assert.AreEqual("ind.workshop.speed", catalog.Recipes.Require("rec.auto.parts").SpeedStat);

            Assert.AreEqual("RODAMIENTOS", catalog.Items[catalog.Items.Require(ItemKeys.Bearings)].Name);
            Assert.AreEqual("KITS DE FILTROS", catalog.Items[catalog.Items.Require(ItemKeys.Filters)].Name);
            PlantDefinition plant = catalog.Plants.Require("plant.workshop");
            Assert.AreEqual("line.workshop", plant.Line.Id);
            Assert.AreEqual(4, plant.Milestones.Count);
            Assert.AreEqual("rec.auto.parts.forged", plant.Milestones[1].Recipes[0].Id);

            GeneratorDefinition ge = catalog.Generators.Require("gen.diesel.60");
            Assert.AreEqual(100, ge.ServiceHours, 1e-12);
            Assert.AreEqual(30, ge.ServiceMinutes, 1e-12);
            Assert.AreEqual(2, ge.ServiceCost.AmountOf(catalog.Items.Require(ItemKeys.Bearings)), 1e-12);
            Assert.IsFalse(catalog.Generators.Require("gen.civil").NeedsService, "La acometida civil no pasa por el taller.");
            Assert.AreEqual(120, catalog.Generators.Require("gen.diesel.150").ServiceHours, 1e-12);
            Assert.AreEqual(1200, catalog.Vehicles.Require("veh.pickup").ServiceKm, 1e-12);
            Assert.AreEqual(1500, catalog.Vehicles.Require("veh.truck6x6").ServiceKm, 1e-12);

            UnlockDefinition unlock = catalog.Unlocks.Require(ServiceState.Unlock);
            Assert.AreEqual("TALLER DE FABRICACIÓN Y SERVICIO TÉCNICO", unlock.Name);
            StringAssert.StartsWith("EL TALLER DIVISIONAL SE TRASLADA AL FRENTE", unlock.Message);

            Assert.AreEqual(2, _service.Records.Count, "Fichas de los vehículos de los dos servicios de flota.");
            Assert.AreEqual("CAMIONETA 4X4", _service.Find(Liaison).Callsign);
            Assert.AreEqual(ServiceAssetKind.Vehicle, _service.Find(Liaison).Kind);
            Assert.IsTrue(_service.Auto);
        }

        [Test]
        public void WorkshopLineMakesBearingsFiltersAndParts()
        {
            Grant(ServiceState.Unlock);
            ProductionLine line = Build("line.workshop");
            Assert.AreEqual(RecipeStation.Workshop, line.Definition.Station);
            Funds();
            _game.Step(165);
            Assert.AreEqual(50 + 2, Amount(ItemKeys.SpareParts), 1e-9, "Un ciclo de mecanizado: 2 repuestos en 16 s.");

            Assert.AreEqual(LineOrderStatus.Done, Run(new RetoolLineCommand(line.Key, "rec.auto.bearings")).Status);
            Funds();
            _game.Step(425);
            Assert.AreEqual(6, Amount(ItemKeys.Bearings), 1e-9, "Utillaje de 30 s y un ciclo de rectificado: 6 rodamientos.");

            Assert.AreEqual(LineOrderStatus.Done, Run(new RetoolLineCommand(line.Key, "rec.auto.filters")).Status);
            Funds();
            double chemicals = Amount(ItemKeys.Chemicals);
            _game.Step(455);
            Assert.AreEqual(2, Amount(ItemKeys.Filters), 1e-9);
            Assert.AreEqual(chemicals - 2, Amount(ItemKeys.Chemicals), 1e-9, "Un litro por kit cargado: el segundo ciclo ya está en máquina.");
        }

        [Test]
        public void GeneratorRunHoursCountOnlyUnderBaseCentralAndAutoServiceRotates()
        {
            GridLoad();
            ServiceRecord ge = _service.Find(Ge1);
            Assert.IsNotNull(ge, "El grupo se da de alta en el taller al construirlo.");
            Assert.AreEqual("GE-1", ge.Callsign);
            Assert.AreEqual(0, ge.Usage, 1e-12, "Sin autorización las revisiones son del taller divisional.");

            Grant(ServiceState.Unlock);
            Seconds(6);
            Assert.AreEqual(0.1, ge.Usage, 1e-9, "Seis minutos en carga: 0,1 h de marcha.");

            Material(10, 10, 5);
            SetUsage(Ge1, 89.95);
            Seconds(4);
            Assert.IsTrue(ge.InService, "Al 90 % del intervalo el jefe de taller lo mete en revisión.");
            Assert.AreEqual(8, Amount(ItemKeys.Bearings), 1e-9);
            Assert.AreEqual(4, Amount(ItemKeys.Filters), 1e-9);
            Assert.IsTrue(Logged("GE-1 (GRUPO ELECTRÓGENO 60 KW) EN REVISIÓN: 30 MIN FUERA DE SERVICIO A 90 H"));
            Seconds(1);
            Assert.IsTrue(Generator(Ge1).OutOfService);
            Assert.AreEqual(0, _grid.FuelPerHour, 1e-12, "En taller no quema gasóleo.");

            Seconds(30);
            Assert.IsFalse(ge.InService);
            Assert.AreEqual(1, ge.Services);
            Assert.Less(ge.Usage, 0.1);
            Assert.AreEqual(1, Counter(ProductionCounters.ServicesDone), 1e-12);
            Assert.IsTrue(Logged("GE-1 (GRUPO ELECTRÓGENO 60 KW) REVISADO A 90 H. EN SERVICIO; PRÓXIMA REVISIÓN A 100 H"));
            Assert.IsFalse(Generator(Ge1).OutOfService);

            // Segundo grupo: con los dos debidos, un grupo cada vez.
            Funds();
            Assert.AreEqual(LineOrderStatus.Done, Run(new BuildGeneratorCommand("gen.diesel.60")).Status);
            Seconds(1);
            ServiceRecord ge2 = _service.Find("gen.diesel.60#2");
            Assert.IsNotNull(ge2);
            Assert.AreEqual(ge, _service.Records[0]);
            Assert.AreEqual(ge2, _service.Records[1], "Grupos antes que vehículos.");
            Material(10, 10, 5);
            SetUsage(Ge1, 90.5);
            SetUsage("gen.diesel.60#2", 90.5);
            Seconds(1);
            Assert.IsTrue(_service.Find(Ge1).InService);
            Assert.IsFalse(_service.Find("gen.diesel.60#2").InService);
            Assert.AreEqual(ServiceCondition.Due, _service.Find("gen.diesel.60#2").Condition);
            Seconds(31);
            Assert.IsFalse(_service.Find(Ge1).InService);
            Assert.IsTrue(_service.Find("gen.diesel.60#2").InService);
            Assert.AreEqual(6, Amount(ItemKeys.Bearings), 1e-9);
        }

        [Test]
        public void OverdueGeneratorBurnsMoreAndNeglectBreaksIt()
        {
            GridLoad();
            Grant(ServiceState.Unlock);
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetServiceAutoCommand(false)).Status);
            Assert.IsTrue(Logged("PROGRAMACIÓN DE REVISIONES SUSPENDIDA"));
            ServiceRecord ge = _service.Find(Ge1);

            SetUsage(Ge1, 99.95);
            Seconds(4);
            Assert.AreEqual(ServiceCondition.Overdue, ge.Condition);
            Assert.AreEqual(1.15, ge.FuelFactor, 1e-12);
            Assert.IsTrue(Logged("REVISIÓN VENCIDA: GE-1 (GRUPO ELECTRÓGENO 60 KW) A 100 H. CONSUMO DE GASÓLEO +15 %. AVERÍA SEGURA A 150 H"));
            Seconds(1);
            Assert.AreEqual(12 * 1.15, _grid.FuelPerHour, 1e-9);
            Assert.AreEqual(1, Counter(ProductionCounters.ServiceOverdue), 1e-12);

            SetUsage(Ge1, 149.95, true);
            Seconds(4);
            Assert.IsTrue(ge.Broken);
            Assert.AreEqual(ServiceCondition.Broken, ge.Condition);
            Assert.AreEqual(150, ge.Usage, 1e-9);
            Assert.IsTrue(Logged("AVERÍA GRAVE POR FALTA DE REVISIÓN: GE-1 (GRUPO ELECTRÓGENO 60 KW) FUERA DE SERVICIO. REPARACIÓN CON EL DOBLE DE MATERIAL"));
            Seconds(2);
            Assert.IsTrue(Generator(Ge1).OutOfService);
            Assert.AreEqual(0, _grid.FuelPerHour, 1e-12);
            Assert.AreEqual(150, ge.Usage, 1e-9, "Averiado no suma horas.");
            Assert.AreEqual(1, Counter(ProductionCounters.ServiceBreakdowns), 1e-12);
            Assert.AreEqual(1, Counter(ProductionCounters.ServiceOverdue), 1e-12);

            Material(10, 3, 2);
            Assert.AreEqual(LineOrderStatus.InsufficientResources, Run(new ServiceAssetCommand(Ge1)).Status);
            Assert.IsTrue(Logged("REPARACIÓN DE GE-1 (GRUPO ELECTRÓGENO 60 KW) APLAZADA: FALTA MATERIAL"));
            Material(10, 4, 2);
            Assert.AreEqual(LineOrderStatus.Done, Run(new ServiceAssetCommand(Ge1)).Status);
            Assert.IsTrue(ge.InService);
            Assert.IsTrue(ge.Repair);
            Assert.AreEqual(60 - 0.1, ge.Remaining, 1e-9, "Reparación: el doble de parada (60 min).");
            Assert.AreEqual(0, Amount(ItemKeys.Bearings), 1e-9, "Y el doble de material.");
            Assert.AreEqual(0, Amount(ItemKeys.Filters), 1e-9);
            Assert.AreEqual(8, Amount(ItemKeys.SpareParts), 1e-9);
            Seconds(60);
            Assert.IsTrue(ge.Available);
            Assert.AreEqual(1, _service.Repairs);
            Assert.IsTrue(Logged("GE-1 (GRUPO ELECTRÓGENO 60 KW) REPARADO A 150 H"));
        }

        [Test]
        public void VehiclesWearByKilometersAndBreakDownWithoutService()
        {
            Grant("unl.power.grid", FuelState.Unlock, ServiceState.Unlock);
            SetAmount(ItemKeys.Fuel, 300);
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetServiceAutoCommand(false)).Status);
            FuelState fuel = _game.Context.Services.Get<FuelState>();
            DutyRecord duty = fuel.Of(DutyService.Ration);
            ServiceRecord pickup = _service.Find(Liaison);

            SetUsage(Liaison, 1150);
            _game.Step(4800 - 1);
            Assert.AreEqual(1, duty.Runs);
            Assert.AreEqual(16.8, duty.Liters, 1e-9, "Revisión próxima: consumo normal.");
            Assert.AreEqual(1270, pickup.Usage, 1e-9);
            Assert.IsTrue(Logged("REVISIÓN VENCIDA: CAMIONETA 4X4 DE ENLACE CON EL ALTO MANDO A 1270 KM. CONSUMO DE GASÓLEO +20 %. AVERÍA SEGURA A 1800 KM"));

            _game.Step(4800);
            Assert.AreEqual(16.8 + 16.8 * 1.2, duty.Liters, 1e-9, "Revisión vencida: +20 % de gasóleo por salida.");

            SetUsage(Liaison, 1790, true);
            _game.Step(4800);
            Assert.IsTrue(pickup.Broken);
            Assert.IsTrue(Logged("AVERÍA GRAVE POR FALTA DE REVISIÓN: CAMIONETA 4X4 DE ENLACE CON EL ALTO MANDO FUERA DE SERVICIO. ENLACE CON EL ALTO MANDO SUSPENDIDO"));
            _game.Step(4800);
            Assert.AreEqual(1, duty.Missed);
            Assert.AreEqual(3, duty.Runs);
            Assert.IsTrue(Logged("ENLACE CON EL ALTO MANDO CANCELADO: CAMIONETA 4X4 AVERIADO, FUERA DE SERVICIO. CUPO DE GASÓLEO DEL ALTO MANDO NO RECOGIDO"));

            Material(2, 4, 2);
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetServiceAutoCommand(true)).Status);
            Assert.IsTrue(pickup.Available, "El jefe de taller la repara entre salidas en cuanto hay material.");
            Assert.AreEqual(1, pickup.Services);
            Assert.AreEqual(1, _service.Repairs);
            Assert.AreEqual(0, pickup.Usage, 1e-12);
            Assert.AreEqual(0, Amount(ItemKeys.Bearings), 1e-9);
            Assert.IsTrue(Logged("CAMIONETA 4X4 DE ENLACE CON EL ALTO MANDO REPARADO A 1800 KM"));
            _game.Step(4800);
            Assert.AreEqual(4, duty.Runs);
            Assert.AreEqual(120, pickup.Usage, 1e-9);
        }

        [Test]
        public void ServiceOrdersNeedAuthorizationAndReportStatus()
        {
            Assert.AreEqual(LineOrderStatus.Locked, Run(new ServiceAssetCommand(Liaison)).Status);
            Assert.IsTrue(Logged("REVISIÓN DENEGADA: LAS REVISIONES SIGUEN A CARGO DEL TALLER DIVISIONAL"));
            Assert.AreEqual(LineOrderStatus.Locked, Run(new SetServiceAutoCommand(false)).Status);

            Grant(ServiceState.Unlock);
            Assert.AreEqual(LineOrderStatus.Invalid, Run(new ServiceAssetCommand("gen.diesel.60#9")).Status);
            Assert.AreEqual(LineOrderStatus.NoChange, Run(new ServiceAssetCommand(Liaison)).Status, "Sin uso no hay nada que revisar.");
            Assert.AreEqual(LineOrderStatus.NoChange, Run(new SetServiceAutoCommand(true)).Status);

            SetUsage(Liaison, 300);
            Material(1, 2, 1);
            Assert.AreEqual(LineOrderStatus.Done, Run(new ServiceAssetCommand(Liaison)).Status);
            ServiceRecord pickup = _service.Find(Liaison);
            Assert.AreEqual(1, pickup.Services);
            Assert.AreEqual(0, pickup.Usage, 1e-12);
            Assert.AreEqual(300, pickup.TotalUsage, 1e-12);
            Assert.AreEqual(0, Amount(ItemKeys.Filters), 1e-12);
            Assert.IsTrue(Logged("CAMIONETA 4X4 DE ENLACE CON EL ALTO MANDO REVISADO A 300 KM. EN SERVICIO; PRÓXIMA REVISIÓN A 1200 KM"));
        }

        [Test]
        public void ServiceStateSurvivesSaveLoadWithIdenticalHash()
        {
            GridLoad();
            Grant(ServiceState.Unlock);
            Material(10, 10, 5);
            SetUsage(Ge1, 90.2);
            SetUsage(Liaison, 640);
            Seconds(3);
            Assert.IsTrue(_service.Find(Ge1).InService);

            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                ServiceState service = load.Game.Context.Services.Get<ServiceState>();
                Assert.AreEqual(3, service.Records.Count);
                Assert.IsTrue(service.Find(Ge1).InService);
                Assert.AreEqual(640, service.Find(Liaison).Usage, 1e-12);
                Generator g;
                Assert.IsTrue(load.Game.Context.Services.Get<PowerGridState>().TryGet(Ge1, out g));
                Assert.IsTrue(g.OutOfService, "El grupo restaurado sigue en taller.");
                Assert.AreSame(g, service.Find(Ge1).Generator);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                EconomyState eco = load.Game.Context.Services.Get<EconomyState>();
                for (int i = 0; i < 30; i++)
                {
                    SetAmount(ItemKeys.Scrap, 0);
                    eco.Base.SetAmount(_eco.Catalog.Require(ItemKeys.Scrap), 0);
                    _game.Step(20);
                    load.Game.Step(20);
                }

                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Fichas, revisiones en curso y averías se guardan con la partida.");
                Assert.IsFalse(service.Find(Ge1).InService);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void TheWorkshopPanelFollowsCoverageAndDeficitBetweenWholeParts()
        {
            // Antes de la 0.0.89 la firma anotaba las existencias redondeadas hacia abajo y ni los días de cobertura ni el
            // déficit: con 7,4 y 7,6 rodamientos firmaba igual aunque la cobertura pasara de un día al siguiente, y el déficit
            // se encendía o apagaba a los tres días sin que el panel lo dijera.
            GridLoad();
            Grant(ServiceState.Unlock);
            Material(34, 120, 18);
            Seconds(4);
            var model = new WorkshopModel();
            model.Refresh(_game);
            Assert.IsTrue(model.Active);
            var coverage = new System.Collections.Generic.HashSet<string>();
            bool deficit = false, covered = false;
            int between = 0;
            double whole = -1;
            for (double stock = 0; stock < 12; stock += 0.07)
            {
                Material(34, stock, stock * 0.6);
                string before = model.DemandText;
                model.Refresh(_game);
                if (Math.Floor(stock + 1e-9) == whole && Math.Floor(stock * 0.6 + 1e-9) == Math.Floor(stock * 0.6 - 0.042 + 1e-9) && model.DemandText != before) between++;
                whole = Math.Floor(stock + 1e-9);
                var fresh = new WorkshopModel();
                fresh.Refresh(_game);
                string what = "taller con " + stock.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ": ";
                PanelTexts.AreEqual(PanelTexts.Of(fresh), PanelTexts.Of(model), what);
                Assert.AreEqual(fresh.Deficit, model.Deficit, what + "déficit");
                Assert.AreEqual(fresh.Alert, model.Alert, what + "alerta");
                coverage.Add(model.DemandText);
                deficit |= model.Deficit;
                covered |= !model.Deficit;
            }

            Assert.Greater(coverage.Count, 10, "La cobertura cambia con las existencias.");
            Assert.Greater(between, 2, "Y cambia entre existencias enteras, sin que cambien los rodamientos ni los filtros redondeados.");
            Assert.IsTrue(deficit && covered, "El déficit se enciende y se apaga.");
        }

        [Test]
        public void TheWorkshopPanelFollowsEachAssetMinuteByMinute()
        {
            // Antes de la 0.0.89 la firma de cada activo anotaba Math.Floor del uso sin el 1e-9 del texto (un uso de 0,999…
            // ya escribe 1 H), y no anotaba el uso total, ni si el activo ya tenía uso, ni si alcanzaban las existencias:
            // tras una revisión, el total cruzaba las horas enteras a otro ritmo, REVISAR no se habilitaba en el primer
            // minuto de marcha y el panel no veía que faltara o volviera el material.
            GridLoad();
            Grant(ServiceState.Unlock);
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetServiceAutoCommand(false)).Status);
            Material(34, 120, 18);
            var model = new WorkshopModel();
            model.Refresh(_game);
            var usages = new HashSet<string>();
            bool service = false, enabledAgain = false, unaffordable = false;
            for (int minute = 0; minute < 200; minute++)
            {
                if (minute == 35)
                {
                    Assert.AreEqual(LineOrderStatus.Done, Run(new ServiceAssetCommand(Ge1)).Status);
                    service = true;
                }

                if (minute == 140) Material(34, 0, 0);
                if (minute == 160) Material(34, 120, 18);
                if (minute == 180) Material(33.6, 119.5, 17.9999999999);
                Seconds(1);
                model.Refresh(_game);
                var fresh = new WorkshopModel();
                fresh.Refresh(_game);
                string what = "minuto " + minute + ": ";
                PanelTexts.AreEqual(PanelTexts.Of(fresh), PanelTexts.Of(model), what);
                Assert.AreEqual(fresh.Rows.Count, model.Rows.Count, what + "activos");
                // La línea del tablero escribe las existencias por debajo, como el texto de siempre: 33,6 piezas son 33.
                Assert.AreEqual(model.DashboardText(_eco.Base), model.AddDashboardText(new Core.Text.TextComposer(), _eco.Base).ToString(), what + "tablero");
                for (int i = 0; i < fresh.Rows.Count; i++)
                {
                    Assert.AreEqual(fresh.Rows[i].CanService, model.Rows[i].CanService, what + fresh.Rows[i].Callsign + " puede revisarse");
                    Assert.AreEqual(fresh.Rows[i].Affordable, model.Rows[i].Affordable, what + fresh.Rows[i].Callsign + " alcanza el material");
                    if (fresh.Rows[i].Key != Ge1) continue;
                    usages.Add(model.Rows[i].UsageText);
                    enabledAgain |= service && minute > 70 && model.Rows[i].CanService;
                    unaffordable |= !model.Rows[i].Affordable;
                }
            }

            Assert.Greater(usages.Count, 4, "El uso del grupo cambia con las horas de marcha y tras la revisión.");
            Assert.IsTrue(enabledAgain, "Tras la revisión, el grupo vuelve a poder revisarse en cuanto suma uso.");
            Assert.IsTrue(unaffordable, "Sin rodamientos ni filtros, la revisión no alcanza.");
        }

        [Test]
        public void ModelsReportWorkshopRowsPowerStatusAndDashboardLine()
        {
            var model = new WorkshopModel();
            model.Refresh(_game);
            Assert.IsFalse(model.Visible, "Sin autorización ni taller no hay panel.");

            GridLoad();
            Grant(ServiceState.Unlock);
            Material(34, 120, 18);
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetServiceAutoCommand(false)).Status);
            SetUsage(Ge1, 99.95);
            Seconds(4);
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            Assert.IsTrue(model.Active);
            Assert.AreEqual("REPUESTOS 34/100 · RODAMIENTOS 120/300 · KITS DE FILTROS 18/120", model.StockText);
            Assert.AreEqual("SIN TALLER DE FABRICACIÓN · CONSTRUIR EN LÍNEAS AUTOMÁTICAS", model.LinesText);
            StringAssert.StartsWith("DEMANDA DE REVISIONES: REP ", model.DemandText);
            StringAssert.Contains(" · COBERTURA ROD ", model.DemandText);
            Assert.IsFalse(model.Deficit, "120 rodamientos y 18 filtros cubren semanas de revisiones.");
            Assert.AreEqual(3, model.Rows.Count);
            ServiceRow ge = model.Rows[0];
            Assert.AreEqual("GE-1", ge.Callsign);
            Assert.AreEqual(ServiceCondition.Overdue, ge.Condition);
            StringAssert.StartsWith("100/100 H DE MARCHA · TOTAL 100 H · 0 REVISIONES", ge.UsageText);
            Assert.AreEqual("REVISIÓN VENCIDA: CONSUMO +15 % · AVERÍA A 150 H", ge.StateText);
            StringAssert.StartsWith("REVISIÓN: ", ge.CostText);
            StringAssert.EndsWith(" · 30 MIN EN TALLER", ge.CostText);
            Assert.IsTrue(ge.CanService);
            Assert.IsTrue(ge.Affordable);
            Assert.AreEqual("REVISAR", ge.ActionText);
            Assert.IsTrue(ge.Alert);
            Assert.AreEqual(100 / 150.0, ge.Wear, 1e-3);
            Assert.AreEqual("CAMIONETA 4X4", model.Rows[1].Callsign);
            Assert.AreEqual("EN SERVICIO", model.Rows[1].StateText);
            Assert.IsFalse(model.Rows[1].CanService);
            StringAssert.EndsWith(" · ENTRE SALIDAS", model.Rows[1].CostText);
            Assert.AreEqual("PROGRAMACIÓN SUSPENDIDA: SOLO REVISIONES POR ORDEN DEL MANDO", model.AutoText);
            Assert.AreEqual("3 ACTIVOS · 0 EN REVISIÓN · 1 VENCIDA · 0 AVERIADOS · 0 REVISIONES", model.SummaryText);
            Assert.IsTrue(model.Alert);

            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(_game);
            Assert.AreEqual("TALLER: 0 EN REVISIÓN · 1 VENCIDA · 0 AVERIADOS · REP 34 · ROD 120 · FLT 18", dashboard.WorkshopText);
            Assert.IsTrue(dashboard.WorkshopAlert);

            // Sin filtros ni taller que los fabrique: déficit y revisión sin material.
            SetAmount(ItemKeys.Filters, 0);
            Seconds(1);
            model.Refresh(_game);
            Assert.IsTrue(model.Deficit);
            StringAssert.EndsWith(" · FLT 0 D · EL TALLER NO LA CUBRE", model.DemandText);
            Assert.IsFalse(model.Rows[0].Affordable);
            dashboard.Refresh(_game);
            StringAssert.EndsWith(" · FLT 0 · FABRICACIÓN INSUFICIENTE", dashboard.WorkshopText);
            SetAmount(ItemKeys.Filters, 18);

            Assert.IsNotNull(WorkshopModel.Service(_game, Ge1));
            Seconds(1);
            model.Refresh(_game);
            Assert.AreEqual(ServiceCondition.InService, model.Rows[0].Condition);
            StringAssert.StartsWith("EN REVISIÓN: 29 MIN", model.Rows[0].StateText);
            Assert.IsFalse(model.Rows[0].CanService);
            var power = new PowerModel();
            power.Refresh(_game);
            Assert.AreEqual("EN REVISIÓN: 29 MIN", power.Sources[1].StatusText);

            Build("line.workshop");
            model.Refresh(_game);
            StringAssert.StartsWith("TALLER DE FABRICACIÓN: 1 LÍNEA, 1 MÁQUINA · REP +7.5/H · ROD +0.0/H · FLT +0.0/H", model.LinesText);

            // Dentro del minuto de taller, la red conserva la cadena del grupo en revisión (0.0.89).
            int kept = 0;
            for (int c = 0; c < 2 * _tps; c++)
            {
                string before = power.Sources[1].StatusText;
                _game.Step(1);
                power.Refresh(_game);
                var fresh = new PowerModel();
                fresh.Refresh(_game);
                Assert.AreEqual(fresh.Sources[1].StatusText, power.Sources[1].StatusText, "Ciclo " + c);
                StringAssert.StartsWith("EN REVISIÓN: ", power.Sources[1].StatusText);
                if (ReferenceEquals(before, power.Sources[1].StatusText)) kept++;
                else Assert.AreNotEqual(before, power.Sources[1].StatusText, "Ciclo " + c + ": una cadena nueva solo cuando cambian los minutos.");
            }

            Assert.GreaterOrEqual(kept, 2 * _tps - 3, "Los minutos de taller cambian dos veces en dos minutos.");
        }
    }
}
