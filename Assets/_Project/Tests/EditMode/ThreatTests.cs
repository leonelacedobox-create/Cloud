using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Combat;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.44: clases de infectados, fases de la amenaza, picos de actividad, hordas en oleadas y plan de alerta.</summary>
    public sealed class ThreatTests
    {
        private GameManager _game;
        private PerimeterState _perimeter;
        private ThreatState _threat;
        private EconomyState _eco;
        private GameCatalog _catalog;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _perimeter = _game.Context.Services.Get<PerimeterState>();
            _threat = _game.Context.Services.Get<ThreatState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private void Link()
        {
            // Frente aislado: sin sostenimiento de los puestos, el Alto Mando repone la munición de las escuadras (0.0.45).
            TestGames.NoUpkeep(_game);
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            unlocks.GrantSilently(RouteNetworkState.Unlock);
            unlocks.GrantSilently(PerimeterState.Unlock);
            for (int i = 0; i < 3 && !(_perimeter.Active && _threat.Active); i++) _game.Step(_tps);
            Assert.IsTrue(_threat.Active, "Sección de Inteligencia en servicio con el enlace.");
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

        private void Threat(double factor) => _game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, factor) });

        private void SetAmount(string key, double amount) => _eco.Base.SetAmount(_eco.Catalog.Require(key), amount);

        /// <summary>Lleva la campaña al día de la primera noche de horda, a las 1700.</summary>
        private void ToHordeEve()
        {
            Until(() => _threat.NextHordeDay >= 0, 4 * 1440, "La fase de grupos trae hordas.");
            long target = (_threat.LinkDay + _threat.NextHordeDay) * 1440L + 17 * 60;
            Minutes((int)(target - _threat.Now));
        }

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void CatalogDefinesFourInfectedClassesAndFiveThreatStages()
        {
            Assert.AreEqual(4, _catalog.Infected.Count);
            CollectionAssert.AreEqual(new[] { "inf.walker", "inf.runner", "inf.mass", "inf.armored" }, _catalog.Infected.Select(i => i.Id).ToArray());
            InfectedDefinition walker = _catalog.InfectedOf(InfectedKind.Walker), runner = _catalog.InfectedOf(InfectedKind.Runner);
            InfectedDefinition mass = _catalog.InfectedOf(InfectedKind.Mass), armored = _catalog.InfectedOf(InfectedKind.Armored);
            Assert.AreEqual(1, walker.Size, 1e-12);
            Assert.AreEqual(0, walker.Armor, 1e-12);
            Assert.Less(runner.Detection, 1, "Los corredores se detectan peor.");
            Assert.Greater(runner.Lethality, 1, "Los corredores son más letales.");
            Assert.IsTrue(mass.Compact);
            Assert.Greater(mass.Wear, 1);
            Assert.Greater(armored.Armor, 0.5, "Los acorazados resisten el fuego ligero.");
            Assert.Greater(armored.Wear, mass.Wear);

            CollectionAssert.AreEqual(new[] { 0, 2, 5, 9, 14 }, _catalog.ThreatStages.Select(s => s.FromDay).ToArray());
            Assert.AreEqual("thr.dispersed", _catalog.StageForDay(0).Id);
            Assert.AreEqual("thr.dispersed", _catalog.StageForDay(1).Id);
            Assert.AreEqual("thr.grouped", _catalog.StageForDay(2).Id);
            Assert.AreEqual("thr.sustained", _catalog.StageForDay(13).Id);
            Assert.AreEqual("thr.general", _catalog.StageForDay(400).Id);
            Assert.AreEqual(0, _catalog.ThreatStages[0].HordeEvery, "La amenaza dispersa no trae hordas.");
            for (int i = 1; i < _catalog.ThreatStages.Count; i++)
            {
                ThreatStageDefinition s = _catalog.ThreatStages[i], prev = _catalog.ThreatStages[i - 1];
                Assert.GreaterOrEqual(s.Contacts, prev.Contacts);
                Assert.Greater(s.HordeEvery, 0, s.Id);
                Assert.LessOrEqual(s.Share(walker), prev.Share(walker) + 1e-12, "Cada fase tiene menos caminantes: " + s.Id);
            }

            Assert.AreEqual(0, _catalog.ThreatStages[0].Share(armored), 1e-12);
            Assert.Greater(_catalog.ThreatStages[4].Share(armored), 0.15);
            Assert.AreEqual(1, _catalog.ThreatStages[2].Mix.Sum(m => m.Weight) / _catalog.ThreatStages[2].MixTotal, 1e-12);

            SquadDefinition rifle = _catalog.Squads.Require("sqd.rifle"), at = _catalog.Squads.Require("sqd.at"), hmg = _catalog.Squads.Require("sqd.hmg");
            Assert.Less(rifle.ArmorFire, 0.1);
            Assert.Greater(at.ArmorFire, hmg.ArmorFire);
            Assert.Greater(hmg.ArmorFire, rifle.ArmorFire);
            UpgradeDefinition listening = _catalog.Upgrades.Require("upg.front.listening");
            Assert.AreEqual(PerimeterState.Unlock, listening.RequiredUnlock);
            StringAssert.EndsWith("4 CLASES DE INFECTADOS, 5 FASES DE LA AMENAZA", _catalog.Summary());
        }

        [Test]
        public void CatalogRejectsBrokenThreatData()
        {
            StringAssert.Contains("falta la clase Walker", Rejects(CatalogDocuments.Infected, e => Entry(e, "inf.walker").Set("kind", "Runner")));
            StringAssert.Contains("clase de infectado desconocida", Rejects(CatalogDocuments.Threat, e => ((JsonObject)Entry(e, "thr.grouped").GetArray("mix")[0]).Set("infected", "inf.ghoul")));
            StringAssert.Contains("la primera fase rige desde el día 0", Rejects(CatalogDocuments.Threat, e => Entry(e, "thr.dispersed").Set("fromDay", 1)));
            StringAssert.Contains("rige desde el mismo día o antes", Rejects(CatalogDocuments.Threat, e => Entry(e, "thr.massing").Set("fromDay", 2)));
            StringAssert.Contains("menos contactos que una fase anterior", Rejects(CatalogDocuments.Threat, e => Entry(e, "thr.general").Set("contacts", 1.0)));
            StringAssert.Contains("un pico de actividad no puede reducir", Rejects(CatalogDocuments.Threat, e => Entry(e, "thr.grouped").Set("peakFactor", 0.5)));
            StringAssert.Contains("las hordas no desaparecen", Rejects(CatalogDocuments.Threat, e => Entry(e, "thr.sustained").Set("hordeEvery", 0)));
            StringAssert.Contains("repetida en la composición", Rejects(CatalogDocuments.Threat,
                e => ((JsonArray)Entry(e, "thr.grouped").GetArray("mix")).Add(new JsonObject().Set("infected", "inf.walker").Set("weight", 5))));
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

            throw new InvalidOperationException(id);
        }

        // ---------------------------------------------------------------- Fases

        [Test]
        public void IntelligenceComesOnlineWithTheLinkAndTheStageAdvancesWithTheDays()
        {
            Minutes(60);
            Assert.IsFalse(_threat.Active, "Sin enlace no hay Sección de Inteligencia.");
            Link();
            Assert.AreEqual("thr.dispersed", _threat.Stage.Id);
            Assert.IsNotNull(_game.Log.FindLatestContaining("SECCIÓN DE INTELIGENCIA EN SERVICIO"));
            Assert.AreEqual(-1, _threat.NextHordeDay, "La amenaza dispersa no trae hordas.");
            Assert.AreEqual(_threat.Stage.Contacts, _threat.SectorFactor(_perimeter.Sectors[0]), 1e-12);

            Until(() => _threat.Stage.Id == "thr.grouped", 2 * 1440 + 10, "Fase 2 desde el día 2.");
            Assert.AreEqual(2, _threat.Day);
            Assert.AreEqual(1, _threat.TotalStageChanges);
            Assert.IsNotNull(_game.Log.FindLatestContaining("LA AMENAZA SOBRE EL PERÍMETRO PASA A FASE 2: GRUPOS EN APROXIMACIÓN"));
            Assert.AreEqual(3, _threat.NextHordeDay, "Primera noche de horda al día siguiente de la fase.");
            StringAssert.Contains("PRÓXIMA NOCHE DE HORDA ESTIMADA: MAÑANA", _threat.SitrepClause());
        }

        [Test]
        public void ContactsCarryTheInfectedClassOfTheStageMix()
        {
            Link();
            Threat(4);
            Minutes(2 * 1440);
            Assert.Greater(_perimeter.TotalContacts, 40);
            int byKind = _catalog.Infected.Sum(k => _threat.KilledOf(k));
            Assert.AreEqual(_perimeter.TotalInfected, byKind, "Cada contacto lleva su clase.");
            Assert.Greater(_threat.KilledOf(_catalog.InfectedOf(InfectedKind.Runner)), 0, "Hay corredores en la amenaza dispersa.");
            Assert.AreEqual(0, _threat.ContactsOf(_catalog.InfectedOf(InfectedKind.Armored)), "Sin acorazados en las dos primeras fases.");
            Assert.IsTrue(_perimeter.RecentContacts.All(c => c.What.StartsWith("GRUPO DE ") || c.What.StartsWith("MASA DE ")));
            Assert.IsTrue(_perimeter.RecentContacts.Any(c => c.What.EndsWith(" CAMINANTES")));
        }

        // ---------------------------------------------------------------- Picos de actividad

        [Test]
        public void ActivityPeakIsAnnouncedRaisesContactsAndEnds()
        {
            Link();
            Until(() => _threat.Peak != null, 5 * 1440, "Pico de actividad anunciado.");
            ActivityPeak peak = _threat.Peak;
            Assert.IsFalse(peak.Started);
            Assert.AreEqual(peak.StartAt - (long)(_threat.PeakWarning * 60), peak.WarnAt, 1, "Preaviso de una hora.");
            Assert.IsNotNull(_game.Log.FindLatestContaining("PICO DE ACTIVIDAD PREVISTO A LAS " + ThreatState.Clock(peak.StartAt)));
            Assert.AreEqual(_threat.Stage.Contacts, _threat.SectorFactor(peak.Sector), 1e-12, "Sin efecto hasta que empieza.");

            Until(() => peak.Started, 120, "Comienza el pico.");
            Assert.AreEqual(1, _threat.TotalPeaks);
            Assert.AreEqual(1, _game.Context.Counters.Get(CombatCounters.Peaks), 1e-9);
            Assert.AreEqual(_threat.Stage.Contacts * peak.Factor, _threat.SectorFactor(peak.Sector), 1e-12);
            Assert.AreEqual(_threat.Stage.Contacts * (1 + (peak.Factor - 1) * ThreatState.PeakSpill), _threat.SectorFactor(peak.Sector.Left), 1e-12, "Los vecinos también lo notan.");
            FrontSector far = _perimeter.Sectors.First(s => s != peak.Sector && s != peak.Sector.Left && s != peak.Sector.Right);
            Assert.AreEqual(_threat.Stage.Contacts, _threat.SectorFactor(far), 1e-12);
            Assert.AreEqual(peak.StartAt + (long)Math.Round(_threat.Stage.PeakHours * 60), peak.EndAt);

            Until(() => _threat.Peak == null, (int)(peak.EndAt - _threat.Now) + 2, "Cesa el pico.");
            Assert.IsNotNull(_game.Log.FindLatestContaining(peak.Sector.Callsign + ": CESA EL PICO DE ACTIVIDAD"));
            Assert.AreEqual(_threat.Stage.Contacts, _threat.SectorFactor(peak.Sector), 1e-12);
        }

        [Test]
        public void AlertPlanRaisesTheThreatenedSectorAndRestoresItAfterwards()
        {
            Link();
            SetAlertPlanCommand plan = Run(new SetAlertPlanCommand(AlertPlan.Reinforced));
            Assert.AreEqual(PerimeterResult.Done, plan.Result);
            Assert.AreEqual(PerimeterResult.NoChange, Run(new SetAlertPlanCommand(AlertPlan.Reinforced)).Result);
            Until(() => _threat.Peak != null, 5 * 1440, "Pico anunciado.");
            FrontSector s = _threat.Peak.Sector;
            Assert.AreEqual(SectorPosture.Reinforced, s.Posture, "El plan eleva el sector al recibir el preaviso.");
            Assert.IsTrue(_threat.RaisedOn(s));
            Assert.AreEqual(1, _threat.TotalRaised);
            Assert.IsNotNull(_game.Log.FindLatestContaining("PLAN DE ALERTA: " + s.Callsign + " PASA A ALERTA REFORZADA"));
            Until(() => _threat.Peak == null, 24 * 60, "Cesa el pico.");
            Assert.AreEqual(SectorPosture.Normal, s.Posture, "Restituida al cesar la amenaza.");
            Assert.IsFalse(_threat.RaisedOn(s));

            // Cambiada a mano entretanto: el plan no la toca al cesar.
            Until(() => _threat.Peak != null, 6 * 1440, "Segundo pico anunciado.");
            FrontSector t = _threat.Peak.Sector;
            Assert.AreEqual(PerimeterResult.Done, Run(new SetSectorPostureCommand(t.Sector.Id, SectorPosture.Maximum)).Result);
            Until(() => _threat.Peak == null, 24 * 60, "Cesa el segundo pico.");
            Assert.AreEqual(SectorPosture.Maximum, t.Posture, "La orden del mando prevalece sobre el plan.");
            Assert.IsFalse(_threat.RaisedOn(t));
        }

        [Test]
        public void ListeningPostsExtendTheWarning()
        {
            Link();
            Assert.AreEqual(ThreatState.PeakWarningHours, _threat.PeakWarning, 1e-12);
            Assert.AreEqual(ThreatState.HordeWarningHours, _threat.HordeWarning, 1e-12);
            SetAmount(ItemKeys.Scrap, 1000);
            SetAmount(ItemKeys.SpareParts, 100);
            SetAmount(ItemKeys.Fuel, 200);
            PurchaseUpgradeCommand buy = Run(new PurchaseUpgradeCommand("upg.front.listening"));
            Assert.IsTrue(buy.Succeeded, buy.Status.ToString());
            Assert.AreEqual(ThreatState.PeakWarningHours + 1, _threat.PeakWarning, 1e-12);
            Assert.AreEqual(ThreatState.HordeWarningHours + 1, _threat.HordeWarning, 1e-12);
            Until(() => _threat.Peak != null, 5 * 1440, "Pico anunciado.");
            Assert.AreEqual(120, _threat.Peak.StartAt - _threat.Peak.WarnAt, 1, "Dos horas de preaviso con los puestos de escucha.");
        }

        // ---------------------------------------------------------------- Hordas

        [Test]
        public void HordeIsAnnouncedAtDuskAndAttacksAtNightInWaves()
        {
            Link();
            ToHordeEve();
            Assert.IsNull(_threat.Horde);
            Minutes(61);
            Horde h = _threat.Horde;
            Assert.IsNotNull(h, "A las 1800 la Sección decide la horda de la noche.");
            Assert.AreEqual(_threat.Stage.HordeWaves, h.Waves);
            // La presión enemiga incluye la bonificación de CE sostenido (0.0.51).
            Assert.AreEqual(Math.Max(ThreatState.GroupMin, (int)Math.Round(_threat.Stage.HordeSize * h.Sector.Sector.ThreatLevel * _threat.ThreatFactor)), h.Total);
            long dayStart = h.Night * 1440L;
            Assert.GreaterOrEqual(h.StartAt, dayStart + ThreatState.HordeEarliest);
            Assert.LessOrEqual(h.StartAt, dayStart + ThreatState.HordeEarliest + ThreatState.HordeWindowMinutes);
            Assert.AreEqual(h.StartAt - (long)(ThreatState.HordeWarningHours * 60), h.WarnAt);
            Assert.AreEqual(h.Night - _threat.LinkDay + _threat.Stage.HordeEvery, _threat.NextHordeDay);

            Until(() => h.Warned, (int)(h.WarnAt - _threat.Now) + 2, "Preaviso de horda.");
            Assert.IsNotNull(_game.Log.FindLatestContaining("HORDA EN APROXIMACIÓN AL SECTOR " + h.Sector.Callsign));
            Assert.IsTrue(_threat.HordeOn(h.Sector));
            Until(() => h.Started, (int)(h.StartAt - _threat.Now) + 2, "Primera oleada.");
            Assert.IsNotNull(_game.Log.FindLatestContaining(h.Sector.Callsign + ": HORDA, OLEADA 1 DE " + h.Waves));
            Assert.IsTrue(_perimeter.RecentContacts.Any(c => c.Wave == 1 && c.Sector == h.Sector.Callsign), "Los grupos de la oleada se resuelven en el acto.");

            Until(() => _threat.Horde == null, 6 * 60, "La horda se rechaza.");
            Assert.AreEqual(h.Total, h.Killed, "Toda la horda llega al perímetro.");
            Assert.AreEqual(0, h.Remaining);
            Assert.AreEqual(1, _threat.TotalHordes);
            Assert.AreEqual(h.Waves, _threat.TotalWaves);
            Assert.AreEqual(h.Total, _threat.TotalHordeInfected);
            Assert.AreEqual(1, _game.Context.Counters.Get(CombatCounters.Hordes), 1e-9);
            Assert.AreEqual(h.Waves, _game.Context.Counters.Get(CombatCounters.Waves), 1e-9);
            Assert.AreEqual(1, _threat.Hordes.Count);
            HordeRecord r = _threat.Hordes[0];
            Assert.AreEqual(h.Sector.Callsign, r.Sector);
            Assert.AreEqual(h.Total, r.Total);
            StringAssert.StartsWith(h.Sector.Callsign + ": HORDA RECHAZADA TRAS " + h.Waves + " OLEADAS: " + h.Total + " INFECTADOS ABATIDOS", r.Text);
            Assert.AreEqual(h.Total, Enumerable.Range(0, _catalog.Infected.Count).Sum(i => h.KilledOf(i)));
        }

        [Test]
        public void HordeScalesWithTheThreatAndSaturatesTheFire()
        {
            Link();
            Threat(2);
            ToHordeEve();
            Minutes(61);
            Horde h = _threat.Horde;
            Assert.IsNotNull(h);
            Assert.AreEqual((int)Math.Round(_threat.Stage.HordeSize * h.Sector.Sector.ThreatLevel * _threat.ThreatFactor), h.Total);
            Assert.That(_threat.ThreatFactor, Is.InRange(1.8, 2.0), "Amenaza doble con la bonificación de CE sostenido (−10 % a pleno).");

            FrontApproach a = h.Sector.Approaches.First(x => x.Fire > 0.2);
            InfectedDefinition walker = _catalog.InfectedOf(InfectedKind.Walker), armored = _catalog.InfectedOf(InfectedKind.Armored);
            double fresh = PerimeterSystem.FireAgainst(a, walker, 10);
            Assert.AreEqual(a.Fire * walker.Evasion, fresh, 1e-12);
            Assert.AreEqual(fresh / (1 + 2 * ThreatState.Saturation), PerimeterSystem.FireAgainst(a, walker, 10, 2), 1e-12, "Cada grupo de la oleada satura el fuego del acceso.");
            Assert.AreEqual(a.Fire * (1 - armored.Armor) + a.ArmorFire * armored.Armor, PerimeterSystem.FireAgainst(a, armored, 3), 1e-12);
            Assert.AreEqual(a.MassFire, PerimeterSystem.FireAgainst(a, _catalog.InfectedOf(InfectedKind.Mass), 5) / _catalog.InfectedOf(InfectedKind.Mass).Evasion, 1e-12, "La masa siempre recibe el fuego contra masas.");
            Assert.AreEqual("MASA DE 5 INFECTADOS", PerimeterSystem.GroupText(_catalog.InfectedOf(InfectedKind.Mass), 5));
            Assert.AreEqual("GRUPO DE 4 ACORAZADOS", PerimeterSystem.GroupText(armored, 4));
            Assert.AreEqual("MASA DE 20 CORREDORES", PerimeterSystem.GroupText(_catalog.InfectedOf(InfectedKind.Runner), 20));
        }

        [Test]
        public void NoThreatMeansNoPeaksAndNoHordes()
        {
            Link();
            Threat(0);
            Minutes(5 * 1440);
            Assert.AreEqual(0, _threat.TotalPeaks);
            Assert.AreEqual(0, _threat.TotalHordes);
            Assert.IsNull(_threat.Horde);
            Assert.AreEqual(0, _perimeter.TotalContacts);
            Assert.AreEqual(2, _threat.TotalStageChanges, "Las fases avanzan igualmente.");
        }

        [Test]
        public void ArmoredInfectedNeedHeavyWeapons()
        {
            Link();
            InfectedDefinition armored = _catalog.InfectedOf(InfectedKind.Armored), walker = _catalog.InfectedOf(InfectedKind.Walker);
            FrontSector hc = _perimeter.Find("sec.central_hospital");
            FrontApproach rifles = hc.Approaches.Where(a => a.Squads.Count > 0 && a.Squads.All(q => q.Definition.Id == "sqd.rifle")).OrderByDescending(a => a.Fire).FirstOrDefault();
            Assume.That(rifles, Is.Not.Null, "Acceso guarnecido solo por fusileros.");
            Assert.Less(PerimeterSystem.FireAgainst(rifles, armored, 3), PerimeterSystem.FireAgainst(rifles, walker, 3) * 0.4, "El fusil apenas detiene a los acorazados.");
            FrontApproach heavy = _perimeter.Sectors.SelectMany(s => s.Approaches).OrderByDescending(a => a.ArmorFire).First();
            Assert.Greater(heavy.ArmorFire, rifles.ArmorFire * 3, "Las armas pesadas y contracarro sí.");
            Assert.IsTrue(heavy.Squads.Any(q => q.Definition.ArmorFire >= 0.3));
        }

        // ---------------------------------------------------------------- Guardado y presentación

        [Test]
        public void SaveAndLoadKeepTheHordeAndThePlan()
        {
            Link();
            Run(new SetAlertPlanCommand(AlertPlan.Maximum));
            ToHordeEve();
            Minutes(61);
            Horde h = _threat.Horde;
            Assert.IsNotNull(h);
            Until(() => h.Started && h.Wave < h.Waves, 10 * 60, "Horda entre oleadas.");
            Minutes(2);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                TestGames.NoUpkeep(load.Game);
                ThreatState t = load.Game.Context.Services.Get<ThreatState>();
                Assert.AreEqual(AlertPlan.Maximum, t.Plan);
                Assert.AreEqual(_threat.Stage.Id, t.Stage.Id);
                Assert.IsNotNull(t.Horde);
                Assert.AreEqual(h.Sector.Callsign, t.Horde.Sector.Callsign);
                Assert.AreEqual(h.Wave, t.Horde.Wave);
                Assert.AreEqual(h.Remaining, t.Horde.Remaining);
                Assert.AreEqual(h.Killed, t.Horde.Killed);
                Assert.AreEqual(h.NextWaveAt, t.Horde.NextWaveAt);
                Assert.IsTrue(t.RaisedOn(t.Horde.Sector));
                CollectionAssert.AreEqual(_threat.Reports.Select(r => r.When + r.Text).ToArray(), t.Reports.Select(r => r.When + r.Text).ToArray());
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(12 * 60);
                load.Game.Step(12L * 60 * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                Assert.IsNull(t.Horde);
                Assert.AreEqual(_threat.TotalHordes, t.TotalHordes);
                Assert.AreEqual(SectorPosture.Normal, t.Horde == null ? load.Game.Context.Services.Get<PerimeterState>().Find(h.Sector.Sector.Id).Posture : SectorPosture.Maximum);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void SameSeedGivesTheSameThreat()
        {
            using (GameManager a = GameComposition.CreateGame(TestGames.Config(7)))
            using (GameManager b = GameComposition.CreateGame(TestGames.Config(7)))
            {
                foreach (GameManager g in new[] { a, b })
                {
                    g.Start();
                    UnlockState u = g.Context.Services.Get<UnlockState>();
                    u.GrantSilently(RouteNetworkState.Unlock);
                    u.GrantSilently(PerimeterState.Unlock);
                    g.Step(4L * 1440 * _tps);
                }

                ThreatState ta = a.Context.Services.Get<ThreatState>(), tb = b.Context.Services.Get<ThreatState>();
                Assert.AreEqual(ta.TotalPeaks, tb.TotalPeaks);
                Assert.AreEqual(ta.TotalHordes, tb.TotalHordes);
                CollectionAssert.AreEqual(ta.Reports.Select(r => r.Text).ToArray(), tb.Reports.Select(r => r.Text).ToArray());
                Assert.AreEqual(a.ComputeStateHash(), b.ComputeStateHash());
            }
        }

        /// <summary>
        /// 0.0.89: la inteligencia tiene su propia puerta dentro del frente. Sin revisión propia, firma lo que muestra, y el
        /// minuto solo mientras un pico o una horda anunciados cuentan hacia atrás. Minuto a minuto, por el preaviso, la horda
        /// y sus oleadas, y el pico, dice lo mismo que un frente recién creado; fuera de las cuentas atrás conserva sus textos.
        /// </summary>
        [Test]
        public void TheIntelligencePartFollowsHordesAndPeaksMinuteByMinute()
        {
            var model = new PerimeterModel();
            Link();
            int countdown = 0, kept = 0;
            string stage = null;
            void Watch(Func<bool> until, int maxMinutes, string what)
            {
                for (int m = 0; m < maxMinutes && !until(); m++)
                {
                    for (int c = 0; c < _tps; c++)
                    {
                        _game.Step(1);
                        model.Refresh(_game);
                    }

                    var fresh = new PerimeterModel();
                    fresh.Select(model.SelectedId);
                    fresh.Refresh(_game);
                    ThreatPanel p = model.Threat, f = fresh.Threat;
                    PanelTexts.AreEqual(PanelTexts.Of(f), PanelTexts.Of(p), what + ", minuto " + _threat.Now);
                    Assert.AreEqual(f.Alert, p.Alert, what + ", minuto " + _threat.Now);
                    Assert.AreEqual(f.HordeAlert, p.HordeAlert, what + ", minuto " + _threat.Now);
                    Assert.AreEqual(f.Plan, p.Plan);
                    if (p.PeakText.Contains("(DENTRO DE ") || p.HordeText.Contains("(DENTRO DE ")) countdown++;
                    else if (ReferenceEquals(stage, p.StageText)) kept++;
                    stage = p.StageText;
                }

                Assert.IsTrue(until(), what);
            }

            Assert.IsNotNull(ThreatPanel.SetPlan(_game, AlertPlan.Reinforced));
            ToHordeEve();
            Watch(() => _threat.Horde != null && _threat.Horde.Warned, 10 * 60, "Preaviso de horda");
            Watch(() => _threat.Horde == null, 8 * 60, "Horda rechazada");
            Assert.AreEqual(1, _threat.TotalHordes);
            Until(() => _threat.Peak != null, 6 * 1440, "Pico anunciado.");
            ActivityPeak peak = _threat.Peak;
            Watch(() => _threat.Peak == null, (int)(peak.EndAt - _threat.Now) + 3, "Pico");
            TestContext.WriteLine("minutos con cuenta atrás " + countdown + " · minutos sin ella que conservan los textos " + kept);
            Assert.Greater(countdown, 60, "La horda y el pico anunciados cuentan hacia atrás minuto a minuto.");
            Assert.Greater(kept, 60, "Sin cuenta atrás, la inteligencia conserva sus textos.");
        }

        [Test]
        public void FrontTabShowsTheIntelligencePanel()
        {
            var model = new PerimeterModel();
            Link();
            model.Refresh(_game);
            ThreatPanel p = model.Threat;
            Assert.IsTrue(p.Visible);
            StringAssert.StartsWith("FASE 1 DE 5 · AMENAZA DISPERSA · CONTACTOS ×1.00", p.StageText);
            StringAssert.StartsWith("COMPOSICIÓN: CAMINANTES 85 %", p.MixText);
            StringAssert.StartsWith("SIGUIENTE FASE: GRUPOS EN APROXIMACIÓN A PARTIR DEL DÍA 3", p.NextStageText);
            Assert.AreEqual("SIN HORDAS NOCTURNAS EN ESTA FASE", p.HordeText);
            StringAssert.StartsWith("PREAVISO DE LA SECCIÓN: PICOS 1 H · HORDAS 2 H", p.WarningText);
            StringAssert.StartsWith("PLAN DE ALERTA SUSPENDIDO", p.PlanText);
            StringAssert.StartsWith("ABATIDOS POR CLASE: CAMINANTES ", p.KillsText);
            Assert.IsTrue(p.CanSetPlan);
            Assert.IsTrue(model.Approaches.All(a => a.ValuesText.Contains(" · CONTRA ACORAZADOS ")));
            Assert.IsNotNull(ThreatPanel.SetPlan(_game, AlertPlan.Reinforced));
            Minutes(1);
            model.Refresh(_game);
            Assert.AreEqual(AlertPlan.Reinforced, p.Plan);
            Assert.IsNull(ThreatPanel.SetPlan(_game, AlertPlan.Reinforced), "Sin orden si no cambia.");

            ToHordeEve();
            Minutes(61);
            Horde h = _threat.Horde;
            Until(() => h.Warned, 8 * 60, "Preaviso de horda.");
            model.Refresh(_game);
            Assert.IsTrue(p.HordeAlert);
            Assert.IsTrue(model.Alert);
            StringAssert.StartsWith("HORDA ANUNCIADA SOBRE " + h.Sector.Callsign, p.HordeText);
            PerimeterSectorRow row = model.Sectors.First(r => r.Callsign == h.Sector.Callsign);
            Assert.IsTrue(row.UnderHorde);
            StringAssert.StartsWith("HORDA ANUNCIADA: CONTACTO A LAS " + ThreatState.Clock(h.StartAt), row.IntelText);
            StringAssert.Contains("ELEVADO POR EL PLAN DE ALERTA", row.IntelText);
            Assert.IsTrue(p.Reports.Any(r => r.Warning && r.Text.Contains("HORDA EN APROXIMACIÓN")));
            Until(() => _threat.Horde == null, 8 * 60, "Horda rechazada.");
            model.Refresh(_game);
            Assert.AreEqual(1, p.Hordes.Count);
            StringAssert.Contains("HORDA RECHAZADA TRAS", p.Hordes[0].Text);
            StringAssert.Contains("1 HORDA RECHAZADA", p.TotalsText);
            Assert.IsFalse(model.Sectors.First(r => r.Callsign == h.Sector.Callsign).UnderHorde);
        }
    }
}
