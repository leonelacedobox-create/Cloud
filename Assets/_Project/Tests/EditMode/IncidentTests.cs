using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Personnel;
using Retaguardia.Presentation;
using Retaguardia.Progression.Incidents;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>
    /// Incidentes tácticos aleatorios (0.0.66): catálogo y validador; suspensión por configuración; cadencia del Centro de
    /// Operaciones Tácticas (calma, separación, tope de abiertos, enfriamiento por clase, autorizaciones); orden del mando
    /// con coste y riesgo; denegación sin coste cubierto; plazo con aviso y opción sin orden; pérdidas de existencias,
    /// material recuperado, hombres a enfermería y efectos temporales que caducan; guardado y partidas anteriores; panel de
    /// la pestaña MANDO.
    /// </summary>
    public sealed class IncidentTests
    {
        private GameManager _game;
        private IncidentState _inc;
        private UnlockState _unlocks;
        private EconomyState _economy;
        private RearPersonnelState _rear;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            Bind(GameComposition.CreateGame(TestGames.Config()));
            _game.Start();
            Minutes(1);
        }

        [TearDown]
        public void TearDown() => _game?.Dispose();

        private void Bind(GameManager game)
        {
            _game?.Dispose();
            _game = game;
            _inc = game.Context.Services.Get<IncidentState>();
            _unlocks = game.Context.Services.Get<UnlockState>();
            _economy = game.Context.Services.Get<EconomyState>();
            _rear = game.Context.Services.Get<RearPersonnelState>();
            _tps = game.Config.TicksPerSecond;
            TestGames.NoUpkeep(game);
        }

        // ---------------------------------------------------------------- Utilidades

        private void Minutes(long minutes) => _game.Step(minutes * _tps);

        private OpenIncident Raise(string id)
        {
            var c = new RaiseIncidentCommand(id);
            _game.Enqueue(c);
            _game.Step(1);
            Assert.AreEqual(IncidentResult.Ok, c.Result, id);
            return c.Opened;
        }

        private ResolveIncidentCommand Choose(OpenIncident inc, int option)
        {
            var c = new ResolveIncidentCommand(inc.Serial, option);
            _game.Enqueue(c);
            _game.Step(1);
            return c;
        }

        private void Stock(string item, double amount) => _economy.Base.SetAmount(_economy.Catalog.Require(item), amount);

        private double Held(string item) => _economy.Base.Get(_economy.Catalog.Require(item));

        private double Factor(string stat) => _game.Context.Modifiers.Factor(stat);

        private double Added(string stat) => _game.Context.Modifiers.Apply(stat, 0);

        private int InjuredNow() => _rear.Staff.Count(m => m.Injured(_inc.Now));

        private int OnDutyNow() => _rear.Staff.Count(m => m.OnDuty(_inc.Now));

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

        private static InMemoryCatalogSource Source(Action<JsonArray> change)
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Incidents));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.Incidents, JsonWriter.Write(doc));
            return src;
        }

        private static string Rejects(Action<JsonArray> change)
        {
            var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(Source(change)));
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

        private static JsonObject Option(JsonArray entries, string id, int option) => Entry(entries, id).GetArray("options")[option].AsObject();

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void TheCatalogDefinesTheBoardAndElevenIncidentsWithFreeDefaults()
        {
            GameCatalog c = _game.Context.Services.Get<GameCatalog>();
            Assert.IsTrue(c.HasIncidents);
            Assert.AreEqual(12, c.IncidentBoard.Quiet);
            Assert.AreEqual(14, c.IncidentBoard.Mean, 1e-9);
            Assert.AreEqual(6, c.IncidentBoard.Gap);
            Assert.AreEqual(2, c.IncidentBoard.MaxOpen);
            CollectionAssert.AreEqual(new[] { "CIV", "CNI", "SUB", "LOT", "PTE", "DEP", "ENL", "MOV", "BRE", "FIE", "VIV" }, c.IncidentKinds.Select(d => d.Abbr).ToArray());
            foreach (IncidentDefinition d in c.IncidentKinds)
            {
                Assert.IsTrue(d.Options.Count >= 2 && d.Options.Count <= 3, d.Id);
                Assert.IsTrue(d.Options[d.Default].Cost.IsEmpty, d.Id + ": la opción sin orden no tiene coste.");
                Assert.IsNotEmpty(d.Report, d.Id);
                Assert.Greater(d.Deadline, 0, d.Id);
                foreach (IncidentOption o in d.Options)
                {
                    Assert.AreEqual(o.Chance < 1, o.Failure != null, d.Id + " " + o.Label);
                    Assert.IsNotEmpty(o.Success.Text, d.Id + " " + o.Label);
                }
            }

            Assert.IsTrue(c.IncidentKinds.Any(d => d.Options.Any(o => o.Risky)), "Hay opciones con riesgo.");
            Assert.IsTrue(c.IncidentKinds.Any(d => d.Options.Any(o => o.Success.Injured > 0 || (o.Failure != null && o.Failure.Injured > 0))), "Hay incidentes con bajas.");
        }

        [Test]
        public void TheValidatorRejectsABrokenBoard()
        {
            StringAssert.Contains("abreviatura repetida", Rejects(e => Entry(e, "inc.bridge").Set("abbr", "SUB")));
            StringAssert.Contains("la opción sin orden del mando no puede tener coste", Rejects(e => Entry(e, "inc.refugees").Set("default", 0)));
            StringAssert.Contains("el fracaso necesita probabilidad de éxito menor que 1", Rejects(e => Option(e, "inc.fuelfire", 0).Set("chance", 1)));
            StringAssert.Contains("los efectos necesitan horas de duración", Rejects(e => Option(e, "inc.substation", 1).GetObject("success").Set("hours", 0)));
            StringAssert.Contains("autorización desconocida", Rejects(e => Entry(e, "inc.breach").Set("unlock", "unl.nada")));
            StringAssert.Contains("los incidentes abiertos a la vez van de 1 a", Rejects(e => Entry(e, "inc.board").Set("maxOpen", 9)));
            StringAssert.Contains("los hombres a enfermería necesitan horas", Rejects(e => Option(e, "inc.fever", 1).GetObject("success").Set("injuredHours", 0)));
        }

        // ---------------------------------------------------------------- Cadencia

        [Test]
        public void TheConfigurationSuspendsRandomIncidentsButScriptedOnesStillOpen()
        {
            Assert.IsTrue(_inc.Suspended);
            Assert.IsTrue(_inc.Started);
            Assert.AreEqual(1, CountLog(_game, "INCIDENTES ALEATORIOS SUSPENDIDOS POR LA CONFIGURACIÓN DE LA CAMPAÑA"));
            Minutes(3 * 1440);
            Assert.AreEqual(0, _inc.TotalOpened, "Sin incidentes aleatorios en tres días.");
            OpenIncident civ = Raise("inc.refugees");
            Assert.AreEqual(1, _inc.Open.Count);
            Assert.AreEqual(civ.OpenedAt + 120, civ.Deadline);
            Assert.AreEqual(1, CountLog(_game, "INCIDENTE CIV-1 (COLUMNA DE CIVILES EN EL CONTROL NORTE)"));
            var again = new RaiseIncidentCommand("inc.refugees");
            _game.Enqueue(again);
            _game.Step(1);
            Assert.AreEqual(IncidentResult.AlreadyOpen, again.Result);
            var unknown = new RaiseIncidentCommand("inc.nada");
            _game.Enqueue(unknown);
            _game.Step(1);
            Assert.AreEqual(IncidentResult.Unknown, unknown.Result);
        }

        [Test]
        public void TheBoardOpensIncidentsAfterTheQuietWithGapsCapsCooldownsAndAuthorizations()
        {
            Bind(GameComposition.CreateGame(TestGames.WithIncidents()));
            _game.Start();
            Minutes(1);
            Assert.IsFalse(_inc.Suspended);
            Assert.AreEqual(1, CountLog(_game, "SIN INCIDENTES HASTA D+0 18:00; MEDIA DE 14 H ENTRE INCIDENTES"));
            var onsets = new List<long>();
            var byClass = new Dictionary<string, List<long>>();
            int seen = 0, maxOpen = 0;
            for (int h = 0; h < 5 * 24; h++)
            {
                Minutes(60);
                maxOpen = Math.Max(maxOpen, _inc.Open.Count);
                foreach (OpenIncident o in _inc.Open)
                {
                    Assert.IsTrue(_inc.Authorized(o.Definition), o.Code + ": solo clases autorizadas.");
                    Assert.LessOrEqual(_inc.Now, o.Deadline, o.Code + ": abierto solo hasta su plazo.");
                }

                Assert.LessOrEqual(_inc.TotalOpened - seen, 1, "Como mucho uno por hora (separación mínima).");
                if (_inc.TotalOpened > seen)
                {
                    seen = _inc.TotalOpened;
                    long at = _inc.LastOpened;
                    onsets.Add(at);
                    IncidentRecord r = _inc.Records.Single(x => x.LastOpened == at);
                    if (!byClass.ContainsKey(r.Definition.Id)) byClass[r.Definition.Id] = new List<long>();
                    byClass[r.Definition.Id].Add(at);
                }
            }

            Assert.GreaterOrEqual(_inc.TotalOpened, 3, "Varios incidentes en cinco días.");
            Assert.LessOrEqual(maxOpen, 2, "Nunca más de dos abiertos.");
            Assert.GreaterOrEqual(onsets[0], _inc.QuietUntil, "Ninguno en las 12 horas de calma.");
            for (int i = 0; i < onsets.Count; i++)
            {
                Assert.AreEqual(0, onsets[i] % 60, "Se abren a la hora en punto.");
                if (i > 0) Assert.GreaterOrEqual(onsets[i] - onsets[i - 1], 6 * 60, "Separación mínima de 6 horas.");
            }

            foreach (KeyValuePair<string, List<long>> kv in byClass)
            {
                IncidentDefinition d = _inc.RecordOf(kv.Key).Definition;
                for (int i = 1; i < kv.Value.Count; i++) Assert.GreaterOrEqual(kv.Value[i] - kv.Value[i - 1], d.Cooldown * 60L, d.Abbr + ": enfriamiento de su clase.");
            }

            Assert.AreEqual(_inc.TotalOpened, _inc.Open.Count + _inc.TotalOrdered + _inc.TotalDefaulted, "Cada incidente sigue abierto o se cerró.");
            Assert.AreEqual(0, _inc.TotalOrdered, "Sin órdenes del mando.");
            Assert.AreEqual(_inc.TotalDefaulted, CountLog(_game, "SIN ORDEN DEL MANDO AL VENCER EL PLAZO"));
        }

        // ---------------------------------------------------------------- Orden del mando

        [Test]
        public void AnOrderPaysItsCostRollsTheRiskAndAppliesTheOutcome()
        {
            Stock("res.fuel", 300);
            Stock("res.scrap", 0);
            Stock("res.parts", 0);
            Stock("res.rations", 0);
            OpenIncident dep = Raise("inc.cache");
            ResolveIncidentCommand c = Choose(dep, 0);
            Assert.AreEqual(IncidentResult.Ok, c.Result, c.Detail);
            Assert.AreEqual(0, _inc.Open.Count);
            Assert.AreEqual(1, _inc.TotalOrdered);
            Assert.AreEqual(260, Held("res.fuel"), 1.0, "Cobra los 40 L de la salida.");
            Assert.AreEqual(_inc.TotalSucceeded + _inc.TotalFailed, 1);
            if (c.Success)
            {
                Assert.AreEqual(180, Held("res.scrap"), 1e-6);
                Assert.AreEqual(8, Held("res.parts"), 1e-6);
                Assert.AreEqual(120, Held("res.rations"), 1.0);
                StringAssert.Contains("CON ÉXITO. EQUIPO DE VUELTA SIN BAJAS", _inc.Journal[0].Text);
                StringAssert.Contains("RECUPERADO PARA BASE CENTRAL: 180 KG DE CHATARRA, 8 U DE REPUESTOS", _inc.Journal[0].Text);
                Assert.IsFalse(_inc.Journal[0].Adverse);
            }
            else
            {
                Assert.AreEqual(60, Held("res.scrap"), 1e-6);
                Assert.AreEqual(2, _inc.TotalInjured);
                Assert.AreEqual(-2, Added("personnel.morale.rear"), 1e-9);
                Assert.IsTrue(_inc.Journal[0].Adverse);
            }

            var late = Choose(dep, 1);
            Assert.AreEqual(IncidentResult.Closed, late.Result, "El incidente cerrado no admite otra orden.");
        }

        [Test]
        public void AnOptionBaseCentralCannotPayIsDeniedAndTheIncidentStaysOpen()
        {
            _unlocks.GrantSilently("unl.tab.front");
            Stock("box.mortar", 1);
            Stock("res.fuel", 0);
            OpenIncident mov = Raise("inc.movement");
            ResolveIncidentCommand c = Choose(mov, 0);
            Assert.AreEqual(IncidentResult.Insufficient, c.Result);
            StringAssert.StartsWith("BASE CENTRAL NO CUBRE EL COSTE: 1 DE 2 CAJAS MORTERO 81MM", c.Detail);
            Assert.AreEqual(IncidentResult.Insufficient, Choose(mov, 1).Result);
            Assert.AreEqual(IncidentResult.BadOption, Choose(mov, 5).Result);
            Assert.AreEqual(1, _inc.Open.Count);
            Assert.AreEqual(1, Held("box.mortar"), 1e-9, "Nada se cobra.");
            Stock("box.mortar", 4);
            double threat = Factor(StatKeys.CombatThreat);
            ResolveIncidentCommand fire = Choose(mov, 0);
            Assert.AreEqual(IncidentResult.Ok, fire.Result);
            Assert.AreEqual(2, Held("box.mortar"), 1e-9);
            Assert.AreEqual(threat * 0.85, Factor(StatKeys.CombatThreat), 1e-9, "Presión −15 % durante 12 h.");
            Assert.AreEqual(1, _inc.Effects.Count);
            Assert.IsTrue(_game.Context.Modifiers.HasSource(IncidentState.SourcePrefix + mov.Serial));
        }

        [Test]
        public void WithoutAnOrderTheDeadlineAppliesTheDefaultAfterAReminderAndTheEffectsExpire()
        {
            _unlocks.GrantSilently("unl.lines.press");
            double speed = Factor(StatKeys.IndustrySpeed);
            OpenIncident sub = Raise("inc.substation");
            Assert.AreEqual(sub.OpenedAt + 90, sub.Deadline);
            Minutes(sub.Deadline - _inc.Now - IncidentState.ReminderMinutes);
            Assert.AreEqual(1, CountLog(_game, "INCIDENTE " + sub.Code + " SIN ORDEN DEL MANDO: QUEDAN 30 MIN. AL VENCER EL PLAZO: TRABAJAR CON LA ACOMETIDA DE RESERVA."));
            Assert.AreEqual(1, _inc.Open.Count);
            Minutes(sub.Deadline - _inc.Now);
            Assert.AreEqual(0, _inc.Open.Count, "Cerrado en su plazo.");
            Assert.AreEqual(1, _inc.TotalDefaulted);
            Assert.AreEqual(1, CountLog(_game, "INCIDENTE " + sub.Code + " SIN ORDEN DEL MANDO AL VENCER EL PLAZO: TRABAJAR CON LA ACOMETIDA DE RESERVA."));
            Assert.AreEqual(speed * 0.8, Factor(StatKeys.IndustrySpeed), 1e-9, "Cadencia de las líneas −20 %.");
            IncidentEffect e = _inc.Effects.Single();
            Assert.AreEqual(sub.Deadline + 12 * 60, e.Until);
            Assert.IsTrue(_inc.Journal[0].Adverse);
            Minutes(e.Until - _inc.Now - 1);
            Assert.AreEqual(speed * 0.8, Factor(StatKeys.IndustrySpeed), 1e-9, "En vigor hasta su hora.");
            Minutes(1);
            Assert.AreEqual(speed, Factor(StatKeys.IndustrySpeed), 1e-9, "Cumplida su hora, se retira.");
            Assert.AreEqual(0, _inc.Effects.Count);
            Assert.AreEqual(1, CountLog(_game, "INCIDENTE " + sub.Code + ": FIN DE LOS EFECTOS (CADENCIA DE LAS LÍNEAS −20 %)."));
        }

        [Test]
        public void LossesTakeTheirShareOfTheStockOnTheSpot()
        {
            Stock("res.fuel", 300);
            OpenIncident fue = Raise("inc.fuelfire");
            Stock("res.fuel", 300);
            ResolveIncidentCommand c = Choose(fue, 1);
            Assert.AreEqual(IncidentResult.Ok, c.Result);
            Assert.IsTrue(c.Success);
            StringAssert.Contains("PÉRDIDAS EN BASE CENTRAL: 90 L DE COMBUSTIBLE.", _inc.Journal[0].Text);
            Assert.AreEqual(210, Held("res.fuel"), 2.0);
            Assert.IsFalse(_inc.Journal[0].Adverse, "Ordenada sin riesgo.");
        }

        [Test]
        public void SickMenGoToTheInfirmaryForTheirHoursAndComeBack()
        {
            int duty = OnDutyNow();
            Assume.That(duty, Is.GreaterThanOrEqualTo(8));
            int injured = InjuredNow();
            double speed = Factor(StatKeys.IndustrySpeed);
            OpenIncident fie = Raise("inc.fever");
            ResolveIncidentCommand c = Choose(fie, 1);
            Assert.AreEqual(IncidentResult.Ok, c.Result);
            Assert.AreEqual(injured + 8, InjuredNow(), "Ocho hombres en servicio a enfermería.");
            Assert.AreEqual(8, _inc.TotalInjured);
            long at = _inc.Journal[0].Minute;
            Assert.AreEqual(8, _rear.Staff.Count(m => m.InjuredUntil == at + 48 * 60), "Alta prevista a las 48 horas.");
            Assert.AreEqual(-3, Added("personnel.morale.rear"), 1e-9);
            Assert.AreEqual(speed * 0.9, Factor(StatKeys.IndustrySpeed), 1e-9);
            StringAssert.Contains("A ENFERMERÍA: 8 HOMBRES 48 H.", _inc.Journal[0].Text);
            Minutes(48 * 60 + 2);
            Assert.AreEqual(injured, InjuredNow(), "Alta de enfermería cumplidas las 48 horas.");
        }

        [Test]
        public void ARiskyOptionThatFailsAppliesTheFailureOutcome()
        {
            GameCatalog catalog = GameCatalog.Load(Source(e => Option(e, "inc.fever", 0).Set("chance", 0.01)));
            Bind(GameComposition.CreateGame(TestGames.Config(), null, catalog));
            _game.Start();
            Minutes(1);
            Stock("res.fuel", 200);
            int injured = InjuredNow();
            OpenIncident fie = Raise("inc.fever");
            ResolveIncidentCommand c = Choose(fie, 0);
            Assert.AreEqual(IncidentResult.Ok, c.Result);
            Assert.IsFalse(c.Success, "Con un 1 % de éxito fracasa.");
            Assert.AreEqual(1, _inc.TotalFailed);
            Assert.AreEqual(injured + 6, InjuredNow());
            Assert.AreEqual(-2, Added("personnel.morale.rear"), 1e-9);
            Assert.AreEqual(175, Held("res.fuel"), 1.0, "El coste se cobra aunque fracase.");
            StringAssert.Contains("AISLAR A LOS ENFERMOS Y HERVIR EL AGUA, FRACASA. EL BROTE SE EXTIENDE ANTES DE CONTENERSE.", _inc.Journal[0].Text);
            Assert.IsTrue(_inc.Journal[0].Adverse);
            Assert.AreEqual(1, CountLog(_game, "FRACASA."));
        }

        // ---------------------------------------------------------------- Guardado

        [Test]
        public void SaveAndLoadKeepOpenIncidentsEffectsCooldownsAndTheCampaignSetting()
        {
            Bind(GameComposition.CreateGame(TestGames.WithIncidents()));
            _game.Start();
            Minutes(1);
            _unlocks.GrantSilently("unl.routes");
            OpenIncident pte = Raise("inc.bridge");
            Choose(pte, 1);
            OpenIncident civ = Raise("inc.refugees");
            Minutes(30);
            Assert.AreEqual(1, _inc.Open.Count);
            Assert.AreEqual(1, _inc.Effects.Count);
            double speed = Factor(StatKeys.LogisticsSpeed);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                TestGames.NoUpkeep(load.Game);
                IncidentState copy = load.Game.Context.Services.Get<IncidentState>();
                Assert.IsFalse(copy.Suspended, "La campaña conserva su configuración de incidentes.");
                Assert.AreEqual(civ.Serial, copy.Open.Single().Serial);
                Assert.AreEqual(civ.Deadline, copy.Open.Single().Deadline);
                Assert.AreEqual(speed, load.Game.Context.Modifiers.Factor(StatKeys.LogisticsSpeed), 1e-9, "Los efectos rigen tras la carga.");
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(3 * 1440);
                load.Game.Step((_inc.Now - copy.Now) * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Mismos plazos, sorteos y efectos tras la carga.");
                Assert.AreEqual(_inc.TotalOpened, copy.TotalOpened);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void ASaveFromBeforeTheBoardOpensWithNoIncidents()
        {
            _unlocks.GrantSilently("unl.lines.press");
            OpenIncident sub = Raise("inc.substation");
            Choose(sub, 1);
            Assert.IsTrue(_game.Context.Modifiers.HasSource(IncidentState.SourcePrefix + sub.Serial));
            _inc.RestoreState(new JsonObject(), null);
            Assert.AreEqual(0, _inc.Open.Count);
            Assert.AreEqual(0, _inc.Effects.Count);
            Assert.AreEqual(0, _inc.TotalOpened);
            Assert.IsFalse(_game.Context.Modifiers.HasSource(IncidentState.SourcePrefix + sub.Serial), "Los efectos se retiran.");
            Assert.IsTrue(_inc.Suspended, "Sin dato guardado manda la configuración.");
            Assert.IsFalse(_inc.Started);
            Minutes(1);
            Assert.IsTrue(_inc.Started);
        }

        // ---------------------------------------------------------------- Presentación

        // ---------------------------------------------------------------- 0.0.96: el centro de operaciones compuesto en un búfer

        private static void Swap<T>(object target, string property, T value) => target.GetType().GetProperty(property).SetValue(target, value);

        private void Note(long minute, string text) =>
            typeof(IncidentState).GetMethod("Note", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_inc, new object[] { minute, text, false });

        private void Expire(IncidentEffect e) =>
            typeof(IncidentState).GetMethod("Expire", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_inc, new object[] { e });

        /// <summary>
        /// El centro de operaciones (0.0.96) compone cabecera, cadencia, totales, efectos, diario y cada incidente abierto con
        /// sus opciones en un búfer: dice lo mismo que uno recién creado y que la concatenación de siempre, y lo que no cambia
        /// es la misma cadena. Los efectos que bajan o suben de fila y los asientos del diario que bajan conservan la suya.
        /// </summary>
        [Test]
        public void TheIncidentPanelComposesWhatItShowedAndKeepsTheStringsThatSayTheSame()
        {
            var seen = new HashSet<string>();
            var check = new IncidentPanelCheck(seen);
            void Look(string where) => check.Check(_game, where);
            IncidentDefinition board = _inc.Board;
            double mean = board.Mean;
            IncidentOutcome sick = _inc.Catalog.IncidentKinds.First(d => d.Id == "inc.fever").Options[0].Success;
            int sickMen = sick.Injured;
            try
            {
                check.Check(null, "sin partida");
                Look("sin incidentes");
                Minutes(1);
                Look("un minuto después");

                // La cadencia, en cada caso: sin datos, en calma (con la media entera y con decimales) y con la media.
                bool started = _inc.Started, suspended = _inc.Suspended;
                long first = _inc.FirstMinute;
                Swap(_inc, "Suspended", false);
                Swap(_inc, "Started", false);
                check.Reset();
                Look("sin datos de cadencia");
                Swap(_inc, "Started", true);
                Swap(_inc, "FirstMinute", _inc.Now);
                check.Reset();
                Look("en calma");
                foreach (double m in new[] { 7.5, 7.25, 0.04, 14.06, 100 })
                {
                    Swap(board, "Mean", m);
                    check.Reset();
                    Look("en calma con una media de " + m.ToString(CultureInfo.InvariantCulture));
                }

                Swap(_inc, "FirstMinute", -1L);
                check.Reset();
                Look("con la media de " + board.Mean.ToString(CultureInfo.InvariantCulture));
                Swap(board, "Mean", mean);
                check.Reset();
                Look("con la media del catálogo");
                Swap(_inc, "LastOpened", 95L);
                check.Reset();
                Look("con el último abierto");
                Swap(_inc, "LastOpened", 3000L);
                check.Reset();
                Look("con el último abierto otro día");
                Swap(_inc, "LastOpened", -1L);
                Swap(_inc, "FirstMinute", first);
                Swap(_inc, "Started", started);
                Swap(_inc, "Suspended", true);
                check.Reset();
                Look("suspendidos");
                Swap(_inc, "Suspended", suspended);
                check.Reset();
                Look("como estaba");

                // Incidentes abiertos, con el coste cubierto y sin cubrir.
                _unlocks.GrantSilently("unl.routes");
                _unlocks.GrantSilently("unl.tab.front");
                _unlocks.GrantSilently("unl.lines.press");
                Stock("res.fuel", 10);
                OpenIncident cache = Raise("inc.cache");
                Look("un incidente sin combustible para su coste");
                Stock("res.fuel", 50);
                Look("con el coste cubierto");
                Stock("res.parts", 0);
                Stock("res.rations", 0);
                Raise("inc.fuelfire");
                Look("dos incidentes, sin piezas");
                Swap(sick, "Injured", 1);
                Raise("inc.fever");
                Raise("inc.refugees");
                Raise("inc.shortage");
                Look("cuatro incidentes, con un solo hombre a enfermería");
                Swap(sick, "Injured", sickMen);
                check.Reset();
                Look("con los hombres del catálogo");
                Stock("res.parts", 5);
                Stock("res.rations", 100);
                Stock("box.mortar", 1);
                Raise("inc.ammolot");
                Raise("inc.movement");
                Raise("inc.substation");
                Raise("inc.bridge");
                Raise("inc.breach");
                Raise("inc.link");
                Look("once incidentes");
                Swap(_inc, "TotalOpened", 1);
                Swap(_inc, "TotalFailed", 2);
                check.Reset();
                Look("con los totales retocados");
                Swap(_inc, "TotalOpened", _inc.Open.Count);
                Swap(_inc, "TotalFailed", 0);
                check.Reset();

                // El plazo corre: el incendio entra en su última media hora, y los plazos vencen con la opción por defecto.
                for (int i = 0; i < 18; i++)
                {
                    Minutes(1);
                    Look("a los " + (i + 1) + " minutos");
                }

                Minutes(30);
                Look("vencido el incendio");
                Assert.IsFalse(_inc.Open.Any(o => o.Definition.Id == "inc.fuelfire"), "El plazo del incendio venció.");

                // Órdenes del mando con efectos en vigor; uno del medio deja de estarlo y los de debajo suben de fila.
                Assert.AreEqual(IncidentResult.Ok, Choose(_inc.Open.First(o => o.Definition.Id == "inc.movement"), 2).Result);
                Assert.AreEqual(IncidentResult.Ok, Choose(_inc.Open.First(o => o.Definition.Id == "inc.substation"), 1).Result);
                Assert.AreEqual(IncidentResult.Ok, Choose(_inc.Open.First(o => o.Definition.Id == "inc.link"), 1).Result);
                Assert.AreEqual(IncidentResult.Ok, Choose(cache, 1).Result);
                Look("con efectos en vigor");
                Assert.GreaterOrEqual(check.Panel.Effects.Count, 3);
                List<string> effects = check.Panel.Effects.ToList();
                Expire(_inc.Effects[1]);
                Look("un efecto del medio cesa");
                for (int i = 1; i < check.Panel.Effects.Count; i++) Assert.AreSame(effects[i + 1], check.Panel.Effects[i], "El efecto que sube de fila conserva su cadena.");
                Expire(_inc.Effects[0]);
                Look("cesa el primero");
                Expire(_inc.Effects[_inc.Effects.Count - 1]);
                Look("cesa el último");

                // El diario mete lo nuevo arriba: los asientos que bajan conservan su cadena.
                List<string> journal = check.Panel.Journal.ToList();
                Note(_inc.Now, "ASIENTO DE PRUEBA.");
                check.Reset();
                Look("un asiento más");
                for (int i = 1; i < check.Panel.Journal.Count; i++) Assert.AreSame(journal[i - 1], check.Panel.Journal[i], "El asiento que baja de fila conserva su cadena.");
                for (int i = 0; i < 10; i++) Note(_inc.Now + i, "ASIENTO " + i + ".");
                check.Reset();
                Look("diez asientos más");
                Note(_inc.Now, "ASIENTO 9.");
                check.Reset();
                Look("un asiento que repite el de encima");

                // Horas después: vencen los plazos que quedan y cesan los efectos.
                for (int h = 0; h < 6; h++)
                {
                    Minutes(60);
                    Look("a las " + (h + 1) + " horas");
                }

                Minutes(36 * 60);
                Look("día y medio después");

                // El mismo panel con otra partida, de diario más corto, y de vuelta.
                Assert.AreEqual(IncidentModel.MaxJournalRows, check.Panel.Journal.Count);
                using (GameManager other = GameComposition.CreateGame(TestGames.Config()))
                {
                    other.Start();
                    TestGames.NoUpkeep(other);
                    other.Step(other.Config.TicksPerSecond * 60L);
                    IncidentState them = other.Context.Services.Get<IncidentState>();
                    MethodInfo note = typeof(IncidentState).GetMethod("Note", BindingFlags.Instance | BindingFlags.NonPublic);
                    while (them.Journal.Count < 2) note.Invoke(them, new object[] { them.Now, "ASIENTO DE LA OTRA PARTIDA.", false });
                    check.Check(other, "otra partida");
                    Assert.Less(check.Panel.Journal.Count, IncidentModel.MaxJournalRows);
                }

                Look("de vuelta");
            }
            finally
            {
                Swap(board, "Mean", mean);
                Swap(sick, "Injured", sickMen);
            }

            CollectionAssert.IsSubsetOf(new[]
            {
                "oculto", "sin abiertos", "uno abierto", "varios abiertos", "suspendidos", "sin datos", "en calma", "sin último", "con el último",
                "media con decimales", "urgente", "sin coste", "con coste", "con riesgo", "sin riesgo", "por defecto", "cubre", "no cubre",
                "sin consecuencias", "recupera", "pierde", "un herido", "heridos", "efectos", "un efecto", "varios efectos", "diario",
                "diario recortado",
            }, seen, string.Join(", ", seen.OrderBy(x => x)));
            Assert.Greater(check.Checks, 50);
            Assert.Greater(check.Kept, 4 * check.Changed, check.Kept + " conservados, " + check.Changed + " cambiados.");
            Assert.Greater(check.Held, 1000);
        }

        /// <summary>
        /// El centro de operaciones (0.0.96) recompone 200 veces seguidas sin asignar memoria cuando lo que dice no cambia: sin
        /// incidentes, con la cadencia y el último abierto, con incidentes abiertos cuyo coste no cubre Base Central, y con
        /// efectos en vigor y el diario lleno; y conserva sus cadenas.
        /// </summary>
        [Test]
        public void TheIncidentPanelRecomposesWithoutAllocatingWhenWhatItSaysHoldsStill()
        {
            var model = new IncidentModel();
            object gate = typeof(IncidentModel).GetField("_gate", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(model);
            var reset = (Action)Delegate.CreateDelegate(typeof(Action), gate, gate.GetType().GetMethod("Reset"));
            void Holds(string where)
            {
                reset();
                model.Refresh(_game);
                Dictionary<string, string> before = PanelTexts.Of(model, 6);
                reset();
                model.Refresh(_game);
                long start = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 200; i++)
                {
                    reset();
                    model.Refresh(_game);
                }

                long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
                Dictionary<string, string> now = PanelTexts.Of(model, 6);
                Assert.AreEqual(before.Count, now.Count, where);
                foreach (KeyValuePair<string, string> kv in before) Assert.AreSame(kv.Value, now[kv.Key], where + " " + kv.Key);
                Assert.Less(bytes, 64, where + ": " + bytes + " B en 200 recomposiciones.");
            }

            Holds("sin incidentes");
            bool started = _inc.Started, suspended = _inc.Suspended;
            long first = _inc.FirstMinute;
            Swap(_inc, "Suspended", false);
            Swap(_inc, "Started", true);
            Swap(_inc, "FirstMinute", _inc.Now);
            Holds("en calma");
            Swap(_inc, "FirstMinute", -1L);
            Swap(_inc, "LastOpened", 95L);
            Holds("con la media y el último abierto");
            Swap(_inc, "LastOpened", -1L);
            Swap(_inc, "FirstMinute", first);
            Swap(_inc, "Started", started);
            Swap(_inc, "Suspended", true);
            Holds("suspendidos");
            Swap(_inc, "Suspended", suspended);

            _unlocks.GrantSilently("unl.routes");
            _unlocks.GrantSilently("unl.tab.front");
            Stock("res.fuel", 10);
            Stock("res.parts", 0);
            Raise("inc.cache");
            Raise("inc.fuelfire");
            Raise("inc.fever");
            Raise("inc.refugees");
            Raise("inc.ammolot");
            Holds("cinco abiertos, sin cubrir sus costes");
            Assert.AreEqual(5, model.Rows.Count);
            Assert.IsTrue(model.Rows.Any(r => r.Options.Any(o => !o.CanChoose && o.Reason.Length > 0)));

            Assert.AreEqual(IncidentResult.Ok, Choose(_inc.Open.First(o => o.Definition.Id == "inc.ammolot"), 2).Result);
            Assert.AreEqual(IncidentResult.Ok, Choose(_inc.Open.First(o => o.Definition.Id == "inc.refugees"), 2).Result);
            for (int i = 0; i < 8; i++) Note(_inc.Now, "ASIENTO " + i + ".");
            Holds("con efectos en vigor y el diario lleno");
            Assert.GreaterOrEqual(model.Effects.Count, 2);
            Assert.AreEqual(IncidentModel.MaxJournalRows, model.Journal.Count);
        }

        /// <summary>
        /// Las piezas compuestas del centro de operaciones (0.0.96) dicen lo mismo que con cadena: el porcentaje, el código, el
        /// coste, la cantidad, lo que falta, el motivo de no poder ordenar (y su veredicto) y las consecuencias de cada
        /// desenlace del catálogo, también detrás de otro texto; y rechazan un búfer nulo.
        /// </summary>
        [Test]
        public void TheComposedIncidentTextsSayWhatTheStringsSaid()
        {
            var t = new TextComposer(8);
            foreach (double c in new[] { 0, 0.004, 0.005, 0.015, 0.125, 0.5, 0.755, 0.85, 0.995, 1, 1.5, -0.2 })
            {
                Assert.AreEqual(IncidentState.Percent(c), IncidentState.AddPercent(t.Begin(), c).ToString(), c.ToString(CultureInfo.InvariantCulture));
                Assert.AreEqual("X " + IncidentState.Percent(c), IncidentState.AddPercent(t.Begin().Add("X "), c).ToString());
            }

            _unlocks.GrantSilently("unl.routes");
            OpenIncident cache = Raise("inc.cache");
            Assert.AreEqual(cache.Code, IncidentState.AddCode(t.Begin(), cache.Definition, cache.Serial).ToString());
            foreach (int serial in new[] { 0, 1, 9, 10, 123, 45678, -4 })
                Assert.AreEqual(cache.Definition.Abbr + "-" + serial.ToString(CultureInfo.InvariantCulture), IncidentState.AddCode(t.Begin(), cache.Definition, serial).ToString());

            ItemCatalog items = _economy.Catalog;
            var bundles = new[]
            {
                ItemBundle.Of(items),
                ItemBundle.Of(items, ("res.fuel", 40)),
                ItemBundle.Of(items, ("res.scrap", 180), ("res.parts", 8), ("res.rations", 120)),
                ItemBundle.Of(items, ("box.mortar", 2), ("res.fuel", 12.5), ("box.9mm", 3)),
            };
            string[] keys = { "res.fuel", "res.scrap", "res.parts", "res.rations", "box.mortar", "box.9mm" };
            int shortfalls = 0, several = 0;
            foreach (double have in new[] { 0, 2.5, 7.96, 50, 500 })
            {
                foreach (string key in keys) Stock(key, have);
                foreach (ItemBundle b in bundles)
                {
                    Assert.AreEqual(_inc.Describe(b), _inc.AddDescribe(t.Begin(), b).ToString());
                    Assert.AreEqual("COSTE " + _inc.Describe(b), _inc.AddDescribe(t.Begin().Add("COSTE "), b).ToString());
                    string shortfall = _inc.Shortfall(b);
                    Assert.AreEqual(shortfall, _inc.AddShortfall(t.Begin(), b).ToString());
                    Assert.AreEqual("FALTA: " + shortfall, _inc.AddShortfall(t.Begin().Add("FALTA: "), b).ToString());
                    if (shortfall.Length > 0) shortfalls++;
                    if (shortfall.Contains(", ")) several++;
                }
            }

            Assert.Greater(shortfalls, 5);
            Assert.Greater(several, 2);
            foreach (string key in keys)
            {
                ItemId id = items.Require(key);
                foreach (double amount in new[] { 0, 1, 2.5, 12.34, 12.96, 180, 1234.56 })
                {
                    Assert.AreEqual(_inc.Amount(id, amount), _inc.AddAmount(t.Begin(), id, amount).ToString(), key);
                    Assert.AreEqual("DE " + _inc.Amount(id, amount), _inc.AddAmount(t.Begin().Add("DE "), id, amount).ToString(), key);
                }
            }

            Assert.IsTrue(keys.Any(k => items[items.Require(k)].Unit.Length > 0) && keys.Any(k => items[items.Require(k)].Unit.Length == 0), "Artículos con unidad y sin ella.");

            // El veredicto y el motivo: cubierto, sin cubrir, opción no prevista y cerrado.
            var results = new HashSet<IncidentResult>();
            void Same(OpenIncident inc, int option)
            {
                string detail, before;
                IncidentResult r = _inc.CanChoose(inc, option, out detail);
                Assert.AreEqual(CanChooseBefore(_inc, inc, option, out before), r, option.ToString(CultureInfo.InvariantCulture));
                Assert.AreEqual(before, detail);
                Assert.AreEqual(r, _inc.Judge(inc, option));
                Assert.AreEqual(detail, _inc.AddDetail(t.Begin(), inc, option, r).ToString());
                Assert.AreEqual("· " + detail, _inc.AddDetail(t.Begin().Add("· "), inc, option, r).ToString());
                results.Add(r);
            }

            foreach (double fuel in new[] { 0, 10, 39.99, 40, 50 })
            {
                Stock("res.fuel", fuel);
                for (int k = -1; k <= cache.Definition.Options.Count; k++) Same(cache, k);
            }

            Same(null, 0);
            Assert.AreEqual(IncidentResult.Ok, Choose(cache, 1).Result);
            Same(cache, 0);
            Same(cache, 1);
            CollectionAssert.AreEquivalent(new[] { IncidentResult.Ok, IncidentResult.Insufficient, IncidentResult.BadOption, IncidentResult.Closed }, results);

            // Las consecuencias de cada desenlace del catálogo.
            int outcomes = 0;
            foreach (IncidentDefinition d in _inc.Catalog.IncidentKinds)
            {
                foreach (IncidentOption o in d.Options)
                {
                    foreach (IncidentOutcome outcome in new[] { o.Success, o.Failure })
                    {
                        string before = IncidentPanelCheck.ConsequencesBefore(_inc, outcome);
                        Assert.AreEqual(before, IncidentModel.Consequences(_inc, outcome), d.Id);
                        Assert.AreEqual(before, IncidentModel.AddConsequences(t.Begin(), _inc, outcome).ToString(), d.Id);
                        Assert.AreEqual("ÉXITO: " + before, IncidentModel.AddConsequences(t.Begin().Add("ÉXITO: "), _inc, outcome).ToString(), d.Id);
                        outcomes++;
                    }
                }
            }

            Assert.Greater(outcomes, 40);
            Assert.AreEqual("SIN CONSECUENCIAS", IncidentModel.AddConsequences(t.Begin(), _inc, null).ToString());

            ItemBundle cost = bundles[1];
            IncidentOutcome any = cache.Definition.Options[0].Success;
            Assert.Throws<ArgumentNullException>(() => IncidentState.AddPercent(null, 0.5));
            Assert.Throws<ArgumentNullException>(() => IncidentState.AddCode(null, cache.Definition, 1));
            Assert.Throws<ArgumentNullException>(() => IncidentState.AddWhen(null, 0));
            Assert.Throws<ArgumentNullException>(() => IncidentState.AddSpan(null, 0));
            Assert.Throws<ArgumentNullException>(() => _inc.AddDescribe(null, cost));
            Assert.Throws<ArgumentNullException>(() => _inc.AddShortfall(null, cost));
            Assert.Throws<ArgumentNullException>(() => _inc.AddAmount(null, items.Require("res.fuel"), 1));
            Assert.Throws<ArgumentNullException>(() => _inc.AddDetail(null, cache, 0, IncidentResult.Ok));
            Assert.Throws<ArgumentNullException>(() => IncidentModel.AddConsequences(null, _inc, any));
        }

        /// <summary><c>IncidentState.CanChoose</c> de la 0.0.66 a la 0.0.90, tal cual.</summary>
        private static IncidentResult CanChooseBefore(IncidentState s, OpenIncident incident, int option, out string detail)
        {
            detail = string.Empty;
            if (!s.Configured)
            {
                detail = "SIN CENTRO DE OPERACIONES TÁCTICAS";
                return IncidentResult.NotReady;
            }

            if (incident == null || !s.Open.Contains(incident))
            {
                detail = "INCIDENTE CERRADO";
                return IncidentResult.Closed;
            }

            if (option < 0 || option >= incident.Definition.Options.Count)
            {
                detail = "OPCIÓN NO PREVISTA";
                return IncidentResult.BadOption;
            }

            ItemBundle cost = incident.Definition.Options[option].Cost;
            if (!cost.IsEmpty && !s.Economy.Base.CanAfford(cost))
            {
                detail = "BASE CENTRAL NO CUBRE EL COSTE: " + s.Shortfall(cost);
                return IncidentResult.Insufficient;
            }

            return IncidentResult.Ok;
        }

        [Test]
        public void TheCommandTabShowsOpenIncidentsWithTheirOptionsWithoutTouchingTheGame()
        {
            _unlocks.GrantSilently("unl.routes");
            Stock("res.fuel", 10);
            OpenIncident dep = Raise("inc.cache");
            var cc = new CommandCenterModel();
            cc.Tabs.Refresh(null);
            ulong hash = _game.ComputeStateHash();
            Assert.IsTrue(cc.Tabs.Select(CommandTab.Command));
            cc.RefreshSlow(_game, null, null);
            Assert.AreEqual(hash, _game.ComputeStateHash(), "La pestaña solo lee.");
            IncidentModel m = cc.Incidents;
            Assert.IsTrue(m.Visible);
            Assert.AreEqual("CENTRO DE OPERACIONES TÁCTICAS · 1 INCIDENTE ABIERTO", m.HeaderText);
            Assert.AreEqual("INCIDENTES ALEATORIOS SUSPENDIDOS POR LA CONFIGURACIÓN DE LA CAMPAÑA", m.CadenceText);
            IncidentRow row = m.Find(dep.Serial);
            Assert.AreEqual(dep.Code + "", row.Code);
            Assert.AreEqual("LOGÍSTICA", row.BranchText);
            StringAssert.Contains("· QUEDAN 4 H", row.DeadlineText);
            Assert.IsFalse(row.Urgent);
            Assert.AreEqual(2, row.Options.Count);
            IncidentOptionRow go = row.Options[0];
            Assert.AreEqual("1) EQUIPO DE SALVAMENTO CON ESCOLTA", go.Label);
            StringAssert.StartsWith("COSTE 40 L COMBUSTIBLE · ÉXITO 75 %", go.TermsText);
            StringAssert.StartsWith("ÉXITO: RECUPERA 180 kg CHATARRA", go.OutcomeText.Replace("KG", "kg"));
            StringAssert.Contains(" · FRACASO: RECUPERA 60", go.OutcomeText);
            Assert.IsFalse(go.CanChoose);
            StringAssert.StartsWith("BASE CENTRAL NO CUBRE EL COSTE: 10 DE 40 L DE COMBUSTIBLE", go.Reason);
            IncidentOptionRow stay = row.Options[1];
            Assert.IsTrue(stay.IsDefault);
            Assert.IsTrue(stay.CanChoose);
            Assert.AreEqual("SIN COSTE · SIN RIESGO · SE APLICA AL VENCER EL PLAZO", stay.TermsText);
            Assert.AreEqual("SIN CONSECUENCIAS", stay.OutcomeText);

            // Puerta de refresco: un artículo de Base que el centro no lee no lo recompone; el combustible del coste sí.
            string header = m.HeaderText, terms = go.TermsText;
            Stock("res.brass", 77);
            cc.RefreshSlow(_game, null, null);
            Assert.AreSame(header, m.HeaderText, "Lo que no se leyó al componer no cuenta.");
            Assert.AreSame(terms, m.Find(dep.Serial).Options[0].TermsText);
            Stock("res.fuel", 50);
            cc.RefreshSlow(_game, null, null);
            Assert.IsTrue(m.Find(dep.Serial).Options[0].CanChoose, "Base Central cubre ya el coste.");
            row = m.Find(dep.Serial);
            ResolveIncidentCommand c = IncidentModel.Order(_game, row, 1);
            _game.Step(1);
            Assert.AreEqual(IncidentResult.Ok, c.Result);
            cc.RefreshSlow(_game, null, null);
            Assert.AreEqual(0, m.Rows.Count);
            Assert.AreEqual("CENTRO DE OPERACIONES TÁCTICAS · SIN INCIDENTES ABIERTOS", m.HeaderText);
            StringAssert.Contains("RESUELTO POR ORDEN DEL MANDO: NO INTERVENIR.", m.Journal[0]);
            StringAssert.StartsWith("ABIERTOS 1 · POR ORDEN DEL MANDO 1 · SIN ORDEN 0", m.TotalsText);
        }
    }

    /// <summary>
    /// El centro de operaciones frente a uno recién creado y a la concatenación de siempre (0.0.96): cada texto dice lo mismo,
    /// lo que no cambia es la misma cadena y, recompuesto sin que pase nada, devuelve las mismas.
    /// </summary>
    internal sealed class IncidentPanelCheck
    {
        private Dictionary<string, string> _last;
        public int Checks;
        public int Kept;
        public int Changed;
        public int Held;
        public readonly HashSet<string> Seen;
        public readonly IncidentModel Panel = new IncidentModel();

        /// <summary>Olvida la firma del panel: el siguiente refresco recompone.</summary>
        public readonly Action Reset;

        public IncidentPanelCheck(HashSet<string> seen)
        {
            Seen = seen;
            object gate = typeof(IncidentModel).GetField("_gate", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(Panel);
            Reset = (Action)Delegate.CreateDelegate(typeof(Action), gate, gate.GetType().GetMethod("Reset"));
        }

        public void Check(GameManager game, string where)
        {
            IncidentModel p = Panel;
            p.Refresh(game);
            Dictionary<string, string> now = PanelTexts.Of(p, 6);
            var fresh = new IncidentModel();
            fresh.Refresh(game);
            PanelTexts.AreEqual(PanelTexts.Of(fresh, 6), now, where + " (recién creado) ");
            Assert.AreEqual(fresh.Visible, p.Visible, where);
            Assert.AreEqual(fresh.Urgent, p.Urgent, where);
            Assert.AreEqual(fresh.Rows.Count, p.Rows.Count, where);
            for (int i = 0; i < p.Rows.Count; i++)
            {
                IncidentRow a = fresh.Rows[i], b = p.Rows[i];
                Assert.AreEqual(a.Serial, b.Serial, where);
                Assert.AreEqual(a.Fill, b.Fill, where);
                Assert.AreEqual(a.Urgent, b.Urgent, where);
                for (int k = 0; k < b.Options.Count; k++)
                {
                    Assert.AreEqual(a.Options[k].Index, b.Options[k].Index, where);
                    Assert.AreEqual(a.Options[k].IsDefault, b.Options[k].IsDefault, where);
                    Assert.AreEqual(a.Options[k].Risky, b.Options[k].Risky, where);
                    Assert.AreEqual(a.Options[k].CanChoose, b.Options[k].CanChoose, where);
                }
            }

            AsBefore(game, where);
            PanelTexts.Kept(_last, now, where + " ", ref Kept, ref Changed);
            _last = now;
            Checks++;

            // Recompuesto sin que pase nada, devuelve las mismas cadenas.
            Reset();
            p.Refresh(game);
            foreach (KeyValuePair<string, string> kv in PanelTexts.Of(p, 6))
            {
                Assert.AreSame(now[kv.Key], kv.Value, where + " (otra vez) " + kv.Key);
                Held++;
            }
        }

        // ---------------------------------------------------------------- Los textos de antes (0.0.66–0.0.90), tal cual

        private static string Hours(double h) => h.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') + " H";

        /// <summary>"PIERDE 30 % DEL COMBUSTIBLE · 2 HOMBRES A ENFERMERÍA 36 H" · "SIN CONSECUENCIAS".</summary>
        public static string ConsequencesBefore(IncidentState s, IncidentOutcome o)
        {
            if (o == null || o.IsEmpty) return "SIN CONSECUENCIAS";
            var sb = new StringBuilder();
            if (!o.Gain.IsEmpty) sb.Append("RECUPERA ").Append(s.Describe(o.Gain));
            for (int i = 0; i < o.Losses.Count; i++)
            {
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append("PIERDE ").Append(IncidentState.Percent(o.Losses[i].Share)).Append(" DE ").Append(s.Economy.Catalog[o.Losses[i].Item].Name);
            }

            if (o.Injured > 0)
            {
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(o.Injured).Append(o.Injured == 1 ? " HOMBRE" : " HOMBRES").Append(" A ENFERMERÍA ").Append(o.InjuredHours).Append(" H");
            }

            if (o.Effects.Count > 0)
            {
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(o.Legend).Append(" DURANTE ").Append(o.Hours).Append(" H");
            }

            return sb.ToString();
        }

        private void See(IncidentOutcome o)
        {
            if (o == null || o.IsEmpty)
            {
                Seen.Add("sin consecuencias");
                return;
            }

            if (!o.Gain.IsEmpty) Seen.Add("recupera");
            if (o.Losses.Count > 0) Seen.Add("pierde");
            if (o.Injured == 1) Seen.Add("un herido");
            if (o.Injured > 1) Seen.Add("heridos");
            if (o.Effects.Count > 0) Seen.Add("efectos");
        }

        private void AsBefore(GameManager game, string where)
        {
            IncidentModel p = Panel;
            IncidentState s;
            if (game == null || !game.Context.Services.TryGet(out s) || !s.Configured)
            {
                Assert.IsFalse(p.Visible, where);
                Assert.AreEqual(0, p.Rows.Count + p.Effects.Count + p.Journal.Count, where);
                Seen.Add("oculto");
                return;
            }

            Assert.IsTrue(p.Visible, where);
            long now = Math.Max(0, s.Now);
            int open = s.Open.Count;
            Assert.AreEqual(IncidentState.Callsign + " · " + (open == 0 ? "SIN INCIDENTES ABIERTOS" : open + (open == 1 ? " INCIDENTE ABIERTO" : " INCIDENTES ABIERTOS")), p.HeaderText, where);
            Seen.Add(open == 0 ? "sin abiertos" : open == 1 ? "uno abierto" : "varios abiertos");
            IncidentDefinition b = s.Board;
            string cadence;
            if (s.Suspended)
            {
                cadence = "INCIDENTES ALEATORIOS SUSPENDIDOS POR LA CONFIGURACIÓN DE LA CAMPAÑA";
                Seen.Add("suspendidos");
            }
            else if (!s.Started)
            {
                cadence = "SIN DATOS DE CADENCIA";
                Seen.Add("sin datos");
            }
            else if (now < s.QuietUntil)
            {
                cadence = "SIN INCIDENTES HASTA " + IncidentState.When(s.QuietUntil) + " · MEDIA DE " + Hours(b.Mean) + " ENTRE INCIDENTES";
                Seen.Add("en calma");
            }
            else
            {
                cadence = "MEDIA DE " + Hours(b.Mean) + " ENTRE INCIDENTES · SEPARACIÓN MÍNIMA " + b.Gap + " H · HASTA " + b.MaxOpen + " ABIERTOS"
                          + (s.LastOpened >= 0 ? " · ÚLTIMO " + IncidentState.When(s.LastOpened) : string.Empty);
                Seen.Add(s.LastOpened >= 0 ? "con el último" : "sin último");
            }

            if (!s.Suspended && s.Started && Math.Abs(b.Mean - Math.Round(b.Mean)) > 1e-9) Seen.Add("media con decimales");
            Assert.AreEqual(cadence, p.CadenceText, where);
            Assert.AreEqual("ABIERTOS " + s.TotalOpened + " · POR ORDEN DEL MANDO " + s.TotalOrdered + " · SIN ORDEN " + s.TotalDefaulted
                            + " · FRACASOS " + s.TotalFailed + " · A ENFERMERÍA " + s.TotalInjured, p.TotalsText, where);
            Assert.AreEqual(open, p.Rows.Count, where);
            bool urgent = false;
            for (int i = 0; i < open; i++)
            {
                Fill(s, s.Open[i], p.Rows[i], now, where + " · " + s.Open[i].Code);
                urgent |= p.Rows[i].Urgent;
            }

            Assert.AreEqual(urgent, p.Urgent, where);
            if (urgent) Seen.Add("urgente");
            var effects = new List<string>();
            for (int i = 0; i < s.Effects.Count; i++)
            {
                IncidentEffect e = s.Effects[i];
                effects.Add(e.Code + " · " + e.Outcome.Legend + " · HASTA " + IncidentState.When(e.Until));
            }

            CollectionAssert.AreEqual(effects, p.Effects, where);
            if (effects.Count > 0) Seen.Add(effects.Count == 1 ? "un efecto" : "varios efectos");
            var journal = new List<string>();
            for (int i = 0; i < s.Journal.Count && journal.Count < IncidentModel.MaxJournalRows; i++)
            {
                IncidentEntry e = s.Journal[i];
                journal.Add(IncidentState.When(e.Minute) + " · " + e.Text);
            }

            CollectionAssert.AreEqual(journal, p.Journal, where);
            if (journal.Count > 0) Seen.Add(s.Journal.Count > IncidentModel.MaxJournalRows ? "diario recortado" : "diario");
        }

        private void Fill(IncidentState s, OpenIncident inc, IncidentRow r, long now, string where)
        {
            IncidentDefinition d = inc.Definition;
            Assert.AreEqual(inc.Serial, r.Serial, where);
            Assert.AreEqual(inc.Code, r.Code, where);
            Assert.AreEqual(d.Name, r.Name, where);
            Assert.AreEqual(IncidentModel.Branch(d.Branch), r.BranchText, where);
            Assert.AreEqual(d.Report, r.Report, where);
            long left = Math.Max(0, inc.Deadline - now);
            Assert.AreEqual("ABIERTO " + IncidentState.When(inc.OpenedAt) + " · PLAZO " + IncidentState.When(inc.Deadline) + " · QUEDAN " + IncidentState.Span(left), r.DeadlineText, where);
            Assert.AreEqual(d.Deadline > 0 ? Math.Max(0, Math.Min(1, left / (double)d.Deadline)) : 0, r.Fill, where);
            Assert.AreEqual(left <= IncidentState.ReminderMinutes, r.Urgent, where);
            Assert.AreEqual(d.Options.Count, r.Options.Count, where);
            for (int k = 0; k < d.Options.Count; k++)
            {
                IncidentOption o = d.Options[k];
                IncidentOptionRow row = r.Options[k];
                string at = where + " · opción " + (k + 1);
                Assert.AreEqual(k, row.Index, at);
                Assert.AreEqual((k + 1) + ") " + o.Label, row.Label, at);
                Assert.AreEqual(o.Label, row.Text, at);
                Assert.AreEqual(k == d.Default, row.IsDefault, at);
                Assert.AreEqual(o.Risky, row.Risky, at);
                Assert.AreEqual((o.Cost.IsEmpty ? "SIN COSTE" : "COSTE " + s.Describe(o.Cost)) + (o.Risky ? " · ÉXITO " + IncidentState.Percent(o.Chance) : " · SIN RIESGO")
                                + (row.IsDefault ? " · SE APLICA AL VENCER EL PLAZO" : string.Empty), row.TermsText, at);
                Assert.AreEqual(o.Risky ? "ÉXITO: " + ConsequencesBefore(s, o.Success) + " · FRACASO: " + ConsequencesBefore(s, o.Failure) : ConsequencesBefore(s, o.Success), row.OutcomeText, at);
                string reason;
                bool can = s.CanChoose(inc, k, out reason) == IncidentResult.Ok;
                Assert.AreEqual(can, row.CanChoose, at);
                Assert.AreEqual(can ? string.Empty : reason, row.Reason, at);
                Seen.Add(o.Cost.IsEmpty ? "sin coste" : "con coste");
                Seen.Add(o.Risky ? "con riesgo" : "sin riesgo");
                if (row.IsDefault) Seen.Add("por defecto");
                if (!o.Cost.IsEmpty) Seen.Add(can ? "cubre" : "no cubre");
                See(o.Success);
                if (o.Risky) See(o.Failure);
            }
        }
    }
}
