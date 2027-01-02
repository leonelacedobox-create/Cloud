using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Combat.Threat;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Presentation;
using Retaguardia.Progression.Opening;
using Retaguardia.Progression.Prestige;
using Retaguardia.Progression.Scenario;

namespace Retaguardia.Tests.EditMode
{
    /// <summary>
    /// Escenario de campaña (0.0.95): catálogo y validación, elección antes del primer ciclo y cierre de la ventana,
    /// existencias iniciales y ajustes en el registro de modificadores, apoyo de la apertura y adelanto de las fases de la
    /// amenaza, orden de operaciones, guardado y partidas anteriores a 0.0.95, repliegue con escenario siguiente y hoja de
    /// servicios, campaña nueva sin legado y panel de la consola.
    /// </summary>
    public sealed class ScenarioTests
    {
        private const string Standard = "sce.standard";
        private const string Attrition = "sce.attrition";
        private const string Crisis = "sce.crisis";

        private static GameCatalog _catalog;

        private static GameCatalog Catalog => _catalog ?? (_catalog = GameCatalog.Load(new DirectoryCatalogSource(CatalogLocator.FindDirectory())));

        private static GameManager Fresh(string scenario = "", ulong seed = GameConfig.DefaultSeed)
        {
            GameConfig cfg = TestGames.Config(seed);
            cfg.Scenario = scenario;
            GameManager game = GameComposition.CreateGame(cfg);
            game.Start();
            return game;
        }

        private static ScenarioState State(GameManager g) => g.Context.Services.Get<ScenarioState>();

        private static double Rations(GameManager g)
        {
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            return eco.Base.Get(eco.Catalog.Require(ItemKeys.Rations));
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

        private static T Run<T>(GameManager g, T cmd) where T : Core.Commands.ISimCommand
        {
            g.Enqueue(cmd);
            g.Step(1);
            return cmd;
        }

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void TheCatalogCarriesThreeGradedScenariosOverTheSameRules()
        {
            Assert.IsTrue(Catalog.HasScenarios);
            ScenarioCatalog c = Catalog.Scenarios;
            CollectionAssert.AreEqual(new[] { Standard, Attrition, Crisis }, c.Scenarios.Select(s => s.Id).ToArray(), "Por grado.");
            CollectionAssert.AreEqual(new[] { "ESD", "DSV", "CRT" }, c.Scenarios.Select(s => s.Abbreviation).ToArray());
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, c.Scenarios.Select(s => s.Grade).ToArray());
            Assert.AreEqual(Standard, c.Default.Id);
            Assert.AreEqual(0, c.Default.Effects.Count, "El escenario de referencia es el plan del Alto Mando sin ajustes.");
            Assert.AreEqual(1.0, c.Default.Stock, 1e-12);
            Assert.AreEqual(13, c.Rules.Count);
            for (int i = 1; i < c.Rules.Count; i++)
            {
                ScenarioDefinition a = c.Rules[i - 1], b = c.Rules[i];
                Assert.IsTrue(a.Paragraph < b.Paragraph || (a.Paragraph == b.Paragraph && a.Order < b.Order), "Reglas por párrafo de la orden de operaciones y, dentro, por orden: " + a.Id + " / " + b.Id);
            }
            Assert.AreSame(c.Default, c.Resolve("sce.none"), "Un escenario que el catálogo no tiene abre con el de referencia.");
            Assert.IsNull(c.Find("sce.none"));

            ScenarioDefinition dsv = c.Find(Attrition), crt = c.Find(Crisis);
            Assert.AreEqual(0.7, dsv.Stock, 1e-12);
            Assert.AreEqual(0.5, crt.Stock, 1e-12);
            Assert.AreEqual(0.3, ScenarioCatalog.EffectOn(crt, StatKeys.CombatThreat), 1e-12);
            Assert.AreEqual(2, ScenarioCatalog.EffectOn(crt, StatKeys.ThreatLead), 1e-12);
            Assert.AreEqual(-0.5, ScenarioCatalog.EffectOn(crt, StatKeys.OpeningSupport), 1e-12);
            Assert.AreEqual(0.45, ScenarioCatalog.EffectOn(crt, StatKeys.PrestigeValuation), 1e-12);
            Assert.AreEqual(0, ScenarioCatalog.EffectOn(c.Default, StatKeys.CombatThreat), 1e-12);

            // Cada regla del grado mayor endurece o iguala la del menor; la compensación crece con el grado.
            foreach (ScenarioDefinition rule in c.Rules)
            {
                double d = ScenarioCatalog.EffectOn(dsv, rule.Stat), k = ScenarioCatalog.EffectOn(crt, rule.Stat);
                if (rule.Harder == ScenarioHarder.Down) Assert.LessOrEqual(k, d, rule.Name);
                else Assert.GreaterOrEqual(k, d, rule.Name);
            }

            // El cuadro de ajustes por párrafo de la orden lleva el nombre de la regla y su cifra.
            var logistics = c.Adjustments(crt, ScenarioParagraph.Logistics);
            Assert.IsTrue(logistics.Contains("CONSUMO DE GASÓLEO DE LOS CONVOYES +30 %"), string.Join(" / ", logistics));
            Assert.IsTrue(c.Adjustments(crt, ScenarioParagraph.Execution).Contains("ADELANTO DE LAS FASES DE LA AMENAZA +2 JORNADAS"),
                string.Join(" / ", c.Adjustments(crt, ScenarioParagraph.Execution)));
            Assert.AreEqual(0, c.Adjustments(c.Default, ScenarioParagraph.Execution).Count);
        }

        [TestCase(Crisis, "stock", 0.8, "abre con más existencias que 'sce.attrition'")]
        [TestCase(Attrition, "grade", 3, "grado 3 repetido")]
        [TestCase(Attrition, "abbr", "CRT", "código repetido 'CRT'")]
        [TestCase(Standard, "stock", 0.9, "el escenario de referencia abre con todas las existencias")]
        [TestCase(Crisis, "stock", 0.2, "existencias iniciales fuera de")]
        public void TheValidatorRefusesAnIncoherentScenario(string id, string field, object value, string fault)
        {
            string message = Broken(entries =>
            {
                JsonObject e = Entry(entries, id);
                if (value is string s) e.Set(field, s);
                else if (value is int n) e.Set(field, n);
                else e.Set(field, Convert.ToDouble(value));
            });
            StringAssert.Contains(fault, message);
        }

        [Test]
        public void TheValidatorRefusesAnEffectThatSoftensOrLacksItsRule()
        {
            StringAssert.Contains("debe endurecer hacia arriba", Broken(entries => Effect(Entry(entries, Attrition), "combat.threat", -0.1)));
            StringAssert.Contains("es más benigno que 'sce.attrition' en PRESIÓN ENEMIGA", Broken(entries => Effect(Entry(entries, Crisis), "combat.threat", 0.1)));
            StringAssert.Contains("compensa menos que 'sce.attrition'", Broken(entries => Effect(Entry(entries, Crisis), "prestige.valuation", 0.1)));
            StringAssert.Contains("ajuste aditivo entero fuera de 1-3", Broken(entries => Effect(Entry(entries, Crisis), "combat.threat.lead", 5)));
            StringAssert.Contains("sin regla admitida", Broken(entries =>
            {
                JsonObject crt = Entry(entries, Crisis);
                var extra = new JsonObject();
                extra.Set("stat", "ind.speed").Set("kind", "Percent").Set("value", -0.1);
                crt.GetArray("effects").Add(extra);
            }));
            StringAssert.Contains("lleva la compensación del Alto Mando", Broken(entries =>
            {
                JsonObject dsv = Entry(entries, Attrition);
                var kept = new JsonArray();
                foreach (JsonValue e in dsv.GetArray("effects").Items)
                {
                    if (e.AsObject().GetString("stat") != "prestige.valuation") kept.Add(e);
                }

                dsv.Set("effects", kept);
            }));
        }

        // ---------------------------------------------------------------- Elección

        [Test]
        public void TheScenarioIsChosenBeforeTheFirstCycleAndThenFixedForTheCampaign()
        {
            using (GameManager reference = Fresh())
            using (GameManager g = Fresh())
            {
                ScenarioState s = State(g);
                Assert.IsTrue(s.Configured);
                Assert.IsTrue(s.Selectable, "Sin escenario en la configuración, la campaña espera la elección.");
                Assert.IsTrue(ScenarioService.Awaiting(g));
                Assert.AreEqual(Standard, s.Current.Id);
                Assert.IsFalse(s.Confirmed);
                double full = Rations(g);
                Assert.Greater(full, 0);

                Assert.AreEqual(ScenarioResult.Unknown, s.CanSelect("sce.none", out _, out string unknown));
                StringAssert.Contains("ESCENARIO DESCONOCIDO", unknown);
                Assert.IsTrue(ScenarioService.Confirm(g, Crisis, out string detail), detail);
                Assert.AreEqual("ESCENARIO FIJADO: CRISIS TOTAL", detail);
                Assert.AreEqual(Crisis, s.Current.Id);
                Assert.IsTrue(s.Confirmed);
                Assert.IsFalse(s.Implicit);
                Assert.IsTrue(s.Underway, "La elección se ejecuta en el primer ciclo, que abre la campaña.");
                Assert.IsFalse(s.Selectable);
                Assert.IsFalse(ScenarioService.Awaiting(g));
                Assert.AreEqual(0.5, s.StockApplied, 1e-12);
                Assert.AreEqual(Math.Floor(full * 0.5 + 1e-9), Rations(g), 1.0, "Existencias al 50 % (menos el consumo del ciclo).");
                Assert.AreEqual(1.3, g.Context.Modifiers.Factor(StatKeys.CombatThreat), 1e-12);
                Assert.AreEqual(1.45, g.Context.Modifiers.Factor(StatKeys.PrestigeValuation), 1e-12);
                Assert.AreEqual(1, CountLog(g, "ORDEN DE OPERACIONES: ESCENARIO CRISIS TOTAL (CRT, GRADO 3). EXISTENCIAS INICIALES 50 %"));
                Assert.AreEqual(Precedence.Immediate, g.Log.FindLatestContaining("ORDEN DE OPERACIONES").Precedence);

                // Una vez fijado, ni otro escenario ni el mismo.
                Assert.IsFalse(ScenarioService.Confirm(g, Attrition, out string fixedDetail));
                Assert.AreEqual("ESCENARIO YA FIJADO PARA ESTA CAMPAÑA: CRISIS TOTAL", fixedDetail);
                SelectScenarioCommand late = Run(g, new SelectScenarioCommand(Standard));
                Assert.AreEqual(ScenarioResult.Fixed, late.Result);
                Assert.AreEqual(Crisis, s.Current.Id);
                g.Step(60 * g.Config.TicksPerSecond);
                Assert.AreEqual(1, CountLog(g, "ORDEN DE OPERACIONES"), "La orden se transmite una sola vez.");

                // La campaña que arranca sin elección queda con el de referencia al primer ciclo.
                reference.Step(1);
                ScenarioState r = State(reference);
                Assert.IsTrue(r.Confirmed && r.Implicit && r.Underway);
                Assert.AreEqual(Standard, r.Current.Id);
                Assert.AreEqual(1, CountLog(reference, "ORDEN DE OPERACIONES: ESCENARIO ESTÁNDAR (ESD, GRADO 1) POR DEFECTO"));
                Assert.AreEqual(ScenarioResult.Underway, r.CanSelect(Crisis, out _, out string underway));
                StringAssert.StartsWith("LA CAMPAÑA YA ESTÁ EN MARCHA CON ESTÁNDAR", underway);
                Assert.AreEqual(1.0, reference.Context.Modifiers.Factor(StatKeys.CombatThreat), 1e-12);
            }
        }

        [Test]
        public void TheConfiguredScenarioOpensTheCampaignWithoutAChoice()
        {
            using (GameManager std = Fresh(Standard))
            using (GameManager dsv = Fresh(Attrition))
            {
                Assert.IsFalse(State(dsv).Selectable);
                Assert.IsFalse(ScenarioService.Awaiting(dsv));
                Assert.IsTrue(State(dsv).Confirmed);
                Assert.AreEqual(Math.Floor(Rations(std) * 0.7 + 1e-9), Rations(dsv), 1e-9, "Existencias al 70 % desde la inicialización.");
                Assert.AreEqual(1, State(dsv).Catalog.Find(Attrition).Grade + State(std).Current.Grade - 2);
                dsv.Step(1);
                Assert.AreEqual(1, CountLog(dsv, "ORDEN DE OPERACIONES: ESCENARIO DESGASTE SEVERO (DSV, GRADO 2)"));
                Assert.AreEqual(0, CountLog(dsv, "POR DEFECTO"));
                Assert.AreEqual(Attrition, ScenarioService.CurrentOf(dsv).Id);
            }
        }

        // ---------------------------------------------------------------- Efectos

        [Test]
        public void TheScenarioCutsTheOpeningSupportAndBringsTheThreatStagesForward()
        {
            using (GameManager std = Fresh(Standard))
            using (GameManager dsv = Fresh(Attrition))
            using (GameManager crt = Fresh(Crisis))
            {
                Assert.AreEqual(1.0, std.Context.Services.Get<OpeningState>().SupportScale, 1e-12);
                Assert.AreEqual(0.75, dsv.Context.Services.Get<OpeningState>().SupportScale, 1e-12);
                Assert.AreEqual(0.5, crt.Context.Services.Get<OpeningState>().SupportScale, 1e-12);
                Assert.AreEqual(0, std.Context.Services.Get<ThreatState>().Lead);
                Assert.AreEqual(1, dsv.Context.Services.Get<ThreatState>().Lead);
                Assert.AreEqual(2, crt.Context.Services.Get<ThreatState>().Lead);

                ThreatState t = crt.Context.Services.Get<ThreatState>();
                Assert.AreEqual(t.Active ? t.Day + 2 : 0, t.StageDay, "La fase de la amenaza se lee dos jornadas por delante.");

                // El apoyo de la apertura se lee a escala en su leyenda: nombre de la regla y fracción del plan.
                OpeningState o = crt.Context.Services.Get<OpeningState>();
                OpeningDefinition stage = crt.Context.Services.Get<GameCatalog>().Opening.Stages.FirstOrDefault(d => d.Effects.Count > 0);
                if (stage != null)
                {
                    string legend = OpeningModel.Legend(crt, o, stage);
                    StringAssert.Contains("(50 % DEL PLAN)", legend);
                    Assert.AreEqual(stage.Legend, OpeningModel.Legend(std, std.Context.Services.Get<OpeningState>(), stage));
                }
            }
        }

        // ---------------------------------------------------------------- Guardado

        [Test]
        public void TheScenarioSurvivesASaveAndAnOlderSaveKeepsTheReferencePlan()
        {
            using (GameManager g = Fresh())
            {
                Assert.IsTrue(ScenarioService.Confirm(g, Attrition, out string detail), detail);
                g.Step(30 * g.Config.TicksPerSecond);
                JsonObject snap = GameSnapshot.Capture(g);

                using (GameManager twin = GameComposition.CreateGame(TestGames.Config(g.Config.Seed)))
                {
                    twin.StartFromSnapshot(JsonReader.ParseObject(JsonWriter.Write(snap, false)));
                    ScenarioState s = State(twin);
                    Assert.AreEqual(Attrition, s.Current.Id);
                    Assert.IsTrue(s.Confirmed && s.Underway && s.Announced);
                    Assert.IsFalse(s.Selectable);
                    Assert.AreEqual(0.7, s.StockApplied, 1e-12);
                    Assert.AreEqual(1.2, twin.Context.Modifiers.Factor(StatKeys.CombatThreat), 1e-12, "Los ajustes se aplican al restaurar.");
                    Assert.AreEqual(g.ComputeStateHash(), twin.ComputeStateHash());
                    Assert.AreEqual(Rations(g), Rations(twin), 1e-9, "Restaurar no vuelve a recortar las existencias.");
                    int carried = CountLog(twin, "ORDEN DE OPERACIONES");
                    Assert.LessOrEqual(carried, 1, "El historial restaurado lleva, como mucho, la orden ya transmitida.");
                    g.Step(60 * g.Config.TicksPerSecond);
                    twin.Step(60 * twin.Config.TicksPerSecond);
                    Assert.AreEqual(g.ComputeStateHash(), twin.ComputeStateHash());
                    Assert.AreEqual(carried, CountLog(twin, "ORDEN DE OPERACIONES"), "La campaña restaurada no repite la orden.");
                }

                // Partida anterior a 0.0.95: sin registro de escenario, en marcha con el plan de referencia.
                JsonObject old = JsonReader.ParseObject(JsonWriter.Write(snap, false));
                old.GetObject("participants").Remove("prog.scenario");
                using (GameManager legacy = GameComposition.CreateGame(TestGames.Config(g.Config.Seed)))
                {
                    RestoreContext restore = legacy.StartFromSnapshot(old);
                    Assert.IsTrue(restore.Fresh.Contains("prog.scenario"), string.Join(", ", restore.Fresh));
                    ScenarioState s = State(legacy);
                    Assert.AreEqual(Standard, s.Current.Id);
                    Assert.IsTrue(s.Confirmed && s.Implicit && s.Underway && s.Announced);
                    Assert.IsFalse(s.Selectable);
                    Assert.AreEqual(1.0, s.StockApplied, 1e-12);
                    Assert.AreEqual(1.0, legacy.Context.Modifiers.Factor(StatKeys.CombatThreat), 1e-12);
                    int carried = CountLog(legacy, "ORDEN DE OPERACIONES");
                    legacy.Step(10 * legacy.Config.TicksPerSecond);
                    Assert.AreEqual(carried, CountLog(legacy, "ORDEN DE OPERACIONES"), "La campaña en marcha no recibe una orden nueva.");
                }
            }
        }

        // ---------------------------------------------------------------- Repliegue y campaña nueva

        [Test]
        public void TheRegroupKeepsOrChangesTheScenarioAndTheServiceRecordNotesIt()
        {
            using (GameManager g = Fresh(Attrition))
            {
                g.Step(g.Config.TicksPerSecond);
                g.Context.Counters.Add(PrestigeState.DaysCounter, 6);
                g.Context.Counters.Add("prod.rounds", 45000);
                Assert.AreEqual(RegroupResult.Ok, Run(g, new RequestRegroupCommand()).Result);

                RegroupOutcome same = RegroupService.Execute(g, cfg => GameComposition.CreateGame(cfg));
                RegroupOutcome other = RegroupService.Execute(g, cfg => GameComposition.CreateGame(cfg), Crisis);
                Assert.IsTrue(same.Executed, same.Detail);
                Assert.IsTrue(other.Executed, other.Detail);
                try
                {
                    Assert.AreEqual(Attrition, State(same.Game).Current.Id, "Sin orden expresa, la campaña siguiente conserva el escenario.");
                    ScenarioState s = State(other.Game);
                    Assert.AreEqual(Crisis, s.Current.Id);
                    Assert.IsTrue(s.Confirmed);
                    Assert.IsFalse(s.Implicit);
                    Assert.IsFalse(s.Selectable, "El repliegue fija el escenario: la campaña siguiente no espera elección.");
                    Assert.AreEqual(Crisis, other.Game.Config.Scenario);
                    PrestigeState p = other.Game.Context.Services.Get<PrestigeState>();
                    Assert.AreEqual(2, p.Campaign);
                    Assert.AreEqual(Attrition, p.Records[0].Scenario, "La hoja de servicios anota el escenario de la campaña cerrada.");
                    Assert.IsTrue(CountLog(g, "SE ABRE CON EL ESCENARIO CRISIS TOTAL (GRADO 3)") >= 1);
                    Assert.IsTrue(CountLog(g, "SE ABRE CON EL ESCENARIO DESGASTE SEVERO (GRADO 2, EL MISMO DE LA CAMPAÑA CERRADA)") >= 1);
                    other.Game.Step(1);
                    Assert.AreEqual(1, CountLog(other.Game, "ORDEN DE OPERACIONES: ESCENARIO CRISIS TOTAL"));

                    // El escenario de la hoja de servicios viaja con el guardado de la campaña siguiente.
                    JsonObject saved = p.CaptureState();
                    p.RestoreState(new JsonObject(), null);
                    Assert.AreEqual(0, p.Records.Count);
                    p.RestoreState(saved, null);
                    Assert.AreEqual(Attrition, p.Records[0].Scenario);

                    var panel = new PrestigeModel();
                    panel.Refresh(other.Game);
                    StringAssert.StartsWith("DESGASTE SEVERO · ", panel.Records[0].Text);
                }
                finally
                {
                    same.Game?.Dispose();
                    other.Game?.Dispose();
                }
            }
        }

        [Test]
        public void ANewCampaignStartsWithTheChosenScenarioAndNoLegacy()
        {
            using (GameManager g = Fresh(Standard))
            {
                g.Step(g.Config.TicksPerSecond);
                Assert.IsFalse(CampaignService.Check(g, "sce.none", out _, out string unknown));
                StringAssert.Contains("DESCONOCIDO", unknown);
                NewCampaignOutcome refused = CampaignService.Execute(g, cfg => GameComposition.CreateGame(cfg), "sce.none");
                Assert.IsFalse(refused.Executed);

                NewCampaignOutcome outcome = CampaignService.Execute(g, cfg => GameComposition.CreateGame(cfg), Crisis);
                Assert.IsTrue(outcome.Executed, outcome.Detail);
                try
                {
                    GameManager next = outcome.Game;
                    Assert.AreEqual(GameState.Running, next.State);
                    Assert.AreNotEqual(g.Config.Seed, next.Config.Seed);
                    Assert.AreEqual(CampaignService.SeedFor(g.Config.Seed, g.CurrentTime.TotalSeconds / 60), next.Config.Seed);
                    Assert.AreEqual(Crisis, outcome.Scenario.Id);
                    ScenarioState s = State(next);
                    Assert.AreEqual(Crisis, s.Current.Id);
                    Assert.IsTrue(s.Confirmed);
                    Assert.IsFalse(s.Selectable);
                    PrestigeState p = next.Context.Services.Get<PrestigeState>();
                    Assert.AreEqual(1, p.Campaign);
                    Assert.AreEqual(0, p.Regroups);
                    Assert.AreEqual(0, p.Records.Count);
                    Assert.AreEqual(1, CountLog(g, "CERRADA SIN REPLIEGUE POR ORDEN DEL MANDO"));
                    Assert.AreEqual(Precedence.Flash, g.Log.FindLatestContaining("CERRADA SIN REPLIEGUE").Precedence);
                }
                finally
                {
                    outcome.Game?.Dispose();
                }
            }
        }

        // ---------------------------------------------------------------- Consola

        [Test]
        public void TheConsolePanelListsTheScenariosAndBuildsTheFiveParagraphOrder()
        {
            using (GameManager g = Fresh())
            {
                var m = new ScenarioModel();
                m.Show(ScenarioChoice.Opening, string.Empty);
                m.Refresh(g);
                Assert.IsTrue(m.Available);
                Assert.IsTrue(m.Open);
                Assert.AreEqual(3, m.Rows.Count);
                Assert.AreEqual(Standard, m.SelectedId, "Se abre con el de referencia marcado.");
                Assert.AreEqual("CRT · GRADO 3", m.Rows[2].Code);
                StringAssert.Contains("EXISTENCIAS 50 %", m.Rows[2].Terms);
                StringAssert.Contains("VALORACIÓN +45 %", m.Rows[2].Terms);
                CollectionAssert.AreEqual(new[] { "1. SITUACIÓN", "2. MISIÓN", "3. EJECUCIÓN", "4. APOYO LOGÍSTICO", "5. MANDO Y TRANSMISIONES" },
                    m.Order.Select(p => p.Title).ToArray());

                int before = m.Revision;
                m.Select(Crisis);
                m.Refresh(g);
                Assert.Greater(m.Revision, before);
                Assert.AreEqual(Crisis, m.Selected.Id);
                Assert.IsTrue(m.Rows[2].Selected);
                Assert.IsTrue(m.Order[2].Lines.Any(l => l.Contains("ADELANTO DE LAS FASES DE LA AMENAZA +2 JORNADAS")), string.Join(" / ", m.Order[2].Lines));
                Assert.IsTrue(m.Order[3].Lines.Any(l => l.Contains("50 %")), string.Join(" / ", m.Order[3].Lines));
                m.Select("sce.none");
                Assert.AreEqual(Crisis, m.SelectedId, "Un escenario que el catálogo no tiene no se marca.");

                // Campaña nueva: la orden se arma en dos pasos y marcar otro escenario la desarma.
                m.Show(ScenarioChoice.NewCampaign, Attrition);
                m.Refresh(g);
                Assert.AreEqual("ABRIR CAMPAÑA NUEVA", m.ConfirmText);
                m.Arm(true);
                m.Refresh(g);
                StringAssert.StartsWith("CONFIRMAR: CERRAR LA CAMPAÑA 1", m.ConfirmText);
                m.Select(Crisis);
                Assert.IsFalse(m.Armed);
                m.Hide();
                Assert.IsFalse(m.Open);

                // Sin escenarios fijados todavía, el repliegue anuncia el de la campaña en curso.
                var prestige = new PrestigeModel();
                prestige.Refresh(g);
                StringAssert.Contains("CAMPAÑA 2: ESCENARIO ESTÁNDAR (ESD, GRADO 1), EL DE LA CAMPAÑA EN CURSO", prestige.NextScenarioText);
                prestige.NextScenarioId = Crisis;
                prestige.Refresh(g);
                Assert.IsTrue(prestige.NextScenarioChanged);
                StringAssert.Contains("CRISIS TOTAL (CRT, GRADO 3), CAMBIADO POR EL MANDO", prestige.NextScenarioText);
            }
        }

        // ---------------------------------------------------------------- Utilidades

        private static JsonObject Entry(JsonArray entries, string id) => entries.Items.Select(v => v.AsObject()).First(o => o.GetString("id") == id);

        private static void Effect(JsonObject entry, string stat, double value)
        {
            JsonArray effects = entry.GetArray("effects");
            for (int i = 0; i < effects.Count; i++)
            {
                JsonObject e = effects[i].AsObject();
                if (e.GetString("stat") == stat) e.Set("value", value);
            }
        }

        private static string Broken(Action<JsonArray> change)
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Scenarios));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.Scenarios, JsonWriter.Write(doc));
            var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            return ex.Message;
        }
    }
}
