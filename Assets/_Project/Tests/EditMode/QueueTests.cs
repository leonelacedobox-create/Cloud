using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Lines;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.17: colas de fabricación por línea con despacho automático.</summary>
    public sealed class QueueTests
    {
        private const string Auto9 = "rec.auto.press.9mm";
        private const string Auto556 = "rec.auto.press.556";
        private const string AutoPrimer = "rec.auto.primer";
        private const string Primer = "cmp.primer";

        private GameManager _game;
        private EconomyState _eco;
        private LineState _lines;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _eco = _game.Context.Services.Get<EconomyState>();
            _lines = _game.Context.Services.Get<LineState>();
            _tps = _game.Config.TicksPerSecond;
            // Sin desgaste: el mantenimiento no interfiere en el despacho.
            _game.Context.Modifiers.SetSource("test.nowear", new[] { new StatModifier(StatKeys.IndustryWear, ModifierKind.Multiply, 0) });
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private double Amount(string key) => _eco.Base.Get(_eco.Catalog.Require(key));

        private void SetAmount(string key, double amount) => _eco.Base.SetAmount(_eco.Catalog.Require(key), amount);

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private bool Logged(string text) => _game.Log.FindLatestContaining(text).IsValid;

        private string Matching(string text)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < _game.Log.Count; i++)
            {
                if (_game.Log[i].Message.Contains(text)) sb.Append(_game.Log[i].Message).Append(" | ");
            }

            return sb.ToString();
        }

        private void Until(System.Func<bool> condition, int maxSeconds = 2000)
        {
            for (int i = 0; i < maxSeconds * _tps && !condition(); i++) _game.Step(1);
            Assert.IsTrue(condition(), "Condición no alcanzada en " + maxSeconds + " min.");
        }

        /// <summary>Prensa con una o dos máquinas y materia prima holgada, salvo fulminantes.</summary>
        private ProductionLine Press(int machines = 1)
        {
            _game.Context.Services.Get<UnlockState>().GrantSilently("unl.lines.press");
            SetAmount(ItemKeys.Scrap, 900);
            SetAmount(ItemKeys.Brass, 200);
            BuildLineCommand cmd = Run(new BuildLineCommand("line.press"));
            Assert.AreEqual(LineOrderStatus.Done, cmd.Status);
            ProductionLine line;
            _lines.TryGet(cmd.LineKey, out line);
            for (int m = 1; m < machines; m++) Assert.AreEqual(LineOrderStatus.Done, Run(new ExpandLineCommand(line.Key)).Status);
            Feed();
            SetAmount(Primer, 0);
            Until(() => !line.Running, 30);
            return line;
        }

        private void Feed()
        {
            SetAmount(ItemKeys.Brass, 200);
            SetAmount(ItemKeys.Scrap, 400);
            SetAmount(ItemKeys.Chemicals, 150);
            SetAmount(ItemKeys.Powder, 40);
        }

        [Test]
        public void LotRetoolsDeliversExactAmountAndReturnsToStandingTooling()
        {
            ProductionLine line = Press(2);
            Assert.AreEqual(Auto9, line.Recipe.Id);
            QueueOrderCommand order = Run(new QueueOrderCommand(line.Key, AutoPrimer, QueueMode.Lot, 1000));
            Assert.AreEqual(LineOrderStatus.Done, order.Status);
            Assert.IsTrue(Logged("PRN-1: ORDEN DE FABRICACIÓN EN COLA (1/1): LOTE DE 1000 FULMINANTES"));
            Assert.AreEqual(Auto9, line.StandingRecipe.Id, "La primera orden fija el utillaje permanente.");
            Assert.AreEqual(AutoPrimer, line.Recipe.Id, "Sin fulminantes la prensa de 9 mm no carga: la cola monta la cebadora en el acto.");
            Assert.AreEqual(LineStatus.Retooling, line.Status);
            Assert.AreEqual(0, line.QueueActive);
            Assert.AreEqual(1, line.QueueSwitches);
            Assert.IsTrue(Logged("PRN-1: COLA DE FABRICACIÓN: PASA A LOTE DE 1000 FULMINANTES (0 ENTREGADOS) POR INICIO DE ORDEN. CAMBIO DE UTILLAJE 30 MIN"));

            double before = Amount(Primer);
            Until(() => !line.HasQueue);
            Assert.AreEqual(1000, Amount(Primer) - before, 1e-9, "2 máquinas: 400 + 400 y el último ciclo con una sola (200): lote exacto.");
            Assert.AreEqual(1, line.LotsCompleted);
            Assert.AreEqual(1, _game.Context.Counters.Get(ProductionCounters.QueueLots), 1e-9);
            Assert.IsTrue(Logged("PRN-1: ORDEN DE FABRICACIÓN CUMPLIDA: LOTE DE 1000 FULMINANTES ENTREGADO"));
            Assert.IsTrue(Logged("PRN-1: COLA DE FABRICACIÓN AGOTADA. VUELTA AL UTILLAJE PERMANENTE PRENSA AUTOMÁTICA 9MM"));
            Assert.AreEqual(Auto9, line.Recipe.Id);
            Assert.IsNull(line.StandingRecipe);
            Assert.AreEqual(LineStatus.Retooling, line.Status);
            Until(() => line.Status == LineStatus.Running || line.Status == LineStatus.Partial, 60);
        }

        [Test]
        public void StockOrderIsReplenishedWithRearmHysteresis()
        {
            ProductionLine line = Press();
            Run(new QueueOrderCommand(line.Key, AutoPrimer, QueueMode.Stock, 2000));
            Run(new QueueOrderCommand(line.Key, Auto9, QueueMode.Continuous, 0));
            Until(() => line.QueueActive == 1 && line.Recipe.Id == Auto9);
            Assert.GreaterOrEqual(Amount(Primer), 2000 - 1e-9);
            Assert.IsTrue(Logged("PRN-1: COLA DE FABRICACIÓN: PASA A CONTINUA DE CARTUCHOS 9MM POR EXISTENCIAS CUBIERTAS"));

            // La prensa consume 200 fulminantes por ciclo: al caer bajo el 80 % (1600) la orden 1 recupera la línea.
            double low = double.MaxValue;
            for (int i = 0; i < 600 * _tps; i++)
            {
                Feed();
                _game.Step(1);
                if (line.QueueSwitches > 2) low = System.Math.Min(low, Amount(Primer));
            }

            Assert.IsTrue(Logged("PASA A EXISTENCIAS DE 2000 FULMINANTES"));
            Assert.IsTrue(Logged("POR PRIORIDAD"));
            Assert.Greater(line.QueueSwitches, 4, "La línea alterna entre las dos órdenes.");
            Assert.GreaterOrEqual(low, 2000 * LineQueue.StockRearm - 200 - 1e-9, "El rearme al 80 % mantiene las existencias.");
            Assert.Greater(line.Produced, 0);
            Assert.AreEqual(2, line.Queue.Count, "Las órdenes permanentes no se retiran.");
        }

        [Test]
        public void StarvedOrderIsSkippedAfterTheWaitAndRetakenWithMaterial()
        {
            ProductionLine line = Press();
            SetAmount(Primer, 2000);
            Run(new QueueOrderCommand(line.Key, Auto9, QueueMode.Continuous, 0));
            Run(new QueueOrderCommand(line.Key, AutoPrimer, QueueMode.Continuous, 0));
            Assert.AreEqual(Auto9, line.Recipe.Id, "La orden 1 usa el utillaje montado.");
            Assert.AreEqual(0, line.QueueActive);
            Assert.IsTrue(line.IsProducing);
            SetAmount(ItemKeys.Powder, 0);
            Until(() => line.Status == LineStatus.Starved, 10);
            _game.Step((long)((LineQueue.SwitchStallSeconds - 2) * _tps));
            Assert.AreEqual(Auto9, line.Recipe.Id, "Espera antes de saltar.");
            Assert.AreEqual(LineStatus.Starved, line.Status);
            _game.Step(3 * _tps);
            Assert.AreEqual(AutoPrimer, line.Recipe.Id);
            Assert.IsTrue(Logged("PASA A CONTINUA DE FULMINANTES POR SIN MATERIAL"));
            Assert.IsFalse(Logged(") DETENIDA:"), "El salto se produce antes del parte de detención. " + Matching("DETENIDA"));

            _game.Step(60 * _tps);
            Assert.AreEqual(AutoPrimer, line.Recipe.Id, "Sin pólvora la orden 1 no reúne tres cargas.");
            SetAmount(ItemKeys.Powder, 40);
            Assert.AreEqual(10, LineQueue.ReadyCycles(line, line.Queue[0]), 1e-9, "Montaje de 30 min y ciclo de 6: material para 10 ciclos.");
            Until(() => line.Recipe.Id == Auto9, 120);
            Assert.IsTrue(Logged("PASA A CONTINUA DE CARTUCHOS 9MM POR PRIORIDAD"));
            Assert.AreEqual(0, line.QueueActive);
        }

        [Test]
        public void LockedOrderWaitsForAuthorization()
        {
            ProductionLine line = Press();
            SetAmount(Primer, 20000);
            QueueOrderCommand locked = Run(new QueueOrderCommand(line.Key, Auto556, QueueMode.Lot, 840));
            Assert.AreEqual(LineOrderStatus.Done, locked.Status);
            Assert.IsTrue(Logged("UTILLAJE PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO"));
            Until(() => line.Status == LineStatus.AtTarget, 10);
            Assert.AreEqual(Auto9, line.Recipe.Id, "Solo orden bloqueada: la cola no tiene trabajo y la línea espera.");
            StringAssert.Contains("PENDIENTES DE AUTORIZACIÓN", line.Detail);
            Run(new QueueOrderCommand(line.Key, Auto9, QueueMode.Continuous, 0));
            _game.Step(2 * _tps);
            Assert.AreEqual(1, line.QueueActive);
            Assert.IsTrue(line.IsProducing);
            Assert.AreEqual(QueueEntryState.Locked, line.Queue[0].State);

            _game.Context.Services.Get<UnlockState>().GrantSilently("unl.press.rifle");
            Feed();
            Until(() => line.Recipe.Id == Auto556, 30);
            Until(() => !line.HasQueue || line.Queue[0].Mode != QueueMode.Lot);
            Assert.AreEqual(1, line.LotsCompleted);
            Assert.AreEqual(Auto9, line.Queue[0].Recipe.Id);
        }

        [Test]
        public void CoveredQueueIdlesWithoutCyclesOrStallReports()
        {
            ProductionLine line = Press();
            SetAmount(Primer, 1000);
            SetAmount(ItemKeys.Powder, 0);
            Run(new QueueOrderCommand(line.Key, AutoPrimer, QueueMode.Stock, 800));
            long cycles = line.CyclesCompleted;
            _game.Step(120 * _tps);
            Assert.AreEqual(LineStatus.AtTarget, line.Status);
            Assert.AreEqual("COLA DE FABRICACIÓN CUBIERTA", line.Detail);
            Assert.AreEqual(cycles, line.CyclesCompleted);
            Assert.AreEqual(Auto9, line.Recipe.Id, "Nada que fabricar: no se cambia el utillaje.");
            Assert.IsFalse(Logged(") DETENIDA:"), Matching("DETENIDA"));
            SetAmount(Primer, 500);
            Until(() => line.Recipe.Id == AutoPrimer, 5);
            Until(() => Amount(Primer) >= 800, 120);
        }

        [Test]
        public void CommandsValidateReorderAdjustAndClear()
        {
            ProductionLine line = Press();
            SetAmount(Primer, 20000);
            Assert.AreEqual(LineOrderStatus.Invalid, Run(new QueueOrderCommand(line.Key, "rec.auto.salvage", QueueMode.Lot, 10)).Status);
            Assert.AreEqual(LineOrderStatus.Invalid, Run(new QueueOrderCommand(line.Key, AutoPrimer, QueueMode.Lot, 0)).Status);
            Assert.AreEqual(LineOrderStatus.Invalid, Run(new QueueOrderCommand("line.press#9", AutoPrimer, QueueMode.Lot, 10)).Status);
            Assert.AreEqual(LineOrderStatus.Done, Run(new QueueOrderCommand(line.Key, Auto9, QueueMode.Continuous, 0)).Status);
            Assert.AreEqual(LineOrderStatus.NoChange, Run(new QueueOrderCommand(line.Key, Auto9, QueueMode.Stock, 500)).Status, "Una orden permanente por utillaje.");
            for (int i = 0; i < 5; i++) Assert.AreEqual(LineOrderStatus.Done, Run(new QueueOrderCommand(line.Key, AutoPrimer, QueueMode.Lot, 1000)).Status);
            Assert.AreEqual(LineOrderStatus.LimitReached, Run(new QueueOrderCommand(line.Key, AutoPrimer, QueueMode.Lot, 1000)).Status);
            Assert.AreEqual(6, line.Queue.Count);
            Until(() => line.QueueActive == 0, 10);

            Assert.AreEqual(LineOrderStatus.Done, Run(new MoveQueueOrderCommand(line.Key, 0, +1)).Status);
            Assert.AreEqual(1, line.QueueActive, "La orden vigente conserva su identidad al moverse.");
            Assert.AreEqual(QueueMode.Continuous, line.Queue[1].Mode);
            Assert.AreEqual(LineOrderStatus.NoChange, Run(new MoveQueueOrderCommand(line.Key, 0, -1)).Status);
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetQueueAmountCommand(line.Key, 2, 1500)).Status);
            Assert.AreEqual(1500, line.Queue[2].Amount, 1e-9);
            Assert.AreEqual(LineOrderStatus.Invalid, Run(new SetQueueAmountCommand(line.Key, 1, 10)).Status, "La continua no tiene cantidad.");
            Assert.IsNotNull(LinesModel.StepQueue(_game, line.Key, 2, +1));
            _game.Step(1);
            Assert.AreEqual(2500, line.Queue[2].Amount, 1e-9, "Escalón: cinco ciclos de una máquina (1000 fulminantes).");

            RetoolLineCommand retool = Run(new RetoolLineCommand(line.Key, AutoPrimer));
            Assert.AreEqual(LineOrderStatus.Done, retool.Status);
            Assert.AreEqual(AutoPrimer, line.StandingRecipe.Id, "Con cola el cambio fija el utillaje permanente.");
            Assert.IsTrue(Logged("UTILLAJE PERMANENTE FABRICACIÓN AUTOMÁTICA DE FULMINANTES") || Logged(". SE MONTA AL AGOTAR LA COLA DE FABRICACIÓN"));
            Run(new SetLineTargetCommand(line.Key, 3000));
            Assert.IsTrue(Logged("PRN-1: TOPE PERMANENTE DE FULMINANTES FIJADO EN 3000"));

            int active = line.QueueActive;
            Assert.AreEqual(LineOrderStatus.Done, Run(new RemoveQueueOrderCommand(line.Key, 0)).Status);
            Assert.AreEqual(active - 1, line.QueueActive);
            Assert.AreEqual(LineOrderStatus.Invalid, Run(new RemoveQueueOrderCommand(line.Key, 9)).Status);
            Assert.AreEqual(LineOrderStatus.Done, Run(new ClearQueueCommand(line.Key)).Status);
            Assert.IsTrue(Logged("PRN-1: COLA DE FABRICACIÓN ANULADA (5 ÓRDENES)"));
            Until(() => line.StandingRecipe == null, 20);
            Assert.AreEqual(AutoPrimer, line.Recipe.Id, "Al vaciarse vuelve al utillaje permanente ordenado.");
            Assert.AreEqual(3000, line.TargetStock, 1e-9, "Y rige su tope permanente.");
            Assert.AreEqual(LineOrderStatus.NoChange, Run(new ClearQueueCommand(line.Key)).Status);
        }

        [Test]
        public void QueueSurvivesSaveLoadWithIdenticalHash()
        {
            ProductionLine line = Press(2);
            Run(new QueueOrderCommand(line.Key, AutoPrimer, QueueMode.Lot, 4000));
            Run(new QueueOrderCommand(line.Key, Auto9, QueueMode.Stock, 3000));
            Until(() => line.Queue[0].Delivered >= 1200);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                load.Game.Context.Modifiers.SetSource("test.nowear", _game.Context.Modifiers.GetSource("test.nowear"));
                ProductionLine restored = load.Game.Context.Services.Get<LineState>().Lines[0];
                Assert.AreEqual(2, restored.Queue.Count);
                Assert.AreEqual(line.QueueActive, restored.QueueActive);
                Assert.AreEqual(line.Queue[0].Delivered, restored.Queue[0].Delivered, 1e-12);
                Assert.AreEqual(QueueMode.Stock, restored.Queue[1].Mode);
                Assert.AreEqual(Auto9, restored.StandingRecipe.Id);
                Assert.AreEqual(line.QueueSwitches, restored.QueueSwitches);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                EconomyState eco = load.Game.Context.Services.Get<EconomyState>();
                for (int i = 0; i < 60; i++)
                {
                    Feed();
                    eco.Base.SetAmount(eco.Catalog.Require(ItemKeys.Brass), 200);
                    eco.Base.SetAmount(eco.Catalog.Require(ItemKeys.Scrap), 400);
                    eco.Base.SetAmount(eco.Catalog.Require(ItemKeys.Chemicals), 150);
                    eco.Base.SetAmount(eco.Catalog.Require(ItemKeys.Powder), 40);
                    _game.Step(50);
                    load.Game.Step(50);
                }

                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "La cola se guarda con la partida.");
                Assert.AreEqual(1, restored.LotsCompleted);
                Assert.AreEqual(1, restored.Queue.Count);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void ModelsShowQueueRowsAndDashboard()
        {
            ProductionLine line = Press();
            LinesModel.Enqueue(_game, line.Key, AutoPrimer, QueueMode.Lot, 1000);
            LinesModel.Enqueue(_game, line.Key, Auto9, QueueMode.Stock, 2000);
            _game.Step(1);
            Until(() => line.IsProducing && line.Recipe.Id == AutoPrimer, 60);
            Until(() => line.Queue[0].Delivered >= 400, 60);
            var model = new LinesModel();
            LinePanelTexts.Refresh(model, _game);
            LineCard card = model.Cards[0];
            Assert.IsTrue(card.HasQueue);
            Assert.IsTrue(card.CanQueue);
            Assert.AreEqual(2, card.QueueRows.Count);
            StringAssert.StartsWith("1 · LOTE 400/1000 FULMINANTES", card.QueueRows[0].Text);
            Assert.AreEqual("EN CURSO", card.QueueRows[0].StateText);
            Assert.IsTrue(card.QueueRows[0].Active);
            Assert.AreEqual(0.4, card.QueueRows[0].Fill, 1e-9);
            Assert.IsFalse(card.QueueRows[0].CanUp);
            Assert.IsTrue(card.QueueRows[0].CanDown);
            StringAssert.StartsWith("2 · EXISTENCIAS ", card.QueueRows[1].Text);
            StringAssert.StartsWith("COLA 2/6 · VIGENTE 1 · 1 CAMBIO · PERMANENTE 9MM", card.QueueLine);
            Assert.AreEqual("SIN TOPE PERMANENTE · RIGE AL AGOTAR LA COLA", card.TargetText);
            Assert.AreEqual(1000, card.Tooling[0].Step, 1e-9);
            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(_game);
            StringAssert.Contains("COLAS EN 1 LÍNEA (2 ÓRDENES)", dashboard.LinesText);

            LinesModel.ClearQueue(_game, line.Key);
            Until(() => line.StandingRecipe == null, 20);
            LinePanelTexts.Refresh(model, _game);
            StringAssert.StartsWith("SIN COLA DE FABRICACIÓN · RÉGIMEN PERMANENTE 9MM", model.Cards[0].QueueLine);
            Assert.AreEqual(0, model.Cards[0].QueueRows.Count);
        }
    }
}
