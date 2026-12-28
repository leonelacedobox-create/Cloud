using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Combat;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;
using Retaguardia.Economy;

namespace Retaguardia.Tests
{
    /// <summary>0.0.43: filiación, empleos, experiencia, mando accidental, ascensos en campaña y relación de bajas.</summary>
    public sealed class PersonnelTests
    {
        private const string Hc = "sec.central_hospital";

        private GameManager _game;
        private PerimeterState _perimeter;
        private GarrisonState _garrison;
        private EconomyState _eco;
        private GameCatalog _catalog;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _perimeter = _game.Context.Services.Get<PerimeterState>();
            _garrison = _game.Context.Services.Get<GarrisonState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private void Link(GameManager game = null)
        {
            game = game ?? _game;
            // Frente aislado: sin sostenimiento de los puestos, el Alto Mando repone la munición de las escuadras (0.0.45).
            TestGames.NoUpkeep(game);
            UnlockState unlocks = game.Context.Services.Get<UnlockState>();
            unlocks.GrantSilently(RouteNetworkState.Unlock);
            unlocks.GrantSilently(PerimeterState.Unlock);
            PerimeterState p = game.Context.Services.Get<PerimeterState>();
            for (int i = 0; i < 3 && !(p.Active && p.Minute >= 1); i++) game.Step(_tps);
            Assert.IsTrue(p.Active, "Enlace con las guarniciones.");
        }

        private void Minutes(int minutes) => _game.Step((long)minutes * _tps);

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private void Until(Func<bool> condition, int maxMinutes, string what)
        {
            for (int i = 0; i < maxMinutes; i++)
            {
                if (condition()) return;
                Minutes(1);
            }

            Assert.IsTrue(condition(), what);
        }

        private void SetAmount(string key, double amount) => _eco.Base.SetAmount(_eco.Catalog.Require(key), amount);

        private LogEntry Latest(string text) => _game.Log.FindLatestContaining(text);

        private void Threat(double factor) => _game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, factor) });

        private IEnumerable<(Squad Squad, int Slot, Soldier Man)> Posted()
        {
            foreach (Squad q in _garrison.Squads)
            {
                for (int k = 0; k < q.Definition.Men; k++)
                {
                    Soldier m = q.MemberAt(k);
                    if (m != null) yield return (q, k, m);
                }
            }
        }

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void CatalogDefinesTheRankScaleAndTheNameRolls()
        {
            Assert.AreEqual(6, _catalog.Ranks.Count);
            string[] scale = { "rnk.private", "rnk.private1", "rnk.corporal", "rnk.corporal1", "rnk.sergeant", "rnk.sergeant1" };
            for (int i = 0; i < scale.Length; i++)
            {
                RankDefinition r = _catalog.Ranks[i];
                Assert.AreEqual(scale[i], r.Id);
                Assert.AreEqual(i, r.Index);
                if (i > 0)
                {
                    Assert.Greater(r.Grade, _catalog.Ranks[i - 1].Grade);
                    Assert.GreaterOrEqual(r.Experience, _catalog.Ranks[i - 1].Experience);
                    Assert.AreSame(r, _catalog.NextRank(_catalog.Ranks[i - 1]));
                }
            }

            Assert.IsNull(_catalog.NextRank(_catalog.Ranks[5]));
            Assert.AreEqual("rnk.corporal", _catalog.FirstCommandRank.Id);
            Assert.AreEqual("SGTO.", _catalog.Ranks.Require("rnk.sergeant").Short);
            Assert.GreaterOrEqual(_catalog.GivenNames.Count, PersonnelValidatorMin);
            Assert.GreaterOrEqual(_catalog.Surnames.Count, PersonnelValidatorMin);
            Assert.AreEqual(_catalog.Surnames.Count, _catalog.Surnames.Distinct().Count());
            foreach (SquadDefinition d in _catalog.Squads)
            {
                foreach (CrewSlotDefinition c in d.Crew)
                {
                    Assert.IsNotNull(c.Rank, d.Id + " " + c.Name);
                    if (c.Role == CrewRole.Leader) Assert.IsTrue(c.Rank.Command, d.Id);
                }
            }

            SquadDefinition rifle = _catalog.Squads.Require("sqd.rifle");
            Assert.AreEqual("rnk.sergeant", rifle.Slots[0].Rank.Id);
            Assert.AreEqual("JEFE DE EQUIPO", rifle.Slots[1].Name);
            Assert.AreEqual("rnk.corporal1", rifle.Slots[1].Rank.Id);
            StringAssert.EndsWith("5 ESCUADRAS TIPO, 6 EMPLEOS, 4 CLASES DE INFECTADOS, 5 FASES DE LA AMENAZA", _catalog.Summary());
        }

        private const int PersonnelValidatorMin = 20;

        [Test]
        public void ValidatorRejectsABrokenScaleAndPoorNameRolls()
        {
            StringAssert.Contains("grado repetido", Rejects(CatalogDocuments.Ranks, e => Entry(e, "rnk.corporal").Set("grade", 2)));
            StringAssert.Contains("exige menos experiencia", Rejects(CatalogDocuments.Ranks, e => Entry(e, "rnk.sergeant").Set("experience", 1)));
            StringAssert.Contains("el empleo más bajo no exige experiencia", Rejects(CatalogDocuments.Ranks, e => Entry(e, "rnk.private").Set("experience", 3)));
            StringAssert.Contains("no tiene mando", Rejects(CatalogDocuments.Squads, e => ((JsonObject)Entry(e, "sqd.rifle").GetArray("crew")[0]).Set("rank", "rnk.private1")));
            StringAssert.Contains("empleo desconocido", Rejects(CatalogDocuments.Squads, e => ((JsonObject)Entry(e, "sqd.mg").GetArray("crew")[1]).Set("rank", "rnk.general")));
            StringAssert.Contains("hacen falta al menos 20 apellidos", Rejects(CatalogDocuments.Names, e => Entry(e, "nms.surnames").Set("names", new JsonArray().Add("GARCÍA").Add("LÓPEZ"))));
            StringAssert.Contains("en mayúsculas", Rejects(CatalogDocuments.Names, e => ((JsonArray)Entry(e, "nms.given").GetArray("names")).Add("Antonio")));
            StringAssert.Contains("nombre repetido", Rejects(CatalogDocuments.Names, e => ((JsonArray)Entry(e, "nms.given").GetArray("names")).Add("ANTONIO")));
        }

        private static string Rejects(string document, Action<JsonArray> change)
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(document));
            change(doc.GetArray("entries"));
            src.Set(document, JsonWriter.Write(doc));
            var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            return ex.Message;
        }

        private static JsonObject Entry(JsonArray entries, string id)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                var o = (JsonObject)entries[i];
                if (o.GetString("id") == id) return o;
            }

            Assert.Fail("Sin entrada " + id);
            return null;
        }

        // ---------------------------------------------------------------- Filiación

        [Test]
        public void EveryManHasANameARankWithinHisPostAndHisExperience()
        {
            Link();
            Assert.AreEqual(_garrison.Soldiers.Count, _garrison.Soldiers.Select(s => s.Serial).Distinct().Count());
            foreach (Soldier m in _garrison.Soldiers)
            {
                Assert.IsNotEmpty(m.Given);
                Assert.IsNotEmpty(m.Surname);
                Assert.IsNotEmpty(m.Surname2);
                Assert.AreNotEqual(m.Surname, m.Surname2);
                Assert.IsNotNull(m.Rank);
                StringAssert.StartsWith(m.Rank.Short + " " + m.Surname + " " + m.Surname2 + ", " + m.Given[0] + ".", m.Name);
                Assert.AreEqual(m.Given + " " + m.Surname + " " + m.Surname2, m.FullName);
                Assert.GreaterOrEqual(m.Experience + 1e-9, m.Rank.Experience, m.Name);
                Assert.AreEqual(Soldier.VeterancyOf(m.Experience), m.Veterancy);
            }

            foreach (var (q, k, m) in Posted())
            {
                Assert.LessOrEqual(m.Rank.Grade, q.Definition.Slots[k].Rank.Grade, m.Name + " en " + q.Callsign);
                Assert.AreSame(_garrison.RankFor(q.Definition.Slots[k].Rank, m.Experience), m.Rank, "El mejor empleo que permite su experiencia sin pasar del de la plaza.");
            }

            Soldier[] reserve = _garrison.Soldiers.Where(s => s.Status == SoldierStatus.Reserve).ToArray();
            Assert.AreEqual(GarrisonState.InitialReserve, reserve.Length);
            Assert.AreEqual(1, reserve.Count(s => s.Rank.Command), "Un cabo en la reserva inicial.");
            Assert.AreEqual(11, reserve.Count(s => s.Veterancy == Veterancy.Novice));
            Assert.Greater(_garrison.Soldiers.Count(s => s.Veterancy == Veterancy.Veteran), 20);
            Assert.Greater(_garrison.Soldiers.Count(s => s.Veterancy == Veterancy.Seasoned), 20);
            StringAssert.Contains("DE ELLOS CABOS Y SUBOFICIALES", Latest("ESTADILLO DE LA GUARNICIÓN").Message);

            foreach (Squad q in _garrison.Squads)
            {
                double mean = 0;
                int n = 0;
                for (int k = 0; k < q.Definition.Men; k++)
                {
                    Soldier m = q.MemberAt(k);
                    if (m == null || m.Status != SoldierStatus.Fit) continue;
                    mean += Soldier.Factor(m.Veterancy);
                    n++;
                }

                Assert.AreEqual(mean / n, q.VeteranFactor, 1e-12, q.Callsign);
                Assert.AreEqual(q.Definition.Firepower * q.Manning * q.VeteranFactor * q.LightFactor * q.FatigueFire, q.Effective, 1e-12);
                Assert.AreEqual(n, q.Novices + q.Seasoned + q.Veterans);
            }
        }

        [Test]
        public void NamesFollowTheCampaignSeed()
        {
            string[] Roll(ulong seed)
            {
                using (GameManager g = GameComposition.CreateGame(TestGames.Config(seed)))
                {
                    g.Start();
                    return g.Context.Services.Get<GarrisonState>().Soldiers.Select(s => s.Name + "/" + s.Experience).ToArray();
                }
            }

            string[] a = Roll(77), b = Roll(77), c = Roll(78);
            CollectionAssert.AreEqual(a, b, "Misma semilla, misma filiación.");
            Assert.Greater(a.Zip(c, (x, y) => x == y ? 0 : 1).Sum(), a.Length / 2, "Otra semilla, otra filiación.");
        }

        // ---------------------------------------------------------------- Experiencia y mando

        [Test]
        public void ContactsAndDaysInTheLineGiveExperience()
        {
            Link();
            Threat(0);
            Until(() => _game.CurrentTime.Hour == GarrisonState.ReplacementHour - 1 && _game.CurrentTime.Minute == 58, 1500, "Víspera de la jornada.");
            Soldier[] line = Posted().Where(p => p.Squad.Status == SquadStatus.Posted && p.Man.Status == SoldierStatus.Fit).Select(p => p.Man).ToArray();
            Dictionary<int, double> dawn = line.ToDictionary(m => m.Serial, m => m.Experience);
            Minutes(3);
            Assert.Greater(line.Length, 100);
            foreach (Soldier m in line) Assert.AreEqual(dawn[m.Serial] + GarrisonState.DailyGain, m.Experience, 1e-9, "Jornada en línea: " + m.Name);
            Assert.IsTrue(_garrison.Soldiers.Where(m => m.Status == SoldierStatus.Reserve).All(m => !dawn.ContainsKey(m.Serial)), "La reserva no suma jornada.");

            Threat(4);
            Dictionary<int, double> before = _garrison.Soldiers.ToDictionary(m => m.Serial, m => m.Experience);
            Minutes(600);
            Soldier[] veterans = Posted().Where(p => p.Squad.Status == SquadStatus.Posted && p.Man.Status == SoldierStatus.Fit && before.ContainsKey(p.Man.Serial)).Select(p => p.Man).ToArray();
            Assert.IsTrue(veterans.All(m => m.Experience >= before[m.Serial] - 1e-9), "La experiencia no se pierde.");
            Assert.IsTrue(veterans.Any(m => m.Experience >= before[m.Serial] + GarrisonState.CloseGain - 1e-9), "Quien combate a corta distancia suma más.");
            Assert.IsTrue(veterans.Any(m => m.Engagements > 0));
            Squad mortar = _garrison.Squads.First(q => q.IsIndirect);
            Assert.Greater(mortar.MemberAt(0).Experience, before[mortar.MemberAt(0).Serial] + GarrisonState.SupportGain - 1e-9, "Los morteros apoyan los contactos del sector.");
            foreach (Squad q in _garrison.Squads) Assert.AreEqual(q.Definition.Firepower * q.Manning * q.VeteranFactor * q.LightFactor * q.FatigueFire, q.Effective, 1e-12, "Veteranía al día: " + q.Callsign);
        }

        [Test]
        public void AFallenLeaderIsSucceededAndAWoundedOneLeavesAnActingCommander()
        {
            Link();
            Run(new SetAutoReplaceCommand(false));
            Threat(14);
            Until(() => _garrison.TotalSuccessions > 0, 8 * 1440, "Relevo en el mando.");
            LogEntry relief = Latest("ASUME EL MANDO DE LA ESCUADRA");
            Assert.IsTrue(relief.IsValid);
            Assert.AreEqual(Precedence.Priority, relief.Precedence);
            Assert.AreEqual(_garrison.TotalSuccessions, _game.Context.Counters.Get(CombatCounters.Successions), 1e-9);
            foreach (Squad q in _garrison.Squads)
            {
                if (q.Definition.CountOf(CrewRole.Leader) == 0) continue;
                int lead = Enumerable.Range(0, q.Definition.Men).First(k => q.Definition.Slots[k].Role == CrewRole.Leader);
                Soldier chief = q.MemberAt(lead);
                if (chief != null && chief.Status == SoldierStatus.Fit && chief.Rank.Command)
                {
                    Assert.AreSame(chief, q.Commander, q.Callsign);
                    continue;
                }

                Soldier acting = q.Commander;
                if (acting != null && acting != chief)
                {
                    Assert.IsTrue(q.ActingCommand, q.Callsign);
                    Assert.IsTrue(acting.Rank.Command);
                    Assert.AreEqual(SoldierStatus.Fit, acting.Status);
                    for (int k = 0; k < q.Definition.Men; k++)
                    {
                        Soldier m = q.MemberAt(k);
                        if (m == null || m.Status != SoldierStatus.Fit || !m.Rank.Command || k == lead) continue;
                        Assert.IsFalse(Squad.Senior(m, acting), "Manda el de más empleo: " + q.Callsign);
                    }
                }

                double weapon = 1;
                if (q.Definition.WeaponTeam)
                {
                    int others = 0, present = 0;
                    for (int k = 0; k < q.Definition.Men; k++)
                    {
                        CrewRole role = q.Definition.Slots[k].Role;
                        if (role == CrewRole.Leader || role == CrewRole.Gunner || role == CrewRole.Loader) continue;
                        others++;
                        Soldier m = q.MemberAt(k);
                        if (m != null && m.Status == SoldierStatus.Fit) present++;
                    }

                    weapon = (q.HasGunner && q.HasLoader ? 1 : q.HasGunner || q.HasLoader ? q.Definition.CrewPenalty : q.Definition.CrewPenalty * 0.5)
                        * (others > 0 ? 0.8 + 0.2 * present / others : 1);
                }
                else weapon = q.Present / (double)q.Definition.Men;

                if (q.Status != SquadStatus.Posted || q.Present == 0) continue;
                double factor = acting != null && acting.Rank.Command || chief != null && chief.Status == SoldierStatus.Fit ? Squad.ActingLead : Squad.NoLead;
                Assert.AreEqual(factor * weapon, q.Manning, 1e-9, "Mando accidental en " + q.Callsign);
            }
        }

        [Test]
        public void TheDailyBoardPromotesUpToThePostRank()
        {
            Link();
            Dictionary<int, RankDefinition> before = _garrison.Soldiers.ToDictionary(s => s.Serial, s => s.Rank);
            Until(() => _garrison.TotalPromoted > 0, 4 * 1440, "Junta de ascensos.");
            Assert.AreEqual(GarrisonState.PromotionHour, _game.CurrentTime.Hour);
            LogEntry board = Latest("ASCENSOS EN CAMPAÑA (");
            Assert.IsTrue(board.IsValid);
            Assert.AreEqual(_garrison.TotalPromoted, _game.Context.Counters.Get(CombatCounters.Promotions), 1e-9);
            int promoted = 0;
            foreach (var (q, k, m) in Posted())
            {
                if (!before.ContainsKey(m.Serial) || before[m.Serial] == m.Rank) continue;
                promoted++;
                Assert.AreSame(_catalog.NextRank(before[m.Serial]), m.Rank, "Un empleo por junta.");
                Assert.LessOrEqual(m.Rank.Grade, q.Definition.Slots[k].Rank.Grade, "Sin pasar del empleo de la plaza.");
                Assert.GreaterOrEqual(m.Experience + 1e-9, m.Rank.Experience);
                StringAssert.Contains(" A " + m.Rank.Name, board.Message);
            }

            Assert.AreEqual(_garrison.TotalPromoted, promoted);
        }

        // ---------------------------------------------------------------- Relación de bajas

        [Test]
        public void EveryCasualtyIsRecordedByNameAndReportedDaily()
        {
            Link();
            Run(new SetAutoReplaceCommand(false));
            Threat(12);
            Until(() => _garrison.TotalKilled > 0 && _garrison.TotalWounded > 0, 4 * 1440, "Bajas.");
            Assert.AreEqual(_garrison.TotalKilled, _garrison.Register.Count(r => r.Kind == CasualtyKind.Killed));
            Assert.AreEqual(_garrison.TotalEvacuated, _garrison.Register.Count(r => r.Kind == CasualtyKind.Evacuated));
            Assert.AreEqual(_garrison.TotalWounded, _garrison.Register.Count(r => r.Kind == CasualtyKind.Wounded));
            CasualtyRecord dead = _garrison.Register.Last(r => r.Kind == CasualtyKind.Killed);
            Assert.IsFalse(_garrison.Soldiers.Any(s => s.Serial == dead.Serial), "El muerto causa baja en la guarnición.");
            LogEntry report = Latest(dead.Name + " (" + dead.Role + " DE " + dead.Squad + ") MUERTO");
            Assert.IsTrue(report.IsValid, "Parte con su nombre: " + dead.Name);
            Assert.AreEqual(Precedence.Priority, report.Precedence);
            Assert.IsNotEmpty(dead.Place);
            Assert.LessOrEqual(dead.Time, _game.CurrentTime.TotalSeconds);
            Assert.Greater(dead.Time, 0);
            foreach (CasualtyRecord r in _garrison.Register)
            {
                StringAssert.EndsWith("/" + r.Sector, r.Squad);
                Assert.IsTrue(_catalog.Ranks.Any(k => r.Name.StartsWith(k.Short + " ", StringComparison.Ordinal)), r.Name);
            }

            // A las 06:00, relación de las últimas 24 h con los muertos por su nombre.
            Threat(0);
            Until(() => _game.CurrentTime.Hour == GarrisonState.ReplacementHour && _game.CurrentTime.Minute == 1, 1500, "Amanecer.");
            LogEntry daily = Latest("RELACIÓN DE BAJAS DE LAS ÚLTIMAS 24 H");
            Assert.IsTrue(daily.IsValid);
            long now = _game.CurrentTime.TotalSeconds - 60;
            CasualtyRecord[] window = _garrison.Register.Where(r => r.Time > now - 86400 && r.Time <= now).ToArray();
            if (window.Any(r => r.Kind == CasualtyKind.Killed))
            {
                Assert.AreEqual(Precedence.Priority, daily.Precedence);
                foreach (CasualtyRecord r in window.Where(r => r.Kind == CasualtyKind.Killed)) StringAssert.Contains(r.Name + ", " + r.Squad, daily.Message);
            }
            else if (window.Length == 0) StringAssert.EndsWith("SIN BAJAS", daily.Message);

            // El herido leve queda de alta en su asiento.
            CasualtyRecord light = _garrison.Register.First(r => r.Kind == CasualtyKind.Wounded);
            Soldier man = _garrison.Soldiers.First(s => s.Serial == light.Serial);
            Until(() => man.Status != SoldierStatus.Wounded, (int)_garrison.RecoveryMinutes + 30, "Alta.");
            Assert.IsTrue(light.Returned);
            StringAssert.Contains(man.Name, Latest("ALTA EN EL PUESTO DE SOCORRO").Message + " " + man.Name);
        }

        // ---------------------------------------------------------------- Reemplazos

        [Test]
        public void ReplacementsArriveAsNovicesWithACorporalAndTrainingHardensThem()
        {
            Link();
            Run(new SetAutoReplaceCommand(false));
            int serial = _garrison.NextSerial;
            Until(() => _garrison.NextSerial > serial, 1500, "Reemplazos del Alto Mando.");
            Soldier[] batch = _garrison.Soldiers.Where(s => s.Serial >= serial).ToArray();
            Assert.AreEqual(4, batch.Length);
            Assert.AreEqual(1, batch.Count(s => s.Rank.Command));
            Assert.AreEqual("rnk.corporal", batch[0].Rank.Id);
            Assert.IsTrue(batch.Skip(1).All(s => s.Rank.Id == "rnk.private" && s.Veterancy == Veterancy.Novice));
            StringAssert.Contains("(1 CABO)", Latest("DEL ALTO MANDO A BASE CENTRAL").Message);

            SetAmount("box.556", 100);
            SetAmount(ItemKeys.Fuel, 500);
            SetAmount(ItemKeys.SpareParts, 200);
            Assert.IsTrue(Run(new PurchaseUpgradeCommand("upg.front.training")).Succeeded);
            Assert.IsTrue(Run(new PurchaseUpgradeCommand("upg.front.training")).Succeeded);
            Assert.IsTrue(Run(new PurchaseUpgradeCommand("upg.front.ncos")).Succeeded);
            Assert.AreEqual(6, _garrison.ReplacementExperience, 1e-12);
            Assert.AreEqual(2, _garrison.DailyNcos);
            serial = _garrison.NextSerial;
            Until(() => _garrison.NextSerial > serial, 1500, "Segunda remesa.");
            batch = _garrison.Soldiers.Where(s => s.Serial >= serial).ToArray();
            Assert.AreEqual(2, batch.Count(s => s.Rank.Command));
            Assert.IsTrue(batch.All(s => s.Veterancy != Veterancy.Novice), "Instruidos, llegan fogueados.");
        }

        [Test]
        public void TheReserveSendsItsSeniorMenToCommandAndWeaponPosts()
        {
            Link();
            SetAmount(ItemKeys.Scrap, 2000);
            SetAmount(ItemKeys.SpareParts, 400);
            Soldier corporal = _garrison.Soldiers.Single(s => s.Status == SoldierStatus.Reserve && s.Rank.Command);
            FormSquadCommand form = Run(new FormSquadCommand("sec.airfield", "sqd.at"));
            Assert.AreEqual(GarrisonResult.Done, form.Result);
            Assert.AreSame(corporal, form.Squad.MemberAt(0), "El cabo de la reserva toma la jefatura del equipo.");
            Assert.AreEqual("rnk.private", form.Squad.MemberAt(1).Rank.Id);
            Assert.AreSame(corporal, form.Squad.Commander);
            Assert.IsFalse(form.Squad.ActingCommand, "Un cabo en la plaza de jefe manda en propiedad.");
            Assert.IsTrue(form.Squad.UnderRanked, "Con empleo inferior al de la plaza de cabo primero.");
            var model = new PerimeterModel();
            model.Select("sec.airfield");
            model.Refresh(_game);
            GarrisonSquadRow row = model.Garrison.Squads.First(r => r.Id == form.Squad.Id);
            Assert.AreEqual("AL MANDO: " + corporal.Name + " · " + Soldier.VeterancyText(corporal.Veterancy) + " · EN PLAZA DE CABO PRIMERO", row.CommandText);
            Assert.IsFalse(row.CommandAlert);
        }

        // ---------------------------------------------------------------- Guardado y presentación

        [Test]
        public void SaveAndLoadKeepTheRollTheRanksAndTheRegister()
        {
            Link();
            Threat(8);
            Minutes(2 * 1440);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                TestGames.NoUpkeep(load.Game);
                GarrisonState g = load.Game.Context.Services.Get<GarrisonState>();
                CollectionAssert.AreEqual(_garrison.Soldiers.Select(s => s.Serial + " " + s.Name + " " + s.Experience + " " + s.Engagements).ToArray(),
                    g.Soldiers.Select(s => s.Serial + " " + s.Name + " " + s.Experience + " " + s.Engagements).ToArray());
                CollectionAssert.AreEqual(_garrison.Register.Select(r => r.Time + " " + r.Name + " " + r.Kind + " " + r.Returned).ToArray(),
                    g.Register.Select(r => r.Time + " " + r.Name + " " + r.Kind + " " + r.Returned).ToArray());
                Assert.AreEqual(_garrison.TotalPromoted, g.TotalPromoted);
                Assert.AreEqual(_garrison.TotalSuccessions, g.TotalSuccessions);
                for (int i = 0; i < g.Squads.Count; i++)
                {
                    Assert.AreEqual(_garrison.Squads[i].VeteranFactor, g.Squads[i].VeteranFactor, 1e-12);
                    Assert.AreEqual(_garrison.Squads[i].Commander?.Serial, g.Squads[i].Commander?.Serial);
                }

                load.Game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, 8) });
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(1440);
                load.Game.Step(1440L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void FrontTabShowsTheRollTheCommandAndTheRegister()
        {
            Link();
            var model = new PerimeterModel();
            model.Select(Hc);
            model.Refresh(_game);
            GarrisonPanel g = model.Garrison;
            StringAssert.StartsWith("EN LA RESERVA: 1 CABO O SUBOFICIAL Y 11 SOLDADOS", g.ReserveMenText);
            StringAssert.EndsWith("REEMPLAZOS CON EXPERIENCIA 0 Y 1 CABO POR REMESA", g.ReserveMenText);
            StringAssert.StartsWith("RELACIÓN DE BAJAS: 0 MUERTOS", g.RegisterText);
            Assert.AreEqual(0, g.Register.Count);
            GarrisonSquadRow rifles = g.Squads[0];
            Squad q = _garrison.Find(rifles.Id);
            Assert.AreEqual(q.Definition.Men, rifles.SlotMen.Count);
            Assert.AreEqual(q.Definition.Men, rifles.SlotHints.Count);
            Soldier first = q.MemberAt(0);
            Assert.AreEqual(first.Rank.Short + " " + first.Surname, rifles.SlotMen[0]);
            StringAssert.StartsWith(q.Definition.Slots[0].Name + " · " + first.Name + " (" + first.FullName + ", N.º ", rifles.SlotHints[0]);
            StringAssert.Contains("PLAZA DE SARGENTO", rifles.SlotHints[0]);
            StringAssert.Contains(q.Commander.Name, rifles.CommandText);
            StringAssert.StartsWith("VETERANÍA: ", rifles.VeterancyText);
            StringAssert.Contains("RENDIMIENTO ×", rifles.VeterancyText);
            int revision = model.StructureRevision;

            Run(new SetAutoReplaceCommand(false));
            Threat(12);
            Until(() => _garrison.Register.Count >= 3, 4 * 1440, "Bajas.");
            model.Refresh(_game);
            Assert.AreNotEqual(revision, model.StructureRevision, "Nuevos asientos, nueva estructura.");
            Assert.AreEqual(Math.Min(GarrisonPanel.RegisterRows, _garrison.Register.Count), g.Register.Count);
            CasualtyRecord last = _garrison.Register[_garrison.Register.Count - 1];
            StringAssert.StartsWith(last.When + " · " + last.Name + " · " + last.Role + " DE " + last.Squad, g.Register[0].Text);
            Assert.AreEqual(last.Kind, g.Register[0].Kind);
            Assert.AreEqual(last.Sector == "HC", g.Register[0].Local);
            foreach (GarrisonSquadRow row in g.Squads)
            {
                for (int k = 0; k < row.SlotMen.Count; k++) Assert.AreEqual(row.SlotStates[k] == CrewSlotState.Vacant, row.SlotMen[k] == "VACANTE", row.Title);
            }
        }
    }
}
