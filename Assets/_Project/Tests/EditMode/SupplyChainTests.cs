using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Chain;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Orders;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.40: cadena de suministro, parte logístico, Jefatura de Logística y combustible a cargo de Base Central.</summary>
    public sealed class SupplyChainTests
    {
        private const string Pn = "sec.north_bridge";

        private GameManager _game;
        private SupplyChainState _chain;
        private LogisticsStaffState _staff;
        private ConvoyState _convoys;
        private FleetState _fleet;
        private OutpostState _outposts;
        private RouteOrderState _orders;
        private EconomyState _eco;
        private GameCatalog _catalog;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _chain = _game.Context.Services.Get<SupplyChainState>();
            _staff = _game.Context.Services.Get<LogisticsStaffState>();
            _convoys = _game.Context.Services.Get<ConvoyState>();
            _fleet = _game.Context.Services.Get<FleetState>();
            _outposts = _game.Context.Services.Get<OutpostState>();
            _orders = _game.Context.Services.Get<RouteOrderState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private void Grant(string unlock) => _game.Context.Services.Get<UnlockState>().GrantSilently(unlock);

        /// <summary>Centro de rutas constituido, dotación de los puestos y cadena en servicio.</summary>
        private void Form()
        {
            Grant(RouteNetworkState.Unlock);
            Until(() => _chain.Started, 5, "Cadena en servicio.");
        }

        private void Minutes(int minutes) => _game.Step((long)minutes * _tps);

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private void Until(Func<bool> condition, int maxMinutes, string what)
        {
            for (int i = 0; i < maxMinutes; i++)
            {
                if (condition()) return;
                Minutes(1);
            }

            Assert.IsTrue(condition(), what);
        }

        private ItemId Item(string key) => _eco.Catalog.Require(key);

        private ChainItem ChainOf(string key) => _chain.Items.First(c => c.Item == Item(key));

        private Stockpile PnStock => _convoys.Depot(_catalog.Sectors.Require(Pn));

        private Outpost PnOutpost => _outposts.Of(_catalog.Sectors.Require(Pn));

        private LogEntry Latest(string text) => _game.Log.FindLatestContaining(text);

        private void Staffed(params StaffDelegation[] delegations)
        {
            Grant(RouteOrderState.Unlock);
            Grant(LogisticsStaffState.Unlock);
            foreach (StaffDelegation d in delegations) Assert.AreEqual(StaffOrderResult.Done, Run(new SetStaffDelegationCommand(d, true)).Result);
        }

        // ---------------------------------------------------------------- Cadena

        [Test]
        public void ChainStartsWithTheConvoyCenterAndFollowsEveryUpkeepItem()
        {
            Assert.AreEqual(8, _chain.Items.Count, "Combustible, repuestos y las seis cajas: cinco del sostenimiento y la de cohetes de las armas de dotación (0.0.45).");
            Minutes(30);
            Assert.IsFalse(_chain.Started, "Sin centro de convoyes no hay cadena.");
            Form();
            StringAssert.StartsWith("CADENA DE SUMINISTRO EN SERVICIO: BASE CENTRAL › MUELLE › CONVOY › 6 PUESTOS AVANZADOS", Latest("CADENA DE SUMINISTRO EN SERVICIO").Message);
            double demand = 0;
            foreach (SectorDefinition s in _catalog.Sectors)
            {
                for (int i = 0; i < s.Upkeep.Count; i++) if (s.Upkeep[i].Item == Item("box.762")) demand += s.Upkeep[i].Amount;
            }

            Assert.AreEqual(demand, ChainOf("box.762").Demand, 1e-9, "Demanda: suma del consumo diario de los puestos.");
            Assert.IsTrue(ChainOf("box.762").Palletized);
            Assert.IsTrue(ChainOf(ItemKeys.Fuel).Liquid);
            Assert.IsFalse(ChainOf(ItemKeys.Fuel).Charged, "Sin gasóleo propio el combustible corre a cargo del Alto Mando.");
            Assert.AreEqual(0, ChainOf(ItemKeys.Fuel).Demand, 1e-9);
            StringAssert.Contains("COMBUSTIBLE A CARGO DEL ALTO MANDO", Latest("CADENA DE SUMINISTRO EN SERVICIO").Message);
        }

        [Test]
        public void WhatReachesTheOutpostsIsConsumedOrStillThere()
        {
            Form();
            Minutes(1440);
            foreach (ChainItem c in _chain.Items)
            {
                double delivered = c.Reading(ChainProbe.Delivered);
                double consumed = c.Reading(ChainProbe.Consumed);
                if (c.Demand > 0) Assert.Greater(delivered, 0, c.Label + ": dotación inicial.");
                Assert.AreEqual(delivered - consumed, c.AtOutposts, 1e-6, c.Label + ": entregado = consumido + lo que queda.");
            }

            Assert.AreEqual(_outposts.TotalBoxes, _chain.Items.Where(c => c.Discrete && !c.Liquid && c.Item != Item(ItemKeys.SpareParts)).Sum(c => c.Reading(ChainProbe.Consumed)), 1e-6);
            Assert.AreEqual(0, ChainOf(ItemKeys.Fuel).Reading(ChainProbe.Consumed), 1e-9, "El combustible del Alto Mando no se descuenta.");
            Assert.AreEqual(1440, _chain.GreenMinutes + _chain.AmberMinutes + _chain.RedMinutes);
        }

        [Test]
        public void DryOutpostTurnsTheChainRedAndTheDailyReportIsFiled()
        {
            Form();
            Assert.AreEqual(LogisticsReadiness.Green, _chain.Readiness, "Tres días de dotación: cadena cubierta.");
            PnStock.SetAmount(Item("box.762"), 0);
            Until(() => _chain.Readiness == LogisticsReadiness.Red, 20, "Puesto sin existencias: ROJO.");
            StringAssert.StartsWith("PN ", _chain.ReadinessText);
            Until(() => _chain.ReadinessText.StartsWith("PN DESABASTECIDO DE ", StringComparison.Ordinal), 240, "Consumo no servido: desabastecido.");
            Assert.AreEqual(LogisticsReadiness.Red, _chain.Readiness);
            Assert.AreEqual(Precedence.Immediate, Latest("ESTADO LOGÍSTICO ROJO").Precedence);
            Assert.AreEqual("PN", _chain.WorstOutpost);
            Minutes(1440);
            Assert.AreEqual(1, _chain.TotalReports);
            DailyLogisticsReport r = _chain.Reports[0];
            Assert.IsFalse(r.Immediate);
            Assert.AreEqual(1, r.Day);
            Assert.AreEqual(LogisticsReadiness.Red, r.Readiness, "El parte recoge el peor estado del día.");
            StringAssert.StartsWith("PARTE LOGÍSTICO DIARIO N.º 1. ESTADO ROJO", r.Text);
            DailyItemLine line = r.Lines.First(l => l.Item == Item("box.762"));
            Assert.Greater(line.Unmet, 0);
            Assert.Less(line.Service, 1);
            Assert.AreEqual(_chain.TotalReports, _game.Context.Counters.Get(LogisticsCounters.ChainReports), 1e-9);
        }

        [Test]
        public void ReadinessTextKeepsItsStringWhileTheReasonIsUnchanged()
        {
            // 0.0.87: el motivo se recalcula cada 10 minutos, pero solo se crea una cadena nueva si cambia.
            Form();
            Assert.AreEqual(LogisticsReadiness.Green, _chain.Readiness);
            int kept = 0, changed = 0;
            for (int i = 0; i < 12; i++)
            {
                string before = _chain.ReadinessText;
                Minutes(SupplyChainState.AnalysisMinutes);
                string after = _chain.ReadinessText;
                Assert.AreEqual("AUTONOMÍA MÍNIMA " + OutpostSystem.Days(_chain.WorstDays) + " (" + _chain.WorstOutpost + "); CADENA CUBIERTA", after,
                    "Mismo texto que la concatenación de siempre.");
                if (string.Equals(before, after, StringComparison.Ordinal))
                {
                    Assert.AreSame(before, after, "Motivo sin cambios: la misma cadena.");
                    kept++;
                }
                else changed++;
            }

            Assert.Greater(kept, 0, "En dos horas el motivo se repite en algún análisis.");
            Assert.Greater(changed, 0, "Y cambia al bajar la autonomía.");
        }

        [Test]
        public void ComposedChainTextsMatchTheirStringForms()
        {
            var t = new Core.Text.TextComposer(16);
            var days = new System.Collections.Generic.List<double>
            {
                0, 0.04, 0.05, 0.94, 0.95, 0.96, 0.999, 1, 1.04, 1.05, 1.5, 9.94, 9.95, 9.96, 10, 10.5, 11.5, 98.6, 99, 99.0001,
                -1, double.PositiveInfinity, double.NegativeInfinity, double.NaN,
            };
            for (double d = 0; d < 120; d += 0.0137) days.Add(d);
            foreach (double d in days)
            {
                Assert.AreEqual(OutpostSystem.Days(d), OutpostSystem.AddDays(t.Begin(), d).ToString(), "Días: " + d.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            }

            Form();
            Minutes(60);
            foreach (ChainItem c in _chain.Items) Assert.AreEqual(SupplyChainSystem.WeakText(c), SupplyChainSystem.AddWeakText(t.Begin(), c).ToString(), c.Label);
        }

        [Test]
        public void ImmediateReportGoesOutAtOnceWithoutClosingTheDay()
        {
            Assert.AreEqual(StaffOrderResult.Invalid, Run(new RequestLogisticsReportCommand()).Result, "Sin cadena no hay parte.");
            Form();
            Minutes(300);
            Assert.AreEqual(StaffOrderResult.Done, Run(new RequestLogisticsReportCommand()).Result);
            Assert.AreEqual(StaffOrderResult.NoChange, Run(new RequestLogisticsReportCommand()).Result, "Ya en redacción.");
            Minutes(1);
            Assert.AreEqual(1, _chain.TotalReports);
            Assert.IsTrue(_chain.Reports[0].Immediate);
            StringAssert.StartsWith("PARTE LOGÍSTICO INMEDIATO (DÍA 1 EN CURSO)", _chain.Reports[0].Text);
            Minutes(1440 - 302 + SupplyChainState.AnalysisMinutes);
            Assert.AreEqual(2, _chain.TotalReports);
            Assert.IsFalse(_chain.Reports[0].Immediate);
            Assert.AreEqual(1, _chain.Reports[0].Day, "El inmediato no cierra el día: el diario N.º 1 sale a las 24 h.");
        }

        // ---------------------------------------------------------------- Jefatura

        [Test]
        public void StaffNeedsItsAuthorizationAndOnlyActsOnWhatIsDelegated()
        {
            Form();
            Grant(RouteOrderState.Unlock);
            Assert.AreEqual(StaffOrderResult.Locked, Run(new SetStaffDelegationCommand(StaffDelegation.Supply, true)).Result);
            Grant(LogisticsStaffState.Unlock);
            Minutes(60);
            Assert.AreEqual(0, _orders.Orders.Count, "Sin delegar, la Jefatura no actúa.");
            Assert.AreEqual(StaffOrderResult.Done, Run(new SetStaffDelegationCommand(StaffDelegation.Supply, true)).Result);
            Assert.AreEqual(StaffOrderResult.NoChange, Run(new SetStaffDelegationCommand(StaffDelegation.Supply, true)).Result);
            Assert.AreEqual(StaffEntryKind.Delegation, _staff.Diary[0].Kind);
            StringAssert.StartsWith("EL MANDO DELEGA EN LA JEFATURA EL SOSTENIMIENTO DE LOS PUESTOS", _staff.Diary[0].Text);
            Assert.AreEqual(1, _staff.DelegatedCount);
        }

        [Test]
        public void StaffGivesEveryOutpostServiceAndNeverOverridesTheCommander()
        {
            Form();
            Staffed(StaffDelegation.Supply);
            Minutes(LogisticsStaffState.CycleMinutes + 1);
            Assert.AreEqual(6, _orders.Orders.Count, "Una orden de palés por puesto; el combustible lo repone el Alto Mando.");
            Assert.IsTrue(_orders.Orders.All(o => o.Kind == ConvoyKind.Pallets && _staff.Owns(o.Id)));
            Assert.AreEqual(6, _staff.TotalOrders);
            Assert.AreEqual(6, _game.Context.Counters.Get(LogisticsCounters.StaffOrders), 1e-9);

            StandingRouteOrder deleted = _orders.Orders[0];
            StandingRouteOrder suspended = _orders.Orders[1];
            string key = LogisticsStaffState.Key(deleted.Target.Id, false);
            Assert.AreEqual(StandingOrderResult.Done, Run(new DeleteRouteOrderCommand(deleted.Id)).Result);
            Assert.AreEqual(StandingOrderResult.Done, Run(new ConfigureRouteOrderCommand(suspended.Id, RouteOrderSetting.Active, 1)).Result);
            Minutes(3 * LogisticsStaffState.CycleMinutes);
            Assert.IsTrue(_staff.IsVetoed(key), "Servicio dado de baja por el mando: vetado.");
            Assert.AreEqual(5, _orders.Orders.Count, "La Jefatura no repone la orden dada de baja.");
            Assert.IsFalse(suspended.Active, "Ni reactiva la suspendida.");
            Assert.IsTrue(_staff.Diary.Any(e => e.Kind == StaffEntryKind.Veto));

            CreateRouteOrderCommand mine = Run(new CreateRouteOrderCommand(string.Empty, deleted.Target.Id, ConvoyKind.Pallets));
            Assert.AreEqual(StandingOrderResult.Done, mine.Result);
            Minutes(3 * LogisticsStaffState.CycleMinutes);
            Assert.IsFalse(_staff.Owns(mine.Id), "La orden que registra el mando es del mando.");
            Assert.AreEqual(RouteOrderState.DefaultThreshold, _orders.Find(mine.Id).Threshold, 1e-9, "Y la Jefatura no la ajusta.");

            Assert.AreEqual(StaffOrderResult.Done, Run(new SetStaffDelegationCommand(StaffDelegation.Supply, false)).Result);
            Assert.AreEqual(StaffOrderResult.Done, Run(new SetStaffDelegationCommand(StaffDelegation.Supply, true)).Result);
            Assert.AreEqual(0, _staff.Vetoed.Count, "Delegar de nuevo el sostenimiento levanta los vetos.");
        }

        // ---------------------------------------------------------------- Combustible

        [Test]
        public void OwnDieselChargesOutpostFuelToBaseAndHighCommandIssuesTheFirstTanker()
        {
            Form();
            Assert.IsFalse(_outposts.FuelCharged);
            Assert.IsFalse(_fleet.Units.Any(u => u.Definition.Cargo == CargoRestriction.LiquidOnly));
            Grant("unl.lines.diesel");
            Minutes(1);
            Assert.IsTrue(_outposts.FuelCharged);
            Assert.IsTrue(_fleet.TankerIssued);
            FleetUnit tanker = _fleet.Units.Single(u => u.Definition.Cargo == CargoRestriction.LiquidOnly);
            Assert.AreEqual(tanker.Definition.TankLiters, tanker.Fuel, 1e-9, "Depósito lleno.");
            StringAssert.StartsWith("EL ALTO MANDO ENTREGA LA PRIMERA CISTERNA DE COMBUSTIBLE (" + tanker.Callsign + ")", Latest("ENTREGA LA PRIMERA").Message);
            Minutes(SupplyChainState.AnalysisMinutes);
            ChainItem fuel = ChainOf(ItemKeys.Fuel);
            Assert.IsTrue(fuel.Charged);
            double perDay = 0;
            foreach (Outpost o in _outposts.Outposts)
            {
                OutpostUpkeepLine line = o.LineOf(Item(ItemKeys.Fuel));
                if (line != null) perDay += line.PerDay;
            }

            Assert.AreEqual(perDay, fuel.Demand, 1e-9);
            Minutes(1440);
            Assert.AreEqual(1, _fleet.Units.Count(u => u.Definition.Cargo == CargoRestriction.LiquidOnly), "Una sola cisterna entregada.");
        }

        [Test]
        public void StaffLowersTheBaseReserveOfItsTankerWhenTheOutpostRunsShort()
        {
            Form();
            Grant("unl.lines.diesel");
            Staffed(StaffDelegation.Supply);
            Until(() => _orders.Orders.Count(o => o.Kind == ConvoyKind.Fuel) == 6, 2 * LogisticsStaffState.CycleMinutes, "Órdenes de gasóleo a los seis puestos.");
            StandingRouteOrder pn = _orders.Orders.First(o => o.Kind == ConvoyKind.Fuel && o.Target.Sector != null && o.Target.Sector.Id == Pn);
            Assert.AreEqual(RouteOrderState.DefaultBaseReserve, pn.ReserveLiters, 1e-9);
            _eco.Base.SetAmount(Item(ItemKeys.Fuel), RouteOrderState.DefaultBaseReserve - 10);
            PnStock.SetAmount(Item(ItemKeys.Fuel), 0);
            Until(() => pn.ReserveLiters < RouteOrderState.DefaultBaseReserve - 1e-9, 3 * LogisticsStaffState.CycleMinutes, "La Jefatura baja la reserva de su cisterna.");
            Assert.AreEqual(RouteOrderState.DefaultBaseReserve - RouteOrderState.ReserveStep, pn.ReserveLiters, 1e-9);
            Assert.IsTrue(_staff.Diary.Any(e => e.Kind == StaffEntryKind.Adjust && e.Text.Contains("RESERVA DE GASÓLEO EN ORIGEN 200 L › 150 L. PN CON ")));
            Assert.GreaterOrEqual(pn.ReserveLiters, LogisticsStaffState.ReserveFloor);
        }

        // ---------------------------------------------------------------- Guardado y presentación

        [Test]
        public void SaveAndLoadKeepChainAndStaffWithIdenticalEvolution()
        {
            Form();
            Staffed(StaffDelegation.Supply, StaffDelegation.Means);
            Minutes(400);
            Run(new RequestLogisticsReportCommand());
            Minutes(2);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                SupplyChainState chain = load.Game.Context.Services.Get<SupplyChainState>();
                LogisticsStaffState staff = load.Game.Context.Services.Get<LogisticsStaffState>();
                Assert.IsTrue(chain.Started);
                Assert.AreEqual(_chain.Minute, chain.Minute);
                Assert.AreEqual(_chain.TotalReports, chain.TotalReports);
                Assert.AreEqual(_chain.Reports[0].Text, chain.Reports[0].Text);
                Assert.AreEqual(_chain.Readiness, chain.Readiness);
                Assert.IsTrue(staff.Delegated(StaffDelegation.Supply) && staff.Delegated(StaffDelegation.Means) && !staff.Delegated(StaffDelegation.Protection));
                CollectionAssert.AreEqual(_staff.Owned, staff.Owned);
                Assert.AreEqual(_staff.Diary.Count, staff.Diary.Count);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(1200);
                load.Game.Step(1200L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void ModelShowsTheChainAndTheStaffAndQueuesOrders()
        {
            var model = new SupplyChainModel();
            model.Refresh(_game);
            Assert.IsFalse(model.Visible);
            Form();
            Minutes(SupplyChainState.AnalysisMinutes);
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            Assert.AreEqual(8, model.Items.Count);
            StringAssert.StartsWith("ESTADO LOGÍSTICO VERDE", model.StatusText);
            ChainItemRow fuel = model.Items.First(r => r.Label == _eco.Catalog[Item(ItemKeys.Fuel)].Name);
            Assert.AreEqual("A CARGO DEL ALTO MANDO", fuel.DemandText);
            Assert.IsFalse(fuel.Charged);
            ChainItemRow rifle = model.Items.First(r => r.Label == ChainOf("box.762").Label);
            StringAssert.StartsWith("DEMANDA ", rifle.DemandText);
            StringAssert.Contains(" · MUELLE ", rifle.FlowText);
            StringAssert.StartsWith("EN CADENA ", rifle.StockText);
            Assert.IsFalse(model.StaffVisible);

            Staffed();
            model.Refresh(_game);
            Assert.IsTrue(model.StaffVisible);
            Assert.AreEqual(3, model.Delegations.Count);
            Assert.AreEqual("DELEGAR", model.Delegations[0].ActionText);
            StringAssert.StartsWith("JEFATURA DE LOGÍSTICA: 0 DE 3 COMPETENCIAS DELEGADAS", model.StaffText);
            SetStaffDelegationCommand toggle = SupplyChainModel.ToggleDelegation(_game, model.Delegations[0]);
            Assert.IsNotNull(toggle);
            _game.Step(1);
            Assert.AreEqual(StaffOrderResult.Done, toggle.Result);
            model.Refresh(_game);
            Assert.AreEqual("RETIRAR", model.Delegations[0].ActionText);
            Assert.AreEqual(1, model.Diary.Count);
            StringAssert.Contains("MANDO · EL MANDO DELEGA EN LA JEFATURA", model.Diary[0].Text);

            RequestLogisticsReportCommand report = SupplyChainModel.RequestReport(_game, model);
            Assert.IsNotNull(report);
            _game.Step(1);
            model.Refresh(_game);
            Assert.IsFalse(model.CanRequestReport);
            Assert.AreEqual("PARTE INMEDIATO EN REDACCIÓN", model.RequestBlock);
            Assert.IsNull(SupplyChainModel.RequestReport(_game, model));
            Minutes(1);
            model.Refresh(_game);
            Assert.AreEqual(1, model.Reports.Count);
            Assert.IsTrue(model.Reports[0].Immediate);
            StringAssert.StartsWith("PARTE INMEDIATO · DÍA 1 EN CURSO", model.Reports[0].Title);
        }

        [Test]
        public void ModelKeepsWhatItComposedUntilTheStaffIsAuthorized()
        {
            Form();
            Minutes(SupplyChainState.AnalysisMinutes);
            var model = new SupplyChainModel();
            model.Refresh(_game);
            string status = model.StatusText, demand = model.Items[0].DemandText;
            model.Refresh(_game);
            Assert.AreSame(status, model.StatusText, "Sin ciclo ni orden de por medio, el panel conserva lo que compuso.");
            Assert.AreSame(demand, model.Items[0].DemandText);
            Assert.IsFalse(model.StaffVisible);

            // Una autorización concedida fuera del minuto despliega la jefatura.
            Staffed();
            model.Refresh(_game);
            Assert.IsTrue(model.StaffVisible);
        }
    }
}
