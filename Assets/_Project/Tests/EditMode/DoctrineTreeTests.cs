using System;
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
using Retaguardia.Presentation;
using Retaguardia.Progression.Doctrine;
using Retaguardia.Progression.Prestige;
using Retaguardia.Progression.Research;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>
    /// Árbol permanente de doctrina (0.0.62): catálogo y validador; adopción con la pestaña autorizada, requisitos de
    /// rama, coste creciente por rango y gasto del archivo (con su efecto sobre la bonificación del Alto Mando); efectos
    /// por rango, acopio y autorizaciones en el acto; legado del repliegue con acopio, autorizaciones y pestaña desde el
    /// primer minuto; parte de sesión; guardado sin volver a entregar el acopio; partidas anteriores; vista del árbol.
    /// </summary>
    public sealed class DoctrineTreeTests
    {
        private GameManager _game;
        private DoctrineTreeState _tree;
        private DoctrineState _doctrine;
        private EconomyState _eco;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            Bind(_game);
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private void Bind(GameManager game)
        {
            _tree = game.Context.Services.Get<DoctrineTreeState>();
            _doctrine = game.Context.Services.Get<DoctrineState>();
            _eco = game.Context.Services.Get<EconomyState>();
            _tps = game.Config.TicksPerSecond;
            TestGames.NoUpkeep(game);
        }

        // ---------------------------------------------------------------- Utilidades

        private void Minutes(long minutes) => _game.Step(minutes * _tps);

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private void Count(string key, double amount) => _game.Context.Counters.Add(key, amount);

        private double Get(GameManager game, string item)
        {
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            return eco.Base.Get(eco.Catalog.Require(item));
        }

        private void Give(double dossiers) => _eco.Base.Add(_eco.Catalog.Require("res.dossiers"), dossiers);

        private void OpenOffice()
        {
            Count("cal.days", 2);
            Minutes(2);
            Assert.IsTrue(_tree.Open);
        }

        private DoctrineTreeResult Adopt(string id) => Run(new AdoptDoctrineNodeCommand(id)).Result;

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

        private GameManager Regroup(out int earned)
        {
            Count(PrestigeState.DaysCounter, 6);
            Count("prod.rounds", 45000);
            earned = _game.Context.Services.Get<PrestigeState>().Earned;
            Assert.AreEqual(RegroupResult.Ok, Run(new RequestRegroupCommand()).Result);
            RegroupOutcome outcome = RegroupService.Execute(_game, cfg => GameComposition.CreateGame(cfg));
            Assert.IsTrue(outcome.Executed, outcome.Detail);
            return outcome.Game;
        }

        private static string Rejects(Action<JsonArray> change)
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Tree));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.Tree, JsonWriter.Write(doc));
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
        public void TheCatalogDefinesTheBoardTheBranchesAndTheNodesWithGrowingCosts()
        {
            GameCatalog catalog = _game.Context.Services.Get<GameCatalog>();
            Assert.IsTrue(catalog.HasTree);
            Assert.AreEqual("JUNTA DE DOCTRINA", catalog.TreeBoard.Name);
            Assert.AreEqual("res.dossiers", catalog.TreeBoard.Item);
            Assert.AreEqual(new[] { "EM", "IND", "LOG", "FRE" }, catalog.TreeBranches.Select(b => b.Abbr).ToArray());
            Assert.AreEqual(14, catalog.TreeNodes.Count);
            Assert.AreEqual(34, _tree.RanksTotal());
            DoctrineTreeDefinition staff = catalog.Tree.Require("tre.cmd.staff");
            Assert.AreEqual(new[] { 6, 12 }, new[] { staff.CostOf(1), staff.CostOf(2) });
            DoctrineTreeDefinition stock = catalog.Tree.Require("tre.ind.stock");
            Assert.AreEqual(new[] { 3, 5, 7 }, new[] { stock.CostOf(1), stock.CostOf(2), stock.CostOf(3) }, "3 × 1,5^(r−1) redondeado.");
            Assert.AreEqual(303, _tree.RemainingCost(), "Coste de todo el árbol.");
            foreach (DoctrineTreeDefinition n in catalog.TreeNodes)
                Assert.IsTrue(n.Effects.Count > 0 || n.Stock.Count > 0 || n.Unlocks.Count > 0, n.Id);
            Assert.IsTrue(_tree.Configured);
            Assert.AreEqual(0, _tree.RanksAdopted());
            Assert.IsFalse(_tree.Open, "La Junta admite órdenes con la oficina de doctrina.");
        }

        [Test]
        public void TheValidatorRejectsABrokenTree()
        {
            StringAssert.Contains("junta de doctrina repetida", Rejects(e =>
            {
                JsonObject copy = JsonReader.ParseObject(JsonWriter.Write(Entry(e, "tre.board")));
                copy.Set("id", "tre.board.b");
                e.Add(copy);
            }));
            StringAssert.Contains("no se conserva en el repliegue", Rejects(e => Entry(e, "tre.board").Set("item", "res.scrap")));
            StringAssert.Contains("rama desconocida", Rejects(e => Entry(e, "tre.fre.watch").Set("branch", "tre.branch.nada")));
            StringAssert.Contains("es de otra rama", Rejects(e => Entry(e, "tre.fre.marksmanship").Set("requires", new JsonArray().Add(new JsonObject().Set("node", "tre.cmd.staff").Set("rank", 1)))));
            StringAssert.Contains("debe ir antes en el árbol", Rejects(e => Entry(e, "tre.fre.watch").Set("requires", new JsonArray().Add(new JsonObject().Set("node", "tre.fre.medevac").Set("rank", 1)))));
            StringAssert.Contains("rango de requisito", Rejects(e => Entry(e, "tre.fre.marksmanship").Set("requires", new JsonArray().Add(new JsonObject().Set("node", "tre.fre.watch").Set("rank", 4)))));
            StringAssert.Contains("autorización desconocida", Rejects(e => Entry(e, "tre.ind.presses").Set("unlocks", new JsonArray().Add("unl.nada"))));
            StringAssert.Contains("un solo rango", Rejects(e => Entry(e, "tre.ind.presses").Set("ranks", 2)));
            StringAssert.Contains("ni autorizaciones", Rejects(e =>
            {
                JsonObject n = Entry(e, "tre.fre.watch");
                n.Remove("effects");
            }));
            StringAssert.Contains("el coste no puede bajar", Rejects(e => Entry(e, "tre.fre.watch").Set("growth", 0.5)));
        }

        // ---------------------------------------------------------------- Adopción

        [Test]
        public void AdoptingNeedsTheOfficeTheRequirementsAndTheArchiveAndSpendsTheArchive()
        {
            Give(39);
            Assert.AreEqual(DoctrineTreeResult.Closed, Adopt("tre.cmd.staff"), "Sin la oficina constituida.");
            OpenOffice();
            PrestigeState prestige = _game.Context.Services.Get<PrestigeState>();
            int countedBefore = prestige.Counted;
            Assert.AreEqual(DoctrineTreeResult.RequirementMissing, Adopt("tre.cmd.drafting"));
            Assert.AreEqual(2, _doctrine.Officers);
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.cmd.staff"));
            Assert.AreEqual(33, Get(_game, "res.dossiers"), 1e-9, "El rango 1 cuesta 6.");
            Assert.AreEqual(3, _doctrine.Officers);
            Assert.AreEqual(3, _doctrine.Rate, 1e-12);
            Assert.AreEqual(1, CountLog(_game, "ADOPTADA LA NORMA PERMANENTE OFICIALES DE ESTADO MAYOR R1/2 POR 6 EXD"));
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.cmd.staff"));
            Assert.AreEqual(21, Get(_game, "res.dossiers"), 1e-9, "El rango 2 cuesta 12.");
            Assert.AreEqual(4, _doctrine.Officers);
            Assert.AreEqual(DoctrineTreeResult.Maxed, Adopt("tre.cmd.staff"));
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.cmd.drafting"));
            Assert.AreEqual(1.1, _doctrine.Speed, 1e-12);
            Assert.AreEqual(4.4, _doctrine.Rate, 1e-12);
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.cmd.criterion"));
            Assert.AreEqual(9, Get(_game, "res.dossiers"), 1e-9);
            Assert.AreEqual(DoctrineTreeResult.Insufficient, Adopt("tre.cmd.analysts"));
            Assert.AreEqual(4, _tree.RanksAdopted());
            Assert.AreEqual(30, _tree.CampaignSpent);
            Assert.AreEqual(30, _game.Context.Counters.Get(DoctrineTreeSystem.SpentCounter), 1e-12);
            Assert.AreEqual(4, _game.Context.Counters.Get(DoctrineTreeSystem.RanksCounter), 1e-12);
            Minutes(2);
            Assert.AreEqual(countedBefore - 30, prestige.Counted, "Lo invertido deja de contar para la bonificación del archivo.");
            Assert.AreEqual(1.15, prestige.ValuationFactor, 1e-12);
        }

        [Test]
        public void RanksScaleTheEffectsAndTheValuationFactorAppliesToTheMerits()
        {
            Give(80);
            OpenOffice();
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.fre.watch"));
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.fre.watch"));
            Assert.AreEqual(1.06, _game.Context.Modifiers.Factor(StatKeys.CombatWatch), 1e-12);
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.ind.stock"));
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.ind.lines"));
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.ind.maintenance"));
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.ind.maintenance"));
            Assert.AreEqual(0.95 * 0.95, _game.Context.Modifiers.Factor(StatKeys.IndustryWear), 1e-12);
            Assert.AreEqual("VIGILANCIA +6 %", DoctrineTreeState.EffectText(_tree.Find("tre.fre.watch").Definition, 2));
            Assert.AreEqual("DESGASTE DE LÍNEA −9.8 %", DoctrineTreeState.EffectText(_tree.Find("tre.ind.maintenance").Definition, 2));
            StringAssert.Contains("INSTRUCCIÓN DE CENTINELAS R2/3: VIGILANCIA +6 %", _tree.InForce());

            PrestigeState prestige = _game.Context.Services.Get<PrestigeState>();
            Count("prod.rounds", 45000);
            double before = prestige.Valuation;
            Assert.Greater(before, 0);
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.cmd.staff"));
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.cmd.criterion"));
            Assert.AreEqual(before * 1.15, prestige.Valuation, 1e-9, "Los méritos se multiplican por el criterio del Alto Mando.");
        }

        [Test]
        public void StockAndAuthorizationsAreDeliveredOnAdoption()
        {
            Give(20);
            OpenOffice();
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            double scrap = Get(_game, "res.scrap"), parts = Get(_game, "res.parts");
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.ind.stock"));
            Assert.AreEqual(scrap + 150, Get(_game, "res.scrap"), 1e-9);
            Assert.AreEqual(Math.Min(100, parts + 10), Get(_game, "res.parts"), 1e-9);
            Assert.AreEqual(1, CountLog(_game, "ENTREGA INMEDIATA EN BASE CENTRAL: 150 CHATARRA"));
            Assert.IsFalse(unlocks.IsUnlocked("unl.press.rifle"));
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.ind.presses"));
            Assert.IsTrue(unlocks.IsUnlocked("unl.press.rifle"));
            Assert.IsTrue(unlocks.IsUnlocked("unl.lines.press"));
            Assert.IsTrue(unlocks.IsUnlocked("unl.lines.pack"));
            Assert.AreEqual(1, CountLog(_game, "3 AUTORIZACIONES CONCEDIDAS"));
            Assert.AreEqual(9, Get(_game, "res.dossiers"), 1e-9);
        }

        [Test]
        public void TheBoardReportsItsSessionOncePerCampaign()
        {
            Give(10);
            Minutes(3);
            Assert.AreEqual(0, CountLog(_game, "JUNTA DE DOCTRINA EN SESIÓN"));
            OpenOffice();
            Minutes(5);
            Assert.AreEqual(1, CountLog(_game, "JUNTA DE DOCTRINA EN SESIÓN: 10 EXD EN EL ARCHIVO. NORMAS AL ALCANCE: OFICIALES DE ESTADO MAYOR (6)"));
            Assert.IsTrue(_tree.Announced);
        }

        // ---------------------------------------------------------------- Legado

        [Test]
        public void AfterARegroupTheBoardConvenesFromTheFirstMinuteAndTheFirstAdoptionPaysAtOnce()
        {
            Minutes(1);
            Assert.IsFalse(_tree.Open, "En la primera campaña la oficina espera a la jornada 2.");
            Give(10);
            int earned;
            GameManager next = Regroup(out earned);
            try
            {
                _game.Dispose();
                _game = next;
                Bind(next);
                Assert.AreEqual(0, _tree.RanksAdopted(), "Sin normas adoptadas en la campaña anterior.");
                Minutes(1);
                Assert.IsTrue(_tree.Started);
                Assert.IsTrue(_tree.Open, "Tras un repliegue la junta se reúne desde el primer minuto.");
                Assert.IsTrue(_doctrine.Constituted, "La oficina ya existe: redacta desde el primer minuto.");
                double held = Get(next, "res.dossiers");
                Assert.GreaterOrEqual(held, 10 + earned, "El archivo y lo ganado en el repliegue.");
                double scrap = Get(next, "res.scrap");
                Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.ind.stock"));
                Assert.AreEqual(scrap + 150, Get(next, "res.scrap"), 1e-9, "El acopio llega en el acto, no en la campaña siguiente.");
                Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.ind.lines"));
                Assert.AreEqual(held - 8, Get(next, "res.dossiers"), 1e-9);
                Minutes(1);
                PrestigeState prestige = next.Context.Services.Get<PrestigeState>();
                Assert.AreEqual((int)held - 8, prestige.Counted);
                Core.Modifiers.ModifierRegistry mods = next.Context.Modifiers;
                Assert.AreEqual(0.10, mods.GetSource(DoctrineTreeState.SourcePrefix + "tre.ind.lines").Single(x => x.Stat == StatKeys.IndustrySpeed).Value, 1e-12,
                    "Cinco expedientes de cadencia normalizada rinden el doble que en archivo (+10 % frente a +5 %).");
                Assert.AreEqual(0.01 * prestige.Counted, mods.GetSource(PrestigeState.BonusSource).Single(x => x.Stat == StatKeys.IndustrySpeed).Value, 1e-12);
                Assert.AreEqual(1, CountLog(next, "ENTREGA INMEDIATA EN BASE CENTRAL: 150 CHATARRA"));
            }
            finally
            {
                if (_game != next) next.Dispose();
            }
        }

        [Test]
        public void AdoptedRanksPassTheRegroupWithStockAuthorizationsAndTheTabFromTheFirstMinute()
        {
            Give(40);
            OpenOffice();
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.cmd.staff"));
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.ind.stock"));
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.ind.stock"));
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.ind.presses"));
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.fre.watch"));
            double held = Get(_game, "res.dossiers");
            Assert.AreEqual(40 - 6 - 3 - 5 - 8 - 4, held, 1e-9);
            int earned;
            GameManager next = Regroup(out earned);
            try
            {
                _game.Dispose();
                _game = next;
                Bind(next);
                Assert.AreEqual(held + earned, Get(next, "res.dossiers"), 1e-9, "Lo invertido no viaja; el resto del archivo sí.");
                Assert.AreEqual(5, _tree.RanksAdopted());
                Assert.AreEqual(5, _tree.InheritedRanks);
                Assert.AreEqual(26, _tree.PastSpent);
                Assert.AreEqual(1.03, next.Context.Modifiers.Factor(StatKeys.CombatWatch), 1e-12, "Las normas rigen antes del primer ciclo.");
                double scrap0 = Get(next, "res.scrap");
                Minutes(1);
                Assert.IsTrue(_tree.Started);
                Assert.AreEqual(Math.Min(500, scrap0 + 300), Get(next, "res.scrap"), 1e-9, "Acopio de dos rangos al abrir la campaña.");
                StringAssert.StartsWith("300 CHATARRA", _tree.Delivered);
                UnlockState unlocks = next.Context.Services.Get<UnlockState>();
                Assert.IsTrue(unlocks.IsUnlocked("unl.press.rifle"));
                Assert.IsTrue(unlocks.IsUnlocked(DoctrineState.UnlockId), "Con normas heredadas la pestaña abre desde el primer minuto.");
                Assert.IsTrue(_doctrine.Constituted, "La oficina se constituye en el mismo minuto.");
                Assert.AreEqual(3, _doctrine.Officers);
                Assert.AreEqual(1, CountLog(next, "NORMAS PERMANENTES DE DOCTRINA EN VIGOR DESDE EL PRIMER MINUTO DE LA CAMPAÑA 2: 5 DE 34 RANGOS EN 4 NORMAS"));
                Assert.AreEqual(1, CountLog(next, "3 AUTORIZACIONES CONCEDIDAS SIN ESPERA"));
                Assert.AreEqual(1, _tree.Find("tre.cmd.staff").AdoptedCampaign);
                Assert.AreEqual(1, _tree.Find("tre.cmd.staff").InheritedRank);
                Minutes(30);
                Assert.AreEqual(Math.Min(500, scrap0 + 300), Get(next, "res.scrap"), 50, "El acopio se entrega una sola vez.");
                Assert.AreEqual(1, CountLog(next, "NORMAS PERMANENTES DE DOCTRINA EN VIGOR DESDE EL PRIMER MINUTO"));

                Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.cmd.staff"));
                Assert.AreEqual(2, _tree.Find("tre.cmd.staff").LastCampaign);
                Assert.AreEqual(12, _tree.CampaignSpent);
                Assert.AreEqual(38, _tree.TotalSpent);
            }
            finally
            {
                next.Dispose();
            }
        }

        [Test]
        public void TheLegacyIgnoresUnknownNodesClampsRanksAndNull()
        {
            var legacy = new JsonObject().Set("spent", 9).Set("ranks", new JsonArray()
                .Add(new JsonObject().Set("id", "tre.nada").Set("r", 2))
                .Add(new JsonObject().Set("id", "tre.fre.watch").Set("r", 9).Set("ac", 2)));
            _tree.ApplyLegacy(legacy);
            Assert.AreEqual(3, _tree.Find("tre.fre.watch").Rank, "El rango no pasa del tope.");
            Assert.AreEqual(2, _tree.Find("tre.fre.watch").AdoptedCampaign);
            Assert.AreEqual(3, _tree.InheritedRanks);
            Assert.AreEqual(9, _tree.PastSpent);
            Assert.AreEqual(1.09, _game.Context.Modifiers.Factor(StatKeys.CombatWatch), 1e-12);
            _tree.ApplyLegacy(null);
            Assert.AreEqual(3, _tree.RanksAdopted());
            JsonObject captured = _tree.CaptureLegacy();
            Assert.AreEqual(1, captured.GetArray("ranks").Count);
            Assert.AreEqual(9, captured.GetInt("spent", 0));
        }

        // ---------------------------------------------------------------- Guardado

        [Test]
        public void SaveAndLoadKeepTheRanksWithoutDeliveringTheStockAgain()
        {
            Give(30);
            OpenOffice();
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.cmd.staff"));
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.log.fuel"));
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.log.stores"));
            Minutes(30);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                TestGames.NoUpkeep(load.Game);
                DoctrineTreeState copy = load.Game.Context.Services.Get<DoctrineTreeState>();
                Assert.AreEqual(3, copy.RanksAdopted());
                Assert.IsTrue(copy.Started);
                Assert.IsTrue(copy.Announced);
                Assert.AreEqual(_tree.CampaignSpent, copy.CampaignSpent);
                Assert.AreEqual(3, load.Game.Context.Services.Get<DoctrineState>().Officers, "Los efectos se rehacen al cargar.");
                Assert.IsTrue(load.Game.Context.Services.Get<UnlockState>().IsUnlocked("unl.tab.logistics"));
                double fuel = Get(load.Game, "res.fuel");
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(120);
                load.Game.Step(120L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                Assert.AreEqual(Get(_game, "res.fuel"), Get(load.Game, "res.fuel"), 1e-9);
                Assert.AreEqual(0, CountLog(load.Game, "NORMAS PERMANENTES DE DOCTRINA EN VIGOR DESDE EL PRIMER MINUTO"), "El acopio no se vuelve a entregar al cargar.");
                Assert.LessOrEqual(Get(load.Game, "res.fuel"), fuel + 1e-9);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void ASaveFromBeforeTheTreeStartsWithoutRanks()
        {
            Give(10);
            OpenOffice();
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.cmd.staff"));
            _tree.RestoreState(new JsonObject(), null);
            Assert.AreEqual(0, _tree.RanksAdopted());
            Assert.IsFalse(_tree.Started);
            Assert.AreEqual(2, _doctrine.Officers);
            Minutes(2);
            Assert.IsTrue(_tree.Started);
            Assert.AreEqual(0, CountLog(_game, "NORMAS PERMANENTES DE DOCTRINA EN VIGOR DESDE EL PRIMER MINUTO"));
        }

        // ---------------------------------------------------------------- Presentación

        [Test]
        public void TheDoctrineTabShowsTheTreeAndQueuesTheAdoption()
        {
            Give(10);
            OpenOffice();
            var cc = new CommandCenterModel();
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            cc.Tabs.Refresh(unlocks);
            Assert.IsTrue(cc.Tabs.Select(CommandTab.Doctrine));
            ulong hash = _game.ComputeStateHash();
            cc.RefreshSlow(_game, null, null);
            Assert.AreEqual(hash, _game.ComputeStateHash(), "La pestaña solo lee.");
            DoctrineTreeModel m = cc.Tree;
            Assert.IsTrue(m.Visible);
            Assert.IsTrue(m.Open);
            Assert.AreEqual("JUNTA DE DOCTRINA: 10 EXD EN EL ARCHIVO", m.BoardText);
            StringAssert.StartsWith("0 DE 34 RANGOS EN 0 DE 14 NORMAS", m.SummaryText);
            Assert.AreEqual(4, m.Branches.Count);
            Assert.AreEqual(14, m.Branches.Sum(b => b.Nodes.Count));
            Assert.AreEqual("EM · MANDO Y ESTADO MAYOR · 0 DE 10 RANGOS", m.Branches[0].Text);
            StringAssert.Contains("CAMPAÑA 1 · SIN NORMAS HEREDADAS", m.CampaignText);
            StringAssert.Contains("BONIFICACIÓN DEL ARCHIVO: CUENTAN 10 EXPEDIENTES", m.BonusText);
            DoctrineTreeNodeRow staff = m.Find("tre.cmd.staff");
            Assert.IsTrue(staff.CanAdopt);
            Assert.AreEqual("ADOPTABLE", staff.StatusText);
            Assert.AreEqual("ADOPTAR R1 · 6 EXD", staff.AdoptLabel);
            Assert.AreEqual("RANGO 1: OFICIALES DE DOCTRINA +1 · 6 EXD", staff.NextText);
            Assert.AreEqual("SIN ADOPTAR", staff.CurrentText);
            DoctrineTreeNodeRow analysts = m.Find("tre.cmd.analysts");
            Assert.AreEqual("REQUIERE MÉTODO DE REDACCIÓN R1", analysts.StatusText);
            DoctrineTreeNodeRow presses = m.Find("tre.ind.presses");
            StringAssert.Contains("AUTORIZADAS DESDE EL PRIMER MINUTO: PRENSA DE CALIBRE DE FUSIL", presses.NextText);

            Assert.IsNotNull(DoctrineTreeModel.Adopt(_game, staff));
            _game.Step(1);
            cc.RefreshSlow(_game, null, null);
            Assert.AreEqual("JUNTA DE DOCTRINA: 4 EXD EN EL ARCHIVO", m.BoardText);
            Assert.AreEqual("R1/2", staff.RankText);
            StringAssert.StartsWith("EN VIGOR: OFICIALES DE DOCTRINA +1 · DESDE LA CAMPAÑA 1", staff.CurrentText);
            Assert.AreEqual("ARCHIVO INSUFICIENTE: FALTAN 8 EXD", staff.StatusText);
            Assert.AreEqual(1, m.InForce.Count);
            StringAssert.StartsWith("OFICIALES DE ESTADO MAYOR R1/2 · OFICIALES DE DOCTRINA +1", m.InForce[0]);
            StringAssert.Contains("INVERTIDOS EN ESTA CAMPAÑA: 6 EXD", m.Totals);
            Assert.AreEqual("OFICINA DE DOCTRINA: 3 OFICIALES · 3 H DE REDACCIÓN POR HORA", cc.Doctrine.OfficeText);
            Assert.IsTrue(m.Journal.Any(j => j.Contains("ADOPTADA OFICIALES DE ESTADO MAYOR R1/2 (6 EXD)")));
        }

        [Test]
        public void ThePanelKeepsWhatItComposedUntilTheArchiveChanges()
        {
            OpenOffice();
            var model = new DoctrineTreeModel();
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            string shape = model.Shape(), board = model.BoardText, bonus = model.BonusText;
            model.Refresh(_game);
            Assert.AreSame(shape, model.Shape(), "Sin ciclo ni orden de por medio, el panel conserva lo que compuso.");
            Assert.AreSame(board, model.BoardText);

            // Los expedientes de Base Central cambian fuera del minuto: la Junta y la bonificación los cuentan.
            Give(7);
            model.Refresh(_game);
            Assert.AreNotEqual(board, model.BoardText);
            Assert.AreNotEqual(bonus, model.BonusText);

            // Adoptar una norma rehace la forma del panel: entra en vigor.
            DoctrineTreeNodeRow watch = model.Find("tre.fre.watch");
            Assert.IsTrue(watch.CanAdopt, watch.AdoptDetail);
            Assert.IsNotNull(DoctrineTreeModel.Adopt(_game, watch));
            _game.Step(1);
            model.Refresh(_game);
            Assert.AreNotEqual(shape, model.Shape());

            // Sin partida, el panel se oculta y su forma lo dice.
            model.Refresh(null);
            StringAssert.StartsWith("False:", model.Shape());
        }
    }
}
