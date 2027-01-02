using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Personnel;
using Retaguardia.Logistics.Radio;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>
    /// Personal de retaguardia (0.0.56): oficios con plantilla, tope y haber en raciones; cupo de intendencia
    /// a las 0600 y tres comidas; estados de ración y rendimiento; efectos sobre las estadísticas; peticiones,
    /// bajas, reconversiones, orden de racionamiento y prioridad; retirada por hambre; pestaña PERSONAL y guardado.
    /// </summary>
    public sealed class RearPersonnelTests
    {
        /// <summary>Rendimiento por cabeza de un bisoño (experience.json, 0.0.57).</summary>
        private const double Green = 0.75;

        private GameManager _game;
        private RearPersonnelState _rear;
        private EconomyState _eco;
        private GameCatalog _catalog;
        private ModifierRegistry _mods;
        private int _tps;

        private void Create()
        {
            _game?.Dispose();
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _rear = _game.Context.Services.Get<RearPersonnelState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _mods = _game.Context.Modifiers;
            _tps = _game.Config.TicksPerSecond;
            Minutes(1);
        }

        [TearDown]
        public void TearDown()
        {
            _game?.Dispose();
            _game = null;
        }

        // ---------------------------------------------------------------- Utilidades

        private void Minutes(long minutes) => _game.Step(minutes * _tps);

        /// <summary>Avanza hasta que el último minuto procesado tenga la hora del día indicada.</summary>
        private void ToMinuteOfDay(int minuteOfDay)
        {
            for (int i = 0; i < 1442; i++)
            {
                if (_rear.Now % 1440 == minuteOfDay) return;
                Minutes(1);
            }

            Assert.Fail("No se alcanzó el minuto " + minuteOfDay + " del día.");
        }

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private double Stock => _eco.Base.Get(_rear.Rations);

        private void SetStock(double amount) => _eco.Base.SetAmount(_rear.Rations, amount);

        private TradeRoster Roster(RearTrade t) => _rear.Of(t);

        private double Effect(RearTrade trade, string stat)
        {
            var list = _mods.GetSource(Roster(trade).Source);
            for (int i = 0; i < list.Count; i++) if (list[i].Stat == stat) return list[i].Value;
            return double.NaN;
        }

        private static string Rejects(string document, Action<JsonArray> change)
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(document));
            change(doc.GetArray("entries"));
            src.Set(document, JsonWriter.Write(doc));
            var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            return ex.Message;
        }

        private static JsonObject Entry(JsonArray entries, string id)
        {
            for (int i = 0; i < entries.Count; i++) if (((JsonObject)entries[i]).GetString("id") == id) return (JsonObject)entries[i];
            throw new AssertionException("Sin entrada " + id);
        }

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void CatalogDefinesFiveTradesTheCommissaryAndTheRations()
        {
            GameCatalog c = GameCatalog.Load(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            Assert.AreEqual(5, c.Trades.Count);
            foreach (RearTrade t in Enum.GetValues(typeof(RearTrade)))
            {
                TradeDefinition d = c.TradeOf(t);
                Assert.IsNotNull(d, t.ToString());
                Assert.LessOrEqual(d.Establishment, d.Max);
                Assert.AreEqual(d.Establishment, d.Initial, "La base abre con la plantilla justa: efectos neutros.");
                Assert.IsNotEmpty(d.Effects);
                foreach (TradeEffect e in d.Effects) Assert.IsTrue(StatKeys.IsKnown(e.Stat), e.Stat);
            }

            Assert.AreEqual(1.25, c.TradeOf(RearTrade.Engineers).Rations, 1e-9, "Trabajo pesado: ración reforzada.");
            Assert.AreEqual(1.5, c.TradeOf(RearTrade.Salvage).Rations, 1e-9);
            Assert.IsNotNull(c.Commissary);
            Assert.AreEqual(40, c.Commissary.Allotment);
            Assert.AreEqual(360, c.Commissary.AllotmentMinute);
            CollectionAssert.AreEqual(new[] { 420, 780, 1200 }, c.Commissary.Meals.ToArray());
            Assert.AreEqual(0.75, c.RationOrderOf(1).Share, 1e-9);
            Assert.AreEqual(0.55, c.RationStateOf(3).Efficiency, 1e-9);
            Assert.AreEqual(0, c.RationStateFor(1.0));
            Assert.AreEqual(1, c.RationStateFor(0.75));
            Assert.AreEqual(2, c.RationStateFor(0.5));
            Assert.AreEqual(3, c.RationStateFor(0.2));

            ItemDefinition rations = c.Items[c.Items.Require(ItemKeys.Rations)];
            Assert.AreEqual(StorageClass.Provisions, rations.StorageClass);
            Assert.AreEqual(ItemCategory.Provision, rations.Category);
            Assert.IsTrue(c.Facilities.Any(f => f.Id == "fac.base.commissary"));
            UpgradeDefinition kitchen = c.Upgrades.Single(u => u.Id == "upg.rear.kitchen");
            Assert.IsTrue(kitchen.EffectsPerLevel.Any(e => e.Stat == StatKeys.RearAllotment && e.Value == 8));
        }

        [Test]
        public void ValidatorRejectsBrokenTradesAndRationing()
        {
            StringAssert.Contains("oficio repetido", Rejects("trades", e => ((JsonObject)e[1]).Set("trade", "Armorers")));
            StringAssert.Contains("no puede pasar del tope", Rejects("trades", e => Entry(e, "trd.drivers").Set("establishment", 20)));
            StringAssert.Contains("tiene que pasar por 1", Rejects("trades", e =>
            {
                JsonObject effect = (JsonObject)Entry(e, "trd.armorers").GetArray("effects")[0];
                effect.Set("atZero", 1.2);
            }));
            StringAssert.Contains("estadística desconocida", Rejects("trades", e => ((JsonObject)Entry(e, "trd.radio").GetArray("effects")[0]).Set("stat", "nada.que.ver")));
            StringAssert.Contains("falta la intendencia", Rejects("rationing", e => Entry(e, "rat.commissary").Set("kind", "State").Set("level", 9)));
            StringAssert.Contains("las comidas van en orden", Rejects("rationing", e =>
            {
                var meals = new JsonArray();
                meals.Add(780);
                meals.Add(420);
                Entry(e, "rat.commissary").Set("meals", meals);
            }));
            StringAssert.Contains("los umbrales bajan", Rejects("rationing", e => Entry(e, "rat.state.half").Set("from", 0.8)));
            StringAssert.Contains("cada orden reparte menos", Rejects("rationing", e => Entry(e, "rat.order.minimum").Set("share", 0.9)));
        }

        // ---------------------------------------------------------------- Plantilla y raciones

        [Test]
        public void TheBaseOpensWithNamedStaffAtEstablishmentAndNeutralEffects()
        {
            Create();
            Assert.IsTrue(_rear.Configured);
            Assert.AreEqual(30, _rear.Heads);
            Assert.AreEqual(34.5, _rear.DailyNeed, 1e-9, "6 + 7.5 + 8 + 4 + 9 raciones.");
            Assert.AreEqual(40, _rear.Allotment);
            foreach (TradeRoster r in _rear.Rosters)
            {
                Assert.AreEqual(r.Definition.Establishment, r.Present);
                Assert.AreEqual(0, r.Training);
                Assert.AreEqual(0, r.State);
                Assert.IsFalse(_mods.HasSource(r.Source), "Plantilla justa y ración completa: sin modificadores.");
            }

            Assert.AreEqual(1, _mods.Factor("manual.speed"), 1e-12);
            Assert.AreEqual(30, _rear.Staff.Select(m => m.Serial).Distinct().Count());
            foreach (RearStaffMember m in _rear.Staff)
            {
                Assert.IsNotEmpty(m.Given);
                Assert.IsNotEmpty(m.Surname);
                Assert.AreEqual(RearOrigin.Initial, m.Origin);
                Assert.LessOrEqual(m.Since, 0);
                Assert.Greater(m.Since, -RearPersonnelState.InitialSeniorityMinutes - 1);
            }
        }

        [Test]
        public void MealsDrawTheRationsAndTheAllotmentAndReportArriveAt0600()
        {
            Create();
            ToMinuteOfDay(779);
            double before = Stock;
            Minutes(1);
            Assert.AreEqual(before - 34.5 / 3, Stock, 1e-6, "Comida de las 1300: un tercio del consumo diario.");
            ToMinuteOfDay(359);
            before = Stock;
            int reports = _rear.Reports.Count;
            Minutes(1);
            Assert.AreEqual(before + 40, Stock, 1e-6, "Cupo del Alto Mando a las 0600.");
            ToMinuteOfDay(359);
            Minutes(1);
            Assert.Greater(_rear.Reports.Count, reports);
            RearReport r = _rear.Reports[0];
            StringAssert.StartsWith("PARTE DE PERSONAL DE RETAGUARDIA", r.Text);
            Assert.AreEqual(34.5, r.Consumed, 1e-6, "Tres comidas completas.");
            Assert.AreEqual(40, r.Received, 1e-6);
            Assert.AreEqual(0, r.Short, 1e-9);
            StringAssert.Contains("ARM 6/6", r.Text);
            StringAssert.Contains("RACIÓN COMPLETA", r.Text);
            Assert.IsNotNull(_game.Log.FindLatestContaining("PARTE DE PERSONAL DE RETAGUARDIA"));
        }

        [Test]
        public void WithoutRationsEfficiencyFallsTheEffectsBiteAndTheHighCommandWithdrawsStaff()
        {
            Create();
            _mods.SetSource("test.allotment", new[] { new StatModifier(StatKeys.RearAllotment, ModifierKind.Add, -40) });
            Assert.AreEqual(0, _rear.Allotment);
            SetStock(0);
            ToMinuteOfDay(1200);
            Assert.Greater(_rear.TotalShortMeals, 0);
            StringAssert.Contains("RACIONES", _game.Log.FindLatestContaining("FALTAN").Message);
            ToMinuteOfDay(780);
            TradeRoster arm = Roster(RearTrade.Armorers);
            Assert.AreEqual(3, arm.State, "Tres comidas sin nada: SIN RACIÓN.");
            Assert.AreEqual(0.55, arm.Efficiency, 1e-9);
            // Sin comer también cae la moral de la retaguardia (0.0.58), que multiplica el rendimiento.
            double morale = _rear.MoraleEfficiency;
            Assert.Less(morale, 1, "Días sin ración: la moral de la retaguardia ha caído.");
            Assert.AreEqual(0.6 + 0.4 * 0.55 * morale, Effect(RearTrade.Armorers, "manual.speed"), 1e-9);
            Assert.AreEqual(0.6 + 0.4 * 0.55 * morale, _mods.Factor("manual.speed"), 1e-9);
            Assert.AreEqual(1 + 0.6 * (1 - 0.55 * morale), Effect(RearTrade.Drivers, "log.breakdown"), 1e-9, "Sin comer, más averías.");
            Assert.GreaterOrEqual(arm.HungrySince, 0);

            int heads = _rear.Heads;
            Minutes(4 * 1440);
            Assert.GreaterOrEqual(_rear.TotalWithdrawn, 5, "Uno por oficio y día tras 48 h sin ración.");
            foreach (TradeRoster r in _rear.Rosters) Assert.Greater(r.TotalWithdrawn, 0, r.Definition.Name);
            Assert.AreEqual(heads - _rear.TotalWithdrawn, _rear.Heads);
            Assert.IsNotNull(_game.Log.FindLatestContaining("EL ALTO MANDO RETIRA A"));

            // Vuelve el cupo: tres comidas completas devuelven la ración y el rendimiento.
            _mods.ClearSource("test.allotment");
            SetStock(300);
            Minutes(1440);
            Assert.AreEqual(0, arm.State);
            Assert.AreEqual(1, arm.Efficiency, 1e-12);
            Assert.Less(Effect(RearTrade.Armorers, "manual.speed"), 1, "Con menos armeros que la plantilla, aún por debajo.");
        }

        [Test]
        public void APriorityTradeEatsFirstWhenRationsFallShort()
        {
            Create();
            Assert.AreEqual(RearResult.Ok, Run(new SetRationPriorityCommand(RearTrade.Engineers, true)).Result);
            Assert.AreEqual(RearResult.Unchanged, Run(new SetRationPriorityCommand(RearTrade.Engineers, true)).Result);
            ToMinuteOfDay(779);
            SetStock(7.5 / 3);
            Minutes(1);
            Assert.AreEqual(1, Roster(RearTrade.Engineers).Fraction, 1e-9, "Los ingenieros comen su ración completa.");
            Assert.AreEqual(2.0 / 3, Roster(RearTrade.Armorers).Fraction, 1e-9, "El resto se queda sin esta comida.");
            Assert.AreEqual(0, Stock, 1e-9);
            Assert.AreEqual(34.5 / 3 - 2.5, _rear.DayShort, 1e-6);
        }

        [Test]
        public void ReducedRationsSaveAQuarterAtTheCostOfOutput()
        {
            Create();
            Assert.AreEqual(RearResult.Ok, Run(new SetRationOrderCommand(1)).Result);
            Assert.AreEqual(RearResult.Invalid, Run(new SetRationOrderCommand(7)).Result);
            Assert.AreEqual(34.5 * 0.75, _rear.DailyNeed, 1e-9);
            SetStock(500);
            Minutes(1440);
            TradeRoster arm = Roster(RearTrade.Armorers);
            Assert.AreEqual(0.75, arm.Fraction, 1e-9);
            Assert.AreEqual(1, arm.State, "RACIÓN REDUCIDA.");
            Assert.AreEqual(0.92, arm.Efficiency, 1e-9);
            Assert.AreEqual(0.6 + 0.4 * 0.92, Effect(RearTrade.Armorers, "manual.speed"), 1e-9);
            Assert.AreEqual(0.5 + 0.5 * 0.92, Effect(RearTrade.Engineers, "log.works.speed"), 1e-9);
            Assert.AreEqual(0.7 + 0.3 * 0.92, Effect(RearTrade.RadioOperators, "log.radio.range"), 1e-9);
        }

        // ---------------------------------------------------------------- Órdenes de plantilla

        [Test]
        public void RequestsArriveAfterTheirDelayWithinTheDailyQuotaAndTheCap()
        {
            Create();
            RequestRearStaffCommand req = Run(new RequestRearStaffCommand(RearTrade.Drivers, 2));
            Assert.AreEqual(RearResult.Ok, req.Result);
            Assert.AreEqual(2, Roster(RearTrade.Drivers).Inbound);
            Assert.AreEqual(2, RearPersonnelActions.QuotaLeft(_rear));
            Assert.AreEqual(RearResult.NoQuota, Run(new RequestRearStaffCommand(RearTrade.Engineers, 3)).Result);
            Assert.AreEqual(RearResult.Invalid, Run(new RequestRearStaffCommand(RearTrade.Engineers, 5)).Result);
            Assert.AreEqual(RearResult.Ok, Run(new RequestRearStaffCommand(RearTrade.RadioOperators, 2)).Result);
            Assert.AreEqual(RearResult.NoQuota, Run(new RequestRearStaffCommand(RearTrade.Salvage, 1)).Result);
            Assert.IsNotNull(_game.Log.FindLatestContaining("PETICIÓN 1 AL ALTO MANDO: 2 CONDUCTORES"));

            Minutes(12 * 60 + 1);
            TradeRoster drv = Roster(RearTrade.Drivers);
            Assert.AreEqual(10, drv.Present);
            Assert.AreEqual(0, drv.Inbound);
            Assert.AreEqual(2, _rear.Staff.Count(m => m.Origin == RearOrigin.Request && m.Trade == RearTrade.Drivers));
            Assert.IsTrue(_rear.Staff.Where(m => m.Origin == RearOrigin.Request).All(m => m.Grade == 0), "Los reemplazos llegan bisoños (0.0.57).");
            Assert.AreEqual(1 + 0.06 * 2 * Green / 8, Effect(RearTrade.Drivers, "log.speed"), 1e-9);
            Assert.AreEqual(1 - 0.15 * 2 * Green / 8, Effect(RearTrade.Drivers, "log.breakdown"), 1e-9);
            Assert.AreEqual(36.5, _rear.DailyNeed, 1e-9, "Los nuevos comen desde que llegan.");

            Minutes(12 * 60);
            TradeRoster radio = Roster(RearTrade.RadioOperators);
            Assert.AreEqual(6, radio.Present);
            Assert.AreEqual(1, TransitRadio.Operators(_game.Context), "Dos bisoños sobre la plantilla rinden 1,5 operadores: no basta para otro puesto.");
            Assert.AreEqual(1 + 0.1 * 2 * Green / 4, Effect(RearTrade.RadioOperators, "log.radio.range"), 1e-9);

            ToMinuteOfDay(360);
            Assert.AreEqual(4, RearPersonnelActions.QuotaLeft(_rear), "El cupo se renueva a las 0600.");
            Assert.AreEqual(RearResult.Ok, Run(new RequestRearStaffCommand(RearTrade.RadioOperators, 2)).Result);
            Assert.AreEqual(RearResult.AtMax, Run(new RequestRearStaffCommand(RearTrade.RadioOperators, 1)).Result, "6 + 2 en camino: el tope es 8.");
            int number = _rear.Requests[0].Number;
            Assert.AreEqual(RearResult.Ok, Run(new CancelRearRequestCommand(number)).Result);
            Assert.AreEqual(RearResult.NotFound, Run(new CancelRearRequestCommand(number)).Result);
            Assert.AreEqual(0, radio.Inbound);
        }

        [Test]
        public void DischargesAndRetrainingMoveStaffWithTrainingTime()
        {
            Create();
            DischargeRearStaffCommand d = Run(new DischargeRearStaffCommand(RearTrade.Armorers));
            Assert.AreEqual(RearResult.Ok, d.Result);
            Assert.AreEqual(5, Roster(RearTrade.Armorers).Present);
            Assert.AreEqual(0.6 + 0.4 * 5 / 6, Effect(RearTrade.Armorers, "manual.speed"), 1e-9);
            Assert.AreEqual(34.5 - 1, _rear.DailyNeed, 1e-9);

            RearStaffMember moved = _rear.Staff.Where(m => m.Trade == RearTrade.Engineers).OrderByDescending(m => m.Since).ThenByDescending(m => m.Serial).First();
            RetrainRearStaffCommand r = Run(new RetrainRearStaffCommand(RearTrade.Engineers, RearTrade.RadioOperators));
            Assert.AreEqual(RearResult.Ok, r.Result);
            Assert.AreEqual(RearTrade.RadioOperators, moved.Trade, "Se reconvierte el más moderno del oficio.");
            Assert.AreEqual(RearOrigin.Retrained, moved.Origin);
            TradeRoster eng = Roster(RearTrade.Engineers), radio = Roster(RearTrade.RadioOperators);
            Assert.AreEqual(5, eng.Present);
            Assert.AreEqual(5, radio.Present);
            Assert.AreEqual(1, radio.Training);
            Assert.AreEqual(0.5 + 0.5 * 5 / 6, Effect(RearTrade.Engineers, "log.works.speed"), 1e-9);
            Assert.IsFalse(_mods.HasSource(radio.Source), "En instrucción no rinde: la radio sigue en su plantilla justa.");
            Assert.AreEqual(RearResult.SameTrade, Run(new RetrainRearStaffCommand(RearTrade.Drivers, RearTrade.Drivers)).Result);

            Minutes(72 * 60 + 1);
            Assert.AreEqual(0, radio.Training);
            double skill = moved.Grade == 0 ? Green : 1;
            Assert.AreEqual(1 + 0.1 * skill / 4, Effect(RearTrade.RadioOperators, "log.radio.range"), 1e-9);
            Assert.AreEqual(1, TransitRadio.Operators(_game.Context), "Uno sobre la plantilla no basta para otro puesto.");
            Assert.IsNotNull(_game.Log.FindLatestContaining("FIN DE LA INSTRUCCIÓN: " + moved.Name));

            while (Roster(RearTrade.Salvage).Present > 0) Assert.AreEqual(RearResult.Ok, Run(new DischargeRearStaffCommand(RearTrade.Salvage)).Result);
            Assert.AreEqual(RearResult.NoneAvailable, Run(new DischargeRearStaffCommand(RearTrade.Salvage)).Result);
            Assert.AreEqual(RearResult.NoneAvailable, Run(new RetrainRearStaffCommand(RearTrade.Salvage, RearTrade.Drivers)).Result);
            Assert.AreEqual(0.5, Effect(RearTrade.Salvage, "log.salvage.capacity"), 1e-9, "Sin equipos de salvamento, media capacidad.");
        }

        [Test]
        public void TheKitchenRaisesTheDailyAllotment()
        {
            Create();
            _mods.SetSource("upg.rear.kitchen", new[] { new StatModifier(StatKeys.RearAllotment, ModifierKind.Add, 16) });
            Assert.AreEqual(56, _rear.Allotment);
            ToMinuteOfDay(359);
            double before = Stock;
            Minutes(1);
            Assert.AreEqual(before + 56, Stock, 1e-6);
        }

        // ---------------------------------------------------------------- Presentación

        [Test]
        public void ThePersonnelTabReadsTheStateAndQueuesOrders()
        {
            Create();
            var cc = new CommandCenterModel();
            cc.Tabs.Refresh(null);
            Assert.IsTrue(cc.Tabs.Select(CommandTab.Personnel));
            ulong hash = _game.ComputeStateHash();
            cc.RefreshSlow(_game, null, null);
            Assert.AreEqual(hash, _game.ComputeStateHash(), "La pestaña solo lee.");
            PersonnelModel p = cc.Personnel;
            Assert.IsTrue(p.Visible);
            Assert.AreEqual(5, p.Trades.Count);
            Assert.AreEqual(30, p.Staff.Count);
            Assert.AreEqual(4, p.Orders.Count, "NORMAL, RACIONADA, ESTRICTA y, desde 0.0.58, RACIÓN EXTRAORDINARIA.");
            Assert.IsTrue(p.Orders[0].Active);
            StringAssert.StartsWith("30 EFECTIVOS EN LA BASE", p.Summary);
            StringAssert.StartsWith("RACIONES ", p.StockText);
            StringAssert.Contains("CUPO 40", p.BalanceText);
            StringAssert.Contains("RACIÓN COMPLETA", p.StateText);
            PersonnelTradeRow arm = p.Trades[0];
            Assert.AreEqual("ARMEROS", arm.Name);
            Assert.AreEqual("6/6 · TOPE 12", arm.Strength);
            Assert.AreEqual(0.5, arm.Mark, 1e-9);
            Assert.AreEqual(0, arm.Level);
            StringAssert.StartsWith("EFECTOS NEUTROS", arm.EffectsText);
            StringAssert.Contains("SIN NADIE: CADENCIA MANUAL −40 %", arm.RangeText);
            Assert.IsTrue(arm.CanRequest);
            Assert.AreEqual("PEDIR 1 (LLEGA EN 24 H)", arm.RequestText);

            Assert.IsNotNull(PersonnelModel.Discharge(_game, arm));
            Assert.IsNotNull(PersonnelModel.Request(_game, p.Trades[2]));
            Assert.IsNotNull(PersonnelModel.TogglePriority(_game, p.Trades[1]));
            Assert.IsNotNull(PersonnelModel.SetOrder(_game, 2));
            Minutes(1);
            cc.RefreshSlow(_game, null, null);
            Assert.AreEqual(1, p.Requests.Count);
            StringAssert.StartsWith("PETICIÓN 1 · 1 CONDUCTOR · LLEGAN", p.Requests[0].Text);
            Assert.AreEqual("5/6 · TOPE 12", p.Trades[0].Strength);
            Assert.AreEqual(1, p.Trades[0].Level);
            StringAssert.Contains("CADENCIA MANUAL", p.Trades[0].EffectsText);
            Assert.IsTrue(p.Trades[1].Priority);
            Assert.AreEqual("QUITAR PRIORIDAD", p.Trades[1].PriorityLabel);
            Assert.IsTrue(p.Orders[2].Active);
            StringAssert.StartsWith("1 EN CAMINO", p.Trades[2].Movement);
            Assert.IsTrue(p.Journal.Count >= 4);
            Assert.IsNotNull(PersonnelModel.Cancel(_game, p.Requests[0]));
            Minutes(1);
            cc.RefreshSlow(_game, null, null);
            Assert.AreEqual(0, p.Requests.Count);
        }

        // ---------------------------------------------------------------- Guardado

        [Test]
        public void SaveAndLoadKeepTheStaffTheRationsAndEvolveIdentically()
        {
            Create();
            Run(new RequestRearStaffCommand(RearTrade.Salvage, 2));
            Run(new RetrainRearStaffCommand(RearTrade.Drivers, RearTrade.Engineers));
            Run(new SetRationPriorityCommand(RearTrade.RadioOperators, true));
            Run(new SetRationOrderCommand(1));
            Minutes(1440);
            SetStock(3);
            Minutes(600);
            Assert.Greater(_rear.TotalShortMeals, 0);
            Assert.Greater(_rear.Reports.Count, 0);
            Run(new RequestRearStaffCommand(RearTrade.Armorers, 1));
            Assert.AreEqual(1, _rear.Requests.Count);

            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
            try
            {
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                RearPersonnelState copy = load.Game.Context.Services.Get<RearPersonnelState>();
                Assert.AreEqual(_rear.Heads, copy.Heads);
                CollectionAssert.AreEqual(_rear.Staff.Select(m => m.Name).ToArray(), copy.Staff.Select(m => m.Name).ToArray());
                Assert.AreEqual(1, copy.RationOrder);
                Assert.IsTrue(copy.Of(RearTrade.RadioOperators).Priority);
                Assert.AreEqual(_rear.Of(RearTrade.Engineers).Training, copy.Of(RearTrade.Engineers).Training);
                Assert.AreEqual(_rear.Reports[0].Text, copy.Reports[0].Text);
                for (int i = 0; i < _rear.Rosters.Count; i++)
                {
                    Assert.AreEqual(_rear.Rosters[i].Fraction, copy.Rosters[i].Fraction, 1e-12);
                    CollectionAssert.AreEqual(_mods.GetSource(_rear.Rosters[i].Source).Select(m => m.Value).ToArray(),
                        load.Game.Context.Modifiers.GetSource(copy.Rosters[i].Source).Select(m => m.Value).ToArray());
                }

                _game.Step(2880L * _tps);
                load.Game.Step(2880L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                Assert.AreEqual(_rear.Reports[0].Text, copy.Reports[0].Text);
            }
            finally
            {
                load.Game.Dispose();
            }
        }

        [Test]
        public void ASaveWithoutRearStaffOpensTheBaseWithItsInitialEstablishment()
        {
            Create();
            Run(new DischargeRearStaffCommand(RearTrade.Drivers));
            Assert.AreEqual(29, _rear.Heads);
            _rear.RestoreState(new JsonObject(), null);
            Assert.AreEqual(30, _rear.Heads);
            Assert.AreEqual(0, _rear.Requests.Count);
            foreach (TradeRoster r in _rear.Rosters) Assert.IsFalse(_mods.HasSource(r.Source));
            Minutes(1440);
            Assert.AreEqual(30, _rear.Heads);
        }
    }
}
