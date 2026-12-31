using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Recycling;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.18: programa de recuperación de vainas servidas.</summary>
    public sealed class RecyclingTests
    {
        private GameManager _game;
        private EconomyState _eco;
        private LineState _lines;
        private RecyclingState _recycling;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _eco = _game.Context.Services.Get<EconomyState>();
            _lines = _game.Context.Services.Get<LineState>();
            _recycling = _game.Context.Services.Get<RecyclingState>();
            _tps = _game.Config.TicksPerSecond;
            _game.Context.Modifiers.SetSource("test.nowear", new[] { new StatModifier(StatKeys.IndustryWear, ModifierKind.Multiply, 0) });
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private double Amount(string key) => _eco.Base.Get(_eco.Catalog.Require(key));

        private void SetAmount(string key, double amount) => _eco.Base.SetAmount(_eco.Catalog.Require(key), amount);

        private void Seconds(double seconds) => _game.Step((long)System.Math.Round(seconds * _tps));

        private double Counter(string key) => _game.Context.Counters.Get(key);

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private bool Logged(string text) => _game.Log.FindLatestContaining(text).IsValid;

        private void Grant(params string[] ids)
        {
            UnlockState u = _game.Context.Services.Get<UnlockState>();
            foreach (string id in ids) u.GrantSilently(id);
        }

        private void Until(System.Func<bool> condition, int maxSeconds = 600)
        {
            for (int i = 0; i < maxSeconds * _tps && !condition(); i++) _game.Step(1);
            Assert.IsTrue(condition(), "Condición no alcanzada en " + maxSeconds + " min.");
        }

        private ProductionLine Build(string type, string recipe = null)
        {
            BuildLineCommand cmd = Run(new BuildLineCommand(type, recipe));
            Assert.AreEqual(LineOrderStatus.Done, cmd.Status, type);
            ProductionLine line;
            _lines.TryGet(cmd.LineKey, out line);
            return line;
        }

        /// <summary>Patio de acopio despejado: solo la chatarra y el latón que pide la prueba.</summary>
        private void ClearYard()
        {
            SetAmount(ItemKeys.Scrap, 0);
            SetAmount(ItemKeys.Brass, 0);
        }

        [Test]
        public void CatalogDefinesSpentCasingsRemesasAndRecoveredTooling()
        {
            GameCatalog catalog = _game.Context.Services.Get<GameCatalog>();
            ItemCatalog items = catalog.Items;
            Assert.AreEqual(ItemCategory.Salvage, items[items.Require(ItemKeys.SpentLight)].Category);
            Assert.AreEqual(ItemCategory.Salvage, items[items.Require(ItemKeys.SpentHeavy)].Category);
            CaliberDefinition c9 = catalog.Calibers.Require("cal.9mm"), c556 = catalog.Calibers.Require("cal.556");
            Assert.IsTrue(c9.HasSpent);
            Assert.AreEqual(ItemKeys.SpentLight, items.KeyOf(c9.SpentItem));
            Assert.AreEqual(ItemKeys.SpentRifle, items.KeyOf(c556.SpentItem), "5.56 y 7.62 comparten vaina de fusil.");
            Assert.IsFalse(catalog.Calibers.Require("cal.at").HasSpent, "Los cohetes no dejan vaina recuperable.");

            Assert.AreEqual(3, _recycling.SpentCount);
            Assert.AreEqual(6000, _recycling.BaseAmount(0), 1e-9);
            Assert.AreEqual(3000, _recycling.BaseAmount(1), 1e-9, "2000 de 5.56 + 1000 de 7.62.");
            Assert.AreEqual(150, _recycling.BaseAmount(2), 1e-9);

            LineDefinition line = catalog.Lines.Require("line.recycling");
            Assert.AreEqual(RecipeStation.Recycling, line.Station);
            Assert.AreEqual(RecyclingState.Unlock, line.RequiredUnlock);
            Assert.IsTrue(catalog.Recipes.Require("rec.auto.recondition.light").UsesSalvage);
            Assert.IsTrue(catalog.Recipes.Require("rec.auto.melt.spent").UsesSalvage);
            Assert.IsFalse(catalog.Recipes.Require("rec.auto.press.9mm.rc").UsesSalvage, "La prensa carga vaina ya recalibrada.");
            Assert.AreEqual("9MM VR", catalog.Recipes.Require("rec.auto.press.9mm.rc").ShortLabel);
            Assert.AreEqual(0, catalog.Recipes.Require("rec.auto.press.9mm.rc").Inputs.AmountOf(items.Require(ItemKeys.Brass)), 1e-12, "Sin latón.");
        }

        [Test]
        public void RemesaArrivesEveryEightHoursOnceAuthorizedAndGrows()
        {
            Seconds(500);
            Assert.AreEqual(0, Amount(ItemKeys.SpentLight), 1e-9, "Sin programa autorizado no llega nada.");
            Assert.AreEqual(0, _recycling.RemesaSeconds, 1e-9);

            Grant(RecyclingState.Unlock);
            ClearYard();
            Seconds(479);
            Assert.AreEqual(0, Amount(ItemKeys.SpentLight), 1e-9);
            Seconds(1.2);
            Assert.AreEqual(6000, Amount(ItemKeys.SpentLight), 1e-9);
            Assert.AreEqual(3000, Amount(ItemKeys.SpentRifle), 1e-9);
            Assert.AreEqual(150, Amount(ItemKeys.SpentHeavy), 1e-9);
            Assert.AreEqual(1, _recycling.Remesas);
            Assert.AreEqual(1, Counter(ProductionCounters.Remesas), 1e-9);
            Assert.AreEqual(9150, Counter(ProductionCounters.SpentReceived), 1e-9);
            Assert.IsTrue(Logged("REMESA DE VAINAS SERVIDAS DEL FRENTE RECIBIDA (N.º 1): 6000 VSL, 3000 VSF, 150 VSP"));

            Seconds(480);
            Assert.AreEqual(2, _recycling.Remesas);
            Assert.AreEqual(6000 + 6150, Amount(ItemKeys.SpentLight), 1e-9, "La recogida crece un 2.5% por remesa.");
            Assert.AreEqual(6150, _recycling.LastReceived(0), 1e-9);
            Assert.AreEqual(1.05, _recycling.Intensity, 1e-12);
            Assert.AreEqual(1.5, RecyclingState.IntensityOf(500), 1e-12, "La recogida se estabiliza tras 20 remesas.");
        }

        [Test]
        public void LiaisonUpgradeEnlargesRemesas()
        {
            Grant(RecyclingState.Unlock);
            ClearYard();
            _game.Context.Modifiers.SetSource("test.liaison", new[] { new StatModifier(StatKeys.RecyclingReturn, ModifierKind.Percent, 0.25) });
            Seconds(480.2);
            Assert.AreEqual(7500, Amount(ItemKeys.SpentLight), 1e-9);
            Assert.AreEqual(187, Amount(ItemKeys.SpentHeavy), 1e-9, "150 × 1.25 = 187.5: la remesa cuenta vainas enteras.");
            UpgradeDefinition liaison = _game.Context.Services.Get<GameCatalog>().Upgrades.Require("upg.recycling.liaison");
            Assert.AreEqual(StatKeys.RecyclingReturn, liaison.EffectsPerLevel[0].Stat);
            Assert.AreEqual(RecyclingState.Unlock, liaison.RequiredUnlock);
        }

        [Test]
        public void FullYardLosesCasingsAndRaisesPriorityReport()
        {
            Grant(RecyclingState.Unlock);
            ClearYard();
            SetAmount(ItemKeys.SpentRifle, 9000);
            Seconds(480.2);
            Assert.AreEqual(10000, Amount(ItemKeys.SpentRifle), 1e-9, "Tope del depósito de vaina de fusil.");
            Assert.AreEqual(1000, _recycling.LastReceived(1), 1e-9);
            Assert.AreEqual(2000, _recycling.LastLost(1), 1e-9);
            Assert.AreEqual(2000, _recycling.Lost, 1e-9);
            Assert.AreEqual(2000, Counter(ProductionCounters.SpentLost), 1e-9);
            Assert.IsTrue(Logged("REMESA DE VAINAS SERVIDAS DEL FRENTE RECIBIDA (N.º 1): 6000 VSL, 1000 VSF, 150 VSP. 2000 PERDIDAS: PATIO DE ACOPIO LLENO"));

            var model = new RecyclingModel();
            model.Refresh(_game);
            Assert.IsTrue(model.Alert);
            Assert.IsTrue(model.Rows[1].Alert);
            StringAssert.Contains("(2000 PERDIDAS)", model.Rows[1].FlowText);
            string flow = model.Rows[1].FlowText, stock = model.Rows[1].StockText;
            model.Refresh(_game);
            Assert.AreSame(flow, model.Rows[1].FlowText, "Sin ciclo ni orden de por medio, el panel conserva lo que compuso.");

            // Las vainas del patio cambian fuera del ciclo: el panel las cuenta.
            SetAmount(ItemKeys.SpentRifle, 0);
            model.Refresh(_game);
            Assert.AreNotEqual(stock, model.Rows[1].StockText);
        }

        [Test]
        public void SuspendedRemesasAreWithheldAtTheFront()
        {
            SetCasingReturnCommand locked = Run(new SetCasingReturnCommand(false));
            Assert.AreEqual(LineOrderStatus.Locked, locked.Status);

            Grant(RecyclingState.Unlock);
            ClearYard();
            SetCasingReturnCommand stop = Run(new SetCasingReturnCommand(false));
            Assert.AreEqual(LineOrderStatus.Done, stop.Status);
            Assert.IsTrue(Logged("BASE CENTRAL SUSPENDE LA RECEPCIÓN DE REMESAS DE VAINAS SERVIDAS"));
            Assert.AreEqual(LineOrderStatus.NoChange, Run(new SetCasingReturnCommand(false)).Status);
            Seconds(480);
            Assert.AreEqual(0, Amount(ItemKeys.SpentLight), 1e-9);
            Assert.AreEqual(1, _recycling.Withheld);
            Assert.AreEqual(0, _recycling.Remesas);
            Assert.AreEqual(1, Counter(ProductionCounters.RemesasWithheld), 1e-9);
            Assert.IsTrue(Logged("REMESA DE VAINAS SERVIDAS RETENIDA EN EL FRENTE POR ORDEN DE BASE CENTRAL"));

            Assert.IsNotNull(RecyclingModel.ToggleAccepting(_game));
            _game.Step(1);
            Assert.IsTrue(_recycling.Accepting);
            Assert.IsTrue(Logged("BASE CENTRAL REANUDA LA RECEPCIÓN DE REMESAS DE VAINAS SERVIDAS. PRÓXIMA REMESA EN 8 H 00 MIN"));
            Seconds(480);
            Assert.AreEqual(6000, Amount(ItemKeys.SpentLight), 1e-9, "Una remesa retenida no se acumula: la siguiente llega con su cupo normal.");
        }

        [Test]
        public void RecyclingLineReconditionsCasingsAndCountsBrass()
        {
            Grant(RecyclingState.Unlock);
            SetAmount(ItemKeys.Scrap, 400);
            SetAmount(ItemKeys.Brass, 60);
            SetAmount(ItemKeys.Chemicals, 50);
            SetAmount(ItemKeys.SpentLight, 1000);
            SetAmount(ItemKeys.CasingLight, 0);
            ProductionLine line = Build("line.recycling");
            Assert.AreEqual("RCV-1", line.Callsign);
            Assert.AreEqual("rec.auto.recondition.light", line.Recipe.Id);
            Until(() => line.MachineCycles >= 2);
            Assert.AreEqual(720, Amount(ItemKeys.CasingLight), 1e-9, "400 vainas servidas → 360 recalibradas por ciclo.");
            Assert.AreEqual(200, Amount(ItemKeys.SpentLight), 1e-9);
            Assert.AreEqual(720, Counter(ProductionCounters.Reconditioned), 1e-9);
            Assert.AreEqual(720 * 0.005, Counter(ProductionCounters.BrassRecovered), 1e-9, "Cada vaina recalibrada es latón que no sale de fundición.");
            Until(() => line.Status == LineStatus.Starved, 60);

            _game.Context.Modifiers.SetSource("test.sorting", new[] { new StatModifier(StatKeys.RecyclingYield, ModifierKind.Percent, 0.1) });
            SetAmount(ItemKeys.SpentLight, 400);
            double before = Amount(ItemKeys.CasingLight);
            Until(() => line.MachineCycles >= 3);
            Assert.AreEqual(before + 396, Amount(ItemKeys.CasingLight), 1e-9, "Mesa de clasificación: +10% de vainas recuperadas.");
        }

        [Test]
        public void MeltingSpentCasingsRecoversBrassInTheFoundry()
        {
            Grant("unl.lines.foundry", RecyclingState.Unlock);
            SetAmount(ItemKeys.Scrap, 400);
            SetAmount(ItemKeys.Brass, 60);
            SetAmount(ItemKeys.Chemicals, 50);
            SetAmount(ItemKeys.SpentLight, 400);
            ProductionLine line = Build("line.foundry", "rec.auto.melt.spent");
            double brass0 = Amount(ItemKeys.Brass);
            Until(() => line.MachineCycles >= 1);
            Assert.AreEqual(brass0 + 1.8, Amount(ItemKeys.Brass), 1e-9);
            Assert.AreEqual(1.8, Counter(ProductionCounters.BrassRecovered), 1e-9);
            Assert.AreEqual(0, Counter(ProductionCounters.Reconditioned), 1e-9);
        }

        [Test]
        public void RecoveredCasingPressNeedsNoBrass()
        {
            Grant("unl.lines.press", RecyclingState.Unlock);
            SetAmount(ItemKeys.Scrap, 400);
            SetAmount(ItemKeys.Brass, 200);
            ProductionLine line = Build("line.press", "rec.auto.press.9mm.rc");
            Assert.AreEqual("rec.auto.press.9mm.rc", line.Recipe.Id);
            SetAmount(ItemKeys.Brass, 0);
            SetAmount(ItemKeys.CasingLight, 400);
            SetAmount(ItemKeys.Primer, 400);
            SetAmount(ItemKeys.Powder, 10);
            Until(() => line.MachineCycles >= 2);
            Assert.AreEqual(400, Amount(ItemKeys.Ammo9), 1e-9);
            Assert.AreEqual(0, Amount(ItemKeys.CasingLight), 1e-9);
            Assert.AreEqual(0, Amount(ItemKeys.Brass), 1e-9, "Ni un gramo de latón.");
            Until(() => line.Status == LineStatus.Starved, 60);
        }

        [Test]
        public void ProofBenchRejectsReturnSpentCasingsOnceAuthorized()
        {
            Grant("unl.lines.heavy", RecyclingState.Unlock);
            SetAmount(ItemKeys.Scrap, 500);
            SetAmount(ItemKeys.Brass, 200);
            SetAmount(ItemKeys.Primer, 30000);
            SetAmount(ItemKeys.Powder, 100);
            ProductionLine line = Build("line.heavy");
            SetAmount(ItemKeys.Scrap, 200);
            double scrap0 = Amount(ItemKeys.Scrap);
            Seconds(8);
            Assert.AreEqual(3, line.Rejected, 1e-9);
            Assert.AreEqual(3, Amount(ItemKeys.SpentRifle), 1e-9, "Cartucho rechazado desmontado: la vaina va al patio de acopio.");
            Assert.AreEqual(scrap0 - 1.4 + 3 * (0.025 - 0.012) * 0.8, Amount(ItemKeys.Scrap), 1e-9, "Solo el resto del cartucho vuelve como chatarra.");
            Assert.AreEqual(3, _recycling.Received, 1e-9);
            Assert.AreEqual(3, Counter(ProductionCounters.SpentReceived), 1e-9);
        }

        [Test]
        public void ModelWritesEachCycleOnlyTheTextsThatSayOtherThings()
        {
            Grant(RecyclingState.Unlock);
            ClearYard();
            SetAmount(ItemKeys.SpentRifle, 4321.5);
            _game.Step(7);
            var model = new RecyclingModel();
            Dictionary<string, string> before = null;
            int kept = 0, changed = 0;
            for (int c = 0; c < 3 * _tps; c++)
            {
                _game.Step(1);
                if (c == _tps + 3) SetAmount(ItemKeys.SpentRifle, 4400.25);
                model.Refresh(_game);
                Dictionary<string, string> now = PanelTexts.Of(model);
                var fresh = new RecyclingModel();
                fresh.Refresh(_game);
                PanelTexts.AreEqual(PanelTexts.Of(fresh), now, "Ciclo " + c);
                PanelTexts.Kept(before, now, "Ciclo " + c, ref kept, ref changed);
                before = now;

                // Lo mismo que la concatenación de siempre, con los formatos que devuelven cadena.
                Assert.AreEqual("PRÓXIMA REMESA EN " + SetCasingReturnCommand.Minutes(_recycling.NextRemesaIn) + " · RECOGIDA ×"
                    + _recycling.Intensity.ToString("0.00", CultureInfo.InvariantCulture), model.NextText, "Ciclo " + c);
                Assert.AreEqual("REMESAS " + _recycling.Remesas + " RECIBIDAS · " + _recycling.Withheld + " RETENIDAS · VAINAS "
                    + CasingReturnSystem.Count(_recycling.Received) + " RECIBIDAS · " + CasingReturnSystem.Count(_recycling.Lost) + " PERDIDAS", model.SummaryText);
                for (int i = 0; i < _recycling.SpentCount; i++)
                {
                    ItemId item = _recycling.SpentItem(i);
                    Assert.AreEqual(CasingReturnSystem.Count(_eco.Base.Get(item)) + " / " + CasingReturnSystem.Count(_eco.Base.Ceiling(item)) + " " + _eco.Catalog[item].Abbreviation,
                        model.Rows[i].StockText, "Ciclo " + c);
                }
            }

            TestContext.WriteLine("conservados " + kept + " · cambiados " + changed);
            Assert.Greater(kept, 4 * 3 * _tps, "Los textos que dicen lo mismo siguen siendo la misma cadena ciclo tras ciclo.");
            Assert.GreaterOrEqual(changed, 3, "El reloj de la remesa cambia lo escrito con el minuto, y las vainas del patio, al cambiar.");
        }

        [Test]
        public void ModelAndDashboardShowTheProgramme()
        {
            var model = new RecyclingModel();
            model.Refresh(_game);
            Assert.IsFalse(model.Visible, "Sin autorización el programa no se despliega.");

            Grant(RecyclingState.Unlock);
            ClearYard();
            _game.Step(1);
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            Assert.IsTrue(model.Accepting);
            StringAssert.StartsWith("PRÓXIMA REMESA EN 8 H 00 MIN · RECOGIDA ×1.00", model.NextText);
            Assert.AreEqual(3, model.Rows.Count);
            Assert.AreEqual("VAINAS SERVIDAS CAL. LIGERO", model.Rows[0].Name);
            Assert.AreEqual("0 / 20000 VSL", model.Rows[0].StockText);
            Assert.AreEqual("PRÓXIMA REMESA 6000", model.Rows[0].FlowText);
            StringAssert.StartsWith("PATIO DE ACOPIO", model.YardText);
            Assert.AreEqual(0, model.SpentShare, 1e-12);

            Seconds(480);
            model.Refresh(_game);
            Assert.AreEqual("6000 / 20000 VSL", model.Rows[0].StockText);
            StringAssert.StartsWith("PRÓXIMA REMESA 6150 · ÚLTIMA 6000 (0 PERDIDAS)", model.Rows[0].FlowText);
            Assert.Greater(model.SpentShare, 0.1, "75 kg de vainas en el patio de acopio.");
            StringAssert.StartsWith("REMESAS 1 RECIBIDAS · 0 RETENIDAS · VAINAS 9150 RECIBIDAS", model.SummaryText);
            Assert.IsFalse(model.Alert);

            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(_game);
            StringAssert.StartsWith("RECICLAJE: PRÓXIMA REMESA EN ", dashboard.RecyclingText);
            StringAssert.Contains("VSL 6000 · VSF 3000 · VSP 150", dashboard.RecyclingText);
            RecyclingState state = _game.Context.Services.Get<RecyclingState>();
            Assert.AreEqual(OldRecyclingText(state), dashboard.RecyclingText);

            Assert.IsNotNull(RecyclingModel.SetAccepting(_game, false));
            _game.Step(1);
            model.Refresh(_game);
            StringAssert.StartsWith("RECEPCIÓN SUSPENDIDA", model.NextText);

            // 0.0.85: la línea del tablero se compone; dice lo mismo que la concatenación de siempre, ciclo a ciclo.
            for (int c = 0; c < 4 * _game.Config.TicksPerSecond; c++)
            {
                if (c == 3) _eco.Base.SetAmount(state.SpentItem(0), 1234.9999999999);
                if (c == 20) Assert.IsNotNull(RecyclingModel.SetAccepting(_game, true));
                _game.Step(1);
                dashboard.Refresh(_game);
                Assert.AreEqual(OldRecyclingText(state), dashboard.RecyclingText, "Ciclo " + c);
            }

            StringAssert.Contains("VSL 1235", dashboard.RecyclingText);
            StringAssert.StartsWith("RECICLAJE: PRÓXIMA REMESA EN ", dashboard.RecyclingText);
        }

        /// <summary>La línea de reciclaje del tablero tal como se escribía antes de 0.0.85.</summary>
        private string OldRecyclingText(RecyclingState state)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("RECICLAJE: ").Append(state.Accepting ? "PRÓXIMA REMESA EN " : "REMESAS SUSPENDIDAS · ")
               .Append(state.Accepting ? SetCasingReturnCommand.Minutes(state.NextRemesaIn) : "EL FRENTE RETIENE LA RECOGIDA");
            for (int i = 0; i < state.SpentCount; i++)
            {
                ItemId item = state.SpentItem(i);
                sb.Append(" · ").Append(_eco.Catalog[item].Abbreviation).Append(' ').Append(CasingReturnSystem.Count(_eco.Base.Get(item)));
            }

            return sb.ToString();
        }

        [Test]
        public void SaveMidCycleContinuesIdentically()
        {
            Grant(RecyclingState.Unlock, "unl.lines.press");
            ClearYard();
            Seconds(700);
            Run(new SetCasingReturnCommand(false));
            Seconds(300);
            Run(new SetCasingReturnCommand(true));
            Seconds(12.3);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                load.Game.Context.Modifiers.SetSource("test.nowear", _game.Context.Modifiers.GetSource("test.nowear"));
                RecyclingState restored = load.Game.Context.Services.Get<RecyclingState>();
                Assert.AreEqual(_recycling.RemesaSeconds, restored.RemesaSeconds, 1e-12);
                Assert.AreEqual(_recycling.Remesas, restored.Remesas);
                Assert.AreEqual(_recycling.Withheld, restored.Withheld);
                Assert.AreEqual(_recycling.LastReceived(0), restored.LastReceived(0), 1e-12);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Seconds(500);
                load.Game.Step(500 * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "La remesa siguiente llega igual en las dos partidas.");
            }
            finally
            {
                load.Game?.Dispose();
            }
        }
    }
}
