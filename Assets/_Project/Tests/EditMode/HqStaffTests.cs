using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;
using Retaguardia.Presentation;
using Retaguardia.Progression.Contracts;
using Retaguardia.Progression.Doctrine;
using Retaguardia.Progression.Prestige;
using Retaguardia.Progression.Research;
using Retaguardia.Progression.Staff;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>
    /// Jefatura de Estado Mayor (0.0.70): catálogo y validador; entrada en servicio; revisión horaria por competencias con
    /// propuestas (aprobar, denegar y su espera, decaer) y con delegación (estudios, doctrina, contratos con el ritmo
    /// medido, entregas y repliegue aconsejado); parte de Estado Mayor; guardado; legado de las delegaciones con el
    /// repliegue; panel de la pestaña MANDO.
    /// </summary>
    public sealed class HqStaffTests
    {
        private GameManager _game;
        private HqStaffState _s;
        private EconomyState _eco;
        private GameCatalog _catalog;
        private int _tps;

        [TearDown]
        public void TearDown() => _game?.Dispose();

        private void Create(GameCatalog catalog = null)
        {
            _game?.Dispose();
            _catalog = catalog;
            _game = catalog != null ? GameComposition.CreateGame(TestGames.Config(), null, catalog) : GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            Bind(_game);
        }

        private void Bind(GameManager game)
        {
            _s = game.Context.Services.Get<HqStaffState>();
            _eco = game.Context.Services.Get<EconomyState>();
            _tps = game.Config.TicksPerSecond;
            TestGames.NoUpkeep(game);
        }

        // ---------------------------------------------------------------- Utilidades

        private void Minutes(long minutes) => _game.Step(minutes * _tps);

        /// <summary>Avanza hasta que la Jefatura haya procesado el minuto dado.</summary>
        private void To(long minute)
        {
            for (int i = 0; i < 20000 && _s.Now < minute; i++) Minutes(1);
            Assert.AreEqual(minute, _s.Now);
        }

        /// <summary>Hasta la siguiente revisión de la Jefatura (minuto 20 de la hora).</summary>
        private void NextReview()
        {
            long next = _s.Now - _s.Now % 60 + _s.Office.ReviewMinute;
            if (next <= _s.Now) next += 60;
            To(next);
        }

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private void Count(string key, double amount) => _game.Context.Counters.Add(key, amount);

        private void Material(double amount = 500)
        {
            foreach (string item in new[] { "res.parts", "res.chemicals", "res.scrap" }) _eco.Base.SetAmount(_eco.Catalog.Require(item), amount);
        }

        private void Evidence(params string[] ids)
        {
            ResearchState r = _game.Context.Services.Get<ResearchState>();
            foreach (string id in ids)
            {
                ResearchEvidence e = r.Find(id).Definition.Evidence;
                double have = _game.Context.Counters.Get(e.Counter);
                if (have < e.Amount) Count(e.Counter, e.Amount - have);
            }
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

        private static string LastLog(GameManager game, string fragment)
        {
            for (int i = game.Log.Count - 1; i >= 0; i--)
            {
                string m = game.Log[i].Message;
                if (m != null && m.Contains(fragment)) return m;
            }

            return string.Empty;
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

        private static GameCatalog Custom(string document, Action<JsonArray> change, InMemoryCatalogSource src = null)
        {
            src = src ?? ProjectCopy();
            JsonObject doc = JsonReader.ParseObject(src.Get(document));
            change(doc.GetArray("entries"));
            src.Set(document, JsonWriter.Write(doc));
            return GameCatalog.Load(src);
        }

        private static string Rejects(Action<JsonArray> change)
        {
            var ex = Assert.Throws<CatalogException>(() => Custom(CatalogDocuments.Staff, change));
            return ex.Message;
        }

        /// <summary>Pliego a las 06:05 de la jornada 0 con solo los contratos dados; los contadores, por otros de prueba.</summary>
        private static GameCatalog Pliego(string[] ids, params string[] counters)
        {
            return Custom(CatalogDocuments.Contracts, e =>
            {
                Entry(e, "hcc.office").Set("startDay", 0).Set("pliegoMinute", 365);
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

        private void Delegate(StaffArea area, bool on = true) => Assert.AreEqual(HqResult.Ok, Run(new SetHqDelegationCommand(area, on)).Result);

        /// <summary>Méritos al tope y repliegue autorizado: la valoración ya no sube.</summary>
        private void CappedValuation()
        {
            Count(PrestigeState.DaysCounter, 10);
            Count("prod.rounds", 1e7);
            Count("cmb.infected", 1e7);
            Count("log.convoys.completed", 1e4);
            Count("prog.research.closed", 100);
        }

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void TheCatalogDefinesTheOfficeAndFourDelegableCompetencies()
        {
            Create();
            GameCatalog c = _s.Catalog;
            Assert.IsTrue(c.HasStaff);
            StaffDefinition o = c.StaffOffice;
            Assert.AreEqual("JEFATURA DE ESTADO MAYOR", o.Name);
            Assert.AreEqual(450, o.ReportMinute);
            Assert.AreEqual(20, o.ReviewMinute);
            Assert.AreEqual(12, o.DeclineHours);
            Assert.AreEqual(1.05, o.ContractMargin, 1e-12);
            Assert.AreEqual(0.6, o.RegroupRatio, 1e-12);
            Assert.AreEqual(7, o.SeriesDays);
            CollectionAssert.AreEqual(new[] { "EST", "DOC", "CTR", "RPL" }, c.StaffDelegations.Select(d => d.Abbr).ToArray());
            CollectionAssert.AreEqual(new[] { StaffArea.Research, StaffArea.Doctrine, StaffArea.Contracts, StaffArea.Regroup }, c.StaffDelegations.Select(d => d.Area).ToArray());
            Assert.IsTrue(c.StaffDelegations.All(d => !d.Default && d.Description.Length > 0), "Todo empieza en manos del mando.");
        }

        [Test]
        public void TheValidatorRejectsBrokenStaffData()
        {
            StringAssert.Contains("Jefatura de Estado Mayor repetida", Rejects(e => e.Add(JsonReader.ParseObject(JsonWriter.Write(Entry(e, "stf.office"))).Set("id", "stf.office2"))));
            StringAssert.Contains("competencia repetida", Rejects(e => Entry(e, "stf.del.doctrine").Set("area", "Research")));
            StringAssert.Contains("falta la competencia Doctrine", Rejects(e => Entry(e, "stf.del.doctrine").Set("area", "Research")));
            StringAssert.Contains("abreviatura repetida", Rejects(e => Entry(e, "stf.del.doctrine").Set("abbr", "EST")));
            StringAssert.Contains("margen de los contratos", Rejects(e => Entry(e, "stf.office").Set("contractMargin", 0.9)));
            StringAssert.Contains("asesoría de repliegue", Rejects(e => Entry(e, "stf.office").Set("regroupRatio", 0)));
            StringAssert.Contains("mismo minuto de la hora", Rejects(e => Entry(e, "stf.office").Set("reviewMinute", 30)));
            StringAssert.Contains("al menos 2 días", Rejects(e => Entry(e, "stf.office").Set("seriesDays", 1)));
        }

        // ---------------------------------------------------------------- Servicio y propuestas

        [Test]
        public void TheOfficeEntersServiceWithNothingDelegatedAndReportsAtItsHour()
        {
            Create();
            Minutes(2);
            Assert.IsTrue(_s.Started);
            Assert.AreEqual(0, _s.DelegatedCount);
            string entry = LastLog(_game, "JEFATURA DE ESTADO MAYOR EN SERVICIO");
            StringAssert.Contains("COMPETENCIAS DELEGADAS: NINGUNA", entry);
            StringAssert.Contains("REVISIÓN A LOS 20 MINUTOS DE CADA HORA; PARTE DE ESTADO MAYOR A LAS 0730", entry);
            To(449);
            Assert.AreEqual(0, _s.Reports.Count);
            To(450);
            Assert.AreEqual(1, _s.Reports.Count);
            Assert.AreEqual(1, _s.Series.Count);
            string report = LastLog(_game, "PARTE DE ESTADO MAYOR D+0 07:30.");
            foreach (string head in new[] { "PERSONAL DE RETAGUARDIA:", "ESTUDIOS:", "DOCTRINA:", "CONTRATOS:", "ALTO MANDO: VALORACIÓN", "JEFATURA: DELEGADAS NINGUNA" })
                StringAssert.Contains(head, report);
            Assert.AreEqual(_s.Reports[0].Lines.Count, 6);
        }

        [Test]
        public void ResearchIsProposedApprovedAndADeclinedProposalWaitsItsHours()
        {
            Create();
            Minutes(1);
            Material();
            Evidence("rsc.bal.reload", "rsc.inf.night");
            NextReview();
            HqProposal p = _s.OpenProposal(StaffArea.Research);
            Assert.IsNotNull(p);
            Assert.AreEqual(HqStaffState.OpenAction, p.Action);
            Assert.AreEqual("rsc.bal.reload", p.Target, "Primero el expediente que antes se cierra (24 H frente a 30 H).");
            StringAssert.StartsWith("ABRIR EL EXPEDIENTE BAL-01", p.Text);
            StringAssert.Contains("COLA DE ESTUDIO 0/", p.Reason);
            StringAssert.Contains("PROPUESTA " + p.Number + " DE ESTADO MAYOR (ESTUDIOS): ABRIR EL EXPEDIENTE BAL-01", LastLog(_game, "PROPUESTA " + p.Number + " DE ESTADO MAYOR"));
            ResearchState r = _game.Context.Services.Get<ResearchState>();
            Assert.IsFalse(r.Find("rsc.bal.reload").Open, "Sin delegación no se abre nada.");
            NextReview();
            Assert.AreSame(p, _s.OpenProposal(StaffArea.Research), "La propuesta sigue abierta mientras procede.");
            Assert.AreEqual(1, _s.TotalRaised);

            ApproveHqProposalCommand ok = Run(new ApproveHqProposalCommand(p.Number));
            Assert.AreEqual(HqResult.Ok, ok.Result, ok.Detail);
            Assert.AreEqual(HqProposalStatus.Approved, p.Status);
            Assert.IsTrue(r.Find("rsc.bal.reload").Open);
            Assert.AreEqual(1, _game.Context.Counters.Get(HqStaffState.ApprovedCounter));
            Assert.AreEqual(HqResult.NotOpen, Run(new ApproveHqProposalCommand(p.Number)).Result);
            Assert.AreEqual(HqResult.Unknown, Run(new DeclineHqProposalCommand(99)).Result);

            NextReview();
            HqProposal next = _s.OpenProposal(StaffArea.Research);
            Assert.IsNotNull(next);
            Assert.AreEqual("rsc.inf.night", next.Target);
            DeclineHqProposalCommand no = Run(new DeclineHqProposalCommand(next.Number));
            Assert.AreEqual(HqResult.Ok, no.Result);
            Assert.AreEqual(HqProposalStatus.Declined, next.Status);
            long until = _s.DeclinedUntil(next.Key);
            Assert.AreEqual(_s.Now + 12 * 60, until);
            StringAssert.Contains("NO SE REPITE HASTA", LastLog(_game, "DENEGADA POR EL MANDO"));
            for (int h = 0; h < 11; h++)
            {
                NextReview();
                Assert.IsNull(_s.OpenProposal(StaffArea.Research), "Denegada: no se repite en 12 H.");
            }

            NextReview();
            NextReview();
            Assert.IsNotNull(_s.OpenProposal(StaffArea.Research), "Pasadas sus horas, la Jefatura la eleva de nuevo.");
            Assert.AreEqual(1, _s.TotalDeclined);
            Assert.AreEqual(1, _s.TotalApproved);
        }

        [Test]
        public void AProposalLapsesWhenItNoLongerAppliesOrTheCompetencyIsDelegated()
        {
            Create();
            Minutes(1);
            Material();
            Evidence("rsc.bal.reload");
            NextReview();
            HqProposal p = _s.OpenProposal(StaffArea.Research);
            Assert.IsNotNull(p);
            Assert.AreEqual(ResearchResult.Ok, Run(new OpenResearchCommand("rsc.bal.reload")).Result, "El mando abre el expediente por su cuenta.");
            NextReview();
            Assert.AreEqual(HqProposalStatus.Lapsed, p.Status);
            Assert.AreEqual("YA NO PROCEDE", p.Result);
            Evidence("rsc.inf.night");
            NextReview();
            HqProposal q = _s.OpenProposal(StaffArea.Research);
            Assert.IsNotNull(q);
            Delegate(StaffArea.Research);
            Assert.AreEqual(HqProposalStatus.Lapsed, q.Status);
            Assert.AreEqual("COMPETENCIA DELEGADA", q.Result);
            StringAssert.Contains("COMPETENCIA DE ESTUDIOS DELEGADA EN LA JEFATURA DE ESTADO MAYOR", LastLog(_game, "COMPETENCIA DE ESTUDIOS"));
            Assert.AreEqual(HqResult.Unchanged, Run(new SetHqDelegationCommand(StaffArea.Research, true)).Result);
            Assert.AreEqual(2, _s.TotalLapsed);
        }

        [Test]
        public void AStudyProposalStandsThroughAPassingMaterialShortageAndItsApprovalFailsWithoutMaterial()
        {
            Create();
            Minutes(1);
            Material();
            Evidence("rsc.bal.reload");
            NextReview();
            HqProposal p = _s.OpenProposal(StaffArea.Research);
            Assert.IsNotNull(p);
            ResearchFile f = _game.Context.Services.Get<ResearchState>().Find(p.Target);
            Assert.IsTrue(_game.Context.Services.Get<ResearchState>().Openable(f));
            Material(0);
            Assert.IsFalse(_game.Context.Services.Get<ResearchState>().Openable(f), "Sin material, el expediente no se puede abrir.");
            NextReview();
            NextReview();
            Assert.AreSame(p, _s.OpenProposal(StaffArea.Research), "La propuesta sigue en pie: la falta de material no la retira.");
            Assert.AreEqual(0, _s.TotalLapsed);
            Assert.AreEqual(1, _s.TotalRaised);
            Assert.AreEqual(HqResult.Refused, Run(new ApproveHqProposalCommand(p.Number)).Result);
            Assert.AreEqual(HqProposalStatus.Failed, p.Status);
            StringAssert.Contains("MATERIAL INSUFICIENTE", p.Result);
            StringAssert.Contains("APROBADA SIN EFECTO", LastLog(_game, "PROPUESTA " + p.Number));
        }

        // ---------------------------------------------------------------- Delegación

        [Test]
        public void DelegatedStudiesFillTheQueueShortestFirst()
        {
            Create();
            Minutes(1);
            Material();
            Evidence("rsc.bal.reload", "rsc.inf.night", "rsc.tra.fuel", "rsc.san.triage");
            Delegate(StaffArea.Research);
            NextReview();
            ResearchState r = _game.Context.Services.Get<ResearchState>();
            int expected = Math.Min(r.QueueCapacity, 4);
            Assert.AreEqual(expected, r.Queue.Count, "Abre todo lo que puede, hasta la capacidad de la cola.");
            Assert.AreEqual("rsc.bal.reload", r.Queue[0].Id, "El de menos horas, primero.");
            Assert.AreEqual(expected, _s.ActionsOf(StaffArea.Research));
            Assert.AreEqual(expected, _game.Context.Counters.Get(HqStaffState.ActionsCounter));
            Assert.IsNull(_s.OpenProposal(StaffArea.Research));
            StringAssert.Contains("ESTUDIOS POR DELEGACIÓN: EXPEDIENTE BAL-01", LastLog(_game, "ESTUDIOS POR DELEGACIÓN: EXPEDIENTE BAL-01"));
            Assert.IsTrue(_s.Journal.Any(n => n.Own && n.Area == StaffArea.Research));
            Delegate(StaffArea.Research, false);
            StringAssert.Contains("REASUMIDA POR EL MANDO", LastLog(_game, "COMPETENCIA DE ESTUDIOS"));
        }

        [Test]
        public void DelegatedDoctrineFollowsTheBoardRecommendation()
        {
            Create();
            Count("cal.days", 2);
            Minutes(2);
            DoctrineState doctrine = _game.Context.Services.Get<DoctrineState>();
            DoctrineBoardState board = _game.Context.Services.Get<DoctrineBoardState>();
            Assert.IsTrue(board.Open);
            Count("cal.nights", 3);
            Count("prog.research.closed", 3);
            // El cuadro recalcula su recomendación a la hora en punto; la revisión siguiente ya la ve.
            HqProposal p = null;
            for (int i = 0; i < 3 && p == null; i++)
            {
                NextReview();
                p = _s.OpenProposal(StaffArea.Doctrine);
            }

            Assert.IsNotNull(p, "Con medida al alcance, la Jefatura la propone.");
            Assert.AreEqual("doc.fre.night", p.Target);
            Assert.AreEqual("ATENDER LA RECOMENDACIÓN DEL CUADRO: REDACTAR DOC-FRE-1 INSTRUCCIÓN DE DEFENSA NOCTURNA", p.Text);
            Delegate(StaffArea.Doctrine);
            NextReview();
            Assert.IsNotNull(doctrine.Drafting);
            Assert.AreEqual("doc.fre.night", doctrine.Drafting.Id);
            Assert.AreEqual(1, board.Adopted);
            Assert.AreEqual(1, _s.ActionsOf(StaffArea.Doctrine));
            StringAssert.Contains("DOCTRINA POR DELEGACIÓN: RECOMENDACIÓN DEL CUADRO ATENDIDA", LastLog(_game, "DOCTRINA POR DELEGACIÓN"));
        }

        [Test]
        public void DelegatedContractsAcceptWhatTheMeasuredRateCanMeet()
        {
            Create(Pliego(new[] { "hcc.ind.rounds", "hcc.ind.machines" }, "hcc.ind.rounds", "test.rounds", "hcc.ind.machines", "test.breaks"));
            Minutes(1);
            ContractState c = _game.Context.Services.Get<ContractState>();
            Delegate(StaffArea.Contracts);
            To(370);
            Assert.AreEqual(0, c.LastPliegoDay);
            Assert.AreEqual(2, c.Offers.Count);
            Count("test.rounds", 100);
            NextReview();
            Assert.AreEqual(380, _s.Now);
            Assert.AreEqual(2, c.Active.Count, "PMU por el ritmo medido y PSP porque su contador no sube.");
            Assert.AreEqual(0, _s.PliegoSeen);
            Assert.AreEqual(380, _s.SnapshotAt, "Tras el pliego, foto nueva para el siguiente.");
            Assert.AreEqual(2, _s.ActionsOf(StaffArea.Contracts));
            string done = LastLog(_game, "CONTRATOS POR DELEGACIÓN");
            StringAssert.Contains("ACEPTADOS PMU, PSP", done);
            StringAssert.Contains("PMU: PREVISTOS", done);
        }

        [Test]
        public void WithoutDelegationTheContractProposalLeavesOutWhatTheRateCannotMeet()
        {
            Create(Pliego(new[] { "hcc.ind.rounds", "hcc.ind.machines" }, "hcc.ind.rounds", "test.rounds", "hcc.ind.machines", "test.breaks"));
            Minutes(1);
            ContractState c = _game.Context.Services.Get<ContractState>();
            To(370);
            ContractOffer pmu = c.FindOffer("hcc.ind.rounds");
            Assert.IsFalse(_s.Feasible(pmu, out string why));
            StringAssert.Contains("PMU: PREVISTOS 0 DE 4 000", why);
            To(380);
            HqProposal p = _s.OpenProposal(StaffArea.Contracts);
            Assert.IsNotNull(p);
            Assert.AreEqual(HqStaffState.AcceptAction, p.Action);
            Assert.AreEqual("hcc.ind.machines", p.Target, "PMU sin ritmo de cartuchos queda fuera.");
            Assert.AreEqual("ACEPTAR PSP", p.Text);
            Assert.IsFalse(_s.Feasible(pmu, out why), "Con la foto recién tomada no hay ritmo que medir.");
            StringAssert.Contains("PMU: SIN RITMO MEDIDO", why);
            Assert.AreEqual(HqResult.Ok, Run(new ApproveHqProposalCommand(p.Number)).Result);
            Assert.AreEqual(1, c.Active.Count);
            Assert.AreEqual("hcc.ind.machines", c.Active[0].Id);
        }

        [Test]
        public void DelegatedDeliveriesGoOutAtTheFollowingReview()
        {
            Create(Pliego(new[] { "hcc.log.fuel" }));
            Minutes(1);
            ContractState c = _game.Context.Services.Get<ContractState>();
            Delegate(StaffArea.Contracts);
            To(370);
            ContractOffer eco = c.FindOffer("hcc.log.fuel");
            Assert.IsNotNull(eco);
            _eco.Base.SetAmount(_eco.Catalog.Require("res.fuel"), eco.Amount + 50);
            NextReview();
            Assert.AreEqual(1, c.Active.Count, "Base Central ya cubre la entrega: aceptada.");
            NextReview();
            Assert.AreEqual(1, c.TotalFulfilled, "En la revisión siguiente entrega y el contrato se cumple.");
            StringAssert.Contains("ENTREGADO ECO", LastLog(_game, "CONTRATOS POR DELEGACIÓN: ENTREGADO"));
            Assert.AreEqual(2, _s.ActionsOf(StaffArea.Contracts));
        }

        [Test]
        public void TheRegroupIsAdvisedWhenTheValuationStallsAndRequestedByDelegation()
        {
            Create();
            Minutes(1);
            CappedValuation();
            PrestigeState prestige = _game.Context.Services.Get<PrestigeState>();
            To(1440 + 450);
            Assert.AreEqual(2, _s.Series.Count);
            Assert.IsTrue(prestige.Authorized);
            Assert.IsTrue(_s.RegroupAdvised(out string reason), "Lo ganado en 24 H: " + _s.LastGain + "; media " + _s.LastAverage);
            StringAssert.Contains("EN 24 H FRENTE A UNA MEDIA DE", reason);
            NextReview();
            HqProposal p = _s.OpenProposal(StaffArea.Regroup);
            Assert.IsNotNull(p);
            Assert.AreEqual("SOLICITAR EL REPLIEGUE ESTRATÉGICO", p.Text);
            Assert.IsFalse(prestige.Requested);
            Delegate(StaffArea.Regroup);
            NextReview();
            Assert.IsTrue(prestige.Requested, "Por delegación la Jefatura solicita; confirmar sigue siendo del mando.");
            Assert.AreEqual(1, _s.ActionsOf(StaffArea.Regroup));
            StringAssert.Contains("LA CONFIRMACIÓN ES DEL MANDO", LastLog(_game, "REPLIEGUE POR DELEGACIÓN"));
        }

        // ---------------------------------------------------------------- Guardado y legado

        [Test]
        public void SaveAndLoadKeepDelegationsProposalsSnapshotAndSeries()
        {
            Create();
            Minutes(1);
            Material();
            Evidence("rsc.bal.reload");
            Delegate(StaffArea.Doctrine);
            To(1440 + 460);
            Assert.IsNotNull(_s.OpenProposal(StaffArea.Research));
            Assert.AreEqual(2, _s.Series.Count);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                TestGames.NoUpkeep(load.Game);
                HqStaffState copy = load.Game.Context.Services.Get<HqStaffState>();
                Assert.IsTrue(copy.IsDelegated(StaffArea.Doctrine));
                Assert.IsFalse(copy.IsDelegated(StaffArea.Research));
                Assert.AreEqual(_s.OpenProposal(StaffArea.Research).Number, copy.OpenProposal(StaffArea.Research).Number);
                Assert.AreEqual(_s.SnapshotAt, copy.SnapshotAt);
                CollectionAssert.AreEqual(_s.Series.ToArray(), copy.Series.ToArray());
                Assert.AreEqual(_s.Reports[0].Lines.ToArray(), copy.Reports[0].Lines.ToArray());
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(2 * 1440);
                load.Game.Step(2 * 1440L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                Assert.AreEqual(_s.Reviews, copy.Reviews);
                Assert.AreEqual(1, CountLog(load.Game, "JEFATURA DE ESTADO MAYOR EN SERVICIO"), "Al cargar no vuelve a entrar en servicio.");
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void DelegationsPassTheRegroupButProposalsAndReportsDoNot()
        {
            Create();
            Minutes(1);
            Material();
            Evidence("rsc.bal.reload");
            Delegate(StaffArea.Research);
            Delegate(StaffArea.Contracts);
            NextReview();
            Assert.AreEqual(1, _s.ActionsOf(StaffArea.Research));
            Count(PrestigeState.DaysCounter, 6);
            Count("prod.rounds", 45000);
            Assert.AreEqual(RegroupResult.Ok, Run(new RequestRegroupCommand()).Result);
            RegroupOutcome outcome = RegroupService.Execute(_game, cfg => GameComposition.CreateGame(cfg));
            Assert.IsTrue(outcome.Executed, outcome.Detail);
            _game.Dispose();
            _game = outcome.Game;
            Bind(_game);
            Minutes(1);
            Assert.IsTrue(_s.Started);
            Assert.IsTrue(_s.Inherited);
            Assert.IsTrue(_s.IsDelegated(StaffArea.Research));
            Assert.IsTrue(_s.IsDelegated(StaffArea.Contracts));
            Assert.IsFalse(_s.IsDelegated(StaffArea.Doctrine));
            Assert.AreEqual(1, _s.PastCampaigns);
            Assert.AreEqual(1, _s.PastActions);
            Assert.AreEqual(0, _s.TotalActions);
            Assert.AreEqual(0, _s.Proposals.Count);
            Assert.AreEqual(0, _s.Reports.Count);
            StringAssert.Contains("COMPETENCIAS DELEGADAS: EST, CTR (HEREDADAS DE 1 CAMPAÑA, 1 ACTUACIONES)", LastLog(_game, "JEFATURA DE ESTADO MAYOR EN SERVICIO"));
        }

        // ---------------------------------------------------------------- Panel

        [Test]
        public void TheCommandPanelShowsCompetenciesProposalsReportAndFeedback()
        {
            Create();
            var m = new HqStaffModel();
            m.Refresh(_game);
            Assert.IsFalse(m.Visible, "Sin entrar en servicio, el panel no se muestra.");
            Minutes(1);
            Material();
            Evidence("rsc.bal.reload");
            m.Refresh(_game);
            Assert.IsTrue(m.Visible);
            Assert.AreEqual(4, m.Delegations.Count);
            Assert.AreEqual("DELEGAR", m.Delegations[0].ActionLabel);
            Assert.AreEqual("EN EL MANDO · SIN PROPUESTA", m.Delegations[0].StatusText);
            StringAssert.StartsWith("SIN PARTE TODAVÍA", m.ReportTitle);
            StringAssert.StartsWith("SIN PROPUESTAS ABIERTAS", m.EmptyProposals);
            NextReview();
            m.Refresh(_game);
            Assert.AreEqual(1, m.Proposals.Count);
            StringAssert.StartsWith("PROPUESTA 1 · ESTUDIOS · ELEVADA D+0 06:20", m.Proposals[0].Title);
            StringAssert.Contains("PROPUESTA 1 ABIERTA", m.Delegations[0].StatusText);
            StringAssert.Contains("1 PROPUESTA ABIERTA", m.HeaderText);
            ulong hash = _game.ComputeStateHash();
            m.Refresh(_game);
            Assert.AreEqual(hash, _game.ComputeStateHash(), "El panel solo lee.");
            m.Approve(_game, 1);
            StringAssert.Contains("APROBAR LA PROPUESTA 1", m.Feedback);
            _game.Step(1);
            m.Toggle(_game, StaffArea.Doctrine);
            _game.Step(1);
            To(450);
            m.Refresh(_game);
            Assert.AreEqual("PARTE DE ESTADO MAYOR D+0 07:30", m.ReportTitle);
            Assert.AreEqual(6, m.ReportLines.Count);
            Assert.AreEqual("DOC · DOCTRINA", m.Delegations[1].Abbr + " · " + m.Delegations[1].Name);
            Assert.AreEqual("REASUMIR", m.Delegations[1].ActionLabel);
            StringAssert.Contains("DELEGADAS DOC", m.HeaderText);
            StringAssert.Contains("1 APROBADAS", m.TotalsText);
            StringAssert.StartsWith("ASESORÍA DE REPLIEGUE: SIN SERIE", m.AdviceText);
            var cc = new CommandCenterModel();
            cc.Tabs.Refresh(null);
            Assert.IsTrue(cc.Tabs.Select(CommandTab.Command));
            cc.RefreshSlow(_game, null, null);
            Assert.IsTrue(cc.Staff.Visible, "En la pestaña MANDO.");
        }

        // ---------------------------------------------------------------- Textos compuestos (0.0.95)

        /// <summary>Delega o reasume lo que haga falta para que las competencias delegadas sean las de la máscara.</summary>
        private void DelegateMask(int mask)
        {
            IReadOnlyList<StaffDefinition> areas = _s.Catalog.StaffDelegations;
            for (int i = 0; i < areas.Count; i++)
            {
                bool on = (mask & (1 << i)) != 0;
                if (_s.IsDelegated(areas[i].Area) != on) Delegate(areas[i].Area, on);
            }
        }

        [Test]
        public void TheComposedStaffTextsSayWhatTheStringsSaid()
        {
            Create();
            Minutes(1);
            var t = new TextComposer(16);
            var rng = new Random(70);
            var numbers = new List<double> { 0, -0.0, 0.04, 0.05, 0.05000001, 0.95, 0.96, 1, 2.45, 2.55, 9.95, -0.04, -0.05, -2.45, 1e9, 1e15 + 0.5, 1e21, -1e21, double.NaN, double.PositiveInfinity, double.NegativeInfinity, double.Epsilon, double.MaxValue };
            for (int i = -2000; i <= 2000; i++) numbers.Add(i * 0.025);
            for (int i = 0; i < 3000; i++) numbers.Add((rng.NextDouble() - 0.3) * Math.Pow(10, rng.Next(0, 9)));
            foreach (double v in numbers)
            {
                Assert.AreEqual("X" + HqStaffState.Fixed(v), HqStaffState.AddFixed(t.Begin().Add('X'), v).ToString(), "Cifra " + v.ToString("R", CultureInfo.InvariantCulture));
            }

            int count = _s.Catalog.StaffDelegations.Count;
            Assert.AreEqual(4, count);
            for (int mask = 0; mask < 1 << count; mask++)
            {
                DelegateMask(mask);
                Assert.AreEqual("DELEGADAS " + _s.DelegatedText(), _s.AddDelegatedText(t.Begin().Add("DELEGADAS ")).ToString(), "Máscara " + mask);
            }

            DelegateMask(0);
            Assert.AreEqual("NINGUNA", _s.AddDelegatedText(t.Begin()).ToString());

            // El motivo del repliegue, con la valoración en cada momento: sin partes, con uno y con la serie estancada.
            PrestigeState prestige = _game.Context.Services.Get<PrestigeState>();
            Assert.IsTrue(prestige.Configured);
            int reasons = 0;
            void Reason(string where)
            {
                Assert.AreEqual("MOTIVO " + _s.RegroupReason(), _s.AddRegroupReason(t.Begin().Add("MOTIVO ")).ToString(), where);
                reasons++;
            }

            Reason("sin partes");
            To(450);
            Reason("un parte");
            Count("prod.rounds", 12345.678);
            Reason("con la valoración en curso");
            CappedValuation();
            To(1440 + 450);
            Reason("la valoración al tope");
            To(2 * 1440 + 450);
            Reason("la serie estancada");
            Assert.IsTrue(_s.RegroupAdvised(), "Aconsejado: el motivo lleva la valoración y lo ganado.");
            Assert.AreEqual(5, reasons);

            Assert.Throws<ArgumentNullException>(() => HqStaffState.AddFixed(null, 1));
            Assert.Throws<ArgumentNullException>(() => _s.AddDelegatedText(null));
            Assert.Throws<ArgumentNullException>(() => _s.AddRegroupReason(null));
        }

        [Test]
        public void TheStaffPanelComposesWhatItShowedAndKeepsTheStringsThatSayTheSame()
        {
            var seen = new HashSet<string>();
            var check = new HqStaffPanelCheck(seen);
            Create();
            void Look(string where) => check.Check(_game, where);
            void Walk(string where, int minutes, int every)
            {
                for (int i = 0; i < minutes; i += every)
                {
                    Minutes(every);
                    Look(where + " +" + (i + every));
                }
            }

            Look("sin entrar en servicio");
            Minutes(1);
            Look("en servicio");
            Material();
            Evidence("rsc.bal.reload", "rsc.inf.night");
            NextReview();
            Look("primera propuesta");
            Delegate(StaffArea.Doctrine);
            Look("doctrina delegada");
            Walk("con una propuesta", 58, 29);
            HqProposal first = _s.OpenProposal(StaffArea.Research);
            Assert.IsNotNull(first);
            Assert.AreEqual(HqResult.Ok, Run(new DeclineHqProposalCommand(first.Number)).Result);
            Look("denegada");
            To(450);
            Look("primer parte");
            Delegate(StaffArea.Research);
            Walk("estudios delegados", 240, 37);
            Delegate(StaffArea.Research, false);
            Delegate(StaffArea.Contracts);
            Walk("contratos delegados", 300, 41);
            To(1440 + 450);
            Look("segundo parte");
            Assert.AreEqual(2, _s.Series.Count);
            Walk("con la serie", 200, 23);
            CappedValuation();
            To(2 * 1440 + 450);
            Look("la valoración al tope");
            To(3 * 1440 + 450);
            Look("la serie estancada");
            Walk("con el repliegue aconsejado", 120, 17);
            HqProposal regroup = _s.OpenProposal(StaffArea.Regroup);
            Assert.IsNotNull(regroup, "La Jefatura propone el repliegue.");
            Evidence("rsc.bal.reload", "rsc.inf.night");
            Material();
            Walk("con varias propuestas", 120, 19);
            Delegate(StaffArea.Regroup);
            NextReview();
            Look("repliegue solicitado");
            Walk("con la solicitud en curso", 90, 31);
            check.Hidden(_game, "oculto");
            Look("vuelve a mostrarse");
            RegroupOutcome outcome = RegroupService.Execute(_game, cfg => GameComposition.CreateGame(cfg));
            Assert.IsTrue(outcome.Executed, outcome.Detail);
            _game.Dispose();
            _game = outcome.Game;
            Bind(_game);
            Look("tras el repliegue, sin servicio");
            Minutes(1);
            Look("heredada");
            Walk("la campaña siguiente", 480, 53);

            // Un guardado con el parte más corto: el panel deja de decir las líneas que sobran.
            Assert.Greater(_s.Reports.Count, 0);
            Assert.Greater(_s.Reports[_s.Reports.Count - 1].Lines.Count, 2);
            JsonObject saved = _s.CaptureState();
            JsonArray reports = saved.GetArray("reports");
            for (int i = 0; i < reports.Count; i++)
            {
                JsonArray lines = reports[i].AsObject().GetArray("l");
                var shorter = new JsonArray();
                for (int k = 0; k < 2; k++) shorter.Add(lines[k]);
                reports[i].AsObject().Set("l", shorter);
            }

            _s.RestoreState(saved, null);
            Assert.AreEqual(2, _s.Reports[_s.Reports.Count - 1].Lines.Count);
            Look("parte más corto");

            // Y uno sin partes: el panel deja de decir el último.
            saved.Set("reports", new JsonArray());
            _s.RestoreState(saved, null);
            Assert.AreEqual(0, _s.Reports.Count);
            Look("guardado sin partes");

            // Y con el diario más corto que las filas que mostraba: el panel deja de decir las que sobran.
            Assert.AreEqual(HqStaffModel.MaxJournalRows, check.Model.Journal.Count);
            JsonArray notes = saved.GetArray("journal");
            var two = new JsonArray();
            for (int k = 0; k < 2; k++) two.Add(notes[k]);
            saved.Set("journal", two);
            _s.RestoreState(saved, null);
            Assert.AreEqual(2, _s.Journal.Count);
            Look("diario más corto");
            Assert.AreEqual(2, check.Model.Journal.Count);

            string[] required =
            {
                "oculto", "sin parte", "parte", "sin serie", "serie", "continuar", "aconsejado", "solicitud en curso", "autorizado",
                "no autorizado", "ninguna delegada", "una actuación", "varias actuaciones", "sin actuaciones", "con propuesta", "sin propuesta",
                "una propuesta abierta", "varias propuestas abiertas", "sin propuestas", "herencia", "sin herencia", "propia", "ajena",
                "diario lleno", "diario desplazado", "propuesta desplazada",
            };
            foreach (string r in required) Assert.IsTrue(seen.Contains(r), "Sin pasar por «" + r + "»: " + string.Join(", ", seen.OrderBy(x => x)));
            Assert.Greater(check.Checks, 60);
            Assert.Greater(check.Kept, 1500, "Lo que dice lo mismo conserva su cadena.");
            Assert.Greater(check.Shifted, 60, "Las líneas del diario y las propuestas bajan de fila con su cadena.");
            Assert.Greater(check.Reused, 250, "Las filas se reutilizan.");
        }

        [Test]
        public void TheStaffPanelRecomposesWithoutAllocatingWhenWhatItSaysHoldsStill()
        {
            Create();
            var model = new HqStaffModel();
            void HoldsStill(string where, int minutes)
            {
                model.Refresh(_game);
                Dictionary<string, string> before = PanelTexts.Of(model, 4);
                List<object> rows = model.Delegations.Cast<object>().Concat(model.Proposals).ToList();
                int compositions = model.Compositions, recomposed = 0;
                long bytes = 0, revision = _s.Revision;
                for (int i = 0; i < minutes; i++)
                {
                    // Pasa un minuto sin novedad: la Jefatura recompone y dice lo mismo.
                    Minutes(1);
                    long start = GC.GetAllocatedBytesForCurrentThread();
                    model.Refresh(_game);
                    bytes += GC.GetAllocatedBytesForCurrentThread() - start;
                    recomposed++;
                }

                Assert.AreEqual(revision, _s.Revision, where + ": sin novedad en la Jefatura.");
                Assert.AreEqual(compositions + recomposed, model.Compositions, where + ": recompone en cada minuto.");
                Dictionary<string, string> now = PanelTexts.Of(model, 4);
                Assert.AreEqual(before.Count, now.Count, where);
                foreach (KeyValuePair<string, string> text in before) Assert.AreSame(text.Value, now[text.Key], where + " · " + text.Key);
                CollectionAssert.AreEqual(rows, model.Delegations.Cast<object>().Concat(model.Proposals).ToList(), where + ": las mismas filas.");
                Assert.Less(bytes, 64, where + ": sin reservas al recomponer lo que dice lo mismo: " + bytes + " B en " + recomposed + " recomposiciones.");
            }

            Minutes(1);
            HoldsStill("en servicio, sin parte", 15);
            Material();
            Evidence("rsc.bal.reload");
            NextReview();
            Assert.IsNotNull(_s.OpenProposal(StaffArea.Research));
            Delegate(StaffArea.Doctrine);
            HoldsStill("con una propuesta abierta y la doctrina delegada", 35);
            To(1440 + 450);
            Minutes(1);
            HoldsStill("con el parte, la serie y la asesoría", 15);
        }
    }

    /// <summary>
    /// Comprobación de la Jefatura de Estado Mayor al recomponer (0.0.95): dice lo mismo que un panel recién creado y que las
    /// cadenas de antes, conserva la cadena de lo que dice lo mismo, reutiliza las filas, y la propuesta o la línea del diario que
    /// cambia de fila sigue siendo la misma cadena.
    /// </summary>
    internal sealed class HqStaffPanelCheck
    {
        private Dictionary<string, string> _last;
        private readonly List<string> _journal = new List<string>();
        private readonly List<string> _titles = new List<string>();
        private readonly List<HqDelegationRow> _delegations = new List<HqDelegationRow>();
        private readonly List<HqProposalRow> _proposals = new List<HqProposalRow>();
        public int Checks;
        public int Kept;
        public int Changed;
        public int Shifted;
        public int Reused;
        public readonly HashSet<string> Seen;

        public HqStaffPanelCheck(HashSet<string> seen) => Seen = seen;

        public HqStaffModel Model { get; } = new HqStaffModel();

        /// <summary>El panel sin partida se oculta y vacía sus listas.</summary>
        public void Hidden(GameManager game, string where)
        {
            Model.Refresh(null);
            Assert.IsFalse(Model.Visible, where);
            Assert.AreEqual(0, Model.Delegations.Count + Model.Proposals.Count + Model.ReportLines.Count + Model.Journal.Count, where);
            Seen.Add("oculto");
            Forget();
        }

        private void Forget()
        {
            _last = null;
            _journal.Clear();
            _titles.Clear();
            _delegations.Clear();
            _proposals.Clear();
        }

        public void Check(GameManager game, string where)
        {
            Model.Refresh(game);
            var fresh = new HqStaffModel();
            fresh.Refresh(game);
            Assert.AreEqual(fresh.Visible, Model.Visible, where);
            if (!Model.Visible)
            {
                Seen.Add("oculto");
                Forget();
                return;
            }

            HqStaffState s = game.Context.Services.Get<HqStaffState>();
            Dictionary<string, string> now = Texts(Model);
            PanelTexts.AreEqual(Texts(fresh), now, where + " (recién creado) ");
            AsBefore(s, where);
            PanelTexts.Kept(_last, now, where + " ", ref Kept, ref Changed);
            Lines(_journal, Model.Journal, where + " · diario", "diario desplazado");
            Lines(_titles, Model.Proposals.Select(p => p.Title).ToList(), where + " · propuestas", "propuesta desplazada");
            Rows(_delegations, Model.Delegations, where + " · competencias");
            Rows(_proposals, Model.Proposals, where + " · propuestas");
            _last = now;
            Checks++;
        }

        private static Dictionary<string, string> Texts(HqStaffModel model)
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
                Assert.IsTrue(same, where + " [" + i + "]: lo que ya estaba conserva su cadena: " + now[i]);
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

        private static void Eq(string old, string now, string where) => Assert.AreEqual(old, now, where);

        private static string PerArea(HqStaffState s)
        {
            var sb = new StringBuilder();
            foreach (StaffDefinition d in s.Catalog.StaffDelegations) sb.Append(sb.Length > 0 ? " · " : string.Empty).Append(d.Abbr).Append(' ').Append(s.ActionsOf(d.Area));
            return sb.ToString();
        }

        /// <summary>Las cadenas del panel antes de componerlas (0.0.90), tal cual.</summary>
        private void AsBefore(HqStaffState s, string where)
        {
            HqStaffModel m = Model;
            int open = s.OpenCount;
            Assert.AreEqual(s.Office.DeclineHours, m.DeclineHours, where);
            Eq("JEFATURA DE ESTADO MAYOR · DELEGADAS " + s.DelegatedText() + " · " + open + (open == 1 ? " PROPUESTA ABIERTA" : " PROPUESTAS ABIERTAS"), m.HeaderText, where + " · cabecera");
            Seen.Add(open == 0 ? "sin propuestas" : open == 1 ? "una propuesta abierta" : "varias propuestas abiertas");
            if (s.DelegatedCount == 0) Seen.Add("ninguna delegada");
            int k = 0;
            foreach (StaffDefinition d in s.Catalog.StaffDelegations)
            {
                bool on = s.IsDelegated(d.Area);
                HqProposal p = s.OpenProposal(d.Area);
                int n = s.ActionsOf(d.Area);
                HqDelegationRow row = m.Delegations[k++];
                string at = where + " · " + d.Abbr;
                Assert.AreEqual(d.Area, row.Area, at);
                Assert.AreEqual(on, row.Delegated, at);
                Eq(d.Abbr, row.Abbr, at);
                Eq(d.Name, row.Name, at);
                Eq(on ? "DELEGADA · " + n + (n == 1 ? " ACTUACIÓN" : " ACTUACIONES") : "EN EL MANDO" + (p != null ? " · PROPUESTA " + p.Number + " ABIERTA" : " · SIN PROPUESTA"), row.StatusText, at);
                Eq(on ? "REASUMIR" : "DELEGAR", row.ActionLabel, at);
                Eq(d.Description, row.Description, at);
                if (on) Seen.Add(n == 0 ? "sin actuaciones" : n == 1 ? "una actuación" : "varias actuaciones");
                else Seen.Add(p != null ? "con propuesta" : "sin propuesta");
            }

            Assert.AreEqual(k, m.Delegations.Count, where);
            k = 0;
            for (int i = s.Proposals.Count - 1; i >= 0; i--)
            {
                HqProposal p = s.Proposals[i];
                if (!p.IsOpen) continue;
                HqProposalRow row = m.Proposals[k++];
                Assert.AreEqual(p.Number, row.Number, where);
                Eq("PROPUESTA " + p.Number + " · " + HqStaffState.AreaName(p.Area) + " · ELEVADA " + PrestigeState.Clock(p.RaisedAt), row.Title, where + " · propuesta " + p.Number);
                Assert.AreSame(p.Text, row.Text, where);
                Assert.AreSame(p.Reason, row.Reason, where);
            }

            Assert.AreEqual(k, m.Proposals.Count, where);
            Eq(k == 0 ? "SIN PROPUESTAS ABIERTAS. LA JEFATURA REVISA A LOS " + s.Office.ReviewMinute + " MINUTOS DE CADA HORA." : string.Empty, m.EmptyProposals, where + " · sin propuestas");
            var report = new List<string>();
            string title;
            if (s.Reports.Count > 0)
            {
                HqReport r = s.Reports[0];
                title = "PARTE DE ESTADO MAYOR " + PrestigeState.Clock(r.Minute);
                for (int i = 0; i < r.Lines.Count; i++) report.Add(r.Lines[i]);
                Seen.Add("parte");
            }
            else
            {
                int mm = s.Office.ReportMinute;
                title = "SIN PARTE TODAVÍA: EL PARTE DE ESTADO MAYOR SE DA A LAS " + (mm / 60).ToString("00") + (mm % 60).ToString("00");
                Seen.Add("sin parte");
            }

            Eq(title, m.ReportTitle, where + " · parte");
            CollectionAssert.AreEqual(report, m.ReportLines, where + " · líneas del parte");
            var series = new StringBuilder();
            for (int i = 0; i < s.Series.Count; i++) series.Append(i > 0 ? " · " : string.Empty).Append(HqStaffState.Fixed(s.Series[i]));
            Eq(s.Series.Count > 0 ? "VALORACIÓN EN LOS PARTES: " + series : string.Empty, m.SeriesText, where + " · serie");
            Seen.Add(s.Series.Count > 0 ? "serie" : "sin serie");
            string reason, advice;
            bool regroup = s.RegroupAdvised(out reason);
            if (regroup)
            {
                advice = "ASESORÍA DE REPLIEGUE: ACONSEJADO. " + reason + ".";
                Seen.Add("aconsejado");
            }
            else if (s.Prestige != null && s.Prestige.Requested)
            {
                advice = "ASESORÍA DE REPLIEGUE: SOLICITUD EN CURSO; CONFIRME EN ARCHIVO.";
                Seen.Add("solicitud en curso");
            }
            else if (s.LastGain >= 0 && s.Series.Count >= 2)
            {
                advice = "ASESORÍA DE REPLIEGUE: CONTINUAR. +" + HqStaffState.Fixed(s.LastGain) + " EN 24 H FRENTE A UNA MEDIA DE " + HqStaffState.Fixed(s.LastAverage)
                         + " POR JORNADA" + (s.Prestige != null && s.Prestige.Authorized ? "; REPLIEGUE AUTORIZADO." : "; REPLIEGUE AÚN NO AUTORIZADO.");
                Seen.Add("continuar");
                Seen.Add(s.Prestige != null && s.Prestige.Authorized ? "autorizado" : "no autorizado");
            }
            else advice = "ASESORÍA DE REPLIEGUE: SIN SERIE DE VALORACIÓN; HACEN FALTA DOS PARTES.";

            Assert.AreEqual(regroup, m.AdviceRegroup, where);
            Eq(advice, m.AdviceText, where + " · asesoría");
            Eq("ACTUACIONES " + s.TotalActions + " (" + PerArea(s) + ") · PROPUESTAS " + s.TotalRaised + ": " + s.TotalApproved + " APROBADAS · " + s.TotalDeclined
               + " DENEGADAS · " + s.TotalLapsed + " DECAÍDAS · " + s.TotalFailed + " SIN EFECTO", m.TotalsText, where + " · totales");
            Eq(s.Inherited
                ? "DELEGACIONES HEREDADAS DE " + s.PastCampaigns + (s.PastCampaigns == 1 ? " CAMPAÑA" : " CAMPAÑAS") + " · " + s.PastActions + " ACTUACIONES ANTERIORES"
                : string.Empty, m.LegacyText, where + " · herencia");
            Seen.Add(s.Inherited ? "herencia" : "sin herencia");
            var journal = new List<string>();
            for (int i = 0; i < s.Journal.Count && journal.Count < HqStaffModel.MaxJournalRows; i++)
            {
                HqNote n = s.Journal[i];
                journal.Add(PrestigeState.Clock(n.Minute) + " · " + (n.Own ? HqStaffState.AreaName(n.Area) + " · " : string.Empty) + n.Text);
                Seen.Add(n.Own ? "propia" : "ajena");
            }

            CollectionAssert.AreEqual(journal, m.Journal, where + " · diario");
            if (s.Journal.Count > HqStaffModel.MaxJournalRows) Seen.Add("diario lleno");
        }
    }
}
