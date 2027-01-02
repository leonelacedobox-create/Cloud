using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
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

        /// <summary>
        /// 0.0.96: los contactos de las oleadas de la primera horda dicen palabra por palabra lo que decía su concatenación:
        /// el número de oleada, a corta distancia y a distancia, masas y grupos, con bajas y sin ellas.
        /// </summary>
        [Test]
        public void TheHordesWavesSayWordForWordWhatTheirConcatenationSaid()
        {
            var sink = new ListLogSink();
            _game.Log.AddSink(sink);
            Link();
            ToHordeEve();
            Minutes(61);
            Horde h = _threat.Horde;
            Until(() => h.Started, (int)(h.StartAt - _threat.Now) + 2, "Primera oleada.");
            Until(() => _threat.Horde == null, 6 * 60, "La horda se rechaza.");
            CollectionAssert.AreEqual(new[]
            {
                "Routine · CE: HORDA, OLEADA 1. CONTACTO A CORTA DISTANCIA EN ESCOMBRERA SUR. MASA DE 25 INFECTADOS ABATIDO. DAÑOS: PARAPETO DE LA ESCOMBRERA 37 %.",
                "Routine · CE: HORDA, OLEADA 1. CONTACTO A CORTA DISTANCIA EN PUERTA DE LA ESCLUSA. GRUPO DE 5 CAMINANTES ABATIDO. DAÑOS: BÚNKER DE LA ESCLUSA 87 %.",
                "Routine · CE: HORDA, OLEADA 2. CONTACTO A CORTA DISTANCIA EN TRAMO NORTE DESCUBIERTO. MASA DE 15 INFECTADOS ABATIDO. DAÑOS: ALAMBRADA DEL TRAMO NORTE "
                    + "57 %. BAJAS: CBO. 1.º CALVO HERNÁNDEZ, S. (JEFE DE EQUIPO DE FUS-4/CE) HERIDO.",
                "Routine · CE: HORDA, OLEADA 2. CONTACTO EN PUERTA DE LA ESCLUSA. MASA DE 17 INFECTADOS ABATIDO. DAÑOS: BÚNKER DE LA ESCLUSA 86 %.",
                "Routine · CE: HORDA, OLEADA 2. CONTACTO A CORTA DISTANCIA EN PUERTA DE LA ESCLUSA. GRUPO DE 6 CAMINANTES ABATIDO. DAÑOS: BÚNKER DE LA ESCLUSA 84 %.",
                "Routine · CE: HORDA, OLEADA 3. CONTACTO A CORTA DISTANCIA EN LIENZO DEL MURO DE CONTENCIÓN. MASA DE 19 CAMINANTES ABATIDO. DAÑOS: MURO DE CONTENCIÓN "
                    + "89 %, TRINCHERA DEL CAMINO DE RONDA 85 %, TORRES DEL MURO 97 %, PROYECTORES DEL MURO 97 %.",
                "Routine · CE: HORDA, OLEADA 3. CONTACTO EN LIENZO DEL MURO DE CONTENCIÓN. MASA DE 26 INFECTADOS ABATIDO. DAÑOS: MURO DE CONTENCIÓN 88 %, TRINCHERA "
                    + "DEL CAMINO DE RONDA 84 %.",
            }, sink.Entries.Where(e => e.Origin == PerimeterState.Callsign && e.Message.Contains("HORDA, OLEADA")).Select(e => e.Precedence + " · " + e.Message).ToArray());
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
        /// 0.0.96: la inteligencia tiene su propia puerta dentro del frente. Sin revisión propia, firma lo que muestra, y el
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

        // ---------------------------------------------------------------- Textos compuestos (0.0.96)

        private static T Swap<T>(object o, string property, T value)
        {
            PropertyInfo pi = o.GetType().GetProperty(property);
            Assert.IsNotNull(pi, property);
            T old = (T)pi.GetValue(o);
            pi.SetValue(o, value);
            return old;
        }

        private void Report(string text, bool warning)
        {
            MethodInfo m = typeof(ThreatState).GetMethod("Report", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(m);
            m.Invoke(_threat, new object[] { _threat.Now, text, warning });
        }

        [Test]
        public void TheIntelligencePanelComposesWhatItShowedAndKeepsTheStringsThatSayTheSame()
        {
            var seen = new HashSet<string>();
            var check = new ThreatPanelCheck(seen);
            ThreatPanel p = check.Panel;
            void Look(string where) => check.Check(_game, where);

            Look("sin enlace");
            Link();
            Look("fase 1, día 1");
            Minutes(1440);
            Look("fase 1, día 2");
            Assert.IsNotNull(ThreatPanel.SetPlan(_game, AlertPlan.Reinforced));
            Minutes(1);
            Look("plan reforzado");
            Threat(2);
            Minutes(1);
            Look("amenaza doble");
            Threat(1);
            Threat(1 / _threat.ThreatFactor);
            Look("amenaza general justa");
            Threat(1);
            _game.Context.Modifiers.SetSource("test.warning", new[] { new StatModifier(StatKeys.ThreatWarning, ModifierKind.Add, 0.5) });
            Minutes(1);
            Look("media hora más de preaviso");
            _game.Context.Modifiers.SetSource("test.warning", new[] { new StatModifier(StatKeys.ThreatWarning, ModifierKind.Add, 0.02) });
            Minutes(1);
            Look("un minuto más de preaviso");
            Assert.AreEqual("PREAVISO DE LA SECCIÓN: PICOS 1.0 H · HORDAS 2.0 H (+0.0 H DE PUESTOS DE ESCUCHA AVANZADOS)", p.WarningText);
            _game.Context.Modifiers.SetSource("test.warning", new StatModifier[0]);
            Minutes(1);
            Look("sin preaviso de más");

            // La primera noche de horda: anunciada, pequeña, de una oleada, en curso, con bajas e infiltraciones, y rechazada.
            Until(() => _threat.NextHordeDay >= 0, 4 * 1440, "La fase de grupos trae hordas.");
            Look("fase de grupos");
            int nextHorde = Swap(_threat, "NextHordeDay", _threat.Day + 3);
            Look("horda dentro de tres días");
            Swap(_threat, "NextHordeDay", nextHorde);
            ToHordeEve();
            Look("víspera de horda");
            Until(() => _threat.Horde != null && _threat.Horde.Warned, 10 * 60, "Preaviso de horda.");
            Horde h = _threat.Horde;
            Look("horda anunciada");
            Minutes(30);
            Look("horda anunciada, media hora después");
            int total = Swap(h, "Total", 12);
            Look("horda pequeña");
            Swap(h, "Total", total);
            int waves = Swap(h, "Waves", 1);
            Look("horda de una oleada");
            Swap(h, "Waves", waves);
            Until(() => h.Started, 8 * 60, "La horda ataca.");
            Look("horda en curso");
            Minutes(20);
            Look("horda en curso, veinte minutos después");
            int casualties = Swap(h, "Casualties", 3), dead = Swap(h, "Dead", 1), breaches = Swap(h, "Breaches", 1);
            Look("horda con un muerto y una infiltración");
            Swap(h, "Dead", 0);
            Look("horda con heridos y sin muertos");
            Swap(h, "Dead", 2);
            Swap(h, "Breaches", 2);
            Look("horda con muertos e infiltraciones");
            Swap(h, "Casualties", casualties);
            Swap(h, "Dead", dead);
            Swap(h, "Breaches", breaches);
            Look("horda como estaba");
            Until(() => _threat.Horde == null, 8 * 60, "Horda rechazada.");
            Look("horda rechazada");

            // Un registro archivado no cambia: la firma no lo mira, y el retoque se muestra recomponiendo sin ella.
            HordeRecord last = _threat.Hordes[0];
            int lastDead = Swap(last, "Dead", 1);
            check.Reset();
            Look("horda archivada con un muerto");
            Swap(last, "Dead", lastDead);
            int lastBreaches = Swap(last, "Breaches", 2);
            check.Reset();
            Look("horda archivada con infiltraciones");
            Swap(last, "Breaches", lastBreaches);

            // Otra horda archivada entra arriba: la que baja de fila conserva su cadena.
            var hordesBefore = p.Hordes.Select(x => x.Text).ToList();
            var another = new HordeRecord();
            Swap(another, "When", "D+9 0100");
            Swap(another, "Text", "HORDA DE PRUEBA RECHAZADA");
            typeof(ThreatState).GetMethod("Archive", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_threat, new object[] { another });
            Look("una horda más archivada");
            Assert.AreEqual(hordesBefore.Count + 1, p.Hordes.Count);
            for (int i = 0; i < hordesBefore.Count; i++) Assert.AreSame(hordesBefore[i], p.Hordes[i + 1].Text, "La horda que baja de fila conserva su cadena: " + i);
            Assert.IsNotNull(ThreatPanel.SetPlan(_game, AlertPlan.Off));
            Minutes(1);
            Look("plan suspendido");
            Assert.IsNotNull(ThreatPanel.SetPlan(_game, AlertPlan.Reinforced));
            Minutes(1);

            // Un pico: anunciado, en curso, con un solo contacto, y terminado.
            Until(() => _threat.Peak != null, 6 * 1440, "Pico anunciado.");
            ActivityPeak peak = _threat.Peak;
            Look("pico anunciado");
            Until(() => peak.Started, 3 * 60, "El pico empieza.");
            Look("pico en curso");
            int contacts = Swap(peak, "Contacts", 1);
            Look("pico con un contacto");
            Swap(peak, "Contacts", contacts);
            List<int> raised = (List<int>)typeof(ThreatState).GetField("_raised", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_threat);
            int extra = _perimeter.Sectors.First(x => !_threat.RaisedOn(x)).Index;
            raised.Add(extra);
            if (!raised.Skip(1).Any()) raised.Add(_perimeter.Sectors.First(x => !_threat.RaisedOn(x)).Index);
            Look("varios sectores elevados");
            raised.Remove(extra);
            Look("pico como estaba");
            Until(() => _threat.Peak == null, (int)(peak.EndAt - _threat.Now) + 3, "El pico termina.");
            Look("pico terminado");

            // Más partes de los que caben: los que bajan de fila conservan su cadena.
            var before = p.Reports.Select(r => r.Text).ToList();
            Report("PARTE DE PRUEBA", true);
            Look("un parte más");
            for (int i = 0; i + 1 < p.Reports.Count && i < before.Count; i++) Assert.AreSame(before[i], p.Reports[i + 1].Text, "El parte que baja de fila conserva su cadena: " + i);
            for (int i = 0; i < ThreatState.MaxReports; i++) Report("PARTE DE PRUEBA " + i, i % 2 == 0);
            Look("diez partes más");

            // Como tras cargar una partida con menos partes y menos hordas: las filas que sobran se quitan.
            var reports = (List<IntelReport>)typeof(ThreatState).GetField("_reports", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_threat);
            var hordes = (List<HordeRecord>)typeof(ThreatState).GetField("_hordes", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_threat);
            var keptReports = reports.ToList();
            var keptHordes = hordes.ToList();
            Assert.Greater(reports.Count, 3);
            Assert.Greater(hordes.Count, 0);
            reports.RemoveRange(3, reports.Count - 3);
            hordes.Clear();
            Look("menos partes y ninguna horda");
            Assert.AreEqual(3, p.Reports.Count);
            Assert.AreEqual(0, p.Hordes.Count);
            reports.Clear();
            reports.AddRange(keptReports);
            hordes.AddRange(keptHordes);
            Look("partes y hordas otra vez");

            // Los totales en singular y en plural, y fases que la partida no alcanza aquí.
            foreach (string t in new[] { "TotalPeaks", "TotalHordes", "TotalWaves", "TotalHordeBreaches", "TotalRaised" })
            {
                int was = Swap(_threat, t, 1);
                Look(t + " en uno");
                Swap(_threat, t, 2);
                Look(t + " en dos");
                Swap(_threat, t, was);
            }

            ThreatStageDefinition stage = _threat.Stage;
            Swap(_threat, "Stage", _catalog.ThreatStages[_catalog.ThreatStages.Count - 1]);
            Look("fase final");
            int planned = Swap(_threat, "NextHordeDay", -1);
            Look("fase final sin noche de horda programada");
            StringAssert.StartsWith("SIN HORDAS NOCTURNAS", p.HordeText);
            Swap(_threat, "NextHordeDay", planned);
            Swap(_threat, "Stage", _catalog.ThreatStages[0]);
            Look("fase dispersa en otro día");
            Swap(_threat, "Stage", (ThreatStageDefinition)null);
            Look("sin valoración");
            Swap(_threat, "Stage", stage);
            Look("fase como estaba");

            // Una fase sin picos: el catálogo no trae ninguna (la firma mira la fase, no su frecuencia).
            Assert.IsNull(_threat.Peak);
            double every = Swap(stage, "PeakEvery", 0.0);
            try
            {
                check.Reset();
                Look("fase sin picos");
                Assert.AreEqual("SIN PICOS DE ACTIVIDAD EN ESTA FASE", p.PeakText);
            }
            finally
            {
                Swap(stage, "PeakEvery", every);
            }

            check.Reset();
            Look("fase con picos otra vez");

            string[] required =
            {
                "oculto", "sin valoración", "fase final", "fase mañana", "fase dentro de", "amenaza general", "sin amenaza general", "pico en curso", "pico anunciado",
                "frecuencia de picos", "sin picos", "un contacto", "varios contactos", "horda en curso", "horda anunciada", "con bajas", "sin bajas", "un muerto", "varios muertos",
                "una infiltración", "varias infiltraciones", "sin infiltraciones", "pocos", "unos", "una oleada", "varias oleadas", "horda esta noche", "horda mañana",
                "horda dentro de", "sin hordas", "con puestos de escucha", "sin puestos de escucha", "horas con decimal", "plan suspendido", "plan en vigor", "un sector elevado",
                "varios sectores elevados", "sin elevados", "una elevación", "varias elevaciones", "un pico", "varios picos", "una horda", "varias hordas", "una oleada en total",
                "varias oleadas en total", "una infiltración en horda", "varias infiltraciones en horda", "partes", "hordas archivadas", "parte de aviso", "horda costosa",
            };
            foreach (string r in required) Assert.IsTrue(seen.Contains(r), "Sin pasar por «" + r + "»: " + string.Join(", ", seen.OrderBy(x => x)));
            string counts = " (" + check.Checks + " comprobaciones, " + check.Kept + " conservadas, " + check.Changed + " cambiadas, " + check.Held + " iguales)";
            Assert.Greater(check.Checks, 40, counts);
            Assert.Greater(check.Kept, 450, "Lo que dice lo mismo conserva su cadena" + counts);
            Assert.Greater(check.Held, 600, counts);
        }

        [Test]
        public void TheIntelligencePanelRecomposesWithoutAllocatingWhenWhatItSaysHoldsStill()
        {
            var check = new ThreatPanelCheck(new HashSet<string>());
            ThreatPanel p = check.Panel;
            void Hold(string where)
            {
                check.Refresh(_game);
                Dictionary<string, string> before = PanelTexts.Of(p);
                long bytes = 0;
                for (int i = 0; i < 200; i++)
                {
                    long start = GC.GetAllocatedBytesForCurrentThread();
                    check.Reset();
                    check.Refresh(_game);
                    bytes += GC.GetAllocatedBytesForCurrentThread() - start;
                }

                Dictionary<string, string> now = PanelTexts.Of(p);
                Assert.AreEqual(before.Count, now.Count, where);
                foreach (KeyValuePair<string, string> kv in before) Assert.AreSame(kv.Value, now[kv.Key], where + " " + kv.Key);
                Assert.Less(bytes, 64, where + ": sin reservas al recomponer lo que dice lo mismo: " + bytes + " B en 200 recomposiciones.");
            }

            Link();
            Hold("fase 1");
            Assert.IsNotNull(ThreatPanel.SetPlan(_game, AlertPlan.Reinforced));
            Minutes(1);
            Hold("plan reforzado");
            ToHordeEve();
            Hold("víspera de horda");
            Until(() => _threat.Horde != null && _threat.Horde.Warned, 10 * 60, "Preaviso de horda.");
            Hold("horda anunciada");
            Until(() => _threat.Horde.Started, 8 * 60, "La horda ataca.");
            Minutes(10);
            Hold("horda en curso");
            Until(() => _threat.Horde == null, 8 * 60, "Horda rechazada.");
            Until(() => _threat.Peak != null, 6 * 1440, "Pico anunciado.");
            Hold("pico anunciado");
            Until(() => _threat.Peak.Started, 3 * 60, "El pico empieza.");
            Hold("pico en curso");
        }

        [Test]
        public void TheComposedMixAndEstimateSayWhatTheStringsSaid()
        {
            var t = new Core.Text.TextComposer(4);
            foreach (ThreatStageDefinition stage in _catalog.ThreatStages)
            {
                Assert.AreEqual(ThreatState.MixText(stage), ThreatState.AddMixText(t.Begin(), stage).ToString(), stage.Id);
                Assert.AreEqual("MEZCLA " + ThreatState.MixText(stage), ThreatState.AddMixText(t.Begin().Add("MEZCLA "), stage).ToString(), stage.Id);
            }

            Assert.AreEqual(string.Empty, ThreatState.AddMixText(t.Begin(), null).ToString());
            Assert.AreEqual("X", ThreatState.AddMixText(t.Begin().Add('X'), null).ToString());
            foreach (int v in new[] { int.MinValue, -25, -1, 0, 1, 9, 19, 20, 24, 25, 26, 34, 35, 99, 104, 105, 1000, 123456, int.MaxValue - 5, int.MaxValue })
            {
                Assert.AreEqual(ThreatSystem.Estimate(v), ThreatSystem.AddEstimate(t.Begin(), v).ToString(), v.ToString(CultureInfo.InvariantCulture));
                Assert.AreEqual("HORDA " + ThreatSystem.Estimate(v), ThreatSystem.AddEstimate(t.Begin().Add("HORDA "), v).ToString(), v.ToString(CultureInfo.InvariantCulture));
            }

            Assert.Throws<ArgumentNullException>(() => ThreatState.AddMixText(null, _catalog.ThreatStages[0]));
            Assert.Throws<ArgumentNullException>(() => ThreatSystem.AddEstimate(null, 1));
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

    /// <summary>
    /// El panel de inteligencia frente a uno recién creado y a la concatenación de siempre (0.0.96): cada texto dice lo mismo,
    /// lo que no cambia es la misma cadena y, recompuesto sin que pase nada, devuelve las mismas.
    /// </summary>
    internal sealed class ThreatPanelCheck
    {
        private static readonly MethodInfo RefreshMethod = typeof(ThreatPanel).GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic);
        private Dictionary<string, string> _last;
        public int Checks;
        public int Kept;
        public int Changed;
        public int Held;
        public readonly HashSet<string> Seen;
        public readonly ThreatPanel Panel = new ThreatPanel();
        public readonly Action<GameManager> Refresh;

        /// <summary>Olvida la firma del panel: el siguiente refresco recompone.</summary>
        public readonly Action Reset;

        public ThreatPanelCheck(HashSet<string> seen)
        {
            Seen = seen;
            Refresh = RefreshOf(Panel);
            object gate = typeof(ThreatPanel).GetField("_gate", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(Panel);
            Reset = (Action)Delegate.CreateDelegate(typeof(Action), gate, gate.GetType().GetMethod("Reset"));
        }

        public static Action<GameManager> RefreshOf(ThreatPanel panel)
        {
            Assert.IsNotNull(RefreshMethod);
            return (Action<GameManager>)Delegate.CreateDelegate(typeof(Action<GameManager>), panel, RefreshMethod);
        }

        public void Check(GameManager game, string where)
        {
            ThreatPanel p = Panel;
            Refresh(game);
            Dictionary<string, string> now = PanelTexts.Of(p);
            var fresh = new ThreatPanel();
            RefreshOf(fresh)(game);
            PanelTexts.AreEqual(PanelTexts.Of(fresh), now, where + " (recién creado) ");
            Assert.AreEqual(fresh.Visible, p.Visible, where);
            Assert.AreEqual(fresh.Alert, p.Alert, where);
            Assert.AreEqual(fresh.HordeAlert, p.HordeAlert, where);
            Assert.AreEqual(fresh.Plan, p.Plan, where);
            Assert.AreEqual(fresh.CanSetPlan, p.CanSetPlan, where);
            AsBefore(game, where);
            PanelTexts.Kept(_last, now, where + " ", ref Kept, ref Changed);
            _last = now;
            Checks++;

            // Recompuesto sin que pase nada, devuelve las mismas cadenas.
            Reset();
            Refresh(game);
            foreach (KeyValuePair<string, string> kv in PanelTexts.Of(p))
            {
                Assert.AreSame(now[kv.Key], kv.Value, where + " (otra vez) " + kv.Key);
                Held++;
            }
        }

        // ---------------------------------------------------------------- Los textos de antes (0.0.44–0.0.90), tal cual

        private static string Hours(double h) => (Math.Abs(h - Math.Round(h)) < 1e-9 ? Math.Round(h).ToString("0", CultureInfo.InvariantCulture) : h.ToString("0.0", CultureInfo.InvariantCulture)) + " H";

        private void AsBefore(GameManager game, string where)
        {
            ThreatPanel p = Panel;
            ThreatState state;
            if (game == null || !game.Context.Services.TryGet(out state) || !state.Active)
            {
                Assert.IsFalse(p.Visible, where);
                Assert.AreEqual(0, p.Reports.Count + p.Hordes.Count, where);
                Seen.Add("oculto");
                return;
            }

            Assert.IsTrue(p.Visible, where);
            int day = state.Day;
            ThreatStageDefinition stage = state.Stage;
            var stages = state.Catalog.ThreatStages;
            string stageText, mixText, nextText;
            if (stage == null)
            {
                stageText = "SIN VALORACIÓN DE LA AMENAZA";
                mixText = string.Empty;
                nextText = string.Empty;
                Seen.Add("sin valoración");
            }
            else
            {
                double threat = state.ThreatFactor;
                stageText = "FASE " + (stage.Index + 1) + " DE " + stages.Count + " · " + stage.Name + " · CONTACTOS ×" + stage.Contacts.ToString("0.00", CultureInfo.InvariantCulture)
                    + (Math.Abs(threat - 1) > 1e-9 ? " · AMENAZA GENERAL ×" + threat.ToString("0.00", CultureInfo.InvariantCulture) : string.Empty) + " · DÍA " + (day + 1) + " DE CAMPAÑA";
                Seen.Add(Math.Abs(threat - 1) > 1e-9 ? "amenaza general" : "sin amenaza general");
                mixText = "COMPOSICIÓN: " + ThreatState.MixText(stage);
                ThreatStageDefinition next = stage.Index + 1 < stages.Count ? stages[stage.Index + 1] : null;
                if (next == null)
                {
                    nextText = "FASE FINAL DE LA AMENAZA";
                    Seen.Add("fase final");
                }
                else
                {
                    int left = next.FromDay - day;
                    nextText = "SIGUIENTE FASE: " + next.Name + " A PARTIR DEL DÍA " + (next.FromDay + 1) + (left <= 1 ? " (MAÑANA)" : " (DENTRO DE " + left + " DÍAS)");
                    Seen.Add(left <= 1 ? "fase mañana" : "fase dentro de");
                }
            }

            Assert.AreEqual(stageText, p.StageText, where + " · fase");
            Assert.AreEqual(mixText, p.MixText, where + " · composición");
            Assert.AreEqual(nextText, p.NextStageText, where + " · siguiente fase");

            long now = state.Now;
            ActivityPeak peak = state.Peak;
            string peakText;
            if (peak != null)
            {
                string at = peak.Sector.Callsign + " (" + peak.Sector.Sector.Name + ")";
                peakText = peak.Started
                    ? "PICO DE ACTIVIDAD EN CURSO EN " + at + " HASTA LAS " + ThreatState.Clock(peak.EndAt) + " · CONTACTOS ×" + peak.Factor.ToString("0.0", CultureInfo.InvariantCulture)
                      + " · " + peak.Contacts + (peak.Contacts == 1 ? " CONTACTO, " : " CONTACTOS, ") + peak.Infected + " INFECTADOS ABATIDOS"
                    : "PICO DE ACTIVIDAD ANUNCIADO EN " + at + " A LAS " + ThreatState.Clock(peak.StartAt) + " (DENTRO DE " + PerimeterModel.Ago(peak.StartAt - now) + ")";
                Seen.Add(peak.Started ? "pico en curso" : "pico anunciado");
                if (peak.Started) Seen.Add(peak.Contacts == 1 ? "un contacto" : "varios contactos");
            }
            else if (stage != null && stage.PeakEvery > 0)
            {
                peakText = "SIN PICO ANUNCIADO · FRECUENCIA ESTIMADA: UNO CADA " + stage.PeakEvery.ToString("0.#", CultureInfo.InvariantCulture) + " DÍAS, DE "
                    + stage.PeakHours.ToString("0.#", CultureInfo.InvariantCulture) + " H, CON CONTACTOS ×" + stage.PeakFactor.ToString("0.0", CultureInfo.InvariantCulture);
                Seen.Add("frecuencia de picos");
            }
            else
            {
                peakText = "SIN PICOS DE ACTIVIDAD EN ESTA FASE";
                Seen.Add("sin picos");
            }

            Assert.AreEqual(peakText, p.PeakText, where + " · pico");
            Horde h = state.Horde;
            string hordeText;
            if (h != null && h.Warned)
            {
                string at = h.Sector.Callsign + " (" + h.Sector.Sector.Name + ")";
                hordeText = h.Started
                    ? "HORDA SOBRE " + at + " · OLEADA " + h.Wave + " DE " + h.Waves + " · " + h.Killed + " INFECTADOS ABATIDOS · " + h.Remaining + " POR LLEGAR"
                      + (h.Casualties > 0 ? " · BAJAS " + h.Casualties + " (" + h.Dead + (h.Dead == 1 ? " MUERTO)" : " MUERTOS)") : string.Empty)
                      + (h.Breaches > 0 ? " · " + h.Breaches + (h.Breaches == 1 ? " INFILTRACIÓN" : " INFILTRACIONES") : string.Empty)
                    : "HORDA ANUNCIADA SOBRE " + at + " · " + ThreatSystem.Estimate(h.Total) + " INFECTADOS EN " + h.Waves + (h.Waves == 1 ? " OLEADA" : " OLEADAS")
                      + " · PRIMER CONTACTO A LAS " + ThreatState.Clock(h.StartAt) + " (DENTRO DE " + PerimeterModel.Ago(h.StartAt - now) + ")";
                Seen.Add(h.Started ? "horda en curso" : "horda anunciada");
                if (h.Started)
                {
                    Seen.Add(h.Casualties > 0 ? "con bajas" : "sin bajas");
                    if (h.Casualties > 0) Seen.Add(h.Dead == 1 ? "un muerto" : "varios muertos");
                    Seen.Add(h.Breaches == 0 ? "sin infiltraciones" : h.Breaches == 1 ? "una infiltración" : "varias infiltraciones");
                }
                else
                {
                    Seen.Add(h.Total < 20 ? "pocos" : "unos");
                    Seen.Add(h.Waves == 1 ? "una oleada" : "varias oleadas");
                }
            }
            else if (stage != null && stage.HordeEvery > 0 && state.NextHordeDay >= 0)
            {
                int left = state.NextHordeDay - day;
                hordeText = "SIN HORDA ANUNCIADA · PRÓXIMA NOCHE DE HORDA ESTIMADA: " + (left <= 0 ? "ESTA NOCHE" : left == 1 ? "MAÑANA" : "DENTRO DE " + left + " DÍAS")
                    + " · DECISIÓN DEL ENEMIGO HACIA LAS 1800, CONTACTO ENTRE LAS 2200 Y LA 0100";
                Seen.Add(left <= 0 ? "horda esta noche" : left == 1 ? "horda mañana" : "horda dentro de");
            }
            else
            {
                hordeText = "SIN HORDAS NOCTURNAS EN ESTA FASE";
                Seen.Add("sin hordas");
            }

            Assert.AreEqual(hordeText, p.HordeText, where + " · horda");
            double extra = state.ExtraWarning;
            Assert.AreEqual("PREAVISO DE LA SECCIÓN: PICOS " + Hours(state.PeakWarning) + " · HORDAS " + Hours(state.HordeWarning)
                + (extra > 0 ? " (+" + Hours(extra) + " DE PUESTOS DE ESCUCHA AVANZADOS)" : " · SIN PUESTOS DE ESCUCHA AVANZADOS"), p.WarningText, where + " · preaviso");
            Seen.Add(extra > 0 ? "con puestos de escucha" : "sin puestos de escucha");
            if (Math.Abs(extra - Math.Round(extra)) >= 1e-9) Seen.Add("horas con decimal");
            Assert.AreEqual(state.Plan, p.Plan, where);
            int raised = 0;
            for (int i = 0; i < state.Perimeter.Sectors.Count; i++) if (state.RaisedOn(state.Perimeter.Sectors[i])) raised++;
            Assert.AreEqual(state.Plan == AlertPlan.Off
                ? "PLAN DE ALERTA SUSPENDIDO: LA POSTURA DE LOS SECTORES NO CAMBIA ANTE LOS PREAVISOS"
                : "PLAN DE ALERTA EN VIGOR: " + ThreatState.Label(state.Plan) + " ANTE CADA PREAVISO" + (raised > 0 ? " · " + raised + (raised == 1 ? " SECTOR ELEVADO" : " SECTORES ELEVADOS") + " EN ESTE MOMENTO" : string.Empty)
                  + " · " + state.TotalRaised + (state.TotalRaised == 1 ? " ELEVACIÓN" : " ELEVACIONES") + " DESDE EL ENLACE", p.PlanText, where + " · plan");
            Seen.Add(state.Plan == AlertPlan.Off ? "plan suspendido" : "plan en vigor");
            if (state.Plan != AlertPlan.Off)
            {
                Seen.Add(raised == 0 ? "sin elevados" : raised == 1 ? "un sector elevado" : "varios sectores elevados");
                Seen.Add(state.TotalRaised == 1 ? "una elevación" : "varias elevaciones");
            }

            Assert.AreEqual("DESDE EL ENLACE: " + state.TotalPeaks + (state.TotalPeaks == 1 ? " PICO" : " PICOS") + " · " + state.TotalHordes
                + (state.TotalHordes == 1 ? " HORDA RECHAZADA" : " HORDAS RECHAZADAS") + " (" + state.TotalWaves + (state.TotalWaves == 1 ? " OLEADA" : " OLEADAS") + ") · "
                + state.TotalHordeInfected + " INFECTADOS EN HORDAS · " + state.TotalHordeBreaches + (state.TotalHordeBreaches == 1 ? " INFILTRACIÓN" : " INFILTRACIONES") + " EN HORDA", p.TotalsText, where + " · totales");
            Seen.Add(state.TotalPeaks == 1 ? "un pico" : "varios picos");
            Seen.Add(state.TotalHordes == 1 ? "una horda" : "varias hordas");
            Seen.Add(state.TotalWaves == 1 ? "una oleada en total" : "varias oleadas en total");
            Seen.Add(state.TotalHordeBreaches == 1 ? "una infiltración en horda" : "varias infiltraciones en horda");
            var sb = new StringBuilder("ABATIDOS POR CLASE: ");
            for (int i = 0; i < state.Catalog.Infected.Count; i++)
            {
                InfectedDefinition k = state.Catalog.Infected[i];
                if (i > 0) sb.Append(" · ");
                sb.Append(k.Name).Append(' ').Append(state.KilledOf(k));
            }

            Assert.AreEqual(sb.ToString(), p.KillsText, where + " · abatidos");
            Assert.AreEqual(state.Reports.Count, p.Reports.Count, where + " · partes");
            for (int i = 0; i < state.Reports.Count; i++)
            {
                IntelReport r = state.Reports[i];
                Assert.AreEqual(r.When + " · " + r.Text, p.Reports[i].Text, where + " · parte " + i);
                Assert.AreEqual(r.Warning, p.Reports[i].Warning, where);
                Assert.IsFalse(p.Reports[i].Costly, where);
                Seen.Add("partes");
                if (r.Warning) Seen.Add("parte de aviso");
            }

            Assert.AreEqual(state.Hordes.Count, p.Hordes.Count, where + " · hordas");
            for (int i = 0; i < state.Hordes.Count; i++)
            {
                HordeRecord r = state.Hordes[i];
                Assert.AreEqual(r.When + " · " + r.Text, p.Hordes[i].Text, where + " · horda " + i);
                Assert.IsFalse(p.Hordes[i].Warning, where);
                Assert.AreEqual(r.Dead > 0 || r.Breaches > 0, p.Hordes[i].Costly, where);
                Seen.Add("hordas archivadas");
                if (r.Dead > 0 || r.Breaches > 0) Seen.Add("horda costosa");
            }
        }
    }
}
