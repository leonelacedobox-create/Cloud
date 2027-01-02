using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Personnel;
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
                Assert.AreEqual(0.15, mods.GetSource(DoctrineTreeState.SourcePrefix + "tre.ind.lines").Single(x => x.Stat == StatKeys.IndustrySpeed).Value, 1e-12,
                    "Cinco expedientes de cadencia normalizada rinden el doble que en archivo (+15 % frente a +7.5 %).");
                Assert.AreEqual(0.015 * prestige.Counted, mods.GetSource(PrestigeState.BonusSource).Single(x => x.Stat == StatKeys.IndustrySpeed).Value, 1e-12);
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

        // ---------------------------------------------------------------- Textos compuestos (0.0.96)

        /// <summary>
        /// El catálogo del proyecto con una norma de dos requisitos (los analistas piden también el criterio R2), otra con
        /// efecto, acopio con decimales y autorizaciones a la vez (las prensas) y un efecto porcentual negativo (el fuego).
        /// </summary>
        private static GameCatalog TreeCatalog()
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Tree));
            JsonArray entries = doc.GetArray("entries");
            Entry(entries, "tre.cmd.analysts").GetArray("requires").Add(new JsonObject().Set("node", "tre.cmd.criterion").Set("rank", 2));
            Entry(entries, "tre.ind.presses").Set("label", "CADENCIA DE PRENSA")
                .Set("effects", new JsonArray()
                    .Add(new JsonObject().Set("stat", "ind.speed").Set("kind", "Add").Set("value", -0.25))
                    .Add(new JsonObject().Set("stat", "ind.speed").Set("kind", "Multiply").Set("value", 1)))
                .Set("stock", new JsonArray().Add(new JsonObject().Set("item", "res.scrap").Set("amount", 12.5)));
            Entry(entries, "tre.fre.marksmanship").GetArray("effects")[0].AsObject().Set("value", -0.015);
            src.Set(CatalogDocuments.Tree, JsonWriter.Write(doc));
            return GameCatalog.Load(src);
        }

        private void RegroupInto(GameCatalog catalog)
        {
            Count(PrestigeState.DaysCounter, 6);
            Count("prod.rounds", 45000);
            Assert.AreEqual(RegroupResult.Ok, Run(new RequestRegroupCommand()).Result);
            RegroupOutcome outcome = RegroupService.Execute(_game, cfg => GameComposition.CreateGame(cfg, null, catalog));
            Assert.IsTrue(outcome.Executed, outcome.Detail);
            _game.Dispose();
            _game = outcome.Game;
            Bind(_game);
        }

        private void AdoptAndCheck(TreePanelCheck check, string id)
        {
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt(id), id);
            check.Check(_game, "adoptada " + id);
        }

        /// <summary>
        /// El panel del árbol (0.0.96) dice en cada paso lo mismo que un panel recién creado y que las concatenaciones de
        /// siempre, y lo que no cambia sigue siendo la misma cadena: oculto, con la oficina sin constituir y constituida,
        /// con el archivo en decimales, en tres campañas (sin normas heredadas, con una y con varias, y con su acopio
        /// entregado), con cada situación de una norma y cada motivo, uno y dos requisitos que faltan, cada clase de efecto
        /// (también negativos), acopio de uno y de varios artículos, autorizaciones y las tres cosas a la vez.
        /// </summary>
        [Test]
        public void ThePanelWritesAsBeforeAndKeepsWhatItSays()
        {
            GameCatalog catalog = TreeCatalog();
            _game.Dispose();
            _game = GameComposition.CreateGame(TestGames.Config(), null, catalog);
            _game.Start();
            Bind(_game);
            var check = new TreePanelCheck();
            check.Check(null, "sin partida");
            Give(6.5);
            Minutes(1);
            check.Check(_game, "oficina sin constituir");
            OpenOffice();
            check.Check(_game, "junta abierta");
            AdoptAndCheck(check, "tre.cmd.staff");
            Give(0.04);
            check.Check(_game, "archivo con decimales");
            // Un pelo por debajo del entero: lo que falta se redondea como la cifra del archivo, que ya dice el entero.
            Give(Math.Ceiling(_tree.Held) - _tree.Held - 1e-10);
            check.Check(_game, "archivo un pelo bajo el entero");
            DoctrineTreeNode shortOne = _tree.Nodes.First(n => _tree.StatusOf(n) == DoctrineTreeStatus.Short);
            string faltan = "ARCHIVO INSUFICIENTE: FALTAN " + (shortOne.NextCost - (int)Math.Ceiling(_tree.Held)) + " " + _tree.ItemAbbr;
            Assert.AreEqual(faltan, check.Model.Branches.SelectMany(b => b.Nodes).First(r => r.Id == shortOne.Id).StatusText);
            RegroupInto(catalog);
            Minutes(1);
            check.Check(_game, "segunda campaña");
            Give(400 + Math.Ceiling(_tree.Held) - _tree.Held);
            check.Check(_game, "archivo lleno y entero");
            // Se guarda con una sola norma en vigor, la heredada, para cargarla con muchas más.
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            AdoptAndCheck(check, "tre.cmd.staff");
            foreach (string id in new[]
            {
                "tre.cmd.drafting", "tre.cmd.criterion", "tre.cmd.criterion", "tre.cmd.analysts", "tre.ind.stock", "tre.ind.presses", "tre.ind.lines",
                "tre.ind.maintenance", "tre.ind.maintenance", "tre.log.fuel", "tre.log.stores", "tre.log.convoy", "tre.fre.watch", "tre.fre.watch",
                "tre.fre.watch", "tre.fre.marksmanship", "tre.fre.marksmanship",
            })
            {
                AdoptAndCheck(check, id);
            }

            Minutes(1);
            check.Check(_game, "segunda campaña, un minuto después");
            Assert.Greater(check.Model.InForce.Count, 10);
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg, null, catalog), TestGames.Config());
            Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
            try
            {
                check.Check(load.Game, "partida anterior cargada");
                Assert.AreEqual(1, check.Model.InForce.Count);
            }
            finally
            {
                load.Game.Dispose();
            }

            check.Check(_game, "de vuelta a la partida");
            RegroupInto(catalog);
            Minutes(1);
            check.Check(_game, "tercera campaña");
            AdoptAndCheck(check, "tre.ind.stock");
            check.Check(null, "sin partida otra vez");
            check.Check(_game, "de vuelta");

            var required = new[]
            {
                "oculto", "cerrada", "abierta", "archivo con decimales", "archivo entero", "bonificación", "sin heredar", "un rango heredado", "rangos heredados",
                "ninguno adoptado", "uno adoptado", "varios adoptados", "acopio entregado", "sin acopio entregado",
                "situación Available Ok", "situación Available Closed", "situación Short", "situación Locked", "situación Maxed",
                "motivo Closed", "motivo RequirementMissing", "motivo Insufficient", "motivo Maxed",
                "un requisito que falta", "dos requisitos que faltan", "requiere uno", "requiere dos", "sin requisitos",
                "sin adoptar", "en vigor", "heredada", "efecto Add", "efecto Percent", "efecto Multiply", "efecto negativo",
                "acopio de un artículo", "acopio de varios", "acopio con decimales", "autorizaciones", "efecto, acopio y autorizaciones",
                "normas en vigor 1", "normas en vigor varias", "diario",
            };
            CollectionAssert.IsSubsetOf(required, check.Seen, string.Join(", ", check.Seen.OrderBy(x => x)));
            Assert.Greater(check.Checks, 25);
            Assert.Greater(check.Kept, check.Changed, "Lo que dice lo mismo se conserva: " + check.Kept + " conservados, " + check.Changed + " cambiados.");
        }

        /// <summary>
        /// Las versiones compuestas del árbol (0.0.96) dicen lo mismo que las de cadena, también detrás de otro texto: el
        /// título, lo que rige cada rango (efectos, acopio, autorizaciones y las tres cosas), los requisitos que faltan,
        /// cada motivo para no adoptar y las cifras del archivo; y rechazan un búfer nulo.
        /// </summary>
        [Test]
        public void TheComposedTreeTextsSayWhatTheStringsSay()
        {
            GameCatalog catalog = TreeCatalog();
            _game.Dispose();
            _game = GameComposition.CreateGame(TestGames.Config(), null, catalog);
            _game.Start();
            Bind(_game);
            var t = new TextComposer(16);
            int compared = 0;
            void Same(string old, TextComposer now, string where)
            {
                Assert.AreEqual("› " + old, now.ToString(), where);
                compared++;
            }

            void Nodes(string where)
            {
                foreach (DoctrineTreeNode n in _tree.Nodes)
                {
                    DoctrineTreeDefinition d = n.Definition;
                    string at = where + " · " + n.Id;
                    Same(n.Title, n.AddTitle(t.Begin().Add("› ")), at);
                    Same(_tree.MissingRequirements(n), _tree.AddMissingRequirements(t.Begin().Add("› "), n), at);
                    for (int rank = -1; rank <= n.Ranks + 1; rank++)
                    {
                        Same(DoctrineTreeState.EffectText(d, rank), DoctrineTreeState.AddEffectText(t.Begin().Add("› "), d, rank), at + " R" + rank);
                        Same(_tree.StockText(d, rank), _tree.AddStockText(t.Begin().Add("› "), d, rank), at + " R" + rank);
                        Same(_tree.Measures(d, rank), _tree.AddMeasures(t.Begin().Add("› "), d, rank), at + " R" + rank);
                    }

                    Same(_tree.UnlockText(d), _tree.AddUnlockText(t.Begin().Add("› "), d), at);
                    string detail;
                    DoctrineTreeResult old = _tree.CanAdopt(n, out detail);
                    Assert.AreEqual(old, _tree.CanAdopt(n, t.Begin().Add("› ")), at);
                    Same(detail, t, at + " · motivo");
                }

                string none;
                Assert.AreEqual(_tree.CanAdopt(null, out none), _tree.CanAdopt(null, t.Begin().Add("› ")), where);
                Same(none, t, where + " · sin norma");
            }

            Give(3.5);
            Nodes("cerrada");
            OpenOffice();
            Nodes("abierta");
            Give(_tree.Find("tre.cmd.staff").NextCost - _tree.Held - 1e-10);
            Nodes("un pelo bajo el coste");
            Give(400);
            foreach (string id in new[] { "tre.cmd.staff", "tre.cmd.drafting", "tre.cmd.criterion", "tre.ind.stock", "tre.ind.presses", "tre.fre.watch", "tre.fre.marksmanship" })
            {
                Assert.AreEqual(DoctrineTreeResult.Ok, Adopt(id), id);
                Nodes("adoptada " + id);
            }

            foreach (double v in new[] { 0, 1e-7, 0.04, 0.05, 0.5, 0.94, 0.95, 0.96, 1 - 1e-7, 1, 1 + 1e-7, 2.5, 12.25, 12.35, 99.96, 1234.56, 1e6 + 0.5, -0.04, -3.5, -12 })
            {
                Same(DoctrineTreeState.Number(v), DoctrineTreeState.AddNumber(t.Begin().Add("› "), v), v.ToString("R", CultureInfo.InvariantCulture));
            }

            DoctrineTreeNode staff = _tree.Find("tre.cmd.staff");
            DoctrineTreeDefinition presses = _tree.Find("tre.ind.presses").Definition;
            // Dos efectos, el segundo un factor de 1, que no cambia nada y se escribe «+0 %».
            Assert.AreEqual("› CADENCIA DE PRENSA −0.25 · CADENCIA DE PRENSA +0 %", DoctrineTreeState.AddEffectText(t.Begin().Add("› "), presses, 1).ToString());
            Assert.Throws<ArgumentNullException>(() => staff.AddTitle(null));
            Assert.Throws<ArgumentNullException>(() => _tree.AddMissingRequirements(null, staff));
            Assert.Throws<ArgumentNullException>(() => _tree.CanAdopt(staff, (TextComposer)null));
            Assert.Throws<ArgumentNullException>(() => DoctrineTreeState.AddEffectText(null, presses, 1));
            Assert.Throws<ArgumentNullException>(() => _tree.AddStockText(null, presses, 1));
            Assert.Throws<ArgumentNullException>(() => _tree.AddUnlockText(null, presses));
            Assert.Throws<ArgumentNullException>(() => _tree.AddMeasures(null, presses, 1));
            Assert.Throws<ArgumentNullException>(() => DoctrineTreeState.AddNumber(null, 1));
            Assert.Greater(compared, 1500);
        }

        /// <summary>
        /// El panel del árbol (0.0.96) recompone sin asignar memoria cuando lo que dice no cambia: un pelo más de archivo
        /// cambia lo que lee de Base Central, pero no la cifra que escribe ni ninguna situación.
        /// </summary>
        [Test]
        public void ThePanelRecomposesWithoutAllocatingWhenWhatItSaysHoldsStill()
        {
            var model = new DoctrineTreeModel();
            void HoldsStill(string where)
            {
                model.Refresh(_game);
                model.Refresh(_game);
                Dictionary<string, string> before = PanelTexts.Of(model);
                string shape = model.Shape();
                int compositions = model.Compositions;
                long bytes = 0;
                for (int i = 0; i < 200; i++)
                {
                    Give(1e-4);
                    long start = GC.GetAllocatedBytesForCurrentThread();
                    model.Refresh(_game);
                    bytes += GC.GetAllocatedBytesForCurrentThread() - start;
                }

                Assert.AreEqual(compositions + 200, model.Compositions, where + ": recompone en cada refresco.");
                Dictionary<string, string> now = PanelTexts.Of(model);
                foreach (KeyValuePair<string, string> text in before) Assert.AreSame(text.Value, now[text.Key], where + " · " + text.Key);
                Assert.AreSame(shape, model.Shape(), where);
                Assert.Less(bytes, 64, where + ": sin reservas al recomponer lo que dice lo mismo: " + bytes + " B en 200 recomposiciones.");
            }

            // Con la oficina sin constituir, las normas sin requisitos son adoptables, pero no se pueden adoptar.
            Give(10.2);
            HoldsStill("oficina sin constituir");
            StringAssert.StartsWith("ADOPTABLE · OFICINA DE DOCTRINA SIN CONSTITUIR", model.Branches.SelectMany(b => b.Nodes).First(r => r.Id == "tre.cmd.staff").StatusText);
            OpenOffice();
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.cmd.staff"));
            Assert.AreEqual(DoctrineTreeResult.Ok, Adopt("tre.ind.stock"));
            HoldsStill("oficina abierta");
            StringAssert.Contains(": 1.2 EXD EN EL ARCHIVO", model.BoardText);
        }
    }

    /// <summary>
    /// 0.0.96: refresca un panel del árbol y lo compara con uno recién creado y con lo que escribía antes de componer en el
    /// búfer; lo que dice lo mismo que en el refresco anterior tiene que ser la misma cadena.
    /// </summary>
    internal sealed class TreePanelCheck
    {
        private Dictionary<string, string> _last;
        public int Checks;
        public int Kept;
        public int Changed;
        public readonly HashSet<string> Seen = new HashSet<string>();

        public DoctrineTreeModel Model { get; } = new DoctrineTreeModel();

        public void Check(GameManager game, string where)
        {
            Model.Refresh(game);
            var fresh = new DoctrineTreeModel();
            fresh.Refresh(game);
            Assert.AreEqual(fresh.Visible, Model.Visible, where);
            Assert.AreEqual(fresh.Shape(), Model.Shape(), where);
            if (!Model.Visible)
            {
                Seen.Add("oculto");
                _last = null;
                return;
            }

            Dictionary<string, string> now = PanelTexts.Of(Model);
            PanelTexts.AreEqual(PanelTexts.Of(fresh), now, where + " (recién creado) ");
            AsBefore(game, where);
            PanelTexts.Kept(_last, now, where + " ", ref Kept, ref Changed);
            _last = now;
            Checks++;
        }

        private static void Eq(string old, string now, string where) => Assert.AreEqual(old, now, where);

        /// <summary>Lo que rige con el rango dado, anotando las clases de lo que dice.</summary>
        private string Measures(DoctrineTreeState s, DoctrineTreeDefinition d, int rank)
        {
            if (rank > 0)
            {
                for (int i = 0; i < d.Effects.Count; i++)
                {
                    StatModifier m = d.Effects[i].Scaled(rank);
                    Seen.Add("efecto " + m.Kind);
                    if (m.Kind == ModifierKind.Add ? m.Value < 0 : m.Kind == ModifierKind.Percent ? m.Value < 0 : m.Value < 1) Seen.Add("efecto negativo");
                }

                if (d.Stock.Count > 0) Seen.Add(d.Stock.Count == 1 ? "acopio de un artículo" : "acopio de varios");
                for (int i = 0; i < d.Stock.Count; i++)
                    if (Math.Abs(d.Stock[i].Amount * rank - Math.Round(d.Stock[i].Amount * rank)) > 1e-6) Seen.Add("acopio con decimales");
                if (d.Unlocks.Count > 0) Seen.Add("autorizaciones");
                if (d.Effects.Count > 0 && d.Stock.Count > 0 && d.Unlocks.Count > 0) Seen.Add("efecto, acopio y autorizaciones");
            }

            return s.Measures(d, rank);
        }

        /// <summary>Los textos del árbol como los concatenaba la 0.0.96 antes de componerlos en el búfer.</summary>
        private void AsBefore(GameManager game, string where)
        {
            DoctrineTreeState s = game.Context.Services.Get<DoctrineTreeState>();
            PrestigeState prestige;
            game.Context.Services.TryGet(out prestige);
            DoctrineTreeModel m = Model;
            Assert.AreEqual(s.Open, m.Open, where);
            Seen.Add(s.Open ? "abierta" : "cerrada");
            string abbr = s.ItemAbbr;
            int ranks = s.RanksAdopted(), total = s.RanksTotal();
            Eq(s.Board.Name + ": " + DoctrineTreeState.Number(s.Held) + " " + abbr + " EN EL ARCHIVO", m.BoardText, where + " · junta");
            Seen.Add(Math.Abs(s.Held - Math.Round(s.Held)) < 1e-6 ? "archivo entero" : "archivo con decimales");
            Eq(ranks + " DE " + total + " RANGOS EN " + s.NodesAdopted() + " DE " + s.Nodes.Count + " NORMAS · ADOPTABLES " + s.CountOf(DoctrineTreeStatus.Available)
                + " · ARCHIVO INSUFICIENTE " + s.CountOf(DoctrineTreeStatus.Short) + " · BLOQUEADAS " + s.CountOf(DoctrineTreeStatus.Locked), m.SummaryText, where + " · resumen");
            Assert.AreEqual(total > 0 ? (double)ranks / total : 0, m.Fill, where);
            Eq(prestige != null && prestige.Configured
                ? "BONIFICACIÓN DEL ARCHIVO: CUENTAN " + prestige.Counted + " EXPEDIENTES (TOPE " + prestige.Regroup.BonusCap + "). CADA EXPEDIENTE INVERTIDO SALE DEL ARCHIVO, DEJA DE CONTAR Y NO PASA CON EL REPLIEGUE."
                : "CADA EXPEDIENTE INVERTIDO SALE DEL ARCHIVO.", m.BonusText, where + " · bonificación");
            Seen.Add(prestige != null && prestige.Configured ? "bonificación" : "sin bonificación");
            Eq("CAMPAÑA " + s.Campaign + " · " + (s.InheritedRanks > 0 ? s.InheritedRanks + (s.InheritedRanks == 1 ? " RANGO HEREDADO" : " RANGOS HEREDADOS") : "SIN NORMAS HEREDADAS")
                + " · " + s.CampaignRanks + (s.CampaignRanks == 1 ? " ADOPTADO" : " ADOPTADOS") + " EN ESTA CAMPAÑA", m.CampaignText, where + " · campaña");
            Seen.Add(s.InheritedRanks == 0 ? "sin heredar" : s.InheritedRanks == 1 ? "un rango heredado" : "rangos heredados");
            Seen.Add(s.CampaignRanks == 0 ? "ninguno adoptado" : s.CampaignRanks == 1 ? "uno adoptado" : "varios adoptados");
            Eq(s.Delivered.Length > 0 ? "ACOPIO ENTREGADO AL ABRIR LA CAMPAÑA: " + s.Delivered : string.Empty, m.DeliveredText, where + " · acopio");
            Seen.Add(s.Delivered.Length > 0 ? "acopio entregado" : "sin acopio entregado");
            Eq(s.Open
                ? "LO ADOPTADO NO SE REVOCA: RIGE DESDE ESE MINUTO Y EN CADA CAMPAÑA NUEVA, CON SU ACOPIO Y SUS AUTORIZACIONES DESDE EL PRIMER MINUTO."
                : "LA JUNTA ADMITE ÓRDENES CON LA OFICINA DE DOCTRINA CONSTITUIDA.", m.LegacyText, where + " · legado");
            Eq("INVERTIDOS EN ESTA CAMPAÑA: " + s.CampaignSpent + " " + abbr + " · EN TOTAL: " + s.TotalSpent + " " + abbr + " · PARA COMPLETAR EL ÁRBOL: " + s.RemainingCost() + " " + abbr,
                m.Totals, where + " · totales");

            IReadOnlyList<DoctrineTreeDefinition> branches = s.Catalog.TreeBranches;
            Assert.AreEqual(branches.Count, m.Branches.Count, where);
            int nodes = 0;
            for (int k = 0; k < branches.Count; k++)
            {
                DoctrineTreeBranchRow b = m.Branches[k];
                DoctrineTreeDefinition d = branches[k];
                Assert.AreEqual(d.Id, b.Id, where);
                int done = 0, all = 0;
                foreach (DoctrineTreeNodeRow row in b.Nodes)
                {
                    DoctrineTreeNode n = s.Find(row.Id);
                    Node(s, n, row, where + " · " + n.Id);
                    done += n.Rank;
                    all += n.Ranks;
                    nodes++;
                }

                Eq(d.Name, b.Name, where);
                Assert.AreEqual(all > 0 ? (double)done / all : 0, b.Fill, where);
                Eq(d.Abbr + " · " + d.Name + " · " + done + " DE " + all + " RANGOS", b.Text, where + " · rama " + d.Id);
            }

            var inForce = new List<string>();
            for (int i = 0; i < s.Nodes.Count; i++)
            {
                DoctrineTreeNode n = s.Nodes[i];
                if (n.Rank > 0) inForce.Add(n.Title + " · " + s.Measures(n.Definition, n.Rank) + " · DESDE LA CAMPAÑA " + n.AdoptedCampaign);
            }

            CollectionAssert.AreEqual(inForce, m.InForce, where + " · en vigor");
            if (inForce.Count > 0) Seen.Add(inForce.Count == 1 ? "normas en vigor 1" : "normas en vigor varias");
            var journal = new List<string>();
            for (int i = 0; i < s.Journal.Count; i++) journal.Add(RearPersonnelState.When(s.Journal[i].Minute) + " · " + s.Journal[i].Text);
            CollectionAssert.AreEqual(journal, m.Journal, where + " · diario");
            if (journal.Count > 0) Seen.Add("diario");
            Eq(m.Visible + ":" + m.Branches.Count + ":" + nodes + ":" + inForce.Count + ":" + journal.Count, m.Shape(), where + " · forma");
        }

        private void Node(DoctrineTreeState s, DoctrineTreeNode n, DoctrineTreeNodeRow row, string where)
        {
            DoctrineTreeDefinition d = n.Definition;
            Eq(d.Name, row.Name, where);
            Assert.AreEqual(n.Rank, row.Rank, where);
            Assert.AreEqual(n.Ranks, row.Ranks, where);
            Eq("R" + n.Rank.ToString(CultureInfo.InvariantCulture) + "/" + n.Ranks.ToString(CultureInfo.InvariantCulture), row.RankText, where + " · rango");
            DoctrineTreeStatus status = s.StatusOf(n);
            Assert.AreEqual(status, row.Status, where);
            Assert.AreEqual(n.Ranks > 0 ? (double)n.Rank / n.Ranks : 0, row.Fill, where);
            Assert.AreEqual(n.InheritedRank > 0, row.Inherited, where);
            Eq(n.Rank > 0
                ? "EN VIGOR: " + Measures(s, d, n.Rank) + " · DESDE LA CAMPAÑA " + n.AdoptedCampaign + (n.InheritedRank > 0 ? " · HEREDADA R" + n.InheritedRank : string.Empty)
                : "SIN ADOPTAR", row.CurrentText, where + " · en vigor");
            Seen.Add(n.Rank == 0 ? "sin adoptar" : n.InheritedRank > 0 ? "heredada" : "en vigor");
            Eq(n.Maxed ? string.Empty : "RANGO " + (n.Rank + 1) + ": " + Measures(s, d, n.Rank + 1) + " · " + n.NextCost + " " + s.ItemAbbr, row.NextText, where + " · siguiente");
            var req = new StringBuilder();
            for (int i = 0; i < d.Requires.Count; i++)
            {
                DoctrineTreeNode r = s.Find(d.Requires[i].Node);
                req.Append(req.Length == 0 ? "REQUIERE " : ", ").Append(r != null ? r.Name : d.Requires[i].Node).Append(" R").Append(d.Requires[i].Rank);
            }

            Eq(req.ToString(), row.RequiresText, where + " · requisitos");
            Seen.Add(d.Requires.Count == 0 ? "sin requisitos" : d.Requires.Count == 1 ? "requiere uno" : "requiere dos");
            string detail;
            DoctrineTreeResult can = s.CanAdopt(n, out detail);
            Assert.AreEqual(can == DoctrineTreeResult.Ok, row.CanAdopt, where);
            Eq(row.CanAdopt ? string.Empty : detail, row.AdoptDetail, where + " · motivo");
            if (can != DoctrineTreeResult.Ok) Seen.Add("motivo " + can);
            Eq(n.Maxed ? "COMPLETA" : "ADOPTAR R" + (n.Rank + 1) + " · " + n.NextCost + " " + s.ItemAbbr, row.AdoptLabel, where + " · adoptar");
            string text;
            switch (status)
            {
                case DoctrineTreeStatus.Maxed:
                    text = "RANGOS COMPLETOS";
                    break;
                case DoctrineTreeStatus.Available:
                    text = row.CanAdopt ? "ADOPTABLE" : "ADOPTABLE · " + detail;
                    break;
                case DoctrineTreeStatus.Short:
                    text = "ARCHIVO INSUFICIENTE: FALTAN " + DoctrineTreeState.Number(Math.Ceiling(n.NextCost - s.Held - 1e-9)) + " " + s.ItemAbbr;
                    break;
                default:
                    string missing = s.MissingRequirements(n);
                    text = "REQUIERE " + missing;
                    Seen.Add(missing.Contains(", ") ? "dos requisitos que faltan" : "un requisito que falta");
                    break;
            }

            Eq(text, row.StatusText, where + " · situación");
            Seen.Add("situación " + status + (status == DoctrineTreeStatus.Available ? " " + can : string.Empty));
        }
    }
}