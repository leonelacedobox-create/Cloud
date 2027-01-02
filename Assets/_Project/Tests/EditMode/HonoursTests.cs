using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Combat;
using Retaguardia.Combat.Cadre;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Honours;
using Retaguardia.Combat.Morale;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;
using Retaguardia.Economy.Personnel;
using Retaguardia.Presentation;
using Retaguardia.Progression.Prestige;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>
    /// Hitos y medallas (0.0.64): catálogo y validador; propuestas por combates en línea y por días en el oficio a la
    /// hora en punto; Cruz de Guerra a los jefes de escuadra en posición al rechazar una horda; Medalla de Herido por
    /// derecho; Junta de las 1900 por precedencia y mérito dentro del cupo, con reserva, concesión en el acto y
    /// desestimación; moral de los condecorados con su tope; libro de hitos cerrado en la primera campaña y abierto con
    /// el repliegue (grados, expedientes, efectos y menciones con su condición); legado del libro de honor y de las
    /// condecoraciones del cuadro de veteranos; guardado, partidas anteriores y pestaña HONORES.
    /// </summary>
    public sealed class HonoursTests
    {
        private GameManager _game;
        private HonoursState _honours;
        private GarrisonState _garrison;
        private RearPersonnelState _rear;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            Bind(_game);
            Minutes(1);
        }

        [TearDown]
        public void TearDown() => _game?.Dispose();

        private void Bind(GameManager game)
        {
            _game = game;
            _honours = game.Context.Services.Get<HonoursState>();
            _garrison = game.Context.Services.Get<GarrisonState>();
            _rear = game.Context.Services.Get<RearPersonnelState>();
            _tps = game.Config.TicksPerSecond;
            TestGames.NoUpkeep(game);
        }

        // ---------------------------------------------------------------- Utilidades

        private void Minutes(long minutes) => _game.Step(minutes * _tps);

        private void ToHour()
        {
            long now = _honours.Now;
            Minutes((now / 60 + 1) * 60 - now);
        }

        private void ToJunta() => Minutes(_honours.NextJunta(_honours.Now) - _honours.Now);

        private HonourOrderCommand Order(int id, HonourAction action)
        {
            var c = new HonourOrderCommand(id, action);
            _game.Enqueue(c);
            _game.Step(1);
            return c;
        }

        private HonourDefinition Medal(string abbr) => _honours.Medals.First(m => m.Abbr == abbr);

        private List<Soldier> Posted(int count) => _garrison.Soldiers.Where(s => s.Status == SoldierStatus.Fit && s.Squad != null).Take(count).ToList();

        /// <summary>Pone combates en línea a hombres de la guarnición, como si los hubieran librado.</summary>
        private void SetEngagements(IDictionary<int, int> bySerial)
        {
            JsonObject g = _garrison.CaptureState();
            JsonArray soldiers = g.GetArray("soldiers");
            for (int i = 0; i < soldiers.Count; i++)
            {
                JsonObject o = soldiers[i].AsObject();
                int e;
                if (bySerial.TryGetValue(o.GetInt("n", 0), out e)) o.Set("e", e);
            }

            _garrison.RestoreState(g, null);
        }

        private void SetRearDays(int serial, double days)
        {
            JsonObject r = _rear.CaptureState();
            JsonArray staff = r.GetArray("staff");
            for (int i = 0; i < staff.Count; i++)
            {
                JsonObject o = staff[i].AsObject();
                if (o.GetInt("n", 0) == serial) o.Set("x", days * 1440);
            }

            _rear.RestoreState(r, null);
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

        private GameManager Regroup()
        {
            Minutes(2);
            _game.Context.Counters.Add(PrestigeState.DaysCounter, 6);
            _game.Context.Counters.Add("prod.rounds", 45000);
            Assert.AreEqual(RegroupResult.Ok, Run(new RequestRegroupCommand()).Result);
            RegroupOutcome outcome = RegroupService.Execute(_game, cfg => GameComposition.CreateGame(cfg));
            Assert.IsTrue(outcome.Executed, outcome.Detail);
            _game.Dispose();
            Bind(outcome.Game);
            return outcome.Game;
        }

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private static string Rejects(Action<JsonArray> change)
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Honours));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.Honours, JsonWriter.Write(doc));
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
        public void TheCatalogDefinesTheBoardTheFourMedalsAndTheMilestones()
        {
            GameCatalog c = _game.Context.Services.Get<GameCatalog>();
            Assert.IsTrue(c.HasHonours);
            Assert.AreEqual(1140, c.HonoursBoard.Minute, "La junta se reúne a las 1900.");
            Assert.AreEqual(8, c.HonoursBoard.SquadCap, 1e-9);
            Assert.AreEqual(6, c.HonoursBoard.RearCap, 1e-9);
            CollectionAssert.AreEqual(new[] { "CMC", "CG", "MHC", "CMB" }, c.Medals.Select(m => m.Abbr).ToArray(), "Por orden de precedencia.");
            HonourDefinition cmc = c.Medals[0];
            Assert.AreEqual(HonourDeed.Engagements, cmc.Deed);
            Assert.AreEqual(15, cmc.Threshold, 1e-9);
            Assert.AreEqual(6, cmc.Quota);
            Assert.IsTrue(c.Medals[2].Automatic, "La de herido, por derecho.");
            Assert.AreEqual(HonourSide.Rear, c.Medals[3].Side);
            Assert.AreEqual(7, c.Milestones.Count(m => m.Scope == MilestoneScope.Service));
            Assert.AreEqual(2, c.Milestones.Count(m => m.Scope == MilestoneScope.Campaign));
            HonourDefinition rounds = c.Milestones.First(m => m.Id == "hon.ms.rounds");
            CollectionAssert.AreEqual(new[] { 25000.0, 100000.0, 400000.0 }, rounds.Tiers.Select(t => t.At).ToArray());
            Assert.IsTrue(_honours.Configured);
            Assert.IsTrue(_honours.HasArchive);
            Assert.IsFalse(_honours.BookOpen, "El libro de hitos se abre con el primer repliegue.");
        }

        [Test]
        public void TheValidatorRejectsABrokenBook()
        {
            StringAssert.Contains("abreviatura repetida", Rejects(e => Entry(e, "hon.cg").Set("abbr", "CMC")));
            StringAssert.Contains("el hecho no corresponde a quien se concede", Rejects(e => Entry(e, "hon.cmc").Set("side", "Rear")));
            StringAssert.Contains("la condecoración por derecho no tiene cupo", Rejects(e => Entry(e, "hon.mhc").Set("quota", 4)));
            StringAssert.Contains("cada grado exige una cifra mayor que el anterior", Rejects(e =>
            {
                JsonArray tiers = Entry(e, "hon.ms.rounds").GetArray("tiers");
                tiers[1].AsObject().Set("at", 1000);
            }));
            StringAssert.Contains("un hito de campaña tiene un solo grado", Rejects(e =>
                Entry(e, "hon.ms.intact").GetArray("tiers").Add(new JsonObject().Set("at", 14).Set("reward", 2))));
        }

        // ---------------------------------------------------------------- Propuestas

        [Test]
        public void CombatAndServiceDeedsRaiseProposalsOnTheHourOnce()
        {
            List<Soldier> men = Posted(2);
            SetEngagements(new Dictionary<int, int> { { men[0].Serial, 16 }, { men[1].Serial, 22 } });
            RearStaffMember master = _rear.Staff[0];
            SetRearDays(master.Serial, 31);
            int rearEligible = _rear.Staff.Count(m => m.ExperienceDays >= 30);
            ToHour();
            HonourDefinition cmc = Medal("CMC"), cmb = Medal("CMB");
            Assert.AreEqual(2, _honours.PendingOf(cmc));
            Assert.AreEqual(rearEligible, _honours.PendingOf(cmb), "Cada hombre de retaguardia con 30 días en su oficio.");
            HonourProposal p = _honours.Proposals.First(x => x.Serial == men[1].Serial);
            Assert.AreEqual("22 COMBATES EN LÍNEA", p.Citation);
            Assert.AreEqual(22, p.Merit, 1e-9);
            HonourProposal q = _honours.Proposals.First(x => x.Medal == cmb && x.Serial == master.Serial);
            StringAssert.StartsWith("31 DÍAS EN SU OFICIO DE ", q.Citation);
            Assert.GreaterOrEqual(CountLog(_game, "PROPUESTAS DE RECOMPENSA: CRUZ AL MÉRITO EN COMBATE PARA"), 1);
            int count = _honours.Proposals.Count;
            ToHour();
            Assert.AreEqual(count, _honours.Proposals.Count, "Una sola propuesta por hombre y condecoración.");
        }

        [Test]
        public void ARepelledHordeCountsAndProposesTheWarCrossForEveryPostedCommanderOfTheSector()
        {
            var threat = _game.Context.Services.Get<ThreatState>();
            var perimeter = _game.Context.Services.Get<PerimeterState>();
            FrontSector sector = perimeter.Sectors.First(s => s.Squads.Any(q => q.Status == SquadStatus.Posted && q.Commander != null && q.Commander.Status == SoldierStatus.Fit));
            int commanders = sector.Squads.Count(q => q.Status == SquadStatus.Posted && q.Commander != null && q.Commander.Status == SoldierStatus.Fit);
            Assert.GreaterOrEqual(_honours.SeenHordes, 0, "Toma las hordas anteriores como vistas.");
            JsonObject t = threat.CaptureState();
            t.Set("hordes", threat.TotalHordes + 1);
            var history = new JsonArray();
            history.Add(new JsonObject().Set("w", "D+0 00:05").Set("s", sector.Callsign).Set("t", 240).Set("v", 3).Set("q", 0).Set("m", 0));
            JsonArray old = t.GetArray("history", true);
            for (int i = 0; old != null && i < old.Count; i++) history.Add(old[i]);
            t.Set("history", history);
            threat.RestoreState(t, null);
            Minutes(1);
            Assert.AreEqual(1, _game.Context.Counters.Get(HonoursState.HordesCounter), 1e-9);
            HonourDefinition cg = Medal("CG");
            Assert.AreEqual(commanders, _honours.PendingOf(cg));
            HonourProposal p = _honours.Proposals.First(x => x.Medal == cg);
            StringAssert.StartsWith("HORDA DE 240 INFECTADOS RECHAZADA EN " + sector.Callsign + " EL D+0 00:05 AL MANDO DE ", p.Citation);
            Minutes(1);
            Assert.AreEqual(1, _game.Context.Counters.Get(HonoursState.HordesCounter), 1e-9, "Cada horda se cuenta una sola vez.");
        }

        [Test]
        public void TheWoundMedalIsGrantedByRightToTheManBackOnDutyWithoutQuota()
        {
            Soldier man = Posted(1)[0];
            JsonObject g = _garrison.CaptureState();
            g.GetArray("register").Add(new JsonObject().Set("n", man.Serial).Set("w", man.Name).Set("f", "FUSILERO").Set("q", man.Squad.Callsign)
                .Set("s", man.Squad.Sector != null ? man.Squad.Sector.Callsign : string.Empty).Set("p", "INTERIOR DEL SECTOR").Set("t", 30L * 60)
                .Set("k", (int)CasualtyKind.Wounded).Set("v", 0).Set("r", true));
            _garrison.RestoreState(g, null);
            ToHour();
            HonourDefinition mhc = Medal("MHC");
            Assert.AreEqual(1, _honours.AwardedOf(mhc));
            Assert.AreEqual(0, _honours.PendingOf(mhc), "Sin propuesta.");
            Assert.AreEqual(int.MaxValue, _honours.QuotaLeft(mhc));
            Decoration d = _honours.Decorations.Single(x => x.Medal == mhc);
            Assert.AreEqual(man.Serial, d.Serial);
            Assert.AreEqual("HERIDO EN COMBATE EN INTERIOR DEL SECTOR EL D+0 00:30, VUELVE AL SERVICIO", d.Citation);
            Assert.AreEqual(1, CountLog(_game, "CONCEDIDA POR DERECHO LA MEDALLA DE HERIDO EN COMBATE A " + man.Name));
            ToHour();
            Assert.AreEqual(1, _honours.AwardedOf(mhc), "Una sola vez.");
        }

        // ---------------------------------------------------------------- Junta y órdenes

        [Test]
        public void TheJuntaGrantsByMeritWithinTheQuotaAndLeavesTheHeldProposal()
        {
            List<Soldier> men = Posted(8);
            var engagements = new Dictionary<int, int>();
            for (int i = 0; i < men.Count; i++) engagements[men[i].Serial] = 16 + i;
            SetEngagements(engagements);
            ToHour();
            HonourDefinition cmc = Medal("CMC");
            Assert.AreEqual(8, _honours.PendingOf(cmc));
            HonourProposal top = _honours.Proposals.Where(p => p.Medal == cmc).OrderByDescending(p => p.Merit).First();
            HonourOrderCommand hold = Order(top.Id, HonourAction.Hold);
            Assert.AreEqual(HonourResult.Ok, hold.Result);
            Assert.IsTrue(top.Held);
            ToJunta();
            Assert.AreEqual(6, _honours.AwardedOf(cmc), "El cupo de la campaña.");
            Assert.AreEqual(0, _honours.QuotaLeft(cmc));
            var granted = _honours.Decorations.Where(d => d.Medal == cmc).Select(d => engagements[d.Serial]).OrderByDescending(e => e).ToArray();
            CollectionAssert.AreEqual(new[] { 22, 21, 20, 19, 18, 17 }, granted, "Por mérito, sin la reservada (23).");
            Assert.AreEqual(2, _honours.PendingOf(cmc), "La reservada y la que quedó fuera del cupo.");
            Assert.AreEqual(1, CountLog(_game, "JUNTA DE RECOMPENSAS: CONCEDIDAS"));
            Assert.AreEqual(_honours.Board.Minute, _honours.Now % 1440);

            HonourOrderCommand award = Order(top.Id, HonourAction.Award);
            Assert.AreEqual(HonourResult.QuotaSpent, award.Result);
            Assert.AreEqual("SIN CUPO DE CMC EN LA CAMPAÑA: 6 DE 6 CONCEDIDAS", award.Detail);
            HonourOrderCommand dismiss = Order(top.Id, HonourAction.Dismiss);
            Assert.AreEqual(HonourResult.Ok, dismiss.Result);
            Assert.IsNull(_honours.FindProposal(top.Id));
            Assert.IsTrue(_honours.Dismissed(cmc, top.Serial));
            ToHour();
            Assert.IsFalse(_honours.Proposed(cmc, top.Serial), "La desestimada no se vuelve a proponer en la campaña.");
            Assert.AreEqual(HonourResult.Unknown, Order(9999, HonourAction.Award).Result);
            ToJunta();
            Assert.AreEqual(6, _honours.AwardedOf(cmc), "Sin cupo, la junta no concede más cruces en la campaña.");
            Assert.AreEqual(1, _honours.PendingOf(cmc), "La que quedó fuera del cupo sigue en la relación.");
        }

        [Test]
        public void TheCommandAwardsInTheActAndADecoratedSquadGainsMoraleUpToItsCap()
        {
            Squad squad = _garrison.Squads.First(q => q.Status == SquadStatus.Posted && _garrison.Soldiers.Count(m => m.Squad == q && m.Status == SoldierStatus.Fit) >= 3);
            List<Soldier> men = _garrison.Soldiers.Where(m => m.Squad == squad && m.Status == SoldierStatus.Fit).Take(3).ToList();
            SetEngagements(men.ToDictionary(m => m.Serial, m => 20));
            ToHour();
            Squad live = _garrison.Squads.First(q => q.Id == squad.Id);
            Assert.AreEqual(0, _honours.SquadHonour(live), 1e-12);
            HonourProposal first = _honours.Proposals.First(p => p.Serial == men[0].Serial);
            HonourOrderCommand c = Order(first.Id, HonourAction.Award);
            Assert.AreEqual(HonourResult.Ok, c.Result);
            Assert.IsNotNull(c.Granted);
            Assert.IsFalse(c.Granted.Posthumous);
            Assert.AreEqual(1, CountLog(_game, "CONCEDIDA POR EL MANDO LA CRUZ AL MÉRITO EN COMBATE A " + men[0].Name));
            Assert.AreEqual(3, _honours.SquadHonour(live), 1e-12);
            var morale = _game.Context.Services.Get<MoraleState>();
            var parts = new List<MoraleFactor>();
            morale.FrontTarget(live, _honours.Now, parts);
            Assert.AreEqual(3, parts.Single(p => p.Name == "CONDECORADOS EN LA ESCUADRA").Points, 1e-12);
            foreach (HonourProposal p in _honours.Proposals.Where(p => p.Medal.Abbr == "CMC").ToList()) Order(p.Id, HonourAction.Award);
            Assert.AreEqual(8, _honours.SquadHonour(live), 1e-12, "Tres cruces dan 9: tope de 8 por escuadra.");
            Assert.AreEqual(3, _honours.Serving(HonourSide.Front));
        }

        // ---------------------------------------------------------------- Hitos

        [Test]
        public void TheBookOfMilestonesOpensWithTheRegroupAndCreditsTiersDossiersAndEffects()
        {
            _game.Context.Counters.Add("prod.rounds", 30000);
            Minutes(2);
            MilestoneProgress rounds = _honours.FindMilestone("hon.ms.rounds");
            Assert.AreEqual(0, rounds.Tier, "En la primera campaña solo se lleva la cuenta.");
            Assert.AreEqual(30000, _honours.ValueOf(rounds), 1e-9);
            Assert.IsFalse(_game.Context.Modifiers.HasSource(HonoursState.Source(rounds.Definition)));

            Regroup();
            Minutes(1);
            Assert.IsTrue(_honours.BookOpen);
            rounds = _honours.FindMilestone("hon.ms.rounds");
            Assert.AreEqual(75000, rounds.Past, 1e-9, "Lo fabricado en la campaña 1 cuenta para el servicio.");
            Assert.AreEqual(1, rounds.Tier);
            Assert.AreEqual(2, rounds.TierCampaigns[0], "Inscrito al abrir la campaña 2.");
            IReadOnlyList<Retaguardia.Core.Modifiers.StatModifier> fx = _game.Context.Modifiers.GetSource(HonoursState.Source(rounds.Definition));
            Assert.AreEqual(1, fx.Count);
            Assert.AreEqual(0.01, fx[0].Value, 1e-12);
            Assert.GreaterOrEqual(_honours.TotalReward, 1);
            Assert.AreEqual(1, CountLog(_game, "HITO DEL MANDO: PRODUCCIÓN DE MUNICIÓN, GRADO I"));
            var eco = _game.Context.Services.Get<EconomyState>();
            double before = eco.Base.Get(eco.Catalog.Require("res.dossiers"));
            _game.Context.Counters.Add("prod.rounds", 30000);
            Minutes(1);
            Assert.AreEqual(2, rounds.Tier, "105 000 cartuchos en el servicio.");
            Assert.AreEqual(0.02, _game.Context.Modifiers.GetSource(HonoursState.Source(rounds.Definition))[0].Value, 1e-12, "Efecto por grado.");
            Assert.AreEqual(before + 2, eco.Base.Get(eco.Catalog.Require("res.dossiers")), 1e-9, "El grado II ingresa 2 expedientes.");
        }

        [Test]
        public void TheTiersWaitingForTheRegroupAreForecastAndTheSecondCampaignOpensWithExactlyThem()
        {
            Minutes(2);
            _game.Context.Counters.Add(PrestigeState.DaysCounter, 6);
            _game.Context.Counters.Add("prod.rounds", 110000);
            Minutes(1);
            double dividend = _honours.RegroupDividend("res.dossiers");
            Assert.AreEqual(3, dividend, 1e-9, "Producción de munición: grado I (1) y grado II (2) a la espera del repliegue.");
            Assert.AreEqual(0, _honours.RegroupDividend("res.scrap"), 1e-9, "Solo cuenta el artículo del archivo.");

            var prestige = _game.Context.Services.Get<PrestigeState>();
            var labels = new List<string>();
            double forecast = prestige.Held + prestige.Earned + prestige.Dividend(_game.Context.Services.All, labels);
            Assert.AreEqual(prestige.Held + prestige.Earned + 3, forecast, 1e-9);
            CollectionAssert.AreEqual(new[] { "3 DE HITOS DEL MANDO" }, labels);
            var model = new PrestigeModel();
            model.Refresh(_game);
            StringAssert.Contains("TRAS EL REPLIEGUE: " + Math.Floor(forecast + 1e-9) + " EXPEDIENTES EN ARCHIVO (" + prestige.Earned + " DE LA VALORACIÓN, 3 DE HITOS DEL MANDO)",
                model.NextText);

            Assert.AreEqual(RegroupResult.Ok, Run(new RequestRegroupCommand()).Result);
            RegroupOutcome outcome = RegroupService.Execute(_game, cfg => GameComposition.CreateGame(cfg));
            Assert.IsTrue(outcome.Executed, outcome.Detail);
            _game.Dispose();
            Bind(outcome.Game);
            Minutes(1);
            var eco = _game.Context.Services.Get<EconomyState>();
            Assert.AreEqual(forecast, eco.TotalOf(eco.Catalog.Require("res.dossiers")), 1e-9, "La campaña 2 abre con los expedientes anunciados.");
            Assert.AreEqual(0, _honours.RegroupDividend("res.dossiers"), 1e-9, "Con el libro abierto los grados se inscriben al alcanzarse.");
        }

        [Test]
        public void ACampaignMentionNeedsItsConditionAndIsEarnedOncePerCampaign()
        {
            Regroup();
            Minutes(1);
            _game.Context.Counters.Add(CombatCounters.Killed, 25);
            _game.Context.Counters.Add(PrestigeState.DaysCounter, 7);
            Minutes(1);
            MilestoneProgress intact = _honours.FindMilestone("hon.ms.intact"), losses = _honours.FindMilestone("hon.ms.losses");
            Assert.IsTrue(intact.EarnedNow);
            Assert.AreEqual(1, intact.Earned);
            Assert.IsFalse(losses.EarnedNow, "25 muertos en combate pasan de los 20.");
            Assert.IsFalse(_honours.GuardHolds(losses));
            Assert.AreEqual(1, _honours.CampaignMentions);
            Assert.AreEqual(1, CountLog(_game, "MENCIÓN DEL ALTO MANDO EN LA CAMPAÑA 2: PERÍMETRO ÍNTEGRO"));
            _game.Context.Counters.Add(PrestigeState.DaysCounter, 3);
            Minutes(1);
            Assert.AreEqual(1, intact.Earned, "Una sola vez por campaña.");
        }

        // ---------------------------------------------------------------- Legado

        [Test]
        public void TheRollTheTotalsAndTheCadreMedalsPassWithTheRegroup()
        {
            var cadre = _game.Context.Services.Get<CadreState>();
            var candidates = new List<CadreCandidate>();
            cadre.Proposal(CadreKind.Front, candidates);
            CadreCandidate veteran = candidates.First(c => c.Selected);
            Soldier man = _garrison.BySerial(veteran.Serial);
            Soldier other = Posted(20).First(s => candidates.All(c => c.Serial != s.Serial));
            SetEngagements(new Dictionary<int, int> { { man.Serial, 20 }, { other.Serial, 18 } });
            ToHour();
            foreach (HonourProposal p in _honours.Proposals.Where(p => p.Medal.Abbr == "CMC").ToList()) Order(p.Id, HonourAction.Award);
            Assert.AreEqual(2, _honours.TotalAwarded);
            string name = man.Name;

            Regroup();
            Minutes(1);
            Assert.AreEqual(2, _honours.Campaign);
            Assert.AreEqual(0, _honours.CampaignAwarded, "El cupo es por campaña.");
            Assert.AreEqual(2, _honours.TotalAwarded);
            Assert.AreEqual(2, _honours.Roll.Count, "El libro de honor pasa con el repliegue.");
            Assert.AreEqual(0, _honours.Proposals.Count);
            Assert.AreEqual(1, _honours.Inherited, "Solo la del hombre que pasa con el cuadro.");
            Decoration d = _honours.Decorations.Single();
            Assert.IsTrue(d.Inherited);
            Assert.AreEqual(1, d.Campaign);
            Assert.AreEqual(name, d.Name);
            Soldier holder = _garrison.BySerial(d.Serial);
            Assert.IsNotNull(holder, "Reasignada a su número en la campaña nueva.");
            Assert.AreEqual(3, _honours.SquadHonour(holder.Squad), 1e-12);
            Assert.AreEqual(1, CountLog(_game, "LIBRO DE HITOS DEL MANDO EN LA CAMPAÑA 2"));
        }

        // ---------------------------------------------------------------- Guardado

        [Test]
        public void SaveAndLoadKeepProposalsDecorationsAndTheBook()
        {
            List<Soldier> men = Posted(3);
            SetEngagements(men.ToDictionary(m => m.Serial, m => 17));
            ToHour();
            Order(_honours.Proposals.First(p => p.Medal.Abbr == "CMC").Id, HonourAction.Award);
            Order(_honours.Proposals.First(p => p.Medal.Abbr == "CMC").Id, HonourAction.Hold);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                TestGames.NoUpkeep(load.Game);
                HonoursState copy = load.Game.Context.Services.Get<HonoursState>();
                Assert.AreEqual(_honours.Proposals.Count, copy.Proposals.Count);
                Assert.AreEqual(_honours.HeldCount(), copy.HeldCount());
                Assert.AreEqual(_honours.Decorations.Count, copy.Decorations.Count);
                Assert.AreEqual(_honours.CampaignAwarded, copy.CampaignAwarded);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                ToJunta();
                load.Game.Step((_honours.Now - copy.Now) * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "La misma junta tras la carga.");
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void ASaveFromBeforeTheHonoursOpensAnEmptyBook()
        {
            _honours.RestoreState(new JsonObject(), null);
            Assert.AreEqual(1, _honours.Campaign);
            Assert.AreEqual(0, _honours.Proposals.Count);
            Assert.AreEqual(0, _honours.Decorations.Count);
            Assert.AreEqual(0, _honours.TiersReached());
            Assert.AreEqual(-1, _honours.SeenHordes);
            Minutes(1);
            Assert.AreEqual(_game.Context.Services.Get<ThreatState>().TotalHordes, _honours.SeenHordes, "Las hordas anteriores no se cuentan.");
        }

        // ---------------------------------------------------------------- Presentación

        [Test]
        public void TheHonoursTabShowsTheJuntaAndTheBookWithoutTouchingTheGame()
        {
            List<Soldier> men = Posted(2);
            SetEngagements(men.ToDictionary(m => m.Serial, m => 19));
            ToHour();
            var cc = new CommandCenterModel();
            cc.Tabs.Refresh(null);
            ulong hash = _game.ComputeStateHash();
            Assert.IsTrue(cc.Tabs.Select(CommandTab.Honours));
            cc.RefreshSlow(_game, null, null);
            Assert.AreEqual(hash, _game.ComputeStateHash(), "La pestaña solo lee.");
            HonoursModel m = cc.Honours;
            Assert.IsTrue(m.Visible);
            Assert.AreEqual("HONORES", cc.Tabs.Get(CommandTab.Honours).Label);
            Assert.AreEqual("F10", cc.Tabs.Get(CommandTab.Honours).Hotkey);
            StringAssert.StartsWith("JUNTA DE RECOMPENSAS · CAMPAÑA 1 · PRÓXIMA JUNTA D+0 19:00", m.HeaderText);
            Assert.AreEqual(4, m.Quotas.Count);
            StringAssert.StartsWith("0 DE 6 CONCEDIDAS · 2 PROPUESTAS", m.Quotas[0].Text);
            StringAssert.StartsWith("POR DERECHO", m.Quotas[2].Text);
            HonourProposalRow row = m.Proposals.First(r => r.Abbr == "CMC");
            Assert.IsTrue(row.InQuota);
            Assert.AreEqual("CONCEDIDA EN LA JUNTA DE LAS 1900", row.StatusText);
            Assert.AreEqual("RESERVAR", row.HoldLabel);
            Assert.AreEqual(9, m.Milestones.Count);
            StringAssert.StartsWith("EL LIBRO DE HITOS SE ABRE CON EL PRIMER REPLIEGUE", m.MilestonesText);
            HonourOrderCommand c = HonoursModel.Order(_game, row, HonourAction.Hold);
            _game.Step(1);
            Assert.AreEqual(HonourResult.Ok, c.Result);
            cc.RefreshSlow(_game, null, null);
            Assert.AreEqual("LEVANTAR RESERVA", m.Find(row.Id).HoldLabel);
            Assert.AreEqual("RESERVADA POR EL MANDO", m.Find(row.Id).StatusText);
        }

        [Test]
        public void TheHonoursTabKeepsWhatItComposedUntilAMilestoneCounterMoves()
        {
            List<Soldier> men = Posted(2);
            SetEngagements(men.ToDictionary(m => m.Serial, m => 19));
            ToHour();
            var model = new HonoursModel();
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            MilestoneRow row = model.Milestones[0];
            string header = model.HeaderText, value = row.ValueText;
            model.Refresh(_game);
            Assert.AreSame(header, model.HeaderText, "Sin ciclo ni orden de por medio, el panel conserva lo que compuso.");
            Assert.AreSame(value, model.Milestones[0].ValueText);

            // Un contador que el libro no lee (el gasóleo que queman los grupos en cada ciclo) no lo recompone.
            _game.Context.Counters.Add("ind.power.fuel.burned", 3);
            model.Refresh(_game);
            Assert.AreSame(header, model.HeaderText, "Lo que no se leyó al componer no cuenta.");

            // Los contadores de los hitos cambian fuera del minuto: el libro los sigue.
            _game.Context.Counters.Add(_honours.FindMilestone(row.Id).Definition.Counter, 1000);
            model.Refresh(_game);
            Assert.AreNotEqual(value, model.Milestones[0].ValueText);
        }

        // ---------------------------------------------------------------- Textos compuestos (0.0.93)

        /// <summary>Lo que la pestaña HONORES decía con sus concatenaciones de la 0.0.88, frente a lo que dice ahora.</summary>
        private int OldAndNow(HonoursModel m, string where)
        {
            HonoursState s = _honours;
            int checks = 0;
            void Same(string expected, string actual, string what)
            {
                Assert.AreEqual(expected, actual, where + " · " + what);
                checks++;
            }

            string When(long x) => HonoursState.When(x);
            string N(double x) => HonoursState.Number(x);
            long now = Math.Max(0, s.Now);
            Same("JUNTA DE RECOMPENSAS · CAMPAÑA " + s.Campaign + " · PRÓXIMA JUNTA " + When(s.NextJunta(now)), m.HeaderText, "cabecera");
            int held = s.HeldCount(), front = s.Serving(HonourSide.Front), rear = s.Serving(HonourSide.Rear);
            Same("CONCEDIDAS EN LA CAMPAÑA " + s.CampaignAwarded + " · PROPUESTAS PENDIENTES " + s.Proposals.Count
                 + (held > 0 ? " (" + held + (held == 1 ? " RESERVADA)" : " RESERVADAS)") : string.Empty)
                 + " · CONDECORADOS EN SERVICIO: " + front + " DEL FRENTE Y " + rear + " DE RETAGUARDIA", m.SummaryText, "resumen");

            Assert.AreEqual(s.Medals.Count, m.Quotas.Count, where);
            for (int i = 0; i < s.Medals.Count; i++)
            {
                HonourDefinition d = s.Medals[i];
                HonourQuotaRow r = m.Quotas[i];
                int awarded = s.AwardedOf(d), pending = s.PendingOf(d);
                string rule;
                switch (d.Deed)
                {
                    case HonourDeed.Engagements: rule = N(d.Threshold) + " COMBATES EN LÍNEA"; break;
                    case HonourDeed.Horde: rule = "JEFE DE ESCUADRA EN POSICIÓN AL RECHAZAR UNA HORDA"; break;
                    case HonourDeed.Wounded: rule = "HERIDO EN COMBATE QUE VUELVE AL SERVICIO"; break;
                    default: rule = N(d.Threshold) + " DÍAS EN SU OFICIO"; break;
                }

                Assert.AreEqual(d.Abbr, r.Abbr, where);
                Assert.AreEqual(d.Name, r.Name, where);
                Assert.AreEqual(d.Automatic, r.Automatic, where);
                Same(d.Automatic
                    ? "POR DERECHO · " + awarded + (awarded == 1 ? " CONCEDIDA" : " CONCEDIDAS")
                    : awarded + " DE " + d.Quota + " CONCEDIDAS · " + pending + (pending == 1 ? " PROPUESTA" : " PROPUESTAS"), r.Text, "cupo " + d.Abbr);
                Same(rule + (d.Morale > 0 ? " · MORAL +" + N(d.Morale) + (d.Side == HonourSide.Front ? " A SU ESCUADRA" : " A LA RETAGUARDIA") : string.Empty), r.RuleText, "regla " + d.Abbr);
                Assert.AreEqual(d.Automatic || d.Quota <= 0 ? 0 : Math.Min(1, (double)awarded / d.Quota), r.Fill, 0, where);
                Assert.AreEqual(!d.Automatic && s.QuotaLeft(d) <= 0, r.Spent, where);
            }

            var order = new List<HonourProposal>();
            s.InOrder(order);
            var left = new Dictionary<HonourDefinition, int>();
            for (int i = 0; i < s.Medals.Count; i++) left[s.Medals[i]] = s.QuotaLeft(s.Medals[i]);
            string junta = "CONCEDIDA EN LA JUNTA DE LAS " + (s.Board.Minute / 60).ToString("00") + (s.Board.Minute % 60).ToString("00");
            int n = 0;
            for (int i = 0; i < order.Count; i++)
            {
                HonourProposal p = order[i];
                int quota = left[p.Medal];
                bool inQuota = !p.Held && quota > 0;
                if (inQuota) left[p.Medal] = quota - 1;
                string status = p.Held ? "RESERVADA POR EL MANDO" : inQuota ? junta : s.QuotaLeft(p.Medal) <= 0 ? "SIN CUPO EN LA CAMPAÑA" : "QUEDA FUERA DEL CUPO";
                if (p.Medal.Side == HonourSide.Front && s.Garrison.BySerial(p.Serial) == null) status += " · NO FIGURA EN LA GUARNICIÓN";
                if (n >= HonoursModel.MaxProposalRows) continue;
                HonourProposalRow r = m.Proposals[n++];
                bool can = s.QuotaLeft(p.Medal) > 0;
                Assert.AreEqual(p.Id, r.Id, where);
                Assert.AreEqual(p.Medal.Abbr, r.Abbr, where);
                Assert.AreEqual(p.Name, r.Name, where);
                Assert.AreEqual(p.Detail, r.Detail, where);
                Assert.AreEqual(p.Citation, r.Citation, where);
                Same(status, r.StatusText, "propuesta " + p.Id);
                Same("PROPUESTA " + When(p.Raised) + " · " + p.Medal.Name, r.RaisedText, "propuesta " + p.Id);
                Assert.AreEqual(p.Held, r.Held, where);
                Assert.AreEqual(inQuota, r.InQuota, where);
                Assert.AreEqual(can, r.CanAward, where);
                Same(can ? string.Empty : "SIN CUPO DE " + p.Medal.Abbr + " EN LA CAMPAÑA", r.AwardReason, "propuesta " + p.Id);
                Same(p.Held ? "LEVANTAR RESERVA" : "RESERVAR", r.HoldLabel, "propuesta " + p.Id);
            }

            Assert.AreEqual(n, m.Proposals.Count, where);
            n = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = s.Decorations.Count - 1; i >= 0 && n < HonoursModel.MaxDecorationRows; i--)
                {
                    Decoration d = s.Decorations[i];
                    if (d.Serving != (pass == 0)) continue;
                    DecorationRow r = m.Decorations[n++];
                    string status;
                    if (!d.Serving) status = HonoursState.FateText(d.Fate) + (d.FateAt >= 0 ? " · " + When(d.FateAt) : string.Empty);
                    else if (d.Medal.Morale <= 0) status = "EN SERVICIO";
                    else if (d.Medal.Side == HonourSide.Front)
                    {
                        Soldier x = s.Garrison.BySerial(d.Serial);
                        status = x != null && x.Squad != null ? "EN SERVICIO · MORAL +" + N(d.Medal.Morale) + " A " + x.Squad.Callsign : "EN SERVICIO · FUERA DE ESCUADRA";
                    }
                    else status = "EN SERVICIO · MORAL +" + N(d.Medal.Morale) + " A LA RETAGUARDIA";

                    Assert.AreEqual(d.Medal.Abbr, r.Abbr, where);
                    Assert.AreEqual(d.Name, r.Name, where);
                    Assert.AreEqual(d.Detail, r.Detail, where);
                    Assert.AreEqual(d.Citation, r.Citation, where);
                    Same("CAMPAÑA " + d.Campaign + " · " + When(d.Minute) + (d.Inherited ? " · HEREDADA CON EL CUADRO" : d.Posthumous ? " · A TÍTULO PÓSTUMO" : string.Empty),
                        r.WhenText, "condecorado " + d.Serial);
                    Same(status, r.StatusText, "condecorado " + d.Serial);
                    Assert.AreEqual(d.Fate, r.Fate, where);
                    Assert.AreEqual(d.Inherited, r.Inherited, where);
                    Assert.AreEqual(d.Posthumous, r.Posthumous, where);
                }
            }

            Assert.AreEqual(n, m.Decorations.Count, where);
            double squads = 0;
            int decorated = 0;
            for (int i = 0; i < s.Garrison.Squads.Count; i++)
            {
                double h = s.SquadHonour(s.Garrison.Squads[i]);
                if (h <= 1e-9) continue;
                squads += h;
                decorated++;
            }

            Same("MORAL DE LOS CONDECORADOS: +" + N(squads) + " EN " + decorated + (decorated == 1 ? " ESCUADRA" : " ESCUADRAS") + " (TOPE "
                 + N(s.Board.SquadCap) + " POR ESCUADRA) · +" + N(s.RearHonour()) + " EN LA RETAGUARDIA (TOPE " + N(s.Board.RearCap) + ")", m.MoraleText, "moral");
            Assert.AreEqual(s.Milestones.Count, m.Milestones.Count, where);
            for (int i = 0; i < s.Milestones.Count; i++)
            {
                MilestoneProgress p = s.Milestones[i];
                HonourDefinition d = p.Definition;
                MilestoneRow r = m.Milestones[i];
                double value = s.ValueOf(p);
                string w = "hito " + d.Id;
                Assert.AreEqual(d.Id, r.Id, where);
                Assert.AreEqual(d.Name, r.Name, where);
                Assert.AreEqual(d.Scope, r.Scope, where);
                Assert.AreEqual(p.Maxed, r.Maxed, where);
                if (d.Scope == MilestoneScope.Service)
                {
                    HonourTier next = p.Next;
                    double from = p.Tier > 0 ? d.Tiers[p.Tier - 1].At : 0;
                    Same(p.Tier > 0 ? "GRADO " + HonoursState.Roman(p.Tier) + " DE " + HonoursState.Roman(d.Tiers.Count) : "SIN GRADO", r.TierText, w);
                    Same(next != null ? N(value) + " DE " + N(next.At) + " " + d.Label + " EN EL SERVICIO" : N(value) + " " + d.Label + " EN EL SERVICIO", r.ValueText, w);
                    Assert.AreEqual(next != null ? Math.Max(0, Math.Min(1, (value - from) / Math.Max(1e-9, next.At - from))) : 1, r.Fill, 0, where);
                    Same(d.Legend.Length > 0 ? d.Legend + (p.Tier > 0 ? " · EN VIGOR × " + p.Tier : " · SIN EFECTO AÚN") : string.Empty, r.LegendText, w);
                    Same(!s.BookOpen && next != null && value >= next.At - 1e-9
                        ? "GRADO CUMPLIDO: SE INSCRIBE CON EL PRIMER REPLIEGUE"
                        : next != null ? "SIGUIENTE GRADO: " + N(next.Reward) + (next.Reward == 1 ? " EXPEDIENTE" : " EXPEDIENTES") : "TODOS LOS GRADOS ALCANZADOS", r.RewardText, w);
                    Same(string.Empty, r.GuardText, w);
                    bool now2 = false;
                    for (int k = 0; k < p.Tier; k++) if (p.TierCampaigns[k] == s.Campaign) now2 = true;
                    Assert.AreEqual(now2, r.ReachedNow, where);
                    Assert.IsFalse(r.Broken, where);
                }
                else
                {
                    HonourTier t = d.Tiers[0];
                    bool holds = s.GuardHolds(p);
                    Same(p.EarnedNow ? "MENCIÓN GANADA EN ESTA CAMPAÑA" : p.Earned > 0 ? "GANADA EN " + p.Earned + (p.Earned == 1 ? " CAMPAÑA" : " CAMPAÑAS") : "SIN MENCIÓN", r.TierText, w);
                    Same(N(Math.Min(value, t.At)) + " DE " + N(t.At) + " " + d.Label, r.ValueText, w);
                    Assert.AreEqual(Math.Max(0, Math.Min(1, value / Math.Max(1e-9, t.At))), r.Fill, 0, where);
                    Same(string.Empty, r.LegendText, w);
                    Same("MENCIÓN: " + N(t.Reward) + (t.Reward == 1 ? " EXPEDIENTE" : " EXPEDIENTES") + (s.BookOpen ? string.Empty : " · DESDE LA CAMPAÑA 2"), r.RewardText, w);
                    Same(d.Guard.Length > 0
                        ? d.GuardLabel + ": " + (p.EarnedNow ? "CUMPLIDA" : holds ? "SE CUMPLE" : "NO SE CUMPLE") + " (" + N(s.GuardOf(p)) + " DE " + N(d.GuardMax) + ")"
                        : string.Empty, r.GuardText, w);
                    Assert.AreEqual(p.EarnedNow, r.ReachedNow, where);
                    Assert.AreEqual(!p.EarnedNow && !holds, r.Broken, where);
                }
            }

            int mentions = s.MentionsTotal();
            Same((s.BookOpen ? string.Empty : "EL LIBRO DE HITOS SE ABRE CON EL PRIMER REPLIEGUE ESTRATÉGICO: LOS GRADOS SE INSCRIBEN AL ABRIR LA CAMPAÑA 2 · ")
                 + "LIBRO DE HITOS: " + s.TiersReached() + " DE " + s.TiersTotal() + " GRADOS DE SERVICIO · " + mentions
                 + (mentions == 1 ? " MENCIÓN DE CAMPAÑA" : " MENCIONES DE CAMPAÑA") + " · " + N(s.TotalReward)
                 + " EXPEDIENTES INGRESADOS (" + N(s.CampaignReward) + " EN ESTA CAMPAÑA)", m.MilestonesText, "libro");
            Same("CONCEDIDAS EN TODAS LAS CAMPAÑAS " + s.TotalAwarded + " · A TÍTULO PÓSTUMO " + s.TotalPosthumous + " · CONDECORADOS CAÍDOS "
                 + s.FallenDecorated + " · HEREDADAS CON EL CUADRO " + s.Inherited, m.TotalsText, "totales");
            var roll = new List<string>();
            for (int i = 0; i < s.Roll.Count && roll.Count < HonoursModel.MaxRollRows; i++)
            {
                HonourRollEntry e = s.Roll[i];
                roll.Add(e.Abbr + " · " + e.Name + (e.Posthumous ? " · A TÍTULO PÓSTUMO" : string.Empty) + " · CAMPAÑA " + e.Campaign + ", "
                         + When(e.Minute) + (e.Citation.Length > 0 ? " · " + e.Citation : string.Empty));
            }

            CollectionAssert.AreEqual(roll, m.Roll, where + " · libro de honor");
            var journal = new List<string>();
            for (int i = 0; i < s.Journal.Count && i < HonoursModel.MaxJournalRows; i++) journal.Add(When(s.Journal[i].Minute) + " · " + s.Journal[i].Text);
            CollectionAssert.AreEqual(journal, m.Journal, where + " · diario");
            return checks + roll.Count + journal.Count;
        }

        /// <summary>Los textos de la pestaña por secciones: cabecera, cupos, propuestas, condecorados, hitos, libro de honor y diario.</summary>
        private static List<List<string>> TextsOf(HonoursModel m)
        {
            var quotas = new List<string>();
            foreach (HonourQuotaRow r in m.Quotas) quotas.AddRange(new[] { r.Text, r.RuleText });
            var proposals = new List<string>();
            foreach (HonourProposalRow r in m.Proposals) proposals.AddRange(new[] { r.StatusText, r.RaisedText, r.AwardReason, r.HoldLabel });
            var decorations = new List<string>();
            foreach (DecorationRow r in m.Decorations) decorations.AddRange(new[] { r.WhenText, r.StatusText });
            var milestones = new List<string>();
            foreach (MilestoneRow r in m.Milestones) milestones.AddRange(new[] { r.TierText, r.ValueText, r.LegendText, r.RewardText, r.GuardText });
            return new List<List<string>>
            {
                new List<string> { m.HeaderText, m.SummaryText, m.MoraleText, m.MilestonesText, m.TotalsText },
                quotas, proposals, decorations, milestones, m.Roll.ToList(), m.Journal.ToList(),
            };
        }

        [Test]
        public void TheHonoursTabComposesWhatTheOldConcatenationsSaidAndKeepsWhatItSays()
        {
            var model = new HonoursModel();
            int checks = 0, kept = 0, changed = 0, fresh = 0;
            void Step(string where)
            {
                List<List<string>> before = TextsOf(model);
                int composed = model.Compositions, changedBefore = changed;
                model.Refresh(_game);
                checks += OldAndNow(model, where);
                List<List<string>> after = TextsOf(model);
                for (int k = 0; k < after.Count; k++)
                {
                    if (before[k].Count != after[k].Count) continue;
                    for (int i = 0; i < after[k].Count; i++)
                    {
                        if (before[k][i] != after[k][i]) changed++;
                        else if (before[k][i].Length > 0)
                        {
                            Assert.AreSame(before[k][i], after[k][i], where + ": lo que dice lo mismo es la misma cadena.");
                            kept++;
                        }
                    }
                }

                var other = new HonoursModel();
                other.Refresh(_game);
                List<List<string>> fromScratch = TextsOf(other);
                for (int k = 0; k < after.Count; k++) CollectionAssert.AreEqual(fromScratch[k], after[k], where + ": como una pestaña recién creada.");
                fresh++;
                if (changed > changedBefore) Assert.Greater(model.Compositions, composed, where + ": lo que cambia, lo cuenta al recomponer.");
                int compositions = model.Compositions;
                model.Refresh(_game);
                Assert.AreEqual(compositions, model.Compositions, where + ": sin ciclo de por medio, no recompone.");
            }

            Step("inicio");
            List<Soldier> men = Posted(9);
            SetEngagements(men.ToDictionary(m => m.Serial, m => 19 + m.Serial % 3));
            RearStaffMember master = _rear.Staff.First();
            SetRearDays(master.Serial, 31);
            ToHour();
            Step("propuestas");
            HonourProposal[] cmc = _honours.Proposals.Where(p => p.Medal.Abbr == "CMC").ToArray();
            Assert.Greater(cmc.Length, 6, "Más propuestas que cupo.");
            Assert.AreEqual(HonourResult.Ok, Order(cmc[0].Id, HonourAction.Hold).Result);
            Step("reservada");
            Assert.AreEqual(HonourResult.Ok, Order(cmc[1].Id, HonourAction.Award).Result);
            Assert.AreEqual(HonourResult.Ok, Order(cmc[2].Id, HonourAction.Award).Result);
            Step("concedidas en el acto");
            _game.Context.Counters.Add("prod.rounds", 80000);
            Minutes(1);
            Step("grado cumplido a la espera del repliegue");
            _game.Context.Counters.Add("cmb.recapture.won", 1);
            Minutes(1);
            Step("grado justo en su cifra");
            StringAssert.Contains("GRADO CUMPLIDO", model.Milestones.Single(r => r.Id == "hon.ms.recaptured").RewardText, "Justo en la cifra del grado, también se cumple.");
            ToJunta();
            Step("junta");
            Assert.AreEqual(HonourResult.Ok, Order(cmc[0].Id, HonourAction.Hold).Result);
            Step("reserva levantada sin cupo");
            for (int h = 0; h < 4; h++)
            {
                ToHour();
                Step("hora " + h);
            }

            // Estados restaurados: cada suerte, grado, mención, libro de honor y diario.
            JsonObject saved = _honours.CaptureState();
            HonourDefinition[] medals = _honours.Medals.ToArray();
            HonourDefinition rearMedal = medals.First(m => m.Side == HonourSide.Rear);
            Soldier reserve = _garrison.Soldiers.First(x => x.Squad == null);
            int states = 0;
            for (int v = 0; v < 20; v++)
            {
                JsonObject state = JsonReader.ParseObject(JsonWriter.Write(saved));
                state.Set("campaign", 1 + v % 3);
                state.Set("now", v == 0 ? -1 : 37L * v * v);
                state.Set("creward", v * 1.5);
                state.Set("reward", v * 750.25);
                JsonObject counts = state.GetObject("counts");
                for (int k = 0; k < medals.Length; k++) counts.Set(medals[k].Id, (v + k) % 3);
                var decorations = new JsonArray();
                for (int k = 0; k < (v * 7) % 23; k++)
                {
                    HonourDefinition m = medals[(v + k) % medals.Length];
                    // Los que ya no figuran, los de las escuadras, un maestro y uno de la reserva, sin escuadra.
                    int serial = k % 4 == 3 ? 99000 + k : k % 2 == 0 ? men[k % men.Count].Serial : k % 8 == 5 ? reserve.Serial : master.Serial;
                    decorations.Add(new JsonObject().Set("m", m.Id).Set("n", serial).Set("w", "SOLDADO " + k).Set("d", "DETALLE " + k).Set("c", k % 3 == 0 ? string.Empty : "CITA " + k)
                        .Set("cp", 1 + k % 2).Set("at", 97L * k).Set("p", k % 5 == 1).Set("i", k % 7 == 2).Set("f", (v + k) % 4).Set("fa", k % 3 == 1 ? -1 : k % 6 == 0 ? 0 : 1440L * k + 7));
                }

                state.Set("decorations", decorations);
                var roll = new JsonArray();
                for (int k = 0; k < (v * 5) % 17; k++)
                {
                    roll.Add(new JsonObject().Set("w", "CABO " + k).Set("m", medals[k % medals.Length].Id).Set("ab", medals[k % medals.Length].Abbr).Set("cp", 1 + k % 3)
                        .Set("at", 61L * k).Set("c", k % 2 == 0 ? string.Empty : "POR SU VALOR " + k).Set("p", k % 3 == 1));
                }

                state.Set("roll", roll);
                var log = new JsonArray();
                for (int k = 0; k < (v * 3) % 11; k++) log.Add(new JsonObject().Set("m", 1500L * k + v).Set("x", "ANOTACIÓN " + k));
                state.Set("log", log);
                JsonArray ms = state.GetArray("milestones");
                for (int k = 0; k < ms.Count; k++)
                {
                    JsonObject e = ms[k].AsObject();
                    MilestoneProgress p = _honours.FindMilestone(e.GetString("id", string.Empty));
                    int tiers = p.Definition.Tiers.Count;
                    int tier = (v + k) % (tiers + 1);
                    var tc = new JsonArray();
                    var tm = new JsonArray();
                    for (int q = 0; q < tier; q++)
                    {
                        tc.Add(1 + (v + q) % 3);
                        tm.Add(100L * q);
                    }

                    e.Set("t", tier).Set("tc", tc).Set("tm", tm).Set("past", (v * 3 + k) % 4 == 0 ? 0 : p.Definition.Tiers[Math.Min(tier, tiers - 1)].At * (0.5 + v % 3 * 0.25));
                    e.Set("e", (v + k) % 3).Set("en", (v + k) % 4 == 1);
                }

                if (v % 5 == 4)
                {
                    // Más propuestas de las que caben en la lista, también de hombres que ya no figuran.
                    JsonArray proposals = state.GetArray("proposals");
                    for (int k = 0; k < 14; k++)
                    {
                        // Entre ellas, propuestas de retaguardia de quien no está en la guarnición: no les toca el aviso del frente.
                        HonourDefinition m = k % 5 == 2 ? rearMedal : medals[k % 2 == 0 ? 0 : 1];
                        proposals.Add(new JsonObject().Set("id", 500 + k).Set("m", m.Id).Set("n", k % 5 == 2 ? 77000 + k : k % 3 == 0 ? 88000 + k : men[k % men.Count].Serial)
                            .Set("w", "TIRADOR " + k).Set("d", "D").Set("c", "C").Set("x", k * 0.7).Set("at", 30L * k).Set("h", k % 4 == 1));
                    }
                }

                _honours.RestoreState(state, new Core.Persistence.RestoreContext(_game.Context));
                if (v % 2 == 1) _game.Context.Counters.Add(CombatCounters.Killed, 7);
                Step("estado " + v);
                states++;
            }

            Assert.AreEqual(20, states);
            Assert.IsTrue(model.Decorations.Any(r => r.Fate == HonourFate.Fallen) && model.Decorations.Any(r => r.Fate == HonourFate.Evacuated)
                && model.Decorations.Any(r => r.Fate == HonourFate.Discharged), "Cada suerte.");

            // Una campaña de verdad con el libro abierto: grados en vigor e inscritos al alcanzarse.
            Regroup();
            Minutes(1);
            Step("campaña 2");
            _game.Context.Counters.Add("prod.rounds", 30000);
            _game.Context.Counters.Add(PrestigeState.DaysCounter, 7);
            Minutes(1);
            Step("grado en esta campaña");
            Assert.IsTrue(model.Milestones.Any(r => r.ReachedNow && r.Scope == MilestoneScope.Service));
            _game.Context.Counters.Add(PrestigeState.DaysCounter, 3);
            Minutes(1);
            Step("más jornadas que las de la mención");
            Assert.IsTrue(model.Milestones.Any(r => r.Scope == MilestoneScope.Campaign && r.ValueText.StartsWith("7 DE 7")), "La cifra de la mención no pasa de la pedida.");
            Assert.Greater(checks, 3000);
            Assert.Greater(kept, changed, "Lo que no cambia se conserva.");
            Assert.Greater(fresh, 30);
        }

        [Test]
        public void TheHonoursFiguresComposeWhatTheirStringsSay()
        {
            var t = new Core.Text.TextComposer();
            double[] numbers = { 0, 0.4, 0.5, 1.5, 2.5, -0.4, -0.5, -1, 999.5, 1000, 1234.5, -1234.5, 1e6, 123456789.5, 1e15, 1e16, 7.25e20, double.NaN, double.PositiveInfinity, double.NegativeInfinity };
            foreach (double x in numbers)
            {
                Assert.AreEqual(HonoursState.Number(x), HonoursState.AddNumber(t.Begin(), x).ToString(), x.ToString("R"));
                Assert.AreEqual("» " + HonoursState.Number(x), HonoursState.AddNumber(t.Begin().Add("» "), x).ToString(), "Detrás de otro texto no toca sus comas.");
                Assert.AreEqual("1,2 · " + HonoursState.Number(x), HonoursState.AddNumber(t.Begin().Add("1,2 · "), x).ToString(), "Ni las de antes.");
            }

            for (int n = -3; n <= 12; n++) Assert.AreEqual(HonoursState.Roman(n), HonoursState.AddRoman(t.Begin(), n).ToString(), n.ToString());
            Assert.AreEqual(HonoursState.Roman(int.MinValue), HonoursState.AddRoman(t.Begin(), int.MinValue).ToString());
            foreach (long m in new[] { -5L, 0, 59, 60, 1439, 1440, 123456, 10L * 1440 * 365 })
                Assert.AreEqual(HonoursState.When(m), HonoursState.AddWhen(t.Begin(), m).ToString(), m.ToString());
        }
    }
}
