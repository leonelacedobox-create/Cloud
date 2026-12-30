using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Depots;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Repair;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.35: desgaste de la flota y taller del parque móvil.</summary>
    public sealed class RepairTests
    {
        private GameManager _game;
        private RepairState _repair;
        private FleetState _fleet;
        private EconomyState _eco;
        private ConvoyState _convoys;
        private GameCatalog _catalog;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _repair = _game.Context.Services.Get<RepairState>();
            _fleet = _game.Context.Services.Get<FleetState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _convoys = _game.Context.Services.Get<ConvoyState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private void Form()
        {
            _game.Context.Services.Get<UnlockState>().GrantSilently(RouteNetworkState.Unlock);
            Minutes(1);
            Assert.IsTrue(_fleet.Issued);
        }

        private void Minutes(int minutes) => _game.Step((long)minutes * _tps);

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private ItemId Item(string key) => _eco.Catalog.Require(key);

        private double Base(string key) => _eco.Base.Get(Item(key));

        private void SetBase(string key, double amount)
        {
            ItemId item = Item(key);
            if (_eco.Base.Capacity(item) < amount) _eco.Base.SetCapacity(item, amount);
            _eco.Base.SetAmount(item, amount);
        }

        private void Stock()
        {
            SetBase("res.parts", 200);
            SetBase("res.scrap", 2000);
            SetBase("cmp.bearing", 40);
            SetBase("cmp.filter", 40);
        }

        private FleetUnit Unit(string callsign) => _fleet.Find(callsign);

        /// <summary>Desgasta el chasis hasta la condición pedida sin sumar kilómetros de revisión apreciables.</summary>
        private void Wear(FleetUnit u, double condition)
        {
            double km = 100;
            double factor = (u.Condition - condition) / (u.Definition.WearPer100Km * km / 100);
            _fleet.Drive(u, km, factor);
            Assert.AreEqual(condition, u.Condition, 1e-9);
        }

        private void Modifier(string stat, ModifierKind kind, double value) =>
            _game.Context.Modifiers.SetSource("test." + stat, new[] { new StatModifier(stat, kind, value) });

        private LogEntry Latest(string text) => _game.Log.FindLatestContaining(text);

        private static InMemoryCatalogSource ProjectCopy() => new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));

        private static string Rejects(string id, Action<JsonObject> change)
        {
            InMemoryCatalogSource src = ProjectCopy();
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Vehicles));
            JsonArray entries = doc.GetArray("entries");
            for (int i = 0; i < entries.Count; i++)
            {
                var o = (JsonObject)entries[i];
                if (o.GetString("id") == id) change(o);
            }

            src.Set(CatalogDocuments.Vehicles, JsonWriter.Write(doc));
            var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            return string.Join(" | ", ex.Errors);
        }

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void CatalogDefinesRepairServiceAndWorkshopUpgrades()
        {
            VehicleDefinition truck = _catalog.Vehicles.Require("veh.truck6x6");
            Assert.AreEqual(16, truck.RepairHours, 1e-9);
            Assert.AreEqual(3, truck.ServiceHours, 1e-9);
            Assert.AreEqual(1500, truck.ServiceKm, 1e-9);
            Assert.AreEqual(24, truck.RepairCost.AmountOf(Item("res.parts")), 1e-9);
            Assert.AreEqual(250, truck.RepairCost.AmountOf(Item("res.scrap")), 1e-9);
            foreach (VehicleDefinition v in _catalog.Vehicles)
            {
                Assert.Greater(v.RepairHours, 0, v.Id);
                Assert.IsFalse(v.RepairCost.IsEmpty, v.Id);
                Assert.Greater(v.ServiceHours, 0, v.Id);
            }

            UpgradeDefinition bays = _catalog.Upgrades.Require("upg.fleet.repair");
            Assert.AreEqual(2, bays.MaxLevel);
            Assert.IsTrue(bays.EffectsPerLevel.Any(e => e.Stat == StatKeys.FleetRepairBays));
            Assert.IsTrue(_catalog.Upgrades.Require("upg.fleet.tools").EffectsPerLevel.Any(e => e.Stat == StatKeys.FleetRepairSpeed));
            Assert.AreEqual("FOSOS DE REPARACIÓN", StatLabels.NameOf(StatKeys.FleetRepairBays));
            StringAssert.Contains("repairCost", Rejects("veh.truck6x6", o => o.Set("repairCost", new JsonArray())));
            StringAssert.Contains("serviceHours", Rejects("veh.truck6x6", o => o.Set("serviceHours", 0)));
            StringAssert.Contains("repairHours", Rejects("veh.pickup", o => o.Remove("repairHours")));
        }

        // ---------------------------------------------------------------- Desgaste

        [Test]
        public void WornChassisSlowsConsumesMoreAndOverdueServiceRaisesWearAndBreakdowns()
        {
            Form();
            FleetUnit t = Unit("TTE-01");
            Wear(t, 0.5);
            Assert.AreEqual(1 - 0.25 * 0.5, t.SpeedFactor, 1e-12);
            Assert.AreEqual(t.Definition.SpeedKmh * 0.875, t.SpeedKmh, 1e-9);
            Assert.AreEqual(1 + 0.3 * 0.5, t.FuelFactor, 1e-12);
            Assert.AreEqual(t.Fuel / (t.Definition.FuelPer100Km * 1.15) * 100, t.RangeKm, 1e-9, "La autonomía cuenta el consumo del desgaste.");
            Assert.AreEqual(1, t.BreakdownFactor, 1e-12);
            Assert.IsFalse(t.ServiceOverdue);
            _fleet.Drive(t, t.Definition.ServiceKm, 0);
            Assert.IsTrue(t.ServiceOverdue);
            Assert.AreEqual(FleetState.OverdueBreakdownFactor, t.BreakdownFactor, 1e-12);
            double before = t.Condition;
            _fleet.Drive(t, 100, 1);
            Assert.AreEqual(before - t.Definition.WearPer100Km * FleetState.OverdueWearFactor, t.Condition, 1e-12, "Fuera de revisión, desgaste ×1.5.");
            StringAssert.Contains("FUERA DE REVISIÓN: DESGASTE Y AVERÍAS ×1.5", RepairModel.WearText(t));
            StringAssert.Contains("MARCHA −", RepairModel.WearText(t));
            Assert.Less(ConvoyHazards.BreakdownChance(1, RoadClass.Road, 20, 1, 1), ConvoyHazards.BreakdownChance(0.5, RoadClass.Road, 20, 1, 1));
        }

        [Test]
        public void ConvoyMarchesAtTheSpeedOfItsMostWornVehicle()
        {
            Form();
            foreach (FleetUnit u in _fleet.Units) Wear(u, 0.6);
            SetBase("plt.762", 10);
            QuickConvoyCommand cmd = Run(new QuickConvoyCommand("sec.north_bridge", ConvoyKind.Pallets));
            Assert.AreEqual(ConvoyOrderResult.Done, cmd.Result);
            Convoy c = _convoys.Find(cmd.Number);
            double expected = c.Serials.Min(s => _fleet.Unit(s).Definition.SpeedKmh) * (1 - 0.25 * 0.4);
            Assert.AreEqual(expected, c.SpeedKmh, 1e-9);
        }

        // ---------------------------------------------------------------- Taller

        [Test]
        public void RepairRestoresTheChassisMinuteByMinuteAndConsumesMaterialAtTheBay()
        {
            Form();
            Stock();
            FleetUnit t = Unit("TTE-01");
            Wear(t, 0.5);
            SendToWorkshopCommand cmd = Run(new SendToWorkshopCommand(t.Serial));
            Assert.AreEqual(RepairResult.Done, cmd.Result, cmd.Detail);
            Assert.AreEqual(FleetUnitStatus.Workshop, t.Status);
            Assert.IsFalse(t.Ready);
            RepairJob job = _repair.Of(t.Serial);
            Assert.IsTrue(job.Repair);
            Assert.IsFalse(job.Service, "Revisión al día.");
            Assert.AreEqual(Math.Ceiling(0.5 * 16 * 60), job.RepairMinutes, 1e-9);
            Assert.AreEqual(12, job.Cost.AmountOf(Item("res.parts")), 1e-9);
            Assert.AreEqual(125, job.Cost.AmountOf(Item("res.scrap")), 1e-9);
            StringAssert.Contains("TTE-01 ENTRA EN EL TALLER: REPARACIÓN DE CHASIS 50 % → 100 %. MATERIAL: ", Latest("ENTRA EN EL TALLER").Message);
            StringAssert.Contains("8 H DE FOSO", Latest("ENTRA EN EL TALLER").Message);
            Minutes(1);
            Assert.IsTrue(job.Started);
            Assert.AreEqual(188, Base("res.parts"), 1e-9, "Material consumido al pasar al foso.");
            Assert.AreEqual(1875, Base("res.scrap"), 1e-9);
            Minutes(239);
            Assert.AreEqual(0.75, t.Condition, 0.002, "Mitad del trabajo, mitad del daño reparado.");
            Minutes(245);
            Assert.AreEqual(FleetUnitStatus.InBase, t.Status);
            Assert.AreEqual(1, t.Condition, 1e-12);
            Assert.IsNull(_repair.Of(t.Serial));
            Assert.AreEqual(1, _repair.TotalRepairs);
            Assert.AreEqual(0.5, _repair.TotalRestored, 1e-9);
            Assert.AreEqual(12, _repair.Spent(Item("res.parts")), 1e-9);
            Assert.AreEqual(1, _game.Context.Counters.Get(LogisticsCounters.RepairRepairs), 1e-9);
            Assert.AreEqual(0.5, _game.Context.Counters.Get(LogisticsCounters.RepairRestored), 1e-9);
            StringAssert.Contains("TTE-01 SALE DEL TALLER TRAS 8 H", Latest("SALE DEL TALLER").Message);
            StringAssert.Contains("CHASIS 50 % → 100 %. VUELVE AL PARQUE", Latest("SALE DEL TALLER").Message);
        }

        [Test]
        public void ServiceResetsTheIntervalWithBearingsAndFilters()
        {
            Form();
            Stock();
            FleetUnit t = Unit("TTE-01");
            _fleet.Drive(t, 1600, 0);
            Assert.IsTrue(t.ServiceOverdue);
            Assert.AreEqual(RepairResult.Done, Run(new SendToWorkshopCommand(t.Serial)).Result);
            RepairJob job = _repair.Of(t.Serial);
            Assert.IsTrue(job.Service);
            Assert.IsFalse(job.Repair);
            Assert.AreEqual(180, job.ServiceMinutes, 1e-9);
            Assert.AreEqual(4, job.Cost.AmountOf(Item("cmp.bearing")), 1e-9);
            Assert.AreEqual(2, job.Cost.AmountOf(Item("cmp.filter")), 1e-9);
            StringAssert.Contains("REVISIÓN (1600/1500 KM)", Latest("ENTRA EN EL TALLER").Message);
            Minutes(182);
            Assert.AreEqual(FleetUnitStatus.InBase, t.Status);
            Assert.AreEqual(0, t.SinceService, 1e-9);
            Assert.AreEqual(1600, t.ServiceOdometer, 1e-9);
            Assert.IsFalse(t.ServiceOverdue);
            Assert.AreEqual(1, _repair.TotalServices);
            StringAssert.Contains("REVISIÓN A LOS 1600 KM", Latest("SALE DEL TALLER").Message);

            FleetUnit p = Unit("LIG-01");
            Assert.AreEqual(RepairResult.Done, Run(new SendToWorkshopCommand(p.Serial)).Result, "Sin daño, revisión anticipada.");
            StringAssert.Contains("REVISIÓN ANTICIPADA (0/1200 KM)", Latest("LIG-01 ENTRA EN EL TALLER").Message);
        }

        [Test]
        public void BaysQueueMaterialShortageAndPriorityDecideWhoWorks()
        {
            Form();
            FleetUnit a = Unit("LIG-01"), b = Unit("LIG-02"), t = Unit("TTE-01");
            Wear(a, 0.5);
            Wear(b, 0.6);
            Wear(t, 0.7);
            SetBase("res.parts", 0);
            foreach (FleetUnit u in new[] { a, b, t }) Assert.AreEqual(RepairResult.Done, Run(new SendToWorkshopCommand(u.Serial)).Result);
            Minutes(1);
            Assert.AreEqual(0, _repair.Working);
            StringAssert.StartsWith("SIN MATERIAL: FALTAN ", _repair.Of(a.Serial).Hold);
            LogEntry shortage = Latest("LIG-01 EN ESPERA EN EL TALLER POR FALTA DE MATERIAL");
            Assert.AreEqual(Precedence.Priority, shortage.Precedence);
            Minutes(10);
            int notices = 0;
            for (int i = 0; i < _game.Log.Count; i++)
            {
                if (_game.Log[i].Message.Contains("LIG-01 EN ESPERA EN EL TALLER")) notices++;
            }

            Assert.AreEqual(1, notices, "Un solo aviso por trabajo.");

            Stock();
            Minutes(1);
            Assert.AreEqual(1, _repair.Working);
            Assert.IsTrue(_repair.Of(a.Serial).Started);
            Assert.AreEqual("EN COLA, 1.º PARA FOSO", _repair.Of(b.Serial).Hold);
            Assert.AreEqual("EN COLA, 2.º PARA FOSO", _repair.Of(t.Serial).Hold);
            StringAssert.Contains("LIG-01 PASA AL FOSO TRAS 12 MIN DE ESPERA", Latest("PASA AL FOSO").Message);
            Assert.AreEqual(RepairResult.Done, Run(new PrioritizeRepairCommand(t.Serial)).Result);
            Assert.AreEqual(RepairResult.NoChange, Run(new PrioritizeRepairCommand(t.Serial)).Result);
            Assert.AreEqual(1, _repair.QueuePosition(_repair.Of(t.Serial)));

            Modifier(StatKeys.FleetRepairBays, ModifierKind.Add, 1);
            Minutes(1);
            Assert.AreEqual(2, _repair.Bays);
            Assert.IsTrue(_repair.Of(t.Serial).Started, "El trabajo adelantado toma el segundo foso.");
            Assert.IsFalse(_repair.Of(b.Serial).Started);

            double left = _repair.Of(t.Serial).Remaining;
            Modifier(StatKeys.FleetRepairSpeed, ModifierKind.Multiply, 2);
            Minutes(1);
            Assert.AreEqual(2, _repair.Speed, 1e-12);
            Assert.AreEqual(left - 2, _repair.Of(t.Serial).Remaining, 1e-9, "Ritmo doble: dos minutos de trabajo por minuto.");
        }

        [Test]
        public void HoldTextsKeepTheirStringWhileTheWaitIsUnchanged()
        {
            Form();
            FleetUnit a = Unit("LIG-01"), b = Unit("LIG-02"), t = Unit("TTE-01");
            Wear(a, 0.5);
            Wear(b, 0.6);
            Wear(t, 0.7);
            SetBase("res.parts", 0);
            foreach (FleetUnit u in new[] { a, b, t }) Assert.AreEqual(RepairResult.Done, Run(new SendToWorkshopCommand(u.Serial)).Result);
            Minutes(1);
            RepairJob ja = _repair.Of(a.Serial);
            int kept = 0;
            string last = ja.Hold;
            for (int m = 0; m < 6; m++)
            {
                Assert.AreEqual("SIN MATERIAL: FALTAN " + RepairOps.Missing(_eco, ja.Cost), ja.Hold);
                if (ja.Hold == last)
                {
                    Assert.AreSame(last, ja.Hold, "Mientras falta lo mismo, la misma cadena.");
                    kept++;
                }

                last = ja.Hold;
                Minutes(1);
            }

            Stock();
            Minutes(1);
            RepairJob jb = _repair.Of(b.Serial), jt = _repair.Of(t.Serial);
            string qb = jb.Hold, qt = jt.Hold;
            Assert.AreEqual("EN COLA, 1.º PARA FOSO", qb);
            Assert.AreEqual("EN COLA, 2.º PARA FOSO", qt);
            Minutes(5);
            Assert.AreSame(qb, jb.Hold);
            Assert.AreSame(qt, jt.Hold);
            Assert.AreEqual(RepairResult.Done, Run(new PrioritizeRepairCommand(t.Serial)).Result);
            Minutes(1);
            Assert.AreEqual("EN COLA, 1.º PARA FOSO", jt.Hold);
            Assert.AreEqual("EN COLA, 2.º PARA FOSO", jb.Hold);
            Assert.Greater(kept, 0);
        }

        [Test]
        public void NeedsAndCoversDecideAsThePlanWithoutComposingIt()
        {
            Form();
            FleetUnit overdue = Unit("LIG-02");
            _fleet.Drive(overdue, overdue.Definition.ServiceKm + 10, 0);
            Assert.IsTrue(overdue.ServiceOverdue);
            double[] conditions = { 1, 0.999, 0.99, 0.9601, 0.96, 0.951, 0.95, 0.9499, 0.94, 0.7, 0.33, 0.05, 0 };
            double[] levels = { 0, 0.5, 1, 2, 3, 4, 5, 6, 8, 11, 16, 23, 40, 60, 90, 115, 116, 160, 230, 2000 };
            string[] items = { "res.parts", "res.scrap", "cmp.bearing", "cmp.filter" };
            int serviceCovered = 0, serviceShort = 0, chassisCovered = 0, chassisShort = 0;
            foreach (FleetUnit u in new[] { Unit("LIG-01"), overdue, Unit("TTE-01") })
            {
                foreach (double c in conditions)
                {
                    if (c < u.Condition)
                    {
                        // Con la revisión vencida el chasis se gasta más deprisa: se compensa para llegar a la condición pedida.
                        double perKm = u.Definition.WearPer100Km / 100 * (u.ServiceOverdue ? FleetState.OverdueWearFactor : 1);
                        _fleet.Drive(u, 100, (u.Condition - c) / (perKm * 100));
                        Assert.AreEqual(c, u.Condition, 1e-9);
                    }

                    foreach (double level in levels)
                    {
                        for (int k = 0; k < items.Length; k++) SetBase(items[k], k == 1 ? level * 10 : level);
                        foreach (bool auto in new[] { true, false })
                        {
                            foreach (bool withService in new[] { true, false })
                            {
                                RepairOps.Needs(u, auto, withService, out double deficit, out bool repair, out bool service);
                                RepairPlan plan = RepairOps.Plan(u, auto, withService);
                                Assert.AreEqual(plan.Repair, repair);
                                Assert.AreEqual(plan.Service, service);
                                Assert.AreEqual(Math.Max(0, 1 - u.Condition), deficit);
                                Assert.AreEqual(BuildDepotCommand.Missing(_eco, plan.Cost), BuildDepotCommand.AddMissing(new TextComposer(), _eco, plan.Cost).ToString());
                                Assert.AreEqual(RepairOps.Missing(_eco, plan.Cost), RepairOps.AddMissing(new TextComposer(), _eco, plan.Cost).ToString());
                            }
                        }

                        RepairPlan auto2 = RepairOps.Plan(u, true);
                        if (!auto2.Repair && auto2.Service)
                        {
                            bool expected = auto2.Cost.IsEmpty || _eco.Base.CanAfford(auto2.Cost);
                            Assert.AreEqual(expected, RepairOps.Covers(_eco.Base, u.Definition.ServiceCost, false, 1), u.Callsign + " revisión con " + level);
                            if (expected) serviceCovered++;
                            else serviceShort++;
                        }

                        RepairPlan chassis = RepairOps.Plan(u, true, false);
                        if (chassis.Repair)
                        {
                            bool expected = chassis.Cost.IsEmpty || _eco.Base.CanAfford(chassis.Cost);
                            Assert.AreEqual(expected, RepairOps.Covers(_eco.Base, u.Definition.RepairCost, true, Math.Max(0, 1 - u.Condition)), u.Callsign + " chasis " + c + " con " + level);
                            if (expected) chassisCovered++;
                            else chassisShort++;
                        }
                    }
                }
            }

            Assert.Greater(serviceCovered, 0);
            Assert.Greater(serviceShort, 0);
            Assert.Greater(chassisCovered, 0);
            Assert.Greater(chassisShort, 0);
        }

        [Test]
        public void WithdrawKeepsThePartialRepairAndTheQueueLeavesWithoutCost()
        {
            Form();
            Stock();
            FleetUnit a = Unit("LIG-01"), b = Unit("LIG-02");
            Wear(a, 0.4);
            Wear(b, 0.4);
            Run(new SendToWorkshopCommand(a.Serial));
            Run(new SendToWorkshopCommand(b.Serial));
            Minutes(1);
            double parts = Base("res.parts");
            Minutes(90);
            double partial = a.Condition;
            Assert.Greater(partial, 0.4);
            WithdrawFromWorkshopCommand w = Run(new WithdrawFromWorkshopCommand(a.Serial));
            Assert.AreEqual(RepairResult.Done, w.Result);
            Assert.AreEqual(FleetUnitStatus.InBase, a.Status);
            Assert.AreEqual(partial, a.Condition, 1e-9);
            StringAssert.Contains("LIG-01 RETIRADO DEL TALLER CON EL CHASIS AL", Latest("RETIRADO DEL TALLER").Message);
            StringAssert.Contains("EL MATERIAL CONSUMIDO NO SE RECUPERA", Latest("RETIRADO DEL TALLER").Message);
            Assert.AreEqual(parts, Base("res.parts"), 1e-9, "Sin devolución de material.");
            Minutes(1);
            Assert.IsTrue(_repair.Of(b.Serial).Started, "El foso pasa al siguiente.");
            Assert.AreEqual(RepairResult.NotQueued, Run(new WithdrawFromWorkshopCommand(a.Serial)).Result);
            Assert.AreEqual(1, _repair.TotalWithdrawn);
        }

        [Test]
        public void OrdersRefuseWithTheirReason()
        {
            Assert.AreEqual(RepairResult.Locked, Run(new SendToWorkshopCommand(1)).Result);
            Form();
            Assert.AreEqual(RepairResult.Invalid, Run(new SendToWorkshopCommand(999)).Result);
            FleetUnit t = Unit("TTE-01");
            Assert.IsTrue(_fleet.TryAssign(t, "CONVOY 9"));
            SendToWorkshopCommand busy = Run(new SendToWorkshopCommand(t.Serial));
            Assert.AreEqual(RepairResult.NotInBase, busy.Result);
            Assert.AreEqual("TTE-01: LA UNIDAD NO ESTÁ EN EL PARQUE", busy.Detail);
            _fleet.Release(t, false);
            Assert.AreEqual(RepairResult.Done, Run(new SendToWorkshopCommand(t.Serial)).Result);
            Assert.AreEqual(RepairResult.NoChange, Run(new SendToWorkshopCommand(t.Serial)).Result);
            Assert.IsFalse(_fleet.TryAssign(t, "CONVOY 10"), "En el taller no sale.");
            Assert.AreEqual(RepairResult.NotQueued, Run(new PrioritizeRepairCommand(Unit("LIG-01").Serial)).Result);
            Assert.AreEqual(RepairResult.Done, Run(new SetRepairPolicyCommand(RepairPolicy.Below60, true)).Result);
            Assert.AreEqual(RepairResult.NoChange, Run(new SetRepairPolicyCommand(RepairPolicy.Below60, true)).Result);
            StringAssert.Contains("TALLER AUTOMÁTICO: REPARACIÓN CHASIS BAJO EL 60 % · REVISIONES VENCIDAS AUTOMÁTICAS", Latest("TALLER AUTOMÁTICO").Message);
        }

        // ---------------------------------------------------------------- Política automática

        [Test]
        public void AutomaticPolicyCallsWornUnitsButKeepsTheLastReadyOfEachType()
        {
            Form();
            Stock();
            FleetUnit a = Unit("LIG-01"), b = Unit("LIG-02"), t = Unit("TTE-01");
            Wear(a, 0.5);
            Wear(b, 0.55);
            Wear(t, 0.2);
            Assert.IsTrue(t.Unserviceable);
            Run(new SetRepairPolicyCommand(RepairPolicy.Below60, false));
            Minutes(RepairState.AutoEvaluateMinutes + 1);
            Assert.AreEqual(FleetUnitStatus.Workshop, a.Status, "La peor ligera entra.");
            Assert.AreEqual(FleetUnitStatus.InBase, b.Status, "La última ligera lista se queda.");
            Assert.AreEqual(FleetUnitStatus.Workshop, t.Status, "Fuera de servicio entra aunque sea el único camión.");
            Assert.IsTrue(_repair.Of(a.Serial).Auto);
            Assert.AreEqual(2, _repair.AutoJobs);
            StringAssert.Contains("TTE-01 ENTRA EN EL TALLER (AUTOMÁTICO: FUERA DE SERVICIO, CHASIS 20 %)", Latest("TTE-01 ENTRA EN EL TALLER").Message);
            StringAssert.Contains("LIG-01 ENTRA EN EL TALLER (AUTOMÁTICO: CHASIS 50 % BAJO EL 60 %)", Latest("LIG-01 ENTRA EN EL TALLER").Message);

            Run(new WithdrawFromWorkshopCommand(a.Serial));
            Run(new SetRepairPolicyCommand(RepairPolicy.Off, true));
            _fleet.Drive(a, 1300, 0);
            Minutes(RepairState.AutoEvaluateMinutes + 1);
            Assert.AreEqual(FleetUnitStatus.Workshop, a.Status, "Revisión vencida automática con otra ligera lista.");
            Assert.IsTrue(_repair.Of(a.Serial).Service);
            Assert.IsTrue(_repair.Of(a.Serial).Repair, "Entra por revisión y repara el daño de más del 5 %.");
        }

        [Test]
        public void PeriodicReportNamesTheUnitsOutOfServiceAndIsSkippedWithNothingToTell()
        {
            Form();
            Minutes(RepairState.ReportMinutes + 1);
            Assert.IsNull(Latest("PARTE DEL TALLER DEL PARQUE").Message, "Sin trabajos ni unidades paradas no hay parte.");

            Wear(Unit("LIG-01"), 0.2);
            Wear(Unit("TTE-01"), 0.2);
            Minutes(RepairState.ReportMinutes);
            string report = Latest("PARTE DEL TALLER DEL PARQUE").Message;
            StringAssert.Contains(" · FUERA DE SERVICIO: LIG-01, TTE-01 · AUTOMÁTICO: ", report);
            StringAssert.StartsWith("PARTE DEL TALLER DEL PARQUE: 0 REPARACIONES Y 0 REVISIONES EN 12 H · FOSOS 0/", report);
        }

        // ---------------------------------------------------------------- Guardado

        [Test]
        public void SaveAndLoadMidRepairKeepTheJobsAndEvolveIdentically()
        {
            Form();
            Stock();
            FleetUnit a = Unit("LIG-01"), t = Unit("TTE-01");
            Wear(a, 0.5);
            Wear(t, 0.3);
            _fleet.Drive(t, 1600, 0);
            Run(new SendToWorkshopCommand(a.Serial));
            Run(new SendToWorkshopCommand(t.Serial));
            Run(new SetRepairPolicyCommand(RepairPolicy.Below80, true));
            Minutes(60);
            Assert.IsTrue(_repair.Of(a.Serial).Started);

            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                RepairState repair = load.Game.Context.Services.Get<RepairState>();
                FleetState fleet = load.Game.Context.Services.Get<FleetState>();
                Assert.AreEqual(2, repair.Jobs.Count);
                RepairJob copy = repair.Of(t.Serial);
                Assert.AreEqual(_repair.Of(t.Serial).Hold, copy.Hold);
                Assert.IsTrue(copy.Service && copy.Repair);
                Assert.AreEqual(_repair.Of(a.Serial).Elapsed, repair.Of(a.Serial).Elapsed, 1e-9);
                Assert.AreEqual(FleetUnitStatus.Workshop, fleet.Unit(t.Serial).Status);
                Assert.AreEqual(t.ServiceOdometer, fleet.Unit(t.Serial).ServiceOdometer, 1e-9);
                Assert.AreEqual(RepairPolicy.Below80, repair.Policy);
                Assert.IsTrue(repair.Services);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(600);
                load.Game.Step(600L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                Assert.AreEqual(_repair.TotalJobs, repair.TotalJobs);
                Assert.Greater(repair.TotalJobs, 0);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        // ---------------------------------------------------------------- Presentación

        [Test]
        public void ModelShowsJobsUnitsAndDashboardAndSendsFromTheRow()
        {
            var model = new RepairModel();
            model.Refresh(_game);
            Assert.IsFalse(model.Visible);
            Assert.AreEqual(string.Empty, RepairModel.DashboardText(_game));
            Form();
            Stock();
            FleetUnit a = Unit("LIG-01"), t = Unit("TTE-01");
            Wear(a, 0.2);
            Wear(t, 0.5);
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            Assert.AreEqual("TALLER DEL PARQUE: FOSOS 0/1 · EN COLA 0 · CHASIS MEDIO 57 % · 1 DESGASTADA · 1 FUERA DE SERVICIO", model.StatusText);
            Assert.IsTrue(model.Alert);
            Assert.AreEqual("REPARACIÓN AUTOMÁTICA: SOLO POR ORDEN", model.PolicyText);
            Assert.AreEqual("REVISIONES VENCIDAS: POR ORDEN", model.ServicesText);
            Assert.AreEqual("FOSOS 1 · RITMO DE TRABAJO 100 %", model.BaysText);
            Assert.AreEqual("SIN TRABAJOS EN EL TALLER", model.EmptyText);
            Assert.AreEqual(3, model.Units.Count);
            RepairUnitRow worst = model.Units[0];
            Assert.AreEqual(a.Serial, worst.Serial, "Peor chasis primero.");
            Assert.IsTrue(worst.Down);
            StringAssert.StartsWith("LIG-01 · ", worst.Title);
            StringAssert.StartsWith("CHASIS 20 % · REVISIÓN ", worst.WearText);
            StringAssert.StartsWith("REPARACIÓN DE CHASIS 20 % → 100 % · ", worst.EstimateText);
            StringAssert.Contains("DE FOSO · ", worst.EstimateText);
            Assert.IsTrue(worst.CanSend);
            Assert.IsTrue(model.Units[1].Worn);
            Assert.AreEqual("TALLER: 0 EN FOSO · 0 EN COLA · CHASIS MEDIO 57 % · 1 FUERA DE SERVICIO", RepairModel.DashboardText(_game));
            Assert.IsTrue(RepairModel.DashboardAlert(_game));

            SendToWorkshopCommand send = RepairModel.Send(_game, worst);
            Assert.IsNotNull(send);
            _game.Step(1);
            Assert.AreEqual(RepairResult.Done, send.Result);
            RepairModel.Send(_game, model.Units[1]);
            _game.Step(1);
            Minutes(2);
            model.Refresh(_game);
            Assert.AreEqual(2, model.Jobs.Count);
            Assert.AreEqual(1, model.Units.Count);
            RepairJobRow working = model.Jobs[0];
            Assert.IsTrue(working.Working);
            StringAssert.StartsWith("EN FOSO · CHASIS ", working.StateText);
            StringAssert.EndsWith("(CONSUMIDO)", working.CostText);
            Assert.Greater(working.Progress, 0);
            RepairJobRow queued = model.Jobs[1];
            StringAssert.StartsWith("EN COLA, 1.º PARA FOSO · ", queued.StateText);
            Assert.IsFalse(queued.CanPromote, "Ya es el primero de la cola.");
            Assert.IsFalse(RepairModel.DashboardAlert(_game));
            Assert.AreEqual("TALLER: 1 EN FOSO · 1 EN COLA · CHASIS MEDIO 57 %", RepairModel.DashboardText(_game).Substring(0, "TALLER: 1 EN FOSO · 1 EN COLA · CHASIS MEDIO 57 %".Length));

            SetRepairPolicyCommand cycle = RepairModel.CyclePolicy(_game, model);
            _game.Step(1);
            Assert.AreEqual(RepairPolicy.Below40, cycle.Policy);
            SetRepairPolicyCommand toggle = RepairModel.ToggleServices(_game, model);
            _game.Step(1);
            Assert.AreEqual(RepairResult.Done, toggle.Result);
            model.Refresh(_game);
            Assert.AreEqual("REVISIONES VENCIDAS: AUTOMÁTICAS", model.ServicesText);
            StringAssert.EndsWith(" · AUTOMÁTICO", RepairModel.DashboardText(_game));
            WithdrawFromWorkshopCommand withdraw = RepairModel.Withdraw(_game, queued);
            _game.Step(1);
            Assert.AreEqual(RepairResult.Done, withdraw.Result);
        }

        [Test]
        public void ModelKeepsWhatItComposedUntilAChassisWears()
        {
            Form();
            Stock();
            var model = new RepairModel();
            model.Refresh(_game);
            string status = model.StatusText, bays = model.BaysText;
            model.Refresh(_game);
            Assert.AreSame(status, model.StatusText, "Sin ciclo ni orden de por medio, el panel conserva lo que compuso.");
            Assert.AreSame(bays, model.BaysText);

            // El chasis se desgasta sin revisión del parque: el taller lo cuenta.
            Wear(Unit("LIG-01"), 0.2);
            model.Refresh(_game);
            Assert.AreNotEqual(status, model.StatusText);
            StringAssert.Contains("1 FUERA DE SERVICIO", model.StatusText);
        }
    }
}
