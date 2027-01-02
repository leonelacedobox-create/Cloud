using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Stats;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Text;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Storage;
using Retaguardia.Industry;
using Retaguardia.Industry.Manual;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    public sealed class PresentationTests
    {
        private GameManager _game;
        private EconomyState _eco;
        private CommandCenterModel _model;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _eco = _game.Context.Services.Get<EconomyState>();
            _model = new CommandCenterModel();
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private ResourceChip Chip(string key) => _model.TopBar.Chips.Single(c => c.ItemKey == key);

        [Test]
        public void TopBarShowsMarkedResourcesWithFillStates()
        {
            _model.RefreshSlow(_game, null, null);
            Assert.AreEqual(8, _model.TopBar.Chips.Count, "Recursos marcados topBar en el catálogo (las raciones desde 0.0.56).");
            Assert.AreEqual("res.scrap", _model.TopBar.Chips[0].ItemKey);
            ResourceChip scrap = Chip(ItemKeys.Scrap);
            Assert.AreEqual(40, scrap.Amount);
            Assert.AreEqual(FillState.Normal, scrap.State);
            Assert.AreEqual("500", scrap.CapacityText);

            ItemId scrapId = _eco.Catalog.Require(ItemKeys.Scrap);
            _eco.Base.SetAmount(scrapId, 400);
            _model.RefreshSlow(_game, null, null);
            Assert.AreEqual(FillState.Warning, scrap.State, "80% de capacidad activa el aviso ámbar.");
            Assert.AreEqual(0.8, scrap.Fill, 1e-12);

            _eco.Base.SetAmount(scrapId, 500);
            _model.RefreshSlow(_game, null, null);
            Assert.AreEqual(FillState.Full, scrap.State);

            _eco.Base.SetAmount(scrapId, 0);
            _model.RefreshSlow(_game, null, null);
            Assert.AreEqual(FillState.Empty, scrap.State);

            ResourceChip dossiers = Chip(ItemKeys.Dossiers);
            Assert.IsTrue(dossiers.Unbounded, "Los expedientes no tienen tope práctico.");
            Assert.AreEqual("—", dossiers.CapacityText);
            StringAssert.Contains("CHATARRA", scrap.Tooltip);
        }

        [Test]
        public void ClockReflectsPhaseSpeedAndPause()
        {
            _model.RefreshFast(_game);
            Assert.AreEqual("D+0 06:00", _model.Clock.TimeText);
            Assert.AreEqual(SimSpeed.X1, _model.Clock.Speed);
            StringAssert.Contains("CADENCIA X1", _model.Clock.StatusText);
            ClockModel.SetSpeed(_game, SimSpeed.X4);
            ClockModel.TogglePause(_game);
            _model.RefreshFast(_game);
            Assert.AreEqual(SimSpeed.Paused, _model.Clock.Speed);
            Assert.AreEqual("RELOJ EN PAUSA", _model.Clock.StatusText);
            ClockModel.TogglePause(_game);
            _model.RefreshFast(_game);
            Assert.AreEqual(SimSpeed.X4, _model.Clock.Speed, "La pausa recuerda la cadencia anterior.");

            _game.Step(14 * 60 * 10);
            _model.RefreshFast(_game);
            Assert.AreEqual("D+0 20:00", _model.Clock.TimeText);
            Assert.IsTrue(_model.Clock.LowVisibility, "A las 20:00 rige la fase nocturna.");
        }

        [Test]
        public void ClockKeepsItsTextsWithinTheMinute()
        {
            _model.RefreshFast(_game);
            string time = _model.Clock.TimeText, status = _model.Clock.StatusText;
            _game.Step(1);
            _model.RefreshFast(_game);
            Assert.AreSame(time, _model.Clock.TimeText, "Dentro del minuto, el reloj conserva su texto.");
            Assert.AreSame(status, _model.Clock.StatusText, "Sin cambio de cadencia, el estado tampoco se recompone.");
            _game.Step(_game.Config.TicksPerSecond);
            _model.RefreshFast(_game);
            Assert.AreEqual("D+0 06:01", _model.Clock.TimeText);
        }

        [Test]
        public void RadioRebuildsOnlyOnChangeAndRaisesAlerts()
        {
            RadioConsoleModel radio = _model.Radio;
            Assert.IsTrue(radio.Refresh(_game.Log));
            int revision = radio.Revision;
            Assert.IsFalse(radio.Refresh(_game.Log), "Sin partes nuevos no se reconstruye.");
            Assert.AreEqual(revision, radio.Revision);
            Assert.Greater(radio.Lines.Count, 0, "Partes de arranque visibles.");
            Assert.IsTrue(radio.Lines.Zip(radio.Lines.Skip(1), (a, b) => a.Sequence < b.Sequence).All(x => x), "De la más antigua a la más reciente.");
            radio.AcknowledgeAlert();

            _game.Log.Post(LogChannel.Logistics, Precedence.Routine, "CONTROL", "PARTE ORDINARIO");
            Assert.IsTrue(radio.Refresh(_game.Log));
            Assert.IsFalse(radio.HasPendingAlert, "El tráfico ordinario no alerta.");
            StringAssert.EndsWith("CONTROL: PARTE ORDINARIO.", radio.Lines[radio.Lines.Count - 1].Text);

            _game.Log.Post(LogChannel.Combat, Precedence.Immediate, "PUENTE NORTE", "CONTACTO EN EL PERÍMETRO");
            radio.Refresh(_game.Log);
            Assert.IsTrue(radio.HasPendingAlert);
            Assert.AreEqual(Precedence.Immediate, radio.PendingAlert);

            radio.Filter = RadioFilter.Critical;
            Assert.IsTrue(radio.Refresh(_game.Log), "Cambiar el filtro reconstruye.");
            Assert.IsTrue(radio.Lines.All(l => l.Precedence >= Precedence.Immediate));
            radio.AcknowledgeAlert();
            Assert.IsFalse(radio.HasPendingAlert);
        }

        [Test]
        public void RadioKeepsOnlyTheNewestLines()
        {
            var radio = new RadioConsoleModel(5);
            for (int i = 0; i < 12; i++)
            {
                _game.Log.Post(LogChannel.System, Precedence.Routine, "CONTROL", "PARTE " + i);
            }

            radio.Refresh(_game.Log);
            Assert.AreEqual(5, radio.Lines.Count);
            StringAssert.EndsWith("PARTE 11.", radio.Lines[4].Text);
            StringAssert.EndsWith("PARTE 7.", radio.Lines[0].Text);
        }

        [Test]
        public void TabsFollowUnlocksAndFallBackToCommand()
        {
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            TabsModel tabs = _model.Tabs;
            tabs.Refresh(unlocks);
            Assert.IsTrue(tabs.Get(CommandTab.Command).Available);
            Assert.IsTrue(tabs.Get(CommandTab.Archive).Available);
            Assert.IsTrue(tabs.Select(CommandTab.Archive));
            Assert.AreEqual(CommandTab.Archive, tabs.Selected);
            foreach (TabInfo tab in tabs.Tabs.Where(t => t.UnlockId != null))
            {
                bool expected = unlocks.Definitions.Contains(tab.UnlockId) && unlocks.IsUnlocked(tab.UnlockId);
                Assert.AreEqual(expected, tab.Available, tab.Label);
                if (!tab.Available)
                {
                    Assert.IsFalse(tabs.Select(tab.Tab), "Una pestaña bloqueada no se selecciona.");
                    Assert.IsNotEmpty(tab.LockedReason);
                }
            }

            Assert.AreEqual(CommandTab.Archive, tabs.Selected);
            int revision = tabs.Revision;
            tabs.Refresh(unlocks);
            Assert.AreEqual(revision, tabs.Revision, "Sin cambios no hay nueva revisión.");
            CollectionAssert.AreEqual(new[] { "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "T" }, tabs.Tabs.Select(t => t.Hotkey).ToArray());
            Assert.IsTrue(tabs.Get(CommandTab.Personnel).Available, "El personal de retaguardia sirve desde el primer día (0.0.56).");
            Assert.AreEqual("PERSONAL", tabs.Tabs[5].Label, "Entre FRENTE e INVESTIGACIÓN.");
            Assert.IsTrue(tabs.Get(CommandTab.Research).Available, "La Sección Técnica de Investigación sirve desde el primer día (0.0.59).");
            Assert.AreEqual("INVESTIGACIÓN", tabs.Tabs[6].Label, "Entre PERSONAL y DOCTRINA.");
            for (int i = 0; i < tabs.Tabs.Count; i++) Assert.AreEqual(i, (int)tabs.Tabs[i].Tab, "La lista sigue el orden del enumerado.");
        }

        [Test]
        public void CommandPanelListsUnlocksAndUpgradesAndPurchases()
        {
            _model.RefreshSlow(_game, null, null);
            CommandPanelModel panel = _model.Command;
            StringAssert.StartsWith("D+0 06:00", panel.SituationText);
            CollectionAssert.AreEquivalent(new[] { "upg.manual.press", "upg.work.shifts" }, panel.Upgrades.Select(u => u.Id).ToArray(),
                "Sin autorización de obras solo se ofertan las obras de taller.");
            UpgradeRow press = panel.Upgrades.Single(u => u.Id == "upg.manual.press");
            Assert.AreEqual(PurchaseStatus.RequirementMissing, press.Status);
            Assert.IsFalse(press.CanPurchase);
            UnlockRow works = panel.Unlocks.Single(u => u.Id == "unl.storage.works");
            Assert.IsFalse(works.Granted);
            Assert.AreEqual(40.0 / 60.0, works.Progress, 1e-9, "40 de 60 kg de chatarra.");
            StringAssert.Contains("(67 %)", works.ConditionText);
            StringAssert.StartsWith("CHATARRA EN BASE: 60 KG", works.ConditionText);
            StringAssert.StartsWith("NOCHES RESISTIDAS: 1", panel.Unlocks.Single(u => u.Id == "unl.night.watch").ConditionText);

            ItemId scrap = _eco.Catalog.Require(ItemKeys.Scrap);
            _eco.Base.SetAmount(scrap, 200);
            _game.Step(_game.Config.TicksPerSecond);
            _model.RefreshSlow(_game, null, null);
            Assert.IsTrue(panel.Unlocks.Single(u => u.Id == "unl.storage.works").Granted);
            Assert.AreEqual(7, panel.Upgrades.Count, "Cinco obras de almacenamiento ofertadas tras la autorización.");
            UpgradeRow yard = panel.Upgrades.Single(u => u.Id == "upg.yard.bulk");
            Assert.IsTrue(yard.CanPurchase);
            Assert.AreEqual("DISPONIBLE", yard.StatusText);
            Assert.AreEqual("NV 0/20", yard.LevelText);
            Assert.AreEqual("ALMACENAMIENTO", yard.CategoryText);
            StringAssert.Contains("POR NIVEL", yard.EffectText);

            PurchaseUpgradeCommand cmd = CommandPanelModel.Purchase(_game, "upg.yard.bulk");
            _game.Step(1);
            Assert.IsTrue(cmd.Succeeded);
            _model.RefreshSlow(_game, null, null);
            Assert.AreEqual("NV 1/20", panel.Upgrades.Single(u => u.Id == "upg.yard.bulk").LevelText);
            StringAssert.Contains("OBRAS 1", panel.SituationText);

            _eco.Base.SetAmount(scrap, 0);
            _model.RefreshSlow(_game, null, null);
            yard = panel.Upgrades.Single(u => u.Id == "upg.yard.bulk");
            Assert.IsFalse(yard.CanPurchase);
            Assert.AreEqual(PurchaseStatus.InsufficientResources, yard.Status);
            Assert.AreEqual("FALTA MATERIAL", yard.StatusText);
        }

        [Test]
        public void CommandPanelKeepsWhatItComposedUntilACounterTheStockOrTheMinuteChange()
        {
            CommandPanelModel panel = _model.Command;
            panel.Refresh(_game);
            string situation = panel.SituationText;
            string nights = panel.Unlocks.Single(u => u.Id == "unl.night.watch").ConditionText;
            StringAssert.EndsWith("(0 %)", nights);
            int composed = panel.Compositions;
            panel.Refresh(_game);
            Assert.AreEqual(composed, panel.Compositions, "Sin ciclo ni orden de por medio no recompone.");
            Assert.AreSame(situation, panel.SituationText, "Sin ciclo ni orden de por medio se conserva lo compuesto.");
            Assert.AreSame(nights, panel.Unlocks.Single(u => u.Id == "unl.night.watch").ConditionText);

            // Un contador de campaña cambia fuera de un ciclo: la situación y la condición lo siguen.
            _game.Context.Counters.Add("cal.nights", 1);
            panel.Refresh(_game);
            StringAssert.Contains("NOCHES RESISTIDAS 1", panel.SituationText);
            StringAssert.EndsWith("(100 %)", panel.Unlocks.Single(u => u.Id == "unl.night.watch").ConditionText);

            // Las existencias de Base: el progreso de la autorización de obras.
            _eco.Base.SetAmount(_eco.Catalog.Require(ItemKeys.Scrap), 30);
            panel.Refresh(_game);
            StringAssert.EndsWith("(50 %)", panel.Unlocks.Single(u => u.Id == "unl.storage.works").ConditionText);

            // El minuto recompone; lo que dice lo mismo conserva su cadena.
            situation = panel.SituationText;
            string level = panel.Upgrades[0].LevelText;
            composed = panel.Compositions;
            _game.Step(_game.Config.TicksPerSecond);
            panel.Refresh(_game);
            Assert.AreEqual(composed + 1, panel.Compositions);
            Assert.AreNotSame(situation, panel.SituationText);
            StringAssert.StartsWith("D+0 06:01", panel.SituationText);
            Assert.AreSame(level, panel.Upgrades[0].LevelText, "El mismo nivel: la misma cadena.");
        }

        [Test]
        public void CommandPanelDoesNotRecomposeForMaterialThatStillCoversAWorkNorForTheCountersOfAGrantedUnlock()
        {
            CommandPanelModel panel = _model.Command;
            ItemId scrap = _eco.Catalog.Require(ItemKeys.Scrap);
            _eco.Base.SetAmount(scrap, 200);
            _game.Step(_game.Config.TicksPerSecond);
            // La de las cuadrillas de salvamento mide la chatarra recibida, que es leer el artículo: concedida, no se lee.
            Assert.IsTrue(_game.Context.Services.Get<UnlockState>().GrantSilently("unl.salvage.crews"));
            panel.Refresh(_game);
            Assert.IsTrue(panel.Unlocks.Single(u => u.Id == "unl.storage.works").Granted);
            Assert.IsTrue(panel.Upgrades.All(u => u.Status != PurchaseStatus.InsufficientResources), "Con 200 de chatarra alcanza para todas.");
            UpgradeRow yard = panel.Upgrades.Single(u => u.Id == "upg.yard.bulk");
            Assert.IsTrue(yard.CanPurchase);
            int composed = panel.Compositions;

            // La obra solo pregunta si alcanza la chatarra, y la autorización que la mide ya está concedida.
            _eco.Base.SetAmount(scrap, 150);
            panel.Refresh(_game);
            Assert.AreEqual(composed, panel.Compositions, "Sigue alcanzando: el panel no recompone.");

            _eco.Base.SetAmount(scrap, 10);
            panel.Refresh(_game);
            yard = panel.Upgrades.Single(u => u.Id == "upg.yard.bulk");
            Assert.AreEqual(composed + 1, panel.Compositions, "Deja de alcanzar: recompone.");
            Assert.AreEqual("FALTA MATERIAL", yard.StatusText);

            // Lo que falta no se lee: con menos aún, la obra sigue sin alcanzar y el panel no recompone.
            _eco.Base.SetAmount(scrap, 5);
            panel.Refresh(_game);
            Assert.AreEqual(composed + 1, panel.Compositions, "Cuánto falta no cambia nada de lo que dice.");

            // Concedida, la autorización ya no lee sus contadores: el gasóleo quemado no recompone.
            UnlockRow diesel = panel.Unlocks.Single(u => u.Id == "unl.lines.diesel");
            Assert.IsFalse(diesel.Granted);
            composed = panel.Compositions;
            _game.Context.Counters.Add("ind.power.fuel.burned", 5);
            panel.Refresh(_game);
            Assert.AreEqual(composed + 1, panel.Compositions, "Sin conceder, el progreso cuenta.");
            Assert.IsTrue(_game.Context.Services.Get<UnlockState>().GrantSilently("unl.lines.diesel"));
            panel.Refresh(_game);
            diesel = panel.Unlocks.Single(u => u.Id == "unl.lines.diesel");
            Assert.IsTrue(diesel.Granted);
            Assert.AreEqual(1, diesel.Progress);
            Assert.AreEqual("CONCEDIDA", diesel.ConditionText);
            composed = panel.Compositions;
            _game.Context.Counters.Add("ind.power.fuel.burned", 5);
            panel.Refresh(_game);
            Assert.AreEqual(composed, panel.Compositions, "Los contadores de una autorización concedida no cuentan.");
        }

        [Test]
        public void TheCommandPanelWritesAsBeforeAndKeepsWhatItSays()
        {
            // 0.0.95: el panel MANDO compone sus textos y conserva la cadena que dice lo mismo. Minuto a minuto, y también
            // dentro del minuto, dice lo mismo que la concatenación de siempre y que un panel recién creado, mientras se
            // conceden autorizaciones, las existencias rondan el coste de cada obra, se compran obras y una llega al máximo.
            var upgrades = _game.Context.Services.Get<UpgradeState>();
            var unlocks = _game.Context.Services.Get<UnlockState>();
            CommandPanelModel panel = _model.Command;
            ItemId scrap = _eco.Catalog.Require(ItemKeys.Scrap);
            foreach (UpgradeDefinition def in upgrades.Definitions)
            {
                for (int i = 0; i < def.BaseCost.Count; i++) _eco.Base.SetCapacity(def.BaseCost[i].Item, 1e7);
            }

            Dictionary<string, string> before = null;
            int kept = 0, changed = 0, checks = 0, bought = 0;
            var statuses = new HashSet<PurchaseStatus>();
            var conditions = new HashSet<string>();
            void Check(string what)
            {
                panel.Refresh(_game);
                CollectionAssert.AreEqual(OldCommandPanel(_game), CommandPanelLines(panel), what);
                var fresh = new CommandPanelModel();
                fresh.Refresh(_game);
                Dictionary<string, string> now = PanelTexts.Of(panel);
                PanelTexts.AreEqual(PanelTexts.Of(fresh), now, what);
                // Cada obra conserva su fila (0.0.95): lo que decía cada obra se compara con lo que dice ella, no con lo que
                // dice la que ahora ocupa su posición.
                now = ByWork(now, panel);
                PanelTexts.Kept(before, now, what, ref kept, ref changed);
                before = now;
                foreach (UpgradeRow r in panel.Upgrades) statuses.Add(r.Status);
                foreach (UnlockRow r in panel.Unlocks.Where(u => !u.Granted)) conditions.Add(r.Id);
                checks++;
            }

            string[] order = unlocks.Definitions.Select(d => d.Id).ToArray();
            double[] shares = { 0.5, 1 - 1e-12, 1, 3 };
            int granted = 0;
            Check("al empezar");
            for (int minute = 0; minute < 420; minute++)
            {
                if (minute % 12 == 6 && granted < order.Length) unlocks.GrantSilently(order[granted++]);
                if (minute % 13 == 0) _game.Context.Counters.Add("cal.nights", 1);
                if (minute == 300)
                {
                    UpgradeDefinition top = upgrades.Definitions.First(d => upgrades.IsOffered(d) && d.Requires.Count == 0);
                    upgrades.SetLevel(top.Id, top.MaxLevel, _game.Context.Modifiers);
                }

                // Las existencias, alrededor del coste de una de las obras ofertadas.
                if (panel.Upgrades.Count > 0 && minute % 3 == 0)
                {
                    UpgradeDefinition def;
                    Assert.IsTrue(upgrades.Definitions.TryGet(panel.Upgrades[minute / 3 % panel.Upgrades.Count].Id, out def));
                    ItemBundle cost = def.CostForNextLevel(upgrades.GetLevel(def.Id));
                    double share = shares[minute / 7 % shares.Length];
                    for (int i = 0; i < cost.Count; i++) _eco.Base.SetAmount(cost[i].Item, cost[i].Amount * share);
                }

                if (minute % 9 == 4)
                {
                    UpgradeRow buy = panel.Upgrades.FirstOrDefault(u => u.CanPurchase);
                    if (buy != null && CommandPanelModel.Purchase(_game, buy.Id) != null) bought++;
                }

                Check("minuto " + minute);
                // Dentro del minuto: algo más de chatarra, que puede no cambiar nada de lo que dice.
                _eco.Base.SetAmount(scrap, _eco.Base.Get(scrap) + 0.25);
                Check("minuto " + minute + ", más chatarra");
                _game.Step(_game.Config.TicksPerSecond);
            }

            Check("al final");
            foreach (PurchaseStatus st in new[] { PurchaseStatus.Available, PurchaseStatus.InsufficientResources, PurchaseStatus.RequirementMissing, PurchaseStatus.MaxLevel })
            {
                Assert.IsTrue(statuses.Contains(st), "Sin " + st);
            }

            Assert.Greater(bought, 10, "Obras compradas.");
            Assert.Greater(upgrades.TotalPurchases, 5, "Obras completadas.");
            Assert.AreEqual(order.Length, granted, "Todas las autorizaciones concedidas.");
            Assert.Greater(conditions.Count, 20, "Autorizaciones pendientes con su avance.");
            Assert.Greater(checks, 800);
            Assert.Greater(kept, 10 * changed, "Lo que no cambia conserva su cadena.");

            // El mismo panel con otra partida, de un catálogo con otros nombres y umbrales: lo mismo que uno recién creado.
            using (GameManager other = GameComposition.CreateGame(TestGames.Config(7), null, RenamedUnlocksCatalog()))
            {
                other.Start();
                panel.Refresh(other);
                var fresh = new CommandPanelModel();
                fresh.Refresh(other);
                PanelTexts.AreEqual(PanelTexts.Of(fresh), PanelTexts.Of(panel), "otra partida");
                CollectionAssert.AreEqual(OldCommandPanel(other), CommandPanelLines(panel), "otra partida");
                StringAssert.StartsWith("CHATARRA EN BASE: 120 KG", panel.Unlocks.Single(u => u.Id == "unl.storage.works").ConditionText);
            }
        }

        [Test]
        public void TheCommandPanelKeepsTheRowOfEachWorkWhenAnotherIsOfferedBeforeIt()
        {
            // 0.0.95: cada obra conserva su fila. Al concederse una autorización que ofrece obras delante de otras, las que
            // ya se ofrecían no pasan a la fila de otra obra: conservan su fila y sus textos, y el panel dice lo mismo que
            // uno recién creado.
            var unlocks = _game.Context.Services.Get<UnlockState>();
            CommandPanelModel panel = _model.Command;
            panel.Refresh(_game);
            int grants = 0, inserted = 0, kept = 0, changed = 0;
            foreach (UnlockDefinition unlock in unlocks.Definitions.ToArray())
            {
                var before = new Dictionary<string, (UpgradeRow Row, string[] Texts)>();
                foreach (UpgradeRow r in panel.Upgrades) before.Add(r.Id, (r, UpgradeTexts(r)));
                if (!unlocks.GrantSilently(unlock.Id)) continue;
                grants++;
                panel.Refresh(_game);
                var fresh = new CommandPanelModel();
                fresh.Refresh(_game);
                PanelTexts.AreEqual(PanelTexts.Of(fresh), PanelTexts.Of(panel), unlock.Id);
                int lastKept = -1;
                for (int i = 0; i < panel.Upgrades.Count; i++)
                {
                    if (before.ContainsKey(panel.Upgrades[i].Id)) lastKept = i;
                }

                for (int i = 0; i < panel.Upgrades.Count; i++)
                {
                    UpgradeRow r = panel.Upgrades[i];
                    if (!before.TryGetValue(r.Id, out var was))
                    {
                        if (i < lastKept) inserted++;
                        continue;
                    }

                    string at = unlock.Id + " · " + r.Id;
                    Assert.AreSame(was.Row, r, at + ": la misma fila");
                    string[] now = UpgradeTexts(r);
                    for (int k = 0; k < now.Length; k++)
                    {
                        // Lo que cambia de verdad (el estado, si la autorización era su requisito) ya lo compara el panel nuevo.
                        if (was.Texts[k] != now[k]) { changed++; continue; }
                        Assert.AreSame(was.Texts[k], now[k], at + " · texto " + k);
                    }

                    kept++;
                }
            }

            Assert.Greater(grants, 20, "Autorizaciones concedidas de una en una.");
            Assert.Greater(inserted, 0, "Alguna autorización ofrece una obra delante de otras ya ofrecidas.");
            Assert.Greater(kept, 100, "Obras que ya se ofrecían.");
            TestContext.WriteLine($"MANDO: {grants} autorizaciones · {inserted} obras ofrecidas delante de otras · {kept} que conservan su fila · {changed} textos que cambian");
        }

        /// <summary>Los textos del panel con cada obra nombrada por su identificador en lugar de por su posición.</summary>
        private static Dictionary<string, string> ByWork(Dictionary<string, string> texts, CommandPanelModel panel)
        {
            var byWork = new Dictionary<string, string>();
            foreach (KeyValuePair<string, string> kv in texts)
            {
                string key = kv.Key;
                const string Prefix = ".Upgrades[";
                if (key.StartsWith(Prefix, StringComparison.Ordinal))
                {
                    int close = key.IndexOf(']', Prefix.Length);
                    int index = int.Parse(key.Substring(Prefix.Length, close - Prefix.Length), CultureInfo.InvariantCulture);
                    key = Prefix + panel.Upgrades[index].Id + key.Substring(close);
                }

                byWork.Add(key, kv.Value);
            }

            return byWork;
        }

        private static string[] UpgradeTexts(UpgradeRow r) => new[] { r.Name, r.Description, r.CategoryText, r.LevelText, r.CostText, r.EffectText, r.StatusText };

        /// <summary>El catálogo del proyecto con cada autorización renombrada y sus umbrales al doble.</summary>
        private static GameCatalog RenamedUnlocksCatalog()
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Unlocks));
            JsonArray entries = doc.GetArray("entries");
            for (int i = 0; i < entries.Count; i++)
            {
                var o = (JsonObject)entries[i];
                o.Set("name", o.GetString("name") + " B");
                if (!o.TryGet("conditions", out JsonValue list)) continue;
                JsonArray conditions = o.GetArray("conditions");
                for (int c = 0; c < conditions.Count; c++)
                {
                    var condition = (JsonObject)conditions[c];
                    if (condition.TryGet("atLeast", out JsonValue unused)) condition.Set("atLeast", condition.GetDouble("atLeast") * 2);
                }
            }

            src.Set(CatalogDocuments.Unlocks, JsonWriter.Write(doc));
            return GameCatalog.Load(src);
        }

        /// <summary>Lo que escribe el panel MANDO, una línea por texto de la situación, de cada obra y de cada autorización.</summary>
        private static List<string> CommandPanelLines(CommandPanelModel panel)
        {
            var lines = new List<string> { panel.SituationText, panel.OfferedCount.ToString(CultureInfo.InvariantCulture) };
            foreach (UpgradeRow r in panel.Upgrades)
            {
                lines.Add(string.Join(" | ", r.Id, r.Name, r.Description, r.CategoryText, r.LevelText, r.Status, r.CanPurchase, r.CostText, r.EffectText, r.StatusText));
            }

            foreach (UnlockRow r in panel.Unlocks)
            {
                lines.Add(string.Join(" | ", r.Id, r.Name, r.Granted, r.Progress.ToString("R", CultureInfo.InvariantCulture), r.ConditionText));
            }

            return lines;
        }

        /// <summary>El panel MANDO como lo escribía antes de componer sus textos (hasta la 0.0.85), en las mismas líneas.</summary>
        private static List<string> OldCommandPanel(GameManager game)
        {
            var sb = new StringBuilder();
            sb.Append(game.CurrentTime).Append(" · ").Append(game.CurrentPhase.ToLabel())
              .Append(" · NOCHES RESISTIDAS ").Append(game.Context.Counters.Get("cal.nights").ToString("0", CultureInfo.InvariantCulture))
              .Append(" · OBRAS ").Append(game.Context.Counters.Get("prog.upgrades.bought").ToString("0", CultureInfo.InvariantCulture));
            var lines = new List<string> { sb.ToString() };
            UpgradeState upgrades = game.Context.Services.Get<UpgradeState>();
            EconomyState economy = game.Context.Services.Get<EconomyState>();
            UnlockState unlocks = game.Context.Services.Get<UnlockState>();
            int offered = 0;
            var rows = new List<string>();
            foreach (UpgradeDefinition def in upgrades.Definitions)
            {
                if (!upgrades.IsOffered(def)) continue;
                offered++;
                PurchaseCheck check = upgrades.Evaluate(def.Id, economy.Base);
                var effects = new StringBuilder();
                for (int i = 0; i < def.EffectsPerLevel.Count; i++)
                {
                    if (i > 0) effects.Append("; ");
                    effects.Append(StatLabels.Describe(def.EffectsPerLevel[i]));
                }

                string status;
                switch (check.Status)
                {
                    case PurchaseStatus.Available: status = "DISPONIBLE"; break;
                    case PurchaseStatus.MaxLevel: status = "COMPLETADA"; break;
                    case PurchaseStatus.InsufficientResources: status = "FALTA MATERIAL"; break;
                    case PurchaseStatus.RequirementMissing: status = check.Detail; break;
                    case PurchaseStatus.Locked: status = "SIN AUTORIZACIÓN"; break;
                    default: status = "NO DISPONIBLE"; break;
                }

                rows.Add(string.Join(" | ", def.Id, def.Name, def.Description, CommandPanelModel.CategoryLabel(def.Category), "NV " + check.CurrentLevel + "/" + def.MaxLevel,
                    check.Status, check.CanPurchase, check.Status == PurchaseStatus.MaxLevel ? "—" : check.Cost.Describe(economy.Catalog),
                    effects.Append(" POR NIVEL").ToString(), status));
            }

            lines.Add(offered.ToString(CultureInfo.InvariantCulture));
            lines.AddRange(rows);
            Func<string, string> nameOf = id =>
            {
                UpgradeDefinition up;
                if (upgrades.Definitions.TryGet(id, out up)) return up.Name;
                UnlockDefinition un;
                return unlocks.Definitions.TryGet(id, out un) ? un.Name : id.ToUpperInvariant();
            };
            foreach (UnlockDefinition def in unlocks.Definitions)
            {
                if (def.Conditions.Count == 0) continue;
                if (unlocks.IsUnlocked(def.Id))
                {
                    lines.Add(string.Join(" | ", def.Id, def.Name, true, 1.0.ToString("R", CultureInfo.InvariantCulture), "CONCEDIDA"));
                    continue;
                }

                double progress = 1;
                var conditions = new StringBuilder();
                for (int i = 0; i < def.Conditions.Count; i++)
                {
                    double p = unlocks.Progress(def.Conditions[i], game.Context);
                    if (p < progress) progress = p;
                    if (i > 0) conditions.Append("; ");
                    conditions.Append(StatLabels.DescribeCondition(def.Conditions[i], economy.Catalog, nameOf));
                }

                lines.Add(string.Join(" | ", def.Id, def.Name, false, progress.ToString("R", CultureInfo.InvariantCulture),
                    conditions + " (" + (progress * 100).ToString("0", CultureInfo.InvariantCulture) + " %)"));
            }

            return lines;
        }

        [Test]
        public void CampaignCountersCountEveryWriteButNotARecordThatIsNotBeaten()
        {
            CampaignCounters counters = _game.Context.Counters;
            long revision = counters.Revision;
            counters.Add("test.counter", 2);
            Assert.AreEqual(revision + 1, counters.Revision);
            counters.Max("test.record", 5);
            Assert.AreEqual(revision + 2, counters.Revision);
            counters.Max("test.record", 4);
            Assert.AreEqual(revision + 2, counters.Revision, "Un récord sin batir no cambia nada.");
            Assert.AreEqual(5, counters.Get("test.record"));
            counters.Set("test.counter", 1);
            counters.Increment("test.counter");
            Assert.AreEqual(revision + 4, counters.Revision);
            Assert.AreEqual(2, counters.Get("test.counter"));
            counters.Clear();
            Assert.AreEqual(revision + 5, counters.Revision);
        }

        [Test]
        public void ACounterReadingNotesTheValuesItReadAndOnlyAChangeOfThemCounts()
        {
            var counters = new CampaignCounters();
            counters.Add("test.read", 3);
            counters.Add("test.other", 1);
            var reads = new CounterReads();
            counters.BeginReads(reads);
            Assert.IsTrue(counters.Reading);
            Assert.AreEqual(3, counters.Get("test.read"));
            Assert.AreEqual(0, counters.Get("test.missing"));
            counters.EndReads(reads);
            Assert.IsFalse(counters.Reading);
            CollectionAssert.AreEquivalent(new[] { "test.read", "test.missing" }, reads.Values.Keys);
            Assert.IsFalse(counters.ChangedSince(reads));

            counters.Add("test.other", 1);
            counters.Set("test.read", 3);
            Assert.IsFalse(counters.ChangedSince(reads), "Otra clave, o la misma con el mismo valor: lo leído no cambia.");
            counters.Add("test.missing", 1);
            Assert.IsTrue(counters.ChangedSince(reads), "Una clave que no existía también se leyó (valía 0).");
            var other = new CampaignCounters();
            other.Add("test.read", 3);
            Assert.IsTrue(other.ChangedSince(reads), "Otros contadores, aunque valgan lo mismo: no es la misma lectura.");

            // Recorrerlos todos los lee todos: entonces cuenta cualquier escritura.
            counters.BeginReads(reads);
            Assert.AreEqual(3, counters.Count);
            counters.EndReads(reads);
            Assert.IsTrue(reads.All);
            Assert.IsFalse(counters.ChangedSince(reads));
            counters.Set("test.other", 2);
            Assert.IsTrue(counters.ChangedSince(reads));
            counters.BeginReads(reads);
            foreach (var pair in counters.Values) { }
            counters.EndReads(reads);
            Assert.IsTrue(reads.All);
        }

        [Test]
        public void ANestedCounterReadingNotesInBothAndAReplayPassesItsKeysOut()
        {
            var counters = new CampaignCounters();
            var outer = new CounterReads();
            var inner = new CounterReads();
            counters.BeginReads(outer);
            counters.BeginReads(inner);
            Assert.Throws<System.InvalidOperationException>(() => counters.EndReads(outer), "Se cierran en orden inverso.");
            counters.Get("test.inner");
            counters.EndReads(inner);
            counters.Get("test.outer");
            counters.EndReads(outer);
            CollectionAssert.AreEquivalent(new[] { "test.inner" }, inner.Values.Keys);
            CollectionAssert.AreEquivalent(new[] { "test.inner", "test.outer" }, outer.Values.Keys);

            counters.BeginReads(outer);
            counters.Replay(inner);
            counters.EndReads(outer);
            CollectionAssert.AreEquivalent(new[] { "test.inner" }, outer.Values.Keys, "El de dentro no recompone: el de fuera hereda lo que leyó.");
            counters.Add("test.inner", 1);
            Assert.IsTrue(counters.ChangedSince(outer));
        }

        [Test]
        public void AReadingUpToACapCountsOnlyWhenTheCappedValueChanges()
        {
            var counters = new CampaignCounters();
            counters.Set("test.capped", 10);
            Assert.AreEqual(10, counters.UpTo("test.capped", 20), "Sin lectura abierta, el contador como mucho el tope.");
            Assert.AreEqual(5, counters.UpTo("test.capped", 5));
            var reads = new CounterReads();
            counters.BeginReads(reads);
            Assert.AreEqual(10, counters.UpTo("test.capped", 20));
            Assert.AreEqual(10, counters.UpTo("test.capped", 20));
            Assert.AreEqual(0, counters.UpTo("test.missing", 3));
            Assert.AreEqual(0, counters.UpTo(null, 3));
            counters.EndReads(reads);
            Assert.AreEqual(2, reads.CapCount, "Cada clave y tope, una vez; sin clave no se anota nada.");
            Assert.AreEqual(0, reads.Values.Count, "Una lectura con tope no anota el valor.");
            Assert.AreEqual("test.capped", reads.CapKey(0));
            Assert.AreEqual(20, reads.Cap(0));
            Assert.AreEqual(10, reads.CapResult(0));
            Assert.IsFalse(counters.ChangedSince(reads));
            counters.Set("test.capped", 10);
            Assert.IsFalse(counters.ChangedSince(reads), "El mismo valor: no cuenta.");
            counters.Set("test.capped", 12);
            Assert.IsTrue(counters.ChangedSince(reads), "Bajo el tope, cuenta cada cambio.");
            counters.Set("test.capped", 10);
            counters.Add("test.missing", 3);
            Assert.IsTrue(counters.ChangedSince(reads), "Una clave que no existía también se leyó (valía 0).");

            // Reabrir la lectura la limpia; por encima del tope, el resultado no cambia.
            counters.BeginReads(reads);
            Assert.AreEqual(5, counters.UpTo("test.capped", 5));
            counters.EndReads(reads);
            Assert.AreEqual(1, reads.CapCount);
            counters.Set("test.capped", 100);
            Assert.IsFalse(counters.ChangedSince(reads), "Por encima del tope, el contador sigue dando el tope.");
            counters.Set("test.capped", 5);
            Assert.IsFalse(counters.ChangedSince(reads), "Justo en el tope, tampoco.");
            counters.Set("test.capped", 4.5);
            Assert.IsTrue(counters.ChangedSince(reads), "Bajo el tope, sí.");

            // Con dos topes, cuenta el que cambia; si la clave se leyó además por su valor, cuenta cualquier cambio.
            counters.Set("test.capped", 30);
            counters.BeginReads(reads);
            counters.UpTo("test.capped", 5);
            counters.UpTo("test.capped", 50);
            counters.EndReads(reads);
            Assert.AreEqual(2, reads.CapCount);
            counters.Set("test.capped", 40);
            Assert.IsTrue(counters.ChangedSince(reads), "Bajo el tope mayor, cuenta.");
            counters.Set("test.capped", 30);
            counters.BeginReads(reads);
            counters.UpTo("test.capped", 5);
            counters.Get("test.capped");
            counters.EndReads(reads);
            counters.Set("test.capped", 31);
            Assert.IsTrue(counters.ChangedSince(reads), "Leída por su valor: cuenta cualquier cambio.");
            var other = new CampaignCounters();
            other.Set("test.capped", 31);
            Assert.IsTrue(other.ChangedSince(reads), "Otros contadores: no es la misma lectura.");
        }

        [Test]
        public void ANestedReadingPassesItsCapsOutAndAReplayKeepsTheirResults()
        {
            var counters = new CampaignCounters();
            counters.Set("test.capped", 7);
            var outer = new CounterReads();
            var inner = new CounterReads();
            counters.BeginReads(outer);
            counters.BeginReads(inner);
            Assert.AreEqual(3, counters.UpTo("test.capped", 3));
            counters.EndReads(inner);
            counters.EndReads(outer);
            Assert.AreEqual(1, inner.CapCount);
            Assert.AreEqual(1, outer.CapCount, "Lo que lee el de dentro lo lee también el de fuera.");

            // El de dentro no recompone: el de fuera hereda sus topes con lo que dieron, aunque el contador haya cambiado.
            counters.Set("test.capped", 1);
            counters.BeginReads(outer);
            counters.Replay(inner);
            counters.EndReads(outer);
            Assert.AreEqual(1, outer.CapCount);
            Assert.AreEqual("test.capped", outer.CapKey(0));
            Assert.AreEqual(3, outer.Cap(0));
            Assert.AreEqual(3, outer.CapResult(0));
            Assert.IsTrue(counters.ChangedSince(outer), "Lo que heredó ya no es lo que da el contador.");
            counters.Set("test.capped", 9);
            Assert.IsFalse(counters.ChangedSince(outer));
            Assert.Throws<System.ArgumentNullException>(() => counters.Replay(null));
        }

        [Test]
        public void ArchiveDescribesSaveServiceAndLastLoad()
        {
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions());
            _model.Archive.Refresh(_game, saves, null);
            Assert.AreEqual("CAMPAÑA NUEVA", _model.Archive.LastLoadText);
            Assert.IsTrue(_model.Archive.CanSave);
            Assert.AreEqual("SIN ARCHIVO", Value("ÚLTIMO ARCHIVO"));
            Assert.AreEqual(GameVersion.Label, Value("VERSIÓN"));

            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            _model.Archive.Refresh(_game, saves, null);
            Assert.AreNotEqual("SIN ARCHIVO", Value("ÚLTIMO ARCHIVO"));
            Assert.AreEqual("1", Value("ARCHIVOS EN SESIÓN"));

            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status);
                StringAssert.StartsWith("CAMPAÑA RESTAURADA DE D+0 06:00", ArchiveModel.Describe(load));
            }
            finally
            {
                load.Game?.Dispose();
            }

            _game.Shutdown();
            _model.Archive.Refresh(_game, saves, null);
            Assert.IsFalse(_model.Archive.CanSave, "Sin núcleo en marcha no se archiva.");
        }

        [Test]
        public void TheArchiveWritesAsBeforeAndKeepsWhatItSaysWithoutAllocating()
        {
            ArchiveModel archive = _model.Archive;
            var storage = new MemorySaveStorage();
            var clock = new DateTime(2026, 12, 1, 14, 0, 0, DateTimeKind.Utc);
            var saves = new SaveGameService(storage, new SaveOptions(), () => clock);
            Func<GameConfig, GameManager> factory = cfg => GameComposition.CreateGame(cfg);
            var previous = new Dictionary<string, string>(StringComparer.Ordinal);
            var dates = new HashSet<string>();
            var statuses = new HashSet<string>();
            int checks = 0, kept = 0, changed = 0;
            void Check(SaveGameService service, LoadOutcome load, string when)
            {
                archive.Refresh(_game, service, load);
                List<KeyValuePair<string, string>> expected = ArchiveRowsAsBefore(_game, service);
                expected.Add(new KeyValuePair<string, string>("ARRANQUE", ArchiveLoadTextAsBefore(load)));
                var now = new List<KeyValuePair<string, string>>(archive.Rows) { new KeyValuePair<string, string>("ARRANQUE", archive.LastLoadText) };
                Assert.AreEqual(expected.Count, now.Count, when);
                for (int i = 0; i < expected.Count; i++)
                {
                    string at = when + " · " + expected[i].Key;
                    Assert.AreEqual(expected[i].Key, now[i].Key, at);
                    Assert.AreEqual(expected[i].Value, now[i].Value, at);
                    if (previous.TryGetValue(now[i].Key, out string before))
                    {
                        if (before == now[i].Value)
                        {
                            Assert.AreSame(before, now[i].Value, at + ": dice lo mismo y es otra cadena");
                            kept++;
                        }
                        else changed++;
                    }

                    checks++;
                }

                string offline = load != null && load.PendingOffline != null
                    ? "CÓMPUTO DE AUSENCIA EN CURSO"
                    : load != null && load.Offline != null && load.Offline.Reported ? load.Offline.Summary : "SIN AUSENCIA COMPUTADA EN ESTA SESIÓN";
                Assert.AreEqual(offline, archive.OfflineText, when);
                Assert.AreEqual(load != null && load.Offline != null && load.Offline.Reported, archive.HasAbsenceReport, when);
                Assert.AreEqual(service != null && _game.State == GameState.Running, archive.CanSave, when);
                previous.Clear();
                foreach (KeyValuePair<string, string> row in now) previous[row.Key] = row.Value;
                if (previous.TryGetValue("ÚLTIMO ARCHIVO", out string date)) dates.Add(date);
                statuses.Add(load == null ? "NUEVA" : load.ImportedFrom != null ? "IMPORTADA" : load.Status.ToString());
            }

            long Spent(SaveGameService service, LoadOutcome load)
            {
                archive.Refresh(_game, service, load);
                archive.Refresh(_game, service, load);
                long before = GC.GetAllocatedBytesForCurrentThread();
                archive.Refresh(_game, service, load);
                return GC.GetAllocatedBytesForCurrentThread() - before;
            }

            Check(null, null, "sin servicio de archivo");
            Check(saves, null, "servicio nuevo");
            long idle = Spent(saves, null);
            Check(saves, null, "otra vez, sin nada de por medio");
            _game.Step(1800L * _game.Config.TicksPerSecond);
            Assert.Greater(_game.Engine.CompletedTicks, 1000L, "El ciclo, con más de tres cifras.");
            Check(saves, null, "media hora después");
            saves.Update(_game, 7.5);
            Check(saves, null, "con el autoguardado en marcha");
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            Check(saves, null, "tras archivar");

            // Un guardado que falla: núcleo sin arrancar. Sale la fila del fallo; el siguiente que sale bien la quita.
            GameManager unstarted = GameComposition.CreateGame(TestGames.Config());
            try
            {
                Assert.IsFalse(saves.Save(unstarted, SaveReason.Manual));
            }
            finally
            {
                unstarted.Dispose();
            }

            Check(saves, null, "tras un fallo");
            Check(saves, null, "con el fallo, otra vez");
            long failed = Spent(saves, null);

            saves.Options.OfflineCapHours = 12.5;
            saves.Options.AutosaveIntervalSeconds = 0;
            saves.Options.Slot = "otra";
            Check(saves, null, "otra ranura, sin autoguardado");
            saves.Options.Slot = "save";
            foreach (double interval in new[] { 90.0, 5 * 3600.0, 1e9, 30.0, 7.0 })
            {
                saves.Options.AutosaveIntervalSeconds = interval;
                Check(saves, null, "autoguardado cada " + interval.ToString(CultureInfo.InvariantCulture) + " s");
            }

            saves.Options.AutosaveIntervalSeconds = 60;
            clock = clock.AddMinutes(7).AddSeconds(3);
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            Check(saves, null, "tras archivar de nuevo");

            // Otro archivo en el mismo segundo: la fecha dice lo mismo y conserva su cadena.
            clock = clock.AddMilliseconds(400);
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            Check(saves, null, "otro archivo en el mismo segundo");

            var loads = new List<LoadOutcome>();
            try
            {
                loads.Add(new SaveGameService(new MemorySaveStorage(), new SaveOptions()).Load(factory, TestGames.Config()));
                loads.Add(saves.Load(factory, TestGames.Config()));
                clock = clock.AddHours(2);
                Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
                storage.Write("save", "ilegible");
                loads.Add(saves.Load(factory, TestGames.Config()));
                var broken = new MemorySaveStorage();
                broken.Write("save", "ilegible");
                broken.Write("save", "ilegible");
                loads.Add(new SaveGameService(broken, new SaveOptions()).Load(factory, TestGames.Config()));
                long loaded = 0;
                foreach (LoadOutcome load in loads)
                {
                    Check(saves, load, "arranque " + load.Status);
                    Check(saves, load, "arranque " + load.Status + ", otra vez");
                    loaded = Math.Max(loaded, Spent(saves, load));
                }

                string code = saves.ExportCode(_game, out SaveHeader _);
                ImportOutcome imported = saves.Import(_game, CampaignTransfer.Inspect(code, null), factory, TestGames.Config());
                Assert.IsTrue(imported.Executed, imported.Detail);
                loads.Add(imported.Load);
                Check(saves, imported.Load, "campaña importada");
                Check(saves, imported.Load, "campaña importada, otra vez");
                Assert.IsNotNull(imported.Game);

                Assert.AreEqual(0, idle, "Sin nada de por medio, el panel no asigna.");
                Assert.AreEqual(0, failed, "Con la fila del fallo, tampoco.");
                Assert.AreEqual(0, loaded, "Ni con lo que dice el último arranque.");
            }
            finally
            {
                foreach (LoadOutcome load in loads) load.Game?.Dispose();
            }

            // La semilla en hexadecimal con sus 16 cifras: con el bit alto puesto, pequeña y cero.
            foreach (ulong seed in new[] { 0xFEDCBA9876543210UL, 45UL, 0UL })
            {
                GameConfig config = TestGames.Config();
                config.Seed = seed;
                GameManager seeded = GameComposition.CreateGame(config);
                try
                {
                    seeded.Start();
                    archive.Refresh(seeded, null, null);
                    string hex = archive.Rows.Single(r => r.Key == "SEMILLA DE CAMPAÑA").Value;
                    Assert.AreEqual(config.SeedHex, hex);
                    Assert.AreEqual(seed.ToString("X16", CultureInfo.InvariantCulture), hex);
                }
                finally
                {
                    seeded.Dispose();
                }
            }

            CollectionAssert.IsSubsetOf(new[] { "NUEVA", "NoSave", "Loaded", "LoadedFromBackup", "Failed", "IMPORTADA" }, statuses);
            Assert.GreaterOrEqual(dates.Count, 4, "Sin archivo y tres archivos en segundos distintos.");
            Assert.Greater(checks, 200);
            Assert.Greater(kept, 100);
            Assert.Greater(changed, 20);
            TestContext.WriteLine("ARCHIVO: " + checks + " textos · " + kept + " conservados · " + changed + " cambiados · " + statuses.Count + " arranques · " + dates.Count + " fechas");
        }

        /// <summary>Las filas de ARCHIVO como las escribía la 0.0.92: <c>ToString</c> y concatenaciones en cada refresco.</summary>
        private static List<KeyValuePair<string, string>> ArchiveRowsAsBefore(GameManager game, SaveGameService saves)
        {
            var rows = new List<KeyValuePair<string, string>>();
            void Row(string k, string v) => rows.Add(new KeyValuePair<string, string>(k, v));
            Row("VERSIÓN", GameVersion.Label);
            Row("SEMILLA DE CAMPAÑA", game.Config.SeedHex);
            Row("CICLO", game.Engine.CompletedTicks.ToString(CultureInfo.InvariantCulture));
            Row("HORA DE CAMPAÑA", game.CurrentTime.ToString());
            if (saves != null)
            {
                Row("ARCHIVO", saves.Storage.Describe(saves.Options.Slot));
                Row("ÚLTIMO ARCHIVO", saves.LastSaveUtc.HasValue
                    ? saves.LastSaveUtc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                    : "SIN ARCHIVO");
                Row("ARCHIVOS EN SESIÓN", saves.SaveCount.ToString(CultureInfo.InvariantCulture)
                    + (saves.FailureCount > 0 ? " (" + saves.FailureCount + " FALLIDOS)" : string.Empty));
                Row("AUTOGUARDADO", saves.Options.AutosaveIntervalSeconds <= 0
                    ? "DESACTIVADO"
                    : "EN " + NumberFormatter.FormatDuration(saves.SecondsUntilAutosave));
                Row("LÍMITE DE AUSENCIA", saves.Options.OfflineCapHours.ToString("0.#", CultureInfo.InvariantCulture) + " H");
                Row("RÉGIMEN DE AUSENCIA", ArchiveModel.RegimeName(game, saves.Options.OfflineRegime));
                if (!string.IsNullOrEmpty(saves.LastError)) Row("ÚLTIMO FALLO", saves.LastError.ToUpperInvariant());
            }

            return rows;
        }

        /// <summary>Lo que decía del último arranque la 0.0.92, concatenado.</summary>
        private static string ArchiveLoadTextAsBefore(LoadOutcome load)
        {
            if (load == null) return "CAMPAÑA NUEVA";
            if (load.ImportedFrom != null && load.Header != null)
            {
                return "CAMPAÑA IMPORTADA DESDE " + load.ImportedFrom + " (" + load.Header.CampaignTime + ", VERSIÓN " + load.Header.GameVersion + "). SIN CÓMPUTO DE AUSENCIA";
            }

            switch (load.Status)
            {
                case LoadStatus.Loaded: return "CAMPAÑA RESTAURADA DE " + load.Header.CampaignTime + " (VERSIÓN " + load.Header.GameVersion + ")";
                case LoadStatus.LoadedFromBackup: return "CAMPAÑA RESTAURADA DESDE RESPALDO (" + load.Header.CampaignTime + ")";
                case LoadStatus.Failed: return "ARCHIVO ILEGIBLE APARTADO. CAMPAÑA NUEVA";
                default: return "SIN ARCHIVO PREVIO. CAMPAÑA NUEVA";
            }
        }

        [Test]
        public void IndustryTabListsStationsWithCycleBarsAndOrders()
        {
            _model.RefreshSlow(_game, null, null);
            Assert.IsTrue(_model.Tabs.Get(CommandTab.Industry).Available, "Puestos de producción autorizados desde el inicio.");
            Assert.IsTrue(_model.Tabs.Select(CommandTab.Industry));
            _model.RefreshSlow(_game, null, null);
            IndustryPanelModel industry = _model.Industry;
            Assert.AreEqual(17, industry.Rows.Count);
            StationRow scrap = industry.Rows[0];
            Assert.AreEqual("RECUPERACIÓN", scrap.Group);
            Assert.AreEqual("SIN CONSUMO", scrap.InputText);
            Assert.AreEqual("EN ESPERA DE ÓRDENES", scrap.StatusText);
            Assert.AreEqual("COLA 0/10", scrap.QueueText);
            Assert.AreEqual("CICLO 6.0 S", scrap.CycleText);
            Assert.IsTrue(scrap.CanOrder);
            StationRow rifle = industry.Rows.Single(r => r.Id == "rec.manual.press.556");
            Assert.AreEqual(StationStatus.Locked, rifle.Status);
            Assert.IsFalse(rifle.CanOrder);

            Assert.IsNotNull(IndustryPanelModel.Order(_game, scrap.Id, 5));
            _game.Step(30); // La orden se ejecuta al inicio del primer ciclo y el puesto ya trabaja en él.
            _model.RefreshSlow(_game, null, null);
            Assert.AreEqual(StationStatus.Running, scrap.Status);
            Assert.AreEqual("COLA 5/10", scrap.QueueText);
            Assert.AreEqual(0.5, scrap.Progress, 1e-9, "30 ciclos de 0,1 s sobre 6 s.");
            StringAssert.StartsWith("EN CURSO · FALTAN 3.0 S", scrap.StatusText);
            Assert.IsTrue(scrap.CanCancel);

            _game.Update(0.05);
            _model.RefreshFast(_game);
            Assert.Greater(scrap.DisplayProgress, scrap.Progress, "La barra se interpola dentro del ciclo pendiente.");
            Assert.Less(scrap.DisplayProgress, scrap.Progress + 1.0 / 60 + 1e-9);

            ClockModel.TogglePause(_game);
            _model.RefreshFast(_game);
            Assert.AreEqual(scrap.Progress, scrap.DisplayProgress, 1e-12, "En pausa no se interpola.");
            ClockModel.TogglePause(_game);

            long serial = scrap.CompletedSerial;
            _game.Step(40);
            _model.RefreshSlow(_game, null, null);
            Assert.AreEqual(serial + 1, scrap.CompletedSerial, "Cada entrega cambia el serial (destello en la vista).");
            StringAssert.Contains("CHATARRA RECUPERADA 8 KG", industry.SummaryText);

            SetPowder(0);
            IndustryPanelModel.Order(_game, "rec.manual.press.9mm", 1);
            _game.Step(1);
            _model.RefreshSlow(_game, null, null);
            StationRow press = industry.Rows.Single(r => r.Id == "rec.manual.press.9mm");
            Assert.AreEqual(StationStatus.Blocked, press.Status);
            StringAssert.StartsWith("DETENIDO · FALTA", press.StatusText);
        }

        [Test]
        public void IndustryPanelsKeepWhatTheyComposedUntilACycleOrAChoice()
        {
            IndustryPanelModel industry = _model.Industry;
            PlannerModel planner = _model.Planner;
            WarehouseModel stores = _model.Warehouses;
            industry.Refresh(_game);
            planner.Refresh(_game);
            stores.Refresh(_game);
            string summary = industry.SummaryText, cycle = industry.Rows[0].CycleText, title = planner.TitleText, stock = stores.SummaryText;
            industry.Refresh(_game);
            planner.Refresh(_game);
            stores.Refresh(_game);
            Assert.AreSame(summary, industry.SummaryText, "Sin ciclo ni orden de por medio, el panel conserva lo que compuso.");
            Assert.AreSame(cycle, industry.Rows[0].CycleText);
            Assert.AreSame(title, planner.TitleText);
            Assert.AreSame(stock, stores.SummaryText);

            // La notación de los almacenes es una elección de la vista. Lo que se escribe igual en las dos sigue siendo la
            // misma cadena (0.0.95); 1500 se escribe distinto.
            ItemId big = _eco.Catalog.DisplayOrder.First(id => _eco.Base.Capacity(id) >= 2000 && _eco.Base.Capacity(id) < 1e12);
            _eco.Base.SetAmount(big, 1500);
            stores.Refresh(_game);
            StoredItemRow bigRow = stores.Facilities.SelectMany(f => f.Items).Single(r => r.ItemKey == _eco.Catalog.KeyOf(big));
            string amount = bigRow.AmountText, small = stores.Facilities[0].Items[0].AmountText;
            Assert.AreEqual(NumberFormatter.Format(1500, stores.Notation), amount);
            stores.Notation = stores.Notation == NotationStyle.SiPrefix ? NotationStyle.Scientific : NotationStyle.SiPrefix;
            stores.Refresh(_game);
            Assert.AreEqual(NumberFormatter.Format(1500, stores.Notation), bigRow.AmountText);
            Assert.AreNotEqual(amount, bigRow.AmountText);
            Assert.AreSame(small, stores.Facilities[0].Items[0].AmountText, "Lo que se escribe igual en las dos notaciones es la misma cadena.");

            // Los contadores y las existencias de Base Central cambian fuera del ciclo: los paneles lo cuentan.
            _game.Context.Counters.Add(ProductionCounters.Rounds, 10);
            industry.Refresh(_game);
            StringAssert.StartsWith("CARTUCHOS FABRICADOS 10 ·", industry.SummaryText);
            planner.Refresh(_game);
            string plan = planner.SummaryText + planner.StatusText;
            foreach (ItemId id in _eco.Catalog.DisplayOrder) _eco.Base.SetAmount(id, 0);
            planner.Refresh(_game);
            Assert.AreNotEqual(plan, planner.SummaryText + planner.StatusText, "Sin existencias, el plan cambia.");

            // La elección del jefe cambia el plan sin ciclo de por medio.
            planner.SetMultiplier(5);
            planner.Refresh(_game);
            Assert.AreNotEqual(title, planner.TitleText);
            string five = planner.TitleText;
            planner.Select(planner.Targets.First(t => t.ItemKey != planner.SelectedKey).ItemKey);
            planner.Refresh(_game);
            Assert.AreNotEqual(five, planner.TitleText);

            // Un ciclo hace recomponer: el puesto avanza dentro del minuto sin entregar nada.
            StationRow scrap = industry.Rows[0];
            Assert.IsNotNull(IndustryPanelModel.Order(_game, scrap.Id, 1));
            _game.Step(1);
            while (_game.CurrentTick % _game.Config.TicksPerSecond != 1) _game.Step(1);
            industry.Refresh(_game);
            stores.Refresh(_game);
            Assert.AreEqual(StationStatus.Running, scrap.Status);
            double progress = scrap.Progress;
            string status = scrap.StatusText;
            stock = stores.SummaryText;
            _game.Step(1);
            industry.Refresh(_game);
            stores.Refresh(_game);
            Assert.Greater(scrap.Progress, progress);
            Assert.AreNotEqual(status, scrap.StatusText);
            var freshStores = new WarehouseModel { Notation = stores.Notation };
            freshStores.Refresh(_game);
            PanelTexts.AreEqual(PanelTexts.Of(freshStores), PanelTexts.Of(stores), "Almacenes tras el ciclo");
            Assert.AreSame(stock, stores.SummaryText, "El resumen dice lo mismo tras el ciclo: la misma cadena (0.0.95).");
        }

        [Test]
        public void IndustryStationsAndStoresWriteEachCycleOnlyTheTextsThatSayOtherThings()
        {
            ManualProductionState manual = _game.Context.Services.Get<ManualProductionState>();
            StorageLayout layout = _game.Context.Services.Get<StorageState>().LayoutOf(WarehouseModel.BaseLocation);
            Stockpile stock = layout.Stock;
            int tps = _game.Config.TicksPerSecond;
            ItemId scrap = _eco.Catalog.Require(ItemKeys.Scrap);
            _eco.Base.SetAmount(scrap, 60);

            // Ritmo y rendimiento por encima de 1: el ciclo lleva su «(+N%)» y la salida, decimales.
            _game.Context.Modifiers.SetSource("test.manual", new[]
            {
                new StatModifier("manual.speed", ModifierKind.Multiply, 1.25), new StatModifier("manual.scrap.yield", ModifierKind.Multiply, 1.1),
            });
            for (int i = 0; i < manual.Stations.Count; i++) IndustryPanelModel.Order(_game, manual.Stations[i].Id, 3);
            var industry = new IndustryPanelModel();
            var stores = new WarehouseModel();
            Dictionary<string, string> before = null;
            int kept = 0, changed = 0;
            var statuses = new HashSet<StationStatus>();
            bool speeded = false, blocked = false, limited = false, sectioned = false, shared = false, fullSection = false;
            string sectionKey = null;
            var composer = new TextComposer();
            for (int c = 0; c < 8 * tps; c++)
            {
                if (c == 2 * tps) WarehouseModel.SetLimit(_game, ItemKeys.Scrap, 100);
                if (c == 3 * tps) stores.Notation = NotationStyle.Scientific;
                if (c == 4 * tps)
                {
                    stores.Notation = NotationStyle.Full;
                    foreach (StoredItemRow row in stores.Facilities[0].Items) _eco.Base.SetAmount(_eco.Catalog.Require(row.ItemKey), _eco.Base.Capacity(_eco.Catalog.Require(row.ItemKey)));
                }

                if (c == 5 * tps || c == 5 * tps + 1)
                {
                    StoredItemRow row = stores.Facilities.SelectMany(f => f.Items).First(r => r.CanSection && r.MaxSection > 0);
                    sectionKey = row.ItemKey;
                    WarehouseModel.SetSection(_game, row.ItemKey, WarehouseModel.SteppedSection(row, 1));
                }

                // Sin la última sección, el depósito deja de tener secciones y su texto se vacía.
                if (c == 7 * tps) WarehouseModel.SetSection(_game, sectionKey, 0);

                if (c == 6 * tps) stores.Notation = NotationStyle.SiPrefix;
                _game.Step(1);
                industry.Refresh(_game);
                stores.Refresh(_game);
                string where = "Ciclo " + c;
                var freshIndustry = new IndustryPanelModel();
                freshIndustry.Refresh(_game);
                var freshStores = new WarehouseModel { Notation = stores.Notation };
                freshStores.Refresh(_game);
                Dictionary<string, string> now = PanelTexts.Of(industry, 6), stored = PanelTexts.Of(stores, 6);
                PanelTexts.AreEqual(PanelTexts.Of(freshIndustry, 6), now, where + " (puestos)");
                PanelTexts.AreEqual(PanelTexts.Of(freshStores, 6), stored, where + " (almacenes)");
                foreach (KeyValuePair<string, string> kv in stored) now["ALMACENES" + kv.Key] = kv.Value;
                PanelTexts.Kept(before, now, where, ref kept, ref changed);
                before = now;

                // Lo mismo que la concatenación de siempre, con los formatos que devuelven cadena.
                for (int i = 0; i < manual.Stations.Count; i++)
                {
                    ManualStation st = manual.Stations[i];
                    StationRow r = industry.Rows[i];
                    string at = where + " " + st.Id;
                    statuses.Add(st.Status);
                    speeded |= st.SpeedFactor > 1 + 1e-9;
                    Assert.AreEqual(st.Recipe.Outputs.Scale(st.YieldFactor).Describe(_eco.Catalog), r.OutputText, at);
                    Assert.AreEqual("CICLO " + st.EffectiveCycleSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " S"
                        + (st.SpeedFactor > 1 + 1e-9 ? " (+" + ((st.SpeedFactor - 1) * 100).ToString("0", CultureInfo.InvariantCulture) + " %)" : string.Empty), r.CycleText, at);
                    Assert.AreEqual("COLA " + st.Pending + "/" + industry.QueueLimit, r.QueueText, at);
                    string status = st.Status == StationStatus.Running ? "EN CURSO · FALTAN " + st.SecondsRemaining.ToString("0.0", CultureInfo.InvariantCulture) + " S"
                        : st.Status == StationStatus.Blocked ? "DETENIDO · " + st.BlockDetail
                        : st.Status == StationStatus.Locked ? "SIN AUTORIZACIÓN DEL ALTO MANDO"
                        : "EN ESPERA DE ÓRDENES";
                    Assert.AreEqual(status, r.StatusText, at);
                }

                CampaignCounters counters = _game.Context.Counters;
                Assert.AreEqual("CARTUCHOS FABRICADOS " + counters.Get(ProductionCounters.Rounds).ToString("0", CultureInfo.InvariantCulture)
                    + " · CAJAS CERRADAS " + counters.Get(ProductionCounters.Boxes).ToString("0", CultureInfo.InvariantCulture)
                    + " · CHATARRA RECUPERADA " + counters.Get(ProductionCounters.ScrapCollected).ToString("0", CultureInfo.InvariantCulture) + " KG"
                    + " · CICLOS " + counters.Get(ProductionCounters.ManualCycles).ToString("0", CultureInfo.InvariantCulture)
                    + " · COLA MÁX. " + industry.QueueLimit, industry.SummaryText, where);

                int warning = 0, completed = 0, limits = 0, sections = 0;
                for (int f = 0; f < layout.Facilities.Count; f++)
                {
                    Facility facility = layout.Facilities[f];
                    FacilityPanel panel = stores.Facilities[f];
                    string unit = facility.Definition.MeasureUnit.ToUpperInvariant();
                    string at = where + " " + facility.Id;
                    if (panel.State == FillState.Full) completed++;
                    else if (panel.State == FillState.Warning) warning++;
                    Assert.AreEqual(facility.Unlimited ? "SIN LÍMITE DE CAPACIDAD"
                        : F0(facility.Used) + " / " + F0(facility.Capacity) + " " + unit + " (" + F0(panel.Fill * 100) + " %)", panel.FillText, at);
                    Assert.AreEqual(facility.Unlimited || !facility.HasSections ? string.Empty
                        : "SECCIONES " + F0(facility.TotalReserved * 100) + " % · ZONA COMÚN " + F0(facility.CommonCapacity) + " " + unit
                            + ", " + F0(Math.Min(999, facility.CommonFill * 100)) + " % OCUPADA", panel.SectionsText, at);
                    shared |= panel.SectionsText.Length > 0;
                    for (int k = 0; k < facility.Items.Count; k++)
                    {
                        if (stock.HasLimit(facility.Items[k])) limits++;
                        if (facility.SectionOf(facility.Items[k]) > 0) sections++;
                    }

                    foreach (StoredItemRow row in panel.Items)
                    {
                        ItemId item = _eco.Catalog.Require(row.ItemKey);
                        string on = at + " " + row.ItemKey;
                        Assert.AreEqual(NumberFormatter.Format(stock.Get(item), stores.Notation), row.AmountText, on);
                        Assert.AreEqual(NumberFormatter.Format(stock.EffectiveCapacity(item), stores.Notation), row.CeilingText, on);
                        Assert.AreEqual(NumberFormatter.FormatRate(stock.Rate(item).Net).ToUpperInvariant(), row.RateText, on);
                        Assert.AreEqual("PRIORIDAD " + layout.PriorityOf(item).ToLabel(), row.PriorityText, on);
                        Assert.AreEqual(stock.HasLimit(item) ? "LÍMITE " + NumberFormatter.Format(stock.Limit(item), stores.Notation) + " " + row.Unit : "SIN LÍMITE", row.LimitText, on);
                        string block = stock.Free(item) > 1e-9 ? string.Empty
                            : stock.NoRoomReason(item) == RoomLimit.StockLimit ? "LÍMITE DE EXISTENCIAS ALCANZADO"
                            : stock.NoRoomReason(item) == RoomLimit.Facility ? layout.FacilityBlockText(item)
                            : stock.NoRoomReason(item) == RoomLimit.Capacity ? "CAPACIDAD MÁXIMA ALCANZADA"
                            : string.Empty;
                        Assert.AreEqual(block, row.BlockText, on);
                        Assert.AreEqual(layout.FacilityBlockText(item), layout.AddFacilityBlockText(composer.Begin(), item).ToString(), on + " (bloqueo del depósito)");
                        Facility own = layout.FacilityOf(item);
                        fullSection |= own != null && own.HasSections && own.SectionOf(item) > 0;
                        Facility of = layout.FacilityOf(item);
                        double section = of != null ? of.SectionOf(item) : 0;
                        Assert.AreEqual(of == null || of.Unlimited ? string.Empty
                            : section <= 0 ? "SIN SECCIÓN"
                            : "SECCIÓN " + F0(section * 100) + " % · " + F0(section * of.Capacity) + " " + of.Definition.MeasureUnit.ToUpperInvariant(), row.SectionText, on);
                        blocked |= block.Length > 0;
                        limited |= row.LimitText.StartsWith("LÍMITE ", StringComparison.Ordinal);
                        sectioned |= row.SectionText.StartsWith("SECCIÓN ", StringComparison.Ordinal);
                    }
                }

                double wasted = 0;
                foreach (ItemId item in _eco.Catalog.DisplayOrder) wasted += stock.LifetimeWasted(item) * _eco.Catalog[item].UnitMassKg;
                Assert.AreEqual(stock.DisplayName + " · DEPÓSITOS " + layout.Facilities.Count + " · EN ALERTA " + warning + " · COMPLETOS " + completed
                    + " · LÍMITES DE EXISTENCIAS " + limits + " · SECCIONES " + sections + " · MERMA POR FALTA DE ESPACIO "
                    + NumberFormatter.Format(wasted, stores.Notation) + " KG", stores.SummaryText, where);
            }

            TestContext.WriteLine("conservados " + kept + " · cambiados " + changed);
            Assert.IsTrue(statuses.Contains(StationStatus.Running) && statuses.Contains(StationStatus.Blocked), "Puestos en curso y detenidos.");
            Assert.IsTrue(speeded && blocked && limited && sectioned && shared, "El ritmo, el bloqueo, el límite y las secciones se escriben.");
            Assert.IsTrue(fullSection, "Un artículo con sección en un depósito con secciones.");
            Assert.IsFalse(layout.FacilityOf(_eco.Catalog.Require(sectionKey)).HasSections, "Sin la sección, el depósito queda sin secciones.");
            Assert.Greater(kept, 40 * 8 * tps, "Los textos que dicen lo mismo siguen siendo la misma cadena ciclo tras ciclo.");
            Assert.Greater(changed, 8 * tps, "El avance de los puestos cambia lo escrito en cada ciclo.");

            static string F0(double v) => v.ToString("0", CultureInfo.InvariantCulture);
        }

        [Test]
        public void LogisticsTabShowsFacilityTreePrioritiesAndLimits()
        {
            _model.RefreshSlow(_game, null, null);
            Assert.IsFalse(_model.Tabs.Get(CommandTab.Logistics).Available, "Sin obras de almacenamiento no hay sección.");
            StringAssert.Contains("ALMACENAMIENTO", _model.Tabs.Get(CommandTab.Logistics).LockedReason);

            ItemId scrap = _eco.Catalog.Require(ItemKeys.Scrap);
            _eco.Base.SetAmount(scrap, 60);
            _game.Step(2 * _game.Config.TicksPerSecond);
            _model.RefreshSlow(_game, null, null);
            Assert.IsTrue(_model.Tabs.Select(CommandTab.Logistics), "La autorización de obras abre LOGÍSTICA.");
            _model.RefreshSlow(_game, null, null);

            WarehouseModel w = _model.Warehouses;
            Assert.AreEqual(8, w.Facilities.Count, "Incluye el muelle de expedición (0.0.19), el parque de combustibles (0.0.22) y la cámara de víveres (0.0.56).");
            FacilityPanel yard = w.Facilities[0];
            Assert.AreEqual("PATIO DE ACOPIO", yard.Name);
            Assert.AreEqual("70 / 600 KG (12 %)", yard.FillText, "60 kg chatarra + 10 kg latón.");
            Assert.AreEqual("OPERATIVO", yard.StatusText);
            StoredItemRow row = yard.Items.Single(r => r.ItemKey == ItemKeys.Scrap);
            Assert.AreEqual("PRIORIDAD NORMAL", row.PriorityText);
            Assert.AreEqual("SIN LÍMITE", row.LimitText);
            Assert.AreEqual(50, row.LimitStep);
            Assert.IsFalse(w.Facilities.Any(f => f.Items.Any(r => r.ItemKey == "ammo.762")), "Artículos nunca recibidos no se listan.");
            int structure = w.StructureRevision;

            Assert.AreEqual(Economy.Storage.FillPriority.High, WarehouseModel.NextPriority(row.Priority));
            Assert.IsNotNull(WarehouseModel.SetPriority(_game, row.ItemKey, WarehouseModel.NextPriority(row.Priority)));
            double limit = WarehouseModel.SteppedLimit(row, -1);
            Assert.AreEqual(450, limit, "Sin límite, el primer paso baja un 10% desde la cubeta.");
            WarehouseModel.SetLimit(_game, row.ItemKey, limit);
            _game.Step(1);
            _model.RefreshSlow(_game, null, null);
            row = yard.Items.Single(r => r.ItemKey == ItemKeys.Scrap);
            Assert.AreEqual("PRIORIDAD ALTA", row.PriorityText);
            Assert.AreEqual("LÍMITE 450 KG", row.LimitText);
            Assert.IsTrue(double.IsPositiveInfinity(WarehouseModel.SteppedLimit(row, +1)), "Subir hasta la cubeta retira el límite.");
            Assert.AreEqual(structure, w.StructureRevision, "Cambiar valores no reconstruye la vista.");

            _eco.Base.SetAmount(scrap, 450);
            _model.RefreshSlow(_game, null, null);
            Assert.AreEqual(FillState.Full, row.State);
            Assert.AreEqual("LÍMITE DE EXISTENCIAS ALCANZADO", row.BlockText);
            Assert.AreEqual("450", Chip(ItemKeys.Scrap).CapacityText, "La barra superior muestra el techo real (límite).");
            Assert.AreEqual(FillState.Full, Chip(ItemKeys.Scrap).State);

            WarehouseModel.SetLimit(_game, ItemKeys.Scrap, double.PositiveInfinity);
            _eco.Base.SetAmount(_eco.Catalog.Require(ItemKeys.Brass), 100);
            _game.Step(_game.Config.TicksPerSecond);
            _model.RefreshSlow(_game, null, null);
            Assert.AreEqual(FillState.Warning, yard.State, "550/600 kg: patio sobre el 80%.");
            Assert.AreEqual("SOBRE EL 80 % · PRIORIDAD BAJA EN ESPERA", yard.StatusText);
            Assert.AreEqual("500", Chip(ItemKeys.Scrap).CapacityText, "Prioridad alta: el patio aún admite chatarra hasta su cubeta.");
            StringAssert.Contains("MERMA POR FALTA DE ESPACIO 0 KG", w.SummaryText);
        }

        private void SetPowder(double amount) => _eco.Base.SetAmount(_eco.Catalog.Require(ItemKeys.Powder), amount);

        private string Value(string key) => _model.Archive.Rows.Single(r => r.Key == key).Value;
    }
}
