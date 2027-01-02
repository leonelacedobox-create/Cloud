using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Combat.Alerts;
using Retaguardia.Combat.Evacuation;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Orders;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.54: evacuación parcial o total de un sector: saca del depósito, repliegue por escalones, retaguardia y cesión.</summary>
    public sealed class EvacuationTests
    {
        private const string Pn = "sec.north_bridge";
        private const string Ce = "sec.east_containment";
        private const string Hc = "sec.central_hospital";

        private static GameCatalog _early;
        private static GameCatalog _pressure;

        private GameManager _game;
        private PerimeterState _perimeter;
        private SectorIntegrityState _integrity;
        private GarrisonState _garrison;
        private OutpostState _outposts;
        private EvacuationState _evac;
        private EconomyState _eco;
        private GameCatalog _catalog;
        private int _tps;

        private void Create(GameCatalog catalog = null)
        {
            _game?.Dispose();
            _game = catalog != null ? GameComposition.CreateGame(TestGames.Config(), null, catalog) : GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            Bind();
        }

        private void Bind()
        {
            _perimeter = _game.Context.Services.Get<PerimeterState>();
            _integrity = _game.Context.Services.Get<SectorIntegrityState>();
            _garrison = _game.Context.Services.Get<GarrisonState>();
            _outposts = _game.Context.Services.Get<OutpostState>();
            _evac = _game.Context.Services.Get<EvacuationState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown()
        {
            _game?.Dispose();
            _game = null;
        }

        // ---------------------------------------------------------------- Utilidades

        private static InMemoryCatalogSource ProjectCopy() => new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));

        private static GameCatalog Variant(Action<JsonObject> change)
        {
            InMemoryCatalogSource src = ProjectCopy();
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Evacuation));
            JsonArray entries = doc.GetArray("entries");
            for (int i = 0; i < entries.Count; i++) change((JsonObject)entries[i]);
            src.Set(CatalogDocuments.Evacuation, JsonWriter.Write(doc));
            return GameCatalog.Load(src);
        }

        /// <summary>Planes sin estado mínimo: la mecánica se prueba en un sector en verde, sin bajas al salir.</summary>
        private static GameCatalog Early => _early ?? (_early = Variant(o => o.Set("minStatus", "Green")));

        /// <summary>Repliegue de armas pesadas con bajas bajo presión exageradas (0,5 por hombre en rojo).</summary>
        private static GameCatalog Pressure => _pressure ?? (_pressure = Variant(o =>
        {
            if (o.GetString("id") == "evp.heavy") o.Set("pressureLoss", 0.5);
        }));

        private static string Rejects(Action<JsonObject> change)
        {
            InMemoryCatalogSource src = ProjectCopy();
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Evacuation));
            change((JsonObject)doc.GetArray("entries")[0]);
            src.Set(CatalogDocuments.Evacuation, JsonWriter.Write(doc));
            var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            return ex.Message;
        }

        private void Link()
        {
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            unlocks.GrantSilently(RouteNetworkState.Unlock);
            unlocks.GrantSilently(PerimeterState.Unlock);
            Until(() => _integrity.Active && _outposts.Initialized && _outposts.CombatSeeded, 5, "Enlace, puestos dotados e integridad en seguimiento.");
            ItemId fuel = Item("res.fuel");
            _eco.Base.SetAmount(fuel, Math.Min(_eco.Base.Ceiling(fuel), 300));
            // Sitio en Base Central para todo lo que sale de los depósitos.
            for (int i = 0; i < _catalog.Items.Count; i++)
            {
                var id = new ItemId(i);
                if (EvacuationState.IsAmmo(_catalog.Items[i])) _eco.Base.SetAmount(id, 0);
            }
        }

        private void Minutes(int minutes) => _game.Step((long)minutes * _tps);

        private void Until(Func<bool> condition, int maxMinutes, string what)
        {
            for (int i = 0; i < maxMinutes; i++)
            {
                if (condition()) return;
                Minutes(1);
            }

            Assert.IsTrue(condition(), what);
        }

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private FrontSector Sector(string id) => _perimeter.Find(id);

        private EvacuationPlanDefinition Plan(string id)
        {
            EvacuationPlanDefinition plan;
            Assert.IsTrue(_catalog.EvacuationPlans.TryGet(id, out plan), id);
            return plan;
        }

        private ItemId Item(string id) => _catalog.Items.Require(id);

        private double Total(Stockpile s)
        {
            double sum = 0;
            for (int i = 0; i < _catalog.Items.Count; i++) sum += s.Get(new ItemId(i));
            return sum;
        }

        private Stockpile Depot(string id) => _outposts.DepotOf(Sector(id).Sector);

        private LogEntry Latest(string text) => _game.Log.FindLatestContaining(text);

        private EvacuationOperation Order(string sector, string plan)
        {
            var cmd = Run(new OrderEvacuationCommand(sector, plan));
            Assert.AreEqual(EvacuationResult.Done, cmd.Result, EvacuationResults.Label(cmd.Result));
            Assert.IsNotNull(cmd.Operation);
            return cmd.Operation;
        }

        private void Overwhelm(string id)
        {
            FrontSector f = Sector(id);
            for (int i = 0; i < 20 && _integrity.Of(f).Control > 1e-9; i++) _integrity.Breach(f, 200);
            Until(() => f.Fallen, 2, "El sector cae con el control del interior a cero.");
        }

        /// <summary>Lleva un sector a ÁMBAR: sin combustible ni repuestos en el puesto y sin sus fusileros.</summary>
        private void Weaken(string id)
        {
            FrontSector f = Sector(id);
            Stockpile depot = Depot(id);
            foreach (string item in new[] { "res.fuel", "res.parts" }) _outposts.Evacuate(f.Sector, Item(item), depot.Get(Item(item)));
            foreach (Squad q in f.Squads.Where(q => q.Definition.Kind == SquadKind.Rifle).ToArray()) Assert.AreEqual(GarrisonResult.Done, Run(new WithdrawSquadCommand(q.Id)).Result);
            Until(() => _integrity.Of(f).Status >= SectorStatus.Amber, 5, "Sin combustible ni fusileros el sector pasa a ámbar.");
        }

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void TheCatalogDefinesThreePlansFromTheDepotToTheWholeSector()
        {
            Create();
            Assert.AreEqual(3, _catalog.EvacuationPlans.Count);
            EvacuationPlanDefinition depot = Plan("evp.depot"), heavy = Plan("evp.heavy"), full = Plan("evp.full");
            Assert.IsTrue(depot.Depot && depot.Withdraw == EvacuationScope.None && !depot.Cede);
            Assert.Greater(depot.AmmoReserve, 0, "El depósito sale dejando la reserva de combate.");
            Assert.AreEqual(EvacuationScope.Heavy, heavy.Withdraw);
            Assert.IsTrue(full.Cede && full.Withdraw == EvacuationScope.All && full.Rearguard > 0 && full.AmmoReserve == 0);
            Assert.AreEqual(SectorStatus.Red, full.MinStatus, "La cesión solo se ordena en rojo.");
            Assert.Less(depot.Order, heavy.Order);
            Assert.Less(heavy.Order, full.Order);
            Assert.AreEqual(0, EvacuationState.LossOf(heavy, SectorStatus.Green));
            Assert.AreEqual(heavy.PressureLoss / 2, EvacuationState.LossOf(heavy, SectorStatus.Amber), 1e-12);
            Assert.AreEqual(heavy.PressureLoss, EvacuationState.LossOf(heavy, SectorStatus.Red), 1e-12);
            Assert.Less(EvacuationState.Rank(SquadKind.Mortar), EvacuationState.Rank(SquadKind.AntiTank));
            Assert.Less(EvacuationState.Rank(SquadKind.MachineGun), EvacuationState.Rank(SquadKind.Rifle), "Los fusileros salen los últimos.");
        }

        [Test]
        public void TheValidatorRejectsIncoherentPlans()
        {
            StringAssert.Contains("no saca el depósito ni repliega", Rejects(o => o.Set("depot", false).Set("liftKgPerHour", 0).Set("ammoReserve", 0)));
            StringAssert.Contains("retaguardia solo cubre", Rejects(o => o.Set("rearguard", 1)));
            StringAssert.Contains("solo se cede con toda la guarnición", Rejects(o => o.Set("cede", true)));
            StringAssert.Contains("ya no se evacúa", Rejects(o => o.Set("minStatus", "Fallen")));
            StringAssert.Contains("reserva de combate (ammoReserve)", Rejects(o => o.Set("ammoReserve", 1.0)));
            StringAssert.Contains("escalones o bajas del repliegue", Rejects(o => o.Set("pressureLoss", 0.1)));
            StringAssert.Contains("autorización desconocida", Rejects(o => o.Set("unlock", "unl.nope")));
        }

        // ---------------------------------------------------------------- Órdenes

        [Test]
        public void TheOrderNeedsTheLinkTheStatusOfThePlanAndFuelInBaseCentral()
        {
            Create();
            Assert.AreEqual(EvacuationResult.Locked, Run(new OrderEvacuationCommand(Pn, "evp.depot")).Result, "Sin enlace no hay sectores.");
            Link();
            Assert.AreEqual(EvacuationResult.Invalid, Run(new OrderEvacuationCommand(Pn, "evp.nope")).Result);
            Assert.AreEqual(EvacuationResult.TooEarly, Run(new OrderEvacuationCommand(Pn, "evp.depot")).Result, "Un sector en verde no justifica sacar el depósito.");
            Assert.AreEqual(EvacuationResult.TooEarly, Run(new OrderEvacuationCommand(Pn, "evp.full")).Result);
            Assert.AreEqual(EvacuationResult.NoOperation, Run(new SuspendEvacuationCommand(Pn)).Result);
            Weaken(Pn);
            Assert.AreEqual(EvacuationResult.TooEarly, Run(new OrderEvacuationCommand(Pn, "evp.full")).Result, "La cesión exige el sector en rojo.");
            _eco.Base.SetAmount(Item("res.fuel"), 0);
            Assert.AreEqual(EvacuationResult.NoMaterial, Run(new OrderEvacuationCommand(Pn, "evp.depot")).Result);
            Assert.AreEqual(0, _evac.TotalOrdered);
            _eco.Base.SetAmount(Item("res.fuel"), 200);
            EvacuationOperation op = Order(Pn, "evp.depot");
            Assert.AreEqual(200 - Plan("evp.depot").Cost[0].Amount, _eco.Base.Get(Item("res.fuel")), 1e-9, "El plan consume su combustible.");
            Assert.AreEqual(EvacuationResult.Busy, Run(new OrderEvacuationCommand(Pn, "evp.heavy")).Result, "Una evacuación por sector.");
            Assert.AreSame(op, _evac.OperationIn(Sector(Pn)));
            StringAssert.StartsWith("ORDEN DE REPLIEGUE DEL DEPÓSITO DE PN CON EL SECTOR EN ÁMBAR.", Latest("ORDEN DE REPLIEGUE DEL DEPÓSITO").Message);
            Overwhelm(Pn);
            Assert.AreEqual(EvacuationResult.Fallen, Run(new OrderEvacuationCommand(Pn, "evp.depot")).Result);
        }

        // ---------------------------------------------------------------- Depósito

        [Test]
        public void TheDepotLeavesAmmunitionFirstKeepsTheCombatReserveAndHoldsTheStandingOrders()
        {
            Create(Early);
            Link();
            _game.Context.Services.Get<UnlockState>().GrantSilently(RouteOrderState.Unlock);
            Assert.AreEqual(StandingOrderResult.Done, Run(new CreateRouteOrderCommand(string.Empty, Pn, ConvoyKind.Pallets, RouteOrderTrigger.Threshold)).Result);
            StandingRouteOrder order = _game.Context.Services.Get<RouteOrderState>().Orders.Single();
            Stockpile depot = Depot(Pn);
            ItemCatalog items = _catalog.Items;
            EvacuationPlanDefinition plan = Plan("evp.depot");
            double[] start = Enumerable.Range(0, items.Count).Select(i => depot.Get(new ItemId(i))).ToArray();
            double fuel = depot.Get(Item("res.fuel"));
            // El almacén de munición de Base Central tiene sitio para unas 90 cajas sueltas: se aligera el depósito para que quepa entero.
            _outposts.Evacuate(Sector(Pn).Sector, Item("box.762"), depot.Get(Item("box.762")) - 40);
            start = Enumerable.Range(0, items.Count).Select(i => depot.Get(new ItemId(i))).ToArray();
            double baseAmmo = _eco.Base.Get(Item("box.762"));
            EvacuationForecast forecast = _evac.Forecast(plan, Sector(Pn));
            Assert.Greater(forecast.DepotKg, 0);
            Assert.AreEqual(Math.Ceiling(forecast.DepotKg / plan.LiftKgPerHour * 60), forecast.LiftMinutes);
            Assert.AreEqual(0, forecast.Squads, "Este plan no repliega escuadras.");

            EvacuationOperation op = Order(Pn, "evp.depot");
            Assert.AreEqual(forecast.DepotKg, op.StartKg, 1e-6);
            Assert.IsTrue(_evac.IsLiftingDepot(Sector(Pn).Sector));
            Minutes(2);
            Assert.Greater(op.LiftedBoxes, 0, "La munición sale la primera.");
            Assert.AreEqual(fuel, depot.Get(Item("res.fuel")), 1e-6, "El combustible espera a la munición.");
            Until(() => order.Hold == RouteOrderHold.Closed, 10, "La orden permanente al puesto queda en espera.");
            StringAssert.Contains("PN EN EVACUACIÓN", order.HoldDetail);

            Until(() => _evac.OperationIn(Sector(Pn)) == null, (int)forecast.LiftMinutes + 20, "El depósito sale en el tiempo previsto.");
            Assert.AreEqual(EvacuationOutcome.Completed, _evac.History[0].Outcome);
            Assert.AreEqual(1, _evac.TotalCompleted);
            Assert.IsFalse(op.Blocked, "Todo cabe en Base Central.");
            Assert.AreEqual(op.LiftedKg, _evac.History[0].Kg, 1e-9);
            Assert.Greater(_eco.Base.Get(Item("box.762")), baseAmmo, "Las cajas llegan a Base Central.");
            for (int i = 0; i < items.Count; i++)
            {
                if (start[i] <= 0) continue;
                double keep = EvacuationState.KeepOf(plan, items[i], start[i]);
                if (EvacuationState.IsAmmo(items[i]))
                {
                    Assert.LessOrEqual(depot.Get(new ItemId(i)), keep + 1e-6, items[i].Id + ": sale todo lo que pasa de la reserva.");
                    if (start[i] >= 3) Assert.Greater(keep, 0, items[i].Id + ": queda reserva de combate.");
                }
                else Assert.AreEqual(0, depot.Get(new ItemId(i)), 1e-6, items[i].Id + ": sale entero.");
            }

            StringAssert.Contains("DEPÓSITO DEL PUESTO EN BASE CENTRAL", Latest("DEPÓSITO DEL PUESTO EN BASE CENTRAL").Message);
            StringAssert.Contains("EL SECTOR SIGUE EN MANOS DE SU GUARNICIÓN", Latest("REPLIEGUE DEL DEPÓSITO TERMINADA").Message);
            Assert.IsFalse(Sector(Pn).Fallen);
            Assert.AreEqual(4, Sector(Pn).Squads.Count, "La guarnición no se mueve.");
            Until(() => order.Hold != RouteOrderHold.Closed, 10, "Terminada la saca, la orden permanente vuelve a reponer el puesto.");
        }

        // ---------------------------------------------------------------- Escalones

        [Test]
        public void HeavyWeaponsLeaveByEchelonsMortarFirstAndTheRiflesHoldTheSector()
        {
            Create(Early);
            Link();
            FrontSector ce = Sector(Ce);
            EvacuationPlanDefinition plan = Plan("evp.heavy");
            EvacuationForecast forecast = _evac.Forecast(plan, ce);
            Assert.AreEqual(4, forecast.Squads, "Mortero, contracarro, ametralladora pesada y ametralladora.");
            Assert.AreEqual(4, forecast.Heavy);
            Assert.AreEqual(0, forecast.Loss, "En verde se sale sin presión.");
            Assert.AreEqual(4 * plan.EchelonMinutes, forecast.EchelonMinutes, 1e-9);

            EvacuationOperation op = Order(Ce, "evp.heavy");
            var order = new List<SquadKind>();
            var seen = new HashSet<int>();
            for (int m = 0; m < 4 * (int)plan.EchelonMinutes + 5; m++)
            {
                Minutes(1);
                foreach (Squad q in _garrison.Squads.Where(q => q.Sector == ce && q.Status == SquadStatus.Withdrawing && seen.Add(q.Id))) order.Add(q.Definition.Kind);
                if (m == (int)plan.EchelonMinutes - 3) Assert.AreEqual(0, op.Squads, "El primer escalón sale cumplido el intervalo.");
            }

            CollectionAssert.AreEqual(new[] { SquadKind.Mortar, SquadKind.AntiTank, SquadKind.HeavyMachineGun, SquadKind.MachineGun }, order);
            Assert.AreEqual(4, op.Echelons);
            Assert.AreEqual(4, op.Heavy);
            Assert.AreEqual(0, op.Killed + op.Evacuated + op.Wounded);
            Assert.IsTrue(ce.Squads.Where(q => q.Status != SquadStatus.Withdrawing).All(q => q.Definition.Kind == SquadKind.Rifle), "Solo quedan los fusileros.");
            Assert.AreEqual(2, ce.Squads.Count(q => q.Definition.Kind == SquadKind.Rifle && q.Status == SquadStatus.Posted));
            StringAssert.Contains("ESCALÓN 1 EN MARCHA: MRT-6/CE", Latest("ESCALÓN 1 EN MARCHA").Message);
            Until(() => _evac.OperationIn(ce) == null, 6 * 60, "Con el depósito fuera, la operación termina.");
            Assert.AreEqual(EvacuationOutcome.Completed, _evac.History[0].Outcome);
            Assert.IsFalse(ce.Fallen);
            Until(() => _garrison.Squads.All(q => q.Sector != ce || q.Status != SquadStatus.Withdrawing), 6 * 60, "Las armas pesadas llegan a Base Central.");
            Assert.IsTrue(_garrison.Squads.Where(q => q.Sector == ce).All(q => q.Definition.Kind == SquadKind.Rifle));
        }

        [Test]
        public void UnderPressureEachEchelonTakesCasualtiesOnTheWayOut()
        {
            Create(Pressure);
            Link();
            Weaken(Pn);
            FrontSector pn = Sector(Pn);
            EvacuationPlanDefinition plan = Plan("evp.heavy");
            SectorStatus status = _evac.StatusOf(pn);
            EvacuationForecast forecast = _evac.Forecast(plan, pn);
            Assert.AreEqual(EvacuationState.LossOf(plan, status), forecast.Loss, 1e-12);
            Assert.Greater(forecast.Loss, 0.2, "En ámbar, la mitad de 0,5 por hombre.");
            int register = _garrison.Register.Count;
            EvacuationOperation op = Order(Pn, "evp.heavy");
            StringAssert.Contains("BAJO PRESIÓN", Latest("ORDEN DE REPLIEGUE DE ARMAS PESADAS").Message);
            Until(() => op.Squads == 2, 3 * (int)plan.EchelonMinutes, "Las dos armas pesadas salen.");
            int losses = op.Killed + op.Evacuated + op.Wounded;
            Assert.Greater(losses, 0, "Con 0,25 por hombre algún escalón sufre bajas.");
            List<CasualtyRecord> echelon = _garrison.Register.Skip(register).Where(r => r.Place == GarrisonState.EchelonPlace).ToList();
            Assert.AreEqual(losses, echelon.Count, "Cada baja queda en la relación con el lugar del repliegue.");
            Assert.AreEqual(losses, _evac.TotalKilled + _evac.TotalEvacuated + _evac.TotalWounded);
            StringAssert.Contains("BAJAS AL SALIR BAJO PRESIÓN", _game.Log.FindLatestContaining("BAJAS AL SALIR BAJO PRESIÓN").Message);
        }

        // ---------------------------------------------------------------- Evacuación total y cesión

        [Test]
        public void TheRearguardLeavesLastAndTheSectorIsCededWithItsPositionsIntact()
        {
            Create(Early);
            Link();
            FrontSector pn = Sector(Hc);
            _eco.Base.SetAmount(Item("res.parts"), Math.Min(_eco.Base.Ceiling(Item("res.parts")), 100));
            _eco.Base.SetAmount(Item("res.scrap"), Math.Min(_eco.Base.Ceiling(Item("res.scrap")), 300));
            Assert.AreEqual(GarrisonResult.Done, Run(new FormSquadCommand(Hc, "sqd.rifle")).Result);
            Squad forming = _garrison.Squads.Single(q => q.Sector == pn && q.Status == SquadStatus.Forming);
            double parts = _eco.Base.Get(Item("res.parts"));
            EvacuationPlanDefinition plan = Plan("evp.full");
            EvacuationForecast forecast = _evac.Forecast(plan, pn);
            Assert.AreEqual(3, forecast.Squads, "Ametralladora y dos fusileros; la que se forma no cuenta.");
            Assert.GreaterOrEqual(forecast.EchelonMinutes, forecast.LiftMinutes + plan.EchelonMinutes - 1e-9, "La retaguardia sale con el depósito fuera.");

            EvacuationOperation op = Order(Hc, "evp.full");
            Assert.AreEqual(1, op.Disbanded, "La escuadra que se formaba para el sector se disuelve en Base Central.");
            Assert.IsFalse(_garrison.Squads.Contains(forming));
            Assert.AreEqual(parts + forming.Definition.FormCost.AmountOf(Item("res.parts")), _eco.Base.Get(Item("res.parts")), 1e-9, "Su material vuelve al parque.");

            Squad last = null;
            var seen = new HashSet<int>();
            for (int m = 0; m < 8 * 60 && !pn.Fallen; m++)
            {
                Minutes(1);
                foreach (Squad q in _garrison.Squads.Where(q => q.Sector == pn && q.Status == SquadStatus.Withdrawing && seen.Add(q.Id)))
                {
                    last = q;
                    if (q.Definition.Kind == SquadKind.Rifle && pn.Squads.Count(x => x.Status != SquadStatus.Withdrawing) == 0) Assert.IsTrue(op.DepotDone, "La retaguardia cubre la saca del depósito hasta el final.");
                }
            }

            Assert.IsTrue(pn.Fallen, "Con la retaguardia fuera, el sector se cede.");
            Assert.IsNotNull(last);
            Assert.AreEqual(SquadKind.Rifle, last.Definition.Kind, "Los últimos en salir son los fusileros de la retaguardia.");
            Assert.IsTrue(op.RearguardOut);
            SectorIntegrity si = _integrity.Of(pn);
            Assert.IsTrue(si.Ceded);
            StringAssert.StartsWith("CEDIDO EL DÍA", si.FallText);
            Until(() => _evac.OperationIn(pn) == null, 2, "La operación se cierra con la cesión.");
            Assert.AreEqual(EvacuationOutcome.Ceded, _evac.History[0].Outcome);
            Assert.AreEqual(1, _evac.TotalCeded);
            Assert.IsTrue(_garrison.Squads.Where(q => q.Sector == pn).All(q => !q.Abandoned), "Nadie deja atrás su material.");
            Assert.AreEqual(0, op.Killed + op.Evacuated + op.Wounded);
            LogEntry fall = Latest("POSICIONES INTACTAS PARA LA RECAPTURA");
            Assert.IsTrue(fall.IsValid);
            Assert.AreEqual(Precedence.Immediate, fall.Precedence);
            StringAssert.Contains("POSICIONES INTACTAS PARA LA RECAPTURA", fall.Message);
            int built = pn.Positions.Count(p => p.Built);
            Assert.Greater(built, 0);
            Assert.AreEqual(built, pn.Positions.Count(p => p.Built && p.Integrity > 0), "Las posiciones no se arrasan.");
            // HC guarda 120 cajas de 9 mm y Base Central solo admite 60 sueltas: el resto se queda.
            Assert.IsTrue(op.Blocked, "Base Central sin sitio para todas las cajas de 9 mm.");
            StringAssert.Contains("BASE CENTRAL SIN CAPACIDAD PARA EL RESTO", Latest("DEPÓSITO DEL PUESTO EN BASE CENTRAL").Message);
            StringAssert.Contains("DEPÓSITO DEL PUESTO DEJADO ATRÁS: ", fall.Message);
            StringAssert.DoesNotContain("DEJADO ATRÁS: VACÍO", fall.Message);
            Assert.Greater(op.LiftedBoxes, 0);

            FrontAlertState alerts = _game.Context.Services.Get<FrontAlertState>();
            Until(() => alerts.Of(pn, AlertKind.Integrity) != null && alerts.Of(pn, AlertKind.Integrity).Rule.Id == "alr.status.fallen", 3, "Alerta de sector perdido.");
            FrontAlert a = alerts.Of(pn, AlertKind.Integrity);
            Assert.IsTrue(a.Acknowledged, "La cesión la ordenó el puesto de mando: acuse automático.");
            StringAssert.Contains("SECTOR CEDIDO TRAS SU EVACUACIÓN", a.Detail);
            StringAssert.Contains("ACUSE AUTOMÁTICO", Latest("ACUSE AUTOMÁTICO").Message);
            Assert.AreEqual(0, alerts.TotalAcknowledged, "El acuse de oficio no cuenta como del puesto.");
        }

        [Test]
        public void ASectorThatFallsMidEvacuationKeepsWhatHadAlreadyLeft()
        {
            Create(Early);
            Link();
            FrontSector ce = Sector(Ce);
            EvacuationOperation op = Order(Ce, "evp.heavy");
            Until(() => op.Squads == 1, (int)Plan("evp.heavy").EchelonMinutes + 2, "Sale el primer escalón.");
            Squad gone = _garrison.Squads.Single(q => q.Sector == ce && q.Status == SquadStatus.Withdrawing);
            double lifted = op.LiftedKg;
            Assert.Greater(lifted, 0);
            Overwhelm(Ce);
            Until(() => _evac.OperationIn(ce) == null, 2, "La caída cierra la evacuación.");
            EvacuationRecord r = _evac.History[0];
            Assert.AreEqual(EvacuationOutcome.Interrupted, r.Outcome);
            Assert.AreEqual(1, r.Squads);
            Assert.GreaterOrEqual(r.Kg, lifted);
            Assert.IsFalse(_integrity.Of(ce).Ceded, "Caído, no cedido.");
            Assert.IsTrue(_garrison.Squads.Contains(gone) && !gone.Abandoned, "El escalón que ya había salido sigue con su arma hacia Base Central.");
            StringAssert.Contains("INTERRUMPIDA POR LA CAÍDA DEL SECTOR", Latest("INTERRUMPIDA POR LA CAÍDA").Message);
        }

        [Test]
        public void TheDepotLedgerBalancesWhatWasEvacuatedAndWhatWasLostWithTheFall()
        {
            Create(Early);
            Link();
            Outpost outpost = _outposts.Of(Sector(Ce).Sector);
            Order(Ce, "evp.full");
            Until(() => outpost.Lines.Sum(l => l.Evacuated) > 0, 60, "La saca del depósito empieza.");
            Overwhelm(Ce);
            Until(() => outpost.Fallen, 2, "El sector cae con la evacuación en curso.");
            Assert.Greater(outpost.Lines.Sum(l => l.Lost), 0, "Lo que quedaba en el depósito se pierde con el puesto.");
            foreach (OutpostUpkeepLine line in outpost.Lines)
            {
                Assert.AreEqual(outpost.Stock.LifetimeOut(line.Item), line.Consumed + line.Lost + line.Evacuated, 1e-6,
                    "Lo que sale del depósito es lo consumido, lo evacuado y lo perdido (" + line.Item.Index + ").");
                Assert.AreEqual(0, outpost.Stock.Get(line.Item), 1e-9);
            }

            Assert.AreEqual(_outposts.LostUnits, _outposts.Outposts.Sum(o => o.Lines.Sum(l => l.Lost)), 1e-6, "Sin más depósito que el de sus líneas.");
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg, null, Early), TestGames.Config());
            Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
            try
            {
                Outpost copy = load.Game.Context.Services.Get<OutpostState>().Of(Sector(Ce).Sector);
                for (int i = 0; i < outpost.Lines.Count; i++)
                {
                    Assert.AreEqual(outpost.Lines[i].Lost, copy.Lines[i].Lost, 1e-9);
                    Assert.AreEqual(outpost.Lines[i].Evacuated, copy.Lines[i].Evacuated, 1e-9);
                }

                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
            }
            finally
            {
                load.Game.Dispose();
            }
        }

        [Test]
        public void SuspendingStopsTheEchelonsButWhatIsOnTheRoadArrives()
        {
            Create(Early);
            Link();
            FrontSector ce = Sector(Ce);
            EvacuationOperation op = Order(Ce, "evp.heavy");
            Until(() => op.Squads == 1, (int)Plan("evp.heavy").EchelonMinutes + 2, "Sale el primer escalón.");
            Assert.AreEqual(EvacuationResult.Done, Run(new SuspendEvacuationCommand(Ce)).Result);
            Assert.IsNull(_evac.OperationIn(ce));
            Assert.AreEqual(EvacuationOutcome.Suspended, _evac.History[0].Outcome);
            Assert.IsFalse(_evac.IsLiftingDepot(ce.Sector), "La saca se detiene.");
            double depot = Total(Depot(Ce));
            Minutes(3 * (int)Plan("evp.heavy").EchelonMinutes);
            Assert.AreEqual(5, ce.Squads.Count(q => q.Status != SquadStatus.Withdrawing), "No salen más escalones.");
            Assert.GreaterOrEqual(depot + 1e-6, Total(Depot(Ce)), "Del depósito no sale nada más.");
            StringAssert.Contains("SUSPENDIDA", Latest("REPLIEGUE DE ARMAS PESADAS SUSPENDIDA").Message);
            Assert.AreEqual(EvacuationResult.Done, Run(new OrderEvacuationCommand(Ce, "evp.depot")).Result, "Suspendida, se puede ordenar otra.");
        }

        // ---------------------------------------------------------------- Presentación

        [Test]
        public void ThePanelForecastsThePlansFollowsTheOperationAndOnlyReads()
        {
            Create(Early);
            Link();
            var model = new PerimeterModel();
            model.Select(Ce);
            model.Refresh(_game);
            EvacuationPanel p = model.Evacuation;
            Assert.IsTrue(p.Visible);
            Assert.AreEqual(EvacuationMode.Planning, p.Mode);
            StringAssert.StartsWith("ESTADO VERDE · ÍNDICE ", p.StatusText);
            Assert.AreEqual(3, p.Plans.Count);
            EvacuationPlanRow full = p.Plans.Single(r => r.Id == "evp.full");
            Assert.IsTrue(full.CanOrder && full.Cede);
            StringAssert.Contains("6 ESCUADRAS (", full.Text);
            StringAssert.Contains("RETAGUARDIA AL FINAL", full.Text);
            StringAssert.EndsWith("EL SECTOR SE CEDE", full.Text);
            StringAssert.StartsWith("DESDE VERDE · ", full.Requirement);
            EvacuationPlanRow depot = p.Plans.Single(r => r.Id == "evp.depot");
            StringAssert.Contains("(QUEDA EL 35 % DE LA MUNICIÓN)", depot.Text);
            Assert.AreEqual("SIN EVACUACIONES DESDE EL ENLACE", p.TotalsText);

            ulong hash = _game.ComputeStateHash();
            model.Refresh(_game);
            Assert.AreEqual(hash, _game.ComputeStateHash(), "El panel solo lee.");

            Assert.IsNotNull(EvacuationPanel.Order(_game, p, p.Plans.Single(r => r.Id == "evp.heavy")));
            _game.Step(1);
            model.Refresh(_game);
            Assert.AreEqual(EvacuationMode.Operation, p.Mode);
            Assert.IsTrue(p.Alert);
            StringAssert.StartsWith("REPLIEGUE DE ARMAS PESADAS · ORDENADA HACE ", p.OperationText);
            StringAssert.StartsWith("SIGUIENTE ESCALÓN EN ", p.NextText);
            StringAssert.Contains("MRT-6/CE", p.NextText);
            Assert.IsTrue(p.CanSuspend);
            MonitorCard card = model.Monitor.Cards.Single(c => c.Id == Ce);
            StringAssert.StartsWith("EVACUANDO · PESADAS", card.EvacuationText);

            Minutes((int)Plan("evp.heavy").EchelonMinutes + 1);
            model.Refresh(_game);
            StringAssert.StartsWith("1 ESCALÓN · 1 ESCUADRA Y ", p.SquadText);
            StringAssert.Contains("ACC-3/CE", p.NextText);
            Assert.AreEqual("SIN BAJAS AL SALIR · SIN PRESIÓN", p.LossText);
            StringAssert.Contains("1 FUERA", model.Monitor.Cards.Single(c => c.Id == Ce).EvacuationText);
            Assert.IsNotNull(EvacuationPanel.Suspend(_game, p));
            _game.Step(1);
            model.Refresh(_game);
            Assert.AreEqual(EvacuationMode.Planning, p.Mode);
            Assert.AreEqual(1, p.History.Count);
            StringAssert.StartsWith("CE · PESADAS · SUSPENDIDA EN ", p.History[0]);
            StringAssert.StartsWith("DESDE EL ENLACE: 1 EVACUACIÓN (0 TERMINADAS, 1 SUSPENDIDA, 0 INTERRUMPIDAS)", p.TotalsText);
            Assert.AreEqual(string.Empty, model.Monitor.Cards.Single(c => c.Id == Ce).EvacuationText);
        }

        // ---------------------------------------------------------------- Parte, guardado y gemela

        [Test]
        public void TheSitrepNamesTheEvacuationsInProgress()
        {
            Create(Early);
            Link();
            Assert.AreEqual(string.Empty, _evac.SitrepClause());
            Order(Ce, "evp.full");
            Order(Pn, "evp.depot");
            Minutes(20);
            string clause = _evac.SitrepClause();
            StringAssert.StartsWith("EVACUACIONES EN CURSO: CE (TOTAL) DEPÓSITO ", clause);
            StringAssert.Contains("1 ESCALÓN", clause);
            StringAssert.Contains("PN (DEPÓSITO) DEPÓSITO ", clause);
        }

        [Test]
        public void SaveAndLoadMidEvacuationKeepTheSameEvolution()
        {
            Create(Early);
            Link();
            Order(Ce, "evp.full");
            Minutes(35);
            Assert.Greater(_evac.Operations[0].Squads, 0);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg, null, Early), TestGames.Config());
            Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
            try
            {
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                EvacuationState copy = load.Game.Context.Services.Get<EvacuationState>();
                Assert.AreEqual(1, copy.Operations.Count);
                Assert.AreEqual(_evac.Operations[0].LiftedKg, copy.Operations[0].LiftedKg, 1e-9);
                Assert.AreEqual(_evac.Operations[0].NextEchelon, copy.Operations[0].NextEchelon);
                _game.Step(240L * _tps);
                load.Game.Step(240L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                Assert.AreEqual(_evac.TotalCeded, copy.TotalCeded);
            }
            finally
            {
                load.Game.Dispose();
            }
        }
    }
}
