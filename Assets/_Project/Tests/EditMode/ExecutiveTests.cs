using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Combat.Ammunition;
using Retaguardia.Combat.Morale;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Presentation;
using Retaguardia.Progression.Executive;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>
    /// Órdenes ejecutivas con enfriamiento (0.0.65): catálogo y validador; constitución del gabinete y autorizaciones;
    /// cursar con coste, vigencia y medidas en vigor; cese con secuela y enfriamiento; plazas y exclusión por grupo;
    /// mantenimiento por hora y caducidad; revocación; efectos reales (cadencia de las líneas, eficacia del fuego,
    /// consumo de munición, moral por frente y retaguardia); guardado y partidas anteriores; panel de la pestaña MANDO.
    /// </summary>
    public sealed class ExecutiveTests
    {
        private GameManager _game;
        private ExecutiveState _exo;
        private UnlockState _unlocks;
        private EconomyState _economy;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            Bind(_game);
            Minutes(1);
        }

        [TearDown]
        public void TearDown() => _game?.Dispose();

        private void Bind(GameManager game)
        {
            _game = game;
            _exo = game.Context.Services.Get<ExecutiveState>();
            _unlocks = game.Context.Services.Get<UnlockState>();
            _economy = game.Context.Services.Get<EconomyState>();
            _tps = game.Config.TicksPerSecond;
            TestGames.NoUpkeep(game);
        }

        // ---------------------------------------------------------------- Utilidades

        private void Minutes(long minutes) => _game.Step(minutes * _tps);

        private void ToHour()
        {
            long now = _exo.Now;
            Minutes((now / 60 + 1) * 60 - now);
        }

        private ExecutiveOrderCommand Order(string abbr, ExecutiveAction action = ExecutiveAction.Issue)
        {
            var c = new ExecutiveOrderCommand(Find(abbr).Id, action);
            _game.Enqueue(c);
            _game.Step(1);
            return c;
        }

        private ExecutiveOrder Find(string abbr) => _exo.Orders.First(o => o.Abbr == abbr);

        private void Stock(string item, double amount)
        {
            ItemId id = _economy.Catalog.Require(item);
            _economy.Base.SetAmount(id, amount);
        }

        private double Held(string item) => _economy.Base.Get(_economy.Catalog.Require(item));

        private double Factor(string stat) => _game.Context.Modifiers.Factor(stat);

        private double Added(string stat) => _game.Context.Modifiers.Apply(stat, 0);

        private void Authorize(params string[] unlocks)
        {
            for (int i = 0; i < unlocks.Length; i++) _unlocks.GrantSilently(unlocks[i]);
        }

        private static int CountLog(GameManager game, string fragment)
        {
            int n = 0;
            for (int i = 0; i < game.Log.Count; i++)
            {
                string m = game.Log[i].Message;
                if (m != null && m.Contains(fragment)) n++;
            }

            return n;
        }

        private static string Rejects(Action<JsonArray> change)
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Executive));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.Executive, JsonWriter.Write(doc));
            var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            return ex.Message;
        }

        private static JsonObject Entry(JsonArray entries, string id)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                JsonObject o = entries[i].AsObject();
                if (o.GetString("id", string.Empty) == id) return o;
            }

            throw new AssertionException("Sin entrada " + id);
        }

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void TheCatalogDefinesTheCabinetAndTenOrdersWithTheirGroups()
        {
            GameCatalog c = _game.Context.Services.Get<GameCatalog>();
            Assert.IsTrue(c.HasExecutive);
            Assert.AreEqual(2, c.ExecutiveCabinet.Slots);
            CollectionAssert.AreEqual(new[] { "JIL", "REC", "PVC", "AMP", "FLB", "ECM", "TFU", "LER", "REX", "PET" }, c.ExecutiveOrders.Select(o => o.Abbr).ToArray());
            foreach (ExecutiveOrderDefinition d in c.ExecutiveOrders)
            {
                Assert.Greater(d.Effects.Count, 0, d.Id);
                Assert.Greater(d.Duration, 0, d.Id);
                Assert.IsNotEmpty(d.Legend, d.Id);
                Assert.AreEqual(d.Aftermath > 0, d.AfterEffects.Count > 0, d.Id);
            }

            CollectionAssert.AreEquivalent(new[] { "JIL", "REC" }, c.ExecutiveOrders.Where(o => o.Group == "industria").Select(o => o.Abbr).ToArray());
            CollectionAssert.AreEquivalent(new[] { "FLB", "ECM" }, c.ExecutiveOrders.Where(o => o.Group == "fuego").Select(o => o.Abbr).ToArray());
            UpgradeDefinition cab = c.Upgrades.Require("upg.command.cabinet");
            Assert.AreEqual(2, cab.MaxLevel);
            Assert.IsTrue(cab.EffectsPerLevel.Any(e => e.Stat == StatKeys.ExecutiveSlots && e.Kind == ModifierKind.Add && e.Value == 1));
        }

        [Test]
        public void TheValidatorRejectsABrokenCabinet()
        {
            StringAssert.Contains("abreviatura repetida", Rejects(e => Entry(e, "exo.power").Set("abbr", "JIL")));
            StringAssert.Contains("la secuela necesita duración y efectos a la vez", Rejects(e => Entry(e, "exo.shift").Set("aftermath", 0)));
            StringAssert.Contains("la secuela no puede durar más que el enfriamiento", Rejects(e => Entry(e, "exo.alert").Set("aftermath", 2000)));
            StringAssert.Contains("autorización desconocida", Rejects(e => Entry(e, "exo.fire").Set("unlock", "unl.nada")));
            StringAssert.Contains("tiene una sola orden", Rejects(e => Entry(e, "exo.saving").Set("group", "ahorro")));
            StringAssert.Contains("las plazas de orden simultánea van de 1 a", Rejects(e => Entry(e, "exo.cabinet").Set("slots", 9)));
        }

        // ---------------------------------------------------------------- Constitución y autorizaciones

        [Test]
        public void TheCabinetIsConstitutedAndAnnouncesEachNewAuthorizationOnce()
        {
            Assert.IsTrue(_exo.Started);
            Assert.AreEqual(1, CountLog(_game, "GABINETE DEL MANDO CONSTITUIDO: 2 PLAZAS"));
            Assert.AreEqual(ExecutiveStatus.Ready, _exo.StatusOf(Find("REX")), "Sin autorización previa.");
            Assert.AreEqual(ExecutiveStatus.Locked, _exo.StatusOf(Find("JIL")));
            ExecutiveOrderCommand denied = Order("JIL");
            Assert.AreEqual(ExecutiveResult.Locked, denied.Result);
            StringAssert.Contains("LÍNEAS DE PRENSA AUTOMÁTICAS", denied.Detail);
            Authorize("unl.lines.press");
            Assert.AreEqual(ExecutiveStatus.Ready, _exo.StatusOf(Find("JIL")));
            ToHour();
            Assert.AreEqual(1, CountLog(_game, "ORDEN EJECUTIVA JIL (JORNADA INTENSIVA EN LAS LÍNEAS) AUTORIZADA POR EL ALTO MANDO"));
            ToHour();
            Assert.AreEqual(1, CountLog(_game, "ORDEN EJECUTIVA JIL (JORNADA INTENSIVA EN LAS LÍNEAS) AUTORIZADA"), "Una sola vez.");
        }

        // ---------------------------------------------------------------- Ciclo de una orden

        [Test]
        public void AnIssuedOrderChargesItsCostRulesForItsSpanThenCoolsDown()
        {
            Stock("res.rations", 500);
            ExecutiveOrder rex = Find("REX");
            MoraleState morale = _game.Context.Services.Get<MoraleState>();
            double before = morale.Bonus;
            ExecutiveOrderCommand c = Order("REX");
            Assert.AreEqual(ExecutiveResult.Ok, c.Result, c.Detail);
            long issued = rex.IssuedAt;
            Assert.AreEqual(420, Held("res.rations"), 1e-6, "Coste de 80 raciones.");
            Assert.AreEqual(before + 5, morale.Bonus, 1e-9);
            Assert.AreEqual(ExecutiveStatus.Active, _exo.StatusOf(rex));
            Assert.AreEqual(issued + 720, rex.Until);
            StringAssert.Contains("ORDEN EJECUTIVA REX CURSADA: RANCHO EXTRAORDINARIO EN VIGOR HASTA", _game.Log.FindLatestContaining("REX CURSADA").Message);
            Assert.AreEqual(ExecutiveResult.AlreadyActive, Order("REX").Result);
            Minutes(issued + 720 - _exo.Now);
            Assert.IsFalse(rex.Active);
            Assert.AreEqual(before, morale.Bonus, 1e-9, "Cesan las medidas.");
            Assert.AreEqual(ExecutiveStatus.Cooldown, _exo.StatusOf(rex));
            Assert.AreEqual(issued + 720 + 2880, rex.ReadyAt);
            Assert.AreEqual(1, CountLog(_game, "ORDEN EJECUTIVA REX CUMPLIDA: 12 H EN VIGOR"));
            Assert.AreEqual(720, rex.Minutes);
            ExecutiveOrderCommand cooling = Order("REX");
            Assert.AreEqual(ExecutiveResult.Cooling, cooling.Result);
            StringAssert.StartsWith("EN ENFRIAMIENTO HASTA D+", cooling.Detail);
            Minutes(rex.ReadyAt - _exo.Now);
            Assert.AreEqual(ExecutiveStatus.Ready, _exo.StatusOf(rex));
            Assert.AreEqual(1, CountLog(_game, "ORDEN EJECUTIVA REX (RANCHO EXTRAORDINARIO) DISPONIBLE DE NUEVO"));
            Assert.AreEqual(1, _exo.TotalIssued);
            Assert.AreEqual(1, _exo.TotalExpired);
        }

        [Test]
        public void TheIntensiveShiftSpeedsTheLinesAndLeavesTheRearTiredAfterwards()
        {
            Authorize("unl.lines.press");
            Stock("res.rations", 200);
            MoraleState morale = _game.Context.Services.Get<MoraleState>();
            double speed = Factor(StatKeys.IndustrySpeed);
            Assert.AreEqual(ExecutiveResult.Ok, Order("JIL").Result);
            Assert.AreEqual(speed + 0.20, Factor(StatKeys.IndustrySpeed), 1e-9);
            Assert.AreEqual(1.30, Factor(StatKeys.IndustryWear), 1e-9);
            ExecutiveOrder jil = Find("JIL");
            Minutes(jil.Until - _exo.Now);
            Assert.AreEqual(speed, Factor(StatKeys.IndustrySpeed), 1e-9);
            Assert.AreEqual(ExecutiveStatus.Aftermath, _exo.StatusOf(jil));
            Assert.AreEqual(-4, morale.RearOrders, 1e-9);
            Assert.AreEqual(0, morale.FrontOrders, 1e-9, "La secuela es solo de la retaguardia.");
            var parts = new List<MoraleFactor>();
            morale.RearTargetNow(parts);
            Assert.IsTrue(parts.Any(p => p.Name == MoraleState.OrdersTerm && Math.Abs(p.Points + 4) < 1e-9));
            StringAssert.Contains("SECUELA HASTA", _game.Log.FindLatestContaining("JIL CUMPLIDA").Message);
            Minutes(jil.AfterUntil - _exo.Now);
            Assert.AreEqual(0, morale.RearOrders, 1e-9);
            Assert.AreEqual(ExecutiveStatus.Cooldown, _exo.StatusOf(jil));
            Assert.AreEqual(1, CountLog(_game, "CESA LA SECUELA DE LA ORDEN EJECUTIVA JIL"));
        }

        // ---------------------------------------------------------------- Plazas y exclusión

        [Test]
        public void TheCabinetSlotsAndTheExclusionGroupsLimitTheOrdersInForce()
        {
            Authorize("unl.lines.press", "unl.power.grid", "unl.tab.front");
            Stock("res.rations", 500);
            Stock("res.parts", 20);
            Assert.AreEqual(ExecutiveResult.Ok, Order("JIL").Result);
            ExecutiveOrderCommand rec = Order("REC");
            Assert.AreEqual(ExecutiveResult.Exclusive, rec.Result);
            StringAssert.StartsWith("EXCLUYENTE CON JIL EN VIGOR HASTA", rec.Detail);
            Assert.AreEqual(ExecutiveResult.Ok, Order("PET").Result);
            ExecutiveOrderCommand amp = Order("AMP");
            Assert.AreEqual(ExecutiveResult.NoSlot, amp.Result);
            Assert.AreEqual("SIN PLAZA EN EL GABINETE: 2 DE 2 ÓRDENES EN VIGOR", amp.Detail);
            _game.Context.Modifiers.SetSource("test.cabinet", new[]
            {
                new StatModifier(StatKeys.ExecutiveSlots, ModifierKind.Add, 1),
                new StatModifier(StatKeys.ExecutiveCooldown, ModifierKind.Percent, -0.5),
            });
            Assert.AreEqual(3, _exo.Slots);
            Assert.AreEqual(ExecutiveResult.Ok, Order("AMP").Result);
            Assert.AreEqual(3, _exo.ActiveCount);
            Assert.AreEqual(540, _exo.CooldownMinutes(Find("AMP")), "Enfriamiento de 18 h a la mitad.");
            Assert.AreEqual(ExecutiveResult.NoSlot, Order("FLB").Result, "Tres de tres plazas en uso.");
        }

        [Test]
        public void FreeFireAndAmmunitionEconomyMoveTheFireAndTheExpenditure()
        {
            Authorize("unl.tab.front");
            AmmunitionState ammo = _game.Context.Services.Get<AmmunitionState>();
            Assert.AreEqual(1, ammo.AmmoUse, 1e-9);
            Assert.AreEqual(ExecutiveResult.Ok, Order("FLB").Result);
            Assert.AreEqual(1.40, ammo.AmmoUse, 1e-9);
            Assert.AreEqual(1.15, Factor(StatKeys.CombatDamage), 1e-9);
            Assert.AreEqual(1, Factor(StatKeys.CombatLethality), 1e-9, "Los muertos propios no cambian.");
            Assert.AreEqual(ExecutiveResult.Exclusive, Order("ECM").Result);
            Assert.AreEqual(ExecutiveResult.Ok, Order("FLB", ExecutiveAction.Revoke).Result);
            Assert.AreEqual(1, ammo.AmmoUse, 1e-9);
            Assert.AreEqual(ExecutiveResult.Ok, Order("ECM").Result, "Revocada la otra, la del grupo queda libre.");
            Assert.AreEqual(0.70, ammo.AmmoUse, 1e-9);
            Assert.AreEqual(0.90, Factor(StatKeys.CombatDamage), 1e-9);
        }

        // ---------------------------------------------------------------- Mantenimiento, caducidad y revocación

        [Test]
        public void AnOrderWhoseUpkeepIsNotCoveredLapsesWithItsAftermath()
        {
            Authorize("unl.tab.front");
            Stock("res.fuel", 7);
            ExecutiveOrder amp = Find("AMP");
            MoraleState morale = _game.Context.Services.Get<MoraleState>();
            Assert.AreEqual(ExecutiveResult.Ok, Order("AMP").Result);
            Assert.AreEqual(1.25, Factor(StatKeys.CombatWatch), 1e-9);
            Assert.AreEqual(1, Added(StatKeys.ThreatWarning), 1e-9);
            long issued = amp.IssuedAt;
            Minutes(issued + 60 - _exo.Now);
            Assert.IsTrue(amp.Active);
            Assert.AreEqual(2, Held("res.fuel"), 1e-6, "Primera hora: 5 L.");
            Minutes(60);
            Assert.IsFalse(amp.Active);
            Assert.AreEqual(ExecutiveEnd.Lapsed, amp.LastEnd);
            Assert.AreEqual(1, _exo.TotalLapsed);
            Assert.AreEqual(1, Factor(StatKeys.CombatWatch), 1e-9);
            Assert.AreEqual(-3, morale.FrontOrders, 1e-9, "La secuela rige también al caducar.");
            Assert.AreEqual(issued + 120 + 1080, amp.ReadyAt);
            LogEntry e = _game.Log.FindLatestContaining("AMP CADUCADA");
            Assert.AreEqual(Precedence.Priority, e.Precedence);
            StringAssert.Contains("2 DE 5 L DE COMBUSTIBLE", e.Message);
        }

        [Test]
        public void TheCommandRevokesAnOrderWithTheFullCooldownAndDeniesTheRest()
        {
            Stock("res.parts", 10);
            ExecutiveOrder pet = Find("PET");
            Assert.AreEqual(ExecutiveResult.NotActive, Order("PET", ExecutiveAction.Revoke).Result);
            Assert.AreEqual(ExecutiveResult.Ok, Order("PET").Result);
            Assert.AreEqual(1.30, Factor(StatKeys.ResearchSpeed), 1e-9);
            Minutes(pet.IssuedAt + 120 - _exo.Now);
            ExecutiveOrderCommand c = Order("PET", ExecutiveAction.Revoke);
            Assert.AreEqual(ExecutiveResult.Ok, c.Result);
            Assert.AreEqual(1, Factor(StatKeys.ResearchSpeed), 1e-9);
            Assert.AreEqual(ExecutiveEnd.Revoked, pet.LastEnd);
            Assert.AreEqual(pet.Until + 1440, pet.ReadyAt, "Enfriamiento completo.");
            StringAssert.Contains("ORDEN EJECUTIVA PET REVOCADA POR EL MANDO TRAS 2 H EN VIGOR", _game.Log.FindLatestContaining("PET REVOCADA").Message);
            Stock("res.rations", 10);
            ExecutiveOrderCommand poor = Order("REX");
            Assert.AreEqual(ExecutiveResult.Insufficient, poor.Result);
            StringAssert.Contains("10 DE 80 U DE RACIONES", poor.Detail);
            Assert.AreEqual(10, Held("res.rations"), 1e-9, "Nada cobrado.");
        }

        // ---------------------------------------------------------------- Guardado

        [Test]
        public void SaveAndLoadKeepTheOrdersInForceTheAftermathsAndTheCooldowns()
        {
            Authorize("unl.lines.press", "unl.tab.front");
            Stock("res.rations", 400);
            Stock("res.fuel", 400);
            Order("JIL");
            Order("AMP");
            Minutes(Find("AMP").Until - _exo.Now + 30);
            Assert.AreEqual(ExecutiveStatus.Aftermath, _exo.StatusOf(Find("AMP")));
            Assert.IsTrue(Find("JIL").Active);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                TestGames.NoUpkeep(load.Game);
                ExecutiveState copy = load.Game.Context.Services.Get<ExecutiveState>();
                Assert.IsTrue(copy.Orders.First(o => o.Abbr == "JIL").Active);
                Assert.AreEqual(1.20, load.Game.Context.Modifiers.Factor(StatKeys.IndustrySpeed), 1e-9);
                Assert.AreEqual(-3, load.Game.Context.Modifiers.Apply(StatKeys.MoraleFront, 0), 1e-9);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(900);
                load.Game.Step((_exo.Now - copy.Now) * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Mismo cese, secuela y enfriamiento tras la carga.");
                Assert.AreEqual(_exo.TotalExpired, copy.TotalExpired);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void ASaveFromBeforeTheCabinetOpensWithNoOrdersInForce()
        {
            Stock("res.rations", 200);
            Order("REX");
            _exo.RestoreState(new JsonObject(), null);
            Assert.IsFalse(Find("REX").Active);
            Assert.AreEqual(0, _exo.TotalIssued);
            Assert.IsFalse(_game.Context.Modifiers.HasSource(ExecutiveState.SourcePrefix + "exo.mess"), "Las medidas se retiran.");
            Assert.IsFalse(_exo.Started);
            Minutes(1);
            Assert.IsTrue(_exo.Started);
        }

        // ---------------------------------------------------------------- Presentación

        [Test]
        public void TheCommandTabShowsTheCabinetWithoutTouchingTheGame()
        {
            Stock("res.rations", 300);
            Order("REX");
            var cc = new CommandCenterModel();
            cc.Tabs.Refresh(null);
            ulong hash = _game.ComputeStateHash();
            Assert.IsTrue(cc.Tabs.Select(CommandTab.Command));
            cc.RefreshSlow(_game, null, null);
            Assert.AreEqual(hash, _game.ComputeStateHash(), "La pestaña solo lee.");
            ExecutiveModel m = cc.Executive;
            Assert.IsTrue(m.Visible);
            Assert.AreEqual(10, m.Rows.Count);
            StringAssert.StartsWith("GABINETE DEL MANDO · PLAZAS 1 DE 2 EN USO", m.HeaderText);
            StringAssert.StartsWith("EN VIGOR: REX HASTA D+", m.ActiveText);
            ExecutiveOrderRow rex = m.Find("exo.mess");
            Assert.AreEqual(ExecutiveStatus.Active, rex.Status);
            Assert.AreEqual("REVOCAR", rex.ActionLabel);
            Assert.IsTrue(rex.CanRevoke);
            StringAssert.StartsWith("EN VIGOR HASTA D+", rex.StatusText);
            StringAssert.EndsWith("QUEDAN 12 H", rex.StatusText, "Sin mantenimiento por hora.");
            StringAssert.Contains("VIGENCIA 12 H · ENFRIAMIENTO 2 DÍAS · COSTE 80 U RACIONES", rex.TermsText);
            ExecutiveOrderRow jil = m.Find("exo.shift");
            Assert.AreEqual(ExecutiveStatus.Locked, jil.Status);
            Assert.IsFalse(jil.CanIssue);
            StringAssert.StartsWith("SIN AUTORIZACIÓN DEL ALTO MANDO: LÍNEAS DE PRENSA AUTOMÁTICAS", jil.StatusText);
            StringAssert.Contains("SECUELA AL CESAR: MORAL DE RETAGUARDIA −4 DURANTE 12 H", jil.AfterText);
            Assert.AreEqual(1, m.Journal.Count);

            // Puerta de refresco: un artículo de Base que el gabinete no lee no lo recompone.
            string header = m.HeaderText, terms = rex.TermsText;
            Stock("res.brass", 77);
            cc.RefreshSlow(_game, null, null);
            Assert.AreSame(header, m.HeaderText, "Lo que no se leyó al componer no cuenta.");
            Assert.AreSame(terms, m.Find("exo.mess").TermsText);

            // Una autorización concedida fuera de un ciclo (los escenarios lo hacen) habilita su orden.
            Authorize("unl.lines.press");
            cc.RefreshSlow(_game, null, null);
            Assert.AreEqual(ExecutiveStatus.Ready, m.Find("exo.shift").Status, m.Find("exo.shift").StatusText);
            ExecutiveOrderCommand c = ExecutiveModel.Order(_game, rex);
            Assert.AreEqual(ExecutiveAction.Revoke, c.Action);
            _game.Step(1);
            Assert.AreEqual(ExecutiveResult.Ok, c.Result);
            cc.RefreshSlow(_game, null, null);
            Assert.AreEqual(ExecutiveStatus.Cooldown, m.Find("exo.mess").Status);
            StringAssert.Contains("REVOCADA · DISPONIBLE D+", m.Find("exo.mess").StatusText);
        }
    }
}
