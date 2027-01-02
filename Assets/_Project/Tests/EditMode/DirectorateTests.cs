using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Storage;
using Retaguardia.Industry;
using Retaguardia.Industry.Diagnostics;
using Retaguardia.Industry.Directorate;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Manual;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>Dirección de producción con competencias delegadas (0.0.25).</summary>
    public sealed class DirectorateTests
    {
        private const string Press = "line.press";
        private const string Foundry = "line.foundry";
        private const string Press556 = "rec.auto.press.556";
        private const string SmeltBrass = "rec.auto.smelt.brass";

        private GameManager _game;
        private EconomyState _eco;
        private LineState _lines;
        private DiagnosticsState _diag;
        private DirectorateState _dir;
        private bool _primer;
        private bool _brass;
        private double _scrap;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _eco = _game.Context.Services.Get<EconomyState>();
            _lines = _game.Context.Services.Get<LineState>();
            _diag = _game.Context.Services.Get<DiagnosticsState>();
            _dir = _game.Context.Services.Get<DirectorateState>();
            _primer = true;
            _brass = true;
            _scrap = 500;
            UnlockState u = _game.Context.Services.Get<UnlockState>();
            foreach (string id in new[] { "unl.lines.press", "unl.lines.foundry", "unl.press.rifle" }) u.GrantSilently(id);
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private ItemId Item(string key) => _eco.Catalog.Require(key);

        private void SetAmount(string key, double amount) => _eco.Base.SetAmount(Item(key), amount);

        private void Authorize() => _game.Context.Services.Get<UnlockState>().GrantSilently(DirectorateState.Unlock);

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private void Delegate(Delegation d) => Assert.AreEqual(LineOrderStatus.Done, Run(new SetDelegationCommand(d, true)).Status, d.ToString());

        private bool Noted(string prefix) => _dir.Journal.Any(e => e.Text.StartsWith(prefix, StringComparison.Ordinal));

        /// <summary>Repone lo que no se estudia cada 2 minutos de campaña.</summary>
        private void Minutes(int minutes)
        {
            long ticks = (long)minutes * _game.Config.TicksPerSecond;
            while (ticks > 0)
            {
                if (_scrap >= 0) SetAmount(ItemKeys.Scrap, _scrap);
                SetAmount(ItemKeys.Chemicals, 300);
                SetAmount(ItemKeys.Powder, 150);
                if (_primer) SetAmount(ItemKeys.Primer, 40000);
                if (_brass) SetAmount(ItemKeys.Brass, 200);
                SetAmount(ItemKeys.Ammo9, 0);
                SetAmount(ItemKeys.Ammo556, 0);
                long step = Math.Min(ticks, 20);
                _game.Step(step);
                ticks -= step;
            }
        }

        private ProductionLine Build(string type, string recipe, int machines)
        {
            SetAmount(ItemKeys.Scrap, 500);
            SetAmount(ItemKeys.Brass, 200);
            SetAmount(ItemKeys.Chemicals, 300);
            SetAmount(ItemKeys.Primer, 0);
            BuildLineCommand cmd = Run(new BuildLineCommand(type, recipe));
            Assert.AreEqual(LineOrderStatus.Done, cmd.Status, type);
            ProductionLine line;
            Assert.IsTrue(_lines.TryGet(cmd.LineKey, out line));
            for (int i = 1; i < machines; i++)
            {
                SetAmount(ItemKeys.Scrap, 500);
                SetAmount(ItemKeys.Brass, 200);
                SetAmount(ItemKeys.Primer, 0);
                Assert.AreEqual(LineOrderStatus.Done, Run(new ExpandLineCommand(line.Key)).Status);
            }

            return line;
        }

        [Test]
        public void DelegationRequiresTheAuthorizationAndIsReported()
        {
            Assert.AreEqual(LineOrderStatus.Locked, Run(new SetDelegationCommand(Delegation.Works, true)).Status);
            Assert.IsFalse(_dir.AnyDelegated);
            Assert.IsTrue(_game.Log.FindLatestContaining("DIRECCIÓN DE PRODUCCIÓN PENDIENTE DE AUTORIZACIÓN").IsValid);

            Authorize();
            Delegate(Delegation.Works);
            Assert.AreEqual(LineOrderStatus.NoChange, Run(new SetDelegationCommand(Delegation.Works, true)).Status);
            Assert.IsTrue(_dir.IsDelegated(Delegation.Works));
            Assert.IsFalse(_dir.IsDelegated(Delegation.Orders));
            Assert.IsTrue(_game.Log.FindLatestContaining("EL MANDO DELEGA OBRAS Y ACOPIOS EN LA DIRECCIÓN DE PRODUCCIÓN").IsValid);
            Assert.AreEqual(LineOrderStatus.Invalid, Run(new SetCoverageCommand(3)).Status, "Solo 1, 2, 4 u 8 h.");
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetCoverageCommand(4)).Status);
            Assert.AreEqual(4, _dir.CoverageHours);
            Assert.AreEqual(LineOrderStatus.NoChange, Run(new CancelAcopioCommand()).Status);
        }

        [Test]
        public void WorksBuildTheMissingProducerOnceTheBottleneckIsSustained()
        {
            Authorize();
            _primer = false;
            Build(Press, Press556, 2);
            Delegate(Delegation.Works);
            Minutes(25);
            Assert.AreEqual(1, _lines.Lines.Count, "Primera media hora: el cuello de botella aún no se ha sostenido.");
            Assert.AreEqual(0, _dir.WorksDone);

            Minutes(30);
            Assert.AreEqual(2, _lines.CountOf(Press));
            ProductionLine primer = _lines.Lines.First(l => l.Recipe.Id == "rec.auto.primer");
            Assert.AreEqual(1, _dir.WorksDone);
            Assert.AreEqual(1, _game.Context.Counters.Get(ProductionCounters.DirectorateWorks));
            Assert.IsTrue(Noted("OBRA: CONSTRUIR"), "Anotada en el diario.");
            Assert.IsTrue(_game.Log.FindLatestContaining("ORDEN POR DELEGACIÓN DEL MANDO").IsValid);
            Assert.IsNotNull(primer);
        }

        [Test]
        public void WorksOrderTheStorageWorkAndThenTheExpansionAnHourApart()
        {
            // Tres prensas piden 10 500 FUL/H y PRN-3 ceba 8 000 con cuatro máquinas. La quinta cuesta 521
            // de chatarra y el patio admite 500: primero la obra del patio, una hora después la máquina.
            ProductionLine rifle = Build(Press, Press556, 3);
            Build(Press, null, 3);
            ProductionLine primer = Build(Press, "rec.auto.primer", 4);
            _primer = false;
            Minutes(120);
            Authorize();
            Delegate(Delegation.Works);
            Minutes(11);
            Assert.AreEqual(1, _game.Context.Services.Get<UpgradeState>().GetLevel("upg.yard.bulk"), "Obra de almacén ordenada.");
            Assert.AreEqual(1, _dir.WorksDone);
            Assert.IsTrue(Noted("OBRA: OBRA DE ALMACÉN: PATIO DE ACOPIO AMPLIADO (NIVEL 1)"));
            Assert.AreEqual(4, primer.Machines);

            _scrap = 600;
            Minutes(40);
            Assert.AreEqual(4, primer.Machines, "Una obra por hora como mucho.");
            Minutes(30);
            Assert.AreEqual(5, primer.Machines, "Con el patio ampliado cabe la quinta máquina.");
            Assert.AreEqual(2, _dir.WorksDone);
            Assert.AreEqual(0, _dir.Acopios);
            Assert.IsTrue(rifle.Enabled);
        }

        [Test]
        public void AcopioStopsTheConsumersOfWhatIsMissingUntilTheWorkIsPaid()
        {
            // FUN-1 (45 LAT/H) frente a cuatro prensas de 5.56 (72 LAT/H): la orden es ampliar FUN-1, que
            // cuesta 25 de latón; el latón no llega a acumularse porque las prensas lo gastan.
            ProductionLine foundry = Build(Foundry, SmeltBrass, 1);
            ProductionLine press = Build(Press, Press556, 4);
            _brass = false;
            SetAmount(ItemKeys.Brass, 0);
            Minutes(240);
            Authorize();
            Delegate(Delegation.Works);
            Minutes(10);
            Assert.IsTrue(_dir.AcopioActive);
            Assert.AreEqual(RemedyKind.Expand, _dir.AcopioKind);
            Assert.AreEqual(foundry.Key, _dir.AcopioTarget);
            Assert.IsFalse(press.Enabled, "La prensa gasta latón sin fabricarlo: parada hasta reunirlo.");
            Assert.IsTrue(foundry.Enabled, "La fundición lo fabrica.");
            CollectionAssert.AreEqual(new[] { press.Key }, _dir.Paused.ToArray());
            Assert.IsTrue(Noted("ACOPIO PARA AMPLIAR FUN-1 EN 1 MÁQUINA. FALTAN "));
            // 25 de latón a 45/h de FUN-1, 9/h de la fundición manual y el que deja la recogida de chatarra: plazo
            // mínimo de 2 h y cuadrillas a los dos puestos manuales que lo producen sin gastar nada que falte.
            Assert.AreEqual(DirectorateState.AcopioMinutes, _dir.AcopioMinutesAllowed);
            Assert.IsTrue(_dir.Journal.Any(e => e.Text.EndsWith(" LAT EN UN PLAZO DE 2 H. CUADRILLAS A RECOLECCIÓN DE CHATARRA, FUNDICIÓN MANUAL DE LATÓN. PARADAS HASTA REUNIRLO: PRN-1", StringComparison.Ordinal)),
                string.Join(" | ", _dir.Journal.Select(e => e.Text)));
            Industry.Manual.ManualStation crew;
            Assert.IsTrue(_game.Context.Services.Get<Industry.Manual.ManualProductionState>().TryGet("rec.manual.smelt.brass", out crew));
            Assert.Greater(crew.Pending, 0, "La cuadrilla funde latón a mano mientras dura el acopio.");

            Minutes(60);
            Assert.IsFalse(_dir.AcopioActive);
            Assert.AreEqual(2, foundry.Machines);
            Assert.IsTrue(press.Enabled, "Las líneas paradas por el acopio vuelven a la marcha.");
            Assert.AreEqual(1, _dir.AcopiosCompleted);
            Assert.AreEqual(1, _dir.WorksDone);
            Assert.IsTrue(Noted("OBRA CON MATERIAL ACOPIADO: AMPLIAR FUN-1"));
            Assert.IsTrue(Noted("ACOPIO COMPLETADO"));
        }

        [Test]
        public void TheDashboardComposesItsDirectorateLineFromTheStateAsThePanelSaysIt()
        {
            // El cuadro de mando compone su línea desde el estado (0.0.96), sin refrescar un panel de dirección entero con su diario:
            // dice lo que diría un panel recién creado, conserva la cadena que dice lo mismo y solo asigna la nueva.
            var t = new Core.Text.TextComposer();
            var dashboard = new ProductionDashboardModel();
            var seen = new HashSet<string>();
            string line = string.Empty;
            int kept = 0, composed = 0, acopio = 0;
            Assert.AreEqual(0, DirectorateModel.AddDashboardText(t.Begin(), null).Length);
            Assert.IsFalse(DirectorateModel.DashboardAlert(null));

            void Check(string what)
            {
                _game.Step(1); // Un ciclo de por medio: la puerta del cuadro de mando no recompone lo que cambia fuera de un ciclo.
                var panel = new DirectorateModel();
                panel.Refresh(_game);
                string expected = panel.Visible ? panel.DashboardText : string.Empty;
                long before = GC.GetAllocatedBytesForCurrentThread();
                string now = DirectorateModel.AddDashboardText(t.Begin(), _game).Text(line);
                bool alert = DirectorateModel.DashboardAlert(_game);
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.AreEqual(expected, now, what);
                Assert.AreEqual(panel.Visible && panel.AcopioActive, alert, what + ": la alerta");
                if (ReferenceEquals(now, line))
                {
                    Assert.AreEqual(0, bytes, what + ": sin cambios no asigna");
                    kept++;
                }
                else
                {
                    Assert.LessOrEqual(bytes, Math.Max(24, (22 + 2 * now.Length + 7) / 8 * 8), what + ": solo la cadena nueva");
                    composed++;
                }

                line = now;
                string shown = dashboard.DirectorateText;
                dashboard.Refresh(_game);
                Assert.AreEqual(expected, dashboard.DirectorateText, what + ": el cuadro de mando");
                Assert.AreEqual(alert, dashboard.DirectorateAlert, what + ": la alerta del cuadro de mando");
                if (shown == expected) Assert.AreSame(shown, dashboard.DirectorateText, what + ": conserva la cadena");
                if (alert) acopio++;
                seen.Add(expected);
            }

            ProductionLine foundry = Build(Foundry, SmeltBrass, 1);
            Build(Press, Press556, 4);
            _brass = false;
            SetAmount(ItemKeys.Brass, 0);
            Check("Sin autorizar la dirección");
            Minutes(240);
            Check("Sin autorizar, cuatro horas después");
            Authorize();
            Check("Autorizada, sin competencias");
            Delegate(Delegation.Works);
            for (int minute = 0; minute < 80; minute++)
            {
                Minutes(1);
                Check("Obras, minuto " + minute);
            }

            Assert.AreEqual(2, foundry.Machines, "La obra del acopio se hizo.");
            Delegate(Delegation.Orders);
            Check("Órdenes y obras");
            Delegate(Delegation.Balance);
            for (int minute = 0; minute < 20; minute++)
            {
                Minutes(1);
                Check("Las tres competencias, minuto " + minute);
            }

            Assert.AreEqual(LineOrderStatus.Done, Run(new SetDelegationCommand(Delegation.Works, false)).Status);
            Check("Sin obras");
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetDelegationCommand(Delegation.Orders, false)).Status);
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetDelegationCommand(Delegation.Balance, false)).Status);
            Check("Sin competencias otra vez");

            Assert.Greater(acopio, 20, "Con acopio en curso.");
            Assert.Greater(kept, 70);
            Assert.Greater(composed, 12);
            Assert.Greater(seen.Count, 12, string.Join(" | ", seen));
        }

        [Test]
        public void AcopioIsAbandonedAfterTwoHoursAndCanBeCancelled()
        {
            ProductionLine foundry = Build(Foundry, SmeltBrass, 1);
            ProductionLine press = Build(Press, Press556, 4);
            _brass = false;
            SetAmount(ItemKeys.Brass, 0);
            Minutes(240);
            Authorize();
            Delegate(Delegation.Works);
            Minutes(10);
            Assert.IsTrue(_dir.AcopioActive);
            Run(new ToggleLineCommand(foundry.Key, false));
            Minutes(119);
            Assert.IsTrue(_dir.AcopioActive);
            Minutes(2);
            Assert.IsFalse(_dir.AcopioActive);
            Assert.AreEqual(1, _dir.AcopiosAbandoned);
            Assert.IsTrue(press.Enabled);
            Assert.IsFalse(foundry.Enabled, "Lo que paró el mando sigue parado.");
            Assert.IsTrue(Noted("ACOPIO SIN COMPLETAR EN 2 H: AMPLIAR FUN-1"));

            // Tras el plazo de espera se abre otro acopio, que el mando anula.
            Run(new ToggleLineCommand(foundry.Key, true));
            Minutes(130);
            Assert.IsTrue(_dir.AcopioActive);
            Assert.IsFalse(press.Enabled);
            Assert.AreEqual(LineOrderStatus.Done, Run(new CancelAcopioCommand()).Status);
            Assert.IsFalse(_dir.AcopioActive);
            Assert.IsTrue(press.Enabled);
            Assert.IsTrue(Noted("ACOPIO ANULADO POR ORDEN DEL MANDO"));
        }

        [Test]
        public void BalanceTargetsFollowConsumptionAndRespectTheCommand()
        {
            ProductionLine salvage = Build(Foundry, "rec.auto.salvage", 1);
            ProductionLine foundry = Build(Foundry, SmeltBrass, 1);
            ProductionLine press = Build(Press, null, 2);
            _brass = false;
            SetAmount(ItemKeys.Brass, 0);
            Authorize();
            Delegate(Delegation.Balance);
            Minutes(11);
            ItemId brass = Item(ItemKeys.Brass);
            double demand = _diag.Demand(brass);
            Assert.Greater(demand, 0);
            Assert.IsTrue(foundry.DirectedTarget);
            double per = foundry.Recipe.Outputs[0].Amount * foundry.YieldFactor;
            double expected = Math.Ceiling(Math.Max(2 * demand, 2 * per) / per - 1e-9) * per;
            Assert.AreEqual(expected, foundry.TargetStock, 1e-6, "Dos horas del consumo nominal en cargas completas.");
            Assert.IsFalse(salvage.HasTarget, "La materia prima se acopia hasta el depósito.");
            Assert.IsFalse(press.HasTarget, "Sin consumidor no hay tope.");
            Assert.IsTrue(Noted("TOPES DE EQUILIBRIO (2 H DE CONSUMO): FUN-2"));
            Assert.Greater(_dir.TargetsSet, 0);

            // El tope que fija el mando es suyo; al quitarlo vuelve a la dirección.
            Run(new SetLineTargetCommand(foundry.Key, 100));
            Assert.IsFalse(foundry.DirectedTarget);
            Minutes(20);
            Assert.AreEqual(100, foundry.TargetStock);
            Run(new SetLineTargetCommand(foundry.Key, -1));
            Minutes(10);
            Assert.IsTrue(foundry.DirectedTarget);
            Assert.AreEqual(expected, foundry.TargetStock, 1e-6);

            // Con la prensa pesada autorizada (80 de latón por línea) el tope guarda el latón de esa obra.
            _game.Context.Services.Get<UnlockState>().GrantSilently("unl.lines.heavy");
            Minutes(10);
            Assert.AreEqual(Math.Ceiling(80 / per - 1e-9) * per, foundry.TargetStock, 1e-6, "Reserva de obra del mando.");

            // Retirar el equilibrio deja las líneas sin tope.
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetDelegationCommand(Delegation.Balance, false)).Status);
            Assert.IsFalse(foundry.HasTarget);
            Assert.IsFalse(foundry.DirectedTarget);
            Assert.IsTrue(_game.Log.FindLatestContaining("TOPES DE EQUILIBRIO RETIRADOS EN 1 LÍNEA").IsValid);
        }

        [Test]
        public void BalanceTargetsKeepTheMagazineBelowTheIncidentThreshold()
        {
            _game.Context.Services.Get<UnlockState>().GrantSilently("unl.lines.explosives");
            ProductionLine tnt = Build("line.explosives", "rec.auto.tnt", 1);
            Build("line.explosives", "rec.auto.warhead", 2);
            Authorize();
            Delegate(Delegation.Balance);
            ItemId explosive = Item(ItemKeys.Explosive), box = Item(ItemKeys.Box9);
            Facility magazine = _eco.Base.Layout.FacilityOf(explosive);
            double boxes = 0;

            // Ojivas retiradas al frente; con «boxes» cajas de 9MM cerradas en el polvorín.
            void Run(int minutes)
            {
                for (long t = 0; t < (long)minutes * _game.Config.TicksPerSecond; t += 20)
                {
                    SetAmount(ItemKeys.Warhead, 0);
                    _eco.Base.SetAmount(box, boxes);
                    Minutes(2);
                }
            }

            Run(11);
            double per = tnt.Recipe.Outputs[0].Amount * tnt.YieldFactor;
            double free = tnt.TargetStock;
            Assert.IsTrue(tnt.DirectedTarget);
            Assert.AreEqual(Math.Ceiling(2 * _diag.Demand(explosive) / per - 1e-9) * per, free, 1e-6, "Polvorín vacío: dos horas de consumo.");

            // Cajas hasta dejar unos 8 kg por debajo del 60 %: el tope de TNT no lo pasa.
            double others = magazine.Used - _eco.Base.Get(explosive) * magazine.MeasureOf(explosive);
            boxes = Math.Floor((LineDefinition.HazardFillThreshold * magazine.Capacity - others - 8) / magazine.MeasureOf(box));
            Run(30);
            double room = LineDefinition.HazardFillThreshold * magazine.Capacity - (magazine.Used - _eco.Base.Get(explosive) * magazine.MeasureOf(explosive));
            Assert.Less(tnt.TargetStock, free);
            Assert.LessOrEqual(tnt.TargetStock, Math.Max(per, room) + 1e-6);
            Assert.LessOrEqual(magazine.Fill, LineDefinition.HazardFillThreshold + 1e-9);
        }

        [Test]
        public void CoverageDoublesWhileTheBalanceTargetStarvesAConsumerAndThenDecays()
        {
            // Con el depósito de latón en 8 KG el tope de FUN-1 (tres hornos) queda en una carga (6 KG) y
            // las tres prensas de 5.56 (7,2 KG por ciclo) cargan a medias: el tope frena a un consumidor.
            ProductionLine foundry = Build(Foundry, SmeltBrass, 3);
            Build(Press, Press556, 3);
            ItemId brass = Item(ItemKeys.Brass);
            _brass = false;
            SetAmount(ItemKeys.Brass, 0);
            _eco.Base.SetCapacity(brass, 8);
            Authorize();
            Delegate(Delegation.Balance);
            Minutes(90);
            Assert.IsTrue(foundry.DirectedTarget);
            Assert.AreEqual(6, foundry.TargetStock, 1e-9);
            Assert.GreaterOrEqual(_dir.CoverageOf(brass), 4);
            Assert.Greater(_dir.CoverageRaises, 0);
            Assert.IsTrue(Noted("COBERTURA DE LATÓN ELEVADA A 4 H: SU TOPE FRENABA A PRN-1"));

            // Con depósito suficiente nadie se frena (la media de una hora tarda en olvidarlo): a las 24 h
            // sin frenar a nadie la cobertura baja a la mitad.
            double raised = _dir.CoverageOf(brass);
            _eco.Base.SetCapacity(brass, 5000);
            Minutes(26 * 60);
            Assert.Less(_dir.CoverageOf(brass), raised);
        }

        [Test]
        public void OrdersKeepTheSparePartsReserveWithCrewsAtTheManualWorkshop()
        {
            ProductionLine press = Build(Press, null, 1);
            Assert.IsTrue(press.Definition.HasWear);
            int reserve = press.Definition.MaintenancePartsFor(press.Machines) * LineDefinition.RepairPartsFactor;
            ManualStation parts = _game.Context.Services.Get<ManualProductionState>().Stations.Single(x => x.Id == "rec.manual.parts");
            SetAmount(ItemKeys.SpareParts, 0);
            Authorize();
            Minutes(11);
            Assert.AreEqual(0, parts.Pending, "Sin la competencia delegada la dirección no manda cuadrillas.");
            Assert.AreEqual(0, _eco.Base.Get(Item(ItemKeys.SpareParts)), 1e-9);

            Delegate(Delegation.Orders);
            Minutes(11);
            Assert.IsTrue(Noted("ORDEN: RESERVA DE REPUESTOS: 0 DE " + reserve + ". CUADRILLAS A FABRICACIÓN DE REPUESTOS"),
                "La reserva cubre la mayor reparación de la planta aunque no haya avería.");
            Assert.AreEqual(1, _game.Context.Counters.Get(ProductionCounters.DirectorateCrews));
            Minutes(20 * reserve + 10);
            Assert.GreaterOrEqual(_eco.Base.Get(Item(ItemKeys.SpareParts)), reserve - 1e-9, "Las cuadrillas fabrican la reserva (20 s por repuesto).");
            Minutes(30);
            Assert.AreEqual(1, _game.Context.Counters.Get(ProductionCounters.DirectorateCrews), "Con la reserva cubierta no se mandan más cuadrillas.");
            Assert.AreEqual(0, parts.Pending);
            Assert.AreEqual(1, _dir.Journal.Count(e => e.Text.StartsWith("ORDEN: RESERVA DE REPUESTOS", StringComparison.Ordinal)));
        }

        [Test]
        public void OrdersRaiseTheFillPriorityOfTheBlockedOutput()
        {
            ProductionLine foundry = Build(Foundry, SmeltBrass, 1);
            Build(Press, null, 1);
            ItemId scrap = Item(ItemKeys.Scrap), brass = Item(ItemKeys.Brass);
            _eco.Base.SetCapacity(scrap, 600);
            SetAmount(ItemKeys.Brass, 0);
            _brass = false;
            _scrap = 600;
            Minutes(30);
            Assert.AreEqual(RoomLimit.Facility, _eco.Base.NoRoomReason(brass));
            Authorize();
            Delegate(Delegation.Orders);
            Minutes(11);
            Assert.AreEqual(FillPriority.High, _eco.Base.Layout.PriorityOf(brass));
            Assert.AreEqual(1, _dir.OrdersApplied, "Una orden por artículo aunque la pidan dos líneas.");
            Assert.IsTrue(Noted("ORDEN: PRIORIDAD DE LLENADO ALTA PARA LATÓN EN PATIO DE ACOPIO"));
            Assert.AreEqual(1, _game.Context.Counters.Get(ProductionCounters.DirectorateOrders));
            Assert.IsTrue(foundry.Enabled);
        }

        [Test]
        public void PanelShowsDelegationsAcopioBalanceTargetsAndJournal()
        {
            var model = new DirectorateModel();
            model.Refresh(_game);
            Assert.IsFalse(model.Visible, "Sin autorización no hay panel.");

            ProductionLine foundry = Build(Foundry, SmeltBrass, 1);
            ProductionLine press = Build(Press, Press556, 4);
            _brass = false;
            SetAmount(ItemKeys.Brass, 0);
            Minutes(240);
            Authorize();
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            Assert.AreEqual("DIRECCIÓN DE PRODUCCIÓN: SIN COMPETENCIAS DELEGADAS. EL MANDO DA TODAS LAS ÓRDENES", model.SummaryText);
            Assert.AreEqual("DELEGAR", model.Delegations[1].ActionText);
            StringAssert.StartsWith("OBRAS EN EL MANDO", model.WorksText);

            DirectorateModel.SetDelegation(_game, Delegation.Works, true);
            DirectorateModel.SetDelegation(_game, Delegation.Balance, true);
            _game.Step(1);
            model.Refresh(_game);
            StringAssert.StartsWith("PRÓXIMA OBRA: AMPLIAR FUN-1 EN 1 MÁQUINA", model.WorksText);
            Minutes(10);
            model.Refresh(_game);
            Assert.IsTrue(model.AcopioActive);
            StringAssert.StartsWith("ACOPIO PARA AMPLIAR FUN-1 EN 1 MÁQUINA: ", model.AcopioText);
            StringAssert.Contains("LAT ", model.AcopioText);
            Assert.AreEqual("PARADAS HASTA REUNIRLO: " + press.Callsign, model.PausedText);
            Assert.That(model.AcopioProgress, Is.InRange(0.0, 1.0));
            Assert.AreEqual("acopio", model.Journal[0].Style, "El diario empieza por lo más reciente.");
            StringAssert.Contains("ÓRDENES", model.Delegations[0].Name);
            Assert.AreEqual("RETIRAR", model.Delegations[1].ActionText);
            StringAssert.Contains("ACOPIO PARA AMPLIAR FUN-1", model.DashboardText);

            Minutes(80);
            model.Refresh(_game);
            Assert.IsFalse(model.AcopioActive);
            Assert.AreEqual(1, model.Balance.Count, "FUN-1 transforma chatarra en latón para las prensas.");
            BalanceRow row = model.Balance[0];
            Assert.AreEqual(foundry.Callsign, row.Callsign);
            Assert.AreEqual("LATÓN", row.ItemName);
            StringAssert.StartsWith("TOPE ", row.TargetText);
            StringAssert.Contains("H DE CONSUMO", row.TargetText);
            StringAssert.StartsWith("FABRICACIÓN ", row.FlowText);
            StringAssert.StartsWith("DIRECCIÓN DE PRODUCCIÓN: 2 COMPETENCIAS DELEGADAS", model.SummaryText);

            var lines = new LinesModel();
            LinePanelTexts.Refresh(lines, _game);
            Assert.IsTrue(lines.Cards.Any(c => c.TargetText.StartsWith("TOPE DE EQUILIBRIO ", StringComparison.Ordinal) && c.TargetText.EndsWith("LO FIJA LA DIRECCIÓN DE PRODUCCIÓN", StringComparison.Ordinal)));

            DirectorateModel.CycleCoverage(_game, model.CoverageHours);
            _game.Step(1);
            Assert.AreEqual(4, _dir.CoverageHours);
            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(_game);
            StringAssert.StartsWith("DIRECCIÓN: OBRAS · EQUILIBRIO · 0 ÓRDENES · 1 OBRA", dashboard.DirectorateText);
        }

        [Test]
        public void WorksRaiseTheGeneratorBeforeAnExpansionTheGridCannotCarry()
        {
            // Con la red autorizada la acometida civil queda en 45 KW: FUN-1 (15 KW) y cuatro prensas (24 KW)
            // caben, pero ampliar FUN-1 deja la carga en 54 KW. Primero el grupo; después, la máquina.
            ProductionLine foundry = Build(Foundry, SmeltBrass, 1);
            Build(Press, Press556, 4);
            _game.Context.Services.Get<UnlockState>().GrantSilently("unl.power.grid");
            _brass = false;
            SetAmount(ItemKeys.Brass, 0);
            Minutes(240);
            Authorize();
            Delegate(Delegation.Works);
            Minutes(10);
            Assert.AreEqual(1, _dir.PowerFirst, string.Join(" | ", _dir.Journal.Select(e => e.Text)));
            Assert.IsTrue(Noted("ACOPIO PARA CONSTRUIR GRUPO ELECTRÓGENO 60 KW ANTES DE AMPLIAR FUN-1"), string.Join(" | ", _dir.Journal.Select(e => e.Text)));
            Assert.AreEqual(RemedyKind.Generator, _dir.AcopioKind);
            Assert.AreEqual(1, foundry.Machines, "La ampliación espera al grupo.");

            Minutes(300);
            Industry.Power.PowerGridState grid = _game.Context.Services.Get<Industry.Power.PowerGridState>();
            Assert.AreEqual(1, grid.CountOf("gen.diesel.60"), string.Join(" | ", _dir.Journal.Select(e => e.Text)));
            Assert.IsTrue(Noted("OBRA CON MATERIAL ACOPIADO: CONSTRUIR GRUPO ELECTRÓGENO 60 KW ANTES DE AMPLIAR FUN-1"));
            Assert.AreEqual(2, foundry.Machines, "Con el grupo en servicio la dirección amplía FUN-1: " + string.Join(" | ", _dir.Journal.Select(e => e.Text)));
        }

        [Test]
        public void WorksKeepTheGridAheadOfTheFullLoad()
        {
            // 54 KW a plena marcha (FUN-1, desguace y cuatro prensas) sobre los 45 KW de la acometida restringida:
            // la dirección levanta el grupo sin esperar a que el apagón sea el cuello de botella.
            Build(Foundry, SmeltBrass, 1);
            Build(Foundry, "rec.auto.salvage", 1);
            Build(Press, Press556, 4);
            _game.Context.Services.Get<UnlockState>().GrantSilently("unl.power.grid");
            Authorize();
            Delegate(Delegation.Works);
            Minutes(10);
            Industry.Power.PowerGridState grid = _game.Context.Services.Get<Industry.Power.PowerGridState>();
            Assert.AreEqual(1, grid.CountOf("gen.diesel.60"), string.Join(" | ", _dir.Journal.Select(e => e.Text)));
            Assert.AreEqual(1, _dir.PowerFirst);
            Assert.IsTrue(Noted("OBRA: CONSTRUIR GRUPO ELECTRÓGENO 60 KW: CARGA A PLENA MARCHA DE 54 KW SOBRE 45 KW INSTALADOS"));

            // Con 105 KW instalados no hay más grupos.
            Minutes(70);
            Assert.AreEqual(1, grid.CountOf("gen.diesel.60"));
        }

        [Test]
        public void WorkIsDeferredWithoutStoppingLinesWhenTheMaterialCannotBeGathered()
        {
            // La ampliación de FUN-1 pide 200 de chatarra; sin desguace, la recogida manual (80/h) no cubre lo
            // que quema la propia fundición (112/h), que sigue en marcha porque fabrica el latón que también falta.
            ProductionLine foundry = Build(Foundry, SmeltBrass, 1);
            ProductionLine press = Build(Press, Press556, 4);
            _brass = false;
            SetAmount(ItemKeys.Brass, 0);
            Minutes(240);
            _scrap = 30;
            Authorize();
            Delegate(Delegation.Works);
            Minutes(10);
            Assert.IsFalse(_dir.AcopioActive);
            Assert.AreEqual(1, _dir.WorksDeferred);
            Assert.IsTrue(press.Enabled, "Una obra aplazada no para líneas.");
            Assert.IsTrue(Noted("OBRA APLAZADA: AMPLIAR FUN-1 EN 1 MÁQUINA. SIN EXCEDENTE DE CHATARRA PARA ACOPIAR"), string.Join(" | ", _dir.Journal.Select(e => e.Text)));
            int notes = _dir.Journal.Count;

            // Se reintenta tras el plazo entre acopios sin repetir la nota.
            Minutes(130);
            Assert.AreEqual(2, _dir.WorksDeferred);
            Assert.AreEqual(notes, _dir.Journal.Count);
            Assert.AreEqual(1, foundry.Machines);
        }

        [Test]
        public void DirectorateSurvivesSaveLoadDuringAnAcopio()
        {
            ProductionLine foundry = Build(Foundry, SmeltBrass, 1);
            Build(Press, Press556, 4);
            _brass = false;
            SetAmount(ItemKeys.Brass, 0);
            Minutes(240);
            Authorize();
            Delegate(Delegation.Works);
            Delegate(Delegation.Balance);
            Minutes(10);
            Assert.IsTrue(_dir.AcopioActive);
            _game.Step(3);

            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                DirectorateState dir = load.Game.Context.Services.Get<DirectorateState>();
                Assert.IsTrue(dir.AcopioActive);
                CollectionAssert.AreEqual(_dir.Paused.ToArray(), dir.Paused.ToArray());
                Assert.AreEqual(_dir.Journal.Count, dir.Journal.Count);
                EconomyState eco = load.Game.Context.Services.Get<EconomyState>();
                for (int i = 0; i < 400; i++)
                {
                    foreach (EconomyState e in new[] { _eco, eco })
                    {
                        e.Base.SetAmount(e.Catalog.Require(ItemKeys.Scrap), 500);
                        e.Base.SetAmount(e.Catalog.Require(ItemKeys.Chemicals), 300);
                        e.Base.SetAmount(e.Catalog.Require(ItemKeys.Primer), 40000);
                        e.Base.SetAmount(e.Catalog.Require(ItemKeys.Powder), 150);
                    }

                    _game.Step(17);
                    load.Game.Step(17);
                }

                Assert.IsFalse(dir.AcopioActive, "El acopio cargado se completa igual.");
                Assert.AreEqual(2, foundry.Machines);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());

                // Guardado con el acopio ya cerrado: la huella no arrastra datos del acopio terminado.
                Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
                LoadOutcome again = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
                Assert.AreEqual(LoadStatus.Loaded, again.Status, again.Error);
                Assert.AreEqual(_game.ComputeStateHash(), again.Game.ComputeStateHash());
                again.Game.Dispose();
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void CommissionedLineIsGatheredAndBuiltBeforeTheDirectorateOwnWorks()
        {
            Authorize();
            Assert.AreEqual(LineOrderStatus.Locked, Run(new CommissionBuildCommand(Foundry, SmeltBrass)).Status, "Sin obras delegadas no hay encargo.");
            Assert.IsTrue(_game.Log.FindLatestContaining("ENCARGO DENEGADO: LAS OBRAS NO ESTÁN DELEGADAS EN LA DIRECCIÓN").IsValid);
            ProductionLine salvage = Build(Foundry, "rec.auto.salvage", 1);
            Delegate(Delegation.Works);
            Assert.AreEqual(LineOrderStatus.Invalid, Run(new CommissionBuildCommand(Foundry, Press556)).Status, "Utillaje de otro puesto.");

            // Sin material: la obra se ofrece como encargo en las obras de línea.
            _scrap = -1;
            _brass = false;
            SetAmount(ItemKeys.Scrap, 100);
            SetAmount(ItemKeys.Brass, 60);
            var linesModel = new LinesModel();
            LinePanelTexts.Refresh(linesModel, _game);
            LineBuildOption option = linesModel.BuildOptions.First(o => o.TypeId == Foundry);
            Assert.IsFalse(option.CanBuild);
            Assert.IsTrue(option.CanCommission);

            Assert.AreEqual(LineOrderStatus.Done, Run(new CommissionBuildCommand(Foundry, SmeltBrass)).Status);
            Assert.AreEqual(LineOrderStatus.NoChange, Run(new CommissionBuildCommand(Foundry, SmeltBrass)).Status);
            Assert.IsTrue(_dir.HasCommission);
            string what = DirectorateState.CommissionText(_lines.Definitions.Require(Foundry), _lines.Recipes.Require(SmeltBrass));
            StringAssert.StartsWith("CONSTRUIR FUNDICIÓN DE METALES CON UTILLAJE ", what);
            Assert.IsTrue(Noted("EL MANDO ENCARGA A LA DIRECCIÓN: " + what));
            LinePanelTexts.Refresh(linesModel, _game);
            option = linesModel.BuildOptions.First(o => o.TypeId == Foundry);
            Assert.IsTrue(option.Commissioned);
            Assert.IsFalse(option.CanCommission);
            StringAssert.EndsWith("ENCARGADA A LA DIRECCIÓN DE PRODUCCIÓN", option.StatusText);

            // En la primera evaluación: acopio con el plazo del encargo y las obras propias en espera.
            Minutes(10);
            Assert.IsTrue(_dir.AcopioActive);
            Assert.IsTrue(_dir.AcopioCommission);
            Assert.IsTrue(Noted("ACOPIO PARA " + what + " (ENCARGO DEL MANDO). FALTAN "));
            var model = new DirectorateModel();
            model.Refresh(_game);
            Assert.IsTrue(model.CommissionActive);
            Assert.AreEqual("ENCARGO DEL MANDO: " + what + " · RECIBIDO HACE 10 MIN · EN ACOPIO", model.CommissionText);

            // Guardado con el encargo en acopio: la partida cargada sigue igual.
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                DirectorateState dir = load.Game.Context.Services.Get<DirectorateState>();
                Assert.AreEqual(Foundry, dir.CommissionType);
                Assert.AreEqual(SmeltBrass, dir.CommissionRecipe);
                Assert.IsTrue(dir.AcopioCommission);
                for (int i = 0; i < 180; i++)
                {
                    _game.Step(10);
                    load.Game.Step(10);
                }

                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Assert.AreEqual(dir.CommissionsBuilt, _dir.CommissionsBuilt);
            }
            finally
            {
                load.Game?.Dispose();
            }

            Assert.IsFalse(_dir.HasCommission, "La fundición del encargo se levanta al reunir el material.");
            Assert.AreEqual(1, _dir.CommissionsBuilt);
            Assert.AreEqual(2, _lines.CountOf(Foundry));
            Assert.IsTrue(Noted("OBRA CON MATERIAL ACOPIADO: " + what + " (ENCARGO DEL MANDO)"));
            Assert.AreEqual(SmeltBrass, _lines.Lines[_lines.Lines.Count - 1].Recipe.Id);
            Assert.IsTrue(salvage.Enabled);
            model.Refresh(_game);
            Assert.IsFalse(model.CommissionActive);
            StringAssert.Contains("1 ENCARGO LEVANTADO", model.SummaryText);

            // Un encargo se retira; retirar las obras anula el pendiente.
            SetAmount(ItemKeys.Scrap, 0);
            Assert.AreEqual(LineOrderStatus.Done, Run(new CommissionBuildCommand(Press)).Status);
            Assert.AreEqual(LineOrderStatus.Done, Run(new CancelCommissionCommand()).Status);
            Assert.IsFalse(_dir.HasCommission);
            Assert.IsTrue(Noted("EL MANDO RETIRA EL ENCARGO: CONSTRUIR "));
            Assert.AreEqual(LineOrderStatus.NoChange, Run(new CancelCommissionCommand()).Status);
            Assert.AreEqual(LineOrderStatus.Done, Run(new CommissionBuildCommand(Press)).Status);
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetDelegationCommand(Delegation.Works, false)).Status);
            Assert.IsFalse(_dir.HasCommission);
            Assert.IsTrue(Noted("ENCARGO DE OBRA ANULADO AL RETIRAR LAS OBRAS"));
        }

        /// <summary>Vuelve a empezar con una partida nueva, como la de cada prueba.</summary>
        private void Again()
        {
            TearDown();
            SetUp();
        }

        [Test]
        public void TheComposedDirectorateTextsSayWhatTheStringsSaid()
        {
            var t = new TextComposer();
            double[] values =
            {
                0, -0.0, 0.04, 0.05, 0.049999, 0.95, 0.96, 1, 1.04, 1.05, 2.5, 9.95, 12.3456, 42, 99.94, 99.95, 99.96, 100, 100.4, 100.5, 999.5,
                1000, 1234.5, 99999.5, 1e6, 123456789, -0.04, -0.05, -1.25, -99.95, -100, -1234.5, double.NaN, double.PositiveInfinity, double.NegativeInfinity,
            };
            foreach (double v in values)
            {
                Assert.AreEqual(DirectorateModel.Number(v), DirectorateModel.AddNumber(t.Begin(), v).ToString(), "cantidad " + v.ToString("R", CultureInfo.InvariantCulture));
                Assert.AreEqual("X, Y " + DirectorateModel.Number(v), DirectorateModel.AddNumber(t.Begin().Add("X, Y "), v).ToString(), "cantidad tras otro texto con coma " + v.ToString("R", CultureInfo.InvariantCulture));
                Assert.AreEqual(DirectorateModel.Hours(v), DirectorateModel.AddHours(t.Begin(), v).ToString(), "horas " + v.ToString("R", CultureInfo.InvariantCulture));
            }

            foreach (double h in DirectorateState.CoverageSteps) Assert.AreEqual(DirectorateModel.Hours(h), DirectorateModel.AddHours(t.Begin(), h).ToString());
            foreach (long m in new long[] { long.MinValue, -61, -1, 0, 1, 9, 59, 60, 61, 69, 70, 119, 120, 125, 599, 600, 1439, 1440, 1441, 100000, long.MaxValue })
            {
                Assert.AreEqual(DirectorateModel.Age(m), DirectorateModel.AddAge(t.Begin(), m).ToString(), "edad " + m);
            }

            int commissions = 0;
            foreach (LineDefinition type in _lines.Definitions)
            {
                Assert.AreEqual(DirectorateState.CommissionText(type, null), DirectorateState.AddCommissionText(t.Begin(), type, null).ToString(), type.Id);
                foreach (RecipeDefinition recipe in _lines.Recipes)
                {
                    Assert.AreEqual(DirectorateState.CommissionText(type, recipe), DirectorateState.AddCommissionText(t.Begin().Add("> "), type, recipe).ToString().Substring(2), type.Id + " · " + recipe.Id);
                    commissions++;
                }
            }

            Assert.Greater(commissions, 20);
            Assert.Throws<ArgumentNullException>(() => DirectorateModel.AddNumber(null, 1));
            Assert.Throws<ArgumentNullException>(() => DirectorateModel.AddHours(null, 1));
            Assert.Throws<ArgumentNullException>(() => DirectorateModel.AddAge(null, 1));
            Assert.Throws<ArgumentNullException>(() => DirectorateState.AddCommissionText(null, _lines.Definitions.Require(Foundry), null));
        }

        [Test]
        public void TheDirectoratePanelComposesWhatItShowedAndKeepsTheStringsThatSayTheSame()
        {
            var seen = new HashSet<string>();
            var check = new DirectoratePanelCheck(seen);
            void Look(string where) => check.Check(_game, where);
            void Walk(string where, int minutes)
            {
                for (int m = 0; m < minutes; m += 5)
                {
                    Minutes(5);
                    Look(where + " +" + (m + 5) + " MIN");
                }
            }

            // Sin lo que falta, un acopio con su prensa parada; con el equilibrio, el tope de FUN-1 y su diario.
            ProductionLine foundry = Build(Foundry, SmeltBrass, 1);
            ProductionLine press = Build(Press, Press556, 4);
            _brass = false;
            SetAmount(ItemKeys.Brass, 0);
            Minutes(240);
            Authorize();
            Look("sin competencias");
            DirectorateModel.SetDelegation(_game, Delegation.Works, true);
            _game.Step(1);
            Look("obras");
            DirectorateModel.SetDelegation(_game, Delegation.Balance, true);
            _game.Step(1);
            Look("obras y equilibrio");
            Walk("hacia el acopio", 10);
            Assert.IsTrue(_dir.AcopioActive);
            Assert.AreEqual(LineOrderStatus.Done, Run(new CommissionBuildCommand(Press)).Status);
            Look("encargo durante el acopio");

            // Un guardado cuya primera línea parada ya no existe: el panel la salta y nombra la otra.
            Assert.AreEqual(1, _dir.Paused.Count);
            JsonObject saved = _dir.CaptureState();
            var paused = new JsonArray().Add("line.gone");
            foreach (string key in _dir.Paused) paused.Add(key);
            saved.GetObject("acopio").Set("paused", paused);
            _dir.RestoreState(saved, new RestoreContext(_game.Context));
            Assert.AreEqual("line.gone", _dir.Paused[0]);
            Look("guardado con una línea parada que ya no existe");
            StringAssert.StartsWith("PARADAS HASTA REUNIRLO: ", check.Model.PausedText);
            seen.Add("parada que ya no existe");
            paused = new JsonArray();
            for (int i = 1; i < _dir.Paused.Count; i++) paused.Add(_dir.Paused[i]);
            saved.GetObject("acopio").Set("paused", paused);
            _dir.RestoreState(saved, new RestoreContext(_game.Context));
            Assert.AreEqual(1, _dir.Paused.Count);
            Look("guardado sin ella");
            Walk("acopio", 40);
            check.Hidden();
            Look("vuelve a mostrarse");
            Walk("acopio y después", 60);
            DirectorateModel.CycleCoverage(_game, check.Model.CoverageHours);
            _game.Step(1);
            Look("cobertura de 4 h");
            Walk("horas después", 180);
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetDelegationCommand(Delegation.Balance, false)).Status);
            Look("sin el equilibrio");
            Walk("sin el equilibrio", 20);
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetDelegationCommand(Delegation.Works, false)).Status);
            Look("sin competencias otra vez");

            // Un encargo sin material, en acopio y levantado.
            Again();
            Authorize();
            Delegate(Delegation.Works);
            Look("obras sin líneas");
            Build(Foundry, "rec.auto.salvage", 1);
            _scrap = -1;
            _brass = false;
            SetAmount(ItemKeys.Scrap, 100);
            SetAmount(ItemKeys.Brass, 60);
            Assert.AreEqual(LineOrderStatus.Done, Run(new CommissionBuildCommand(Foundry, SmeltBrass)).Status);
            Look("encargo sin material");
            Walk("encargo", 240);
            Assert.AreEqual(1, _dir.CommissionsBuilt);
            _scrap = 500;
            _brass = true;
            Minutes(2);
            Assert.AreEqual(LineOrderStatus.Done, Run(new CommissionBuildCommand(Press)).Status);
            Look("encargo con material");
            Walk("tras el encargo", 30);

            // Una obra aplazada; y el cuello de botella sostenido, la obra y el intervalo hasta la siguiente.
            Again();
            Build(Foundry, SmeltBrass, 1);
            Build(Press, Press556, 4);
            _brass = false;
            SetAmount(ItemKeys.Brass, 0);
            Minutes(240);
            _scrap = 30;
            Authorize();
            Delegate(Delegation.Works);
            Walk("obra aplazada", 20);
            Assert.AreEqual(1, _dir.WorksDeferred);
            Again();
            Authorize();
            _primer = false;
            Build(Press, Press556, 2);
            Delegate(Delegation.Works);
            Walk("cuello de botella sostenido", 90);
            Assert.Greater(_dir.WorksDone, 0);

            // Un guardado con la última obra a un minuto del intervalo y después a cuatro: la próxima obra dice la espera.
            foreach (int left in new[] { 1, 4 })
            {
                JsonObject worked = _dir.CaptureState().Set("lastWork", _dir.Minute - DirectorateState.WorkIntervalMinutes + left);
                _dir.RestoreState(worked, new RestoreContext(_game.Context));
                Look("la próxima obra en " + left + " MIN");
                StringAssert.EndsWith(" · INTERVALO ENTRE OBRAS: " + left + " MIN", check.Model.WorksText);
            }

            Delegate(Delegation.Balance);
            Walk("tope de cebadores", 30);
            ProductionLine primers = _lines.Lines.First(l => l.DirectedTarget && l.Recipe.Outputs[0].Item.Equals(Item(ItemKeys.Primer)));

            // Un octavo del tope: el 12,5 % se redondea al par, como siempre («12 %», no «13 %»).
            _eco.Base.SetAmount(Item(ItemKeys.Primer), primers.TargetStock * 0.125);
            Look("un octavo del tope");
            _eco.Base.SetAmount(Item(ItemKeys.Primer), primers.TargetStock * 0.625);
            Look("cinco octavos del tope");

            // Órdenes delegadas y un cuello de botella que no se resuelve con obra.
            Again();
            Build(Foundry, SmeltBrass, 1);
            Build(Press, null, 1);
            _eco.Base.SetCapacity(Item(ItemKeys.Scrap), 600);
            SetAmount(ItemKeys.Brass, 0);
            _brass = false;
            _scrap = 600;
            Minutes(30);
            Authorize();
            Delegate(Delegation.Works);
            Delegate(Delegation.Orders);
            Walk("órdenes", 30);
            Assert.Greater(_dir.OrdersApplied, 0);

            // La cobertura elevada por un tope que frena a un consumidor.
            Again();
            Build(Foundry, SmeltBrass, 3);
            Build(Press, Press556, 3);
            _brass = false;
            SetAmount(ItemKeys.Brass, 0);
            _eco.Base.SetCapacity(Item(ItemKeys.Brass), 8);
            Authorize();
            Delegate(Delegation.Balance);
            Delegate(Delegation.Orders);
            Delegate(Delegation.Works);
            Walk("cobertura elevada", 120);
            Assert.Greater(_dir.CoverageRaises, 0);

            string[] required =
            {
                "oculto", "sin competencias", "una competencia", "varias competencias", "tres competencias", "una orden", "una obra", "varias obras",
                "acopio", "ajustes de tope", "obra aplazada", "encargo levantado", "cobertura", "cobertura elevada", "acopio con coste", "paradas",
                "encargo en acopio", "encargo a la espera", "encargo con material", "encargo sin material", "sin encargos", "obras en el mando",
                "obras: acopio en curso", "obra del encargo", "sin cuello", "sin obra", "próxima obra", "sostenido", "intervalo", "tope", "tope con consumo",
                "tope elevado", "sin unidad", "medio punto", "parada que ya no existe", "intervalo de un minuto", "edad ahora", "edad en minutos", "edad en horas", "diario lleno", "tablero sin competencias",
                "tablero con acopio", "edad desplazada",
            };
            foreach (string r in required) Assert.IsTrue(seen.Contains(r), "Sin pasar por «" + r + "»: " + string.Join(", ", seen.OrderBy(x => x)));
            string counts = " (" + check.Checks + " comprobaciones, " + check.Held + " sin recomponer, " + check.Kept + " conservadas, " + check.Shifted + " desplazadas, " + check.Reused + " filas)";
            Assert.Greater(check.Checks, 150, counts);
            Assert.GreaterOrEqual(check.Held, check.Checks, "Con la misma firma no recompone" + counts);
            Assert.Greater(check.Kept, 1500, "Lo que dice lo mismo conserva su cadena" + counts);
            Assert.Greater(check.Shifted, 8, "La edad que ya decía otra fila conserva su cadena" + counts);
            Assert.Greater(check.Reused, 900, "Las filas se reutilizan" + counts);
        }

        [Test]
        public void TheDirectoratePanelRecomposesWithoutAllocatingWhenWhatItSaysHoldsStill()
        {
            var model = new DirectorateModel();
            void HoldsStill(string where, ItemId item, double amount)
            {
                _eco.Base.SetAmount(item, amount);
                model.Refresh(_game);
                model.Refresh(_game);
                Dictionary<string, string> before = PanelTexts.Of(model, 4);
                List<BalanceRow> rows = model.Balance.ToList();
                List<JournalRow> notes = model.Journal.ToList();
                int compositions = model.Compositions;
                long bytes = 0;
                for (int i = 0; i < 200; i++)
                {
                    // Lo reunido de una partida del acopio cambia por encima de lo que pide: "LAT 25/25".
                    _eco.Base.SetAmount(item, amount + ((i + 1) & 1));
                    long start = GC.GetAllocatedBytesForCurrentThread();
                    model.Refresh(_game);
                    bytes += GC.GetAllocatedBytesForCurrentThread() - start;
                }

                Assert.AreEqual(compositions + 200, model.Compositions, where + ": recompone en cada refresco.");
                Dictionary<string, string> now = PanelTexts.Of(model, 4);
                Assert.AreEqual(before.Count, now.Count, where);
                foreach (KeyValuePair<string, string> text in before) Assert.AreSame(text.Value, now[text.Key], where + " · " + text.Key);
                CollectionAssert.AreEqual(rows, model.Balance.ToList(), where + ": las mismas filas.");
                CollectionAssert.AreEqual(notes, model.Journal.ToList(), where + ": las mismas anotaciones.");
                Assert.Less(bytes, 64, where + ": sin reservas al recomponer lo que dice lo mismo: " + bytes + " B en 200 recomposiciones.");
            }

            Build(Foundry, SmeltBrass, 1);
            Build(Press, Press556, 4);
            _brass = false;
            SetAmount(ItemKeys.Brass, 0);
            Minutes(240);
            Authorize();
            Delegate(Delegation.Works);
            Minutes(10);
            Assert.IsTrue(_dir.AcopioActive);
            var cost = new List<ItemAmount>();
            for (int i = 0; i < _dir.AcopioCost.Count; i++) cost.Add(_dir.AcopioCost[i]);
            ItemAmount brass = cost.First(a => a.Item.Equals(Item(ItemKeys.Brass)));
            HoldsStill("acopio", brass.Item, Math.Ceiling(brass.Amount) + 5);
            StringAssert.Contains(" · ", model.AcopioText);
            Assert.AreEqual("SIN ENCARGOS DEL MANDO", model.CommissionText);

            // Con un encargo que espera al acopio, el equilibrio delegado y más anotaciones.
            _eco.Base.SetAmount(brass.Item, 0);
            Assert.AreEqual(LineOrderStatus.Done, Run(new CommissionBuildCommand(Press)).Status);
            Delegate(Delegation.Balance);
            Minutes(11);
            Assert.IsTrue(_dir.AcopioActive);
            HoldsStill("acopio con un encargo a la espera", brass.Item, Math.Ceiling(brass.Amount) + 5);
            StringAssert.Contains("A LA ESPERA DEL ACOPIO EN CURSO", model.CommissionText);
            StringAssert.StartsWith("DIRECCIÓN: OBRAS · EQUILIBRIO", model.DashboardText);
            Assert.Greater(model.Journal.Count, 2);
        }
    }

    /// <summary>
    /// La dirección de producción frente a un panel recién creado y a la concatenación de siempre (0.0.96): solo recompone
    /// cuando cambia su firma, y entonces dice lo mismo; lo que no cambia es la misma cadena y las filas se reutilizan.
    /// </summary>
    internal sealed class DirectoratePanelCheck
    {
        private Dictionary<string, string> _last;
        private readonly List<string> _ages = new List<string>();
        private readonly List<BalanceRow> _rows = new List<BalanceRow>();
        private readonly List<JournalRow> _notes = new List<JournalRow>();
        public int Checks;
        public int Held;
        public int Kept;
        public int Changed;
        public int Shifted;
        public int Reused;
        public readonly HashSet<string> Seen;

        public DirectoratePanelCheck(HashSet<string> seen) => Seen = seen;

        public DirectorateModel Model { get; } = new DirectorateModel();

        /// <summary>Sin partida el panel se oculta; al volver recompone.</summary>
        public void Hidden()
        {
            Model.Refresh(null);
            Assert.IsFalse(Model.Visible);
            Assert.AreEqual(string.Empty, Model.DashboardText);
            Seen.Add("oculto");
            _last = null;
        }

        public void Check(GameManager game, string where)
        {
            int before = Model.Compositions;
            Model.Refresh(game);
            Assert.IsTrue(Model.Visible, where);
            Dictionary<string, string> now = PanelTexts.Of(Model, 4);
            if (Model.Compositions == before)
            {
                // Con la misma firma no recompone: todo sigue siendo la misma cadena.
                Assert.IsNotNull(_last, where);
                foreach (KeyValuePair<string, string> kv in now) Assert.AreSame(_last[kv.Key], kv.Value, where + kv.Key);
                Held++;
                return;
            }

            var fresh = new DirectorateModel();
            fresh.Refresh(game);
            PanelTexts.AreEqual(PanelTexts.Of(fresh, 4), now, where + " (recién creado) ");
            AsBefore(game, where);
            PanelTexts.Kept(_last, now, where + " ", ref Kept, ref Changed);
            Rows(where);
            _last = now;
            Checks++;

            // Otra vez sin ciclo de por medio: la misma firma, nada que recomponer.
            int composed = Model.Compositions;
            Model.Refresh(game);
            Assert.AreEqual(composed, Model.Compositions, where + ": sin cambios no recompone.");
            foreach (KeyValuePair<string, string> kv in PanelTexts.Of(Model, 4)) Assert.AreSame(now[kv.Key], kv.Value, where + kv.Key);
            Held++;
        }

        private void Rows(string where)
        {
            for (int i = 0; i < _rows.Count && i < Model.Balance.Count; i++)
            {
                Assert.AreSame(_rows[i], Model.Balance[i], where + " · tope [" + i + "]: la fila se reutiliza.");
                Reused++;
            }

            for (int i = 0; i < _notes.Count && i < Model.Journal.Count; i++)
            {
                Assert.AreSame(_notes[i], Model.Journal[i], where + " · diario [" + i + "]: la fila se reutiliza.");
                Reused++;
            }

            // La edad que ya decía otra fila conserva la cadena de aquella.
            for (int i = 0; i < Model.Journal.Count; i++)
            {
                string age = Model.Journal[i].AgeText;
                bool equal = false;
                int at = -1;
                for (int j = 0; j < _ages.Count; j++)
                {
                    if (_ages[j] != age) continue;
                    equal = true;
                    if (!ReferenceEquals(_ages[j], age)) continue;
                    at = j;
                    if (j == i) break;
                }

                if (!equal) continue;
                Assert.GreaterOrEqual(at, 0, where + " · edad [" + i + "]: la que ya decía otra fila conserva su cadena: " + age);
                if (at != i)
                {
                    Shifted++;
                    Seen.Add("edad desplazada");
                }
            }

            _rows.Clear();
            _rows.AddRange(Model.Balance);
            _notes.Clear();
            _notes.AddRange(Model.Journal);
            _ages.Clear();
            for (int i = 0; i < Model.Journal.Count; i++) _ages.Add(Model.Journal[i].AgeText);
        }

        /// <summary>La composición de antes (0.0.25–0.0.90), tal cual, frente a lo que dice el panel.</summary>
        private void AsBefore(GameManager game, string where)
        {
            DirectorateState state = game.Context.Services.Get<DirectorateState>();
            DiagnosticsState diag = game.Context.Services.Get<DiagnosticsState>();
            EconomyState economy = game.Context.Services.Get<EconomyState>();
            LineState lines = game.Context.Services.Get<LineState>();
            ResourceBrake primary = diag.Primary;
            ItemCatalog catalog = economy.Catalog;
            Stockpile stock = economy.Base;
            int delegated = 0;
            var names = new StringBuilder();
            for (int i = 0; i < Model.Delegations.Count; i++)
            {
                DelegationRow row = Model.Delegations[i];
                bool on = state.IsDelegated(row.Delegation);
                Assert.AreEqual(on, row.On, where + " · competencia " + i);
                Assert.AreEqual(on ? "DELEGADA" : "EN EL MANDO", row.StateText, where);
                Assert.AreEqual(on ? "RETIRAR" : "DELEGAR", row.ActionText, where);
                if (!on) continue;
                delegated++;
                if (names.Length > 0) names.Append(" · ");
                names.Append(ShortName(row.Delegation));
            }

            string summary = delegated == 0
                ? "DIRECCIÓN DE PRODUCCIÓN: SIN COMPETENCIAS DELEGADAS. EL MANDO DA TODAS LAS ÓRDENES"
                : "DIRECCIÓN DE PRODUCCIÓN: " + Count(delegated, "COMPETENCIA DELEGADA", "COMPETENCIAS DELEGADAS") + " · " + Count(state.OrdersApplied, "ORDEN", "ÓRDENES")
                  + " · " + Count(state.WorksDone, "OBRA", "OBRAS") + " · " + Count(state.Acopios, "ACOPIO", "ACOPIOS") + " · " + Count(state.TargetsSet, "AJUSTE DE TOPE", "AJUSTES DE TOPE")
                  + (state.WorksDeferred > 0 ? " · " + Count(state.WorksDeferred, "OBRA APLAZADA", "OBRAS APLAZADAS") : string.Empty)
                  + (state.CommissionsBuilt > 0 ? " · " + Count(state.CommissionsBuilt, "ENCARGO LEVANTADO", "ENCARGOS LEVANTADOS") : string.Empty);
            Assert.AreEqual(summary, Model.SummaryText, where + " · resumen");
            Assert.AreEqual(state.CoverageHours, Model.CoverageHours, where);
            int raised = state.RaisedCount;
            string coverage = "COBERTURA DE EQUILIBRIO: " + Hours(state.CoverageHours) + " DEL CONSUMO NOMINAL"
                + (raised > 0 ? " · " + Count(raised, "ARTÍCULO ELEVADO", "ARTÍCULOS ELEVADOS") + " POR FRENAR A SUS CONSUMIDORES" : string.Empty);
            Assert.AreEqual(coverage, Model.CoverageText, where + " · cobertura");

            // Acopio en curso.
            Assert.AreEqual(state.AcopioActive, Model.AcopioActive, where);
            string acopio = string.Empty, paused = string.Empty;
            double progress = 0;
            if (state.AcopioActive)
            {
                var cost = new StringBuilder();
                double worst = 1;
                if (state.AcopioCost != null)
                {
                    for (int i = 0; i < state.AcopioCost.Count; i++)
                    {
                        ItemAmount a = state.AcopioCost[i];
                        double have = stock.Get(a.Item);
                        worst = Math.Min(worst, a.Amount > 1e-9 ? Math.Min(1, have / a.Amount) : 1);
                        if (cost.Length > 0) cost.Append(" · ");
                        cost.Append(catalog[a.Item].Abbreviation).Append(' ').Append(Num(Math.Min(have, a.Amount))).Append('/').Append(Num(a.Amount));
                    }
                }

                progress = worst;
                acopio = "ACOPIO PARA " + state.AcopioText + (cost.Length > 0 ? ": " + cost : string.Empty) + " · " + (state.Minute - state.AcopioSince) + " DE "
                         + state.AcopioMinutesAllowed + " MIN";
                var stopped = new StringBuilder();
                for (int i = 0; i < state.Paused.Count; i++)
                {
                    ProductionLine l;
                    if (!lines.TryGet(state.Paused[i], out l)) continue;
                    if (stopped.Length > 0) stopped.Append(", ");
                    stopped.Append(l.Callsign);
                }

                paused = stopped.Length > 0 ? "PARADAS HASTA REUNIRLO: " + stopped : "SIN LÍNEAS PARADAS: SE ESPERA A LA FABRICACIÓN";
                Seen.Add("acopio");
                if (cost.Length > 0) Seen.Add("acopio con coste");
                Seen.Add(stopped.Length > 0 ? "paradas" : "sin paradas");
            }

            Assert.AreEqual(progress, Model.AcopioProgress, where);
            Assert.AreEqual(acopio, Model.AcopioText, where + " · acopio");
            Assert.AreEqual(paused, Model.PausedText, where + " · paradas");

            // Encargo del mando.
            Assert.AreEqual(state.HasCommission, Model.CommissionActive, where);
            string commission;
            if (state.HasCommission)
            {
                LineDefinition def;
                RecipeDefinition recipe = null;
                string what = state.CommissionType;
                if (lines.Definitions.TryGet(state.CommissionType, out def))
                {
                    if (state.CommissionRecipe != null) lines.Recipes.TryGet(state.CommissionRecipe, out recipe);
                    what = DirectorateState.CommissionText(def, recipe);
                }

                string status = state.AcopioCommission ? "EN ACOPIO"
                    : state.AcopioActive ? "A LA ESPERA DEL ACOPIO EN CURSO"
                    : def != null && stock.CanAfford(def.BuildCost) ? "MATERIAL REUNIDO: SE LEVANTA EN LA PRÓXIMA OBRA"
                    : "SIN MATERIAL: ACOPIO EN LA PRÓXIMA OBRA";
                commission = "ENCARGO DEL MANDO: " + what + " · RECIBIDO " + Age(state.Minute - state.CommissionSince) + " · " + status;
                Seen.Add(state.AcopioCommission ? "encargo en acopio" : state.AcopioActive ? "encargo a la espera" : status.StartsWith("MATERIAL", StringComparison.Ordinal) ? "encargo con material" : "encargo sin material");
            }
            else
            {
                commission = "SIN ENCARGOS DEL MANDO";
                Seen.Add("sin encargos");
            }

            Assert.AreEqual(commission, Model.CommissionText, where + " · encargo");

            // Próxima obra.
            string works;
            if (!state.IsDelegated(Delegation.Works))
            {
                works = "OBRAS EN EL MANDO: LA DIRECCIÓN NO ORDENA AMPLIACIONES NI CONSTRUCCIONES";
                Seen.Add("obras en el mando");
            }
            else if (state.AcopioActive)
            {
                works = "OBRAS: ACOPIO EN CURSO";
                Seen.Add("obras: acopio en curso");
            }
            else if (state.HasCommission)
            {
                works = "PRÓXIMA OBRA: ENCARGO DEL MANDO · OBRAS PROPIAS EN ESPERA";
                Seen.Add("obra del encargo");
            }
            else if (primary == null || primary.Worst == null)
            {
                works = "OBRAS: SIN CUELLO DE BOTELLA PRINCIPAL";
                Seen.Add("sin cuello");
            }
            else if (!LineDiagnosis.IsWork(primary.Worst.Remedy))
            {
                works = "OBRAS: EL CUELLO DE BOTELLA PRINCIPAL NO SE RESUELVE CON OBRA (" + DiagnosisText.Remedy(primary.Worst, catalog) + ")";
                Seen.Add("sin obra");
            }
            else
            {
                int sustained = diag.SustainedMinutes(primary);
                long wait = DirectorateState.WorkIntervalMinutes - (state.Minute - state.LastWorkMinute);
                works = "PRÓXIMA OBRA: " + DiagnosisText.Remedy(primary.Worst, catalog)
                        + (sustained < DirectorateState.SustainMinutes ? " · CUELLO DE BOTELLA SOSTENIDO " + sustained + " DE " + DirectorateState.SustainMinutes + " MIN" : string.Empty)
                        + (wait > 0 ? " · INTERVALO ENTRE OBRAS: " + wait + " MIN" : string.Empty);
                Seen.Add("próxima obra");
                if (sustained < DirectorateState.SustainMinutes) Seen.Add("sostenido");
                if (wait > 0) Seen.Add("intervalo");
                if (wait == 1) Seen.Add("intervalo de un minuto");
            }

            Assert.AreEqual(works, Model.WorksText, where + " · obras");

            // Líneas con tope de equilibrio.
            int n = 0;
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                ProductionLine l = lines.Lines[i];
                if (!l.DirectedTarget || !l.HasTarget) continue;
                Assert.Less(n, Model.Balance.Count, where + " · topes");
                BalanceRow row = Model.Balance[n++];
                ItemId item = l.Recipe.Outputs[0].Item;
                double demand = diag.Demand(item), have = stock.Get(item);
                string unit = Unit(catalog, item);
                double fill = Math.Min(1, have / Math.Max(1e-9, l.TargetStock));
                bool high = state.CoverageOf(item) > state.CoverageHours + 1e-9;
                Assert.AreEqual(l.Key, row.Key, where);
                Assert.AreEqual(l.Callsign, row.Callsign, where);
                Assert.AreEqual(catalog[item].Name, row.ItemName, where);
                Assert.AreEqual(fill, row.Fill, where);
                Assert.AreEqual(high, row.Raised, where);
                Assert.AreEqual("TOPE " + Num(l.TargetStock) + unit + (demand > 1e-9 ? " · " + (l.TargetStock / demand).ToString("0.0", CultureInfo.InvariantCulture) + " H DE CONSUMO" : string.Empty)
                                + (high ? " · COBERTURA ELEVADA A " + Hours(state.CoverageOf(item)) : string.Empty), row.TargetText, where + " · tope " + l.Callsign);
                Assert.AreEqual("EXISTENCIAS " + Num(have) + unit + " (" + Math.Round(fill * 100).ToString(CultureInfo.InvariantCulture) + " % DEL TOPE)", row.StockText, where + " · existencias " + l.Callsign);
                Assert.AreEqual("FABRICACIÓN " + Num(diag.Supply(item)) + "/H · CONSUMO " + Num(demand) + "/H", row.FlowText, where + " · flujo " + l.Callsign);
                Seen.Add("tope");
                if (demand > 1e-9) Seen.Add("tope con consumo");
                if (high) Seen.Add("tope elevado");
                if (unit.Length == 0) Seen.Add("sin unidad");
                if (fill * 100 % 1 == 0.5) Seen.Add("medio punto");
            }

            Assert.AreEqual(n, Model.Balance.Count, where + " · topes");

            // Diario, de lo más reciente a lo más antiguo.
            IReadOnlyList<DirectorateEntry> entries = state.Journal;
            int shown = Math.Min(DirectorateModel.MaxJournal, entries.Count);
            Assert.AreEqual(shown, Model.Journal.Count, where + " · diario");
            for (int i = 0; i < shown; i++)
            {
                DirectorateEntry e = entries[entries.Count - 1 - i];
                JournalRow row = Model.Journal[i];
                Assert.AreEqual(e.Kind, row.Kind, where);
                Assert.AreEqual(e.Text, row.Text, where);
                long age = state.Minute - e.Minute;
                Assert.AreEqual(Age(age), row.AgeText, where + " · edad [" + i + "]");
                if (age <= 0) Assert.AreSame("AHORA", row.AgeText, where + " · edad [" + i + "]: la de siempre, sin componerla.");
                Seen.Add(age <= 0 ? "edad ahora" : age < 60 ? "edad en minutos" : "edad en horas");
            }

            if (shown == DirectorateModel.MaxJournal) Seen.Add("diario lleno");
            string dashboard = delegated == 0
                ? "DIRECCIÓN: SIN COMPETENCIAS DELEGADAS"
                : "DIRECCIÓN: " + names + " · " + Count(state.OrdersApplied, "ORDEN", "ÓRDENES") + " · " + Count(state.WorksDone, "OBRA", "OBRAS")
                  + (state.AcopioActive ? " · ACOPIO PARA " + state.AcopioText + " (" + Math.Round(progress * 100).ToString(CultureInfo.InvariantCulture) + " %)" : string.Empty);
            Assert.AreEqual(dashboard, Model.DashboardText, where + " · tablero");

            Seen.Add(delegated == 0 ? "sin competencias" : delegated == 1 ? "una competencia" : "varias competencias");
            if (delegated == 3) Seen.Add("tres competencias");
            if (delegated == 0) Seen.Add("tablero sin competencias");
            if (delegated > 0 && state.AcopioActive) Seen.Add("tablero con acopio");
            if (state.OrdersApplied > 0) Seen.Add(state.OrdersApplied == 1 ? "una orden" : "órdenes");
            if (state.WorksDone > 0) Seen.Add(state.WorksDone == 1 ? "una obra" : "varias obras");
            if (state.TargetsSet > 0) Seen.Add("ajustes de tope");
            if (state.WorksDeferred > 0) Seen.Add("obra aplazada");
            if (state.CommissionsBuilt > 0) Seen.Add("encargo levantado");
            Seen.Add("cobertura");
            if (raised > 0) Seen.Add("cobertura elevada");
        }

        private static string ShortName(Delegation d) => d == Delegation.Orders ? "ÓRDENES" : d == Delegation.Works ? "OBRAS" : "EQUILIBRIO";

        private static string Hours(double hours) => hours.ToString("0.#", CultureInfo.InvariantCulture) + " H";

        private static string Age(long minutes)
        {
            if (minutes <= 0) return "AHORA";
            if (minutes < 60) return "HACE " + minutes + " MIN";
            return "HACE " + (minutes / 60) + " H " + (minutes % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        private static string Unit(ItemCatalog catalog, ItemId item)
        {
            string unit = catalog[item].Unit;
            return string.IsNullOrEmpty(unit) ? string.Empty : " " + unit;
        }

        private static string Count(int n, string one, string many) => n.ToString(CultureInfo.InvariantCulture) + " " + (n == 1 ? one : many);

        private static string Num(double v)
        {
            if (Math.Abs(v) >= 100) return Math.Round(v).ToString("#,0", CultureInfo.InvariantCulture).Replace(',', ' ');
            return v.ToString(Math.Abs(v - Math.Round(v)) < 0.05 ? "0" : "0.0", CultureInfo.InvariantCulture);
        }
    }
}
