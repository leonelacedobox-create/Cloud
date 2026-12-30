using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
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
            CollectionAssert.AreEqual(new[] { "EST", "DOC", "CTR", "REP" }, c.StaffDelegations.Select(d => d.Abbr).ToArray());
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
            Assert.AreEqual(2, c.Active.Count, "PMU por el ritmo medido y SPA porque su contador no sube.");
            Assert.AreEqual(0, _s.PliegoSeen);
            Assert.AreEqual(380, _s.SnapshotAt, "Tras el pliego, foto nueva para el siguiente.");
            Assert.AreEqual(2, _s.ActionsOf(StaffArea.Contracts));
            string done = LastLog(_game, "CONTRATOS POR DELEGACIÓN");
            StringAssert.Contains("ACEPTADOS PMU, SPA", done);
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
            StringAssert.Contains("PMU: PREVISTOS 0 DE 4.000", why);
            To(380);
            HqProposal p = _s.OpenProposal(StaffArea.Contracts);
            Assert.IsNotNull(p);
            Assert.AreEqual(HqStaffState.AcceptAction, p.Action);
            Assert.AreEqual("hcc.ind.machines", p.Target, "PMU sin ritmo de cartuchos queda fuera.");
            Assert.AreEqual("ACEPTAR SPA", p.Text);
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
    }
}
