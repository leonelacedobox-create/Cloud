using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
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
            lines.Refresh(_game);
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
            linesModel.Refresh(_game);
            LineBuildOption option = linesModel.BuildOptions.First(o => o.TypeId == Foundry);
            Assert.IsFalse(option.CanBuild);
            Assert.IsTrue(option.CanCommission);

            Assert.AreEqual(LineOrderStatus.Done, Run(new CommissionBuildCommand(Foundry, SmeltBrass)).Status);
            Assert.AreEqual(LineOrderStatus.NoChange, Run(new CommissionBuildCommand(Foundry, SmeltBrass)).Status);
            Assert.IsTrue(_dir.HasCommission);
            string what = DirectorateState.CommissionText(_lines.Definitions.Require(Foundry), _lines.Recipes.Require(SmeltBrass));
            StringAssert.StartsWith("CONSTRUIR FUNDICIÓN DE METALES CON UTILLAJE ", what);
            Assert.IsTrue(Noted("EL MANDO ENCARGA A LA DIRECCIÓN: " + what));
            linesModel.Refresh(_game);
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
    }
}
