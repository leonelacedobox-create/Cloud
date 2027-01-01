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
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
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
            Bind();
        }

        private void Bind()
        {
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
            // 0.0.91: el motivo se recalcula cada 10 minutos, pero solo se crea una cadena nueva si cambia.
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

        // ---------------------------------------------------------------- Textos compuestos (0.0.91)

        [Test]
        public void TheComposedChainPanelTextsSayWhatTheStringsSaid()
        {
            var t = new TextComposer(64);
            var values = new List<double> { 0, -0.0, -1, -0.04, 0.04, 0.05, 0.5, 0.96, 1, 1.04, 1.05, 2.25, 9.94, 9.95, 9.96, 10, 10.5, 99.5, 1234.56, 1e7, double.NaN, double.PositiveInfinity, double.NegativeInfinity };
            for (double v = -3; v < 40; v += 0.0731) values.Add(v);
            foreach (double v in values)
            {
                string at = v.ToString("R", CultureInfo.InvariantCulture);
                Assert.AreEqual("·" + SupplyChainSystem.Percent(v / 10), SupplyChainSystem.AddPercent(t.Begin().Add('·'), v / 10).ToString(), "porcentaje " + at);
                Assert.AreEqual("·" + ChainPanelCheck.OldDays(v), SupplyChainModel.AddDays(t.Begin().Add('·'), v).ToString(), "días " + at);
            }

            for (long m = -5; m < 3 * 1440; m++) Assert.AreEqual("·" + SupplyChainModel.Age(m), SupplyChainModel.AddAge(t.Begin().Add('·'), m).ToString(), "edad " + m);

            Form();
            Grant("unl.lines.diesel");
            Minutes(SupplyChainState.AnalysisMinutes + 1);
            int liquid = 0, discrete = 0, other = 0;
            foreach (ChainItem c in _chain.Items)
            {
                if (c.Liquid) liquid++;
                else if (c.Discrete) discrete++;
                else other++;
                foreach (double v in values) Assert.AreEqual("·" + SupplyChainSystem.Amount(_catalog, c, v * 37), SupplyChainSystem.AddAmount(t.Begin().Add('·'), c, v * 37).ToString(), c.Label + " · " + v);
            }

            Assert.Greater(liquid, 0);
            Assert.Greater(discrete, 0);
            Assert.Greater(liquid + discrete + other, 2);
            Assert.Throws<ArgumentNullException>(() => SupplyChainSystem.AddAmount(null, _chain.Items[0], 1));
            Assert.Throws<ArgumentNullException>(() => SupplyChainSystem.AddPercent(null, 1));
            Assert.Throws<ArgumentNullException>(() => SupplyChainModel.AddDays(null, 1));
            Assert.Throws<ArgumentNullException>(() => SupplyChainModel.AddAge(null, 1));
        }

        [Test]
        public void TheChainPanelComposesWhatItShowedAndKeepsTheStringsThatSayTheSame()
        {
            var check = new ChainPanelCheck();
            void Over(int minutes, int every, string where)
            {
                for (int left = minutes; left > 0; left -= every)
                {
                    Minutes(Math.Min(every, left));
                    check.Check(_game, where + " · " + _game.CurrentTime.TotalSeconds / 60);
                }
            }

            check.Check(_game, "sin cadena");
            Form();
            check.Check(_game, "en servicio");
            Over(SupplyChainState.AnalysisMinutes + 30, 7, "primer análisis");

            // La jefatura sin delegar, con el sostenimiento delegado, con un veto y una orden suspendida.
            Staffed();
            check.Check(_game, "jefatura sin delegar");
            Assert.AreEqual(StaffOrderResult.Done, Run(new SetStaffDelegationCommand(StaffDelegation.Supply, true)).Result);
            check.Check(_game, "sostenimiento delegado");
            Over(LogisticsStaffState.CycleMinutes + 1, 1, "altas de la jefatura");
            StandingRouteOrder deleted = _orders.Orders.First(o => _staff.Owns(o.Id));
            Assert.AreEqual(StandingOrderResult.Done, Run(new DeleteRouteOrderCommand(deleted.Id)).Result);
            Over(3 * LogisticsStaffState.CycleMinutes, 13, "veto");
            Assert.AreEqual(1, _staff.Vetoed.Count);
            Assert.AreEqual(StaffOrderResult.Done, Run(new SetStaffDelegationCommand(StaffDelegation.Protection, true)).Result);
            check.Check(_game, "protección delegada");

            // El gasóleo propio: el combustible a cargo de Base Central, en litros; un veto del gasóleo.
            Grant("unl.lines.diesel");
            Over(2 * LogisticsStaffState.CycleMinutes, 17, "gasóleo propio");
            StandingRouteOrder fuel = _orders.Orders.FirstOrDefault(o => o.Kind == ConvoyKind.Fuel && _staff.Owns(o.Id));
            if (fuel != null)
            {
                Assert.AreEqual(StandingOrderResult.Done, Run(new DeleteRouteOrderCommand(fuel.Id)).Result);
                Over(2 * LogisticsStaffState.CycleMinutes, 19, "veto del gasóleo");
            }

            // Un puesto sin cajas: rojo, consumo desatendido, eslabón crítico; el parte inmediato y los diarios.
            PnStock.SetAmount(Item("box.762"), 0);
            Over(240, 11, "puesto sin cajas");
            Assert.AreEqual(StaffOrderResult.Done, Run(new RequestLogisticsReportCommand()).Result);
            check.Check(_game, "parte en redacción");
            Minutes(1);
            check.Check(_game, "parte inmediato");
            for (int day = 0; day < 5; day++) Over(1440, 97, "jornada " + day);
            Assert.AreEqual(SupplyChainModel.ReportLines, check.Model.Reports.Count);
            Assert.AreEqual(SupplyChainModel.DiaryLines, check.Model.Diary.Count);

            // Los totales de la Jefatura, cada uno con su cifra y en singular: una orden propia, un ajuste, una negativa.
            JsonObject saved = _staff.CaptureState();
            JsonArray owned = saved.GetArray("owned", true);
            Assert.Greater(owned.Count, 1, "La Jefatura tiene órdenes propias.");
            void Totals(int orders, int adjust, int policies, int vehicles, int refused, int keep, string where)
            {
                JsonObject state = JsonReader.ParseObject(JsonWriter.Write(saved));
                state.Set("orders", orders).Set("adjust", adjust).Set("policyChanges", policies).Set("vehicles", vehicles).Set("refused", refused);
                var mine = new JsonArray();
                for (int i = 0; i < keep; i++) mine.Add(owned[i].AsInt());
                state.Set("owned", mine);
                _staff.RestoreState(state, null);
                check.Check(_game, where);
                StringAssert.Contains(keep == 1 ? " · 1 ORDEN PROPIA" : " · " + keep + " ÓRDENES PROPIAS", check.Model.StaffText, where);
            }

            Totals(1, 1, 1, 1, 1, 1, "totales en singular");
            StringAssert.Contains("1 AJUSTE · 1 POLÍTICA · 1 ALTA DE VEHÍCULO · 1 NEGATIVA", check.Model.StaffTotalsText);
            Totals(2, 3, 4, 5, 6, 2, "totales distintos");
            StringAssert.Contains("2 ALTAS DE ORDEN · 3 AJUSTES · 4 POLÍTICAS · 5 ALTAS DE VEHÍCULO · 6 NEGATIVAS", check.Model.StaffTotalsText);

            string[] required =
            {
                "oculto", "sin reparto", "reparto", "un parte", "varios partes", "puesto comprometido", "crítico", "sin crítico",
                "a cargo del alto mando", "con muelle", "sin muelle", "desatendido", "eslabón débil", "débil y crítico", "sin eslabón débil",
                "cadena en días", "litros", "enteros", "parte inmediato", "parte diario", "parte en redacción", "sin jefatura", "jefatura",
                "sin vetos", "un veto", "varios vetos", "veto del gasóleo", "ahora", "minutos", "horas", "partes desplazados", "diario desplazado",
                "forma nueva",
            };
            foreach (string r in required) Assert.IsTrue(check.Seen.Contains(r), "Sin pasar por «" + r + "»: " + string.Join(", ", check.Seen.OrderBy(x => x)));
            Assert.Greater(check.Checks, 150);
            Assert.Greater(check.Kept, 2000, "Lo que dice lo mismo conserva su cadena.");
            Assert.Greater(check.Shifted, 10, "Los partes y las anotaciones que bajan de fila conservan su cadena.");
            Assert.Greater(check.Reused, 1000, "Las filas se reutilizan.");
        }

        [Test]
        public void TheChainPanelNamesEachVetoWithTheCatalogOfItsGame()
        {
            var model = new SupplyChainModel();
            Form();
            Staffed(StaffDelegation.Supply);
            Minutes(LogisticsStaffState.CycleMinutes + 1);
            StandingRouteOrder deleted = _orders.Orders.First(o => _staff.Owns(o.Id));
            Assert.AreEqual(StandingOrderResult.Done, Run(new DeleteRouteOrderCommand(deleted.Id)).Result);
            Minutes(3 * LogisticsStaffState.CycleMinutes);
            Assert.AreEqual(1, _staff.Vetoed.Count);
            string key = _staff.Vetoed[0];
            int bar = key.LastIndexOf('|');
            string target = bar > 0 ? key.Substring(0, bar) : key;
            RouteNodeDefinition node;
            Assert.IsTrue(_catalog.RouteNodes.TryGet(target, out node), target);
            model.Refresh(_game);
            StringAssert.Contains(node.Callsign + " · ", model.VetoText);
            JsonObject saved = _staff.CaptureState();

            // Otra partida con otro catálogo, en el que el mismo nodo lleva otro indicativo: el mismo panel dice el nuevo.
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.RouteNodes));
            JsonArray entries = doc.GetArray("entries");
            for (int i = 0; i < entries.Count; i++)
            {
                JsonObject o = entries[i].AsObject();
                if (o.GetString("id", string.Empty) == target) o.Set("callsign", "ZZT");
            }

            src.Set(CatalogDocuments.RouteNodes, JsonWriter.Write(doc));

            // El indicativo de un puesto es el de su sector: el sector también lo cambia.
            JsonObject sectors = JsonReader.ParseObject(src.Get(CatalogDocuments.Sectors));
            JsonArray list = sectors.GetArray("entries");
            for (int i = 0; i < list.Count; i++)
            {
                JsonObject o = list[i].AsObject();
                if (o.GetString("callsign", string.Empty) == node.Callsign) o.Set("callsign", "ZZT");
            }

            src.Set(CatalogDocuments.Sectors, JsonWriter.Write(sectors));
            _game.Dispose();
            _game = GameComposition.CreateGame(TestGames.Config(), null, GameCatalog.Load(src));
            _game.Start();
            Bind();
            Form();
            Staffed();
            _staff.RestoreState(saved, null);
            Assert.IsTrue(_staff.IsVetoed(key));
            model.Refresh(_game);
            var fresh = new SupplyChainModel();
            fresh.Refresh(_game);
            Assert.AreEqual(fresh.VetoText, model.VetoText);
            StringAssert.Contains("ZZT · ", model.VetoText);
        }

        [Test]
        public void TheChainPanelRecomposesWithoutAllocatingWhenWhatItSaysHoldsStill()
        {
            var model = new SupplyChainModel();
            RouteNetworkState network = _game.Context.Services.Get<RouteNetworkState>();
            void HoldsStill(string where)
            {
                model.Refresh(_game);
                model.Refresh(_game);
                Dictionary<string, string> before = PanelTexts.Of(model, 4);
                List<object> rows = model.Items.Cast<object>().Concat(model.Reports).Concat(model.Delegations).Concat(model.Diary).ToList();
                int compositions = model.Compositions, revision = model.StructureRevision;
                long bytes = 0;
                for (int i = 0; i < 200; i++)
                {
                    network.RaiseActivity(network.Edges[0], 1e-12);
                    long start = GC.GetAllocatedBytesForCurrentThread();
                    model.Refresh(_game);
                    bytes += GC.GetAllocatedBytesForCurrentThread() - start;
                }

                Assert.AreEqual(compositions + 200, model.Compositions, where + ": recompone en cada refresco.");
                Assert.AreEqual(revision, model.StructureRevision, where);
                Dictionary<string, string> now = PanelTexts.Of(model, 4);
                Assert.AreEqual(before.Count, now.Count, where);
                foreach (KeyValuePair<string, string> text in before) Assert.AreSame(text.Value, now[text.Key], where + " · " + text.Key);
                CollectionAssert.AreEqual(rows, model.Items.Cast<object>().Concat(model.Reports).Concat(model.Delegations).Concat(model.Diary).ToList(), where + ": las mismas filas.");
                Assert.Less(bytes, 64, where + ": sin reservas al recomponer lo que dice lo mismo: " + bytes + " B en 200 recomposiciones.");
            }

            Form();
            HoldsStill("en servicio");
            Minutes(SupplyChainState.AnalysisMinutes + 1);
            HoldsStill("tras el primer análisis");
            Staffed(StaffDelegation.Supply, StaffDelegation.Protection);
            Minutes(LogisticsStaffState.CycleMinutes + 1);
            Assert.AreEqual(StandingOrderResult.Done, Run(new DeleteRouteOrderCommand(_orders.Orders.First(o => _staff.Owns(o.Id)).Id)).Result);
            Minutes(3 * LogisticsStaffState.CycleMinutes);
            Assert.AreEqual(1, _staff.Vetoed.Count);
            HoldsStill("con la jefatura, un veto y su diario");
            Grant("unl.lines.diesel");
            PnStock.SetAmount(Item("box.762"), 0);
            Minutes(240);
            Assert.AreEqual(StaffOrderResult.Done, Run(new RequestLogisticsReportCommand()).Result);
            Minutes(1441);
            Assert.AreEqual(LogisticsReadiness.Red, _chain.Readiness);
            HoldsStill("en rojo, con gasóleo propio y partes");
        }
    }

    /// <summary>
    /// Comprobación del panel de la cadena de suministro al recomponer (0.0.91): dice lo mismo que un panel recién creado y que
    /// las cadenas de antes, conserva la cadena de lo que dice lo mismo, reutiliza las filas, y el parte o la anotación que baja
    /// de fila sigue siendo la misma cadena. La forma cambia cuando cambia la de antes.
    /// </summary>
    internal sealed class ChainPanelCheck
    {
        private Dictionary<string, string> _last;
        private string _lastShape;
        private int _lastRevision;
        private readonly List<string> _titles = new List<string>();
        private readonly List<string> _notes = new List<string>();
        public int Checks;
        public int Kept;
        public int Changed;
        public int Shifted;
        public int Reused;
        public readonly HashSet<string> Seen = new HashSet<string>();

        public SupplyChainModel Model { get; } = new SupplyChainModel();

        public void Check(GameManager game, string where)
        {
            Model.Refresh(game);
            var fresh = new SupplyChainModel();
            fresh.Refresh(game);
            Assert.AreEqual(fresh.Visible, Model.Visible, where);
            if (!Model.Visible)
            {
                Seen.Add("oculto");
                _last = null;
                return;
            }

            Dictionary<string, string> now = PanelTexts.Of(Model, 4);
            PanelTexts.AreEqual(PanelTexts.Of(fresh, 4), now, where + " (recién creado) ");
            AsBefore(game, where);
            PanelTexts.Kept(_last, now, where + " ", ref Kept, ref Changed);
            Lines(_titles, Model.Reports.Select(r => r.Title).ToList(), where + " · partes", "partes desplazados");
            Lines(_notes, Model.Diary.Select(d => d.Text).ToList(), where + " · diario", "diario desplazado");
            Same(_items, Model.Items, where + " · artículos");
            Same(_reports, Model.Reports, where + " · partes");
            Same(_delegations, Model.Delegations, where + " · competencias");
            Same(_diary, Model.Diary, where + " · diario");
            _items.Clear();
            _items.AddRange(Model.Items);
            _reports.Clear();
            _reports.AddRange(Model.Reports);
            _delegations.Clear();
            _delegations.AddRange(Model.Delegations);
            _diary.Clear();
            _diary.AddRange(Model.Diary);
            _last = now;
            Checks++;
        }

        private readonly List<ChainItemRow> _items = new List<ChainItemRow>();
        private readonly List<ChainReportRow> _reports = new List<ChainReportRow>();
        private readonly List<StaffDelegationRow> _delegations = new List<StaffDelegationRow>();
        private readonly List<StaffDiaryRow> _diary = new List<StaffDiaryRow>();

        private void Same<T>(List<T> before, IReadOnlyList<T> now, string where) where T : class
        {
            for (int i = 0; i < before.Count && i < now.Count; i++)
            {
                Assert.AreSame(before[i], now[i], where + " [" + i + "]: la fila se reutiliza.");
                Reused++;
            }
        }

        private void Lines(List<string> before, List<string> now, string where, string moved)
        {
            for (int i = 0; i < now.Count; i++)
            {
                bool equal = false, same = false, elsewhere = false;
                for (int j = 0; j <= i && j < before.Count; j++)
                {
                    if (before[j] != now[i]) continue;
                    equal = true;
                    if (!ReferenceEquals(before[j], now[i])) continue;
                    same = true;
                    elsewhere = j != i;
                }

                if (!equal) continue;
                Assert.IsTrue(same, where + " [" + i + "]: lo que ya estaba conserva su cadena: " + now[i]);
                if (elsewhere)
                {
                    Shifted++;
                    Seen.Add(moved);
                }
            }

            before.Clear();
            before.AddRange(now);
        }

        private static void Eq(string old, string now, string where) => Assert.AreEqual(old, now, where);

        /// <summary>Los días de demanda del panel antes de componerlos (0.0.90), tal cual.</summary>
        public static string OldDays(double days) => days.ToString(days >= 10 ? "0" : "0.#", CultureInfo.InvariantCulture) + (Math.Abs(days - 1) < 1e-9 ? " DÍA" : " DÍAS");

        private static string PerDay(SupplyChainState chain, ChainItem c, double perDay) => SupplyChainSystem.Amount(chain.Catalog, c, perDay) + "/DÍA";

        private static string Share(long part, long total) => SupplyChainSystem.Percent(total > 0 ? (double)part / total : 0);

        private static string VetoList(LogisticsStaffState staff)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < staff.Vetoed.Count; i++)
            {
                string key = staff.Vetoed[i];
                int bar = key.LastIndexOf('|');
                string target = bar > 0 ? key.Substring(0, bar) : key;
                bool fuel = bar > 0 && key.Substring(bar + 1) == "F";
                string callsign = target;
                RouteNodeDefinition node;
                if (staff.Catalog.RouteNodes.TryGet(target, out node)) callsign = node.Callsign;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(callsign).Append(fuel ? " · GASÓLEO" : " · PALÉS");
            }

            return sb.ToString();
        }

        /// <summary>Las cadenas del panel antes de componerlas (0.0.90), tal cual.</summary>
        private void AsBefore(GameManager game, string where)
        {
            SupplyChainModel m = Model;
            SimulationContext context = game.Context;
            SupplyChainState chain = context.Services.Get<SupplyChainState>();
            Eq("ESTADO LOGÍSTICO " + SupplyChainState.Label(chain.Readiness) + (chain.ReadinessText.Length > 0 ? ": " + chain.ReadinessText : string.Empty), m.StatusText, where + " · estado");
            long total = chain.GreenMinutes + chain.AmberMinutes + chain.RedMinutes;
            Eq(total > 0
                ? "EN CAMPAÑA: VERDE " + Share(chain.GreenMinutes, total) + " · ÁMBAR " + Share(chain.AmberMinutes, total) + " · ROJO " + Share(chain.RedMinutes, total)
                  + " · " + chain.TotalReports + (chain.TotalReports == 1 ? " PARTE" : " PARTES")
                : "EN CAMPAÑA: CADENA EN SERVICIO DESDE ESTE MINUTO", m.ShareText, where + " · reparto");
            Seen.Add(total > 0 ? "reparto" : "sin reparto");
            if (total > 0) Seen.Add(chain.TotalReports == 1 ? "un parte" : chain.TotalReports > 1 ? "varios partes" : "sin partes");
            Eq((chain.WorstOutpost.Length > 0 ? "PUESTO MÁS COMPROMETIDO: " + chain.WorstOutpost + " (" + OutpostSystem.Days(chain.WorstDays) + ")" : "SIN PUESTOS EN SOSTENIMIENTO")
               + (chain.Isolated > 0 ? " · " + chain.Isolated + (chain.Isolated == 1 ? " PUESTO AISLADO" : " PUESTOS AISLADOS") : string.Empty), m.WorstText, where + " · puesto");
            Seen.Add(chain.WorstOutpost.Length > 0 ? "puesto comprometido" : "sin puestos");
            if (chain.Isolated > 0) Seen.Add("aislado");
            ChainItem critical = chain.CriticalItem;
            Eq(critical != null ? "ESLABÓN CRÍTICO: " + SupplyChainSystem.WeakText(critical) : "SIN ESLABÓN CRÍTICO", m.CriticalText, where + " · crítico");
            Seen.Add(critical != null ? "crítico" : "sin crítico");
            Assert.AreEqual(chain.Readiness, m.Readiness, where);
            Assert.AreEqual(chain.Readiness != LogisticsReadiness.Green, m.Alert, where);
            Assert.AreEqual(!chain.ReportRequested, m.CanRequestReport, where);
            Eq(chain.ReportRequested ? "PARTE INMEDIATO EN REDACCIÓN" : string.Empty, m.RequestBlock, where);
            if (chain.ReportRequested) Seen.Add("parte en redacción");

            Assert.AreEqual(chain.Items.Count, m.Items.Count, where);
            for (int i = 0; i < chain.Items.Count; i++)
            {
                ChainItem c = chain.Items[i];
                ChainItemRow row = m.Items[i];
                string at = where + " · " + c.Label;
                Assert.AreSame(c.Label, row.Label, at);
                Assert.AreEqual(c.Charged, row.Charged, at);
                Assert.AreEqual(c.Palletized, row.Palletized, at);
                Assert.AreEqual(c.Critical, row.Critical, at);
                for (int s = 0; s < row.Coverage.Length; s++) Assert.AreEqual(Math.Max(0, Math.Min(1, c.Coverage((ChainStage)s))), row.Coverage[s], at);
                bool weak = c.Charged && c.Coverage(c.Weakest) < SupplyChainState.WeakCoverage;
                Assert.AreEqual(weak, row.Weak, at);
                if (!c.Charged)
                {
                    Eq("A CARGO DEL ALTO MANDO", row.DemandText, at);
                    Eq("FÁBRICA " + PerDay(chain, c, c.MadePerDay) + " · SIN REPOSICIÓN DESDE BASE CENTRAL", row.FlowText, at);
                    Eq("SIN ESLABÓN DÉBIL: LO REPONE EL ALTO MANDO", row.WeakText, at);
                    Seen.Add("a cargo del alto mando");
                }
                else
                {
                    Eq("DEMANDA " + PerDay(chain, c, c.Demand), row.DemandText, at);
                    var sb = new StringBuilder("FÁBRICA ").Append(PerDay(chain, c, c.MadePerDay));
                    if (c.Palletized) sb.Append(" · MUELLE ").Append(PerDay(chain, c, c.PalletizedPerDay));
                    sb.Append(" · ENTREGA ").Append(PerDay(chain, c, c.DeliveredPerDay)).Append(" · CONSUMO ").Append(PerDay(chain, c, c.ConsumedPerDay));
                    if (c.UnmetPerDay > 1e-9) sb.Append(" · DESATENDIDO ").Append(PerDay(chain, c, c.UnmetPerDay));
                    Eq(sb.ToString(), row.FlowText, at);
                    Eq(weak || c.Critical ? "ESLABÓN DÉBIL: " + SupplyChainSystem.WeakText(c) + (c.Critical ? " · CRÍTICO" : string.Empty) : "SIN ESLABÓN DÉBIL", row.WeakText, at);
                    Seen.Add(c.Palletized ? "con muelle" : "sin muelle");
                    if (c.UnmetPerDay > 1e-9) Seen.Add("desatendido");
                    Seen.Add(weak || c.Critical ? (c.Critical ? "débil y crítico" : "eslabón débil") : "sin eslabón débil");
                }

                Eq("EN CADENA " + SupplyChainSystem.Amount(chain.Catalog, c, c.Inventory)
                   + (c.Charged && c.Demand > 1e-9 ? " (" + OldDays(c.PipelineDays) + ")" : string.Empty)
                   + ": BASE " + SupplyChainSystem.Amount(chain.Catalog, c, c.AtBase) + " · DEPÓSITOS " + SupplyChainSystem.Amount(chain.Catalog, c, c.AtDepots)
                   + " · EN RUTA " + SupplyChainSystem.Amount(chain.Catalog, c, c.InTransit) + " · PUESTOS " + SupplyChainSystem.Amount(chain.Catalog, c, c.AtOutposts), row.StockText, at);
                if (c.Charged && c.Demand > 1e-9) Seen.Add("cadena en días");
                Seen.Add(c.Liquid ? "litros" : c.Discrete ? "enteros" : "decimales");
            }

            int n = Math.Min(SupplyChainModel.ReportLines, chain.Reports.Count);
            Assert.AreEqual(n, m.Reports.Count, where);
            for (int i = 0; i < n; i++)
            {
                DailyLogisticsReport r = chain.Reports[i];
                ChainReportRow row = m.Reports[i];
                Assert.AreEqual(r.Day, row.Day, where);
                Assert.AreEqual(r.Immediate, row.Immediate, where);
                Assert.AreEqual(r.Readiness, row.Readiness, where);
                Eq(r.Immediate
                    ? "PARTE INMEDIATO · DÍA " + r.Day + " EN CURSO · " + SupplyChainState.Label(r.Readiness)
                    : "PARTE N.º " + r.Day + " · " + SupplyChainState.Label(r.Readiness) + " · VERDE " + SupplyChainSystem.Percent(r.GreenShare) + " DEL DÍA", row.Title, where + " · parte " + i);
                Assert.AreSame(r.Text, row.Text, where);
                Seen.Add(r.Immediate ? "parte inmediato" : "parte diario");
            }

            LogisticsStaffState staff;
            bool visible = context.Services.TryGet(out staff) && LogisticsStaffSystem.IsUnlocked(context);
            Assert.AreEqual(visible, m.StaffVisible, where);
            Seen.Add(visible ? "jefatura" : "sin jefatura");
            if (!visible)
            {
                Assert.AreEqual(0, m.Delegations.Count, where);
                Assert.AreEqual(0, m.Diary.Count, where);
                Eq(string.Empty, m.StaffText, where);
                Eq(string.Empty, m.StaffTotalsText, where);
                Eq(string.Empty, m.VetoText, where);
            }
            else
            {
                int count = (int)StaffDelegation.Means + 1;
                Assert.AreEqual(count, m.Delegations.Count, where);
                for (int i = 0; i < count; i++)
                {
                    var d = (StaffDelegation)i;
                    StaffDelegationRow row = m.Delegations[i];
                    Assert.AreEqual(d, row.Delegation, where);
                    Eq(LogisticsStaffState.Label(d), row.Label, where);
                    Eq(LogisticsStaffState.Scope(d), row.Scope, where);
                    Assert.AreEqual(staff.Delegated(d), row.Delegated, where);
                    Assert.IsTrue(row.CanToggle, where);
                    Eq(row.Delegated ? "RETIRAR" : "DELEGAR", row.ActionText, where);
                }

                Eq(LogisticsStaffState.Callsign + ": " + staff.DelegatedCount + " DE " + count + " COMPETENCIAS DELEGADAS · " + staff.Owned.Count
                   + (staff.Owned.Count == 1 ? " ORDEN PROPIA" : " ÓRDENES PROPIAS"), m.StaffText, where + " · jefatura");
                Eq("EN CAMPAÑA: " + staff.TotalOrders + (staff.TotalOrders == 1 ? " ALTA DE ORDEN · " : " ALTAS DE ORDEN · ") + staff.TotalAdjustments
                   + (staff.TotalAdjustments == 1 ? " AJUSTE · " : " AJUSTES · ") + staff.TotalPolicies + (staff.TotalPolicies == 1 ? " POLÍTICA · " : " POLÍTICAS · ")
                   + staff.TotalVehicles + (staff.TotalVehicles == 1 ? " ALTA DE VEHÍCULO · " : " ALTAS DE VEHÍCULO · ") + staff.TotalRefused
                   + (staff.TotalRefused == 1 ? " NEGATIVA" : " NEGATIVAS"), m.StaffTotalsText, where + " · totales");
                Eq(staff.Vetoed.Count == 0 ? "SIN VETOS DEL MANDO" : "VETOS DEL MANDO: " + VetoList(staff), m.VetoText, where + " · vetos");
                Seen.Add(staff.Vetoed.Count == 0 ? "sin vetos" : staff.Vetoed.Count == 1 ? "un veto" : "varios vetos");
                if (staff.Vetoed.Any(v => v.EndsWith("|F", StringComparison.Ordinal))) Seen.Add("veto del gasóleo");
                int lines = Math.Min(SupplyChainModel.DiaryLines, staff.Diary.Count);
                Assert.AreEqual(lines, m.Diary.Count, where);
                for (int i = 0; i < lines; i++)
                {
                    StaffEntry e = staff.Diary[i];
                    Assert.AreEqual(e.Kind, m.Diary[i].Kind, where);
                    long age = staff.Minute - e.Minute;
                    Eq(SupplyChainModel.Age(age) + " · " + SupplyChainModel.KindLabel(e.Kind) + " · " + e.Text, m.Diary[i].Text, where + " · diario " + i);
                    Seen.Add(age <= 0 ? "ahora" : age < 60 ? "minutos" : "horas");
                }
            }

            string shape = m.Items.Count + "|" + m.Reports.Count + "|" + (m.StaffVisible ? 1 : 0) + "|" + m.Diary.Count + "|" + chain.TotalReports;
            if (_lastShape != null)
            {
                Assert.AreEqual(_lastRevision + (shape == _lastShape ? 0 : 1), m.StructureRevision, where + " · forma " + _lastShape + " → " + shape);
                if (shape != _lastShape) Seen.Add("forma nueva");
            }

            _lastShape = shape;
            _lastRevision = m.StructureRevision;
        }
    }
}
