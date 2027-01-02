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
using Retaguardia.Core.Text;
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

        // ---------------------------------------------------------------- Panel compuesto (0.0.92)

        /// <summary>Lo que el panel decía con la concatenación de la 0.0.88, comparado con lo que dice.</summary>
        private int OldAndNow(CadreModel m, string where)
        {
            CadreState s = _cadre;
            int checks = 0;
            Assert.IsTrue(m.Visible, where);
            Assert.AreEqual("CUADRO DE VETERANOS · CAMPAÑA " + s.Campaign, m.HeaderText, where);
            foreach (CadreKind kind in new[] { CadreKind.Front, CadreKind.Rear })
            {
                bool front = kind == CadreKind.Front;
                CadreDefinition d = s.DefinitionOf(kind);
                IReadOnlyList<CadreCandidateRow> rows = front ? m.Front : m.Rear;
                List<CadreCandidate> p = Proposal(kind);
                int capacity = s.CapacityOf(kind), selected = p.Count(c => c.Selected), designated = p.Count(c => c.Designated);
                string text = (front ? "VETERANOS DEL FRENTE: " : "MAESTROS DE RETAGUARDIA: ") + selected + " DE " + capacity + " PLAZAS CUBIERTAS · " + designated
                    + (designated == 1 ? " DESIGNADO · " : " DESIGNADOS · ") + p.Count + (p.Count == 1 ? " CANDIDATO" : " CANDIDATOS");
                string rule = "MÍNIMO " + CadreState.Number(d.Minimum) + " " + CadreState.Unit(kind) + (front ? string.Empty : " · " + d.PerTrade + " POR OFICIO")
                    + " · CONSERVAN EL " + CadreState.Number(d.Retain * 100) + " % MÁS " + CadreState.Number(d.Bonus) + (front ? " DE INSTRUCCIÓN" : " DÍAS DE CURSO")
                    + " · TOPE " + CadreState.Number(d.Cap);
                Assert.AreEqual(text, front ? m.FrontText : m.RearText, where);
                Assert.AreEqual(rule, front ? m.FrontRuleText : m.RearRuleText, where);
                Assert.AreEqual(capacity > 0 ? (double)selected / capacity : 0, front ? m.FrontFill : m.RearFill, where);
                Assert.AreEqual(Math.Min(p.Count, front ? CadreModel.MaxFrontRows : CadreModel.MaxRearRows), rows.Count, where);
                for (int i = 0; i < rows.Count; i++)
                {
                    CadreCandidate c = p[i];
                    CadreCandidateRow row = rows[i];
                    string at = where + ", " + kind + " " + i, name, reason;
                    CadreResult r = s.CanDesignate(kind, c.Serial, out name, out reason);
                    Assert.AreEqual(kind, row.Kind, at);
                    Assert.AreEqual(c.Serial, row.Serial, at);
                    Assert.AreEqual(c.Name, row.Name, at);
                    Assert.AreEqual(front ? s.PostOf(c.Soldier) : s.TradeName(c.Staff.Trade) + " · " + _rear.GradeName(c.Staff.Grade), row.Detail, at);
                    Assert.AreEqual(CadreState.Number(c.Experience) + (front ? " DE EXPERIENCIA" : " DÍAS") + " · ABRIRÍA CON " + CadreState.Number(c.Carried), row.ExperienceText, at);
                    Assert.AreEqual(CadreState.ServiceText(c.Campaigns), row.ServiceText, at);
                    Assert.AreEqual((c.Designated ? "DESIGNADO · " : string.Empty) + (c.Selected ? "PASA CON EL REPLIEGUE" : "FUERA DE PLAZA") + (c.Wounded ? " · HERIDO" : string.Empty),
                        row.StatusText, at);
                    Assert.AreEqual(c.Selected, row.Selected, at);
                    Assert.AreEqual(c.Designated, row.Designated, at);
                    Assert.AreEqual(c.Wounded, row.Wounded, at);
                    Assert.AreEqual(c.Campaigns > 1, row.Veteran, at);
                    Assert.AreEqual(c.Designated ? "RETIRAR DESIGNACIÓN" : "DESIGNAR", row.ActionLabel, at);
                    Assert.AreEqual(r == CadreResult.Ok, row.CanAct, at);
                    Assert.AreEqual(r == CadreResult.Ok ? string.Empty : reason, row.Reason, at);
                    checks++;
                }
            }

            Assert.AreEqual(s.Members.Count, m.Members.Count, where);
            int serving = 0;
            for (int i = 0; i < s.Members.Count; i++)
            {
                CadreMember c = s.Members[i];
                CadreMemberRow row = m.Members[i];
                string at = where + ", miembro " + i;
                if (c.InCadre) serving++;
                Assert.AreEqual(c.Kind, row.Kind, at);
                Assert.AreEqual(c.Serial, row.Serial, at);
                Assert.AreEqual(c.Name, row.Name, at);
                Assert.AreEqual(c.Post, row.Post, at);
                Assert.AreEqual(CadreState.ServiceText(c.Campaigns) + " · EN EL CUADRO DESDE LA CAMPAÑA " + c.FirstCampaign + (c.Relieved.Length > 0 ? " · RELEVÓ A " + c.Relieved : string.Empty),
                    row.ServiceText, at);
                Assert.AreEqual(OldStatus(s, c), row.StatusText, at);
                Assert.AreEqual(c.Fate, row.Fate, at);
                checks++;
            }

            Assert.AreEqual(s.InductedFront + s.InductedRear > 0
                ? "INCORPORADOS AL ABRIR LA CAMPAÑA: " + s.InductedFront + (s.InductedFront == 1 ? " VETERANO" : " VETERANOS") + " Y " + s.InductedRear
                  + (s.InductedRear == 1 ? " MAESTRO" : " MAESTROS") + " · SIGUEN EN EL CUADRO " + serving + " · BAJAS " + s.CampaignLosses
                : "CAMPAÑA ABIERTA SIN CUADRO HEREDADO", m.InductedText, where);
            Assert.AreEqual("HAN PASADO CON EL REPLIEGUE " + s.TotalCarried + (s.TotalCarried == 1 ? " HOMBRE" : " HOMBRES") + " EN TODAS LAS CAMPAÑAS · CAÍDOS DEL CUADRO "
                + s.TotalFallen, m.TotalsText, where);
            var memorial = new List<string>();
            for (int i = 0; i < s.Memorial.Count; i++)
            {
                CadreFallen f = s.Memorial[i];
                memorial.Add(f.Name + " · " + f.Post + " · " + CadreState.ServiceText(f.Campaigns) + " · CAMPAÑA " + f.Campaign + ", " + RearPersonnelState.When(f.Minute)
                    + (f.Place.Length > 0 ? " · " + f.Place : string.Empty));
            }

            CollectionAssert.AreEqual(memorial, m.Memorial, where);
            var journal = new List<string>();
            for (int i = 0; i < s.Journal.Count && i < CadreModel.MaxJournalRows; i++) journal.Add(RearPersonnelState.When(s.Journal[i].Minute) + " · " + s.Journal[i].Text);
            CollectionAssert.AreEqual(journal, m.Journal, where);
            Assert.AreEqual(m.HeaderText + "|" + m.FrontText + "|" + m.RearText + "|" + m.InductedText + "|" + m.TotalsText + "|" + m.Front.Count + "|" + m.Rear.Count + "|"
                + m.Members.Count + "|" + m.Memorial.Count + "|" + m.Journal.Count + "|" + m.Feedback, m.Shape(), where);
            return checks + memorial.Count + journal.Count;
        }

        private static string OldStatus(CadreState s, CadreMember m)
        {
            switch (m.Fate)
            {
                case CadreFate.Fallen:
                    return "CAÍDO" + (m.FatePlace.Length > 0 ? " EN " + m.FatePlace : string.Empty) + " · " + RearPersonnelState.When(m.FateAt);
                case CadreFate.Evacuated:
                    return "EVACUADO A RETAGUARDIA · " + RearPersonnelState.When(m.FateAt);
                case CadreFate.Discharged:
                    return "BAJA · " + RearPersonnelState.When(m.FateAt);
            }

            if (m.Kind == CadreKind.Front && s.Garrison != null)
            {
                Soldier soldier = s.Garrison.BySerial(m.Serial);
                return soldier != null ? s.PostOf(soldier) : "EN EL CUADRO";
            }

            RearStaffMember staff = s.RearStaff != null ? s.RearStaff.BySerial(m.Serial) : null;
            if (staff == null) return "EN EL CUADRO";
            long now = s.Now < 0 ? 0 : s.Now;
            return staff.Injured(now) ? "LESIONADO" : staff.InTraining(now) ? "EN INSTRUCCIÓN" : "EN SU OFICIO · " + s.RearStaff.GradeName(staff.Grade);
        }

        /// <summary>Los textos del panel por secciones: cabecera, frente, retaguardia, incorporados, caídos y diario.</summary>
        private static List<List<string>> TextsOf(CadreModel m)
        {
            var head = new List<string> { m.HeaderText, m.FrontText, m.FrontRuleText, m.RearText, m.RearRuleText, m.InductedText, m.TotalsText };
            var front = new List<string>();
            foreach (CadreCandidateRow r in m.Front) front.AddRange(new[] { r.Detail, r.ExperienceText, r.ServiceText, r.StatusText, r.Reason });
            var rear = new List<string>();
            foreach (CadreCandidateRow r in m.Rear) rear.AddRange(new[] { r.Detail, r.ExperienceText, r.ServiceText, r.StatusText, r.Reason });
            var members = new List<string>();
            foreach (CadreMemberRow r in m.Members) members.AddRange(new[] { r.ServiceText, r.StatusText });
            return new List<List<string>> { head, front, rear, members, new List<string>(m.Memorial), new List<string>(m.Journal), new List<string> { m.Shape() } };
        }

        /// <summary>
        /// El panel del cuadro compone sus textos en un búfer y reutiliza candidatos y filas (0.0.92): dice lo mismo que la
        /// concatenación de siempre y que un panel recién creado, conserva la cadena de lo que no cambia y no recompone sin
        /// ciclo de por medio. Recorre designaciones con las plazas llenas y el oficio cubierto, la campaña 2 y estados
        /// restaurados con cada suerte de los del cuadro, hombres que ya no figuran, heridos en la reserva, personal lesionado
        /// y en instrucción, experiencias en el medio de una décima, más candidatos que filas y más partes que el diario.
        /// </summary>
        [Test]
        public void TheCadrePanelComposesWhatTheOldConcatenationsSaidAndKeepsWhatItSays()
        {
            var model = new CadreModel();
            int checks = 0, kept = 0, changed = 0, fresh = 0;
            var statuses = new HashSet<string>();
            var reasons = new HashSet<string>();
            int fullFront = 0, fullRear = 0, fullJournal = 0, wounded = 0, oneMan = 0, singular = 0, halves = 0;
            void Step(string where)
            {
                List<List<string>> before = TextsOf(model);
                int composed = model.Compositions, changedBefore = changed;
                model.Refresh(_game);
                checks += OldAndNow(model, where);
                List<List<string>> after = TextsOf(model);
                for (int k = 0; k < after.Count; k++)
                {
                    // Las filas y las líneas se reutilizan por su puesto: también cuando cambia cuántas hay.
                    int common = Math.Min(before[k].Count, after[k].Count);
                    for (int i = 0; i < common; i++)
                    {
                        if (before[k][i] != after[k][i]) changed++;
                        else if (before[k][i].Length > 0)
                        {
                            Assert.AreSame(before[k][i], after[k][i], where + ": lo que dice lo mismo es la misma cadena.");
                            kept++;
                        }
                    }
                }

                var other = new CadreModel();
                other.Refresh(_game);
                List<List<string>> fromScratch = TextsOf(other);
                for (int k = 0; k < after.Count; k++) CollectionAssert.AreEqual(fromScratch[k], after[k], where + ": como un panel recién creado.");
                fresh++;
                if (changed > changedBefore) Assert.Greater(model.Compositions, composed, where + ": lo que cambia, lo cuenta al recomponer.");
                int compositions = model.Compositions;
                model.Refresh(_game);
                Assert.AreEqual(compositions, model.Compositions, where + ": sin ciclo de por medio, no recompone.");
                foreach (CadreMemberRow r in model.Members)
                {
                    string st = r.StatusText;
                    statuses.Add(st.StartsWith("CAÍDO EN ") ? "CAÍDO EN" : st.StartsWith("CAÍDO · ") ? "CAÍDO" : st.StartsWith("EVACUADO") ? "EVACUADO" : st.StartsWith("BAJA · ") ? "BAJA"
                        : st.StartsWith("EN SU OFICIO · ") ? "OFICIO" : st.Contains(" · ") ? "PLAZA" : st);
                }

                foreach (CadreCandidateRow r in model.Front.Concat(model.Rear))
                {
                    if (r.Reason.Length > 0) reasons.Add(r.Reason.StartsWith("LAS ") ? "LLENAS" : r.Reason);
                    if (r.Wounded) wounded++;
                    if (r.ExperienceText.Contains(".2 ") || r.ExperienceText.Contains(".8 ")) halves++;
                }

                if (model.Front.Count == CadreModel.MaxFrontRows) fullFront++;
                if (model.Rear.Count == CadreModel.MaxRearRows) fullRear++;
                if (model.Journal.Count == CadreModel.MaxJournalRows && _cadre.Journal.Count > CadreModel.MaxJournalRows) fullJournal++;
                if (_cadre.TotalCarried == 1) oneMan++;
                if (_cadre.InductedFront == 1 && _cadre.InductedRear == 1) singular++;
            }

            Step("sin empezar");
            Minutes(1);
            Step("primer minuto");
            Minutes(60);
            Step("una hora");
            List<CadreCandidate> front = Proposal(CadreKind.Front);
            Assert.AreEqual(CadreResult.Ok, Designate(CadreKind.Front, front[front.Count - 1].Serial));
            Step("un designado");
            for (int i = 0; _cadre.FrontDesignated.Count < _cadre.CapacityOf(CadreKind.Front); i++) Designate(CadreKind.Front, front[i].Serial);
            Step("las plazas del frente designadas");
            StringAssert.StartsWith("LAS 6 PLAZAS DEL CUADRO YA ESTÁN DESIGNADAS", model.Front.First(r => !r.Designated).Reason);
            Assert.AreEqual(CadreResult.Ok, Designate(CadreKind.Rear, Proposal(CadreKind.Rear)[0].Serial));
            Step("un maestro designado");
            Regroup();
            Minutes(1);
            Step("campaña 2");
            Minutes(90);
            Step("campaña 2, hora y media");

            // Estados restaurados del cuadro, de la guarnición y del personal de retaguardia.
            JsonObject cadre = JsonReader.ParseObject(JsonWriter.Write(_cadre.CaptureState()));
            JsonObject garrison = JsonReader.ParseObject(JsonWriter.Write(_garrison.CaptureState()));
            JsonObject rear = JsonReader.ParseObject(JsonWriter.Write(_rear.CaptureState()));
            long now = _cadre.Now;
            for (int k = 0; k < 20; k++)
            {
                JsonObject g = JsonReader.ParseObject(JsonWriter.Write(garrison));
                JsonArray soldiers = g.GetArray("soldiers");
                for (int i = 0; i < soldiers.Count; i++)
                {
                    JsonObject o = soldiers[i].AsObject();
                    int j = (i * 7 + k * 3) % 13;
                    // Experiencias en el medio de una décima (22,25 se escribe 22,2 y 22,75, 22,8), muchos en el mínimo o ninguno.
                    o.Set("x", k % 5 == 4 ? 3 : j < 2 ? 22.25 : j < 4 ? 22.75 : k % 3 == 0 ? 15 + j : j * 2.5);
                    // Heridos entre los de más experiencia, con su escuadra y en la reserva.
                    if (j == 12 || j == 11 && k % 2 == 0)
                    {
                        o.Set("s", (int)SoldierStatus.Wounded);
                        if (j == 11) o.Set("q", 0);
                    }
                }

                _garrison.RestoreState(g, null);
                JsonObject r = JsonReader.ParseObject(JsonWriter.Write(rear));
                JsonArray staff = r.GetArray("staff");
                for (int i = 0; i < staff.Count; i++)
                {
                    JsonObject o = staff[i].AsObject();
                    int j = (i * 5 + k) % 11;
                    o.Set("x", 1440.0 * (k % 5 == 4 ? 2 : j < 2 ? 20.25 : j < 4 ? 30.75 : 20 + j * (k % 4)));
                    if (k % 2 == 1) o.Set("t", i % 3);
                    o.Set("inj", j == 10 ? now + 300 : -1).Set("tr", j == 9 ? now + 300 : -1);
                }

                _rear.RestoreState(r, null);
                JsonObject c = JsonReader.ParseObject(JsonWriter.Write(cadre));
                JsonArray members = c.GetArray("members");
                int count = members.Count;
                for (int i = 0; i < count; i++)
                {
                    JsonObject o = members[i].AsObject();
                    int f = (i + k) % 5 == 4 ? 0 : (i + k) % 5;
                    o.Set("s", f).Set("at", f == 0 ? -1 : 1440L * (k % 3) + 61 * i + k).Set("l", (i + k) % 3 == 0 ? string.Empty : "PUENTE NORTE")
                        .Set("rv", (i + k) % 2 == 0 ? string.Empty : "SDO. GARCÍA RUIZ, J.").Set("c", 1 + (i + k) % 4).Set("f", 1 + k % 2);
                }

                if (k % 4 == 1)
                {
                    // Del cuadro pero ya no figuran en la guarnición ni en la plantilla.
                    members.Add(new JsonObject().Set("k", (int)CadreKind.Front).Set("n", 99990).Set("w", "SDO. NADIE").Set("p", "FUSILERO").Set("c", 2).Set("s", 0));
                    members.Add(new JsonObject().Set("k", (int)CadreKind.Rear).Set("n", 99991).Set("w", "NADIE").Set("p", "CONDUCTOR").Set("c", 3).Set("s", 0));
                }

                c.Set("front", k % 3).Set("rear", k % 4 == 2 ? 0 : k % 3 == 1 ? 1 : 2).Set("carried", k % 4 == 1 ? 1 : 3 * k).Set("fallen", k % 2).Set("lost", k % 3);
                var memorial = new JsonArray();
                for (int i = 0; i < k % 4; i++)
                {
                    memorial.Add(new JsonObject().Set("w", "SDO. CAÍDO " + i).Set("p", "TIRADOR").Set("cp", 1 + i).Set("c", 1 + (i + k) % 3).Set("m", 1440L * i + 17 * k)
                        .Set("l", (i + k) % 2 == 0 ? "ACCESO NORTE" : string.Empty));
                }

                c.Set("memorial", memorial);
                var log = new JsonArray();
                for (int i = 0; i < (k * 3) % 13; i++) log.Add(new JsonObject().Set("m", 600L * i + k).Set("x", "PARTE " + i + " DEL ESTADO " + k));
                c.Set("log", log);
                if (k % 3 == 2) c.Set("df", new JsonArray()).Set("dr", new JsonArray());
                _cadre.RestoreState(c, null);
                Step("estado " + k);
            }

            // Un minuto más sobre el último estado: recompone con los mismos caídos y el mismo diario.
            int lastComposed = model.Compositions;
            Minutes(1);
            Step("un minuto después");
            Assert.Greater(model.Compositions, lastComposed);
            Assert.Greater(model.Memorial.Count, 0);
            Assert.Greater(model.Journal.Count, 0);

            Assert.Greater(checks, 400);
            Assert.Greater(kept, 100);
            Assert.Greater(changed, 100);
            Assert.AreEqual(29, fresh);
            CollectionAssert.IsSubsetOf(new[] { "CAÍDO EN", "CAÍDO", "EVACUADO", "BAJA", "EN EL CUADRO", "PLAZA", "HERIDO EN EL PUESTO DE SOCORRO", "LESIONADO", "EN INSTRUCCIÓN", "OFICIO" },
                statuses);
            CollectionAssert.IsSubsetOf(new[] { "LLENAS", "SU OFICIO YA TIENE MAESTRO DESIGNADO" }, reasons);
            Assert.Greater(fullFront, 0, "Más candidatos del frente que filas.");
            Assert.Greater(fullRear, 0, "Más maestros que filas.");
            Assert.Greater(fullJournal, 0, "Más partes que el diario.");
            Assert.Greater(wounded, 0);
            Assert.Greater(oneMan, 0);
            Assert.Greater(singular, 0);
            Assert.Greater(halves, 0, "Experiencias en el medio de una décima.");
        }

        /// <summary>
        /// La reserva de la propuesta (0.0.92) empareja por filiación: cuando un hombre deja de alcanzar el mínimo o vuelve a
        /// alcanzarlo, los demás conservan su candidato y la cadena de su destino; solo se crea un candidato cuando no queda
        /// ninguno libre.
        /// </summary>
        [Test]
        public void ThePooledProposalKeepsEachMansCandidateWhenOthersComeAndGo()
        {
            Minutes(1);
            var pool = new List<CadreCandidate>();
            var into = new List<CadreCandidate>();
            _cadre.Proposal(CadreKind.Front, into, pool);
            var objects = into.ToDictionary(c => c.Serial);
            var details = into.ToDictionary(c => c.Serial, c => c.Detail);
            int all = into.Count;
            JsonObject garrison = JsonReader.ParseObject(JsonWriter.Write(_garrison.CaptureState()));
            int first = _garrison.Soldiers.First(x => x.Experience >= 15).Serial;
            // El que entra va por delante en la relación de casi todos los que ya estaban: no debe quitarles su candidato.
            Soldier outsider = _garrison.Soldiers.First(x => x.Experience < 15 && x.Squad != null);
            Assert.Greater(into.Count(c => c.Serial > outsider.Serial), 20);
            void Restore(double firstX, double outsiderX)
            {
                JsonObject g = JsonReader.ParseObject(JsonWriter.Write(garrison));
                JsonArray soldiers = g.GetArray("soldiers");
                for (int i = 0; i < soldiers.Count; i++)
                {
                    JsonObject o = soldiers[i].AsObject();
                    if (o.GetInt("n", 0) == first) o.Set("x", firstX);
                    if (o.GetInt("n", 0) == outsider.Serial) o.Set("x", outsiderX);
                }

                _garrison.RestoreState(g, null);
                _cadre.Proposal(CadreKind.Front, into, pool);
            }

            void Kept(string where, int exceptions)
            {
                int same = 0;
                foreach (CadreCandidate c in into)
                {
                    CadreCandidate before;
                    if (!objects.TryGetValue(c.Serial, out before)) continue;
                    if (!ReferenceEquals(before, c)) continue;
                    Assert.AreSame(details[c.Serial], c.Detail, where + ": su destino, la misma cadena.");
                    same++;
                }

                Assert.GreaterOrEqual(same, into.Count - exceptions, where);
            }

            double experience = _garrison.BySerial(first).Experience;
            Restore(1, outsider.Experience);
            Assert.AreEqual(all - 1, into.Count);
            Kept("el primero de la relación, bajo el mínimo", 0);
            Assert.AreEqual(all, pool.Count, "Su candidato queda libre.");
            Restore(experience, outsider.Experience);
            Assert.AreEqual(all, into.Count);
            Kept("vuelve a alcanzarlo", 0);
            Assert.AreSame(objects[first], into.Single(c => c.Serial == first), "Con su candidato de antes.");
            Assert.AreEqual(all, pool.Count);
            Restore(experience, 30);
            Assert.AreEqual(all + 1, into.Count);
            Kept("un hombre más", 2);
            Assert.AreEqual(all + 1, pool.Count, "Un solo candidato nuevo.");
            Restore(1, 30);
            Kept("uno entra y otro sale", 2);
            Assert.AreEqual(all + 1, pool.Count, "Sin candidatos nuevos.");
        }

        /// <summary>
        /// El panel del cuadro (0.0.92) no asigna memoria al recomponer si no cambia nada de lo que dice: minuto a minuto, en
        /// la primera campaña y en la segunda, con el cuadro incorporado.
        /// </summary>
        [Test]
        public void TheCadrePanelAllocatesOnlyWhenWhatItSaysChanges()
        {
            var m = new CadreModel();
            int quiet = 0, changed = 0;
            void Run(string where, int minutes)
            {
                for (int i = 0; i < 5; i++)
                {
                    Minutes(1);
                    m.Refresh(_game);
                }

                for (int i = 0; i < minutes; i++)
                {
                    List<List<string>> before = TextsOf(m);
                    int composed = m.Compositions;
                    Minutes(1);
                    long start = GC.GetAllocatedBytesForCurrentThread();
                    m.Refresh(_game);
                    long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
                    List<List<string>> after = TextsOf(m);
                    bool same = true;
                    for (int k = 0; k < after.Count && same; k++)
                    {
                        same = before[k].Count == after[k].Count;
                        for (int j = 0; same && j < after[k].Count; j++) same = ReferenceEquals(before[k][j], after[k][j]);
                    }

                    if (m.Compositions == composed) continue;
                    if (!same)
                    {
                        changed++;
                        continue;
                    }

                    Assert.AreEqual(0, bytes, where + ", minuto " + i + ": recompone sin que cambie lo que dice y no asigna.");
                    quiet++;
                }
            }

            Minutes(1);
            Run("campaña 1", 150);
            Regroup();
            Minutes(1);
            Run("campaña 2", 150);
            Assert.Greater(quiet, 200);
            Assert.Greater(changed, 0);
        }

        /// <summary>
        /// Con dos plazas por oficio en la retaguardia (catálogo de prueba), la regla, la propuesta y el motivo compuesto de un
        /// oficio ya cubierto dicen lo mismo que siempre (0.0.92).
        /// </summary>
        [Test]
        public void TwoPlacesPerTradeSayWhatTheyAlwaysSaid()
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Cadre));
            Entry(doc.GetArray("entries"), "cad.rear").Set("perTrade", 2);
            src.Set(CatalogDocuments.Cadre, JsonWriter.Write(doc));
            GameManager game = GameComposition.CreateGame(TestGames.Config(), null, GameCatalog.Load(src));
            game.Start();
            _game.Dispose();
            Bind(game);
            Minutes(1);
            Assert.AreEqual(2, _cadre.DefinitionOf(CadreKind.Rear).PerTrade);

            // Todo el personal en un mismo oficio, con la experiencia de sobra.
            JsonObject r = JsonReader.ParseObject(JsonWriter.Write(_rear.CaptureState()));
            JsonArray staff = r.GetArray("staff");
            for (int i = 0; i < staff.Count; i++) staff[i].AsObject().Set("t", 0).Set("x", 1440.0 * (25 + i));
            _rear.RestoreState(r, null);
            List<CadreCandidate> rear = Proposal(CadreKind.Rear);
            Assert.AreEqual(2, rear.Count(c => c.Selected), "Dos del mismo oficio.");
            Assert.AreEqual(CadreResult.Ok, Designate(CadreKind.Rear, rear[0].Serial));
            Assert.AreEqual(CadreResult.Ok, Designate(CadreKind.Rear, rear[1].Serial));
            var model = new CadreModel();
            model.Refresh(_game);
            OldAndNow(model, "dos plazas por oficio");
            StringAssert.Contains(" · 2 POR OFICIO · ", model.RearRuleText);
            var into = new TextComposer(8);
            int full = 0;
            foreach (RearStaffMember m in _rear.Staff)
            {
                string name, reason;
                CadreResult res = _cadre.CanDesignate(CadreKind.Rear, m.Serial, out name, out reason);
                Assert.AreEqual(res, _cadre.CanDesignate(CadreKind.Rear, m.Serial, into.Begin().Add('>')));
                Assert.AreEqual(">" + reason, into.ToString());
                if (res == CadreResult.TradeFull)
                {
                    Assert.AreEqual("SU OFICIO YA TIENE 2 MAESTROS DESIGNADOS", reason);
                    full++;
                }
            }

            Assert.Greater(full, 0);
            Assert.AreEqual("SU OFICIO YA TIENE 2 MAESTROS DESIGNADOS", model.Rear.First(x => !x.Designated).Reason);
        }

        // ---------------------------------------------------------------- Recuento sin propuesta (0.0.92)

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
            int checks = 0, full = 0, short_ = 0, capped = 0, tolerance = 0, refusals = 0;
            var seen = new HashSet<int>();
            var results = new HashSet<CadreResult>();
            var pools = new Dictionary<CadreKind, List<CadreCandidate>> { { CadreKind.Front, new List<CadreCandidate>() }, { CadreKind.Rear, new List<CadreCandidate>() } };
            var pooled = new List<CadreCandidate>();
            var into = new TextComposer(8);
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

                    // La propuesta con reserva (0.0.92) es la de siempre, con el destino de siempre, y la reserva se reutiliza.
                    _cadre.Proposal(kind, pooled, pools[kind]);
                    Assert.AreEqual(proposal.Count, pooled.Count, kind + " en el estado " + v);
                    for (int i = 0; i < proposal.Count; i++)
                    {
                        CadreCandidate a = proposal[i], b = pooled[i];
                        string where = kind + " " + i + " en el estado " + v;
                        Assert.AreEqual(a.Kind, b.Kind, where);
                        Assert.AreEqual(a.Serial, b.Serial, where);
                        Assert.AreEqual(a.Name, b.Name, where);
                        Assert.AreEqual(kind == CadreKind.Front ? a.Soldier.Name : a.Staff.Given + " " + a.Staff.Surname, b.Name, where);
                        Assert.AreEqual(kind == CadreKind.Front ? _cadre.PostOf(a.Soldier) : _cadre.TradeName(a.Staff.Trade) + " · " + _rear.GradeName(a.Staff.Grade), b.Detail, where);
                        Assert.AreEqual(a.Detail, b.Detail, where);
                        Assert.AreEqual(a.Experience, b.Experience, where);
                        Assert.AreEqual(a.Carried, b.Carried, where);
                        Assert.AreEqual(a.Engagements, b.Engagements, where);
                        Assert.AreEqual(a.Campaigns, b.Campaigns, where);
                        Assert.AreEqual(a.Designated, b.Designated, where);
                        Assert.AreEqual(a.Selected, b.Selected, where);
                        Assert.AreEqual(a.Trade, b.Trade, where);
                        Assert.AreEqual(a.Wounded, b.Wounded, where);
                        Assert.AreSame(a.Soldier, b.Soldier, where);
                        Assert.AreSame(a.Staff, b.Staff, where);
                        CollectionAssert.Contains(pools[kind], b, where);
                    }

                    var first = new List<CadreCandidate>(pooled);
                    var details = first.Select(c => c.Detail).ToList();
                    _cadre.Proposal(kind, pooled, pools[kind]);
                    for (int i = 0; i < first.Count; i++)
                    {
                        Assert.AreSame(first[i], pooled[i], "Sin cambios, los mismos candidatos.");
                        Assert.AreSame(details[i], pooled[i].Detail, "Y la misma cadena de su destino.");
                    }

                    // El motivo compuesto es el de siempre, a continuación de lo que ya haya en el búfer.
                    var serials = kind == CadreKind.Front ? _garrison.Soldiers.Select(x => x.Serial).ToList() : _rear.Staff.Select(x => x.Serial).ToList();
                    serials.Add(99999);
                    foreach (int serial in serials)
                    {
                        string name, reason;
                        CadreResult res = _cadre.CanDesignate(kind, serial, out name, out reason);
                        Assert.AreEqual(res, _cadre.CanDesignate(kind, serial, into.Begin().Add('>')), kind + " " + serial + " en el estado " + v);
                        Assert.AreEqual(">" + reason, into.ToString(), kind + " " + serial + " en el estado " + v);
                        Assert.AreEqual(res, _cadre.CanDesignate(kind, serial, null));
                        results.Add(res);
                        if (res != CadreResult.Ok) refusals++;
                    }
                }
            }

            Assert.AreEqual(96, checks);
            Assert.Greater(tolerance, 0, "Un maestro dentro de la tolerancia del mínimo.");
            Assert.Greater(full, 5, "Con más candidatos que plazas.");
            Assert.Greater(short_, 5, "Con plazas de sobra.");
            Assert.Greater(capped, 5, "Con oficios que ya tienen sus plazas.");
            Assert.Greater(seen.Count, 6);
            Assert.IsTrue(seen.Contains(0));
            Assert.Greater(refusals, 100);
            CollectionAssert.IsSubsetOf(new[] { CadreResult.Ok, CadreResult.Unknown, CadreResult.BelowMinimum, CadreResult.Full, CadreResult.TradeFull }, results);
        }
    }
}
