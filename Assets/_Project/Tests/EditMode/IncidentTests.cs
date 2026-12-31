using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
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
            CollectionAssert.AreEqual(new[] { "CIV", "FUE", "SUB", "LOT", "PTE", "DEP", "ENL", "MOV", "BRE", "FIE", "VIV" }, c.IncidentKinds.Select(d => d.Abbr).ToArray());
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
}
