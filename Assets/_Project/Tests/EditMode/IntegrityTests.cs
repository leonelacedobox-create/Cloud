using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Orders;
using Retaguardia.Logistics.Routes;
using Retaguardia.Progression.Staff;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;
using Retaguardia.Simulation.Integrity;

namespace Retaguardia.Tests
{
    /// <summary>0.0.89: inspección de integridad, custodia de la carga en ruta y órdenes hostiles rechazadas.</summary>
    public sealed class IntegrityTests
    {
        private GameManager _game;
        private ConvoyState _convoys;
        private FleetState _fleet;
        private EconomyState _eco;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            Bind();
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private void Bind()
        {
            _convoys = _game.Context.Services.Get<ConvoyState>();
            _fleet = _game.Context.Services.Get<FleetState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _tps = _game.Config.TicksPerSecond;
        }

        private void Minutes(int minutes) => _game.Step((long)minutes * _tps);

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private ItemId Item(string key) => _eco.Catalog.Require(key);

        private void Form()
        {
            _game.Context.Services.Get<UnlockState>().GrantSilently(RouteNetworkState.Unlock);
            Minutes(1);
            Assert.IsTrue(_fleet.Issued);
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

        private int Count(string fragment)
        {
            int n = 0;
            for (int i = 0; i < _game.Log.Count; i++)
            {
                if (_game.Log[i].Message.Contains(fragment)) n++;
            }

            return n;
        }

        /// <summary>
        /// Convoy de seis palés de 7.62 y dos de 9 mm a Puente Norte con el camión de dotación. Sin sostenimiento de los
        /// puestos salvo en las pruebas que guardan: los modificadores de prueba no viajan en el guardado.
        /// </summary>
        private Convoy Dispatch(bool noUpkeep = true)
        {
            if (noUpkeep) TestGames.NoUpkeep(_game);
            Form();
            _eco.Base.SetAmount(Item("plt.762"), 6);
            _eco.Base.SetAmount(Item("plt.9mm"), 2);
            _eco.Base.SetAmount(Item(ItemKeys.EmptyPallet), 0);
            var cmd = Run(new DispatchConvoyCommand("sec.north_bridge", new[] { _fleet.Find("TTE-01").Serial }, new[] { ("plt.762", 6.0), ("plt.9mm", 2.0) }));
            Assert.AreEqual(ConvoyOrderResult.Done, cmd.Result);
            return _convoys.Find(cmd.Number);
        }

        private sealed class Participant : IIntegrityParticipant
        {
            private readonly Action<IntegrityInspection> _inspect;

            public Participant(string key, Action<IntegrityInspection> inspect)
            {
                IntegrityKey = key;
                _inspect = inspect;
            }

            public string IntegrityKey { get; }

            public void Inspect(IntegrityInspection inspection) => _inspect(inspection);
        }

        // ---------------------------------------------------------------- Inspección

        [Test]
        public void InspectionCountsChecksFaultsAndCapsTheFindings()
        {
            var i = new IntegrityInspection();
            Assert.IsTrue(i.Finite("A", 1));
            Assert.IsFalse(i.Finite("A", double.NaN));
            Assert.IsFalse(i.NonNegative("B", -1));
            Assert.IsTrue(i.NonNegative("B", -1e-9), "Dentro de la tolerancia.");
            Assert.IsFalse(i.Positive("C", 0));
            Assert.IsTrue(i.Within("D", 5, 0, double.PositiveInfinity), "Un máximo infinito no limita.");
            Assert.IsFalse(i.Within("D", 5, 0, 4));
            Assert.IsTrue(i.Balanced("E", 1000, 1000.0005), "Tolerancia relativa.");
            Assert.IsFalse(i.Balanced("E", 10, 11));
            Assert.IsFalse(i.That("F", false, "DUPLICADO"));
            Assert.AreEqual(19, i.Checks);
            Assert.AreEqual(6, i.Faults);
            Assert.IsFalse(i.Clean);
            Assert.AreEqual("A NO FINITO (NAN)", i.Findings[0]);
            Assert.AreEqual("B NEGATIVO (-1)", i.Findings[1]);
            Assert.AreEqual("C NO POSITIVO (0)", i.Findings[2]);
            Assert.AreEqual("D FUERA DE RANGO (5 EN 0–4)", i.Findings[3]);
            Assert.AreEqual("E NO CUADRA (10 FRENTE A 11)", i.Findings[4]);
            Assert.AreEqual("F DUPLICADO", i.Findings[5]);

            for (int k = 0; k < 100; k++) i.Fault("G", "X");
            Assert.AreEqual(106, i.Faults);
            Assert.AreEqual(IntegrityInspection.MaxFindings, i.Findings.Count, "Las constancias se recortan; el recuento no.");
            i.Reset();
            Assert.IsTrue(i.Clean);
            Assert.AreEqual(0, i.Checks);
            Assert.AreEqual(0, i.Findings.Count);
        }

        [Test]
        public void InspectionVisitsParticipantsInOrderAndSurvivesOneThatThrows()
        {
            var services = new object[]
            {
                "NO PARTICIPA",
                new Participant("test.roto", _ => throw new InvalidOperationException("ESTADO CORRUPTO")),
                new Participant("test.sano", i => i.NonNegative("EXISTENCIA", -3)),
            };

            IntegrityInspection inspection = IntegrityInspection.Run(services);
            Assert.AreEqual(2, inspection.Participants);
            Assert.AreEqual(2, inspection.Faults);
            Assert.AreEqual("test.roto: INSPECCIÓN INTERRUMPIDA InvalidOperationException: ESTADO CORRUPTO", inspection.Findings[0]);
            Assert.AreEqual("test.sano: EXISTENCIA NEGATIVO (-3)", inspection.Findings[1]);
            Assert.AreEqual(1, inspection.FaultsByScope["test.roto"]);
            Assert.AreEqual(1, inspection.FaultsByScope["test.sano"]);
            Assert.AreEqual(string.Empty, inspection.Scope);
        }

        [Test]
        public void LabelsJoinTheirPartsOnlyWhenWritten()
        {
            Assert.AreEqual("CONVOY 12 CARGA", new IntegrityLabel("CONVOY", 12, "CARGA").ToString());
            Assert.AreEqual("PARQUE TTE 3", new IntegrityLabel("PARQUE", "TTE", 3).ToString());
            Assert.AreEqual("VUELO 4", new IntegrityLabel("VUELO", 4).ToString());
            Assert.AreEqual("A C", new IntegrityLabel("A", null, "C").ToString());
            IntegrityLabel plain = "EXISTENCIAS";
            Assert.AreEqual("EXISTENCIAS", plain.ToString());
        }

        // ---------------------------------------------------------------- Vigilancia horaria

        [Test]
        public void CampaignIsInspectedEveryHourAndACleanInspectionIsSilent()
        {
            IntegrityState state = _game.Context.Services.Get<IntegrityState>();
            Minutes(125);
            Assert.GreaterOrEqual(state.Runs, 2);
            Assert.LessOrEqual(state.Runs, 3);
            Assert.IsTrue(state.Clean, state.FirstFault);
            Assert.AreEqual(0, state.TotalFaults);
            Assert.IsNotNull(state.Last);
            Assert.GreaterOrEqual(state.Last.Participants, 8, "Existencias, contadores, convoyes, puente aéreo, parque, guarniciones, sectores y modificadores.");
            Assert.Greater(state.Last.Checks, 100);
            Assert.AreEqual(0, Count("INSPECCIÓN DE INTEGRIDAD:"), "Sin faltas, la inspección no ocupa la radio.");
        }

        [Test]
        public void TamperedCustodyIsCaughtAndReportedOnTheRadio()
        {
            Convoy c = Dispatch();
            Until(() => c.Phase == ConvoyPhase.Outbound, 40, "El convoy sale.");
            Assert.IsTrue(IntegrityInspection.Run(_game.Context.Services.All).Clean, "En ruta, la custodia cuadra.");

            // Una partida manipulada anota tres palés cargados que no van a bordo: carga duplicada en ruta.
            JsonObject saved = _convoys.CaptureState();
            JsonArray load = saved.GetObject("custody").GetArray("load");
            load.Add(new JsonObject().Set("item", "plt.762").Set("amount", 3.0));
            _convoys.RestoreState(saved, new RestoreContext(_game.Context));
            IntegrityInspection inspection = IntegrityInspection.Run(_game.Context.Services.All);
            Assert.AreEqual(1, inspection.Faults, string.Join(" | ", inspection.Findings));
            Assert.AreEqual("log.convoys: CONVOYES CUSTODIA plt.762 NO CUADRA (9 FRENTE A 6)", inspection.Findings[0]);

            IntegrityState state = _game.Context.Services.Get<IntegrityState>();
            int runs = state.Runs;
            Until(() => state.Runs > runs, 61, "Inspección de la hora siguiente.");
            Assert.IsFalse(state.Clean);
            StringAssert.Contains("NO CUADRA", state.FirstFault);
            LogEntry report = _game.Log.FindLatestContaining("INSPECCIÓN DE INTEGRIDAD: 1 FALTA EN ");
            Assert.IsTrue(report.IsValid);
            Assert.AreEqual(Precedence.Priority, report.Precedence);
            StringAssert.Contains("LOG.CONVOYS: CONVOYES CUSTODIA PLT.762 NO CUADRA (9 FRENTE A 6)", report.Message);
        }

        [Test]
        public void ACleanInspectionAllocatesNothing()
        {
            Convoy c = Dispatch();
            Until(() => c.Phase == ConvoyPhase.Outbound, 40, "El convoy sale.");
            _game.Context.Modifiers.SetSource("test.integrity", new[] { new StatModifier("storage.cap.bulk", ModifierKind.Percent, 0.1) });
            IntegrityState state = _game.Context.Services.Get<IntegrityState>();
            var services = _game.Context.Services.All;
            for (int i = 0; i < 3; i++) state.Run(services, 10_000 + i);

            // Un contador y una fuente de modificadores dados de alta entre dos inspecciones no obligan a rehacer nada al inspeccionar.
            long bytes = 0;
            for (int i = 0; i < 20; i++)
            {
                _game.Context.Counters.Add("test.integrity." + i, 1);
                _game.Context.Modifiers.SetSource("test.integrity." + i, new[] { new StatModifier("storage.cap.bulk", ModifierKind.Percent, 0.01) });
                long before = GC.GetAllocatedBytesForCurrentThread();
                state.Run(services, 20_000 + i);
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
            }

            Assert.IsTrue(state.Last.Clean, string.Join(" · ", state.Last.Findings));
            Assert.Greater(state.Last.Checks, 100);
            Assert.AreEqual(0, bytes, "La inspección horaria sin faltas no asigna memoria (0.0.89).");
        }

        [Test]
        public void AFaultyInspectionHoldsAnImmediateNoticeUntilTheNextCleanOne()
        {
            Convoy c = Dispatch();
            Until(() => c.Phase == ConvoyPhase.Outbound, 40, "El convoy sale.");
            var tray = new NoticeTrayModel();
            tray.Refresh(_game);
            Assert.IsFalse(tray.All.Any(r => r.Kind.Source == Data.Definitions.NoticeSources.IntegrityFault), "Sin faltas no hay aviso.");

            JsonObject clean = _convoys.CaptureState();
            JsonObject tampered = _convoys.CaptureState();
            tampered.GetObject("custody").GetArray("load").Add(new JsonObject().Set("item", "plt.762").Set("amount", 3.0));
            _convoys.RestoreState(tampered, new RestoreContext(_game.Context));
            IntegrityState state = _game.Context.Services.Get<IntegrityState>();
            int runs = state.Runs;
            Until(() => state.Runs > runs, 61, "Inspección de la hora siguiente.");
            tray.Refresh(_game);
            NoticeRow notice = tray.All.Single(r => r.Kind.Source == Data.Definitions.NoticeSources.IntegrityFault);
            Assert.AreEqual("ntc.integrity", notice.Kind.Id);
            Assert.AreEqual(Data.Definitions.NoticeLevel.Immediate, notice.Kind.Level);
            Assert.AreEqual("EN CURSO", notice.State);
            Assert.AreEqual("INSPECCIÓN DE INTEGRIDAD DE LAS " + Progression.Prestige.PrestigeState.Clock(state.LastAt)
                + " CON FALTAS (1): LOG.CONVOYS: CONVOYES CUSTODIA PLT.762 NO CUADRA (9 FRENTE A 6)", notice.Title);

            // La partida vuelve a su estado sano: la inspección siguiente no encuentra faltas y el aviso queda resuelto.
            _convoys.RestoreState(clean, new RestoreContext(_game.Context));
            runs = state.Runs;
            Until(() => state.Runs > runs, 61, "Inspección siguiente.");
            Assert.IsTrue(state.Last.Clean);
            tray.Refresh(_game);
            Assert.Greater(notice.ResolvedAt, 0, "Resuelto con la primera inspección sin faltas.");
        }

        // ---------------------------------------------------------------- Custodia de la carga en ruta

        [Test]
        public void ConvoyCustodyBalancesAFullTripAndSurvivesSaveAndLoad()
        {
            Convoy c = Dispatch(false);
            ItemId p762 = Item("plt.762"), p9 = Item("plt.9mm"), frame = Item(ItemKeys.EmptyPallet);
            Assert.AreEqual(6, CargoCustody.Amount(_convoys.Custody.Loaded, p762), 1e-9);
            Assert.AreEqual(2, CargoCustody.Amount(_convoys.Custody.Loaded, p9), 1e-9);
            Until(() => c.Phase == ConvoyPhase.Outbound && c.LegKm > 1, 60, "En marcha.");

            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome loaded = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            Assert.AreEqual(LoadStatus.Loaded, loaded.Status, loaded.Error);
            Assert.AreEqual(_game.ComputeStateHash(), loaded.Game.ComputeStateHash(), "La custodia viaja en la huella y en el guardado.");
            Assert.IsTrue(IntegrityInspection.Run(loaded.Game.Context.Services.All).Clean);
            _game.Dispose();
            _game = loaded.Game;
            Bind();

            Until(() => _convoys.Convoys.Count == 0, 400, "Completa el ciclo tras cargar la partida.");
            CargoCustody k = _convoys.Custody;
            Assert.AreEqual(6, CargoCustody.Amount(k.Loaded, p762), 1e-9, "Lo cargado no se duplica al cargar la partida.");
            Assert.AreEqual(6, CargoCustody.Amount(k.Delivered, p762), 1e-9);
            Assert.AreEqual(2, CargoCustody.Amount(k.Delivered, p9), 1e-9);
            Assert.AreEqual(8, CargoCustody.Amount(k.Picked, frame), 1e-9, "Ocho palés vacíos suben en el puesto.");
            Assert.AreEqual(8, CargoCustody.Amount(k.Returned, frame), 1e-9, "Y vuelven a Base Central.");
            Assert.AreEqual(8, _eco.Base.Get(frame), 1e-9);
            IntegrityInspection inspection = IntegrityInspection.Run(_game.Context.Services.All);
            Assert.IsTrue(inspection.Clean, string.Join(" | ", inspection.Findings));
        }

        [Test]
        public void ASaveFromBeforeTheLedgerOpensTheCargoAlreadyOnTheRoad()
        {
            Convoy c = Dispatch();
            Until(() => c.Phase == ConvoyPhase.Outbound, 40, "El convoy sale.");
            JsonObject saved = _convoys.CaptureState();
            saved.Remove("custody");
            _convoys.RestoreState(saved, new RestoreContext(_game.Context));
            ItemId p762 = Item("plt.762");
            Assert.AreEqual(6, CargoCustody.Amount(_convoys.Custody.Opening, p762), 1e-9, "Lo que ya viajaba consta como apertura.");
            Assert.AreEqual(0, CargoCustody.Amount(_convoys.Custody.Loaded, p762), 1e-9);
            Until(() => _convoys.Convoys.Count == 0, 400, "Completa el ciclo.");
            Assert.AreEqual(6, CargoCustody.Amount(_convoys.Custody.Delivered, p762), 1e-9);
            Assert.IsTrue(IntegrityInspection.Run(_game.Context.Services.All).Clean);
        }

        // ---------------------------------------------------------------- Órdenes hostiles (0.0.89)

        [Test]
        public void DelegationOfAnAreaOutsideTheCatalogIsRefusedWithoutAFault()
        {
            var high = Run(new SetHqDelegationCommand((StaffArea)999, true));
            var low = Run(new SetHqDelegationCommand((StaffArea)(-1), false));
            Assert.AreEqual(HqResult.NotReady, high.Result);
            Assert.AreEqual(HqResult.NotReady, low.Result);
            Assert.AreEqual(GameState.Running, _game.State);
            HqStaffState staff = _game.Context.Services.Get<HqStaffState>();
            Assert.IsFalse(staff.IsDelegated((StaffArea)999));
            Assert.IsNull(staff.DefinitionOf((StaffArea)(-1)));
            Assert.AreEqual(0, staff.ActionsOf((StaffArea)999));
            Assert.IsFalse(HqStaffState.IsArea((StaffArea)HqStaffState.AreaCount));
            Assert.IsTrue(HqStaffState.IsArea(StaffArea.Research));
        }

        [Test]
        public void StandingOrderOfAConvoyKindOutsideTheCatalogIsRefusedAndNeverReachesTheSave()
        {
            Form();
            _game.Context.Services.Get<UnlockState>().GrantSilently(RouteOrderState.Unlock);
            RouteOrderState orders = _game.Context.Services.Get<RouteOrderState>();
            var hostile = Run(new CreateRouteOrderCommand(null, "sec.north_bridge", (ConvoyKind)999));
            var negative = Run(new CreateRouteOrderCommand(null, "sec.north_bridge", (ConvoyKind)(-1)));
            Assert.AreEqual(StandingOrderResult.Invalid, hostile.Result);
            Assert.AreEqual(StandingOrderResult.Invalid, negative.Result);
            Assert.AreEqual(0, orders.Orders.Count);
            var valid = Run(new CreateRouteOrderCommand(null, "sec.north_bridge", ConvoyKind.Pallets));
            Assert.AreEqual(StandingOrderResult.Done, valid.Result);

            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome loaded = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            Assert.AreEqual(LoadStatus.Loaded, loaded.Status, loaded.Error);
            Assert.AreEqual(0, loaded.Warnings.Count, string.Join(" | ", loaded.Warnings));
            Assert.AreEqual(_game.ComputeStateHash(), loaded.Game.ComputeStateHash());
            loaded.Game.Dispose();
        }

        [Test]
        public void GrantOfAnItemOutsideTheCatalogIsRefusedWithoutTouchingTheStock()
        {
            ItemId scrap = Item(ItemKeys.Scrap);
            double before = _eco.Base.Get(scrap);
            var outside = new ItemId(_eco.Catalog.Count + 5);
            Assert.IsFalse(_eco.Catalog.Contains(outside));
            Assert.IsFalse(_eco.Catalog.Contains(ItemId.None));
            Assert.IsTrue(_eco.Catalog.Contains(scrap));
            Run(new GrantItemsCommand("loc.base", new ItemBundle(new[] { new ItemAmount(scrap, 10), new ItemAmount(outside, 10) }), "ASIGNACIÓN DE PRUEBA"));
            Assert.AreEqual(GameState.Running, _game.State);
            Assert.AreEqual(before, _eco.Base.Get(scrap), 1e-9, "Un lote con un artículo ajeno se rechaza entero.");
            Assert.IsTrue(_game.Log.FindLatestContaining("ASIGNACIÓN DE PRUEBA RECHAZADA: ARTÍCULO FUERA DE CATÁLOGO").IsValid);
            Assert.IsTrue(IntegrityInspection.Run(_game.Context.Services.All).Clean);
        }
    }
}
