using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Morale;
using Retaguardia.Combat.Perimeter;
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
using Retaguardia.Economy.Personnel;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>
    /// Moral operativa (0.0.58): niveles con histéresis y sus efectos en el fuego y las bajas de las escuadras y en el
    /// rendimiento, los accidentes y el aprendizaje de los oficios; golpes por bajas; rancho caliente al frente;
    /// ración extraordinaria; parte diario; guardado, partidas anteriores y presentación.
    /// </summary>
    public sealed class MoraleTests
    {
        private const string Pn = "sec.north_bridge";
        private const string Hc = "sec.central_hospital";

        private GameManager _game;
        private PerimeterState _perimeter;
        private GarrisonState _garrison;
        private MoraleState _morale;
        private RearPersonnelState _rear;
        private EconomyState _eco;
        private GameCatalog _catalog;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _perimeter = _game.Context.Services.Get<PerimeterState>();
            _garrison = _game.Context.Services.Get<GarrisonState>();
            _morale = _game.Context.Services.Get<MoraleState>();
            _rear = _game.Context.Services.Get<RearPersonnelState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        // ---------------------------------------------------------------- Utilidades

        /// <summary>Frente aislado (el Alto Mando repone la munición) con el enlace del perímetro.</summary>
        private void Link(double threat = 0)
        {
            TestGames.NoUpkeep(_game);
            Threat(threat);
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            unlocks.GrantSilently(RouteNetworkState.Unlock);
            unlocks.GrantSilently(PerimeterState.Unlock);
            Until(() => _perimeter.Active && _garrison.Squads.Count > 0 && _morale.Started, 5, "Enlace del perímetro y seguimiento de la moral.");
        }

        private void Minutes(long minutes) => _game.Step(minutes * _tps);

        private void Until(Func<bool> condition, int maxMinutes, string what)
        {
            for (int i = 0; i < maxMinutes; i++)
            {
                if (condition()) return;
                Minutes(1);
            }

            Assert.IsTrue(condition(), what);
        }

        /// <summary>Avanza hasta que el último minuto procesado tenga la hora del día indicada.</summary>
        private void ToMinuteOfDay(int minuteOfDay)
        {
            Until(() => _morale.Now % 1440 == minuteOfDay, 1442, "Minuto " + minuteOfDay + " del día.");
        }

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private void Threat(double factor) => _game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, factor) });

        private void Bonus(double points) => _game.Context.Modifiers.SetSource("test.morale", new[] { new StatModifier(StatKeys.Morale, ModifierKind.Add, points) });

        private void SetStock(double amount) => _eco.Base.SetAmount(_rear.Rations, amount);

        private double Stock => _eco.Base.Get(_rear.Rations);

        private FrontSector Sector(string id) => _perimeter.Find(id);

        private LogEntry Latest(string text) => _game.Log.FindLatestContaining(text);

        private System.Collections.Generic.List<Squad> Counted() => _garrison.Squads.Where(MoraleState.Counts).ToList();

        private static string Rejects(Action<JsonArray> change)
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Morale));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.Morale, JsonWriter.Write(doc));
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
        public void CatalogHasFiveLevelsWithHysteresisAndTheValidatorGuardsTheScale()
        {
            Assert.IsTrue(_catalog.HasMorale);
            Assert.AreEqual(5, Enum.GetValues(typeof(MoraleLevel)).Length);
            Assert.AreEqual("QUEBRANTADA", _catalog.MoraleOf(MoraleLevel.Broken).Name);
            Assert.AreEqual("EXCELENTE", _catalog.MoraleOf(MoraleLevel.Excellent).Name);
            MoraleDefinition steady = _catalog.MoraleOf(MoraleLevel.Steady);
            Assert.AreEqual(1, steady.Fire, 1e-12);
            Assert.AreEqual(1, steady.Risk, 1e-12);
            Assert.AreEqual(1, steady.Efficiency, 1e-12);
            Assert.AreEqual(0.85, _catalog.MoraleOf(MoraleLevel.Broken).Fire, 1e-12);
            Assert.AreEqual(1.08, _catalog.MoraleOf(MoraleLevel.Excellent).Fire, 1e-12);
            Assert.AreEqual(60, _catalog.FrontMorale.Start, 1e-12);
            Assert.AreEqual(5, _catalog.FrontMorale.Fatigue.Count);
            Assert.AreEqual(4, _catalog.RearMorale.Ration.Count);
            Assert.AreEqual(GameCatalog.ExtraRationOrder + 1, _catalog.RearMorale.Orders.Count);
            Assert.AreEqual(780, _catalog.Mess.Minute);
            Assert.AreEqual("RACIÓN EXTRAORDINARIA", _catalog.RationOrderOf(GameCatalog.ExtraRationOrder).Name);
            Assert.AreEqual(1.25, _catalog.RationOrderOf(GameCatalog.ExtraRationOrder).Share, 1e-12);

            // Histéresis: se pierde el nivel 3 puntos por debajo de su umbral y se gana en el umbral.
            Assert.AreEqual(MoraleLevel.Steady, _catalog.MoraleLevelFor(43, MoraleLevel.Steady));
            Assert.AreEqual(MoraleLevel.Low, _catalog.MoraleLevelFor(41.9, MoraleLevel.Steady));
            Assert.AreEqual(MoraleLevel.Low, _catalog.MoraleLevelFor(44.9, MoraleLevel.Low));
            Assert.AreEqual(MoraleLevel.Steady, _catalog.MoraleLevelFor(45, MoraleLevel.Low));
            Assert.AreEqual(MoraleLevel.High, _catalog.MoraleLevelFor(68, MoraleLevel.High));
            Assert.AreEqual(MoraleLevel.Steady, _catalog.MoraleLevelFor(69.9, MoraleLevel.Steady));
            Assert.AreEqual(MoraleLevel.Broken, _catalog.MoraleLevelFor(21.9, MoraleLevel.Low));
            Assert.AreEqual(MoraleLevel.Excellent, _catalog.MoraleLevelFor(100, MoraleLevel.Broken));

            StringAssert.Contains("los umbrales suben", Rejects(e => Entry(e, "mor.high").Set("from", 40)));
            StringAssert.Contains("la moral firme no tiene efecto", Rejects(e => Entry(e, "mor.steady").Set("fire", 1.02)));
            StringAssert.Contains("el fuego no puede bajar", Rejects(e => Entry(e, "mor.excellent").Set("fire", 1.0)));
            StringAssert.Contains("puntos por nivel de fatiga", Rejects(e => Entry(e, "mor.front").Set("fatigue", new JsonArray().Add(0).Add(-5))));
            StringAssert.Contains("puntos por orden de racionamiento", Rejects(e => Entry(e, "mor.rear").Set("orders", new JsonArray().Add(0).Add(-4).Add(-10))));
            StringAssert.Contains("falta el rancho caliente", Rejects(e => Entry(e, "mor.mess").Set("kind", "Front")));
        }

        // ---------------------------------------------------------------- Niveles y efectos

        [Test]
        public void TheEnlaceStartsEverySquadSteadyAndALowMoraleCostsFireUntilItRecoversPastTheMargin()
        {
            Link();
            StringAssert.Contains("SEGUIMIENTO DE LA MORAL OPERATIVA", Latest("SEGUIMIENTO DE LA MORAL").Message);
            foreach (Squad q in Counted())
            {
                Assert.AreEqual(60, q.Morale, 1e-9, q.Callsign);
                Assert.AreEqual(MoraleLevel.Steady, q.MoraleLevel);
                Assert.AreEqual(1, q.MoraleFire, 1e-12);
            }

            Assert.AreEqual(MoraleLevel.Steady, _rear.MoraleLevel);

            // Un castigo de 40 puntos en todos los objetivos: a 3 puntos por hora las escuadras caen a BAJA.
            Bonus(-40);
            Minutes(9 * 60);
            int counted = Counted().Count;
            foreach (Squad q in Counted())
            {
                Assert.AreEqual(MoraleLevel.Low, q.MoraleLevel, q.Callsign + " " + q.Morale);
                Assert.AreEqual(0.94, q.MoraleFire, 1e-12);
                Assert.AreEqual(1.06, q.MoraleRisk, 1e-12);
                Assert.AreEqual(q.Definition.Firepower * q.Manning * q.VeteranFactor * q.FatigueFire * 0.94, q.Effective, 1e-12);
                Assert.Less(q.MoraleTarget, 42);
            }

            Assert.GreaterOrEqual(_morale.TotalDrops, counted);
            Assert.GreaterOrEqual(_morale.LowHours, counted);
            LogEntry drop = Latest(": MORAL BAJA (ANTES FIRME, ");
            Assert.IsTrue(drop.IsValid);
            Assert.AreEqual(Precedence.Priority, drop.Precedence);
            StringAssert.Contains("DOCTRINA Y MEJORAS −40", drop.Message);
            Assert.IsTrue(_morale.Changes.Count > 0);

            // La retaguardia baja a 2 puntos por hora: también BAJA a las 10 h, con sus efectos en los oficios.
            Minutes(2 * 60);
            Assert.AreEqual(MoraleLevel.Low, _rear.MoraleLevel, "Retaguardia " + _morale.RearMorale);
            Assert.AreEqual(0.93, _rear.MoraleEfficiency, 1e-12);
            Assert.AreEqual(1.2, _rear.MoraleAccidents, 1e-12);
            Assert.AreEqual(0.9, _rear.MoraleLearning, 1e-12);
            StringAssert.Contains("RENDIMIENTO DE LOS OFICIOS 93 %", Latest("MORAL DE LA RETAGUARDIA BAJA (ANTES FIRME").Message);
            foreach (TradeRoster r in _rear.Rosters) Assert.LessOrEqual(r.Effective, r.Efficiency * 0.93 * r.Present + 1e-9, r.Definition.Name);

            // Sin castigo suben a 1.5 por hora: a las 4 h siguen en BAJA (histéresis); hacen falta 45 puntos para FIRME.
            Bonus(0);
            double before = Counted().Min(q => q.Morale);
            Minutes(4 * 60);
            Squad low = Counted().OrderBy(q => q.Morale).First();
            Assert.Less(low.Morale, 45);
            Assert.Greater(low.Morale, before);
            Assert.AreEqual(MoraleLevel.Low, low.MoraleLevel, "Por debajo de 45 no recupera FIRME.");
            Minutes(10 * 60);
            foreach (Squad q in Counted())
            {
                Assert.AreEqual(MoraleLevel.Steady, q.MoraleLevel, q.Callsign + " " + q.Morale);
                Assert.AreEqual(1, q.MoraleFire, 1e-12);
            }

            Assert.IsTrue(Latest(": MORAL FIRME (ANTES BAJA, ").IsValid);
        }

        [Test]
        public void CasualtiesShockTheSquadItsComradesAndTheRear()
        {
            Link(3);
            Until(() => _garrison.TotalKilled > 0, 4 * 1440, "Algún muerto en el frente con amenaza ×3.");
            Squad hit = _garrison.Squads.First(q => q.Killed > 0);
            double shock = hit.Shock;
            Assert.Greater(shock, 0, "La escuadra con un muerto acusa el golpe.");
            Assert.LessOrEqual(shock, _catalog.FrontMorale.ShockCap + 1e-9);
            var parts = new System.Collections.Generic.List<MoraleFactor>();
            _morale.FrontTarget(hit, _morale.Now, parts);
            Assert.IsTrue(parts.Any(p => p.Name == "BAJAS" && p.Points < 0));
            if (hit.Status != SquadStatus.Withdrawing)
                Assert.IsTrue(hit.Sector.Squads.Where(q => q != hit && MoraleState.Counts(q)).All(q => q.Shock > 0) || hit.Sector.Squads.Count == 1,
                    "Las escuadras de la sección acusan la baja del compañero.");

            // Al minuto en punto la retaguardia cuenta los muertos nuevos y el golpe se desvanece con el tiempo.
            Until(() => _morale.Now % 60 == 1, 61, "Hora en punto.");
            Assert.AreEqual(_game.Context.Counters.Get(Combat.CombatCounters.Killed), _morale.SeenKilled, 1e-9);
            Assert.Greater(_morale.RearShock, 0);
            Threat(0);
            double rear = _morale.RearShock;
            Minutes(48 * 60);
            Assert.Less(_morale.RearShock, rear * 0.55, "Vida media de 48 h en la retaguardia.");
        }

        // ---------------------------------------------------------------- Rancho caliente

        [Test]
        public void TheHotMealServesTheOrderedSectorsFromTheCommissaryAndLiftsTheirSquads()
        {
            Link();
            SetStock(500);
            SetHotMealCommand on = Run(new SetHotMealCommand(Pn, true));
            Assert.AreEqual(MoraleResult.Ok, on.Result);
            Assert.AreEqual(MoraleResult.Unchanged, Run(new SetHotMealCommand(Pn, true)).Result);
            Assert.AreEqual(MoraleResult.Invalid, Run(new SetHotMealCommand("sec.none", true)).Result);
            StringAssert.Contains("RANCHO CALIENTE AL FRENTE ORDENADO PARA PN (", Latest("RANCHO CALIENTE AL FRENTE ORDENADO").Message);
            SectorMess pn = _morale.FindMess(Pn);
            Assert.AreSame(pn, _morale.FindMess("PN"));
            Assert.IsTrue(pn.Ordered);
            Assert.AreEqual(1, _morale.MessOrdered);
            int men = _morale.MessMen(Sector(Pn));
            Assert.Greater(men, 0);
            Assert.AreEqual(men * 0.25, _morale.MessDaily, 1e-9);

            ToMinuteOfDay(780);
            Assert.AreEqual(780, pn.LastServed % 1440);
            Assert.AreEqual(men, pn.LastMen);
            Assert.AreEqual(1, pn.LastShare, 1e-12);
            Assert.AreEqual(men * 0.25, pn.LastRations, 1e-9);
            Assert.AreEqual(men * 0.25, _rear.TotalField, 1e-9, "Las marmitas salen de la cámara de víveres.");
            Assert.AreEqual(1, _morale.TotalMeals);
            StringAssert.Contains("RACIONES EN MARMITAS PARA PN (" + men + " HOMBRES)", Latest("RANCHO CALIENTE AL FRENTE: ").Message);
            foreach (Squad q in Sector(Pn).Squads.Where(q => q.InSector))
            {
                Assert.AreEqual(pn.LastServed + 1440, q.MealUntil);
                var parts = new System.Collections.Generic.List<MoraleFactor>();
                _morale.FrontTarget(q, _morale.Now, parts);
                Assert.IsTrue(parts.Any(p => p.Name == "RANCHO CALIENTE" && Math.Abs(p.Points - 12) < 1e-9), q.Callsign);
            }

            Assert.IsTrue(Sector(Hc).Squads.All(q => q.MealUntil < 0), "HC no tiene rancho ordenado.");
            Minutes(6 * 60);
            Assert.IsTrue(Sector(Pn).Squads.Where(q => q.InSector).All(q => q.Morale > 61), "PN sube hacia su objetivo con el rancho.");

            // Cámara vacía a la hora del rancho (el cupo de las 0600 ya ha entrado): sin servir y con parte prioritario.
            Minutes(1);
            ToMinuteOfDay(779);
            SetStock(0);
            Minutes(1);
            Assert.AreEqual(0, pn.LastShare, 1e-12);
            LogEntry empty = Latest("RANCHO CALIENTE AL FRENTE SIN SERVIR");
            Assert.IsTrue(empty.IsValid);
            Assert.AreEqual(Precedence.Priority, empty.Precedence);

            // Todos y suspensión.
            Assert.AreEqual(MoraleResult.Ok, Run(new SetHotMealCommand(null, true)).Result);
            Assert.AreEqual(_morale.Mess.Count(m => !m.Front.Fallen), _morale.MessOrdered);
            Assert.AreEqual(MoraleResult.Ok, Run(new SetHotMealCommand(null, false)).Result);
            Assert.AreEqual(0, _morale.MessOrdered);
            StringAssert.Contains("SUSPENDIDO PARA PN", Latest("RANCHO CALIENTE AL FRENTE SUSPENDIDO").Message);
        }

        [Test]
        public void TheExtraRationLiftsTheRearAtACostOfAQuarterMoreRations()
        {
            Minutes(2);
            double normal = _rear.DailyNeed;
            Assert.AreEqual(RearResult.Ok, Run(new SetRationOrderCommand(GameCatalog.ExtraRationOrder)).Result);
            Assert.AreEqual(GameCatalog.ExtraRationOrder, _rear.RationOrder);
            Assert.AreEqual(normal * 1.25, _rear.DailyNeed, 1e-9);
            var parts = new System.Collections.Generic.List<MoraleFactor>();
            double target = _morale.RearTargetNow(parts);
            Assert.IsTrue(parts.Any(p => p.Name == "RACIÓN EXTRAORDINARIA" && Math.Abs(p.Points - 12) < 1e-9));
            Assert.AreEqual(72, target, 1e-9);
            SetStock(2000);
            Minutes(12 * 60);
            Assert.AreEqual(MoraleLevel.High, _rear.MoraleLevel, "Retaguardia " + _morale.RearMorale);
            Assert.AreEqual(1.04, _rear.MoraleEfficiency, 1e-12);
            Assert.AreEqual(0.85, _rear.MoraleAccidents, 1e-12);
            Assert.AreEqual(1.1, _rear.MoraleLearning, 1e-12);
            Assert.IsTrue(Latest("MORAL DE LA RETAGUARDIA ALTA (ANTES FIRME").IsValid);

            // La orden estricta la hunde.
            Assert.AreEqual(RearResult.Ok, Run(new SetRationOrderCommand(2)).Result);
            parts.Clear();
            _morale.RearTargetNow(parts);
            Assert.IsTrue(parts.Any(p => p.Points == -10));
        }

        [Test]
        public void TheDailyReportCountsLevelsSectorsAndTheMessRations()
        {
            Link();
            SetStock(500);
            Run(new SetHotMealCommand(Hc, true));
            ToMinuteOfDay(780);
            ToMinuteOfDay(MoraleSystem.ReportMinute);
            Assert.AreEqual(1, _morale.Reports.Count);
            MoraleReport r = _morale.Reports[0];
            Assert.AreEqual(_morale.Now, r.Minute);
            Assert.AreEqual(Counted().Count, r.Levels.Sum());
            Assert.AreEqual(_morale.MessCost(Sector(Hc)), r.Rations, 1e-9);
            StringAssert.StartsWith("PARTE DE MORAL D+", r.Text);
            StringAssert.Contains("RETAGUARDIA FIRME", r.Text);
            StringAssert.Contains("ESCUADRAS: 0 QBR, 0 BAJ, ", r.Text);
            StringAssert.Contains("SECTORES: PN ", r.Text);
            StringAssert.Contains("RANCHO CALIENTE EN HC", r.Text);
            Assert.AreEqual(0, _morale.DayRations, 1e-12, "El parte cierra el día del rancho.");
        }

        // ---------------------------------------------------------------- Guardado

        [Test]
        public void SaveAndLoadKeepTheMoraleAndEvolveIdentically()
        {
            Link(1);
            SetStock(800);
            Run(new SetHotMealCommand(Pn, true));
            Run(new SetRationOrderCommand(GameCatalog.ExtraRationOrder));
            Bonus(-15);
            Minutes(20 * 60);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                TestGames.NoUpkeep(load.Game);
                load.Game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, 1) });
                load.Game.Context.Modifiers.SetSource("test.morale", new[] { new StatModifier(StatKeys.Morale, ModifierKind.Add, -15) });
                MoraleState copy = load.Game.Context.Services.Get<MoraleState>();
                GarrisonState garrison = load.Game.Context.Services.Get<GarrisonState>();
                RearPersonnelState rear = load.Game.Context.Services.Get<RearPersonnelState>();
                Assert.IsTrue(copy.Started);
                Assert.AreEqual(_morale.RearMorale, copy.RearMorale, 1e-12);
                Assert.AreEqual(_morale.RearLevel, copy.RearLevel);
                Assert.AreEqual(_rear.MoraleLevel, rear.MoraleLevel);
                Assert.AreEqual(_morale.TotalMeals, copy.TotalMeals);
                Assert.IsTrue(copy.FindMess(Pn).Ordered);
                Assert.AreEqual(_morale.FindMess(Pn).LastServed, copy.FindMess(Pn).LastServed);
                Assert.AreEqual(_morale.Changes.Count, copy.Changes.Count);
                foreach (Squad q in _garrison.Squads)
                {
                    Squad c = garrison.Find(q.Id);
                    Assert.AreEqual(q.Morale, c.Morale, 1e-12);
                    Assert.AreEqual(q.MoraleLevel, c.MoraleLevel);
                    Assert.AreEqual(q.MoraleFire, c.MoraleFire, 1e-12);
                    Assert.AreEqual(q.Shock, c.Shock, 1e-12);
                    Assert.AreEqual(q.MealUntil, c.MealUntil);
                    Assert.AreEqual(q.Effective, c.Effective, 1e-12);
                }

                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(30 * 60);
                load.Game.Step(30L * 60 * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                Assert.AreEqual(_morale.TotalChanges, copy.TotalChanges);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void ASaveFromBeforeMoraleStartsEverySquadSteadyWithoutPastNews()
        {
            Link(2);
            Minutes(1440);
            JsonObject g = _garrison.CaptureState();
            JsonArray squads = g.GetArray("squads");
            for (int i = 0; i < squads.Count; i++)
            {
                JsonObject o = (JsonObject)squads[i];
                foreach (string key in new[] { "mor", "ml", "mt", "shk", "lift", "meal", "ms" }) o.Remove(key);
            }

            _garrison.RestoreState(g, null);
            _morale.RestoreState(new JsonObject(), null);
            JsonObject rs = _rear.CaptureState();
            rs.Remove("mor");
            _rear.RestoreState(rs, null);
            foreach (Squad q in _garrison.Squads)
            {
                Assert.AreEqual(Squad.DefaultMorale, q.Morale, 1e-12);
                Assert.AreEqual(MoraleLevel.Steady, q.MoraleLevel);
                Assert.AreEqual(1, q.MoraleFire, 1e-12);
                Assert.AreEqual(0, q.Shock, 1e-12);
            }

            Assert.IsFalse(_morale.Started);
            Assert.AreEqual(MoraleLevel.Steady, _rear.MoraleLevel);
            Assert.AreEqual(0, _morale.MessOrdered);
            Minutes(1);
            Assert.IsTrue(_morale.Started);
            Assert.AreEqual(_game.Context.Counters.Get(Combat.CombatCounters.Killed), _morale.SeenKilled, 1e-9, "Las bajas anteriores no se cuentan como noticia nueva.");
            Assert.AreEqual(0, _morale.RearShock, 1e-12);
        }

        // ---------------------------------------------------------------- Presentación

        // ---------------------------------------------------------------- 0.0.92: el factor de fatiga, compuesto una vez

        private static void SetFatigue(Squad q, FatigueLevel level) => typeof(Squad).GetProperty("FatigueLevel").SetValue(q, level);

        /// <summary>
        /// El factor de fatiga de cada nivel (0.0.92) dice lo mismo que la concatenación de siempre y es la misma cadena en
        /// cada llamada; fuera de los niveles, lo mismo compuesto cada vez. El objetivo de cada escuadra con sus partes, en
        /// cada nivel de fatiga, da el mismo número que sin partes y nombra la fatiga igual que antes, con su valor del
        /// catálogo, y con la misma cadena en todas las escuadras del mismo nivel.
        /// </summary>
        [Test]
        public void TheFatigueFactorOfEachLevelIsComposedOnceAndSaysWhatItSaid()
        {
            for (int i = 0; i <= (int)FatigueLevel.Spent; i++)
            {
                var level = (FatigueLevel)i;
                string term = _morale.FatigueTerm(level);
                Assert.AreEqual("FATIGA " + _morale.FatigueName(level), term, level.ToString());
                Assert.AreSame(term, _morale.FatigueTerm(level), level + ": la misma cadena en cada llamada.");
            }

            foreach (FatigueLevel odd in new[] { (FatigueLevel)5, (FatigueLevel)200 })
                Assert.AreEqual("FATIGA " + _morale.FatigueName(odd), _morale.FatigueTerm(odd), ((int)odd).ToString());

            Link();
            Minutes(30);
            List<Squad> squads = Counted();
            Assert.Greater(squads.Count, 2);
            IReadOnlyList<double> values = _catalog.FrontMorale.Fatigue;
            var parts = new List<MoraleFactor>();
            int named = 0, silent = 0;
            try
            {
                for (int i = 0; i <= (int)FatigueLevel.Spent; i++)
                {
                    var level = (FatigueLevel)i;
                    string term = null;
                    foreach (Squad q in squads)
                    {
                        SetFatigue(q, level);
                        parts.Clear();
                        double target = _morale.FrontTarget(q, _morale.Now, parts);
                        Assert.AreEqual(_morale.FrontTarget(q, _morale.Now), target, 1e-12, q.Callsign);
                        MoraleFactor[] fatigue = parts.Where(p => p.Name.StartsWith("FATIGA ", StringComparison.Ordinal)).ToArray();
                        if (values[i] == 0)
                        {
                            Assert.AreEqual(0, fatigue.Length, q.Callsign + " " + level);
                            silent++;
                            continue;
                        }

                        Assert.AreEqual(1, fatigue.Length, q.Callsign + " " + level);
                        Assert.AreEqual("FATIGA " + _morale.FatigueName(level), fatigue[0].Name);
                        Assert.AreEqual(values[i], fatigue[0].Points);
                        if (term != null) Assert.AreSame(term, fatigue[0].Name, "La misma cadena en cada escuadra del nivel.");
                        term = fatigue[0].Name;
                        named++;
                    }
                }
            }
            finally
            {
                foreach (Squad q in squads) SetFatigue(q, FatigueLevel.Fit);
            }

            Assert.Greater(named, 4 * squads.Count - 1);
            Assert.AreEqual(squads.Count, silent, "El nivel sin efecto en la moral no nombra la fatiga.");
        }

        /// <summary>
        /// La moral (0.0.92) recompone 200 veces seguidas sin asignar memoria cuando lo que dice no cambia, con escuadras en
        /// cada nivel de fatiga, y conserva sus cadenas: las filas de escuadras y la más baja de cada sector nombran la fatiga.
        /// </summary>
        [Test]
        public void TheMoralePanelRecomposesWithoutAllocatingWithFatiguedSquads()
        {
            Link();
            SetStock(500);
            Run(new SetHotMealCommand(Pn, true));
            Minutes(60);
            List<Squad> squads = Counted();
            for (int i = 0; i < squads.Count; i++) SetFatigue(squads[i], (FatigueLevel)(i % ((int)FatigueLevel.Spent + 1)));
            var model = new MoraleModel();
            object gate = typeof(MoraleModel).GetField("_gate", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(model);
            var reset = (Action)Delegate.CreateDelegate(typeof(Action), gate, gate.GetType().GetMethod("Reset"));
            model.Refresh(_game);
            reset();
            model.Refresh(_game);
            Dictionary<string, string> before = PanelTexts.Of(model, 6);
            Assert.IsTrue(model.Squads.Any(r => r.Factors.Contains("FATIGA ")), "Las escuadras nombran su fatiga.");
            Assert.IsTrue(model.Sectors.Any(r => r.Lowest.Contains("FATIGA ")), "La más baja de un sector nombra su fatiga.");
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
            {
                reset();
                model.Refresh(_game);
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Dictionary<string, string> now = PanelTexts.Of(model, 6);
            Assert.AreEqual(before.Count, now.Count);
            foreach (KeyValuePair<string, string> kv in before) Assert.AreSame(kv.Value, now[kv.Key], kv.Key);
            Assert.Less(bytes, 64, bytes + " B en 200 recomposiciones.");
        }

        [Test]
        public void PersonnelTabKeepsWhatItComposedUntilTheRationsOrAnOrderChangeIt()
        {
            Link();
            Minutes(60);
            SetStock(500);
            var personnel = new PersonnelModel();
            MoraleModel m = personnel.Morale;
            Assert.AreEqual("False:0:0:0", m.Shape(), "Forma pedida antes del primer refresco.");
            StringAssert.StartsWith("False:", personnel.Shape());
            personnel.Refresh(_game);
            Assert.AreEqual("True:" + m.Sectors.Count + ":" + m.Squads.Count + ":" + m.Changes.Count, m.Shape(), "Al recomponer, la forma se rehace.");
            StringAssert.StartsWith("True:", personnel.Shape());
            StringAssert.EndsWith(":" + m.Shape(), personnel.Shape());
            string stock = personnel.StockText, rear = m.RearText, mess = m.MessText, shape = personnel.Shape(), moraleShape = m.Shape();
            StringAssert.StartsWith("RACIONES 500", stock);

            // Sin ciclo ni orden de por medio: los mismos textos y la misma forma, sin recomponer.
            personnel.Refresh(_game);
            Assert.AreSame(stock, personnel.StockText);
            Assert.AreSame(rear, m.RearText);
            Assert.AreSame(mess, m.MessText);
            Assert.AreSame(moraleShape, m.Shape());
            Assert.AreSame(shape, personnel.Shape());

            // Las raciones de Base Central cambian entre minutos: las dos partes de la pestaña las siguen.
            SetStock(250);
            personnel.Refresh(_game);
            StringAssert.StartsWith("RACIONES 250", personnel.StockText);
            StringAssert.EndsWith(" · EXISTENCIAS 250", m.MessText);

            // Una orden ejecutada en un ciclo entre minutos: el rancho caliente de un sector.
            Assert.AreNotEqual(0, (_game.CurrentTick + 1) % _tps, "El ciclo de la orden no es de minuto.");
            Assert.IsFalse(m.Sectors.Single(r => r.Id == Hc).MessOrdered);
            SetHotMealCommand order = MoraleModel.ToggleMess(_game, m.Sectors.Single(r => r.Id == Hc));
            _game.Step(1);
            Assert.AreEqual(MoraleResult.Ok, order.Result);
            personnel.Refresh(_game);
            Assert.IsTrue(m.Sectors.Single(r => r.Id == Hc).MessOrdered);
        }

        [Test]
        public void PersonnelMoraleAndTheFrontKeepWhatTheyComposedWhenOnlyAnItemTheyDoNotReadChanges()
        {
            Link();
            SetStock(500);
            Minutes(60);
            var personnel = new PersonnelModel();
            var front = new PerimeterModel();
            personnel.Refresh(_game);
            front.Refresh(_game);
            front.Refresh(_game); // el primero elige el sector del detalle, que entra en la firma
            string stock = personnel.StockText, rear = personnel.Morale.RearText, status = front.StatusText;
            int composed = front.Compositions;

            // Los grupos electrógenos queman gasóleo en cada ciclo: el personal y la moral no lo leen, y el frente
            // solo comprueba si alcanza para sus costes. Mientras alcance, ninguno recompone.
            ItemId fuel = _eco.Catalog.Require(ItemKeys.Fuel);
            _eco.Base.Add(fuel, 5);
            _game.Context.Counters.Add("ind.power.fuel.burned", 1);
            personnel.Refresh(_game);
            front.Refresh(_game);
            Assert.AreSame(stock, personnel.StockText, "Lo que no se leyó al componer no cuenta.");
            Assert.AreSame(rear, personnel.Morale.RearText);
            Assert.AreSame(status, front.StatusText, "El frente solo comprueba si alcanza el gasóleo, y sigue alcanzando.");
            Assert.AreEqual(composed, front.Compositions, "Ni recompone.");
            _eco.Base.Add(_eco.Catalog.Require(ItemKeys.Brass), 5);
            front.Refresh(_game);
            Assert.AreSame(status, front.StatusText, "El frente no lee el latón.");
            Assert.AreEqual(composed, front.Compositions);

            // Cuando deja de alcanzar, sí (y la línea de estado, que dice lo mismo, conserva su cadena: 0.0.92).
            _eco.Base.Remove(fuel, _eco.Base.Get(fuel) - 10);
            front.Refresh(_game);
            Assert.AreEqual(composed + 1, front.Compositions, "Una comprobación del gasóleo cambia de resultado.");
            Assert.AreSame(status, front.StatusText, "La línea de estado no habla del gasóleo.");
            Assert.IsTrue(front.Positions.Any(r => r.OrderBlock == "FALTA EN BASE CENTRAL: 10 COMBUSTIBLE"), "Ahora muestra lo que falta.");

            // Lo que falta se lee por su cantidad: cada litro cuenta.
            _eco.Base.Add(fuel, 1);
            front.Refresh(_game);
            Assert.AreEqual(composed + 2, front.Compositions);
            Assert.IsTrue(front.Positions.Any(r => r.OrderBlock == "FALTA EN BASE CENTRAL: 9 COMBUSTIBLE"));

            // Las raciones sí: el personal y la moral las siguen.
            SetStock(400);
            personnel.Refresh(_game);
            Assert.AreNotEqual(stock, personnel.StockText);
            StringAssert.Contains("400", personnel.StockText);
        }

        [Test]
        public void PersonnelTabShowsTheMoralePanelAndTheMonitorCardsCarryTheSectorMorale()
        {
            Link();
            SetStock(500);
            Run(new SetHotMealCommand(Pn, true));
            Bonus(-30);
            Minutes(8 * 60);
            var personnel = new PersonnelModel();
            personnel.Refresh(_game);
            Assert.AreEqual(GameCatalog.ExtraRationOrder + 1, personnel.Orders.Count);
            Assert.AreEqual("RACIÓN EXTRAORDINARIA", personnel.Orders[GameCatalog.ExtraRationOrder].Name);
            MoraleModel m = personnel.Morale;
            Assert.IsTrue(m.Visible);
            StringAssert.StartsWith("MORAL DE LA RETAGUARDIA: ", m.RearText);
            StringAssert.Contains("OBJETIVO ", m.RearText);
            StringAssert.Contains("DOCTRINA Y MEJORAS −30", m.RearFactors);
            StringAssert.StartsWith("OFICIOS: RENDIMIENTO ", m.RearEffects);
            StringAssert.StartsWith("RACIÓN EXTRAORDINARIA: +12 DE MORAL", m.ExtraText);
            StringAssert.StartsWith("MORAL DE LAS ESCUADRAS: MEDIA ", m.FrontText);
            Assert.AreEqual(Counted().Count, m.Levels.Sum());
            Assert.Greater(m.Levels[(int)MoraleLevel.Low], 0);
            Assert.AreEqual((int)MoraleLevel.Low, m.FrontLevel);
            StringAssert.Contains("1 SECTOR · ", m.MessText);
            Assert.AreEqual(_perimeter.Sectors.Count, m.Sectors.Count);
            MoraleSectorRow pn = m.Sectors.Single(r => r.Id == Pn);
            Assert.IsTrue(pn.MessOrdered);
            Assert.AreEqual("RANCHO CALIENTE: SÍ", pn.MessLabel);
            StringAssert.StartsWith("PN · MEDIA ", pn.Text);
            StringAssert.StartsWith("MÁS BAJA ", pn.Lowest);
            StringAssert.Contains("HOMBRES · ", pn.MessText);
            Assert.IsTrue(m.CanOrderAll);
            Assert.IsTrue(m.CanStopAll);
            Assert.AreEqual(Math.Min(MoraleModel.MaxSquadRows, Counted().Count), m.Squads.Count);
            Assert.LessOrEqual(m.Squads[0].Fill, m.Squads[m.Squads.Count - 1].Fill, "De la más baja a la más alta.");
            StringAssert.Contains(" → ", m.Squads[0].Text);
            Assert.Greater(m.Changes.Count, 0);
            StringAssert.StartsWith("CAMBIOS DE NIVEL ", m.Totals);

            MoraleSectorRow hc = m.Sectors.Single(r => r.Id == Hc);
            SetHotMealCommand toggle = MoraleModel.ToggleMess(_game, hc);
            _game.Step(1);
            Assert.AreEqual(MoraleResult.Ok, toggle.Result);
            Assert.IsTrue(_morale.FindMess(Hc).Ordered);
            SetHotMealCommand stop = MoraleModel.SetAll(_game, false);
            _game.Step(1);
            Assert.AreEqual(MoraleResult.Ok, stop.Result);
            Assert.AreEqual(0, _morale.MessOrdered);

            var front = new PerimeterModel();
            front.Refresh(_game);
            MonitorCard card = front.Monitor.Cards.First(c => c.Id == Pn);
            StringAssert.StartsWith("MORAL MEDIA ", card.MoraleText);
            StringAssert.Contains(" · MÁS BAJA ", card.MoraleText);
            Assert.IsTrue(card.Squads.Any(c => c.Detail.Contains(" · MORAL BAJA ")));
        }
    }
}
