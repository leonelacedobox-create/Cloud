using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
using Retaguardia.Progression.Contracts;
using Retaguardia.Progression.Prestige;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>
    /// Contratos del Alto Mando (0.0.69): catálogo y validador; entrada en servicio y pliego del alba con sus condiciones;
    /// reglas del crédito (ofertas y factor de recompensa) y de la cantidad por jornada; contratos de cifra, de límite y
    /// de entrega con su cumplimiento, su incumplimiento, su recompensa, su penalización y sus medidas; órdenes denegadas
    /// con su causa; rescisión; guardado; legado del crédito con el repliegue y méritos del prestigio; panel de ARCHIVO.
    /// </summary>
    public sealed class ContractTests
    {
        private GameManager _game;
        private ContractState _s;
        private EconomyState _eco;
        private GameCatalog _catalog;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
        }

        [TearDown]
        public void TearDown() => _game?.Dispose();

        private void Create(GameCatalog catalog = null, ulong seed = GameConfig.DefaultSeed)
        {
            _game?.Dispose();
            _catalog = catalog;
            _game = catalog != null ? GameComposition.CreateGame(TestGames.Config(seed), null, catalog) : GameComposition.CreateGame(TestGames.Config(seed));
            _game.Start();
            Bind(_game);
        }

        private void Bind(GameManager game)
        {
            _s = game.Context.Services.Get<ContractState>();
            _eco = game.Context.Services.Get<EconomyState>();
            _tps = game.Config.TicksPerSecond;
            TestGames.NoUpkeep(game);
        }

        // ---------------------------------------------------------------- Utilidades

        private long Now => _game.CurrentTime.TotalSeconds / 60;

        private void Minutes(long minutes) => _game.Step(minutes * _tps);

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private void Count(string key, double amount) => _game.Context.Counters.Add(key, amount);

        private double Held(string item) => _eco.Base.Get(_eco.Catalog.Require(item));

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

        private static string LastLog(GameManager game, string fragment)
        {
            for (int i = game.Log.Count - 1; i >= 0; i--)
            {
                string m = game.Log[i].Message;
                if (m != null && m.Contains(fragment)) return m;
            }

            return string.Empty;
        }

        private double AmountOf(ItemBundle b, string item)
        {
            ItemId id = _eco.Catalog.Require(item);
            for (int i = 0; i < b.Count; i++)
            {
                if (b[i].Item == id) return b[i].Amount;
            }

            return 0;
        }

        private static InMemoryCatalogSource ProjectCopy() => new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));

        private static JsonObject Entry(JsonArray entries, string id)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                JsonObject o = entries[i].AsObject();
                if (o.GetString("id", string.Empty) == id) return o;
            }

            throw new AssertionException("Sin entrada " + id);
        }

        private static GameCatalog Custom(Action<JsonArray> change)
        {
            InMemoryCatalogSource src = ProjectCopy();
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Contracts));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.Contracts, JsonWriter.Write(doc));
            return GameCatalog.Load(src);
        }

        /// <summary>
        /// Catálogo de prueba: pliego a las 06:05 desde la jornada 0 y solo los contratos dados elegibles (sin autorización
        /// ni jornada mínima); los demás quedan fuera por jornada mínima. <paramref name="counters"/> cambia contadores por
        /// otros de prueba que ningún sistema mueve.
        /// </summary>
        private static GameCatalog Only(int credit, string[] ids, params string[] counters)
        {
            return Custom(e =>
            {
                Entry(e, "hcc.office").Set("startDay", 0).Set("pliegoMinute", 365).Set("credit", credit);
                for (int i = 0; i < e.Count; i++)
                {
                    JsonObject o = e[i].AsObject();
                    if (o.GetString("kind", string.Empty) != "Contract") continue;
                    if (ids.Contains(o.GetString("id", string.Empty))) o.Set("minDay", 0).Set("unlock", string.Empty);
                    else o.Set("minDay", 99);
                }

                for (int i = 0; i + 1 < counters.Length; i += 2) Entry(e, counters[i]).Set("counter", counters[i + 1]);
            });
        }

        private static string Rejects(Action<JsonArray> change)
        {
            var ex = Assert.Throws<CatalogException>(() => Custom(change));
            return ex.Message;
        }

        /// <summary>Hasta el minuto siguiente al pliego de prueba (06:05 de la jornada 0).</summary>
        private void ToTestPliego()
        {
            Minutes(365 - Now + 1);
            Assert.AreEqual(0, _s.LastPliegoDay);
        }

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void TheCatalogDefinesTheOfficeThirteenContractsTheMeritsAndTheBoardOrigin()
        {
            Create();
            GameCatalog c = _s.Catalog;
            Assert.IsTrue(c.HasContracts);
            ContractDefinition o = c.ContractOffice;
            Assert.AreEqual("ENLACE DEL ALTO MANDO", o.Name);
            Assert.AreEqual(1, o.StartDay);
            Assert.AreEqual(360, o.PliegoMinute);
            Assert.AreEqual(2, o.Offers);
            Assert.AreEqual(2, o.Slots);
            Assert.AreEqual(50, o.StartCredit);
            CollectionAssert.AreEqual(new[] { 60, 80 }, o.CreditSteps.ToArray());
            Assert.AreEqual(1.5, o.MaxReward, 1e-12);
            Assert.AreEqual(13, c.ContractList.Count);
            Assert.AreEqual(13, c.ContractList.Select(d => d.Abbr).Distinct().Count());
            foreach (ContractBranch b in Enum.GetValues(typeof(ContractBranch))) Assert.GreaterOrEqual(c.ContractList.Count(d => d.Branch == b), 3, b.ToString());
            Assert.AreEqual(6, c.ContractList.Count(d => d.Goal == ContractGoal.Reach));
            Assert.AreEqual(4, c.ContractList.Count(d => d.Goal == ContractGoal.Limit));
            Assert.AreEqual(3, c.ContractList.Count(d => d.Goal == ContractGoal.Deliver));
            Assert.IsTrue(c.ContractList.Where(d => d.Goal == ContractGoal.Deliver).All(d => d.Item.IsValid && d.Counter.Length == 0));
            Assert.IsTrue(c.ContractList.All(d => d.Description.Length > 0 && d.Credit > 0 && d.Penalty > 0 && d.Hours > 0));
            ContractDefinition npa = c.ContractList.First(d => d.Abbr == "NPA");
            Assert.AreEqual(1, npa.FailEffects.Count, "Perder un sector bajo contrato baja la moral.");
            Assert.IsTrue(c.Merits.Any(m => m.Id == "prs.merit.contracts" && m.Counter == ContractState.FulfilledCounter && m.Weight > 0));
            Assert.IsTrue(c.Merits.Any(m => m.Id == "prs.merit.breaches" && m.Counter == ContractState.FailedCounter && m.Weight < 0));
            Assert.IsTrue(c.BoardOrigins.Any(b => b.Prefix == ContractState.SourcePrefix && b.Abbr == "CAM"));
        }

        [Test]
        public void TheValidatorRejectsBrokenContractData()
        {
            StringAssert.Contains("enlace del Alto Mando repetido", Rejects(e => e.Add(JsonReader.ParseObject(JsonWriter.Write(Entry(e, "hcc.office"))).Set("id", "hcc.office2"))));
            StringAssert.Contains("plazas de contrato", Rejects(e => Entry(e, "hcc.office").Set("slots", 5)));
            StringAssert.Contains("escalones de crédito deben ser crecientes", Rejects(e => Entry(e, "hcc.office").Set("creditSteps", new JsonArray().Add(80).Add(60))));
            StringAssert.Contains("abreviatura repetida", Rejects(e => Entry(e, "hcc.log.km").Set("abbr", "PMU")));
            StringAssert.Contains("necesita el ítem", Rejects(e => Entry(e, "hcc.log.fuel").Set("item", string.Empty)));
            StringAssert.Contains("no mide contadores", Rejects(e => Entry(e, "hcc.log.fuel").Set("counter", "prod.rounds")));
            StringAssert.Contains("necesita su contador", Rejects(e => Entry(e, "hcc.log.km").Set("counter", string.Empty)));
            StringAssert.Contains("un límite no crece", Rejects(e => Entry(e, "hcc.fre.kia").Set("growth", 0.1)));
            StringAssert.Contains("debe restar crédito", Rejects(e => Entry(e, "hcc.fre.kia").Set("penalty", 0)));
            StringAssert.Contains("necesitan horas y leyenda", Rejects(e => Entry(e, "hcc.ind.machines").Set("legend", string.Empty)));
            StringAssert.Contains("autorización desconocida", Rejects(e => Entry(e, "hcc.log.km").Set("unlock", "unl.nope")));
        }

        // ---------------------------------------------------------------- Reglas

        [Test]
        public void CreditOpensOffersAndRaisesTheRewardAndAmountsGrowByDay()
        {
            Create();
            Assert.AreEqual(2, _s.OffersFor(50));
            Assert.AreEqual(3, _s.OffersFor(60));
            Assert.AreEqual(4, _s.OffersFor(80));
            Assert.AreEqual(1.0, _s.RewardFactorFor(50), 1e-12);
            Assert.AreEqual(1.25, _s.RewardFactorFor(75), 1e-12);
            Assert.AreEqual(1.5, _s.RewardFactorFor(100), 1e-12);
            Assert.AreEqual(60, _s.NextStep);
            ContractDefinition pmu = _s.Catalog.ContractList.First(d => d.Abbr == "PMU");
            Assert.AreEqual(4000, ContractState.AmountFor(pmu, 1));
            Assert.AreEqual(5600, ContractState.AmountFor(pmu, 5));
            Assert.AreEqual(12000, ContractState.AmountFor(pmu, 40), "Tope de crecimiento ×3.");
            ContractDefinition npa = _s.Catalog.ContractList.First(d => d.Abbr == "NPA");
            Assert.AreEqual(0, ContractState.AmountFor(npa, 30), "Un límite no crece.");
            ItemBundle r = ContractState.RewardOf(pmu, 1.5);
            Assert.AreEqual(2, AmountOf(r, "res.dossiers"), "1 expediente × 1,5 redondea a 2.");
            Assert.AreEqual(6, AmountOf(r, "res.parts"));
            Assert.AreEqual("4 000 CARTUCHOS FABRICADOS EN 48 H", ContractState.GoalText(pmu, 4000));
            Assert.AreEqual("SIN " + npa.Label + " EN 72 H", ContractState.GoalText(npa, 0));
            Assert.AreEqual("12 000", ContractState.Number(12000));
        }

        // ---------------------------------------------------------------- Pliego

        [Test]
        public void TheLinkEntersServiceAndIssuesTheFirstPliegoAtDawnOfDayOne()
        {
            Create();
            Minutes(2);
            Assert.IsTrue(_s.Started);
            string entry = LastLog(_game, "ENLACE DEL ALTO MANDO EN SERVICIO");
            StringAssert.Contains("CRÉDITO ANTE EL ALTO MANDO 50/100", entry);
            StringAssert.Contains("PRIMER PLIEGO D+1 06:00", entry);
            Assert.AreEqual(0, _s.Offers.Count);
            Minutes(1799 - Now);
            Assert.AreEqual(-1, _s.LastPliegoDay, "Aún no es la hora del pliego.");
            Minutes(1);
            Assert.AreEqual(1, _s.LastPliegoDay);
            Assert.AreEqual(1, _s.Pliegos);
            Assert.AreEqual(2, _s.Offers.Count);
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            foreach (ContractOffer o in _s.Offers)
            {
                Assert.LessOrEqual(o.Definition.MinDay, 1, o.Id);
                Assert.IsTrue(o.Definition.Unlock.Length == 0 || unlocks.IsUnlocked(o.Definition.Unlock), o.Id);
                Assert.AreEqual(1800, o.IssuedAt);
                Assert.AreEqual(1800 + 1440, o.ExpiresAt, "La oferta dura hasta el pliego siguiente.");
                Assert.AreEqual(ContractState.AmountFor(o.Definition, 1), o.Amount, 1e-12);
            }

            Assert.Less(_s.Offers[0].Definition.Order, _s.Offers[1].Definition.Order, "En el orden del catálogo.");
            string pliego = LastLog(_game, "PLIEGO DE CONTRATOS DEL ALTO MANDO D+1 06:00");
            StringAssert.Contains("2 CONTRATOS OFRECIDOS: " + _s.Offers[0].Definition.Abbr, pliego);
            StringAssert.Contains("0 EN CURSO DE 2 PLAZAS", pliego);

            var twin = GameComposition.CreateGame(TestGames.Config());
            try
            {
                twin.Start();
                twin.Step((1801 - 360) * (long)_tps);
                ContractState t = twin.Context.Services.Get<ContractState>();
                CollectionAssert.AreEqual(_s.Offers.Select(o => o.Id).ToArray(), t.Offers.Select(o => o.Id).ToArray(), "Sorteo determinista.");
            }
            finally
            {
                twin.Dispose();
            }

            Minutes(1440);
            Assert.AreEqual(2, _s.Pliegos);
            Assert.AreEqual(2, _s.TotalExpired, "Las del pliego anterior se retiran sin aceptar.");
            StringAssert.Contains("2 OFERTAS ANTERIORES RETIRADAS SIN ACEPTAR", LastLog(_game, "PLIEGO DE CONTRATOS DEL ALTO MANDO D+2 06:00"));
        }

        // ---------------------------------------------------------------- Cifra

        [Test]
        public void AReachContractCountsFromAcceptanceAndIsFulfilledWithRewardAndCredit()
        {
            Create(Only(50, new[] { "hcc.ind.rounds", "hcc.log.km" }, "hcc.ind.rounds", "test.rounds", "hcc.log.km", "test.km"));
            ToTestPliego();
            Assert.AreEqual(2, _s.Offers.Count);
            Count("test.rounds", 9000);
            Minutes(1);
            AcceptContractCommand a = Run(new AcceptContractCommand("hcc.ind.rounds"));
            Assert.AreEqual(ContractResult.Ok, a.Result, a.Detail);
            ContractRun run = _s.FindActive("hcc.ind.rounds");
            Assert.IsNotNull(run);
            Assert.AreEqual(1, run.Serial);
            Assert.AreEqual(9000, run.Baseline, 1e-9, "Lo fabricado antes de aceptar no cuenta.");
            Assert.AreEqual(Now + 48 * 60, run.Deadline, 1);
            Assert.AreEqual(1, _s.Offers.Count);
            Assert.AreEqual(1, _game.Context.Counters.Get(ContractState.AcceptedCounter));
            StringAssert.Contains("CONTRATO 1 PMU PEDIDO DE MUNICIÓN DEL EJÉRCITO ACEPTADO: 4 000 CARTUCHOS FABRICADOS EN 48 H", LastLog(_game, "ACEPTADO"));
            Minutes(2);
            Assert.AreEqual(0, run.Progress, 1e-9);
            Count("test.rounds", 2500);
            Minutes(1);
            Assert.AreEqual(2500, run.Progress, 1e-9);
            Assert.AreEqual(0.625, ContractState.Share(run), 1e-9);
            double dossiers = Held("res.dossiers");
            Count("test.rounds", 1500);
            Minutes(1);
            Assert.IsNull(_s.FindActive("hcc.ind.rounds"));
            Assert.AreEqual(1, _s.TotalFulfilled);
            Assert.AreEqual(56, _s.Credit);
            Assert.AreEqual(dossiers + 1, Held("res.dossiers"), 1e-9);
            Assert.AreEqual(1, _game.Context.Counters.Get(ContractState.FulfilledCounter));
            ContractClosure c = _s.Book[0];
            Assert.AreEqual(ContractEnd.Fulfilled, c.End);
            Assert.AreEqual(50, c.CreditBefore);
            Assert.AreEqual(56, c.CreditAfter);
            string log = LastLog(_game, "CUMPLIDO");
            StringAssert.Contains("CONTRATO 1 PMU PEDIDO DE MUNICIÓN DEL EJÉRCITO CUMPLIDO: 4 000 DE 4 000 CARTUCHOS FABRICADOS.", log);
            StringAssert.Contains("RECIBIDO EN BASE CENTRAL: 4 U REPUESTOS, 1 U EXPEDIENTES DE DOCTRINA.", log);
            StringAssert.Contains("CRÉDITO ANTE EL ALTO MANDO 50 → 56.", log);
            Assert.AreEqual(Now - 1 + 24 * 60, _s.ReadyAt("hcc.ind.rounds"), 1, "Enfriamiento de 24 h tras cerrarse.");
            PrestigeState prestige = _game.Context.Services.Get<PrestigeState>();
            Assert.AreEqual(1, prestige.Scores.First(m => m.Id == "prs.merit.contracts").Score, 1e-9, "Cuenta como mérito de la campaña.");
        }

        [Test]
        public void AReachContractFailsAtTheDeadlineAndCostsCredit()
        {
            Create(Only(50, new[] { "hcc.ind.rounds", "hcc.log.km" }, "hcc.ind.rounds", "test.rounds", "hcc.log.km", "test.km"));
            ToTestPliego();
            Assert.AreEqual(ContractResult.Ok, Run(new AcceptContractCommand("hcc.log.km")).Result);
            ContractRun run = _s.FindActive("hcc.log.km");
            Count("test.km", 100);
            Minutes(run.Deadline - Now - 1);
            Assert.IsNotNull(_s.FindActive("hcc.log.km"), "Hasta el minuto del plazo sigue en curso.");
            Minutes(1);
            Assert.IsNull(_s.FindActive("hcc.log.km"));
            Assert.AreEqual(1, _s.TotalFailed);
            Assert.AreEqual(45, _s.Credit);
            Assert.AreEqual(1, _game.Context.Counters.Get(ContractState.FailedCounter));
            StringAssert.Contains("INCUMPLIDO: 100 DE 150 ", LastLog(_game, "INCUMPLIDO"));
            StringAssert.Contains("AL VENCER EL PLAZO.", LastLog(_game, "INCUMPLIDO"));
            Assert.AreEqual(-1, _game.Context.Services.Get<PrestigeState>().Scores.First(m => m.Id == "prs.merit.breaches").Score, 1e-9);
        }

        // ---------------------------------------------------------------- Límite

        [Test]
        public void ALimitContractIsFulfilledAtTheDeadlineAndItsMeasuresLapseOnTime()
        {
            Create(Only(50, new[] { "hcc.ind.machines", "hcc.log.km" }, "hcc.ind.machines", "test.breaks", "hcc.log.km", "test.km"));
            ToTestPliego();
            Assert.AreEqual(ContractResult.Ok, Run(new AcceptContractCommand("hcc.ind.machines")).Result);
            ContractRun run = _s.FindActive("hcc.ind.machines");
            Assert.AreEqual(0, run.Amount);
            Minutes(run.Deadline - Now + 1);
            Assert.IsNull(_s.FindActive("hcc.ind.machines"));
            Assert.AreEqual(1, _s.TotalFulfilled, "Sin averías en el plazo: cumplido al vencer.");
            Assert.AreEqual(55, _s.Credit);
            ContractDefinition d = run.Definition;
            string source = ContractState.SourceOf(d, false);
            CollectionAssert.IsNotEmpty(_game.Context.Modifiers.GetSource(source));
            Assert.AreEqual(1, _s.Measures.Count);
            StringAssert.Contains("EN VIGOR 24 H: CADENCIA DE LAS LÍNEAS +5 %.", LastLog(_game, "PSP PRODUCCIÓN SIN PARADAS CUMPLIDO"));
            Minutes(24 * 60);
            CollectionAssert.IsEmpty(_game.Context.Modifiers.GetSource(source), "La medida vence a las 24 h.");
            Assert.AreEqual(0, _s.Measures.Count);
            StringAssert.Contains("FIN DE LAS MEDIDAS DEL CONTRATO PSP", LastLog(_game, "FIN DE LAS MEDIDAS"));
        }

        [Test]
        public void ALimitContractFailsInTheMinuteItsMarginIsExceededAndItsPenaltyApplies()
        {
            Create(Only(50, new[] { "hcc.fre.hold", "hcc.fre.kia" }, "hcc.fre.hold", "test.falls", "hcc.fre.kia", "test.kia"));
            ToTestPliego();
            Assert.AreEqual(ContractResult.Ok, Run(new AcceptContractCommand("hcc.fre.hold")).Result);
            Assert.AreEqual(ContractResult.Ok, Run(new AcceptContractCommand("hcc.fre.kia")).Result);
            Count("test.kia", 2);
            Minutes(2);
            Assert.IsNotNull(_s.FindActive("hcc.fre.kia"), "Dos bajas entran en el margen.");
            Assert.AreEqual(2.0 / 3, ContractState.Share(_s.FindActive("hcc.fre.kia")), 1e-9, "Barra del margen consumido.");
            Count("test.falls", 1);
            Minutes(1);
            Assert.IsNull(_s.FindActive("hcc.fre.hold"));
            Assert.AreEqual(1, _s.TotalFailed);
            Assert.AreEqual(40, _s.Credit);
            ContractDefinition d = _s.Catalog.ContractList.First(x => x.Id == "hcc.fre.hold");
            CollectionAssert.IsNotEmpty(_game.Context.Modifiers.GetSource(ContractState.SourceOf(d, true)), "La penalización de moral rige.");
            Assert.IsTrue(_s.Measures.Any(m => m.Fail));
            string npa = LastLog(_game, "CONTRATO 1 NPA ");
            StringAssert.Contains(" INCUMPLIDO: 1 ", npa);
            StringAssert.Contains("EN VIGOR 24 H: " + d.FailLegend + ".", npa);
            StringAssert.Contains("CRÉDITO ANTE EL ALTO MANDO 50 → 40.", npa);
            Count("test.kia", 1);
            Minutes(1);
            Assert.IsNull(_s.FindActive("hcc.fre.kia"));
            Assert.AreEqual(2, _s.TotalFailed);
            Assert.AreEqual(35, _s.Credit);
        }

        // ---------------------------------------------------------------- Entrega

        [Test]
        public void DeliveryContractsTakeFromCentralBaseInPartsAndCloseWhenComplete()
        {
            Create(Only(50, new[] { "hcc.log.fuel", "hcc.log.km" }, "hcc.log.km", "test.km"));
            ToTestPliego();
            Assert.AreEqual(ContractResult.Ok, Run(new AcceptContractCommand("hcc.log.fuel")).Result);
            Assert.AreEqual(ContractResult.Ok, Run(new AcceptContractCommand("hcc.log.km")).Result);
            Assert.AreEqual(ContractResult.NotDelivery, Run(new DeliverContractCommand("hcc.log.km")).Result);
            ItemId fuel = _eco.Catalog.Require("res.fuel");
            _eco.Base.SetAmount(fuel, 0);
            Assert.AreEqual(ContractResult.NothingToDeliver, Run(new DeliverContractCommand("hcc.log.fuel")).Result);
            _eco.Base.SetAmount(fuel, 100);
            DeliverContractCommand first = Run(new DeliverContractCommand("hcc.log.fuel"));
            Assert.AreEqual(ContractResult.Ok, first.Result, first.Detail);
            Assert.Greater(first.Delivered, 99);
            Assert.LessOrEqual(first.Delivered, 100);
            ContractRun run = _s.FindActive("hcc.log.fuel");
            Assert.AreEqual(first.Delivered, run.Delivered, 1e-9);
            StringAssert.Contains("ENTREGA DEL CONTRATO 1 ECO", LastLog(_game, "ENTREGA DEL CONTRATO"));
            _eco.Base.SetAmount(fuel, 400);
            double dossiers = Held("res.dossiers");
            DeliverContractCommand second = Run(new DeliverContractCommand("hcc.log.fuel"));
            Assert.AreEqual(ContractResult.Ok, second.Result);
            Assert.AreEqual(300 - first.Delivered, second.Delivered, 1e-9, "Solo lo que falta.");
            Assert.IsNull(_s.FindActive("hcc.log.fuel"), "Completo: cumplido en el acto.");
            Assert.AreEqual(1, _s.TotalFulfilled);
            Assert.AreEqual(dossiers + 1, Held("res.dossiers"), 1e-9);
            Assert.AreEqual(55, _s.Credit);
            Assert.AreEqual(ContractResult.NotActive, Run(new DeliverContractCommand("hcc.log.fuel")).Result);
        }

        // ---------------------------------------------------------------- Órdenes

        [Test]
        public void OrdersAreRefusedWithTheirCauseAndRefusalAndRescissionWork()
        {
            Create(Only(60, new[] { "hcc.ind.rounds", "hcc.log.km", "hcc.ret.research" }, "hcc.ind.rounds", "test.rounds", "hcc.log.km", "test.km", "hcc.ret.research", "test.research"));
            ToTestPliego();
            Assert.AreEqual(3, _s.Offers.Count, "Con crédito 60, una oferta más.");
            Assert.AreEqual(ContractResult.Unknown, Run(new AcceptContractCommand("hcc.nope")).Result);
            Assert.AreEqual(ContractResult.NotOffered, Run(new AcceptContractCommand("hcc.log.fuel")).Result);
            Assert.AreEqual(ContractResult.NotActive, Run(new AbandonContractCommand("hcc.log.km")).Result);
            Assert.AreEqual(ContractResult.Ok, Run(new AcceptContractCommand("hcc.ind.rounds")).Result);
            Assert.AreEqual(ContractResult.Ok, Run(new AcceptContractCommand("hcc.log.km")).Result);
            AcceptContractCommand full = Run(new AcceptContractCommand("hcc.ret.research"));
            Assert.AreEqual(ContractResult.NoSlot, full.Result);
            StringAssert.Contains("SIN PLAZA: 2 CONTRATOS EN CURSO DE 2", full.Detail);
            StringAssert.Contains("ACEPTACIÓN DE CONTRATO DENEGADA: SIN PLAZA", LastLog(_game, "DENEGADA"));
            RefuseContractCommand refuse = Run(new RefuseContractCommand("hcc.ret.research"));
            Assert.AreEqual(ContractResult.Ok, refuse.Result);
            Assert.AreEqual(0, _s.Offers.Count);
            Assert.AreEqual(60, _s.Credit, "Rehusar no cuesta crédito.");
            Assert.AreEqual(1, _s.TotalRefused);
            Assert.Greater(_s.ReadyAt("hcc.ret.research"), 365 + 1440, "No vuelve en el pliego siguiente.");
            AbandonContractCommand ab = Run(new AbandonContractCommand("hcc.log.km"));
            Assert.AreEqual(ContractResult.Ok, ab.Result);
            Assert.AreEqual(1, _s.TotalAbandoned);
            Assert.AreEqual(0, _s.TotalFailed);
            Assert.AreEqual(55, _s.Credit);
            Assert.AreEqual(1, _game.Context.Counters.Get(ContractState.FailedCounter), "Rescindido cuenta como incumplido para el prestigio.");
            Assert.AreEqual(ContractEnd.Abandoned, _s.Book[0].End);
            StringAssert.Contains("RRE ", LastLog(_game, "RESCINDIDO POR EL MANDO"));
            Minutes(1440);
            Assert.AreEqual(1, _s.LastPliegoDay);
            Assert.AreEqual(0, _s.Offers.Count, "PMU en curso y los otros dos en enfriamiento.");
            StringAssert.Contains("SIN CONTRATOS QUE OFRECER", LastLog(_game, "PLIEGO DE CONTRATOS DEL ALTO MANDO D+1"));
        }

        // ---------------------------------------------------------------- Guardado y legado

        [Test]
        public void SaveAndLoadKeepOffersRunsMeasuresAndCredit()
        {
            Create(Only(50, new[] { "hcc.ret.doctrine", "hcc.ind.machines", "hcc.log.km" }, "hcc.ret.doctrine", "test.codified", "hcc.ind.machines", "test.breaks", "hcc.log.km", "test.km"));
            ToTestPliego();
            Assert.AreEqual(2, _s.Offers.Count);
            string first = _s.Offers[0].Id;
            Assert.AreEqual(ContractResult.Ok, Run(new AcceptContractCommand(first)).Result);
            Minutes(1440);
            Assert.AreEqual(1, _s.LastPliegoDay);
            Assert.AreEqual(ContractResult.Ok, Run(new AcceptContractCommand(_s.Offers[0].Id)).Result);
            Count("test.codified", 1);
            Count("test.km", 10);
            Minutes(2);
            Assert.GreaterOrEqual(_s.TotalAccepted, 2);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg, null, _catalog), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                TestGames.NoUpkeep(load.Game);
                ContractState copy = load.Game.Context.Services.Get<ContractState>();
                Assert.AreEqual(_s.Credit, copy.Credit);
                Assert.AreEqual(_s.Offers.Count, copy.Offers.Count);
                Assert.AreEqual(_s.Active.Count, copy.Active.Count);
                Assert.AreEqual(_s.Measures.Count, copy.Measures.Count);
                Assert.AreEqual(_s.Book.Count, copy.Book.Count);
                Assert.AreEqual(_s.Journal[0].Value, copy.Journal[0].Value);
                for (int i = 0; i < _s.Measures.Count; i++) CollectionAssert.IsNotEmpty(load.Game.Context.Modifiers.GetSource(_s.Measures[i].Source), "Medidas en vigor tras cargar.");
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(3 * 1440);
                load.Game.Step(3 * 1440L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                Assert.AreEqual(_s.TotalFulfilled, copy.TotalFulfilled);
                Assert.AreEqual(_s.Credit, copy.Credit);
                Assert.AreEqual(1, CountLog(load.Game, "ENLACE DEL ALTO MANDO EN SERVICIO"), "Al cargar no vuelve a entrar en servicio.");
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void TheCreditPassesTheRegroupWithTheTotalsButNotTheContracts()
        {
            GameCatalog catalog = Only(50, new[] { "hcc.ind.rounds", "hcc.log.km" }, "hcc.ind.rounds", "test.rounds", "hcc.log.km", "test.km");
            Create(catalog);
            ToTestPliego();
            Assert.AreEqual(ContractResult.Ok, Run(new AcceptContractCommand("hcc.ind.rounds")).Result);
            Assert.AreEqual(ContractResult.Ok, Run(new AcceptContractCommand("hcc.log.km")).Result);
            Count("test.rounds", 4000);
            Minutes(1);
            Assert.AreEqual(56, _s.Credit);
            Count(PrestigeState.DaysCounter, 6);
            Count("prod.rounds", 45000);
            Assert.AreEqual(RegroupResult.Ok, Run(new RequestRegroupCommand()).Result);
            RegroupOutcome outcome = RegroupService.Execute(_game, cfg => GameComposition.CreateGame(cfg, null, catalog));
            Assert.IsTrue(outcome.Executed, outcome.Detail);
            _game.Dispose();
            _game = outcome.Game;
            Bind(_game);
            Minutes(1);
            Assert.IsTrue(_s.Started);
            Assert.AreEqual(56, _s.Credit, "El crédito pasa con el repliegue.");
            Assert.AreEqual(1, _s.PastFulfilled);
            Assert.AreEqual(0, _s.PastFailed);
            Assert.AreEqual(1, _s.PastCampaigns);
            Assert.AreEqual(0, _s.Active.Count, "Los contratos en curso no pasan.");
            Assert.AreEqual(0, _s.Offers.Count);
            Assert.AreEqual(0, _s.TotalFulfilled);
            StringAssert.Contains("HEREDADO DE 1 CAMPAÑA (1 CUMPLIDOS, 0 INCUMPLIDOS)", LastLog(_game, "ENLACE DEL ALTO MANDO EN SERVICIO"));
        }

        // ---------------------------------------------------------------- Panel

        [Test]
        public void TheArchivePanelShowsCreditOffersRunsAndTheOrderFeedback()
        {
            Create(Only(50, new[] { "hcc.ind.rounds", "hcc.log.fuel" }, "hcc.ind.rounds", "test.rounds"));
            var m = new ContractModel();
            m.Refresh(_game);
            Assert.IsFalse(m.Visible, "Sin entrar en servicio, el panel no se muestra.");
            Minutes(1);
            m.Refresh(_game);
            Assert.IsTrue(m.Visible);
            Assert.AreEqual(0, m.Offers.Count);
            StringAssert.StartsWith("SIN PLIEGO AÚN. PRÓXIMO PLIEGO D+0 06:05", m.EmptyOffers);
            ToTestPliego();
            m.Refresh(_game);
            Assert.AreEqual("CRÉDITO ANTE EL ALTO MANDO 50/100", m.CreditText);
            Assert.AreEqual(0.5f, m.CreditFill, 1e-6);
            StringAssert.Contains("2 OFERTAS POR PLIEGO (UNA MÁS CON 60) · RECOMPENSA ×1.00 (MÁXIMO ×1.50)", m.CreditDetail);
            Assert.AreEqual("PLIEGO D+0 06:05", m.OffersTitle);
            Assert.AreEqual(2, m.Offers.Count);
            Assert.IsTrue(m.Offers.All(o => o.CanAccept && o.Reason.Length == 0));
            ContractOfferRow pmu = m.Offers.First(o => o.Id == "hcc.ind.rounds");
            Assert.AreEqual("PMU PEDIDO DE MUNICIÓN DEL EJÉRCITO", pmu.Title);
            Assert.AreEqual("INDUSTRIA DE GUERRA", pmu.BranchText);
            Assert.AreEqual("RECOMPENSA: 4 U REPUESTOS, 1 U EXPEDIENTES DE DOCTRINA · CRÉDITO +6", pmu.RewardText);
            Assert.AreEqual("SI SE INCUMPLE: CRÉDITO −8", pmu.PenaltyText);
            Assert.AreEqual("OFERTA HASTA D+1 06:05", pmu.ExpiresText);
            m.Accept(_game, "hcc.ind.rounds");
            Assert.AreEqual("ORDEN CURSADA: ACEPTAR PMU (PEDIDO DE MUNICIÓN DEL EJÉRCITO).", m.Feedback);
            m.Accept(_game, "hcc.log.fuel");
            Minutes(1);
            Count("test.rounds", 1000);
            Minutes(1);
            m.Refresh(_game);
            Assert.AreEqual(0, m.Offers.Count);
            Assert.AreEqual(2, m.Runs.Count);
            ContractRunRow r = m.Runs.First(x => x.Id == "hcc.ind.rounds");
            Assert.AreEqual(0.25f, r.Fill, 1e-6);
            Assert.AreEqual("1 000 DE 4 000 CARTUCHOS FABRICADOS", r.ProgressText);
            StringAssert.Contains("QUEDAN 47 H", r.DeadlineText);
            Assert.IsFalse(r.Delivery);
            ContractRunRow eco = m.Runs.First(x => x.Id == "hcc.log.fuel");
            Assert.IsTrue(eco.Delivery);
            StringAssert.StartsWith("ENTREGAR (", eco.DeliverLabel);
            Assert.AreEqual("PLAZAS DE CONTRATO: 2 EN CURSO DE 2", m.SlotsText);
            Assert.Greater(m.Journal.Count, 2);
            Assert.AreEqual(0, m.Book.Count);
        }

        [Test]
        public void TheContractPanelKeepsWhatItComposedUntilBaseCentralChanges()
        {
            Create(Only(50, new[] { "hcc.ind.rounds", "hcc.log.fuel" }, "hcc.ind.rounds", "test.rounds"));
            var model = new ContractModel();
            Minutes(1);
            ToTestPliego();
            model.Accept(_game, "hcc.log.fuel");
            Minutes(1);
            model.Refresh(_game);
            string credit = model.CreditText, label = model.Runs.Single(x => x.Id == "hcc.log.fuel").DeliverLabel;
            model.Refresh(_game);
            Assert.AreSame(credit, model.CreditText, "Sin ciclo ni orden de por medio, el panel conserva lo que compuso.");
            Assert.AreSame(label, model.Runs.Single(x => x.Id == "hcc.log.fuel").DeliverLabel);

            // Un artículo que la oficina no lee no la recompone.
            _eco.Base.Add(_eco.Catalog.Require("res.brass"), 5);
            model.Refresh(_game);
            Assert.AreSame(credit, model.CreditText, "Lo que no se leyó al componer no cuenta.");

            // El combustible de Base Central cambia fuera del minuto: la entrega lo sigue.
            _eco.Base.SetAmount(_eco.Catalog.Require("res.fuel"), 37);
            model.Refresh(_game);
            StringAssert.EndsWith("DE 37 EN BASE CENTRAL)", model.Runs.Single(x => x.Id == "hcc.log.fuel").DeliverLabel);
        }

        // ---------------------------------------------------------------- Textos compuestos (0.0.96)

        [Test]
        public void TheComposedContractTextsSayWhatTheStringsSaid()
        {
            Create();
            var t = new TextComposer(64);
            double[] values =
            {
                0, -0.0, 1e-10, -1e-10, 0.04, 0.05, 0.96, 1, 2.5, 12.25, 999, 999.4, 999.5, 999.9999999999, 1000, 1000.0000000001, 1000.4, 1234.5, 4000,
                12345.67, 99999.95, 100000, 999999, 1000000, 1001001, 1234567, 1e12 + 7, 999999999999999, 1e15, 1234567890123456, 4503599627370497, 9007199254740993, 1e20, -1, -999, -1000, -1234, -1000001,
                -1234567.8, -1e15, -1234567890123456, double.NaN, double.PositiveInfinity, double.NegativeInfinity, double.MaxValue, double.Epsilon,
            };
            foreach (double v in values)
            {
                Assert.AreEqual("·" + ContractState.Number(v), ContractState.AddNumber(t.Begin().Add('·'), v).ToString(), "cifra " + v.ToString("R", CultureInfo.InvariantCulture));
            }

            var random = new Random(91);
            for (int i = 0; i < 4000; i++)
            {
                double v = Math.Floor(random.NextDouble() * Math.Pow(10, random.Next(0, 16)));
                if (random.Next(3) == 0) v += random.Next(1, 10) / 10.0;
                if (random.Next(4) == 0) v = -v;
                Assert.AreEqual(ContractState.Number(v), ContractState.AddNumber(t.Begin(), v).ToString(), "cifra " + v.ToString("R", CultureInfo.InvariantCulture));
            }

            for (long minutes = 0; minutes < 3 * 1440; minutes++) Assert.AreEqual("·" + ContractModel.Span(minutes), ContractModel.AddSpan(t.Begin().Add('·'), minutes).ToString());
            Assert.AreEqual(ContractModel.Span(123456789), ContractModel.AddSpan(t.Begin(), 123456789).ToString());

            double[] amounts = { 0, 1, 2.5, 3, 150, 1000, 4000, 12500 };
            double[] factors = { 0, 0.004, 0.5, 1, 1.25, 1.37, 1.5, 3 };
            int contracts = 0, effects = 0, failEffects = 0;
            foreach (ContractDefinition d in _s.Catalog.ContractList.Where(x => x.Kind == ContractKind.Contract))
            {
                contracts++;
                if (d.Effects.Count > 0) effects++;
                if (d.FailEffects.Count > 0) failEffects++;
                foreach (double a in amounts) Assert.AreEqual("X" + ContractState.GoalText(d, a), ContractState.AddGoalText(t.Begin().Add('X'), d, a).ToString(), d.Id + " · " + a);
                foreach (double f in factors)
                {
                    Assert.AreEqual(_s.RewardText(d, f), _s.AddRewardText(t.Begin(), d, f).ToString(), d.Id + " · ×" + f);
                    Assert.AreEqual("RECOMPENSA: " + _s.RewardText(d, f), _s.AddRewardText(t.Begin().Add("RECOMPENSA: "), d, f).ToString(), d.Id + " · ×" + f);
                }

                Assert.AreEqual("SI: " + ContractState.PenaltyText(d), ContractState.AddPenaltyText(t.Begin().Add("SI: "), d).ToString(), d.Id);
            }

            Assert.AreEqual(13, contracts);
            Assert.Greater(effects, 0);
            Assert.Greater(failEffects, 0);
            ContractDefinition any = _s.Catalog.ContractList.First(x => x.Kind == ContractKind.Contract);
            Assert.Throws<ArgumentNullException>(() => ContractState.AddNumber(null, 1));
            Assert.Throws<ArgumentNullException>(() => ContractState.AddGoalText(null, any, 1));
            Assert.Throws<ArgumentNullException>(() => _s.AddRewardText(null, any, 1));
            Assert.Throws<ArgumentNullException>(() => ContractState.AddPenaltyText(null, any));
            Assert.Throws<ArgumentNullException>(() => ContractState.AddProgressText(null, null));
            Assert.Throws<ArgumentNullException>(() => _s.CanAccept(any.Id, (TextComposer)null));
            Assert.Throws<ArgumentNullException>(() => _s.CanDeliver(any.Id, (TextComposer)null));
            Assert.Throws<ArgumentNullException>(() => ContractModel.AddSpan(null, 5));

            // Sin artículos en la recompensa, la medida abre el texto sin separador delante.
            Create(Custom(e => Entry(e, "hcc.ind.machines").Set("reward", new JsonArray())));
            ContractDefinition bare = _s.Catalog.ContractList.First(x => x.Id == "hcc.ind.machines");
            Assert.IsTrue(bare.Reward.IsEmpty);
            Assert.Greater(bare.Effects.Count, 0);
            Assert.AreEqual("RECOMPENSA: " + _s.RewardText(bare, 1.2), _s.AddRewardText(t.Begin().Add("RECOMPENSA: "), bare, 1.2).ToString());
            StringAssert.StartsWith("RECOMPENSA: " + bare.Legend, t.ToString());

            // La penalización dice sus propias horas, aunque en el catálogo coincidan con las de la medida.
            Create(Custom(e => Entry(e, "hcc.fre.hold").Set("failHours", 12)));
            ContractDefinition hold = _s.Catalog.ContractList.First(x => x.Id == "hcc.fre.hold");
            Assert.AreEqual(12, hold.FailHours);
            Assert.AreNotEqual(hold.FailHours, hold.EffectHours);
            Assert.AreEqual("PENA " + ContractState.PenaltyText(hold), ContractState.AddPenaltyText(t.Begin().Add("PENA "), hold).ToString());
            StringAssert.EndsWith(" DURANTE 12 H", t.ToString());
        }

        [Test]
        public void TheContractPanelComposesWhatItShowedAndKeepsTheStringsThatSayTheSame()
        {
            var seen = new HashSet<string>();
            int checks = 0, kept = 0, shifted = 0, reused = 0;
            void Total(ContractPanelCheck done)
            {
                checks += done.Checks;
                kept += done.Kept;
                shifted += done.Shifted;
                reused += done.Reused;
            }

            void Over(ContractPanelCheck c, long minutes, long every, string where)
            {
                for (long left = minutes; left > 0; left -= every)
                {
                    Minutes(Math.Min(every, left));
                    c.Check(_game, where + " · " + Now);
                }
            }

            // Cifra, entrega y límite con dos plazas: la tercera oferta sin plaza, la entrega sin existencias y con decimales, el
            // plazo que se acerca, el cumplido con lo recibido, el incumplido al vencer, la medida del límite y los pliegos que siguen.
            Create(Only(60, new[] { "hcc.ind.rounds", "hcc.log.fuel", "hcc.ind.machines" }, "hcc.ind.rounds", "test.rounds", "hcc.ind.machines", "test.breaks"));
            var check = new ContractPanelCheck(seen);
            check.Check(_game, "antes del servicio");
            Minutes(1);
            check.Check(_game, "en servicio sin pliego");
            ToTestPliego();
            check.Check(_game, "pliego");
            Assert.AreEqual(3, check.Model.Offers.Count);
            Assert.AreEqual(ContractResult.Ok, Run(new AcceptContractCommand("hcc.ind.rounds")).Result);
            check.Check(_game, "una plaza");
            Assert.AreEqual(ContractResult.Ok, Run(new AcceptContractCommand("hcc.log.fuel")).Result);
            check.Check(_game, "sin plaza");
            StringAssert.StartsWith("SIN PLAZA: 2 CONTRATOS EN CURSO DE 2", check.Model.Offers.Single().Reason);
            ItemId fuel = _eco.Catalog.Require("res.fuel");
            _eco.Base.SetAmount(fuel, 0);
            check.Check(_game, "sin combustible");
            Assert.AreEqual("ENTREGAR (0 DE 0 EN BASE CENTRAL)", check.Model.Runs.Single(x => x.Id == "hcc.log.fuel").DeliverLabel);
            _eco.Base.SetAmount(fuel, 1000);
            check.Check(_game, "más combustible del que falta");
            Assert.Greater(Held("res.fuel"), 300, "Más de lo que falta por entregar.");
            StringAssert.StartsWith("ENTREGAR (300 DE ", check.Model.Runs.Single(x => x.Id == "hcc.log.fuel").DeliverLabel);
            _eco.Base.SetAmount(fuel, 37.5);
            check.Check(_game, "combustible con decimales");
            Count("test.rounds", 1234.5);
            Minutes(1);
            check.Check(_game, "progreso con decimales");
            Assert.AreEqual("1234.5 DE 4 000 CARTUCHOS FABRICADOS", check.Model.Runs.Single(x => x.Id == "hcc.ind.rounds").ProgressText);
            Assert.AreEqual(ContractResult.Ok, Run(new DeliverContractCommand("hcc.log.fuel")).Result);
            check.Check(_game, "entrega");
            Count("test.rounds", 3000);
            Minutes(1);
            check.Check(_game, "cumplido");
            Assert.AreEqual(1, check.Model.Book.Count);
            Assert.AreEqual(ContractResult.Ok, Run(new AcceptContractCommand("hcc.ind.machines")).Result);
            check.Check(_game, "límite");
            long fuelDeadline = _s.FindActive("hcc.log.fuel").Deadline, spaDeadline = _s.FindActive("hcc.ind.machines").Deadline;
            Assert.Greater(spaDeadline, fuelDeadline);
            Over(check, fuelDeadline - Now - 30, 47, "hacia el plazo");
            check.Check(_game, "media hora");
            StringAssert.Contains("QUEDAN 30 MIN", check.Model.Runs.Single(x => x.Id == "hcc.log.fuel").DeadlineText);
            Over(check, 31, 1, "plazo");
            Assert.IsNull(_s.FindActive("hcc.log.fuel"), "Incumplido al vencer.");
            Over(check, spaDeadline - Now + 1, 53, "al vencer el límite");
            Assert.AreEqual(1, check.Model.Measures.Count);
            for (int day = 0; day < 5; day++)
            {
                Over(check, 1440, 97, "jornada " + day);
                if (_s.Offers.Count == 0 || _s.FreeSlots == 0) continue;
                string id = _s.Offers[0].Id;
                check.Model.Accept(_game, id);
                Minutes(1);
                check.Check(_game, "aceptado " + id);
                check.Model.Abandon(_game, id);
                Minutes(1);
                check.Check(_game, "rescindido " + id);
            }

            Assert.AreEqual(ContractState.MaxJournal, check.Model.Journal.Count, "El diario llega a su tope.");
            Total(check);

            // Un límite con margen y su penalización en vigor.
            Create(Only(50, new[] { "hcc.fre.hold", "hcc.fre.kia" }, "hcc.fre.hold", "test.falls", "hcc.fre.kia", "test.kia"));
            check = new ContractPanelCheck(seen);
            Minutes(1);
            ToTestPliego();
            check.Check(_game, "pliego del frente");
            Assert.AreEqual(ContractResult.Ok, Run(new AcceptContractCommand("hcc.fre.hold")).Result);
            Assert.AreEqual(ContractResult.Ok, Run(new AcceptContractCommand("hcc.fre.kia")).Result);
            check.Check(_game, "dos límites");
            Count("test.kia", 2);
            Minutes(1);
            check.Check(_game, "margen consumido");
            Count("test.falls", 1);
            Minutes(1);
            check.Check(_game, "penalización");
            Assert.IsTrue(check.Model.Measures.Any(x => x.Fail));
            Over(check, 180, 29, "con la penalización");
            Total(check);

            // El crédito que pasa con el repliegue, con el mismo panel: el libro y el diario vuelven a empezar.
            GameCatalog catalog = Only(50, new[] { "hcc.ind.rounds", "hcc.log.km" }, "hcc.ind.rounds", "test.rounds", "hcc.log.km", "test.km");
            Create(catalog);
            check = new ContractPanelCheck(seen);
            ToTestPliego();
            Assert.AreEqual(ContractResult.Ok, Run(new AcceptContractCommand("hcc.ind.rounds")).Result);
            Count("test.rounds", 4000);
            Minutes(1);
            check.Check(_game, "antes del repliegue");
            int journal = check.Model.Journal.Count;
            Assert.AreEqual(1, check.Model.Book.Count);
            Count(PrestigeState.DaysCounter, 6);
            Count("prod.rounds", 45000);
            Assert.AreEqual(RegroupResult.Ok, Run(new RequestRegroupCommand()).Result);
            RegroupOutcome outcome = RegroupService.Execute(_game, cfg => GameComposition.CreateGame(cfg, null, catalog));
            Assert.IsTrue(outcome.Executed, outcome.Detail);
            _game.Dispose();
            _game = outcome.Game;
            Bind(_game);
            Minutes(1);
            check.Check(_game, "tras el repliegue");
            Assert.AreEqual(0, check.Model.Book.Count);
            Assert.Less(check.Model.Journal.Count, journal);
            StringAssert.StartsWith("CAMPAÑAS ANTERIORES: 1 · 1 CUMPLIDOS · 0 INCUMPLIDOS", check.Model.LegacyText);
            Over(check, 400, 41, "campaña siguiente");
            Total(check);

            // Crédito al máximo: sin escalón siguiente y con la recompensa tope.
            Create(Only(100, new[] { "hcc.ind.rounds", "hcc.log.km" }, "hcc.ind.rounds", "test.rounds", "hcc.log.km", "test.km"));
            check = new ContractPanelCheck(seen);
            ToTestPliego();
            check.Check(_game, "crédito tope");
            Assert.AreEqual(ContractResult.Ok, Run(new AcceptContractCommand("hcc.ind.rounds")).Result);
            check.Check(_game, "crédito tope con contrato");
            StringAssert.Contains("2 U EXPEDIENTES DE DOCTRINA", check.Model.Runs.Single().RewardText, "Al ×1.50, un expediente da dos.");

            // Rescindir otro baja el crédito: el contrato en curso conserva el factor con que se aceptó.
            Assert.AreEqual(ContractResult.Ok, Run(new AcceptContractCommand("hcc.log.km")).Result);
            check.Model.Abandon(_game, "hcc.log.km");
            Minutes(1);
            check.Check(_game, "crédito bajo el tope con el contrato de antes");
            Assert.Less(_s.Credit, 100);
            StringAssert.Contains("2 U EXPEDIENTES DE DOCTRINA", check.Model.Runs.Single().RewardText);
            Total(check);

            string[] required =
            {
                "oculto", "sin pliego", "ofertas", "sin ofertas", "oferta sin plaza", "cifra", "entrega", "límite", "entrega sin existencias",
                "existencias con decimales", "progreso con decimales", "millares", "urgente", "minutos", "horas", "medida", "penalización", "cumplido",
                "incumplido", "rescindido", "recibido", "sin recibir", "legado", "sin legado", "bajo el máximo", "en el máximo", "con siguiente",
                "sin siguiente", "libro desplazado", "diario desplazado", "aceptar Closed", "aceptar Unknown", "aceptar NotOffered", "aceptar NoSlot",
                "aceptar Ok", "entregar Closed", "entregar NotActive", "entregar NotDelivery", "entregar NothingToDeliver", "entregar Ok",
            };
            foreach (string r in required) Assert.IsTrue(seen.Contains(r), "Sin pasar por «" + r + "»: " + string.Join(", ", seen.OrderBy(x => x)));
            Assert.Greater(checks, 100);
            Assert.Greater(kept, 1000, "Lo que dice lo mismo conserva su cadena.");
            Assert.Greater(shifted, 20, "Las líneas del libro y del diario bajan de fila con su cadena.");
            Assert.Greater(reused, 100, "Las filas se reutilizan.");
        }

        [Test]
        public void TheContractPanelRecomposesWithoutAllocatingWhenWhatItSaysHoldsStill()
        {
            Create(Only(60, new[] { "hcc.ind.rounds", "hcc.log.fuel", "hcc.ind.machines" }, "hcc.ind.rounds", "test.rounds", "hcc.ind.machines", "test.breaks"));
            var model = new ContractModel();
            void HoldsStill(string where)
            {
                model.Refresh(_game);
                model.Refresh(_game);
                Dictionary<string, string> before = PanelTexts.Of(model, 4);
                List<object> rows = model.Offers.Cast<object>().Concat(model.Runs).Concat(model.Measures).ToList();
                int compositions = model.Compositions;
                long bytes = 0;
                for (int i = 0; i < 200; i++)
                {
                    _s.Touch();
                    long start = GC.GetAllocatedBytesForCurrentThread();
                    model.Refresh(_game);
                    bytes += GC.GetAllocatedBytesForCurrentThread() - start;
                }

                Assert.AreEqual(compositions + 200, model.Compositions, where + ": recompone en cada refresco.");
                Dictionary<string, string> now = PanelTexts.Of(model, 4);
                Assert.AreEqual(before.Count, now.Count, where);
                foreach (KeyValuePair<string, string> text in before) Assert.AreSame(text.Value, now[text.Key], where + " · " + text.Key);
                CollectionAssert.AreEqual(rows, model.Offers.Cast<object>().Concat(model.Runs).Concat(model.Measures).ToList(), where + ": las mismas filas.");
                Assert.Less(bytes, 64, where + ": sin reservas al recomponer lo que dice lo mismo: " + bytes + " B en 200 recomposiciones.");
            }

            Minutes(1);
            HoldsStill("sin pliego");
            ToTestPliego();
            HoldsStill("con tres ofertas");
            Assert.AreEqual(ContractResult.Ok, Run(new AcceptContractCommand("hcc.ind.rounds")).Result);
            Assert.AreEqual(ContractResult.Ok, Run(new AcceptContractCommand("hcc.log.fuel")).Result);
            Count("test.rounds", 1234.5);
            _eco.Base.SetAmount(_eco.Catalog.Require("res.fuel"), 37.5);
            Minutes(1);
            HoldsStill("con contratos en curso y una oferta sin plaza");
            Assert.AreEqual(ContractResult.Ok, Run(new DeliverContractCommand("hcc.log.fuel")).Result);
            Count("test.rounds", 3000);
            Minutes(1);
            Assert.AreEqual(ContractResult.Ok, Run(new AcceptContractCommand("hcc.ind.machines")).Result);
            Minutes(48 * 60);
            Assert.AreEqual(1, _s.Measures.Count);
            HoldsStill("con la medida, el libro y el diario");
        }
    }

    /// <summary>
    /// Comprobación del panel de contratos al recomponer (0.0.96): dice lo mismo que un panel recién creado y que las cadenas de
    /// antes, conserva la cadena de lo que dice lo mismo, reutiliza las filas, y la línea del libro o del diario que baja de fila
    /// sigue siendo la misma cadena. De paso, las órdenes con el motivo compuesto responden como las de la cadena.
    /// </summary>
    internal sealed class ContractPanelCheck
    {
        private Dictionary<string, string> _last;
        private readonly List<string> _book = new List<string>();
        private readonly List<string> _journal = new List<string>();
        private readonly List<ContractOfferRow> _offers = new List<ContractOfferRow>();
        private readonly List<ContractRunRow> _runs = new List<ContractRunRow>();
        private readonly List<ContractMeasureRow> _measures = new List<ContractMeasureRow>();
        private readonly TextComposer _detail = new TextComposer(64);
        public int Checks;
        public int Kept;
        public int Changed;
        public int Shifted;
        public int Reused;
        public readonly HashSet<string> Seen;

        public ContractPanelCheck(HashSet<string> seen) => Seen = seen;

        public ContractModel Model { get; } = new ContractModel();

        public void Check(GameManager game, string where)
        {
            Model.Refresh(game);
            var fresh = new ContractModel();
            fresh.Refresh(game);
            Assert.AreEqual(fresh.Visible, Model.Visible, where);
            ContractState s = game.Context.Services.Get<ContractState>();
            Orders(s, where);
            if (!Model.Visible)
            {
                Seen.Add("oculto");
                _last = null;
                return;
            }

            Dictionary<string, string> now = Texts(Model);
            PanelTexts.AreEqual(Texts(fresh), now, where + " (recién creado) ");
            AsBefore(s, where);
            PanelTexts.Kept(_last, now, where + " ", ref Kept, ref Changed);
            Lines(_book, Model.Book, where + " · libro", "libro desplazado");
            Lines(_journal, Model.Journal, where + " · diario", "diario desplazado");
            Rows(_offers, Model.Offers, where + " · ofertas");
            Rows(_runs, Model.Runs, where + " · en curso");
            Rows(_measures, Model.Measures, where + " · medidas");
            _last = now;
            Checks++;
        }

        private static Dictionary<string, string> Texts(ContractModel model)
        {
            Dictionary<string, string> texts = PanelTexts.Of(model, 4);
            texts.Remove(".Feedback");
            texts.Remove("Feedback");
            return texts;
        }

        private void Lines(List<string> before, IReadOnlyList<string> now, string where, string moved)
        {
            for (int i = 0; i < now.Count; i++)
            {
                bool equal = false, same = false, elsewhere = false;
                for (int j = 0; j < before.Count; j++)
                {
                    if (before[j] != now[i]) continue;
                    equal = true;
                    if (!ReferenceEquals(before[j], now[i])) continue;
                    same = true;
                    elsewhere = j != i;
                }

                if (!equal) continue;
                Assert.IsTrue(same, where + " [" + i + "]: la línea que ya estaba conserva su cadena: " + now[i]);
                if (elsewhere)
                {
                    Shifted++;
                    Seen.Add(moved);
                }
            }

            before.Clear();
            for (int i = 0; i < now.Count; i++) before.Add(now[i]);
        }

        private void Rows<T>(List<T> before, IReadOnlyList<T> now, string where) where T : class
        {
            for (int i = 0; i < before.Count && i < now.Count; i++)
            {
                Assert.AreSame(before[i], now[i], where + " [" + i + "]: la fila se reutiliza.");
                Reused++;
            }

            before.Clear();
            for (int i = 0; i < now.Count; i++) before.Add(now[i]);
        }

        private void Orders(ContractState s, string where)
        {
            foreach (string id in s.Catalog.ContractList.Select(x => x.Id).Concat(new[] { "hcc.nope" }))
            {
                string detail;
                ContractResult accept = s.CanAccept(id, out detail);
                Assert.AreEqual(accept, s.CanAccept(id, _detail.Begin()), where + " · aceptar " + id);
                Assert.AreEqual(detail, _detail.ToString(), where + " · aceptar " + id);
                Seen.Add("aceptar " + accept);
                ContractResult deliver = s.CanDeliver(id, out detail);
                Assert.AreEqual(deliver, s.CanDeliver(id, _detail.Begin()), where + " · entregar " + id);
                Assert.AreEqual(detail, _detail.ToString(), where + " · entregar " + id);
                Seen.Add("entregar " + deliver);
            }
        }

        private static void Eq(string old, string now, string where) => Assert.AreEqual(old, now, where);

        /// <summary>Las cadenas del panel antes de componerlas (0.0.90), tal cual.</summary>
        private void AsBefore(ContractState s, string where)
        {
            ContractModel m = Model;
            long now = Math.Max(0, s.Now);
            Eq("CRÉDITO ANTE EL ALTO MANDO " + s.Credit + "/100", m.CreditText, where + " · crédito");
            Assert.AreEqual(s.Credit / 100f, m.CreditFill, where);
            int next = s.NextStep;
            Eq(s.OfferCount + " OFERTAS POR PLIEGO" + (next > 0 ? " (UNA MÁS CON " + next + ")" : string.Empty) + " · RECOMPENSA ×"
               + s.RewardFactor.ToString("0.00", CultureInfo.InvariantCulture) + (s.RewardFactor < s.Office.MaxReward - 1e-9 ? " (MÁXIMO ×" + s.Office.MaxReward.ToString("0.00", CultureInfo.InvariantCulture) + ")" : string.Empty),
                m.CreditDetail, where + " · detalle del crédito");
            Seen.Add(next > 0 ? "con siguiente" : "sin siguiente");
            Seen.Add(s.RewardFactor < s.Office.MaxReward - 1e-9 ? "bajo el máximo" : "en el máximo");
            Eq("PLAZAS DE CONTRATO: " + s.Active.Count + " EN CURSO DE " + s.Slots, m.SlotsText, where + " · plazas");
            Eq("PRÓXIMO PLIEGO " + RearPersonnelState.When(s.NextPliego(now)), m.PliegoText, where + " · pliego");
            Eq(s.PastCampaigns > 0
                ? "CAMPAÑAS ANTERIORES: " + s.PastCampaigns + " · " + s.PastFulfilled + " CUMPLIDOS · " + s.PastFailed + " INCUMPLIDOS. EL CRÉDITO PASA CON EL REPLIEGUE"
                : "EL CRÉDITO PASA CON EL REPLIEGUE; OFERTAS, CONTRATOS EN CURSO Y MEDIDAS NO", m.LegacyText, where + " · legado");
            Seen.Add(s.PastCampaigns > 0 ? "legado" : "sin legado");
            Eq("PLIEGOS " + s.Pliegos + " · OFRECIDOS " + s.TotalOffered + " · ACEPTADOS " + s.TotalAccepted + " · REHUSADOS " + s.TotalRefused
               + " · RETIRADOS " + s.TotalExpired + " · CUMPLIDOS " + s.TotalFulfilled + " · INCUMPLIDOS " + s.TotalFailed + " · RESCINDIDOS " + s.TotalAbandoned, m.TotalsText, where + " · totales");
            Eq(s.LastPliegoDay >= 0 ? "PLIEGO " + RearPersonnelState.When(s.LastPliegoDay * 1440L + s.Office.PliegoMinute) : "PLIEGO EN VIGOR", m.OffersTitle, where + " · título");
            Eq(s.LastPliegoDay < 0 ? "SIN PLIEGO AÚN. " + m.PliegoText : "SIN OFERTAS PENDIENTES EN EL PLIEGO EN VIGOR. " + m.PliegoText, m.EmptyOffers, where + " · sin ofertas");
            if (s.LastPliegoDay < 0) Seen.Add("sin pliego");
            else Seen.Add(s.Offers.Count > 0 ? "ofertas" : "sin ofertas");

            Assert.AreEqual(s.Offers.Count, m.Offers.Count, where);
            for (int i = 0; i < s.Offers.Count; i++)
            {
                ContractOffer o = s.Offers[i];
                ContractDefinition d = o.Definition;
                ContractOfferRow row = m.Offers[i];
                string at = where + " · oferta " + o.Id;
                string reason;
                bool ok = s.CanAccept(o.Id, out reason) == ContractResult.Ok;
                Eq(o.Id, row.Id, at);
                Eq(d.Abbr + " " + d.Name, row.Title, at);
                Eq(ContractModel.BranchName(d.Branch), row.BranchText, at);
                Eq(ContractState.GoalText(d, o.Amount), row.GoalText, at);
                Eq("RECOMPENSA: " + s.RewardText(d, s.RewardFactor) + " · CRÉDITO +" + d.Credit, row.RewardText, at);
                Eq("SI SE INCUMPLE: " + ContractState.PenaltyText(d), row.PenaltyText, at);
                Eq("OFERTA HASTA " + RearPersonnelState.When(o.ExpiresAt), row.ExpiresText, at);
                Eq(d.Description, row.Description, at);
                Assert.AreEqual(ok, row.CanAccept, at);
                Eq(ok ? string.Empty : reason, row.Reason, at);
                if (!ok) Seen.Add("oferta sin plaza");
                if (o.Amount >= 1000) Seen.Add("millares");
            }

            Assert.AreEqual(s.Active.Count, m.Runs.Count, where);
            for (int i = 0; i < s.Active.Count; i++)
            {
                ContractRun r = s.Active[i];
                ContractDefinition d = r.Definition;
                ContractRunRow row = m.Runs[i];
                string at = where + " · en curso " + r.Id;
                long left = Math.Max(0, r.Deadline - now);
                bool delivery = d.Goal == ContractGoal.Deliver;
                double held = delivery ? s.Economy.Base.Get(d.Item) : 0;
                string ignored;
                Eq(r.Id, row.Id, at);
                Eq("CONTRATO " + r.Serial + " · " + d.Abbr + " " + d.Name, row.Title, at);
                Eq(ContractState.GoalText(d, r.Amount), row.GoalText, at);
                Eq(ContractState.ProgressText(r), row.ProgressText, at);
                Assert.AreEqual((float)ContractState.Share(r), row.Fill, at);
                Eq("PLAZO " + RearPersonnelState.When(r.Deadline) + " · QUEDAN " + ContractModel.Span(left) + (d.Goal == ContractGoal.Limit ? " · SE CUMPLE AL VENCER" : string.Empty), row.DeadlineText, at);
                Eq("RECOMPENSA: " + s.RewardText(d, r.RewardFactor), row.RewardText, at);
                Eq("SI SE INCUMPLE: " + ContractState.PenaltyText(d), row.PenaltyText, at);
                Assert.AreEqual(d.Goal == ContractGoal.Limit, row.Limit, at);
                Assert.AreEqual(d.Goal != ContractGoal.Limit && left < 12 * 60, row.Urgent, at);
                Assert.AreEqual(delivery, row.Delivery, at);
                Assert.AreEqual(delivery && s.CanDeliver(r.Id, out ignored) == ContractResult.Ok, row.CanDeliver, at);
                Eq(delivery ? "ENTREGAR (" + ContractState.Number(Math.Min(held, r.Amount - r.Delivered)) + " DE " + ContractState.Number(held) + " EN BASE CENTRAL)" : string.Empty, row.DeliverLabel, at);
                Seen.Add(d.Goal == ContractGoal.Limit ? "límite" : delivery ? "entrega" : "cifra");
                if (delivery && !row.CanDeliver) Seen.Add("entrega sin existencias");
                if (delivery && Math.Abs(held - Math.Round(held)) > 1e-9) Seen.Add("existencias con decimales");
                if (Math.Abs(r.Progress - Math.Round(r.Progress)) > 1e-9) Seen.Add("progreso con decimales");
                if (r.Amount >= 1000) Seen.Add("millares");
                if (row.Urgent) Seen.Add("urgente");
                Seen.Add(left < 60 ? "minutos" : "horas");
            }

            Assert.AreEqual(s.Measures.Count, m.Measures.Count, where);
            for (int i = 0; i < s.Measures.Count; i++)
            {
                ContractMeasure x = s.Measures[i];
                Eq(x.Definition.Abbr + (x.Fail ? " · PENALIZACIÓN: " : " · ") + x.Legend + " HASTA " + RearPersonnelState.When(x.Until), m.Measures[i].Text, where + " · medida");
                Assert.AreEqual(x.Fail, m.Measures[i].Fail, where);
                Seen.Add(x.Fail ? "penalización" : "medida");
            }

            Assert.AreEqual(s.Book.Count, m.Book.Count, where);
            for (int i = 0; i < s.Book.Count; i++)
            {
                ContractClosure c = s.Book[i];
                string end = c.End == ContractEnd.Fulfilled ? "CUMPLIDO" : c.End == ContractEnd.Failed ? "INCUMPLIDO" : "RESCINDIDO";
                Eq(RearPersonnelState.When(c.Minute) + " · CONTRATO " + c.Serial + " " + c.Abbr + " " + end + " · CRÉDITO " + c.CreditBefore + " → " + c.CreditAfter
                   + (c.Received.Length > 0 ? " · " + c.Received : string.Empty), m.Book[i], where + " · libro " + i);
                Seen.Add(end.ToLowerInvariant());
                Seen.Add(c.Received.Length > 0 ? "recibido" : "sin recibir");
            }

            Assert.AreEqual(s.Journal.Count, m.Journal.Count, where);
            for (int i = 0; i < s.Journal.Count; i++) Eq(RearPersonnelState.When(s.Journal[i].Key) + " · " + s.Journal[i].Value, m.Journal[i], where + " · diario " + i);
        }
    }
}
