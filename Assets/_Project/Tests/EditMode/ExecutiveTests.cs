using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Retaguardia.Combat.Ammunition;
using Retaguardia.Combat.Morale;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Text;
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

            // Sin la plaza de más, tres órdenes en vigor en dos plazas: el motivo compuesto dice las dos cifras.
            _game.Context.Modifiers.SetSource("test.cabinet", new StatModifier[0]);
            Assert.AreEqual(2, _exo.Slots);
            Assert.AreEqual(ExecutiveResult.NoSlot, _exo.CanIssue(Find("FLB"), out string full));
            Assert.AreEqual("SIN PLAZA EN EL GABINETE: 3 DE 2 ÓRDENES EN VIGOR", full);
            var t = new TextComposer();
            Assert.AreEqual(ExecutiveResult.NoSlot, _exo.CanIssue(Find("FLB"), t.Begin()));
            Assert.AreEqual(full, t.ToString());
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

        // ---------------------------------------------------------------- Textos compuestos (0.0.91)

        [Test]
        public void TheComposedCabinetTextsSayWhatTheStringsSaid()
        {
            var t = new TextComposer(16);
            var rng = new Random(65);
            var minutes = new List<long> { long.MinValue, -1441, -60, -1, 0, 1, 9, 10, 59, 60, 61, 599, 600, 1439, 1440, 1441, 2879, 2880, 2881, 4320, 4380, 14399, 14400, 1000000, long.MaxValue };
            for (long m = -10; m <= 6000; m++) minutes.Add(m);
            for (int k = 1; k <= 40; k++) minutes.Add(k * 1440L);
            for (int i = 0; i < 3000; i++) minutes.Add((long)(rng.NextDouble() * 20000000) - 100);
            foreach (long m in minutes)
            {
                Assert.AreEqual("EN " + ExecutiveState.When(m), ExecutiveState.AddWhen(t.Begin().Add("EN "), m).ToString(), "Fecha " + m);
                Assert.AreEqual("DURA " + ExecutiveState.Span(m), ExecutiveState.AddSpan(t.Begin().Add("DURA "), m).ToString(), "Lapso " + m);
            }

            var numbers = new List<double> { 0, -0.0, 0.04, 0.05, 0.05000001, 0.95, 0.96, 1, 1.25, 1.35, 2.45, 9.95, 79.99, 99.95, -0.04, -0.05, -1.25, -79.99, 1e9, 1e15 + 0.5, 1e21, -1e21, double.NaN, double.PositiveInfinity, double.NegativeInfinity, double.Epsilon, double.MaxValue };
            for (int i = -2000; i <= 2000; i++) numbers.Add(i * 0.05);
            for (int i = 0; i < 3000; i++) numbers.Add((rng.NextDouble() - 0.3) * Math.Pow(10, rng.Next(0, 9)));
            foreach (double v in numbers)
            {
                Assert.AreEqual("X" + ExecutiveState.Number(v), ExecutiveState.AddNumber(t.Begin().Add('X'), v).ToString(), "Cifra " + v.ToString("R", CultureInfo.InvariantCulture));
            }

            var bundles = new List<ItemBundle> { ItemBundle.Empty, ItemBundle.Of(_economy.Catalog, ("res.rations", 80), ("res.fuel", 12.5), ("res.parts", 2), ("res.scrap", 0.25), ("cmp.primer", 40)) };
            foreach (ExecutiveOrder o in _exo.Orders)
            {
                bundles.Add(o.Definition.Cost);
                bundles.Add(o.Definition.Upkeep);
            }

            var stocks = new[] { 0, 0.04, 0.05, 1.25, 1.96, 2, 7, 12.49, 12.5, 30, 59.95, 60, 79.9999999999, 80, 500 };
            string[] items = { "res.rations", "res.fuel", "res.parts", "res.scrap", "cmp.primer" };
            int shortfalls = 0, several = 0;
            for (int k = 0; k < 60; k++)
            {
                for (int i = 0; i < items.Length; i++) Stock(items[i], stocks[(k * (i + 3) + i) % stocks.Length]);
                foreach (ItemBundle b in bundles)
                {
                    Assert.AreEqual("COSTE " + _exo.Describe(b), _exo.AddDescribe(t.Begin().Add("COSTE "), b).ToString());
                    string old = _exo.Shortfall(b);
                    Assert.AreEqual("FALTA " + old, _exo.AddShortfall(t.Begin().Add("FALTA "), b).ToString(), "Faltante de " + _exo.Describe(b));
                    if (old.Length > 0) shortfalls++;
                    if (old.Contains(", ")) several++;
                }
            }

            Assert.Greater(shortfalls, 100);
            Assert.Greater(several, 20, "Faltan varios artículos del mismo paquete.");
            ItemDefinition primer = _economy.Catalog[_economy.Catalog.Require("cmp.primer")];
            Assert.AreEqual(string.Empty, primer.Unit, "Un artículo sin unidad.");
            Stock("cmp.primer", 3);
            StringAssert.Contains("3 DE 40 DE " + primer.Name, _exo.AddShortfall(t.Begin(), bundles[1]).ToString(), "Sin unidad, sin espacio de más.");

            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            src.Set(CatalogDocuments.Executive, "{\"schema\":1,\"entries\":[]}");
            var bare = new ExecutiveState(GameCatalog.Load(src), _economy, null, null);
            Assert.IsFalse(bare.Configured);
            string detail;
            Assert.AreEqual(bare.CanIssue(null, out detail), bare.CanIssue(null, t.Begin().Add('>')));
            Assert.AreEqual(">" + detail, t.ToString());
            Assert.AreEqual(_exo.CanIssue(null, out detail), _exo.CanIssue(null, t.Begin()));
            Assert.AreEqual(detail, t.ToString());
            Assert.AreEqual("ORDEN NO CATALOGADA", detail);

            Assert.Throws<ArgumentNullException>(() => ExecutiveState.AddWhen(null, 0));
            Assert.Throws<ArgumentNullException>(() => ExecutiveState.AddSpan(null, 60));
            Assert.Throws<ArgumentNullException>(() => ExecutiveState.AddNumber(null, 1));
            Assert.Throws<ArgumentNullException>(() => _exo.AddDescribe(null, _exo.Orders[0].Definition.Cost));
            Assert.Throws<ArgumentNullException>(() => _exo.AddShortfall(null, _exo.Orders[0].Definition.Cost));
            Assert.Throws<ArgumentNullException>(() => _exo.CanIssue(_exo.Orders[0], (TextComposer)null));
        }

        [Test]
        public void TheCabinetPanelComposesWhatItShowedAndKeepsTheStringsThatSayTheSame()
        {
            var seen = new HashSet<string>();
            var check = new ExecutivePanelCheck(seen);
            void Look(string where) => check.Check(_game, where);
            void Walk(string where, int minutes, int every)
            {
                for (int i = 0; i < minutes; i += every)
                {
                    Minutes(every);
                    Look(where + " +" + (i + every));
                }
            }

            check.Hidden();
            Look("constituido");
            Stock("res.rations", 10);
            Stock("res.parts", 1.5);
            Stock("res.fuel", 0);
            Stock("res.scrap", 0.25);
            Look("sin existencias");
            Stock("res.rations", 500);
            Stock("res.parts", 20);
            Stock("res.fuel", 400);
            Stock("res.scrap", 100);
            Look("con existencias");
            Assert.AreEqual(ExecutiveResult.Ok, Order("REX").Result);
            Look("REX cursada");
            Walk("REX en vigor", 3, 1);
            Authorize("unl.lines.press", "unl.power.grid", "unl.tab.front");
            Look("autorizadas");
            Minutes(1);
            Look("anunciadas");
            Assert.AreEqual(ExecutiveResult.Ok, Order("JIL").Result);
            Look("JIL cursada: REC excluyente y sin plaza");
            Stock("res.scrap", 12.5);
            Look("sin plaza y sin chatarra");
            _game.Context.Modifiers.SetSource("test.cabinet", new[]
            {
                new StatModifier(StatKeys.ExecutiveSlots, ModifierKind.Add, 1),
                new StatModifier(StatKeys.ExecutiveCooldown, ModifierKind.Percent, -0.5),
            });
            Minutes(1);
            Look("tres plazas y enfriamiento a la mitad");
            Assert.AreEqual(ExecutiveResult.Ok, Order("AMP").Result);
            Look("AMP cursada con su mantenimiento");
            Walk("tres en vigor", 130, 10);
            Assert.AreEqual(ExecutiveResult.Ok, Order("REX", ExecutiveAction.Revoke).Result);
            Look("REX revocada");
            Stock("res.fuel", 2);
            Walk("AMP sin combustible", 70, 7);
            Assert.IsFalse(Find("AMP").Active, "AMP caduca.");
            Stock("res.fuel", 400);
            _game.Context.Modifiers.ClearSource("test.cabinet");
            Minutes(1);
            Look("sin la obra del gabinete");
            Assert.AreEqual(ExecutiveResult.Ok, Order("FLB").Result);
            Assert.AreEqual(ExecutiveResult.Exclusive, Order("ECM").Result);
            Look("FLB cursada");
            Assert.AreEqual(ExecutiveResult.Ok, Order("FLB", ExecutiveAction.Revoke).Result);
            Look("FLB revocada");
            Minutes(Find("JIL").Until - _exo.Now);
            Look("JIL cumplida con secuela");
            Assert.AreEqual(ExecutiveResult.Ok, Order("PET").Result);
            Assert.AreEqual(ExecutiveResult.Ok, Order("LER").Result);
            Look("PET y LER cursadas");
            Walk("con secuelas y enfriamientos", 37 * 60, 97);
            Assert.AreEqual(ExecutiveResult.Ok, Order("PET").Result, "PET, otra vez.");
            Look("PET, dos veces");
            check.Hidden();
            Walk("tras ocultarse", 3 * 24 * 60, 211);
            Assert.AreEqual(ExecutiveResult.Ok, Order("REX").Result);
            Assert.AreEqual(ExecutiveResult.Ok, Order("REX", ExecutiveAction.Revoke).Result);
            Look("REX otra vez, revocada");
            Assert.AreEqual(ExecutiveModel.MaxJournalRows, check.Model.Journal.Count);

            // Una partida de antes del gabinete deja el diario vacío: las filas siguen, el diario se recorta.
            _exo.RestoreState(new JsonObject(), null);
            Assert.AreEqual(0, _exo.Journal.Count);
            Look("partida de antes del gabinete");
            Assert.AreEqual(0, check.Model.Journal.Count);
            Minutes(1);
            Look("constituido de nuevo");

            string[] required =
            {
                "oculto", "sin órdenes en vigor", "en vigor", "secuelas", "enfriamiento", "cursada una vez", "cursada varias veces",
                "en vigor con mantenimiento", "en vigor sin mantenimiento", "secuela", "enfriamiento cumplida", "enfriamiento revocada",
                "enfriamiento caducada", "disponible", "disponible sin poder", "sin autorización", "días", "horas y minutos", "minutos",
                "cursar Ok", "cursar Locked", "cursar AlreadyActive", "cursar Cooling", "cursar Exclusive", "cursar NoSlot", "cursar Insufficient",
                "cursar Unknown", "diario lleno", "diario desplazado",
            };
            foreach (string r in required) Assert.IsTrue(seen.Contains(r), "Sin pasar por «" + r + "»: " + string.Join(", ", seen.OrderBy(x => x)));
            Assert.Greater(check.Checks, 80);
            Assert.Greater(check.Kept, 5000, "Lo que dice lo mismo conserva su cadena.");
            Assert.Greater(check.Shifted, 100, "Las líneas del diario bajan de fila con su cadena.");
            Assert.Greater(check.Reused, 800, "Las filas se reutilizan.");
        }

        [Test]
        public void TheCabinetPanelRecomposesWithoutAllocatingWhenWhatItSaysHoldsStill()
        {
            var model = new ExecutiveModel();
            void HoldsStill(string where)
            {
                Stock("res.rations", 10);
                model.Refresh(_game);
                model.Refresh(_game);
                Dictionary<string, string> before = PanelTexts.Of(model, 4);
                List<ExecutiveOrderRow> rows = model.Rows.ToList();
                int compositions = model.Compositions;
                long bytes = 0;
                for (int i = 0; i < 200; i++)
                {
                    // Las raciones que el gabinete lee al decir lo que falta cambian sin cambiar lo que dice: "10 DE 80".
                    Stock("res.rations", 10 + (i & 1) * 0.01);
                    long start = GC.GetAllocatedBytesForCurrentThread();
                    model.Refresh(_game);
                    bytes += GC.GetAllocatedBytesForCurrentThread() - start;
                }

                Assert.AreEqual(compositions + 200, model.Compositions, where + ": recompone en cada refresco.");
                Dictionary<string, string> now = PanelTexts.Of(model, 4);
                Assert.AreEqual(before.Count, now.Count, where);
                foreach (KeyValuePair<string, string> text in before) Assert.AreSame(text.Value, now[text.Key], where + " · " + text.Key);
                CollectionAssert.AreEqual(rows, model.Rows.ToList(), where + ": las mismas filas.");
                Assert.Less(bytes, 64, where + ": sin reservas al recomponer lo que dice lo mismo: " + bytes + " B en 200 recomposiciones.");
            }

            Stock("res.parts", 500);
            Stock("res.fuel", 500);
            Stock("res.scrap", 500);
            Stock("res.rations", 10);
            HoldsStill("constituido");
            Authorize("unl.tab.front");
            Minutes(1);
            Assert.AreEqual(ExecutiveResult.Ok, Order("AMP").Result);
            Minutes(75);
            HoldsStill("con una orden en vigor y su mantenimiento");
            _game.Context.Modifiers.SetSource("test.cabinet", new[] { new StatModifier(StatKeys.ExecutiveCooldown, ModifierKind.Percent, -0.5) });
            Stock("res.rations", 500);
            Assert.AreEqual(ExecutiveResult.Ok, Order("REX").Result);
            Assert.AreEqual(ExecutiveResult.Ok, Order("REX", ExecutiveAction.Revoke).Result);
            Assert.AreEqual(ExecutiveResult.Ok, Order("FLB").Result);
            Assert.AreEqual(ExecutiveResult.Exclusive, Order("ECM").Result);
            Assert.AreEqual(ExecutiveResult.Ok, Order("FLB", ExecutiveAction.Revoke).Result);
            Minutes(Find("AMP").Until - _exo.Now + 30);
            Assert.AreEqual(ExecutiveStatus.Aftermath, _exo.StatusOf(Find("AMP")));
            Assert.GreaterOrEqual(_exo.Journal.Count, ExecutiveModel.MaxJournalRows);
            Stock("res.rations", 10);
            Assert.AreEqual(ExecutiveResult.Insufficient, _exo.CanIssue(Find("LER"), out string poor), "LER lee las raciones que faltan.");
            HoldsStill("con secuela, enfriamientos y el diario lleno");
        }
    }

    /// <summary>
    /// Comprobación del gabinete del mando al recomponer (0.0.91): dice lo mismo que un panel recién creado y que las cadenas de
    /// antes, conserva la cadena de lo que dice lo mismo, reutiliza las filas, y la línea del diario que baja de fila sigue siendo
    /// la misma cadena. De paso, cursar con el motivo compuesto responde como con la cadena.
    /// </summary>
    internal sealed class ExecutivePanelCheck
    {
        private Dictionary<string, string> _last;
        private readonly List<string> _journal = new List<string>();
        private readonly List<ExecutiveOrderRow> _rows = new List<ExecutiveOrderRow>();
        private readonly TextComposer _detail = new TextComposer(64);
        public int Checks;
        public int Kept;
        public int Changed;
        public int Shifted;
        public int Reused;
        public readonly HashSet<string> Seen;

        public ExecutivePanelCheck(HashSet<string> seen) => Seen = seen;

        public ExecutiveModel Model { get; } = new ExecutiveModel();

        /// <summary>El panel sin partida se oculta y vacía sus listas; al volver recompone todo.</summary>
        public void Hidden()
        {
            Model.Refresh(null);
            Assert.IsFalse(Model.Visible);
            Assert.AreEqual(0, Model.Rows.Count);
            Assert.AreEqual(0, Model.Journal.Count);
            Seen.Add("oculto");
            _last = null;
            _journal.Clear();
            _rows.Clear();
        }

        public void Check(GameManager game, string where)
        {
            Model.Refresh(game);
            var fresh = new ExecutiveModel();
            fresh.Refresh(game);
            Assert.AreEqual(fresh.Visible, Model.Visible, where);
            Assert.IsTrue(Model.Visible, where);
            ExecutiveState s = game.Context.Services.Get<ExecutiveState>();
            Orders(s, where);
            Dictionary<string, string> now = Texts(Model);
            PanelTexts.AreEqual(Texts(fresh), now, where + " (recién creado) ");
            AsBefore(s, where);
            PanelTexts.Kept(_last, now, where + " ", ref Kept, ref Changed);
            Lines(Model.Journal, where + " · diario");
            Rows(Model.Rows, where + " · órdenes");
            _last = now;
            Checks++;
        }

        private static Dictionary<string, string> Texts(ExecutiveModel model)
        {
            Dictionary<string, string> texts = PanelTexts.Of(model, 4);
            texts.Remove(".Feedback");
            texts.Remove("Feedback");
            return texts;
        }

        private void Lines(IReadOnlyList<string> now, string where)
        {
            for (int i = 0; i < now.Count; i++)
            {
                bool equal = false, same = false, elsewhere = false;
                for (int j = 0; j < _journal.Count; j++)
                {
                    if (_journal[j] != now[i]) continue;
                    equal = true;
                    if (!ReferenceEquals(_journal[j], now[i])) continue;
                    same = true;
                    elsewhere = j != i;
                }

                if (!equal) continue;
                Assert.IsTrue(same, where + " [" + i + "]: la línea que ya estaba conserva su cadena: " + now[i]);
                if (elsewhere)
                {
                    Shifted++;
                    Seen.Add("diario desplazado");
                }
            }

            _journal.Clear();
            for (int i = 0; i < now.Count; i++) _journal.Add(now[i]);
        }

        private void Rows(IReadOnlyList<ExecutiveOrderRow> now, string where)
        {
            for (int i = 0; i < _rows.Count && i < now.Count; i++)
            {
                Assert.AreSame(_rows[i], now[i], where + " [" + i + "]: la fila se reutiliza.");
                Reused++;
            }

            _rows.Clear();
            for (int i = 0; i < now.Count; i++) _rows.Add(now[i]);
        }

        private void Orders(ExecutiveState s, string where)
        {
            foreach (ExecutiveOrder o in s.Orders.Concat(new ExecutiveOrder[] { null }))
            {
                string detail;
                ExecutiveResult can = s.CanIssue(o, out detail);
                Assert.AreEqual(can, s.CanIssue(o, _detail.Begin().Add("· ")), where + " · cursar " + o?.Abbr);
                Assert.AreEqual("· " + detail, _detail.ToString(), where + " · cursar " + o?.Abbr);
                Seen.Add("cursar " + can);
            }
        }

        private static void Eq(string old, string now, string where) => Assert.AreEqual(old, now, where);

        private static string Ended(ExecutiveEnd e)
        {
            switch (e)
            {
                case ExecutiveEnd.Revoked: return "REVOCADA";
                case ExecutiveEnd.Lapsed: return "CADUCADA";
                default: return "CUMPLIDA";
            }
        }

        /// <summary>Las cadenas del panel antes de componerlas (0.0.90), tal cual.</summary>
        private void AsBefore(ExecutiveState s, string where)
        {
            ExecutiveModel m = Model;
            long now = Math.Max(0, s.Now);
            int active = s.ActiveCount, slots = s.Slots;
            double cool = s.CooldownFactor;
            Eq("GABINETE DEL MANDO · PLAZAS " + active + " DE " + slots + " EN USO"
               + (Math.Abs(cool - 1) > 1e-9 ? " · ENFRIAMIENTO ×" + cool.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') : string.Empty),
                m.HeaderText, where + " · cabecera");
            if (Math.Abs(cool - 1) > 1e-9) Seen.Add("enfriamiento");
            var on = new StringBuilder();
            var after = new StringBuilder();
            for (int i = 0; i < s.Orders.Count; i++)
            {
                ExecutiveOrder o = s.Orders[i];
                if (o.Active) on.Append(on.Length == 0 ? string.Empty : ", ").Append(o.Abbr).Append(" HASTA ").Append(ExecutiveState.When(o.Until));
                if (o.InAftermath) after.Append(after.Length == 0 ? string.Empty : ", ").Append(o.Abbr).Append(" HASTA ").Append(ExecutiveState.When(o.AfterUntil));
            }

            Eq((on.Length > 0 ? "EN VIGOR: " + on : "SIN ÓRDENES EN VIGOR") + (after.Length > 0 ? " · SECUELAS: " + after : string.Empty), m.ActiveText, where + " · en vigor");
            Seen.Add(on.Length > 0 ? "en vigor" : "sin órdenes en vigor");
            if (after.Length > 0) Seen.Add("secuelas");
            Eq("CURSADAS " + s.TotalIssued + " · CUMPLIDAS " + s.TotalExpired + " · REVOCADAS " + s.TotalRevoked + " · CADUCADAS " + s.TotalLapsed, m.TotalsText, where + " · totales");
            Assert.AreEqual(s.Orders.Count, m.Rows.Count, where);
            for (int i = 0; i < s.Orders.Count; i++) Row(s, s.Orders[i], m.Rows[i], now, where + " · " + s.Orders[i].Abbr);
            var journal = new List<string>();
            for (int i = 0; i < s.Journal.Count && journal.Count < ExecutiveModel.MaxJournalRows; i++)
            {
                ExecutiveEntry e = s.Journal[i];
                journal.Add(ExecutiveState.When(e.Minute) + " · " + e.Text);
            }

            CollectionAssert.AreEqual(journal, m.Journal, where + " · diario");
            if (journal.Count == ExecutiveModel.MaxJournalRows && s.Journal.Count > journal.Count) Seen.Add("diario lleno");
        }

        private void Row(ExecutiveState s, ExecutiveOrder o, ExecutiveOrderRow r, long now, string where)
        {
            ExecutiveOrderDefinition d = o.Definition;
            Assert.AreEqual(o.Id, r.Id, where);
            Assert.AreEqual(s.StatusOf(o), r.Status, where);
            Eq(ExecutiveModel.Branch(d.Branch), r.BranchText, where);
            Eq(d.Aftermath > 0 ? "SECUELA AL CESAR: " + d.AfterLegend + " DURANTE " + ExecutiveState.Span(d.Aftermath) : string.Empty, r.AfterText, where + " · secuela");
            Eq("VIGENCIA " + ExecutiveState.Span(d.Duration) + " · ENFRIAMIENTO " + ExecutiveState.Span(s.CooldownMinutes(o))
               + (d.Cost.IsEmpty ? " · SIN COSTE" : " · COSTE " + s.Describe(d.Cost)) + (d.Upkeep.IsEmpty ? string.Empty : " · MANTENIMIENTO " + s.Describe(d.Upkeep) + " POR HORA")
               + (d.Group.Length > 0 ? " · EXCLUYENTE EN SU GRUPO" : string.Empty)
               + (o.Issued > 0 ? " · CURSADA " + o.Issued + (o.Issued == 1 ? " VEZ" : " VECES") : string.Empty), r.TermsText, where + " · condiciones");
            if (o.Issued > 0) Seen.Add(o.Issued == 1 ? "cursada una vez" : "cursada varias veces");
            string reason;
            ExecutiveResult can = s.CanIssue(o, out reason);
            Assert.AreEqual(can == ExecutiveResult.Ok, r.CanIssue, where);
            Assert.AreEqual(o.Active, r.CanRevoke, where);
            Eq(r.CanIssue ? string.Empty : reason, r.Reason, where + " · motivo");
            Eq(o.Active ? "REVOCAR" : "CURSAR", r.ActionLabel, where);
            string status;
            double fill;
            switch (r.Status)
            {
                case ExecutiveStatus.Active:
                    status = "EN VIGOR HASTA " + ExecutiveState.When(o.Until) + " · QUEDAN " + ExecutiveState.Span(o.Until - now)
                             + (o.NextUpkeep >= 0 ? " · PRÓXIMO MANTENIMIENTO " + ExecutiveState.When(o.NextUpkeep) : string.Empty);
                    fill = d.Duration > 0 ? Math.Max(0, Math.Min(1, (o.Until - now) / (double)d.Duration)) : 0;
                    Seen.Add(o.NextUpkeep >= 0 ? "en vigor con mantenimiento" : "en vigor sin mantenimiento");
                    long left = o.Until - now;
                    Seen.Add(left < 60 ? "minutos" : left % 60 != 0 ? "horas y minutos" : "horas");
                    break;
                case ExecutiveStatus.Aftermath:
                case ExecutiveStatus.Cooldown:
                    status = (r.Status == ExecutiveStatus.Aftermath ? "SECUELA HASTA " + ExecutiveState.When(o.AfterUntil) + " · " : string.Empty)
                             + (o.Ended ? Ended(o.LastEnd) + " · " : string.Empty) + "DISPONIBLE " + ExecutiveState.When(o.ReadyAt);
                    long span = Math.Max(1, o.ReadyAt - o.Until);
                    fill = Math.Max(0, Math.Min(1, (now - o.Until) / (double)span));
                    Seen.Add(r.Status == ExecutiveStatus.Aftermath ? "secuela" : "enfriamiento " + Ended(o.LastEnd).ToLowerInvariant());
                    break;
                case ExecutiveStatus.Ready:
                    status = r.CanIssue ? "DISPONIBLE" : "DISPONIBLE · " + reason;
                    fill = 1;
                    Seen.Add(r.CanIssue ? "disponible" : "disponible sin poder");
                    break;
                default:
                    status = "SIN AUTORIZACIÓN DEL ALTO MANDO: " + s.UnlockName(d.Unlock);
                    fill = 0;
                    Seen.Add("sin autorización");
                    break;
            }

            Eq(status, r.StatusText, where + " · situación");
            Assert.AreEqual(fill, r.Fill, where + " · barra");
            if (s.CooldownMinutes(o) >= 2880 && s.CooldownMinutes(o) % 1440 == 0) Seen.Add("días");
        }
    }
}
