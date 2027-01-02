using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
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
        public void TheHoldTextIsOnlyRebuiltWhenThePlaceOrTheShortageChanges()
        {
            // 0.0.90: el motivo de la espera no se recompone cada minuto mientras dice lo mismo.
            Form();
            FleetUnit a = Unit("LIG-01"), b = Unit("LIG-02");
            Wear(a, 0.5);
            Wear(b, 0.6);
            SetBase("res.parts", 0);
            foreach (FleetUnit u in new[] { a, b }) Assert.AreEqual(RepairResult.Done, Run(new SendToWorkshopCommand(u.Serial)).Result);
            Minutes(1);
            RepairJob job = _repair.Of(a.Serial);
            string shortage = job.Hold;
            StringAssert.StartsWith("SIN MATERIAL: FALTAN ", shortage);
            Minutes(5);
            Assert.AreSame(shortage, job.Hold, "la misma falta: la misma cadena");

            // Llega parte del material: el texto dice lo que falta ahora.
            int first = job.Cost[0].Item.Index;
            double need = job.Cost[0].Amount;
            Assert.Greater(need, 1, "la reparación pide más de una unidad del primer material");
            SetBase(_eco.Catalog.KeyOf(job.Cost[0].Item), need - 1);
            Minutes(1);
            Assert.AreNotSame(shortage, job.Hold);
            Assert.AreEqual("SIN MATERIAL: FALTAN " + RepairOps.Missing(_eco, job.Cost), job.Hold);
            Assert.AreEqual(first, job.Cost[0].Item.Index);

            Stock();
            Minutes(1);
            Assert.IsTrue(job.Started);
            Assert.AreEqual(string.Empty, job.Hold);
            RepairJob queued = _repair.Of(b.Serial);
            string place = queued.Hold;
            Assert.AreEqual("EN COLA, 1.º PARA FOSO", place);
            Minutes(3);
            Assert.AreSame(place, queued.Hold, "el mismo puesto: la misma cadena");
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

        private static readonly string[] WorkshopKinds =
        {
            "ENTRA EN EL TALLER (AUTOMÁTICO: FUERA DE SERVICIO", "ENTRA EN EL TALLER (AUTOMÁTICO: CHASIS", "ENTRA EN EL TALLER (AUTOMÁTICO: REVISIÓN",
            "ENTRA EN EL TALLER: REPARACIÓN DE CHASIS", "ENTRA EN EL TALLER: REVISIÓN", "ENTRA EN EL TALLER", "SALE DEL TALLER", "EN ESPERA EN EL TALLER",
            "PASA AL FOSO", "REVISIÓN APLAZADA", "PARTE DEL TALLER",
        };

        private static string WorkshopKind(string m)
        {
            string kind = WorkshopKinds.FirstOrDefault(m.Contains) ?? "OTRO";
            if (kind == "ENTRA EN EL TALLER: REPARACIÓN DE CHASIS" && m.Contains(" Y REVISIÓN")) kind += " Y REVISIÓN";
            if (kind == "SALE DEL TALLER") kind += (m.Contains(": CHASIS") ? " CHASIS" : string.Empty) + (m.Contains("REVISIÓN A LOS") ? " REVISIÓN" : string.Empty);
            if (kind == "PARTE DEL TALLER")
            {
                kind += (m.Contains("+ DE CHASIS") ? " +" : string.Empty) + (m.Contains(" DE CHASIS RECUPERADO") ? " RECUPERADO" : string.Empty)
                    + (m.Contains("FUERA DE SERVICIO:") ? " PARADAS" : string.Empty) + (m.Contains("FUERA DE REVISIÓN") ? " VENCIDAS" : string.Empty)
                    + (m.Contains("DETENIDOS") ? " DETENIDOS" : string.Empty);
            }

            return kind;
        }

        /// <summary>
        /// 0.0.96: los partes del taller del parque dicen palabra por palabra lo que decía su concatenación: una reparación y
        /// una revisión pedidas a mano, la segunda en cola hasta que queda el foso libre; una reparación sin repuestos, en
        /// espera hasta que llegan; una reparación con revisión sin rodamientos ni filtros, que aplaza la revisión; dos
        /// unidades paradas y tres con la revisión vencida en el parte, y la política automática con una unidad fuera de
        /// servicio, otra bajo el umbral y otra con la revisión vencida, y dos reparaciones a la vez en dos fosos, que recuperan
        /// más de un chasis entero en el parte, y una unidad con la revisión vencida que entra sola con el chasis al 80 % y
        /// lo repara de paso, y un parte con una unidad fuera de servicio en el parque y otra en el taller sin repuestos, que
        /// no cuenta; los tres primeros de cada clase y cuántos hay.
        /// </summary>
        [Test]
        public void TheWorkshopsReportsSayWordForWordWhatTheirConcatenationSaid()
        {
            var sink = new ListLogSink();
            _game.Log.AddSink(sink);
            var said = new List<string>();
            var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
            int seen = 0;
            void Go(int minutes)
            {
                Minutes(minutes);
                for (; seen < sink.Entries.Count; seen++)
                {
                    LogEntry e = sink.Entries[seen];
                    if (e.Origin != RepairState.Callsign) continue;
                    string kind = WorkshopKind(e.Message);
                    counts.TryGetValue(kind, out int n);
                    counts[kind] = n + 1;
                    if (n < 3) said.Add(e.Precedence + " · " + e.Message);
                }
            }

            Form();
            Stock();
            FleetUnit a = Unit("LIG-01"), b = Unit("LIG-02"), t = Unit("TTE-01");
            Wear(a, 0.5);
            _fleet.Drive(b, 1250, 0);
            Run(new SendToWorkshopCommand(a.Serial));
            Run(new SendToWorkshopCommand(b.Serial));
            Go(RepairState.ReportMinutes * 2);
            SetBase("res.parts", 0);
            Wear(t, 0.45);
            Run(new SendToWorkshopCommand(t.Serial));
            Go(RepairState.ReportMinutes);
            Stock();
            Go(RepairState.ReportMinutes * 2);
            Wear(t, 0.6);
            _fleet.Drive(t, 1600, 0);
            SetBase("cmp.bearing", 0);
            SetBase("cmp.filter", 0);
            Run(new SendToWorkshopCommand(t.Serial));
            Go(RepairState.ReportMinutes * 2);
            Stock();
            Run(new SendToWorkshopCommand(t.Serial));
            Go(RepairState.ReportMinutes);
            Wear(a, 0.2);
            Wear(t, 0.15);
            Wear(b, 0.5);
            _fleet.Drive(a, 1300, 0);
            _fleet.Drive(b, 1300, 0);
            _fleet.Drive(t, 1600, 0);
            Go(RepairState.ReportMinutes);
            Run(new SetRepairPolicyCommand(RepairPolicy.Below60, true));
            Go(RepairState.ReportMinutes * 3);
            Wear(a, 0.55);
            _fleet.Drive(b, 1300, 0);
            Run(new SetRepairPolicyCommand(RepairPolicy.Off, true));
            Go(RepairState.ReportMinutes * 3);
            Modifier(StatKeys.FleetRepairBays, ModifierKind.Add, 1);
            Wear(a, 0.3);
            Wear(b, 0.3);
            Run(new SendToWorkshopCommand(a.Serial));
            Run(new SendToWorkshopCommand(b.Serial));
            Go(RepairState.ReportMinutes * 2);
            Wear(b, 0.8);
            _fleet.Drive(b, 1300, 0);
            Go(RepairState.ReportMinutes);
            SetBase("res.parts", 0);
            Wear(a, 0.2);
            Wear(t, 0.15);
            Run(new SendToWorkshopCommand(a.Serial));
            Go(RepairState.ReportMinutes);
            CollectionAssert.AreEqual(new[]
            {
                "Routine · LIG-01 ENTRA EN EL TALLER: REPARACIÓN DE CHASIS 50 % → 100 %. MATERIAL: 25 KG CHATARRA, 3 U REPUESTOS · 3 H DE FOSO.",
                "Routine · LIG-02 ENTRA EN EL TALLER: REVISIÓN (1250/1200 KM). MATERIAL: 1 U REPUESTOS, 2 U RODAMIENTOS, 1 U KITS DE FILTROS · 1 H 30 MIN DE "
                    + "FOSO.",
                "Routine · LIG-01 PASA AL FOSO TRAS 1 MIN DE ESPERA. MATERIAL CONSUMIDO: 25 KG CHATARRA, 3 U REPUESTOS.",
                "Routine · LIG-01 SALE DEL TALLER TRAS 3 H 1 MIN: CHASIS 50 % → 100 %. VUELVE AL PARQUE.",
                "Routine · LIG-02 PASA AL FOSO TRAS 3 H 1 MIN DE ESPERA. MATERIAL CONSUMIDO: 1 U REPUESTOS, 2 U RODAMIENTOS, 1 U KITS DE FILTROS.",
                "Routine · LIG-02 SALE DEL TALLER TRAS 4 H 31 MIN: REVISIÓN A LOS 1250 KM. VUELVE AL PARQUE.",
                "Routine · PARTE DEL TALLER DEL PARQUE: 1 REPARACIÓN Y 1 REVISIÓN EN 12 H (50 % DE CHASIS RECUPERADO) · FOSOS 0/1 · EN COLA 0 · CHASIS MEDIO "
                    + "DEL PARQUE 100 % · AUTOMÁTICO: SOLO POR ORDEN.",
                "Routine · TTE-01 ENTRA EN EL TALLER: REPARACIÓN DE CHASIS 45 % → 100 %. MATERIAL: 138 KG CHATARRA, 14 U REPUESTOS · 8 H 48 MIN DE FOSO.",
                "Priority · TTE-01 EN ESPERA EN EL TALLER POR FALTA DE MATERIAL: FALTAN 14 REPUESTOS. LOS FOSOS PASAN AL SIGUIENTE TRABAJO.",
                "Priority · PARTE DEL TALLER DEL PARQUE: 0 REPARACIONES Y 0 REVISIONES EN 12 H · FOSOS 0/1 · EN COLA 1 · CHASIS MEDIO DEL PARQUE 82 % · "
                    + "TRABAJOS DETENIDOS POR FALTA DE MATERIAL · AUTOMÁTICO: SOLO POR ORDEN.",
                "Routine · TTE-01 PASA AL FOSO TRAS 12 H 1 MIN DE ESPERA. MATERIAL CONSUMIDO: 138 KG CHATARRA, 14 U REPUESTOS.",
                "Routine · TTE-01 SALE DEL TALLER TRAS 20 H 49 MIN: CHASIS 45 % → 100 %. VUELVE AL PARQUE.",
                "Routine · PARTE DEL TALLER DEL PARQUE: 1 REPARACIÓN Y 0 REVISIONES EN 12 H (55 % DE CHASIS RECUPERADO) · FOSOS 0/1 · EN COLA 0 · CHASIS "
                    + "MEDIO DEL PARQUE 100 % · AUTOMÁTICO: SOLO POR ORDEN.",
                "Routine · TTE-01 ENTRA EN EL TALLER: REPARACIÓN DE CHASIS 60 % → 100 % Y REVISIÓN (1800/1500 KM). MATERIAL: 100 KG CHATARRA, 13 U "
                    + "REPUESTOS, 4 U RODAMIENTOS, 2 U KITS DE FILTROS · 9 H 24 MIN DE FOSO.",
                "Routine · TTE-01: REVISIÓN APLAZADA POR FALTA DE MATERIAL (FALTAN 4 RODAMIENTOS, 2 KITS DE FILTROS). EL FOSO HACE SOLO LA REPARACIÓN DE "
                    + "CHASIS.",
                "Routine · TTE-01 SALE DEL TALLER TRAS 6 H 25 MIN: CHASIS 60 % → 100 %. VUELVE AL PARQUE.",
                "Routine · PARTE DEL TALLER DEL PARQUE: 1 REPARACIÓN Y 0 REVISIONES EN 12 H (40 % DE CHASIS RECUPERADO) · FOSOS 0/1 · EN COLA 0 · CHASIS "
                    + "MEDIO DEL PARQUE 100 % · 1 UNIDAD FUERA DE REVISIÓN · AUTOMÁTICO: SOLO POR ORDEN.",
                "Routine · PARTE DEL TALLER DEL PARQUE: 0 REPARACIONES Y 0 REVISIONES EN 12 H · FOSOS 0/1 · EN COLA 0 · CHASIS MEDIO DEL PARQUE 100 % · 1 "
                    + "UNIDAD FUERA DE REVISIÓN · AUTOMÁTICO: SOLO POR ORDEN.",
                "Routine · TTE-01 ENTRA EN EL TALLER: REVISIÓN (1800/1500 KM). MATERIAL: 3 U REPUESTOS, 4 U RODAMIENTOS, 2 U KITS DE FILTROS · 3 H DE FOSO.",
                "Routine · TTE-01 SALE DEL TALLER TRAS 3 H 1 MIN: REVISIÓN A LOS 1800 KM. VUELVE AL PARQUE.",
                "Routine · PARTE DEL TALLER DEL PARQUE: 0 REPARACIONES Y 1 REVISIÓN EN 12 H · FOSOS 0/1 · EN COLA 0 · CHASIS MEDIO DEL PARQUE 100 % · "
                    + "AUTOMÁTICO: SOLO POR ORDEN.",
                "Priority · PARTE DEL TALLER DEL PARQUE: 0 REPARACIONES Y 0 REVISIONES EN 12 H · FOSOS 0/1 · EN COLA 0 · CHASIS MEDIO DEL PARQUE 28 % · 3 "
                    + "UNIDADES FUERA DE REVISIÓN · FUERA DE SERVICIO: LIG-01, TTE-01 · AUTOMÁTICO: SOLO POR ORDEN.",
                "Routine · TALLER AUTOMÁTICO: REPARACIÓN CHASIS BAJO EL 60 % · REVISIONES VENCIDAS AUTOMÁTICAS. NO RETIRA LA ÚLTIMA UNIDAD LISTA DE CADA "
                    + "TIPO MIENTRAS SIGA EN SERVICIO.",
                "Routine · TTE-01 ENTRA EN EL TALLER (AUTOMÁTICO: FUERA DE SERVICIO, CHASIS 15 %): REPARACIÓN DE CHASIS 15 % → 100 % Y REVISIÓN (1700/1500 "
                    + "KM). MATERIAL: 213 KG CHATARRA, 24 U REPUESTOS, 4 U RODAMIENTOS, 2 U KITS DE FILTROS · 16 H 51 MIN DE FOSO.",
                "Routine · LIG-01 ENTRA EN EL TALLER (AUTOMÁTICO: FUERA DE SERVICIO, CHASIS 20 %): REPARACIÓN DE CHASIS 20 % → 100 % Y REVISIÓN (1500/1200 "
                    + "KM). MATERIAL: 40 KG CHATARRA, 6 U REPUESTOS, 2 U RODAMIENTOS, 1 U KITS DE FILTROS · 6 H 24 MIN DE FOSO.",
                "Routine · PARTE DEL TALLER DEL PARQUE: 0 REPARACIONES Y 0 REVISIONES EN 12 H (73 % DE CHASIS RECUPERADO) · FOSOS 1/1 · EN COLA 1 · CHASIS "
                    + "MEDIO DEL PARQUE 53 % · 1 UNIDAD FUERA DE REVISIÓN · AUTOMÁTICO: CHASIS BAJO EL 60 %, REVISIONES.",
                "Routine · TTE-01 SALE DEL TALLER TRAS 16 H 55 MIN: CHASIS 15 % → 100 %, REVISIÓN A LOS 1700 KM. VUELVE AL PARQUE.",
                "Routine · LIG-01 SALE DEL TALLER TRAS 23 H 25 MIN: CHASIS 20 % → 100 %, REVISIÓN A LOS 1500 KM. VUELVE AL PARQUE.",
                "Routine · LIG-02 ENTRA EN EL TALLER (AUTOMÁTICO: CHASIS 50 % BAJO EL 60 %): REPARACIÓN DE CHASIS 50 % → 100 % Y REVISIÓN (1400/1200 KM). "
                    + "MATERIAL: 25 KG CHATARRA, 4 U REPUESTOS, 2 U RODAMIENTOS, 1 U KITS DE FILTROS · 4 H 39 MIN DE FOSO.",
                "Routine · PARTE DEL TALLER DEL PARQUE: 2 REPARACIONES Y 2 REVISIONES EN 12 H (100 % DE CHASIS RECUPERADO) · FOSOS 1/1 · EN COLA 0 · CHASIS "
                    + "MEDIO DEL PARQUE 86 % · AUTOMÁTICO: CHASIS BAJO EL 60 %, REVISIONES.",
                "Routine · LIG-02 SALE DEL TALLER TRAS 4 H 36 MIN: CHASIS 50 % → 100 %, REVISIÓN A LOS 1400 KM. VUELVE AL PARQUE.",
                "Routine · TALLER AUTOMÁTICO: REPARACIÓN SOLO POR ORDEN · REVISIONES VENCIDAS AUTOMÁTICAS. NO RETIRA LA ÚLTIMA UNIDAD LISTA DE CADA TIPO "
                    + "MIENTRAS SIGA EN SERVICIO.",
                "Routine · LIG-02 ENTRA EN EL TALLER (AUTOMÁTICO: REVISIÓN VENCIDA): REVISIÓN (1300/1200 KM). MATERIAL: 1 U REPUESTOS, 2 U RODAMIENTOS, 1 U "
                    + "KITS DE FILTROS · 1 H 33 MIN DE FOSO.",
                "Routine · LIG-02 SALE DEL TALLER TRAS 1 H 33 MIN: REVISIÓN A LOS 1300 KM. VUELVE AL PARQUE.",
                "Routine · PARTE DEL TALLER DEL PARQUE: 0 REPARACIONES Y 1 REVISIÓN EN 12 H · FOSOS 0/1 · EN COLA 0 · CHASIS MEDIO DEL PARQUE 85 % · "
                    + "AUTOMÁTICO: SOLO POR ORDEN, REVISIONES.",
                "Routine · LIG-01 ENTRA EN EL TALLER: REPARACIÓN DE CHASIS 30 % → 100 %. MATERIAL: 35 KG CHATARRA, 5 U REPUESTOS · 4 H 16 MIN DE FOSO.",
                "Routine · PARTE DEL TALLER DEL PARQUE: 2 REPARACIONES Y 0 REVISIONES EN 12 H (100 %+ DE CHASIS RECUPERADO) · FOSOS 0/2 · EN COLA 0 · CHASIS "
                    + "MEDIO DEL PARQUE 100 % · AUTOMÁTICO: SOLO POR ORDEN, REVISIONES.",
                "Routine · LIG-02 ENTRA EN EL TALLER (AUTOMÁTICO: REVISIÓN VENCIDA): REPARACIÓN DE CHASIS 80 % → 100 % Y REVISIÓN (1500/1200 KM). MATERIAL: "
                    + "10 KG CHATARRA, 3 U REPUESTOS, 2 U RODAMIENTOS, 1 U KITS DE FILTROS · 2 H 42 MIN DE FOSO.",
                "Priority · LIG-01 EN ESPERA EN EL TALLER POR FALTA DE MATERIAL: FALTAN 5 REPUESTOS. LOS FOSOS PASAN AL SIGUIENTE TRABAJO.",
                "Priority · PARTE DEL TALLER DEL PARQUE: 0 REPARACIONES Y 0 REVISIONES EN 12 H · FOSOS 0/2 · EN COLA 1 · CHASIS MEDIO DEL PARQUE 45 % · "
                    + "FUERA DE SERVICIO: TTE-01 · TRABAJOS DETENIDOS POR FALTA DE MATERIAL · AUTOMÁTICO: SOLO POR ORDEN, REVISIONES.",
            }, said);
            Assert.AreEqual("EN ESPERA EN EL TALLER=2 ENTRA EN EL TALLER (AUTOMÁTICO: CHASIS=1 ENTRA EN EL TALLER (AUTOMÁTICO: FUERA DE SERVICIO=2 ENTRA EN "
                + "EL TALLER (AUTOMÁTICO: REVISIÓN=2 ENTRA EN EL TALLER: REPARACIÓN DE CHASIS=5 ENTRA EN EL TALLER: REPARACIÓN DE CHASIS Y REVISIÓN=1 ENTRA "
                + "EN EL TALLER: REVISIÓN=2 OTRO=2 PARTE DEL TALLER=2 PARTE DEL TALLER + RECUPERADO=1 PARTE DEL TALLER DETENIDOS=1 PARTE DEL TALLER PARADAS "
                + "DETENIDOS=1 PARTE DEL TALLER PARADAS VENCIDAS=1 PARTE DEL TALLER RECUPERADO=5 PARTE DEL TALLER RECUPERADO VENCIDAS=2 PARTE DEL TALLER "
                + "VENCIDAS=1 PASA AL FOSO=8 REVISIÓN APLAZADA=1 SALE DEL TALLER CHASIS=5 SALE DEL TALLER CHASIS REVISIÓN=4 SALE DEL TALLER REVISIÓN=3", string.Join(" ", counts.Select(c => c.Key + "=" + c.Value)));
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

        [Test]
        public void ThePanelWritesAsBeforeAndKeepsWhatItSays()
        {
            var check = new RepairPanelCheck();
            void Check(string where) => check.Check(_game, where);
            void Watch(int minutes, string where, Func<bool> until = null)
            {
                for (int i = 0; i < minutes; i++)
                {
                    if (until != null && until()) return;
                    Minutes(1);
                    Check(where + " +" + (i + 1) + " MIN");
                }

                if (until != null) Assert.IsTrue(until(), where);
            }

            Check("sin parque");
            Form();
            Check("parque constituido");
            Stock();
            FleetUnit a = Unit("LIG-01"), b = Unit("LIG-02"), t = Unit("TTE-01");
            Wear(a, 0.2);
            Check("fuera de servicio");
            Wear(b, 0.99);
            Check("desgaste mínimo");
            StringAssert.DoesNotContain(" · CONSUMO +", check.Model.Units.First(r => r.Serial == b.Serial).WearText, "Un 0,3 % más de consumo no se escribe.");
            Wear(b, 0.9);
            Check("desgaste leve");
            RepairUnitRow light = check.Model.Units.First(r => r.Serial == b.Serial);
            StringAssert.Contains(" · MARCHA −", light.WearText, "Un 2,5 % menos de marcha ya se escribe.");
            StringAssert.Contains(" · CONSUMO +", light.WearText);
            Wear(b, 0.55);
            Wear(t, 0.5);
            Check("dos desgastadas");
            _fleet.Drive(b, 1300, 0);
            Assert.IsTrue(b.ServiceOverdue);
            Check("fuera de revisión");
            SetBase("res.parts", 0);
            Check("sin repuestos para la estimación");
            Stock();
            Assert.IsTrue(_fleet.TryAssign(t, "CONVOY 9"));
            Check("en servicio");
            _fleet.Release(t, false);
            Check("de vuelta");

            // Tres al taller sin repuestos, luego en el foso y la cola, un adelanto, dos fosos y ritmo cuádruple.
            SetBase("res.parts", 0);
            foreach (FleetUnit u in new[] { a, b, t })
            {
                Assert.AreEqual(RepairResult.Done, Run(new SendToWorkshopCommand(u.Serial)).Result);
                Check("al taller " + u.Callsign);
            }

            Watch(3, "sin material");
            Stock();
            Watch(5, "en el foso");
            Assert.AreEqual(RepairResult.Done, Run(new PrioritizeRepairCommand(t.Serial)).Result);
            Check("adelantado");
            Modifier(StatKeys.FleetRepairBays, ModifierKind.Add, 1);
            Modifier(StatKeys.FleetRepairSpeed, ModifierKind.Multiply, 4);
            Watch(1, "dos fosos");
            Watch(24 * 60, "trabajos", () => _repair.Jobs.Count == 0);

            // Revisión vencida sin daño que reparar.
            _fleet.Drive(t, 1600, 0);
            Assert.IsTrue(t.ServiceOverdue);
            Check("revisión vencida sin daño");

            // Revisión anticipada de un chasis entero y una retirada.
            Assert.AreEqual(RepairResult.Done, Run(new SendToWorkshopCommand(a.Serial)).Result);
            Watch(24 * 60, "revisión anticipada", () => _repair.Jobs.Count == 0);
            Wear(b, 0.7);
            Assert.AreEqual(RepairResult.Done, Run(new SendToWorkshopCommand(b.Serial)).Result);
            Watch(3, "antes de retirar");
            Assert.AreEqual(RepairResult.Done, Run(new WithdrawFromWorkshopCommand(b.Serial)).Result);
            Check("retirada");

            // Las políticas automáticas: dos entradas automáticas.
            foreach (RepairPolicy policy in new[] { RepairPolicy.Below60, RepairPolicy.Below80, RepairPolicy.Off, RepairPolicy.Below40 })
            {
                Assert.AreEqual(RepairResult.Done, Run(new SetRepairPolicyCommand(policy, policy == RepairPolicy.Off)).Result);
                Check("política " + policy);
            }

            Wear(a, 0.3);
            Watch(RepairState.AutoEvaluateMinutes + 2, "entrada automática", () => _repair.AutoJobs == 1);
            Wear(b, 0.2);
            Watch(RepairState.AutoEvaluateMinutes + 2, "segunda entrada automática", () => _repair.AutoJobs == 2);
            Watch(24 * 60, "trabajos automáticos", () => _repair.Jobs.Count == 0);

            var required = new[]
            {
                "oculto", "política SOLO POR ORDEN", "política CHASIS BAJO EL 40 %", "política CHASIS BAJO EL 60 %", "política CHASIS BAJO EL 80 %",
                "revisiones automáticas", "revisiones por orden", "un foso", "fosos 2", "ritmo 100", "ritmo otro",
                "una desgastada", "desgastadas 2", "fuera de revisión", "fuera de servicio", "falta material", "sin trabajos en el taller",
                "en foso reparando", "en foso revisando", "en cola", "en espera sin material", "consumido", "automático",
                "reparación", "revisión", "reparación y revisión", "revisión anticipada",
                "estimación sin faltas", "estimación con faltas", "no disponible LA UNIDAD NO ESTÁ EN EL PARQUE",
                "marcha", "consumo", "desgaste vencido",
                "sin trabajos terminados", "un trabajo", "trabajos 2", "una reparación", "reparaciones 2", "una revisión", "revisiones 2",
                "una entrada automática", "entradas automáticas 2", "material consumido", "material con unidad", "retiradas",
            };
            CollectionAssert.IsSubsetOf(required, check.Seen, string.Join(", ", check.Seen.OrderBy(x => x)));
            Assert.Greater(check.Checks, 250);
            Assert.Greater(check.Kept, 3 * check.Changed, "Lo que dice lo mismo se conserva: " + check.Kept + " conservados, " + check.Changed + " cambiados.");
        }

        [Test]
        public void ThePanelRecomposesWithoutAllocatingWhenWhatItSaysHoldsStill()
        {
            Form();
            Stock();
            FleetUnit a = Unit("LIG-01"), b = Unit("LIG-02"), t = Unit("TTE-01");
            Wear(a, 0.2);
            Wear(t, 0.65); // Lejos de la revisión vencida de LIG-02 y del umbral de desgaste: las filas no cambian.
            _fleet.Drive(b, 1300, 0);
            Assert.AreEqual(RepairResult.Done, Run(new SendToWorkshopCommand(a.Serial)).Result);
            Minutes(3);
            Assert.IsTrue(_repair.Of(a.Serial).Started);
            Assert.IsTrue(_fleet.TryAssign(t, "CONVOY 9"));
            SetBase("res.parts", 0);
            var check = new RepairPanelCheck();
            check.Check(_game, "antes");
            RepairModel model = check.Model;
            StringAssert.Contains(" · FALTAN ", model.Units[0].EstimateText + model.Units[1].EstimateText);
            RouteNetworkState network = _game.Context.Services.Get<RouteNetworkState>();
            RouteEdgeState edge = network.Edges[0];
            Dictionary<string, string> before = PanelTexts.Of(model);
            int compositions = model.Compositions;
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
            {
                // Una actividad enemiga ínfima: el panel recompone y escribe lo mismo. Y el chasis del vehículo en servicio
                // cambia un pelo: fuera del parque su plan no cuenta, así que no se calcula de nuevo.
                network.RaiseActivity(edge, 1e-12);
                _fleet.Drive(t, 1e-6, 1);
                model.Refresh(_game);
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Assert.AreEqual(compositions + 200, model.Compositions, "Recompone en cada refresco.");
            Dictionary<string, string> now = PanelTexts.Of(model);
            foreach (KeyValuePair<string, string> text in before) Assert.AreSame(text.Value, now[text.Key], text.Key);
            Assert.Less(bytes, 64, "Sin reservas al recomponer lo que dice lo mismo: " + bytes + " B en 200 recomposiciones.");
            StringAssert.StartsWith("AL TALLER NO DISPONIBLE: ", model.Units.First(r => r.Serial == t.Serial).EstimateText);
            check.Check(_game, "después");
        }

        /// <summary>
        /// Los textos compuestos del taller (0.0.96) dicen lo mismo que los de cadena, también detrás de otro texto: el
        /// trabajo en todas sus combinaciones (sin trabajo, sin vehículo, revisión vencida o anticipada), la revisión, los
        /// kilómetros y el material (sin material, nulo o con artículos); y rechazan un búfer nulo.
        /// </summary>
        [Test]
        public void TheComposedWorkshopTextsSayWhatTheStringsSay()
        {
            Form();
            FleetUnit a = Unit("LIG-01"), b = Unit("LIG-02");
            Wear(a, 0.37);
            _fleet.Drive(b, 1300, 0);
            Assert.IsTrue(b.ServiceOverdue);
            Assert.IsFalse(a.ServiceOverdue);
            var t = new TextComposer(8);
            int compared = 0;
            void Same(string old, TextComposer now, string where)
            {
                Assert.AreEqual("› " + old, now.ToString(), where);
                compared++;
            }

            foreach (FleetUnit u in new[] { a, b, null })
            {
                foreach (bool repair in new[] { false, true })
                {
                    foreach (bool service in new[] { false, true })
                    {
                        foreach (double from in new[] { 0, 0.004, 0.37, 0.995, 1 })
                        {
                            string at = (u != null ? u.Callsign : "sin vehículo") + " " + repair + " " + service + " " + from;
                            Same(RepairOps.WorkText(repair, service, from, u), RepairOps.AddWorkText(t.Begin().Add("› "), repair, service, from, u), at);
                        }
                    }
                }

                Same(RepairOps.ServiceText(u), RepairOps.AddServiceText(t.Begin().Add("› "), u), u != null ? u.Callsign : "sin vehículo");
            }

            Assert.AreEqual("› SIN TRABAJO", RepairOps.AddWorkText(t.Begin().Add("› "), false, false, 1, a).ToString());
            foreach (double km in new[] { -3, 0, 0.49, 0.5, 1.5, 2.5, 1199.5, 1e6 + 0.5 })
            {
                Same(RepairOps.Km(km), RepairOps.AddKm(t.Begin().Add("› "), km), km.ToString("R", CultureInfo.InvariantCulture));
            }

            foreach (ItemBundle cost in new[] { null, ItemBundle.Empty, a.Definition.RepairCost, b.Definition.ServiceCost, RepairOps.Plan(a, false).Cost })
            {
                Same(RepairOps.CostText(_eco, cost), RepairOps.AddCostText(t.Begin().Add("› "), _eco, cost), cost == null ? "nulo" : cost.Count + " artículos");
            }

            Assert.Throws<ArgumentNullException>(() => RepairOps.AddWorkText(null, true, true, 0.5, a));
            Assert.Throws<ArgumentNullException>(() => RepairOps.AddServiceText(null, a));
            Assert.Throws<ArgumentNullException>(() => RepairOps.AddCostText(null, _eco, ItemBundle.Empty));
            Assert.AreEqual(76, compared);
        }

        /// <summary>
        /// Un tipo sin revisión periódica (un catálogo con el camión sin ella) y trabajos restaurados sin material (el suyo
        /// salió del catálogo) se escriben como antes (0.0.96): «SIN REVISIÓN OBLIGATORIA», la reparación sola en la
        /// estimación y en el trabajo, y «MATERIAL: SIN MATERIAL».
        /// </summary>
        [Test]
        public void AVehicleWithoutServiceAndAJobWithoutMaterialWriteAsBefore()
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Vehicles));
            JsonArray entries = doc.GetArray("entries");
            for (int i = 0; i < entries.Count; i++)
            {
                var o = (JsonObject)entries[i];
                if (o.GetString("id") != "veh.truck6x6") continue;
                o.Remove("serviceKm");
                o.Remove("serviceHours");
                o.Remove("serviceCost");
            }

            src.Set(CatalogDocuments.Vehicles, JsonWriter.Write(doc));
            _game.Dispose();
            _game = GameComposition.CreateGame(TestGames.Config(), null, GameCatalog.Load(src));
            _game.Start();
            _repair = _game.Context.Services.Get<RepairState>();
            _fleet = _game.Context.Services.Get<FleetState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            Form();
            Stock();
            FleetUnit t = Unit("TTE-01"), b = Unit("LIG-02");
            Assert.IsFalse(t.Definition.NeedsService);
            Wear(t, 0.5);
            Wear(b, 0.5);
            var check = new RepairPanelCheck();
            check.Check(_game, "sin revisión obligatoria");
            StringAssert.Contains(" · REVISIÓN SIN REVISIÓN OBLIGATORIA", check.Model.Units.First(r => r.Serial == t.Serial).WearText);
            Assert.AreEqual(RepairResult.Done, Run(new SendToWorkshopCommand(t.Serial)).Result);
            Assert.AreEqual(RepairResult.Done, Run(new SendToWorkshopCommand(b.Serial)).Result);
            Minutes(1);
            check.Check(_game, "en el taller");
            JsonObject state = _repair.CaptureState();
            JsonArray list = state.GetArray("list");
            Assert.AreEqual(2, list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                JsonArray cost = ((JsonObject)list[i]).GetArray("cost");
                for (int k = 0; k < cost.Count; k++) ((JsonObject)cost[k]).Set("item", "res.retirado");
            }

            var restore = new RestoreContext(_game.Context);
            _repair.RestoreState(state, restore);
            _repair.OnRestoreCompleted(restore);
            Assert.AreEqual(2, _repair.Jobs.Count);
            check.Check(_game, "trabajos sin material");
            StringAssert.StartsWith("MATERIAL: SIN MATERIAL", check.Model.Jobs[0].CostText);
        }

        /// <summary>
        /// El plan que guarda el panel (0.0.96) es el del tipo del vehículo: en otra partida con el mismo indicativo para un
        /// vehículo de otro tipo, con el mismo chasis y sin la revisión vencida, el panel escribe la estimación del nuevo.
        /// </summary>
        [Test]
        public void ThePanelDoesNotKeepThePlanOfAnotherVehicleWithTheSameSerial()
        {
            Form();
            Stock();
            FleetUnit a = Unit("LIG-01"), t = Unit("TTE-01");
            Wear(a, 0.5);
            var check = new RepairPanelCheck();
            check.Check(_game, "antes");
            JsonObject state = _fleet.CaptureState();
            JsonArray units = state.GetArray("units");
            for (int i = 0; i < units.Count; i++)
            {
                var o = (JsonObject)units[i];
                if (o.GetInt("serial") == a.Serial) o.Set("type", t.Definition.Id);
            }

            _fleet.RestoreState(state, new RestoreContext(_game.Context));
            FleetUnit swapped = _fleet.Units.First(u => u.Serial == a.Serial);
            Assert.AreSame(t.Definition, swapped.Definition);
            Assert.AreEqual(0.5, swapped.Condition, 1e-12);
            Assert.IsFalse(swapped.ServiceOverdue);
            check.Forget(); // Como al cargar la partida: los vehículos restaurados son otros.
            check.Check(_game, "otro tipo con el mismo indicativo");
        }
    }

    /// <summary>
    /// 0.0.96: refresca un panel del taller y lo compara con uno recién creado y con lo que escribía antes de componer en
    /// el búfer; lo que dice lo mismo que en el refresco anterior tiene que ser la misma cadena.
    /// </summary>
    internal sealed class RepairPanelCheck
    {
        private Dictionary<string, string> _last;
        public int Checks;
        public int Kept;

        /// <summary>Olvida el último refresco: lo siguiente no tiene por qué conservar sus cadenas.</summary>
        public void Forget() => _last = null;
        public int Changed;
        public readonly HashSet<string> Seen = new HashSet<string>();

        public RepairModel Model { get; } = new RepairModel();

        private string Tag(string tag, string text)
        {
            Seen.Add(tag);
            return text;
        }

        public void Check(GameManager game, string where)
        {
            Model.Refresh(game);
            var fresh = new RepairModel();
            fresh.Refresh(game);
            Assert.AreEqual(fresh.Visible, Model.Visible, where);
            if (!Model.Visible)
            {
                Seen.Add("oculto");
                return;
            }

            Dictionary<string, string> now = PanelTexts.Of(Model);
            PanelTexts.AreEqual(PanelTexts.Of(fresh), now, where + " (recién creado) ");
            AsBefore(game, where);
            PanelTexts.Kept(_last, now, where + " ", ref Kept, ref Changed);
            _last = now;
            Checks++;
        }

        private string WorkBefore(bool repair, bool service, double from, FleetUnit unit)
        {
            string text = RepairOps.WorkText(repair, service, from, unit);
            if (repair && service) Tag("reparación y revisión", null);
            else if (repair) Tag("reparación", null);
            else if (service) Tag(unit != null && !unit.ServiceOverdue ? "revisión anticipada" : "revisión", null);
            else Tag("sin trabajo", null);
            return text;
        }

        /// <summary>Los textos del taller como los concatenaba la 0.0.96 antes de componerlos en el búfer.</summary>
        private void AsBefore(GameManager game, string where)
        {
            RepairState state = game.Context.Services.Get<RepairState>();
            FleetState fleet = game.Context.Services.Get<FleetState>();
            EconomyState economy = game.Context.Services.Get<EconomyState>();
            RepairModel m = Model;
            Assert.AreEqual(Tag("política " + RepairResults.PolicyLabel(state.Policy), "REPARACIÓN AUTOMÁTICA: " + RepairResults.PolicyLabel(state.Policy)), m.PolicyText, where);
            Assert.AreEqual(state.Services ? Tag("revisiones automáticas", "REVISIONES VENCIDAS: AUTOMÁTICAS") : Tag("revisiones por orden", "REVISIONES VENCIDAS: POR ORDEN"), m.ServicesText, where);
            Tag(state.Bays == 1 ? "un foso" : "fosos " + Math.Min(state.Bays, 2), null);
            Tag(Math.Abs(state.Speed - 1) < 1e-12 ? "ritmo 100" : "ritmo otro", null);
            Assert.AreEqual("FOSOS " + state.Bays + " · RITMO DE TRABAJO " + (state.Speed * 100).ToString("0", CultureInfo.InvariantCulture) + " %", m.BaysText, where);

            Assert.AreEqual(state.Jobs.Count, m.Jobs.Count, where);
            bool shortage = false;
            for (int i = 0; i < state.Jobs.Count; i++)
            {
                RepairJob j = state.Jobs[i];
                FleetUnit unit = fleet.Unit(j.Serial);
                RepairJobRow row = m.Jobs[i];
                string w = where + " · trabajo " + j.Callsign + " ";
                Assert.AreEqual(j.Callsign + (unit != null ? " · " + unit.Definition.Name : string.Empty) + (j.Auto ? Tag("automático", " · AUTOMÁTICO") : string.Empty), row.Title, w + "título");
                Assert.AreEqual(WorkBefore(j.Repair, j.Service, j.FromCondition, unit), row.WorkText, w + "trabajo");
                double left = RepairOps.RealMinutes(state, j.Remaining);
                string expected;
                if (j.Started)
                {
                    expected = Tag(j.Repair ? "en foso reparando" : "en foso revisando", "EN FOSO") + (j.Repair && unit != null ? " · CHASIS " + FleetSystem.Percent(unit.Condition) : string.Empty)
                        + " · FALTAN " + FleetSystem.Hours(left);
                }
                else
                {
                    bool missing = j.Hold.StartsWith("SIN MATERIAL", StringComparison.Ordinal);
                    shortage |= missing;
                    Tag(j.Hold.Length == 0 ? "sin espera" : missing ? "en espera sin material" : "en cola", null);
                    expected = (j.Hold.Length > 0 ? j.Hold : "EN COLA") + " · " + FleetSystem.Hours(left) + " DE FOSO";
                }

                Assert.AreEqual(expected, row.StateText, w + "situación");
                Assert.AreEqual("MATERIAL: " + RepairOps.CostText(economy, j.Cost) + (j.Started ? Tag("consumido", " (CONSUMIDO)") : string.Empty), row.CostText, w + "material");
            }

            List<FleetUnit> units = fleet.Units.Where(u => u.Status != FleetUnitStatus.Workshop)
                .OrderBy(u => Math.Min(u.Condition, u.ServiceOverdue ? 0.5 : 1)).ThenBy(u => u.Serial).ToList();
            CollectionAssert.AreEqual(units.Select(u => u.Serial).ToArray(), m.Units.Select(r => r.Serial).ToArray(), where + " orden de las unidades");
            int overdue = 0, down = 0, worn = 0;
            double sum = 0;
            foreach (FleetUnit u in fleet.Units)
            {
                sum += u.Condition;
                if (u.Status == FleetUnitStatus.Workshop) continue;
                if (u.ServiceOverdue) overdue++;
                if (u.Unserviceable) down++;
                else if (u.Condition < RepairModel.WornThreshold) worn++;
            }

            for (int i = 0; i < units.Count; i++)
            {
                FleetUnit u = units[i];
                RepairUnitRow row = m.Units[i];
                string w = where + " · " + u.Callsign + " ";
                Assert.AreEqual(u.Callsign + " · " + u.Definition.Name, row.Title, w + "título");
                Assert.AreEqual(FleetPanelCheck.StatusText(u), row.StateText, w + "situación");
                if (1 - u.SpeedFactor >= 0.005) Tag("marcha", null);
                if (u.FuelFactor - 1 >= 0.005) Tag("consumo", null);
                if (u.ServiceOverdue) Tag("desgaste vencido", null);
                Assert.AreEqual(RepairModel.WearText(u), row.WearText, w + "desgaste");
                RepairPlan plan = RepairOps.Plan(u, false);
                RepairResult result = RepairOps.Check(state, u, plan);
                Assert.AreEqual(result == RepairResult.Done, row.CanSend, w + "al taller");
                Assert.AreEqual(result == RepairResult.Done ? string.Empty : RepairResults.Label(result), row.Block, w + "bloqueo");
                string estimate;
                if (result == RepairResult.Done)
                {
                    string missing = RepairOps.Missing(economy, plan.Cost);
                    Tag(missing.Length > 0 ? "estimación con faltas" : "estimación sin faltas", null);
                    estimate = WorkBefore(plan.Repair, plan.Service, u.Condition, u) + " · " + FleetSystem.Hours(RepairOps.RealMinutes(state, plan.TotalMinutes))
                        + " DE FOSO · " + RepairOps.CostText(economy, plan.Cost) + (missing.Length > 0 ? " · FALTAN " + missing : string.Empty);
                }
                else
                {
                    estimate = Tag("no disponible " + RepairResults.Label(result), "AL TALLER NO DISPONIBLE: " + RepairResults.Label(result));
                }

                Assert.AreEqual(estimate, row.EstimateText, w + "estimación");
            }

            var sb = new StringBuilder("TALLER DEL PARQUE: FOSOS ").Append(state.Working).Append('/').Append(state.Bays).Append(" · EN COLA ").Append(state.Waiting);
            if (fleet.Units.Count > 0) sb.Append(" · CHASIS MEDIO ").Append(FleetSystem.Percent(sum / fleet.Units.Count));
            if (worn > 0) sb.Append(" · ").Append(worn).Append(worn == 1 ? Tag("una desgastada", " DESGASTADA") : Tag("desgastadas 2", " DESGASTADAS"));
            if (overdue > 0) sb.Append(" · ").Append(overdue).Append(Tag("fuera de revisión", " FUERA DE REVISIÓN"));
            if (down > 0) sb.Append(" · ").Append(down).Append(Tag("fuera de servicio", " FUERA DE SERVICIO"));
            if (shortage) sb.Append(Tag("falta material", " · FALTA MATERIAL"));
            Assert.AreEqual(sb.ToString(), m.StatusText, where + " situación");
            Assert.AreEqual(state.Jobs.Count == 0 ? Tag("sin trabajos en el taller", "SIN TRABAJOS EN EL TALLER") : string.Empty, m.EmptyText, where);
            Assert.AreEqual(SummaryBefore(state, economy), m.SummaryText, where + " resumen");
        }

        private string SummaryBefore(RepairState state, EconomyState economy)
        {
            if (state.TotalJobs == 0 && state.Jobs.Count == 0) return Tag("sin trabajos terminados", "SIN TRABAJOS TERMINADOS EN CAMPAÑA");
            Tag(state.TotalJobs == 1 ? "un trabajo" : "trabajos " + Math.Min(state.TotalJobs, 2), null);
            Tag(state.TotalRepairs == 1 ? "una reparación" : "reparaciones " + Math.Min(state.TotalRepairs, 2), null);
            Tag(state.TotalServices == 1 ? "una revisión" : "revisiones " + Math.Min(state.TotalServices, 2), null);
            var sb = new StringBuilder("EN CAMPAÑA: ").Append(state.TotalJobs).Append(state.TotalJobs == 1 ? " TRABAJO (" : " TRABAJOS (")
                .Append(state.TotalRepairs).Append(state.TotalRepairs == 1 ? " REPARACIÓN, " : " REPARACIONES, ").Append(state.TotalServices)
                .Append(state.TotalServices == 1 ? " REVISIÓN" : " REVISIONES");
            if (state.AutoJobs > 0)
            {
                sb.Append("; ").Append(state.AutoJobs).Append(state.AutoJobs == 1 ? Tag("una entrada automática", " ENTRADA AUTOMÁTICA") : Tag("entradas automáticas 2", " ENTRADAS AUTOMÁTICAS"));
            }

            sb.Append(") · ").Append((state.TotalRestored * 100).ToString("0", CultureInfo.InvariantCulture)).Append(" PUNTOS DE CHASIS RECUPERADOS · ")
                .Append(FleetSystem.Hours(state.TotalMinutes)).Append(" DE FOSO");
            var spent = new StringBuilder();
            for (int i = 0; i < economy.Catalog.Count; i++)
            {
                var item = new ItemId(i);
                double amount = state.Spent(item);
                if (amount <= 1e-9) continue;
                if (spent.Length > 0) spent.Append(", ");
                ItemDefinition def = economy.Catalog[item];
                spent.Append(amount.ToString("0", CultureInfo.InvariantCulture)).Append(' ');
                if (def.Unit.Length > 0) spent.Append(Tag("material con unidad", def.Unit.ToUpper(CultureInfo.InvariantCulture))).Append(' ');
                spent.Append(def.Name);
            }

            if (spent.Length > 0) sb.Append(Tag("material consumido", " · MATERIAL CONSUMIDO: ")).Append(spent);
            if (state.TotalWithdrawn > 0) sb.Append(" · ").Append(state.TotalWithdrawn).Append(Tag("retiradas", " RETIRADAS"));
            return sb.ToString();
        }
    }
}
