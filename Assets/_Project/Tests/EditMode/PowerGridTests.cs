using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Numerics;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Manual;
using Retaguardia.Industry.Power;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    public sealed class PowerGridTests
    {
        private GameManager _game;
        private EconomyState _eco;
        private LineState _lines;
        private PowerGridState _grid;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _eco = _game.Context.Services.Get<EconomyState>();
            _lines = _game.Context.Services.Get<LineState>();
            _grid = _game.Context.Services.Get<PowerGridState>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private double Amount(string key) => _eco.Base.Get(_eco.Catalog.Require(key));

        private void SetAmount(string key, double amount) => _eco.Base.SetAmount(_eco.Catalog.Require(key), amount);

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

        /// <summary>Dos fundiciones de desguace (sin insumos, carga continua): 45 + 30 = 75 KW sobre la acometida de 80.</summary>
        private void BaseLoad(out ProductionLine a, out ProductionLine b)
        {
            Grant("unl.lines.foundry", "unl.lines.refinery");
            a = Build("line.foundry", 3);
            b = Build("line.foundry", 2);
            Seconds(25);
            Assert.AreEqual(75, _grid.DemandKw, 1e-9, "Las ampliaciones entran en el ciclo siguiente.");
            Assert.IsFalse(_grid.Overloaded);
        }

        private ProductionLine Refinery()
        {
            Funds();
            BuildLineCommand cmd = Run(new BuildLineCommand("line.refinery"));
            Assert.AreEqual(LineOrderStatus.Done, cmd.Status);
            ProductionLine line;
            _lines.TryGet(cmd.LineKey, out line);
            return line;
        }

        private void Priority(ProductionLine line, PowerPriority priority)
        {
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetLinePriorityCommand(line.Key, priority)).Status);
        }

        private bool Logged(string text) => _game.Log.FindLatestContaining(text).IsValid;

        /// <summary>El último parte del jefe de red que contiene <paramref name="text"/>, entero, para compararlo palabra por palabra (0.0.96).</summary>
        private string Said(string text)
        {
            LogEntry e = _game.Log.FindLatestContaining(text);
            Assert.IsTrue(e.IsValid, text);
            Assert.AreEqual(PowerSystem.GridCallsign, e.Origin, text);
            return e.Message;
        }

        [Test]
        public void CatalogDefinesCivilFeedGeneratorsAndLineLoads()
        {
            GameCatalog catalog = _game.Context.Services.Get<GameCatalog>();
            Assert.AreEqual(3, catalog.Generators.Count);
            GeneratorDefinition civil = catalog.Generators.Require("gen.civil");
            Assert.IsTrue(civil.Fixed);
            Assert.IsFalse(civil.UsesFuel);
            Assert.AreEqual(80, civil.CapacityKw, 1e-12);
            Assert.AreEqual(45, civil.RestrictedKw, 1e-12);
            Assert.AreEqual("unl.power.grid", civil.RestrictedBy);
            GeneratorDefinition ge = catalog.Generators.Require("gen.diesel.60");
            Assert.AreEqual(60, ge.CapacityKw, 1e-12);
            Assert.AreEqual(0.3, ge.FuelPerKwh, 1e-12);
            Assert.AreEqual(4, ge.MaxInstances);
            Assert.AreEqual("unl.power.grid", ge.RequiredUnlock);
            Assert.AreEqual("unl.power.heavy", catalog.Generators.Require("gen.diesel.150").RequiredUnlock);
            Assert.AreEqual(6, catalog.Lines.Require("line.press").PowerKw, 1e-12);
            Assert.AreEqual(15, catalog.Lines.Require("line.foundry").PowerKw, 1e-12);
            Assert.AreEqual(8, catalog.Lines.Require("line.explosives").PowerKw, 1e-12);
            Assert.AreEqual("unl.power.grid", catalog.Recipes.Require("rec.manual.fuel").RequiredUnlock);
            StringAssert.Contains("3 FUENTES DE ENERGÍA", catalog.Summary());
            Assert.AreEqual(StatKeys.PowerShedding, catalog.Upgrades.Require("upg.power.shedding").EffectsPerLevel[0].Stat);

            Assert.AreEqual(1, _grid.Generators.Count, "La acometida está desde el primer minuto.");
            Assert.AreEqual("RC", _grid.Generators[0].Callsign);
            Assert.AreEqual(80, _grid.InstalledKw, 1e-12);
        }

        [Test]
        public void CatalogRejectsFixedSourceThatBurnsFuel()
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Power));
            JsonArray entries = doc.GetArray("entries");
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].AsObject().GetString("id", string.Empty) == "gen.civil") entries[i].AsObject().Set("fuelPerKwh", 0.3);
            }

            src.Set(CatalogDocuments.Power, JsonWriter.Write(doc));
            CatalogException ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            StringAssert.Contains("una fuente fija no consume combustible", ex.Message);
        }

        [Test]
        public void CivilFeedCarriesSmallDemandWithoutFuel()
        {
            Grant("unl.lines.foundry");
            ProductionLine line = Build("line.foundry");
            double fuel = Amount(ItemKeys.Fuel);
            Seconds(30);
            Assert.AreEqual(15, _grid.DemandKw, 1e-9);
            Assert.AreEqual(80, _grid.CapacityKw, 1e-9);
            Assert.AreEqual(15, _grid.ServedKw, 1e-9);
            Assert.AreEqual(15, _grid.Generators[0].OutputKw, 1e-9);
            Assert.IsTrue(line.Powered);
            Assert.AreEqual(PowerCut.None, line.Cut);
            Assert.AreEqual(15 * 30 / 60.0, _grid.Generators[0].EnergyKwh, 0.3, "La acometida registra la energía entregada.");
            Assert.AreEqual(fuel, Amount(ItemKeys.Fuel), 1e-12, "La red civil no consume gasóleo.");
            Assert.AreEqual(0, _grid.FuelPerHour, 1e-12);
        }

        [Test]
        public void SustainedOverloadTripsBreakerAndFreezesLines()
        {
            ProductionLine a, b;
            BaseLoad(out a, out b);
            ProductionLine r = Refinery();
            Assert.IsTrue(r.Running, "La refinería carga su primer ciclo en el minuto de la obra.");

            _game.Step(29);
            Assert.AreEqual(85, _grid.DemandKw, 1e-9);
            Assert.IsTrue(_grid.Overloaded);
            Assert.IsFalse(_grid.Tripped, "2,9 minutos de sobrecarga: el disyuntor aguanta.");
            Assert.IsTrue(a.Powered);
            _game.Step(1);
            Assert.IsTrue(_grid.Tripped, "3 minutos sostenidos abren el disyuntor.");
            Assert.AreEqual(1, _grid.Trips);
            Assert.AreEqual(1, _game.Context.Counters.Get(ProductionCounters.PowerTrips), 1e-9);
            Assert.AreEqual("SOBRECARGA EN RED DE RETAGUARDIA: DEMANDA 85 KW SOBRE 80 KW. DISYUNTOR GENERAL ABIERTO. APAGÓN DE 10 MIN EN LÍNEAS SIN PRIORIDAD ALTA.", Said("SOBRECARGA EN RED"));
            Assert.AreEqual(Precedence.Flash, _game.Log.FindLatestContaining("SOBRECARGA EN RED").Precedence);

            _game.Step(1);
            Assert.AreEqual(LineStatus.NoPower, a.Status);
            Assert.AreEqual(PowerCut.Blackout, a.Cut);
            Assert.AreEqual("APAGÓN: DISYUNTOR GENERAL ABIERTO", a.Detail);
            Assert.AreEqual(0, _grid.ServedKw, 1e-12);
            double progress = a.ProgressSeconds;
            double produced = a.Produced;
            _game.Step(50);
            Assert.AreEqual(progress, a.ProgressSeconds, 1e-12, "El ciclo queda congelado durante el apagón.");
            Assert.AreEqual(produced, a.Produced, 1e-12);
            Assert.IsTrue(a.Running, "Conserva el lote cargado.");

            _game.Step(49);
            Assert.IsFalse(_grid.Tripped, "Diez minutos de apagón y rearme.");
            Assert.AreEqual("DISYUNTOR GENERAL REARMADO. RED DE RETAGUARDIA RESTABLECIDA.", Said("DISYUNTOR GENERAL REARMADO"));
            Assert.AreEqual(Precedence.Priority, _game.Log.FindLatestContaining("DISYUNTOR GENERAL REARMADO").Precedence);
            Assert.IsTrue(a.Powered);
            _game.Step(31);
            Assert.AreEqual(2, _grid.Trips, "Con la misma demanda vuelve a disparar: hay que reducir carga o instalar grupos.");
        }

        [Test]
        public void HighPriorityBarKeepsRunningDuringBlackout()
        {
            ProductionLine a, b;
            BaseLoad(out a, out b);
            ProductionLine r = Refinery();
            Priority(r, PowerPriority.High);
            Assert.AreEqual(LineOrderStatus.NoChange, Run(new SetLinePriorityCommand(r.Key, PowerPriority.High)).Status);
            Assert.AreEqual(LineOrderStatus.Invalid, Run(new SetLinePriorityCommand("line.none#9", PowerPriority.High)).Status);
            Assert.IsTrue(Logged("REF-1: PRIORIDAD ELÉCTRICA ALTA"));
            Seconds(3.5);
            Assert.IsTrue(_grid.Tripped);
            Assert.IsTrue(r.Powered, "La barra prioritaria cabe en la acometida y sigue en servicio.");
            Assert.AreEqual(LineStatus.Running, r.Status);
            Assert.IsFalse(a.Powered);
            Assert.IsFalse(b.Powered);
            Assert.AreEqual(10, _grid.HighDemandKw, 1e-9);
            Assert.AreEqual(10, _grid.ServedKw, 1e-9);
            Assert.AreEqual(2, _grid.UnpoweredLines);
            double progress = r.ProgressSeconds;
            _game.Step(5);
            Assert.Greater(r.ProgressSeconds, progress);
        }

        [Test]
        public void SheddingDisconnectsLowThenNormalWithoutTripping()
        {
            // Cuadro de deslastre instalado sin autorizar aún la red diésel: la acometida sigue en 80 KW.
            _game.Context.Modifiers.SetSource("test.shedding", new[] { new StatModifier(StatKeys.PowerShedding, ModifierKind.Add, 1) });
            ProductionLine a, b;
            BaseLoad(out a, out b);
            Assert.IsTrue(_grid.SheddingInstalled);
            ProductionLine r = Refinery();
            Priority(r, PowerPriority.Low);
            Seconds(1);
            Assert.AreEqual(PowerCut.Shed, r.Cut);
            Assert.AreEqual(LineStatus.NoPower, r.Status);
            Assert.AreEqual("DESLASTRADA POR SOBRECARGA", r.Detail);
            Assert.AreEqual(1, _grid.ShedLines);
            Assert.AreEqual(75, _grid.ServedKw, 1e-9);
            Assert.IsTrue(_grid.Overloaded, "La demanda de la red es la de antes de deslastrar.");
            var shedding = new ProductionDashboardModel();
            shedding.Refresh(_game);
            Assert.AreEqual(OldPowerText(_grid), shedding.PowerText, "Deslastre.");
            StringAssert.Contains(" · DESLASTRE · 1 LÍNEA(S) DESCONECTADA(S)", shedding.PowerText, "El deslastre se nombra antes que la sobrecarga.");
            Assert.AreEqual("DESLASTRE AUTOMÁTICO: DEMANDA 85 KW SOBRE 80 KW. DESCONECTADAS: REF-1.", Said("DESLASTRE AUTOMÁTICO"));
            Assert.AreEqual(Precedence.Priority, _game.Log.FindLatestContaining("DESLASTRE AUTOMÁTICO").Precedence);
            Seconds(20);
            Assert.AreEqual(0, _grid.Trips, "El cuadro de deslastre evita el disyuntor general.");
            Assert.IsTrue(a.Powered && b.Powered);

            Priority(r, PowerPriority.High);
            Seconds(1);
            Assert.IsTrue(r.Powered);
            Assert.AreEqual(PowerCut.Shed, b.Cut, "Sin barra baja, cae la última línea normal construida.");
            Assert.IsTrue(a.Powered);
            Assert.AreEqual(55, _grid.ServedKw, 1e-9);

            Assert.AreEqual(LineOrderStatus.Done, Run(new ToggleLineCommand(b.Key, false)).Status);
            Seconds(4);
            Assert.IsFalse(Logged("DESLASTRE CONCLUIDO"));
            Seconds(1.5);
            Assert.AreEqual("DESLASTRE CONCLUIDO: CARGA RESTABLECIDA EN TODAS LAS LÍNEAS.", Said("DESLASTRE CONCLUIDO"));
            Assert.AreEqual(Precedence.Routine, _game.Log.FindLatestContaining("DESLASTRE CONCLUIDO").Precedence);
            Assert.AreEqual(0, _grid.ShedLines);

            // Un deslastre de dos líneas las nombra en el orden de construcción, separadas por comas (0.0.96).
            ProductionLine r2 = Refinery();
            Priority(r2, PowerPriority.Low);
            Seconds(1);
            Assert.AreEqual(0, _grid.ShedLines, "65 KW caben en la acometida.");
            Assert.AreEqual(LineOrderStatus.Done, Run(new ToggleLineCommand(b.Key, true)).Status);
            Seconds(25);
            Assert.AreEqual(2, _grid.ShedLines);
            Assert.AreEqual(PowerCut.Shed, b.Cut);
            Assert.AreEqual(PowerCut.Shed, r2.Cut);
            Assert.AreEqual("DESLASTRE AUTOMÁTICO: DEMANDA 95 KW SOBRE 80 KW. DESCONECTADAS: " + b.Callsign + ", " + r2.Callsign + ".", Said("DESLASTRE AUTOMÁTICO"));
        }

        [Test]
        public void GeneratorsNeedAuthorizationAndBurnFuelForTheirShare()
        {
            Funds();
            Assert.AreEqual(LineOrderStatus.Locked, Run(new BuildGeneratorCommand("gen.diesel.60")).Status);
            Grant("unl.power.grid");
            Funds();
            BuildGeneratorCommand cmd = Run(new BuildGeneratorCommand("gen.diesel.60"));
            Assert.AreEqual(LineOrderStatus.Done, cmd.Status);
            Assert.AreEqual("gen.diesel.60#1", cmd.GeneratorKey);
            Assert.AreEqual(200, Amount(ItemKeys.Scrap), 1e-9);
            Assert.AreEqual(160, Amount(ItemKeys.Brass), 1e-9);
            Assert.IsTrue(Logged("GE-1 INSTALADO"));
            Generator ge;
            Assert.IsTrue(_grid.TryGet("gen.diesel.60#1", out ge));
            Assert.AreEqual("GE-1", ge.Callsign);
            Assert.AreEqual(105, _grid.InstalledKw, 1e-9, "Con la red diésel autorizada la acometida civil queda en 45 KW.");
            Assert.IsTrue(_grid.CivilRestricted);
            Assert.AreEqual("SUBESTACIÓN MUNICIPAL SATURADA: ACOMETIDA DE RED CIVIL RESTRINGIDA A 45 KW. LA DEMANDA RESTANTE DEBE CUBRIRSE CON GRUPOS ELECTRÓGENOS.", Said("SUBESTACIÓN MUNICIPAL SATURADA"));
            Assert.AreEqual(Precedence.Priority, _game.Log.FindLatestContaining("SUBESTACIÓN MUNICIPAL SATURADA").Precedence);

            ProductionLine a, b;
            BaseLoad(out a, out b);
            Refinery();
            SetAmount(ItemKeys.Fuel, 100);
            double used = ge.FuelUsed;
            Seconds(60);
            Assert.AreEqual(105, _grid.CapacityKw, 1e-9);
            Assert.AreEqual(0, _grid.Trips);
            Assert.AreEqual(45, _grid.Generators[0].OutputKw, 1e-9);
            Assert.AreEqual(40, ge.OutputKw, 1e-9, "La acometida cubre 45 KW; el grupo, el resto.");
            Assert.AreEqual(12, _grid.FuelPerHour, 1e-9, "40 KW × 0,3 L/KWH.");
            Assert.AreEqual(100 - 12, Amount(ItemKeys.Fuel), 1e-6);
            Assert.AreEqual(12, ge.FuelUsed - used, 1e-6);
            var burning = new ProductionDashboardModel();
            burning.Refresh(_game);
            Assert.AreEqual(OldPowerText(_grid), burning.PowerText, "Con un grupo en carga.");
            StringAssert.EndsWith(" L (" + (Amount(ItemKeys.Fuel) / 12).ToString("0.0", CultureInfo.InvariantCulture) + " H)", burning.PowerText, "La autonomía del gasóleo.");

            Funds();
            Assert.IsTrue(Run(new PurchaseUpgradeCommand("upg.power.injectors")).Succeeded);
            Seconds(1);
            Assert.AreEqual(12 * 0.92, _grid.FuelPerHour, 1e-9, "Inyectores revisados: −8 % por nivel.");

            var power = new PowerModel();
            power.Refresh(_game);
            Assert.AreEqual("ACOMETIDA FIJA · SUBESTACIÓN SATURADA: CUPO DE 45 KW DE 80 KW", power.Sources[0].StatusText);
            Assert.AreEqual("EN CARGA", power.Sources[1].StatusText);

            Assert.AreEqual(ge.Definition.Id + "#" + ge.Serial, ge.Key);
            Assert.AreSame(ge.Key, ge.Key, "Tipo y número no cambian: la clave no se recompone en cada lectura.");
            Assert.AreEqual(LineOrderStatus.Done, Run(new ToggleGeneratorCommand(ge.Key, false)).Status);
            Assert.AreEqual(LineOrderStatus.NoChange, Run(new ToggleGeneratorCommand(ge.Key, false)).Status);
            Assert.AreEqual(45, _grid.CapacityKw, 1e-9, "Grupo parado por orden: sale de la red.");
        }

        [Test]
        public void RunningOutOfFuelDropsGeneratorsAndTripsTheGrid()
        {
            Grant("unl.power.grid");
            Funds();
            Run(new BuildGeneratorCommand("gen.diesel.60"));
            ProductionLine a, b;
            BaseLoad(out a, out b);
            Refinery();
            SetAmount(ItemKeys.Fuel, 0.001);
            Seconds(1);
            Assert.IsTrue(_grid.FuelOut);
            Assert.AreEqual("GRUPOS ELECTRÓGENOS PARADOS: SIN GASÓLEO EN BASE CENTRAL. LA RED QUEDA CON LA ACOMETIDA CIVIL.", Said("GRUPOS ELECTRÓGENOS PARADOS"));
            Assert.AreEqual(Precedence.Flash, _game.Log.FindLatestContaining("GRUPOS ELECTRÓGENOS PARADOS").Precedence);
            Assert.AreEqual(45, _grid.CapacityKw, 1e-9);
            Seconds(3);
            Assert.IsTrue(_grid.Tripped);

            var power = new PowerModel();
            power.Refresh(_game);
            Assert.IsTrue(power.Alert);
            Assert.IsTrue(power.Sources[1].Starved);
            Assert.AreEqual("PARADO: SIN GASÓLEO", power.Sources[1].StatusText);
            StringAssert.StartsWith("SIN GASÓLEO: GRUPOS PARADOS", power.FuelText);
            string fuel = power.FuelText;
            power.Refresh(_game);
            Assert.AreSame(fuel, power.FuelText, "Sin ciclo ni orden de por medio, el panel conserva lo que compuso.");

            SetAmount(ItemKeys.Fuel, 50);
            power.Refresh(_game);
            StringAssert.Contains("GASÓLEO 50 L", power.FuelText, "El gasóleo de Base Central cambia fuera del ciclo: el panel lo cuenta.");
            Seconds(0.2);
            Assert.IsFalse(_grid.FuelOut);
            Assert.AreEqual("GASÓLEO REPUESTO. GRUPOS ELECTRÓGENOS EN SERVICIO.", Said("GASÓLEO REPUESTO"));
            Assert.AreEqual(Precedence.Priority, _game.Log.FindLatestContaining("GASÓLEO REPUESTO").Precedence);
            Assert.AreEqual(105, _grid.CapacityKw, 1e-9);
        }

        [Test]
        public void PanelWritesEachCycleOnlyTheTextsThatSayOtherThings()
        {
            Grant("unl.power.grid");
            Funds();
            Run(new BuildGeneratorCommand("gen.diesel.60"));
            ProductionLine a, b;
            BaseLoad(out a, out b);
            Refinery();
            SetAmount(ItemKeys.Fuel, 900.4);
            var power = new PowerModel();
            Dictionary<string, string> before = null;
            int kept = 0, changed = 0;
            for (int c = 0; c < 3 * _tps; c++)
            {
                SetAmount(ItemKeys.Scrap, 0);
                _game.Step(1);
                power.Refresh(_game);
                Dictionary<string, string> now = PanelTexts.Of(power);
                var fresh = new PowerModel();
                fresh.Refresh(_game);
                PanelTexts.AreEqual(PanelTexts.Of(fresh), now, "Ciclo " + c);
                PanelTexts.Kept(before, now, "Ciclo " + c, ref kept, ref changed);
                before = now;

                // Lo mismo que la concatenación de siempre, con los formatos que devuelven cadena.
                Assert.AreEqual("DEMANDA " + PowerSystem.Kw(_grid.DemandKw) + " · CAPACIDAD " + PowerSystem.Kw(_grid.CapacityKw) + " ("
                    + NumberFormatter.FormatPercent(power.LoadFraction) + ") · BARRA ALTA " + PowerSystem.Kw(_grid.HighDemandKw)
                    + " · APERTURAS DEL DISYUNTOR " + _grid.Trips.ToString(CultureInfo.InvariantCulture), power.SummaryText, "Ciclo " + c);
                double liters = Amount(ItemKeys.Fuel);
                Assert.AreEqual("GASÓLEO " + liters.ToString("0", CultureInfo.InvariantCulture) + " L · CONSUMO " + _grid.FuelPerHour.ToString("0.0", CultureInfo.InvariantCulture)
                    + " L/H · AUTONOMÍA " + (liters / _grid.FuelPerHour).ToString("0.0", CultureInfo.InvariantCulture) + " H · CUPO "
                    + (PowerGridState.RationLiters * _game.Context.Modifiers.Factor(StatKeys.PowerRation)).ToString("0", CultureInfo.InvariantCulture) + " L EN "
                    + ((PowerGridState.RationIntervalSeconds - _grid.RationSeconds) / 60.0).ToString("0.0", CultureInfo.InvariantCulture) + " H", power.FuelText, "Ciclo " + c);
                for (int i = 0; i < _grid.Generators.Count; i++)
                {
                    Generator g = _grid.Generators[i];
                    Assert.AreEqual(PowerSystem.Kw(g.CapacityKw) + " · CARGA " + PowerSystem.Kw(g.OutputKw) + " (" + NumberFormatter.FormatPercent(g.LoadFraction) + ")"
                        + (g.Definition.UsesFuel ? " · " + (g.OutputKw * g.Definition.FuelPerKwh * g.FuelFactor).ToString("0.0", CultureInfo.InvariantCulture) + " L/H NOMINALES" : string.Empty)
                        + " · ENTREGADO " + NumberFormatter.Format(g.EnergyKwh) + " KWH", power.Sources[i].LoadText, "Ciclo " + c);
                }
            }

            TestContext.WriteLine("conservados " + kept + " · cambiados " + changed);
            Assert.Greater(kept, 4 * 3 * _tps, "Los textos que dicen lo mismo siguen siendo la misma cadena ciclo tras ciclo.");
            Assert.Greater(changed, 3 * _tps, "La energía entregada cambia lo escrito en cada ciclo.");
        }

        [Test]
        public void HighCommandDeliversFuelQuotaEveryEightHours()
        {
            SetAmount(ItemKeys.Fuel, 0);
            _game.Step(5000);
            Assert.AreEqual(0, Amount(ItemKeys.Fuel), 1e-12, "Sin red autorizada no hay cupo.");

            Grant("unl.power.grid");
            _game.Step(4799);
            Assert.AreEqual(0, Amount(ItemKeys.Fuel), 1e-12);
            _game.Step(1);
            Assert.AreEqual(60, Amount(ItemKeys.Fuel), 1e-9);
            Assert.AreEqual(1, _game.Context.Counters.Get(ProductionCounters.FuelRations), 1e-9);
            Assert.AreEqual("CUPO DE GASÓLEO DEL ALTO MANDO RECIBIDO: 60 L.", Said("CUPO DE GASÓLEO"));
            LogEntry quota = _game.Log.FindLatestContaining("CUPO DE GASÓLEO");
            Assert.AreEqual(Precedence.Routine, quota.Precedence);
            Assert.AreEqual(LogChannel.Logistics, quota.Channel);

            SetAmount(ItemKeys.Fuel, 360);
            _game.Step(4800);
            Assert.AreEqual(400, Amount(ItemKeys.Fuel), 1e-9);
            Assert.AreEqual("CUPO DE GASÓLEO DEL ALTO MANDO RECIBIDO: 40 L. 20 L PERDIDOS: TANQUES LLENOS.", Said("CUPO DE GASÓLEO"));
        }

        [Test]
        public void FuelTransferCrewRequiresGridAuthorization()
        {
            var order = new ManualOrderCommand("rec.manual.fuel", 1);
            Run(order);
            Assert.AreEqual(OrderStatus.Locked, order.Status);

            Grant("unl.power.grid");
            SetAmount(ItemKeys.Fuel, 0);
            order = new ManualOrderCommand("rec.manual.fuel", 1);
            Run(order);
            Assert.AreEqual(OrderStatus.Accepted, order.Status);
            _game.Step(15 * _tps);
            Assert.AreEqual(5, Amount(ItemKeys.Fuel), 1e-9);
        }

        [Test]
        public void ReadingsAndRestrictedFeedHoldRightAfterLoadBeforeTheFirstCycle()
        {
            Grant("unl.power.grid");
            Funds();
            Generator ge = null;
            Assert.AreEqual(LineOrderStatus.Done, Run(new BuildGeneratorCommand("gen.diesel.60")).Status);
            Assert.IsTrue(_grid.TryGet("gen.diesel.60#1", out ge));
            ProductionLine a, b;
            BaseLoad(out a, out b);
            Refinery();
            SetAmount(ItemKeys.Fuel, 100);
            Seconds(30);
            Assert.IsTrue(_grid.CivilRestricted);
            Assert.Greater(_grid.FuelPerHour, 0);

            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                PowerGridState grid = load.Game.Context.Services.Get<PowerGridState>();
                // Sin ningún ciclo tras la carga: quien lee la red (panel, dirección) ve lo mismo que al guardar.
                Assert.AreEqual(45, grid.Generators[0].CapacityKw, 1e-12, "La acometida restringida rige desde la carga.");
                Assert.AreEqual(_grid.InstalledKw, grid.InstalledKw, 1e-12);
                Assert.AreEqual(_grid.CapacityKw, grid.CapacityKw, 1e-12);
                Assert.AreEqual(_grid.DemandKw, grid.DemandKw, 1e-12);
                Assert.AreEqual(_grid.ServedKw, grid.ServedKw, 1e-12);
                Assert.AreEqual(_grid.FuelPerHour, grid.FuelPerHour, 1e-12);
                Assert.AreEqual(_grid.ProjectedFuelPerHour, grid.ProjectedFuelPerHour, 1e-12);
                Generator twin;
                Assert.IsTrue(grid.TryGet(ge.Key, out twin));
                Assert.AreEqual(ge.OutputKw, twin.OutputKw, 1e-12);
                var before = new PowerModel();
                before.Refresh(_game);
                var after = new PowerModel();
                after.Refresh(load.Game);
                Assert.AreEqual(before.Sources[0].StatusText, after.Sources[0].StatusText);
                Assert.AreEqual(before.Sources[1].StatusText, after.Sources[1].StatusText);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void BlackoutSurvivesSaveLoadWithIdenticalHash()
        {
            ProductionLine a, b;
            BaseLoad(out a, out b);
            ProductionLine r = Refinery();
            Priority(r, PowerPriority.High);
            Seconds(5);
            Assert.IsTrue(_grid.Tripped);

            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                PowerGridState grid = load.Game.Context.Services.Get<PowerGridState>();
                Assert.IsTrue(grid.Tripped);
                Assert.AreEqual(_grid.TripRemaining, grid.TripRemaining, 1e-12);
                Assert.AreEqual(_grid.Trips, grid.Trips);
                Assert.AreEqual(PowerPriority.High, load.Game.Context.Services.Get<LineState>().Lines[2].Priority);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                for (int i = 0; i < 30; i++)
                {
                    SetAmount(ItemKeys.Scrap, 0);
                    load.Game.Context.Services.Get<EconomyState>().Base.SetAmount(_eco.Catalog.Require(ItemKeys.Scrap), 0);
                    _game.Step(20);
                    load.Game.Step(20);
                }

                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Disyuntor, apagón y prioridades se guardan con la partida.");
                Assert.AreEqual(_grid.Trips, grid.Trips);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void ModelsReportGridStateAndCutLines()
        {
            ProductionLine a, b;
            BaseLoad(out a, out b);
            Refinery();
            _game.Step(10);

            var power = new PowerModel();
            power.Refresh(_game);
            Assert.IsTrue(power.Visible);
            Assert.IsTrue(power.Alert);
            StringAssert.StartsWith("DEMANDA 85 KW · CAPACIDAD 80 KW", power.SummaryText);
            StringAssert.StartsWith("SOBRECARGA · DISYUNTOR ABRE EN 2.0 MIN", power.BreakerText);
            Assert.AreEqual(1, power.Sources.Count);
            Assert.AreEqual("ACOMETIDA FIJA · SIN COMBUSTIBLE", power.Sources[0].StatusText);
            Assert.AreEqual(2, power.BuildOptions.Count);
            Assert.IsFalse(power.BuildOptions[0].CanBuild);
            Assert.AreEqual("PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO", power.BuildOptions[0].StatusText);
            PowerGridState grid = _game.Context.Services.Get<PowerGridState>();
            var early = new ProductionDashboardModel();
            early.Refresh(_game);
            Assert.AreEqual(OldPowerText(grid), early.PowerText, "Sobrecarga.");
            StringAssert.Contains(" · SOBRECARGA", early.PowerText);

            Seconds(3);
            power.Refresh(_game);
            StringAssert.StartsWith("DISYUNTOR GENERAL ABIERTO", power.BreakerText);
            var lines = new LinesModel();
            LinePanelTexts.Refresh(lines, _game);
            LineCard card = lines.Cards[0];
            Assert.AreEqual(LineStatus.NoPower, card.Status);
            StringAssert.StartsWith("SIN ENERGÍA", card.StatusText);
            Assert.IsTrue(card.PowerCut);
            StringAssert.Contains("PRIORIDAD NORMAL", card.PowerLine);
            StringAssert.Contains("SIN ENERGÍA 3", lines.SummaryText);

            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(_game);
            Assert.IsTrue(dashboard.PowerAlert);
            StringAssert.Contains("APAGÓN · DISYUNTOR ABIERTO", dashboard.PowerText);
            StringAssert.Contains("3 SIN ENERGÍA", dashboard.LinesText);

            // 0.0.96: la línea de la red se compone; dice lo mismo que la concatenación de siempre, ciclo a ciclo.
            for (int c = 0; c < 2 * _game.Config.TicksPerSecond; c++)
            {
                if (c == 5) SetAmount(ItemKeys.Fuel, 37.5);
                if (c == 9) SetAmount(ItemKeys.Fuel, 0);
                _game.Step(1);
                dashboard.Refresh(_game);
                Assert.AreEqual(OldPowerText(grid), dashboard.PowerText, "Ciclo " + c);
            }
        }

        /// <summary>La línea de la red del tablero tal como se escribía antes de 0.0.96.</summary>
        private string OldPowerText(PowerGridState grid)
        {
            string state = grid.Tripped ? "APAGÓN · DISYUNTOR ABIERTO"
                : grid.ShedLines > 0 ? "DESLASTRE · " + grid.ShedLines + " LÍNEA(S) DESCONECTADA(S)"
                : grid.Overloaded ? "SOBRECARGA"
                : "DISYUNTOR CERRADO";
            ItemId fuel;
            string fuelText = string.Empty;
            if (_eco.Catalog.TryGet(ItemKeys.Fuel, out fuel))
            {
                double liters = _eco.Base.Get(fuel);
                fuelText = " · GASÓLEO " + liters.ToString("0", CultureInfo.InvariantCulture) + " L"
                    + (grid.FuelPerHour > 1e-9 ? " (" + (liters / grid.FuelPerHour).ToString("0.0", CultureInfo.InvariantCulture) + " H)" : string.Empty);
            }

            return "RED: " + grid.DemandKw.ToString("0", CultureInfo.InvariantCulture) + "/" + PowerSystem.Kw(grid.CapacityKw) + " · " + state + fuelText;
        }
    }
}
