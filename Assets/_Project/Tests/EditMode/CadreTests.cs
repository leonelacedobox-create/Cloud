using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Combat.Cadre;
using Retaguardia.Combat.Garrison;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy.Personnel;
using Retaguardia.Presentation;
using Retaguardia.Progression.Prestige;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>
    /// Cuadro de veteranos entre campañas (0.0.63): catálogo y validador; propuesta del frente y de retaguardia (mínimo,
    /// orden por experiencia, plazas por oficio, plazas con mejoras); designación con sus negativas; paso con el
    /// repliegue con relevo en el sitio de la dotación inicial (plazas de jefe primero, empleo, experiencia conservada,
    /// filiación y secuencia de la campaña intactas) y hoja de servicio a lo largo de tres campañas; caídos del cuadro
    /// con su relación, que pasa con el repliegue; legado incompleto; guardado y partidas anteriores; pestaña PERSONAL y
    /// vista previa del repliegue.
    /// </summary>
    public sealed class CadreTests
    {
        private GameManager _game;
        private CadreState _cadre;
        private GarrisonState _garrison;
        private RearPersonnelState _rear;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            Bind(_game);
        }

        [TearDown]
        public void TearDown() => _game?.Dispose();

        private void Bind(GameManager game)
        {
            _game = game;
            _cadre = game.Context.Services.Get<CadreState>();
            _garrison = game.Context.Services.Get<GarrisonState>();
            _rear = game.Context.Services.Get<RearPersonnelState>();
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

        private CadreResult Designate(CadreKind kind, int serial) => Run(new DesignateCadreCommand(kind, serial)).Result;

        private List<CadreCandidate> Proposal(CadreKind kind)
        {
            var list = new List<CadreCandidate>();
            _cadre.Proposal(kind, list);
            return list;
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

        /// <summary>Confirma el repliegue de la campaña en curso y pasa a la siguiente (la anterior se cierra).</summary>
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

        private static string Rejects(Action<JsonArray> change)
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Cadre));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.Cadre, JsonWriter.Write(doc));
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
        public void TheCatalogDefinesTheFrontCadreAndTheRearMasters()
        {
            GameCatalog c = _game.Context.Services.Get<GameCatalog>();
            Assert.IsTrue(c.HasCadre);
            CadreDefinition f = c.CadreFront, r = c.CadreRear;
            Assert.AreEqual("CUADRO DE VETERANOS DEL FRENTE", f.Name);
            Assert.AreEqual(6, f.Capacity);
            Assert.AreEqual(15, f.Minimum, 1e-9);
            Assert.AreEqual(0.9, f.Retain, 1e-9);
            Assert.AreEqual(2, f.Bonus, 1e-9);
            Assert.AreEqual(40, f.Cap, 1e-9);
            Assert.AreEqual(20, f.Carried(20), 1e-9);
            Assert.AreEqual(38, f.Carried(40), 1e-9);
            Assert.AreEqual(40, f.Carried(100), 1e-9, "Con tope.");
            Assert.AreEqual("MAESTROS DE RETAGUARDIA", r.Name);
            Assert.AreEqual(5, r.Capacity);
            Assert.AreEqual(1, r.PerTrade);
            Assert.AreEqual(20, r.Minimum, 1e-9);
            Assert.AreEqual(37, r.Carried(30), 1e-9, "30 días × 0.9 + 10 de curso.");
            Assert.AreEqual(150, r.Carried(400), 1e-9);
            Assert.AreEqual(6, _cadre.FrontCapacity);
            Assert.AreEqual(5, _cadre.RearCapacity);
            Assert.AreEqual(1, _cadre.Campaign);
        }

        [Test]
        public void TheValidatorRejectsABrokenCadre()
        {
            StringAssert.Contains("cuadro del frente repetido", Rejects(e =>
            {
                JsonObject copy = JsonReader.ParseObject(JsonWriter.Write(Entry(e, "cad.front")));
                copy.Set("id", "cad.front2");
                e.Add(copy);
            }));
            StringAssert.Contains("las plazas van de 1 a 24", Rejects(e => Entry(e, "cad.front").Set("capacity", 0)));
            StringAssert.Contains("el tope no puede quedar por debajo del mínimo", Rejects(e => Entry(e, "cad.front").Set("cap", 10)));
            StringAssert.Contains("las plazas por oficio", Rejects(e => Entry(e, "cad.rear").Set("perTrade", 9)));
            Assert.Throws<CatalogException>(() =>
            {
                var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
                JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Cadre));
                Entry(doc.GetArray("entries"), "cad.rear").Set("retain", 1.5);
                src.Set(CatalogDocuments.Cadre, JsonWriter.Write(doc));
                GameCatalog.Load(src);
            });
        }

        // ---------------------------------------------------------------- Propuesta

        [Test]
        public void TheProposalTakesTheMostExperiencedAboveTheMinimumAndOneMasterPerTrade()
        {
            List<CadreCandidate> front = Proposal(CadreKind.Front);
            Assert.Greater(front.Count, 6, "La dotación inicial ya tiene veteranos de sobra.");
            Assert.IsTrue(front.All(c => c.Experience >= 15 - 1e-9));
            for (int i = 1; i < front.Count; i++) Assert.GreaterOrEqual(front[i - 1].Experience, front[i].Experience - 1e-9, "Por experiencia.");
            Assert.AreEqual(6, front.Count(c => c.Selected));
            Assert.IsTrue(front.Take(6).All(c => c.Selected));
            Assert.IsTrue(front.All(c => c.Campaigns == 1));
            Assert.AreEqual(Math.Min(40, front[0].Experience * 0.9 + 2), front[0].Carried, 1e-9);
            int eligible = _garrison.Soldiers.Count(s => s.Experience >= 15 - 1e-9);
            Assert.AreEqual(eligible, front.Count);
            Assert.AreEqual(eligible, _cadre.EligibleFront());

            List<CadreCandidate> rear = Proposal(CadreKind.Rear);
            Assert.IsTrue(rear.All(c => c.Experience >= 20 - 1e-9));
            var selected = rear.Where(c => c.Selected).ToList();
            Assert.LessOrEqual(selected.Count, 5);
            Assert.AreEqual(selected.Count, selected.Select(c => c.Trade).Distinct().Count(), "Un maestro por oficio.");
            foreach (CadreCandidate c in selected)
            {
                double best = _rear.Staff.Where(m => m.Trade == c.Trade).Max(m => m.ExperienceDays);
                Assert.AreEqual(best, c.Experience, 1e-9, "El más antiguo de su oficio.");
            }

            Assert.AreEqual(6, _cadre.SelectedCount(CadreKind.Front));
            Assert.AreEqual(selected.Count, _cadre.SelectedCount(CadreKind.Rear));
        }

        [Test]
        public void ImprovementsChangeThePlacesOfTheCadre()
        {
            _game.Context.Modifiers.SetSource("test:cadre", new[] { new StatModifier(StatKeys.CadreFront, ModifierKind.Add, 2), new StatModifier(StatKeys.CadreRear, ModifierKind.Add, -5) });
            Assert.AreEqual(8, _cadre.FrontCapacity);
            Assert.AreEqual(0, _cadre.RearCapacity);
            Assert.AreEqual(8, Proposal(CadreKind.Front).Count(c => c.Selected));
            Assert.AreEqual(0, Proposal(CadreKind.Rear).Count(c => c.Selected));
            JsonObject legacy = _cadre.CaptureLegacy();
            Assert.AreEqual(8, legacy.GetArray("front").Count);
            Assert.AreEqual(0, legacy.GetArray("rear").Count);
            _game.Context.Modifiers.SetSource("test:cadre", new[] { new StatModifier(StatKeys.CadreFront, ModifierKind.Add, -100) });
            Assert.AreEqual(0, _cadre.FrontCapacity, "Nunca por debajo de cero.");
        }

        // ---------------------------------------------------------------- Designación

        [Test]
        public void DesignationPutsAManAheadOfExperienceWithItsRefusals()
        {
            Minutes(1);
            List<CadreCandidate> front = Proposal(CadreKind.Front);
            CadreCandidate last = front[front.Count - 1];
            Assert.IsFalse(last.Selected);
            Assert.AreEqual(CadreResult.Ok, Designate(CadreKind.Front, last.Serial));
            Assert.IsTrue(_cadre.IsDesignated(CadreKind.Front, last.Serial));
            Assert.AreEqual(1, CountLog(_game, "DESIGNADO PARA EL CUADRO DE VETERANOS DEL FRENTE: " + last.Name));
            front = Proposal(CadreKind.Front);
            Assert.AreEqual(last.Serial, front[0].Serial, "El designado va primero.");
            Assert.IsTrue(front[0].Selected);
            Assert.IsTrue(front[0].Designated);
            Assert.AreEqual(5, front.Skip(1).Count(c => c.Selected));

            Soldier green = _garrison.Soldiers.First(s => s.Experience < 15);
            Assert.AreEqual(CadreResult.BelowMinimum, Designate(CadreKind.Front, green.Serial));
            Assert.AreEqual(1, CountLog(_game, "DESIGNACIÓN DENEGADA: " + green.Name + ". NO ALCANZA EL MÍNIMO DEL CUADRO"));
            Assert.AreEqual(CadreResult.Unknown, Designate(CadreKind.Front, 99999));

            for (int i = 1; i < 6; i++) Assert.AreEqual(CadreResult.Ok, Designate(CadreKind.Front, front[i].Serial));
            Assert.AreEqual(6, _cadre.FrontDesignated.Count);
            CadreCandidate spare = Proposal(CadreKind.Front).First(c => !c.Designated);
            Assert.AreEqual(CadreResult.Full, Designate(CadreKind.Front, spare.Serial));
            Assert.AreEqual(CadreResult.Ok, Designate(CadreKind.Front, last.Serial), "Retirar la designación siempre se puede.");
            Assert.IsFalse(_cadre.IsDesignated(CadreKind.Front, last.Serial));
            Assert.AreEqual(1, CountLog(_game, "RETIRADA LA DESIGNACIÓN PARA EL CUADRO DE VETERANOS DEL FRENTE: " + last.Name));

            List<CadreCandidate> rear = Proposal(CadreKind.Rear);
            CadreCandidate master = rear[0];
            Assert.AreEqual(CadreResult.Ok, Designate(CadreKind.Rear, master.Serial));
            RearStaffMember other = _rear.Staff.FirstOrDefault(m => m.Trade == master.Trade && m.Serial != master.Serial && m.ExperienceDays >= 20);
            if (other != null) Assert.AreEqual(CadreResult.TradeFull, Designate(CadreKind.Rear, other.Serial));
            RearStaffMember junior = _rear.Staff.First(m => m.ExperienceDays < 20);
            Assert.AreEqual(CadreResult.BelowMinimum, Designate(CadreKind.Rear, junior.Serial));
        }

        // ---------------------------------------------------------------- Repliegue

        [Test]
        public void TheCadrePassesTheRegroupAndRelievesTheInitialGarrisonInPlace()
        {
            Minutes(2);
            List<CadreCandidate> front = Proposal(CadreKind.Front).Where(c => c.Selected).ToList();
            List<CadreCandidate> rear = Proposal(CadreKind.Rear).Where(c => c.Selected).ToList();
            var names = front.Select(c => c.Soldier.FullName).ToList();
            var carried = front.ToDictionary(c => c.Soldier.FullName, c => c.Carried);
            var masters = rear.ToDictionary(c => c.Staff.Name, c => c.Carried);
            ulong seed = RegroupService.SeedFor(_game.Config.Seed, 2);

            Regroup();

            // Campaña de control: la misma semilla sin cuadro.
            GameConfig cfg = _game.Config.Clone();
            cfg.Seed = seed;
            using (GameManager control = GameComposition.CreateGame(cfg))
            {
                control.Start();
                GarrisonState cg = control.Context.Services.Get<GarrisonState>();
                Assert.AreEqual(cg.Soldiers.Count, _garrison.Soldiers.Count, "El relevo no cambia la plantilla.");
                Assert.AreEqual(cg.NextSerial, _garrison.NextSerial, "Ni la filiación.");
                int same = 0;
                for (int i = 0; i < cg.Soldiers.Count; i++)
                {
                    Assert.AreEqual(cg.Soldiers[i].Serial, _garrison.Soldiers[i].Serial);
                    if (cg.Soldiers[i].FullName == _garrison.Soldiers[i].FullName) same++;
                }

                Assert.AreEqual(cg.Soldiers.Count - 6, same, "Solo cambian los seis relevados.");
                RearPersonnelState cr = control.Context.Services.Get<RearPersonnelState>();
                Assert.AreEqual(cr.Staff.Count, _rear.Staff.Count);
            }

            Assert.AreEqual(2, _cadre.Campaign);
            Assert.AreEqual(6, _cadre.InductedFront);
            Assert.AreEqual(rear.Count, _cadre.InductedRear);
            Assert.AreEqual(6 + rear.Count, _cadre.TotalCarried);
            foreach (CadreMember m in _cadre.Members.Where(x => x.Kind == CadreKind.Front))
            {
                Soldier s = _garrison.BySerial(m.Serial);
                Assert.IsNotNull(s);
                CollectionAssert.Contains(names, s.FullName);
                Assert.AreEqual(carried[s.FullName], s.Experience, 1e-6, "Experiencia conservada más la instrucción.");
                Assert.AreEqual(2, m.Campaigns);
                Assert.AreEqual(1, m.FirstCampaign);
                Assert.IsNotNull(s.Squad, "En una plaza de escuadra.");
                Assert.AreEqual(SoldierStatus.Fit, s.Status);
                Assert.LessOrEqual(s.Rank.Grade, s.Post.Rank.Grade, "Sin pasar del empleo de plantilla de la plaza.");
            }

            // El de más experiencia elige plaza primero: la de jefe de menos experiencia.
            CadreMember best = _cadre.Members.Where(x => x.Kind == CadreKind.Front).OrderByDescending(x => x.Experience).First();
            Assert.AreEqual(CrewRole.Leader, _garrison.BySerial(best.Serial).Post.Role);

            foreach (CadreMember m in _cadre.Members.Where(x => x.Kind == CadreKind.Rear))
            {
                RearStaffMember s = _rear.BySerial(m.Serial);
                Assert.IsNotNull(s);
                Assert.AreEqual(RearOrigin.Cadre, s.Origin);
                Assert.AreEqual(masters[s.Name], s.ExperienceDays, 1e-6);
                Assert.AreEqual(m.Trade, s.Trade);
            }

            Minutes(1);
            Assert.IsTrue(_cadre.Announced);
            Assert.AreEqual(1, CountLog(_game, "CUADRO DE VETERANOS INCORPORADO EN EL PRIMER MINUTO DE LA CAMPAÑA 2"));
            Assert.AreEqual(6 + rear.Count, _game.Context.Counters.Get(CadreSystem.InductedCounter), 1e-9);

            // Tercera campaña: los que siguen suman campaña y conservan la de entrada.
            List<CadreCandidate> again = Proposal(CadreKind.Front).Where(c => c.Selected).ToList();
            int repeated = again.Count(c => c.Campaigns == 2);
            Assert.Greater(repeated, 0, "Los veteranos del cuadro siguen siendo los de más experiencia.");
            Regroup();
            Assert.AreEqual(3, _cadre.Campaign);
            Assert.AreEqual(repeated, _cadre.Members.Count(m => m.Kind == CadreKind.Front && m.Campaigns == 3 && m.FirstCampaign == 1));
            Assert.AreEqual(6 - repeated, _cadre.Members.Count(m => m.Kind == CadreKind.Front && m.Campaigns == 2 && m.FirstCampaign == 2));
        }

        [Test]
        public void AFallenVeteranEntersTheRollAndTheRollPassesTheRegroup()
        {
            Regroup();
            Minutes(2);
            CadreMember m = _cadre.Members.First(x => x.Kind == CadreKind.Front);
            Soldier s = _garrison.BySerial(m.Serial);
            string sector = s.Squad.Sector.Sector.Name;

            // Muerte en combate: la relación de la guarnición pierde al hombre y la de bajas lo anota.
            var storage = new MemorySaveStorage();
            var saves = new SaveGameService(storage, new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            string text;
            Assert.IsTrue(storage.TryRead("save", out text));
            JsonObject doc = JsonReader.ParseObject(text);
            JsonObject g = doc.GetObject("game");
            JsonObject garrison = g.GetObject("participants").GetObject("cmb.garrison");
            JsonArray soldiers = garrison.GetArray("soldiers");
            var kept = new JsonArray();
            for (int i = 0; i < soldiers.Count; i++) if (soldiers[i].AsObject().GetInt("n", 0) != m.Serial) kept.Add(soldiers[i]);
            garrison.Set("soldiers", kept);
            garrison.Set("killed", garrison.GetInt("killed", 0) + 1);
            garrison.GetArray("register").Add(new JsonObject().Set("n", m.Serial).Set("w", s.Name).Set("f", s.Post.Name).Set("q", s.Squad.Callsign).Set("s", sector)
                .Set("p", "ACCESO NORTE").Set("t", 361).Set("k", (int)CasualtyKind.Killed).Set("v", (int)Veterancy.Veteran));
            doc.Set("checksum", SaveDocument.Checksum(g));
            storage.Overwrite("save", JsonWriter.Write(doc));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
            _game.Dispose();
            Bind(load.Game);

            Minutes(1);
            CadreMember fallen = _cadre.MemberOf(CadreKind.Front, m.Serial);
            Assert.AreEqual(CadreFate.Fallen, fallen.Fate);
            Assert.AreEqual(1, _cadre.TotalFallen);
            Assert.AreEqual(1, _cadre.CampaignLosses);
            Assert.AreEqual(1, _cadre.Memorial.Count);
            Assert.AreEqual(m.Name, _cadre.Memorial[0].Name);
            Assert.AreEqual(2, _cadre.Memorial[0].Campaigns);
            Assert.AreEqual(1, CountLog(_game, "BAJA EN EL CUADRO DE VETERANOS: " + m.Name));
            Assert.AreEqual(1, _game.Context.Counters.Get(CadreSystem.FallenCounter), 1e-9);
            Minutes(5);
            Assert.AreEqual(1, CountLog(_game, "BAJA EN EL CUADRO DE VETERANOS: " + m.Name), "Un solo parte.");
            Assert.IsNull(Proposal(CadreKind.Front).FirstOrDefault(c => c.Serial == m.Serial));

            Regroup();
            Assert.AreEqual(1, _cadre.TotalFallen);
            Assert.AreEqual(1, _cadre.Memorial.Count, "La relación de caídos pasa con el repliegue.");
            Assert.AreEqual(2, _cadre.Memorial[0].Campaign);
            Assert.AreEqual(0, _cadre.CampaignLosses);
        }

        [Test]
        public void AnIncompleteLegacyIsReadSafely()
        {
            _cadre.ApplyLegacy(null);
            Assert.AreEqual(1, _cadre.Campaign);
            int before = _garrison.Soldiers.Count;
            var front = new JsonArray()
                .Add(new JsonObject().Set("g", "ANTONIO").Set("a", "MARTÍN").Set("b", "LÓPEZ").Set("rk", "rnk.desconocido").Set("x", 500).Set("c", 4).Set("f", 9))
                .Add(new JsonObject().Set("g", "SIN").Set("x", 30));
            var rear = new JsonArray()
                .Add(new JsonObject().Set("g", "LUIS").Set("a", "PÉREZ").Set("t", 99).Set("x", 40))
                .Add(new JsonObject().Set("g", "JOSÉ").Set("a", "RUIZ").Set("t", (int)RearTrade.Engineers).Set("x", 9000));
            _cadre.ApplyLegacy(new JsonObject().Set("campaign", 3).Set("front", front).Set("rear", rear));
            Assert.AreEqual(4, _cadre.Campaign);
            Assert.AreEqual(1, _cadre.InductedFront, "Sin apellido no hay filiación.");
            Assert.AreEqual(1, _cadre.InductedRear, "Oficio desconocido.");
            Assert.AreEqual(before, _garrison.Soldiers.Count);
            CadreMember f = _cadre.Members.First(x => x.Kind == CadreKind.Front);
            Assert.AreEqual(40, f.Experience, 1e-9, "Con tope.");
            Assert.AreEqual(5, f.Campaigns);
            Assert.AreEqual(3, f.FirstCampaign, "Nunca después de la campaña anterior.");
            Assert.AreEqual(40, _garrison.BySerial(f.Serial).Experience, 1e-9);
            CadreMember r = _cadre.Members.First(x => x.Kind == CadreKind.Rear);
            Assert.AreEqual(150, _rear.BySerial(r.Serial).ExperienceDays, 1e-6);
            Assert.AreEqual(RearTrade.Engineers, r.Trade);
        }

        // ---------------------------------------------------------------- Guardado

        [Test]
        public void SaveAndLoadKeepTheCadreWithoutAnnouncingAgain()
        {
            Regroup();
            Minutes(3);
            CadreCandidate pick = Proposal(CadreKind.Front).Last();
            Assert.AreEqual(CadreResult.Ok, Designate(CadreKind.Front, pick.Serial));
            Minutes(30);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                TestGames.NoUpkeep(load.Game);
                CadreState copy = load.Game.Context.Services.Get<CadreState>();
                Assert.AreEqual(2, copy.Campaign);
                Assert.AreEqual(_cadre.Members.Count, copy.Members.Count);
                Assert.AreEqual(_cadre.InductedFront, copy.InductedFront);
                Assert.IsTrue(copy.IsDesignated(CadreKind.Front, pick.Serial));
                Assert.IsTrue(copy.Announced);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(120);
                load.Game.Step(120L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                Assert.AreEqual(1, CountLog(_game, "CUADRO DE VETERANOS INCORPORADO"));
                Assert.AreEqual(CountLog(_game, "CUADRO DE VETERANOS INCORPORADO"), CountLog(load.Game, "CUADRO DE VETERANOS INCORPORADO"), "Sin segundo parte de incorporación.");
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void ASaveFromBeforeTheCadreStartsInTheFirstCampaign()
        {
            Regroup();
            Minutes(1);
            _cadre.RestoreState(new JsonObject(), null);
            Assert.AreEqual(1, _cadre.Campaign);
            Assert.AreEqual(0, _cadre.Members.Count);
            Assert.AreEqual(0, _cadre.FrontDesignated.Count);
            Assert.IsFalse(_cadre.Announced);
            Minutes(2);
            Assert.IsTrue(_cadre.Announced);
            Assert.AreEqual(1, CountLog(_game, "CUADRO DE VETERANOS INCORPORADO"), "Sin incorporados no hay parte.");
            Assert.AreEqual(6, Proposal(CadreKind.Front).Count(c => c.Selected));
        }

        // ---------------------------------------------------------------- Presentación

        [Test]
        public void CadrePanelKeepsWhatItComposedAndItsShapeFollowsTheFeedback()
        {
            Minutes(1);
            var m = new CadreModel();
            m.Refresh(_game);
            Assert.IsTrue(m.Visible);
            string front = m.FrontText, shape = m.Shape();
            m.Refresh(_game);
            Assert.AreSame(front, m.FrontText, "Sin ciclo ni orden de por medio se conserva lo compuesto.");
            Assert.AreSame(shape, m.Shape());

            // El aviso de la vista entra en la forma aunque el panel no recomponga.
            m.Feedback = "ORDEN CURSADA: DESIGNAR.";
            StringAssert.EndsWith("|ORDEN CURSADA: DESIGNAR.", m.Shape());
            m.Feedback = string.Empty;
            Assert.AreEqual(shape, m.Shape());

            // Una orden ejecutada entre minutos recompone.
            DesignateCadreCommand c = CadreModel.Designate(_game, m.Front[0]);
            _game.Step(1);
            Assert.AreEqual(CadreResult.Ok, c.Result);
            m.Refresh(_game);
            StringAssert.StartsWith("VETERANOS DEL FRENTE: 6 DE 6 PLAZAS CUBIERTAS · 1 DESIGNADO · ", m.FrontText);
            Assert.AreNotEqual(shape, m.Shape());
        }

        [Test]
        public void ThePersonnelTabShowsTheCadreAndTheRegroupPreviewCountsIt()
        {
            Minutes(1);
            var cc = new CommandCenterModel();
            cc.Tabs.Refresh(_game.Context.Services.Get<Progression.Unlocks.UnlockState>());
            cc.Tabs.Select(CommandTab.Personnel);
            ulong hash = _game.ComputeStateHash();
            cc.RefreshSlow(_game, null, null);
            Assert.AreEqual(hash, _game.ComputeStateHash(), "La pestaña solo lee.");
            CadreModel m = cc.Cadre;
            if (!m.Visible) m.Refresh(_game);
            Assert.IsTrue(m.Visible);
            Assert.AreEqual("CUADRO DE VETERANOS · CAMPAÑA 1", m.HeaderText);
            StringAssert.StartsWith("VETERANOS DEL FRENTE: 6 DE 6 PLAZAS CUBIERTAS · 0 DESIGNADOS · ", m.FrontText);
            Assert.AreEqual("MÍNIMO 15 DE EXPERIENCIA · CONSERVAN EL 90 % MÁS 2 DE INSTRUCCIÓN · TOPE 40", m.FrontRuleText);
            Assert.AreEqual("MÍNIMO 20 DÍAS EN SU OFICIO · 1 POR OFICIO · CONSERVAN EL 90 % MÁS 10 DÍAS DE CURSO · TOPE 150", m.RearRuleText);
            Assert.AreEqual("CAMPAÑA ABIERTA SIN CUADRO HEREDADO", m.InductedText);
            Assert.AreEqual(1, m.FrontFill, 1e-9);
            Assert.LessOrEqual(m.Front.Count, CadreModel.MaxFrontRows);
            CadreCandidateRow first = m.Front[0];
            Assert.IsTrue(first.Selected);
            Assert.AreEqual("PASA CON EL REPLIEGUE", first.StatusText);
            Assert.AreEqual("DESIGNAR", first.ActionLabel);
            Assert.IsTrue(first.CanAct);
            StringAssert.Contains(" DE EXPERIENCIA · ABRIRÍA CON ", first.ExperienceText);
            Assert.AreEqual("PRIMERA CAMPAÑA", first.ServiceText);
            CadreCandidateRow outside = m.Front.FirstOrDefault(r => !r.Selected);
            if (outside != null) StringAssert.StartsWith("FUERA DE PLAZA", outside.StatusText);

            DesignateCadreCommand c = CadreModel.Designate(_game, first);
            Assert.IsNotNull(c);
            _game.Step(1);
            Assert.AreEqual(CadreResult.Ok, c.Result);
            m.Refresh(_game);
            CadreCandidateRow again = m.Find(CadreKind.Front, first.Serial);
            Assert.IsTrue(again.Designated);
            Assert.AreEqual("RETIRAR DESIGNACIÓN", again.ActionLabel);
            StringAssert.StartsWith("DESIGNADO · PASA CON EL REPLIEGUE", again.StatusText);

            var prestige = new PrestigeModel();
            prestige.Refresh(_game);
            StringAssert.Contains("PASAN CON EL CUADRO DE VETERANOS: 6 VETERANOS DEL FRENTE Y ", prestige.NextText);
            StringAssert.Contains("EL RESTO DEL PERSONAL E INVESTIGACIÓN", prestige.NextText);

            Regroup();
            Minutes(1);
            m.Refresh(_game);
            Assert.AreEqual("CUADRO DE VETERANOS · CAMPAÑA 2", m.HeaderText);
            StringAssert.StartsWith("INCORPORADOS AL ABRIR LA CAMPAÑA: 6 VETERANOS Y ", m.InductedText);
            Assert.AreEqual(_cadre.Members.Count, m.Members.Count);
            CadreMemberRow row = m.Members[0];
            StringAssert.StartsWith("2 CAMPAÑAS · EN EL CUADRO DESDE LA CAMPAÑA 1 · RELEVÓ A ", row.ServiceText);
            Assert.AreEqual(1, m.Journal.Count);
            StringAssert.Contains("CAMPAÑA 2 ABIERTA CON 6 VETERANOS", m.Journal[0]);
            StringAssert.StartsWith("HAN PASADO CON EL REPLIEGUE ", m.TotalsText);
        }

        // ---------------------------------------------------------------- Recuento sin propuesta (0.0.89)

        /// <summary>
        /// El recuento de los que pasarían con el repliegue, que ya no compone la propuesta, da lo mismo que contar los
        /// seleccionados de la propuesta: con pocos y muchos en el mínimo, con plazas de más y de menos, con oficios repetidos
        /// y con designados.
        /// </summary>
        [Test]
        public void TheCountOfThoseWhoWouldPassIsTheProposalsSelection()
        {
            Minutes(1);
            JsonObject garrison = JsonReader.ParseObject(JsonWriter.Write(_garrison.CaptureState()));
            JsonObject rear = JsonReader.ParseObject(JsonWriter.Write(_rear.CaptureState()));
            int checks = 0, full = 0, short_ = 0, capped = 0, tolerance = 0;
            var seen = new HashSet<int>();
            for (int v = 0; v < 48; v++)
            {
                JsonObject g = JsonReader.ParseObject(JsonWriter.Write(garrison));
                JsonArray soldiers = g.GetArray("soldiers");
                for (int i = 0; i < soldiers.Count; i++)
                {
                    int k = (i * 7 + v * 3) % 11;
                    // Justo en el mínimo, un pelo por debajo (dentro de la tolerancia), por debajo y por encima.
                    double x = k == 0 ? 15 : k == 1 ? 15 - 1e-10 : k == 2 ? 15 - 1e-6 : v % 4 == 0 ? 0 : k * (v % 5 + 1);
                    soldiers[i].AsObject().Set("x", x);
                }

                _garrison.RestoreState(g, null);
                JsonObject r = JsonReader.ParseObject(JsonWriter.Write(rear));
                JsonArray staff = r.GetArray("staff");
                for (int i = 0; i < staff.Count; i++)
                {
                    JsonObject o = staff[i].AsObject();
                    int k = (i * 5 + v) % 9;
                    if (v % 3 != 0) o.Set("t", (i + v) % (v % 5 + 1));
                    o.Set("x", k == 0 ? 20.0 * 1440 : k == 1 ? 20.0 * 1440 - 1e-7 : k < 4 ? 19.0 * 1440 : 1440.0 * (20 + k * (v % 6)));
                    // Un solo maestro en el mínimo, dentro de la tolerancia: solo él cuenta.
                    if (v % 8 == 7) o.Set("x", i == 0 ? 20.0 * 1440 - 1e-7 : 19.0 * 1440);
                }

                _rear.RestoreState(r, null);
                double front = v % 6 == 0 ? -10 : v % 6 == 1 ? 30 : (v % 7) - 3;
                double back = v % 5 == 0 ? -10 : v % 5 == 1 ? 30 : (v % 4) - 2;
                _game.Context.Modifiers.SetSource("prueba.plazas", new[]
                {
                    new StatModifier(StatKeys.CadreFront, ModifierKind.Add, front), new StatModifier(StatKeys.CadreRear, ModifierKind.Add, back),
                });
                if (v % 4 == 2)
                {
                    List<CadreCandidate> p = Proposal(CadreKind.Front);
                    if (p.Count > 0) Designate(CadreKind.Front, p[p.Count - 1].Serial);
                    List<CadreCandidate> q = Proposal(CadreKind.Rear);
                    if (q.Count > 0) Designate(CadreKind.Rear, q[q.Count - 1].Serial);
                }

                foreach (CadreKind kind in new[] { CadreKind.Front, CadreKind.Rear })
                {
                    List<CadreCandidate> proposal = Proposal(kind);
                    int selected = proposal.Count(c => c.Selected);
                    Assert.AreEqual(selected, _cadre.SelectedCount(kind), kind + " en el estado " + v);
                    seen.Add(selected);
                    if (selected == _cadre.CapacityOf(kind) && proposal.Count > selected) full++;
                    if (selected < _cadre.CapacityOf(kind)) short_++;
                    if (kind == CadreKind.Rear && selected < Math.Min(proposal.Count, _cadre.CapacityOf(kind))) capped++;
                    if (kind == CadreKind.Rear && v % 8 == 7 && selected == 1) tolerance++;
                    checks++;
                }
            }

            Assert.AreEqual(96, checks);
            Assert.Greater(tolerance, 0, "Un maestro dentro de la tolerancia del mínimo.");
            Assert.Greater(full, 5, "Con más candidatos que plazas.");
            Assert.Greater(short_, 5, "Con plazas de sobra.");
            Assert.Greater(capped, 5, "Con oficios que ya tienen sus plazas.");
            Assert.Greater(seen.Count, 6);
            Assert.IsTrue(seen.Contains(0));
        }
    }
}
