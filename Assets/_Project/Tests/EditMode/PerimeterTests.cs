using System;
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
using Retaguardia.Core.Persistence;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.41: estructura del perímetro, posiciones de fortificación, obras, postura y contactos en los accesos.</summary>
    public sealed class PerimeterTests
    {
        private const string Hc = "sec.central_hospital";
        private const string ParkTrench = "pos.hc.trench";
        private const string ParkLight = "pos.hc.light";

        private GameManager _game;
        private PerimeterState _perimeter;
        private EconomyState _eco;
        private GameCatalog _catalog;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _perimeter = _game.Context.Services.Get<PerimeterState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private void Grant(string unlock) => _game.Context.Services.Get<UnlockState>().GrantSilently(unlock);

        /// <summary>Centro de rutas y enlace con los sectores.</summary>
        private void Link()
        {
            // Frente aislado: sin sostenimiento de los puestos, el Alto Mando repone la munición de las escuadras (0.0.45).
            TestGames.NoUpkeep(_game);
            Grant(RouteNetworkState.Unlock);
            Grant(PerimeterState.Unlock);
            Until(() => _perimeter.Active, 3, "Enlace con las guarniciones.");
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

        private FrontSector HcSector => _perimeter.Find(Hc);

        private LogEntry Latest(string text) => _game.Log.FindLatestContaining(text);

        private void Threat(double factor) => _game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, factor) });

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void CatalogDescribesSixSectorsInARingWithTheirApproachesAndPositions()
        {
            Assert.AreEqual(6, _catalog.Perimeters.Count);
            Assert.AreEqual(44, _catalog.FieldPositions);
            StringAssert.EndsWith("44 POSICIONES DEL PERÍMETRO, 5 ESCUADRAS TIPO, 6 EMPLEOS, 4 CLASES DE INFECTADOS, 5 FASES DE LA AMENAZA", _catalog.Summary());
            foreach (SectorDefinition sector in _catalog.Sectors)
            {
                PerimeterDefinition p = _catalog.PerimeterOf(sector);
                Assert.IsNotNull(p, sector.Id);
                Assert.AreSame(sector, _catalog.PerimeterOf(p.Right).Left, "Anillo consistente: " + sector.Id);
                Assert.AreNotSame(p.Left, p.Right);
                Assert.GreaterOrEqual(p.Approaches.Count, 2);
                Assert.AreEqual(1.0, p.Approaches.Sum(a => a.Exposure), 1e-3, "Exposición de " + sector.Id);
                Assert.IsTrue(p.Positions.Any(x => x.Built && x.Role == FieldPositionRole.Fire), "Posición de tiro construida en " + sector.Id);
                foreach (ApproachDefinition a in p.Approaches) Assert.IsTrue(p.Positions.Any(x => x.Approach == a), a.Id);
                foreach (FieldPositionDefinition x in p.Positions)
                {
                    if (x.Built) Assert.IsTrue(x.Cost.IsEmpty && x.BuildHours == 0, x.Id);
                    else Assert.IsTrue(!x.Cost.IsEmpty && x.BuildHours > 0, x.Id);
                }
            }

            Assert.AreEqual(FieldPositionRole.Obstacle, FieldPositionDefinition.RoleOf(FieldPositionKind.Wire));
            Assert.AreEqual(FieldPositionRole.Watch, FieldPositionDefinition.RoleOf(FieldPositionKind.Searchlight));
            Assert.AreEqual(FieldPositionRole.Fire, FieldPositionDefinition.RoleOf(FieldPositionKind.Bunker));
            Assert.IsTrue(_catalog.Unlocks.Contains(PerimeterState.Unlock));
            Assert.AreEqual(10, _catalog.Upgrades.Count(u => u.RequiredUnlock == PerimeterState.Unlock), "Nueve mejoras del frente y los equipos de reconocimiento adicionales (0.0.67).");
        }

        [Test]
        public void ValidatorRejectsABrokenRingAndBadExposure()
        {
            StringAssert.Contains("exposición de los accesos debe sumar 1", Rejects(e =>
            {
                JsonObject pn = Entry(e, "per.north_bridge");
                ((JsonObject)pn.GetArray("approaches")[0]).Set("exposure", 0.9);
            }));
            StringAssert.Contains("no es flanco de sí mismo", Rejects(e => Entry(e, "per.north_bridge").Set("left", "sec.north_bridge")));
            StringAssert.Contains("cuyo flanco izquierdo no es", Rejects(e => Entry(e, "per.north_bridge").Set("right", "sec.airfield")));
            StringAssert.Contains("exige material", Rejects(e =>
            {
                JsonArray positions = Entry(e, "per.central_hospital").GetArray("positions");
                for (int i = 0; i < positions.Count; i++)
                {
                    var o = (JsonObject)positions[i];
                    if (o.GetString("id") == ParkTrench) o.Set("cost", new JsonArray());
                }
            }));
        }

        private static string Rejects(Action<JsonArray> change)
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Perimeter));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.Perimeter, JsonWriter.Write(doc));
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

        // ---------------------------------------------------------------- Enlace y valores

        [Test]
        public void LinkStartsWithTheAuthorizationAndReportsThePerimeter()
        {
            Minutes(5);
            Assert.IsFalse(_perimeter.Active, "Sin autorización no hay enlace.");
            Assert.AreEqual(PerimeterResult.Locked, Run(new SetSectorPostureCommand(Hc, SectorPosture.Reinforced)).Result);
            Link();
            LogEntry link = Latest("ENLACE ESTABLECIDO CON LAS GUARNICIONES DEL PERÍMETRO");
            Assert.IsTrue(link.IsValid);
            Assert.AreEqual(LogChannel.Combat, link.Channel);
            StringAssert.Contains("6 SECTORES", link.Message);
            StringAssert.Contains(_perimeter.BuiltCount + " DE 44 POSICIONES CONSTRUIDAS", link.Message);
            Assert.AreEqual(_catalog.Perimeters.Sum(p => p.Positions.Count(x => x.Built)), _perimeter.BuiltCount);
        }

        [Test]
        public void ApproachValuesFollowTheirPositions()
        {
            Link();
            FrontSector hc = HcSector;
            FrontApproach park = hc.Approaches.First(a => a.Definition.Id == "app.hc.park");
            Assert.AreEqual(0, park.Strength, 1e-12, "Parque sin posiciones construidas.");
            Assert.AreSame(park, hc.Weakest);
            Assert.AreEqual(hc.Approaches.Sum(a => a.Definition.Exposure * a.Strength), hc.Solidity, 1e-9);
            foreach (FrontSector s in _perimeter.Sectors)
            {
                foreach (FrontApproach a in s.Approaches)
                {
                    Assert.AreEqual(0.6 * a.Fire + 0.4 * a.Obstacle, a.Strength, 1e-9);
                    Assert.AreEqual(a.SquadFire * (1 - PerimeterState.PositionShare + PerimeterState.PositionShare * a.Defense), a.Fire, 1e-9);
                    Assert.Less(a.NightWatch, a.Watch + 1e-12, "De noche se ve menos: " + a.Name);
                    Assert.AreEqual(PerimeterState.WatchAt(a, Core.Timing.DayPhase.Night), a.NightWatch, 1e-12);
                }
            }

            Assert.AreEqual(1.8, PerimeterSystem.PhaseFactor(Core.Timing.DayPhase.Night));
            Assert.Greater(PerimeterSystem.ContactChance(hc, Core.Timing.DayPhase.Night, 1), PerimeterSystem.ContactChance(hc, Core.Timing.DayPhase.Day, 1));
        }

        // ---------------------------------------------------------------- Contactos y desgaste

        [Test]
        public void ContactsWearThePositionsAndTheEngineersRepairThem()
        {
            Link();
            Minutes(3 * 1440);
            Assert.Greater(_perimeter.TotalContacts, 20);
            Assert.Greater(_perimeter.TotalInfected, _perimeter.TotalContacts * 2);
            Assert.Greater(_perimeter.TotalWear, 0);
            Assert.Greater(_perimeter.TotalRepaired, 0, "Mantenimiento automático.");
            Assert.LessOrEqual(_perimeter.TotalClose, _perimeter.TotalContacts);
            Assert.AreEqual(_perimeter.TotalContacts, _game.Context.Counters.Get(CombatCounters.Contacts), 1e-9);
            Assert.AreEqual(_perimeter.TotalInfected, _game.Context.Counters.Get(CombatCounters.Infected), 1e-9);
            Assert.AreEqual(_perimeter.TotalContacts, _perimeter.Sectors.Sum(s => s.Contacts));
            Assert.AreEqual(_perimeter.TotalContacts, _perimeter.Sectors.Sum(s => s.Approaches.Sum(a => a.Contacts)));
            Assert.LessOrEqual(_perimeter.RecentContacts.Count, PerimeterState.MaxContacts);
            Assert.Greater(_perimeter.RecentContacts.Count, 0);
            foreach (FrontSector s in _perimeter.Sectors)
            {
                foreach (FieldPosition p in s.Positions.Where(p => p.Built)) Assert.Less(p.Condition, 1.0, "La intemperie desgasta " + p.Name);
                Assert.Greater(s.Integrity, 0.5, s.Callsign);
            }

            Assert.GreaterOrEqual(_perimeter.TotalSitreps, 5, "Partes a las 0600 y a las 1800.");
            StringAssert.StartsWith("PARTE DE SITUACIÓN DEL PERÍMETRO: ", _perimeter.LastSitrep);
            StringAssert.Contains("ACCESO MÁS DÉBIL", _perimeter.LastSitrep);
            Assert.IsTrue(Latest("CONTACTO A CORTA DISTANCIA").IsValid, "CONTACTO A CORTA DISTANCIA");
        }

        [Test]
        public void AWeakSectorExposesTheFlanksOfItsNeighbours()
        {
            Link();
            FrontSector hc = HcSector;
            Assert.AreEqual(PerimeterResult.Done, Run(new SetAutoRepairCommand(Hc, false)).Result);
            Assert.AreEqual(PerimeterResult.NoChange, Run(new SetAutoRepairCommand(Hc, false)).Result);
            Threat(12);
            Until(() => hc.Weak, 6 * 1440, "HC débil sin mantenimiento.");
            Assert.Less(hc.Solidity, PerimeterState.WeakSolidity);
            Assert.IsTrue(hc.Left.FlankExposed && hc.Right.FlankExposed);
            Assert.IsTrue(hc.Left.Approaches.Where(a => a.Definition.Flank > 0).All(a => a.FlankExposed), "Flanco derecho del vecino izquierdo.");
            Assert.IsTrue(hc.Right.Approaches.Where(a => a.Definition.Flank < 0).All(a => a.FlankExposed), "Flanco izquierdo del vecino derecho.");
            LogEntry weak = Latest("POR DEBAJO DEL MÍNIMO");
            Assert.IsTrue(weak.IsValid);
            Assert.AreEqual(Precedence.Priority, weak.Precedence);
            StringAssert.Contains("EXPUESTOS EL FLANCO DERECHO DE " + hc.Left.Callsign, weak.Message);
            Assert.Greater(PerimeterSystem.ContactChance(hc.Left, Core.Timing.DayPhase.Day, 1),
                PerimeterState.ContactsPerHour / 60.0 * hc.Left.Sector.ThreatLevel, "Más presión con el flanco expuesto.");

            Threat(1);
            Assert.AreEqual(PerimeterResult.Done, Run(new SetAutoRepairCommand(Hc, true)).Result);
            Until(() => !hc.Weak, 8 * 1440, "HC recupera la solidez con los zapadores.");
            Assert.GreaterOrEqual(hc.Solidity, PerimeterState.WeakRecovery);
            Assert.IsFalse(hc.Left.FlankExposed && !hc.Left.Left.Weak);
            Assert.IsTrue(Latest("SOLIDEZ RECUPERADA").IsValid, "SOLIDEZ RECUPERADA");
        }

        // ---------------------------------------------------------------- Postura

        [Test]
        public void PostureRaisesTheSectorUpkeepAndSlowsTheWorks()
        {
            Link();
            Outpost outpost = _game.Context.Services.Get<OutpostState>().Of(_catalog.Sectors.Require(Hc));
            Assert.AreEqual(1.0, outpost.Intensity, 1e-12);
            SetSectorPostureCommand max = Run(new SetSectorPostureCommand(Hc, SectorPosture.Maximum));
            Assert.AreEqual(PerimeterResult.Done, max.Result);
            Assert.AreEqual(1.6, outpost.Intensity, 1e-12, "La postura multiplica el consumo del sector.");
            Assert.AreEqual(1.6, _game.Context.Modifiers.Factor(StatKeys.SectorUpkeep(Hc)), 1e-12);
            Assert.AreEqual(1.0, _game.Context.Modifiers.Factor(StatKeys.SectorUpkeep("sec.north_bridge")), 1e-12);
            Assert.AreEqual(PerimeterResult.NoChange, Run(new SetSectorPostureCommand(Hc, SectorPosture.Maximum)).Result);
            Assert.AreEqual(PerimeterResult.Invalid, Run(new SetSectorPostureCommand("sec.nowhere", SectorPosture.Maximum)).Result);
            LogEntry log = Latest("MÁXIMA ALERTA");
            Assert.AreEqual(Precedence.Priority, log.Precedence);
            StringAssert.Contains("CONSUMO DEL SECTOR ×1.6", log.Message);
            FrontApproach a = HcSector.Approaches[0];
            double watchMax = a.Watch;
            Assert.AreEqual(PerimeterResult.Done, Run(new SetSectorPostureCommand(Hc, SectorPosture.Normal)).Result);
            Minutes(1);
            Assert.Less(a.Watch, watchMax, "La alerta mejora la vigilancia.");
            Assert.AreEqual(1.0, outpost.Intensity, 1e-12);
            Assert.AreEqual(0.5, PerimeterState.WorksFactor(SectorPosture.Maximum));
            Assert.AreEqual(0.75, PerimeterState.WearFactor(SectorPosture.Reinforced));
        }

        // ---------------------------------------------------------------- Obras

        [Test]
        public void BuildingAPositionSpendsMaterialTravelsAndClosesTheGap()
        {
            Link();
            FrontSector hc = HcSector;
            FieldPosition trench = hc.Find(ParkTrench);
            SetAmount(ItemKeys.Scrap, 5);
            OrderFortificationCommand poor = Run(new OrderFortificationCommand(ParkTrench));
            Assert.AreEqual(PerimeterResult.NoMaterial, poor.Result);
            StringAssert.Contains("CHATARRA", poor.Missing);

            SetAmount(ItemKeys.Scrap, 100);
            SetAmount("cmp.pallet", 10);
            OrderFortificationCommand order = Run(new OrderFortificationCommand(ParkTrench));
            Assert.AreEqual(PerimeterResult.Done, order.Result);
            Assert.AreEqual(80, _eco.Base.Get(_eco.Catalog.Require(ItemKeys.Scrap)), 1e-9);
            Assert.AreEqual(6, _eco.Base.Get(_eco.Catalog.Require("cmp.pallet")), 1e-9);
            Assert.IsNotNull(trench.Job);
            Assert.AreEqual(FortificationJobKind.Build, trench.Job.Kind);
            Assert.IsTrue(trench.Job.InTransit);
            Assert.AreEqual(OrderFortificationCommand.TransitMinutes(hc), trench.Job.TransitMinutes, 1.0);
            Assert.AreEqual(600, trench.Job.Total, 1e-9);
            Assert.AreEqual(PerimeterResult.NoChange, Run(new OrderFortificationCommand(ParkTrench)).Result);

            Until(() => trench.Built, 30 * 60, "Trinchera construida.");
            Assert.AreEqual(trench.MaxIntegrity, trench.Integrity, 1e-6);
            Assert.IsNull(trench.Job);
            Assert.AreEqual(1, _perimeter.TotalBuilt);
            Assert.AreEqual(1, _game.Context.Counters.Get(CombatCounters.PositionsBuilt), 1e-9);
            FrontApproach park = trench.Approach;
            Assert.Greater(park.Defense, 0.4, "La trinchera da protección y campo de tiro.");
            Assert.AreEqual(0, park.Strength, 1e-12, "Sin escuadra en el acceso, la trinchera no tira.");

            // Una escuadra de fusileros pasa del colector al parque y ocupa la trinchera.
            Squad rifles = hc.Squads.First(q => q.Post != null && q.Post.Definition.Id == "app.hc.sewer");
            Assert.AreEqual(GarrisonResult.Done, Run(new RedeploySquadCommand(rifles.Id, "app.hc.park")).Result);
            Until(() => rifles.Status == SquadStatus.Posted, 30, "Fusileros en la trinchera del parque.");
            Assert.Greater(park.Strength, 0.15);
            Assert.AreEqual(rifles.Effective * (1 - PerimeterState.PositionShare + PerimeterState.PositionShare * park.Defense), park.Fire, 1e-9);
            StringAssert.Contains("POSICIÓN CONSTRUIDA: TRINCHERA DEL PARQUE", Latest("POSICIÓN CONSTRUIDA").Message);
            Assert.IsTrue(Latest("MATERIAL PARA TRINCHERA DEL PARQUE RECIBIDO").IsValid, "MATERIAL PARA TRINCHERA DEL PARQUE RECIBIDO");
        }

        [Test]
        public void CancellingBeforeArrivalReturnsTheMaterial()
        {
            Link();
            SetAmount(ItemKeys.Scrap, 50);
            SetAmount(ItemKeys.SpareParts, 10);
            SetAmount(ItemKeys.Fuel, 30);
            OrderFortificationCommand order = Run(new OrderFortificationCommand(ParkLight));
            Assert.AreEqual(PerimeterResult.Done, order.Result);
            Assert.AreEqual(30, _eco.Base.Get(_eco.Catalog.Require(ItemKeys.Scrap)), 1e-9);
            CancelFortificationCommand cancel = Run(new CancelFortificationCommand(order.JobId));
            Assert.AreEqual(PerimeterResult.Done, cancel.Result);
            Assert.IsTrue(cancel.Refunded);
            Assert.AreEqual(50, _eco.Base.Get(_eco.Catalog.Require(ItemKeys.Scrap)), 1e-9);
            Assert.AreEqual(30, _eco.Base.Get(_eco.Catalog.Require(ItemKeys.Fuel)), 1e-9);
            Assert.IsNull(HcSector.Find(ParkLight).Job);
            Assert.AreEqual(PerimeterResult.Invalid, Run(new CancelFortificationCommand(order.JobId)).Result);
        }

        [Test]
        public void ASearchlightLightsTheApproachAtNight()
        {
            Link();
            FrontApproach park = HcSector.Find(ParkLight).Approach;
            double before = park.NightWatch;
            SetAmount(ItemKeys.Scrap, 50);
            SetAmount(ItemKeys.SpareParts, 10);
            SetAmount(ItemKeys.Fuel, 30);
            Run(new OrderFortificationCommand(ParkLight));
            Until(() => HcSector.Find(ParkLight).Built, 20 * 60, "Proyectores instalados.");
            Minutes(1);
            Assert.Greater(park.Lighting, 0.5);
            Assert.Greater(park.NightWatch, before * 1.5, "Los proyectores ven de noche.");
        }

        [Test]
        public void PriorityRepairGoesFirstAndCostsOnlyLabour()
        {
            Link();
            Minutes(180);
            FrontSector hc = HcSector;
            FieldPosition target = hc.Positions.First(p => p.Built && p.Condition < 1);
            double scrap = _eco.Base.Get(_eco.Catalog.Require(ItemKeys.Scrap));
            OrderFortificationCommand repair = Run(new OrderFortificationCommand(target.Definition.Id));
            Assert.AreEqual(PerimeterResult.Done, repair.Result);
            Assert.AreSame(target.Job, hc.Jobs[0]);
            Assert.AreEqual(FortificationJobKind.Repair, target.Job.Kind);
            Assert.AreEqual(PerimeterResult.NoChange, Run(new OrderFortificationCommand(target.Definition.Id)).Result, "Ya es la primera obra.");
            Until(() => target.Job == null, 300, "Reparación terminada.");
            Assert.AreEqual(target.MaxIntegrity, target.Integrity, 1.0);
            Assert.AreEqual(scrap, _eco.Base.Get(_eco.Catalog.Require(ItemKeys.Scrap)), 1e-9, "Sin material.");
            Assert.Greater(_perimeter.TotalRepaired, 0);
        }

        [Test]
        public void EngineerUpgradeAddsACrewPerSector()
        {
            Link();
            Assert.AreEqual(0, _perimeter.ExtraCrews);
            SetAmount(ItemKeys.Scrap, 1000);
            SetAmount(ItemKeys.SpareParts, 100);
            SetAmount(ItemKeys.Fuel, 200);
            PurchaseUpgradeCommand buy = Run(new PurchaseUpgradeCommand("upg.front.engineers"));
            Assert.IsTrue(buy.Succeeded, buy.Status.ToString());
            Minutes(1);
            Assert.AreEqual(1, _perimeter.ExtraCrews);
            Assert.AreEqual(HcSector.Definition.Engineers + 1, HcSector.Engineers);
            SetAmount(ItemKeys.Scrap, 1000);
            SetAmount(ItemKeys.SpareParts, 100);
            PurchaseUpgradeCommand tools = Run(new PurchaseUpgradeCommand("upg.front.tools"));
            Assert.IsTrue(tools.Succeeded, tools.Status.ToString());
            Assert.AreEqual(1.25, _game.Context.Modifiers.Factor(StatKeys.FortificationRepair), 1e-12);
        }

        /// <summary>
        /// 0.0.96: los partes del mando del perímetro dicen palabra por palabra lo que decía su concatenación. En casi cuatro
        /// días (la trinchera y los proyectores del parque, la amenaza multiplicada por 6 durante 16 h, un día de calma, la
        /// amenaza por 3 durante un día y otro de calma) salen el enlace, el material recibido, las dos clases de posición
        /// construida, reparaciones, posiciones a menos de la mitad e inutilizadas, la solidez perdida y recuperada,
        /// contactos a corta distancia con bajas y sin ellas, uno a distancia con bajas, infiltraciones con el control del
        /// interior, oleadas de horda, las alertas de las escuadras y los partes de situación, el último con un sector en
        /// postura reforzada y otro en máxima: los tres primeros de cada clase, el primero y el último de situación, y
        /// cuántos hay de cada una.
        /// </summary>
        [Test]
        public void ThePerimetersPartsSayWordForWordWhatTheirConcatenationSaid()
        {
            var sink = new ListLogSink();
            _game.Log.AddSink(sink);
            Link();
            SetAmount(ItemKeys.Scrap, 200);
            SetAmount("cmp.pallet", 20);
            SetAmount(ItemKeys.SpareParts, 20);
            SetAmount(ItemKeys.Fuel, 60);
            Run(new OrderFortificationCommand(ParkTrench));
            Run(new OrderFortificationCommand(ParkLight));
            Until(() => HcSector.Find(ParkTrench).Built && HcSector.Find(ParkLight).Built, 60 * 60, "Trinchera y proyectores.");
            Run(new SetAutoReplaceCommand(false));
            Threat(6);
            Minutes(16 * 60);
            Threat(1);
            Minutes(24 * 60);
            Threat(3);
            Minutes(24 * 60);
            Threat(1);
            Minutes(24 * 60);
            Assert.AreEqual(PerimeterResult.Done, Run(new SetSectorPostureCommand(Hc, SectorPosture.Reinforced)).Result);
            Assert.AreEqual(PerimeterResult.Done, Run(new SetSectorPostureCommand(_perimeter.Sectors.First(x => x.Callsign == "CE").Sector.Id, SectorPosture.Maximum)).Result);
            Minutes(12 * 60);

            var counts = new System.Collections.Generic.SortedDictionary<string, int>(StringComparer.Ordinal);
            var said = new System.Collections.Generic.List<string>();
            string sitrep = null;
            foreach (LogEntry e in sink.Entries.Where(e => e.Origin == PerimeterState.Callsign))
            {
                string kind = ReportKind(e.Message);
                if (kind == null) continue;
                counts[kind] = counts.TryGetValue(kind, out int n) ? n + 1 : 1;
                if (kind == "SITUACIÓN") sitrep = e.Precedence + " · " + e.Message;
                if (counts[kind] <= (kind == "SITUACIÓN" ? 1 : 3)) said.Add(e.Precedence + " · " + e.Message);
            }

            said.Add(sitrep);

            Assert.AreEqual("ALERTA=14 CONSTRUIDA=2 CORTA=121 CORTA CON BAJAS=58 DISTANCIA CON BAJAS=1 ENLACE=1 HORDA=7 INFILTRACIÓN=24 INUTILIZADA=6 MATERIAL=2 MITAD=16 "
                + "REPARADA=12 SITUACIÓN=9 SOLIDEZ PERDIDA=4 SOLIDEZ RECUPERADA=2",
                string.Join(" ", counts.Select(kv => kv.Key + "=" + kv.Value)));
            CollectionAssert.AreEqual(new[]
            {
                "Routine · ENLACE ESTABLECIDO CON LAS GUARNICIONES DEL PERÍMETRO: 6 SECTORES, 5550 M DE FRENTE, 20 ACCESOS, 32 DE 44 POSICIONES CONSTRUIDAS. SECTOR "
                    + "MÁS DÉBIL: HC (SOLIDEZ 28 %, PARQUE DEL PABELLÓN ESTE 0 %). LOS ZAPADORES DE CADA SECTOR REPARAN LAS POSICIONES POR DEBAJO DEL 70 %.",
                "Routine · HC: MATERIAL PARA TRINCHERA DEL PARQUE RECIBIDO EN EL SECTOR.",
                "Routine · HC: MATERIAL PARA PROYECTORES DEL PATIO RECIBIDO EN EL SECTOR.",
                "Routine · PN: CONTACTO A CORTA DISTANCIA EN TABLERO DEL PUENTE. GRUPO DE 5 CORREDORES ABATIDO. DAÑOS: BARRICADA DEL TABLERO 99 %, BÚNKER DEL ESTRIBO "
                    + "NORTE 100 %.",
                "Priority · CE: CONTACTO A CORTA DISTANCIA EN PUERTA DE LA ESCLUSA. MASA DE 19 CAMINANTES ABATIDO. DAÑOS: BÚNKER DE LA ESCLUSA 96 %. BAJAS: CBO. "
                    + "CRESPO MOYA, J. (JEFE DE EQUIPO DE ACC-3/CE) MUERTO.",
                "Priority · CE: ACC-3/CE: CBO. DOMÍNGUEZ MENDOZA, T. ASUME EL MANDO ACCIDENTAL SIN DEJAR SU PUESTO.",
                "Routine · HC: POSICIÓN CONSTRUIDA: TRINCHERA DEL PARQUE. SOLIDEZ DE PARQUE DEL PABELLÓN ESTE 0 % › 0 %; DEL SECTOR 27 % › 27 %.",
                "Routine · PARTE DE SITUACIÓN DEL PERÍMETRO: PN 41 % · DF 33 % · HC 27 % · ZI 40 % · AD 32 % · CE 45 %. EN 12 H: 10 CONTACTOS, 2 A CORTA DISTANCIA, "
                    + "105 INFECTADOS ABATIDOS. ACCESO MÁS DÉBIL: HC · PARQUE DEL PABELLÓN ESTE (0 %). POSICIONES: 33 DE 44 CONSTRUIDAS; 1 OBRA EN CURSO. GUARNICIÓN: 152 DE "
                    + "152 HOMBRES EN POSICIÓN, 0 PLAZAS SIN CUBRIR, 0 EN EL PUESTO DE SOCORRO; RESERVA 11. BAJAS DESDE EL ENLACE: 1 MUERTOS, 0 HERIDOS. AMENAZA: FASE 1 DE "
                    + "5 (AMENAZA DISPERSA). MUNICIÓN: TODAS LAS ESCUADRAS CON MUNICIÓN NORMAL; GASTO 24 H: 9MM 42, 5.56 4 810, 7.62 6 228, 12.7 1 061, AT 4, MRT 7. ESTADO "
                    + "DE LOS SECTORES: PN VERDE 99 % · DF VERDE 93 % · HC VERDE 88 % · ZI VERDE 99 % · AD VERDE 92 % · CE VERDE 99 %. TIEMPO RESTANTE DE COMBATE: PN SIN "
                    + "LÍMITE, DF SIN LÍMITE, HC SIN LÍMITE, ZI SIN LÍMITE, AD SIN LÍMITE, CE SIN LÍMITE. FATIGA DE LA GUARNICIÓN: 26 EN POSICIÓN OPERATIVAS O MEJOR, 0 "
                    + "CANSADAS, 0 AGOTADAS, 0 EXTENUADAS; 0 EN DESCANSO. ROTACIÓN AUTOMÁTICA EN 0 SECTORES. SECTORES SOSTENIDOS: PN ESTABLECIDO 75 % · DF ESTABLECIDO 75 % "
                    + "· HC ESTABLECIDO 75 % · ZI ESTABLECIDO 75 % · AD ESTABLECIDO 75 % · CE ESTABLECIDO 75 %. BONIFICACIÓN MEDIA 75 %; DESDE EL ENLACE 98 KG DE CHATARRA "
                    + "DE ZI. ALERTAS: SIN ALERTAS ABIERTAS. JEFATURA DE OPERACIONES: FRENTE ESTABLE (ÍNDICE 1), AD EL MÁS COMPROMETIDO (2), 5 PROPUESTAS PENDIENTES.",
                "Routine · ZI: CONTACTO A CORTA DISTANCIA EN NAVES DEL POLÍGONO SUR. GRUPO DE 9 CAMINANTES ABATIDO. DAÑOS: ALAMBRADA DEL POLÍGONO 91 %, TRINCHERA DE "
                    + "LAS NAVES 97 %.",
                "Routine · ZI: CONTACTO A CORTA DISTANCIA EN PUERTA PRINCIPAL. GRUPO DE 10 CAMINANTES ABATIDO. DAÑOS: BARRICADA DE CONTENEDORES 96 %, BÚNKER DE LA "
                    + "PUERTA PRINCIPAL 99 %.",
                "Routine · CE: CONTACTO A CORTA DISTANCIA EN TRAMO NORTE DESCUBIERTO. MASA DE 21 CAMINANTES ABATIDO. DAÑOS: ALAMBRADA DEL TRAMO NORTE 65 %. BAJAS: "
                    + "SDO. 1.º IBÁÑEZ ARROYO, M. (FUSILERO DE FUS-4/CE) HERIDO GRAVE, EVACUADO A RETAGUARDIA.",
                "Priority · PN: CONTACTO A CORTA DISTANCIA EN TABLERO DEL PUENTE. MASA DE 16 CAMINANTES ABATIDO. DAÑOS: BARRICADA DEL TABLERO 90 %, BÚNKER DEL ESTRIBO "
                    + "NORTE 98 %, TORRE DEL PILÓN CENTRAL 99 %. BAJAS: CBO. 1.º CAMPOS GALLEGO, E. (TIRADOR DE AMP-1/PN) MUERTO.",
                "Routine · HC: POSICIÓN CONSTRUIDA: PROYECTORES DEL PATIO. VIGILANCIA DE PARQUE DEL PABELLÓN ESTE 56 % DE DÍA Y 44 % DE NOCHE.",
                "Priority · ZI: PARAPETO DEL PUENTE DEL CANAL, POR DEBAJO DE LA MITAD DE SU INTEGRIDAD (49 %).",
                "Priority · AD: ALAMBRADA DE LA VALLA OESTE, POR DEBAJO DE LA MITAD DE SU INTEGRIDAD (35 %).",
                "Priority · HC: INFILTRACIÓN POR PARQUE DEL PABELLÓN ESTE, ACCESO SIN GUARNECER. MASA DE 16 CAMINANTES ABATIDO EN EL INTERIOR DEL SECTOR. DAÑOS: "
                    + "PARAPETO DE URGENCIAS 96 %, NIDO DEL PABELLÓN A 93 %, TRINCHERA DEL PARQUE 99 %. BAJAS: SDO. 1.º IGLESIAS RAMÍREZ, E. (CARGADOR DE AMT-2/HC) HERIDO "
                    + "GRAVE, EVACUADO A RETAGUARDIA. CONTROL DEL INTERIOR 84 % (−16 %).",
                "Priority · HC: SOLIDEZ 18 %, POR DEBAJO DEL MÍNIMO. EXPUESTOS EL FLANCO DERECHO DE DF Y EL IZQUIERDO DE CE: MÁS PRESIÓN SOBRE LOS ACCESOS DE ESE "
                    + "LADO. ACCESO MÁS DÉBIL: PARQUE DEL PABELLÓN ESTE (0 %).",
                "Priority · AD: SOLIDEZ 20 %, POR DEBAJO DEL MÍNIMO. EXPUESTOS EL FLANCO DERECHO DE ZI Y EL IZQUIERDO DE PN: MÁS PRESIÓN SOBRE LOS ACCESOS DE ESE "
                    + "LADO. ACCESO MÁS DÉBIL: HANGARES DEL ESTE (13 %).",
                "Priority · DF: FUS-2/DF: CBO. ROMERO REYES, F. ASUME EL MANDO DE LA ESCUADRA.",
                "Priority · HC: INFILTRACIÓN POR PARQUE DEL PABELLÓN ESTE, ACCESO SIN GUARNECER. GRUPO DE 5 CAMINANTES ABATIDO EN EL INTERIOR DEL SECTOR. DAÑOS: "
                    + "PARAPETO DE URGENCIAS 95 %, NIDO DEL PABELLÓN A 89 %, TRINCHERA DEL PARQUE 98 %. CONTROL DEL INTERIOR 95 % (−5 %).",
                "Priority · HC: AMT-2/HC: SIN TIRADOR NI CARGADOR. AMETRALLADORA MEDIA 7.62 SOBRE TRÍPODE A FUEGO DISCONTINUO.",
                "Routine · ZI: POSICIÓN REPARADA: ALAMBRADA DEL POLÍGONO (226 PUNTOS DE INTEGRIDAD).",
                "Priority · AD: PARAPETO DE LOS HANGARES, POR DEBAJO DE LA MITAD DE SU INTEGRIDAD (47 %).",
                "Priority · HC: INFILTRACIÓN POR PARQUE DEL PABELLÓN ESTE, ACCESO SIN GUARNECER. GRUPO DE 7 CORREDORES ABATIDO EN EL INTERIOR DEL SECTOR. DAÑOS: "
                    + "PARAPETO DE URGENCIAS 92 %, NIDO DEL PABELLÓN A 65 %, TRINCHERA DEL PARQUE 96 %. BAJAS: SDO. 1.º MARTÍN CARRASCO, P. (FUSILERO DE FUS-1/HC) HERIDO "
                    + "GRAVE, EVACUADO A RETAGUARDIA. CONTROL DEL INTERIOR 90 % (−10 %).",
                "Routine · ZI: POSICIÓN REPARADA: PARAPETO DEL PUENTE DEL CANAL (357 PUNTOS DE INTEGRIDAD).",
                "Routine · HC: POSICIÓN REPARADA: REJA DEL COLECTOR (283 PUNTOS DE INTEGRIDAD).",
                "Routine · AD: SOLIDEZ RECUPERADA (24 %). FLANCOS DE ZI Y PN CUBIERTOS.",
                "Priority · AD: POSICIÓN INUTILIZADA: PARAPETO DE LOS HANGARES. HANGARES DEL ESTE PIERDE UNA POSICIÓN DE TIRO. LOS ZAPADORES LA REPARAN EN CUANTO "
                    + "QUEDEN LIBRES.",
                "Priority · AD: SOLIDEZ 15 %, POR DEBAJO DEL MÍNIMO. EXPUESTOS EL FLANCO DERECHO DE ZI Y EL IZQUIERDO DE PN: MÁS PRESIÓN SOBRE LOS ACCESOS DE ESE "
                    + "LADO. ACCESO MÁS DÉBIL: CABECERA SUR DE LA PISTA (7 %).",
                "Priority · HC: POSICIÓN INUTILIZADA: PARAPETO DE URGENCIAS. AVENIDA DE URGENCIAS PIERDE UNA POSICIÓN DE TIRO. LOS ZAPADORES LA REPARAN EN CUANTO "
                    + "QUEDEN LIBRES.",
                "Priority · ZI: POSICIÓN INUTILIZADA: PARAPETO DEL PUENTE DEL CANAL. CANAL DE DESAGÜE PIERDE UNA POSICIÓN DE TIRO. LOS ZAPADORES LA REPARAN EN CUANTO "
                    + "QUEDEN LIBRES.",
                "Routine · AD: CONTACTO EN HANGARES DEL ESTE. MASA DE 39 INFECTADOS ABATIDO. DAÑOS: PARAPETO DE LOS HANGARES 55 %. BAJAS: SDO. 1.º NÚÑEZ SÁEZ, J. "
                    + "(FUSILERO DE FUS-4/AD) HERIDO GRAVE, EVACUADO A RETAGUARDIA.",
                "Routine · CE: HORDA, OLEADA 1. CONTACTO EN LIENZO DEL MURO DE CONTENCIÓN. MASA DE 25 INFECTADOS ABATIDO. DAÑOS: MURO DE CONTENCIÓN 73 %, TRINCHERA "
                    + "DEL CAMINO DE RONDA 78 %.",
                "Routine · CE: HORDA, OLEADA 1. CONTACTO EN LIENZO DEL MURO DE CONTENCIÓN. GRUPO DE 5 CAMINANTES ABATIDO. DAÑOS: MURO DE CONTENCIÓN 73 %, TRINCHERA "
                    + "DEL CAMINO DE RONDA 78 %.",
                "Routine · CE: HORDA, OLEADA 2. CONTACTO EN LIENZO DEL MURO DE CONTENCIÓN. MASA DE 15 INFECTADOS ABATIDO. DAÑOS: MURO DE CONTENCIÓN 72 %, TRINCHERA "
                    + "DEL CAMINO DE RONDA 79 %.",
                "Routine · CE: SOLIDEZ RECUPERADA (24 %). FLANCOS DE HC Y ZI CUBIERTOS.",
                "Routine · PARTE DE SITUACIÓN DEL PERÍMETRO: PN 39 % · DF 25 % · HC 7 % (REFORZADA) · ZI 33 % · AD 0 % · CE 24 % (MÁXIMA). EN 12 H: 4 CONTACTOS, 3 A "
                    + "CORTA DISTANCIA, 36 INFECTADOS ABATIDOS. ACCESO MÁS DÉBIL: HC · MANZANAS DEL ENSANCHE (0 %). POSICIONES: 34 DE 44 CONSTRUIDAS, 5 INUTILIZADAS; 10 "
                    + "OBRAS EN CURSO. GUARNICIÓN: 85 DE 130 HOMBRES EN POSICIÓN, 43 PLAZAS SIN CUBRIR, 21 EN EL PUESTO DE SOCORRO; RESERVA 31. BAJAS DESDE EL ENLACE: 16 "
                    + "MUERTOS, 58 HERIDOS. AMENAZA: FASE 2 DE 5 (GRUPOS EN APROXIMACIÓN); PRÓXIMA NOCHE DE HORDA ESTIMADA: DENTRO DE 3 DÍAS. MUNICIÓN: TODAS LAS ESCUADRAS "
                    + "CON MUNICIÓN NORMAL; GASTO 24 H: 9MM 126, 5.56 11 108, 7.62 9 025, 12.7 816, AT 5, MRT 40. ESTADO DE LOS SECTORES: PN VERDE 95 % · DF VERDE 78 % · HC "
                    + "ÁMBAR 47 %, CONTROL 55 % · ZI VERDE 87 % · AD CAÍDO · CE ÁMBAR 74 %. SECTORES CAÍDOS: AD, 201 INFECTADOS, SIN OPERACIÓN DE RECAPTURA. TIEMPO RESTANTE "
                    + "DE COMBATE: PN SIN LÍMITE, DF SIN LÍMITE, HC SIN LÍMITE, ZI SIN LÍMITE, CE SIN LÍMITE. FATIGA DE LA GUARNICIÓN: 14 EN POSICIÓN OPERATIVAS O MEJOR, 3 "
                    + "CANSADAS, 2 AGOTADAS, 3 EXTENUADAS; 0 EN DESCANSO. DESDE EL ENLACE 0 RELEVOS, 0 DESCANSOS Y 3 BAJAS POR AGOTAMIENTO. ROTACIÓN AUTOMÁTICA EN 0 "
                    + "SECTORES. SECTORES SOSTENIDOS: PN CONSOLIDADO 100 % · DF CONSOLIDADO 100 % · HC CONSOLIDADO 70 % · ZI CONSOLIDADO 100 % · AD CAÍDO · CE CONSOLIDADO "
                    + "70 %. BONIFICACIÓN MEDIA 73 %; DESDE EL ENLACE 340 KG DE CHATARRA DE ZI Y 5 VIDAS SALVADAS POR LA ATENCIÓN SANITARIA; 1 BONIFICACIÓN PERDIDA POR "
                    + "CAÍDA. ALERTAS: 5 ABIERTAS (Z 3, P 2), 5 SIN ACUSE DE RECIBO. JEFATURA DE OPERACIONES: FRENTE DESBORDADO (ÍNDICE 73), AD EL MÁS COMPROMETIDO (100), "
                    + "12 PROPUESTAS PENDIENTES.",
            }, said);
        }

        /// <summary>
        /// 0.0.96: la alambrada de la ribera oeste de PN, ordenada y construida, dice palabra por palabra como su
        /// concatenación la orden, el material recibido y cuánto sube la solidez del acceso y la del sector.
        /// </summary>
        [Test]
        public void AnObstacleBuiltSaysHowMuchItRaisesItsApproachAndSectorWordForWord()
        {
            var sink = new ListLogSink();
            _game.Log.AddSink(sink);
            Link();
            SetAmount(ItemKeys.Scrap, 200);
            SetAmount("cmp.pallet", 20);
            SetAmount(ItemKeys.Fuel, 60);
            FrontSector pn = _perimeter.Sectors.First(x => x.Callsign == "PN");
            Run(new OrderFortificationCommand("pos.pn.wire_w"));
            Until(() => pn.Find("pos.pn.wire_w").Built, 60 * 60, "Alambrada de la ribera oeste.");
            CollectionAssert.AreEqual(new[]
            {
                "Routine · PN: ORDEN DE CONSTRUIR ALAMBRADA DE LA RIBERA OESTE. MATERIAL EN CAMINO DESDE BASE CENTRAL (50 KG CHATARRA), LLEGADA EN 0.6 H; 5 H DE "
                    + "TRABAJO DE UNA SECCIÓN DE ZAPADORES.",
                "Routine · PN: MATERIAL PARA ALAMBRADA DE LA RIBERA OESTE RECIBIDO EN EL SECTOR.",
                "Routine · PN: POSICIÓN CONSTRUIDA: ALAMBRADA DE LA RIBERA OESTE. SOLIDEZ DE RIBERA OESTE 19 % › 35 %; DEL SECTOR 41 % › 45 %.",
            }, sink.Entries.Where(e => e.Origin == PerimeterState.Callsign && e.Message.StartsWith("PN: ", StringComparison.Ordinal)).Select(e => e.Precedence + " · " + e.Message).ToArray());
        }

        /// <summary>
        /// 0.0.96: con el búnker del estribo de PN inutilizado en una partida guardada, su mantenimiento suspendido y la
        /// amenaza multiplicada por 0,1, los dos primeros partes de situación dicen palabra por palabra lo que decía su
        /// concatenación: «1 INUTILIZADA» y, en el segundo, «1 CONTACTO».
        /// </summary>
        [Test]
        public void AQuietSitrepSaysItsSingleContactWordForWord()
        {
            Link();
            var storage = new MemorySaveStorage();
            var saves = new SaveGameService(storage, new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            string text;
            Assert.IsTrue(storage.TryRead("save", out text));
            JsonObject doc = JsonReader.ParseObject(text);
            JsonObject g = doc.GetObject("game");
            JsonArray sectors = g.GetObject("participants").GetObject("cmb.perimeter").GetArray("sectors");
            int edited = 0;
            for (int i = 0; i < sectors.Count; i++)
            {
                JsonObject o = sectors[i].AsObject();
                if (o.GetString("id", string.Empty) != "sec.north_bridge") continue;
                o.Set("auto", false);
                JsonArray positions = o.GetArray("positions");
                for (int k = 0; k < positions.Count; k++)
                {
                    JsonObject po = positions[k].AsObject();
                    if (po.GetString("id", string.Empty) != "pos.pn.bunker") continue;
                    po.Set("integrity", 0);
                    edited++;
                }
            }

            Assert.AreEqual(1, edited);
            doc.Set("checksum", SaveDocument.Checksum(g));
            storage.Overwrite("save", JsonWriter.Write(doc));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                TestGames.NoUpkeep(load.Game);
                load.Game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, 0.1) });
                var sink = new ListLogSink();
                load.Game.Log.AddSink(sink);
                var said = new System.Collections.Generic.List<string>();
                for (int i = 0; i < 24 * 60 && said.Count < 2; i++)
                {
                    int before = sink.Entries.Count;
                    load.Game.Step(_tps);
                    foreach (LogEntry e in sink.Entries.Skip(before))
                        if (e.Origin == PerimeterState.Callsign && (e.Message.StartsWith("PARTE DE SITUACIÓN DEL PERÍMETRO: ", StringComparison.Ordinal) || e.Message.StartsWith("PN: ", StringComparison.Ordinal))) said.Add(e.Precedence + " · " + e.Message);
                }

                CollectionAssert.AreEqual(new[]
                {
                    "Routine · PARTE DE SITUACIÓN DEL PERÍMETRO: PN 32 % · DF 33 % · HC 27 % · ZI 40 % · AD 32 % · CE 45 %. EN 12 H: 2 CONTACTOS, 0 A CORTA DISTANCIA, 22 "
                        + "INFECTADOS ABATIDOS. ACCESO MÁS DÉBIL: HC · PARQUE DEL PABELLÓN ESTE (0 %). POSICIONES: 32 DE 44 CONSTRUIDAS, 1 INUTILIZADA; 0 OBRAS EN CURSO. "
                        + "GUARNICIÓN: 152 DE 152 HOMBRES EN POSICIÓN, 0 PLAZAS SIN CUBRIR, 0 EN EL PUESTO DE SOCORRO; RESERVA 12. BAJAS DESDE EL ENLACE: 0 MUERTOS, 0 HERIDOS. "
                        + "AMENAZA: FASE 1 DE 5 (AMENAZA DISPERSA). MUNICIÓN: TODAS LAS ESCUADRAS CON MUNICIÓN NORMAL; GASTO 24 H: 9MM 42, 5.56 4 114, 7.62 5 748, 12.7 861, MRT "
                        + "7. ESTADO DE LOS SECTORES: PN VERDE 86 % · DF VERDE 93 % · HC VERDE 89 % · ZI VERDE 99 % · AD VERDE 92 % · CE VERDE 99 %. TIEMPO RESTANTE DE COMBATE: "
                        + "PN SIN LÍMITE, DF SIN LÍMITE, HC SIN LÍMITE, ZI SIN LÍMITE, AD SIN LÍMITE, CE SIN LÍMITE. FATIGA DE LA GUARNICIÓN: 26 EN POSICIÓN OPERATIVAS O MEJOR, "
                        + "0 CANSADAS, 0 AGOTADAS, 0 EXTENUADAS; 0 EN DESCANSO. ROTACIÓN AUTOMÁTICA EN 0 SECTORES. SECTORES SOSTENIDOS: PN ESTABLECIDO 75 % · DF ESTABLECIDO 75 "
                        + "% · HC ESTABLECIDO 75 % · ZI ESTABLECIDO 75 % · AD ESTABLECIDO 75 % · CE ESTABLECIDO 75 %. BONIFICACIÓN MEDIA 75 %; DESDE EL ENLACE 98 KG DE CHATARRA "
                        + "DE ZI. ALERTAS: SIN ALERTAS ABIERTAS. JEFATURA DE OPERACIONES: FRENTE ESTABLE (ÍNDICE 0), 4 PROPUESTAS PENDIENTES.",
                    "Routine · PARTE DE SITUACIÓN DEL PERÍMETRO: PN 32 % · DF 33 % · HC 27 % · ZI 40 % · AD 32 % · CE 45 %. EN 12 H: 1 CONTACTO, 0 A CORTA DISTANCIA, 20 "
                        + "INFECTADOS ABATIDOS. ACCESO MÁS DÉBIL: HC · PARQUE DEL PABELLÓN ESTE (0 %). POSICIONES: 32 DE 44 CONSTRUIDAS, 1 INUTILIZADA; 0 OBRAS EN CURSO. "
                        + "GUARNICIÓN: 152 DE 152 HOMBRES EN POSICIÓN, 0 PLAZAS SIN CUBRIR, 0 EN EL PUESTO DE SOCORRO; RESERVA 12. BAJAS DESDE EL ENLACE: 0 MUERTOS, 0 HERIDOS. "
                        + "AMENAZA: FASE 1 DE 5 (AMENAZA DISPERSA). MUNICIÓN: TODAS LAS ESCUADRAS CON MUNICIÓN NORMAL; GASTO 24 H: 9MM 42, 5.56 9 826, 7.62 14 208, 12.7 2 155, "
                        + "MRT 18. ESTADO DE LOS SECTORES: PN VERDE 86 % · DF VERDE 93 % · HC VERDE 88 % · ZI VERDE 99 % · AD VERDE 92 % · CE VERDE 99 %. TIEMPO RESTANTE DE "
                        + "COMBATE: PN SIN LÍMITE, DF SIN LÍMITE, HC SIN LÍMITE, ZI SIN LÍMITE, AD SIN LÍMITE, CE SIN LÍMITE. FATIGA DE LA GUARNICIÓN: 26 EN POSICIÓN OPERATIVAS "
                        + "O MEJOR, 0 CANSADAS, 0 AGOTADAS, 0 EXTENUADAS; 0 EN DESCANSO. ROTACIÓN AUTOMÁTICA EN 0 SECTORES. SECTORES SOSTENIDOS: PN ESTABLECIDO 75 % · DF "
                        + "ESTABLECIDO 75 % · HC ESTABLECIDO 75 % · ZI ESTABLECIDO 75 % · AD ESTABLECIDO 75 % · CE ESTABLECIDO 75 %. BONIFICACIÓN MEDIA 75 %; DESDE EL ENLACE "
                        + "206 KG DE CHATARRA DE ZI. ALERTAS: SIN ALERTAS ABIERTAS. JEFATURA DE OPERACIONES: FRENTE ESTABLE (ÍNDICE 0), 4 PROPUESTAS PENDIENTES.",
                }, said);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        /// <summary>
        /// 0.0.96: con el mantenimiento automático de CE suspendido y la amenaza multiplicada por 6, el primer parte de
        /// cada clase dice palabra por palabra lo que decía su concatenación: la posición de tiro y el obstáculo
        /// inutilizados con los zapadores en marcha y con el mantenimiento suspendido, un contacto que deja una posición
        /// fuera de servicio, otro sin daños, la infiltración por un acceso sin posiciones en servicio y el parte de
        /// situación con una sola plaza sin cubrir.
        /// </summary>
        [Test]
        public void TheDisabledPositionsSayWhatTheyLoseAndWhoRepairsThemWordForWord()
        {
            var sink = new ListLogSink();
            _game.Log.AddSink(sink);
            Link();
            string ce = _perimeter.Sectors.First(x => x.Callsign == "CE").Sector.Id;
            Assert.AreEqual(PerimeterResult.Done, Run(new SetAutoRepairCommand(ce, false)).Result);
            Threat(6);
            var seen = new System.Collections.Generic.HashSet<string>();
            var said = new System.Collections.Generic.List<string>();
            for (int i = 0; i < 4 * 24 * 60 && seen.Count < 8; i++)
            {
                int before = sink.Entries.Count;
                Minutes(1);
                foreach (LogEntry e in sink.Entries.Skip(before))
                {
                    string m = e.Message;
                    if (e.Origin != PerimeterState.Callsign) continue;
                    string kind;
                    if (m.Contains(": POSICIÓN INUTILIZADA: ")) kind = (m.Contains(" PIERDE SU OBSTÁCULO") ? "obstáculo" : m.Contains(" PIERDE SU VIGILANCIA") ? "vigilancia" : "tiro") + (m.Contains("SUSPENDIDO") ? " suspendido" : string.Empty);
                    else if (m.StartsWith("PARTE DE SITUACIÓN DEL PERÍMETRO: ", StringComparison.Ordinal) && m.Contains(" 1 PLAZA SIN CUBRIR, ")) kind = "situación con una plaza";
                    else if (m.Contains(", ACCESO SIN POSICIONES EN SERVICIO. ")) kind = "sin posiciones";
                    else if (m.Contains(". DAÑOS: SIN DAÑOS")) kind = "sin daños";
                    else if (m.Contains(". DAÑOS: ") && m.Contains(" FUERA DE SERVICIO")) kind = "fuera de servicio";
                    else continue;
                    if (seen.Add(kind)) said.Add(e.Precedence + " · " + m);
                }
            }

            CollectionAssert.AreEqual(new[]
            {
                "Priority · ZI: POSICIÓN INUTILIZADA: PARAPETO DEL PUENTE DEL CANAL. CANAL DE DESAGÜE PIERDE UNA POSICIÓN DE TIRO. LOS ZAPADORES LA REPARAN EN CUANTO "
                    + "QUEDEN LIBRES.",
                "Routine · ZI: CONTACTO A CORTA DISTANCIA EN CANAL DE DESAGÜE. MASA DE 20 CAMINANTES ABATIDO. DAÑOS: PARAPETO DEL PUENTE DEL CANAL FUERA DE SERVICIO.",
                "Priority · CE: POSICIÓN INUTILIZADA: ALAMBRADA DEL TRAMO NORTE. TRAMO NORTE DESCUBIERTO PIERDE SU OBSTÁCULO. MANTENIMIENTO AUTOMÁTICO SUSPENDIDO: "
                    + "ORDENE SU REPARACIÓN.",
                "Priority · CE: INFILTRACIÓN POR TRAMO NORTE DESCUBIERTO, ACCESO SIN POSICIONES EN SERVICIO. MASA DE 32 CAMINANTES ABATIDO EN EL INTERIOR DEL SECTOR. "
                    + "DAÑOS: TRINCHERA DEL CAMINO DE RONDA 84 %, BÚNKER DE LA ESCLUSA 76 %, PARAPETO DE LA ESCOMBRERA 27 %. BAJAS: CBO. 1.º CALVO HERNÁNDEZ, S. (JEFE DE "
                    + "EQUIPO DE FUS-4/CE) MUERTO. CONTROL DEL INTERIOR 80 % (−20 %).",
                "Priority · CE: POSICIÓN INUTILIZADA: PARAPETO DE LA ESCOMBRERA. ESCOMBRERA SUR PIERDE UNA POSICIÓN DE TIRO. MANTENIMIENTO AUTOMÁTICO SUSPENDIDO: "
                    + "ORDENE SU REPARACIÓN.",
                "Priority · ZI: POSICIÓN INUTILIZADA: ALAMBRADA DEL POLÍGONO. NAVES DEL POLÍGONO SUR PIERDE SU OBSTÁCULO. LOS ZAPADORES LA REPARAN EN CUANTO QUEDEN "
                    + "LIBRES.",
                "Priority · PN: CONTACTO A CORTA DISTANCIA EN RIBERA OESTE. GRUPO DE 10 CAMINANTES ABATIDO. DAÑOS: SIN DAÑOS. BAJAS: SDO. 1.º CANO GUTIÉRREZ, R. "
                    + "(FUSILERO DE FUS-3/PN) MUERTO.",
                "Routine · PARTE DE SITUACIÓN DEL PERÍMETRO: PN 18 % · DF 0 % · HC 0 % · ZI 0 % · AD 0 % · CE 0 %. EN 12 H: 37 CONTACTOS, 19 A CORTA DISTANCIA, 321 "
                    + "INFECTADOS ABATIDOS. ACCESO MÁS DÉBIL: DF · TRINCHERA FERROVIARIA (0 %). POSICIONES: 32 DE 44 CONSTRUIDAS, 28 INUTILIZADAS; 4 OBRAS EN CURSO. "
                    + "GUARNICIÓN: 21 DE 22 HOMBRES EN POSICIÓN, 1 PLAZA SIN CUBRIR, 54 EN EL PUESTO DE SOCORRO; RESERVA 19. BAJAS DESDE EL ENLACE: 43 MUERTOS, 109 HERIDOS. "
                    + "AMENAZA: FASE 2 DE 5 (GRUPOS EN APROXIMACIÓN); PRÓXIMA NOCHE DE HORDA ESTIMADA: DENTRO DE 4 DÍAS. MUNICIÓN: TODAS LAS ESCUADRAS CON MUNICIÓN NORMAL; "
                    + "GASTO 24 H: 5.56 18 926, 7.62 13 643, 12.7 2 706. ESTADO DE LOS SECTORES: PN ÁMBAR 70 %, CONTROL 62 % · DF CAÍDO · HC CAÍDO · ZI CAÍDO · AD CAÍDO · "
                    + "CE CAÍDO. SECTORES CAÍDOS: DF, 234 INFECTADOS, SIN OPERACIÓN DE RECAPTURA · HC, 300 INFECTADOS, SIN OPERACIÓN DE RECAPTURA · ZI, 324 INFECTADOS, SIN "
                    + "OPERACIÓN DE RECAPTURA · AD, 360 INFECTADOS, SIN OPERACIÓN DE RECAPTURA · CE, 432 INFECTADOS, SIN OPERACIÓN DE RECAPTURA. TIEMPO RESTANTE DE COMBATE: "
                    + "PN SIN LÍMITE. FATIGA DE LA GUARNICIÓN: 0 EN POSICIÓN OPERATIVAS O MEJOR, 0 CANSADAS, 1 AGOTADA, 3 EXTENUADAS; 0 EN DESCANSO. DESDE EL ENLACE 0 "
                    + "RELEVOS, 0 DESCANSOS Y 39 BAJAS POR AGOTAMIENTO. ROTACIÓN AUTOMÁTICA EN 0 SECTORES. SECTORES SOSTENIDOS: PN CONSOLIDADO 70 % · DF CAÍDO · HC CAÍDO · "
                    + "ZI CAÍDO · AD CAÍDO · CE CAÍDO. BONIFICACIÓN MEDIA 12 %; DESDE EL ENLACE 444 KG DE CHATARRA DE ZI Y 2 VIDAS SALVADAS POR LA ATENCIÓN SANITARIA; 5 "
                    + "BONIFICACIONES PERDIDAS POR CAÍDA. ALERTAS: 8 ABIERTAS (Z 6, P 2), 8 SIN ACUSE DE RECIBO. JEFATURA DE OPERACIONES: FRENTE DESBORDADO (ÍNDICE 96), DF "
                    + "EL MÁS COMPROMETIDO (100), 3 PROPUESTAS PENDIENTES.",
            }, said);
        }

        /// <summary>
        /// 0.0.96: el texto del grupo de un contacto se crea una vez por clase y tamaño: los contactos recientes del mismo
        /// grupo guardan la misma cadena, y cada una dice lo que dice <see cref="PerimeterSystem.GroupText"/>.
        /// </summary>
        [Test]
        public void ContactsOfTheSameGroupKeepOneString()
        {
            Link();
            Threat(6);
            int repeated = 0;
            for (int hour = 0; hour < 16; hour++)
            {
                Minutes(60);
                foreach (var same in _perimeter.RecentContacts.GroupBy(c => c.What))
                {
                    PerimeterContact first = same.First();
                    Assert.IsTrue(same.All(c => ReferenceEquals(c.What, first.What)), same.Key);
                    if (same.Count() > 1) repeated++;
                }
            }

            Assert.Greater(repeated, 0, "Algún grupo se repite entre los contactos recientes.");
            Assert.IsTrue(_perimeter.RecentContacts.All(c => c.What.StartsWith("GRUPO DE ", StringComparison.Ordinal) || c.What.StartsWith("MASA DE ", StringComparison.Ordinal)));
        }

        /// <summary>Clase de un parte del mando del perímetro, o null si lo da otro servicio con su indicativo.</summary>
        private static string ReportKind(string m)
        {
            if (m.StartsWith("ENLACE ESTABLECIDO", StringComparison.Ordinal)) return "ENLACE";
            if (m.StartsWith("PARTE DE SITUACIÓN", StringComparison.Ordinal)) return "SITUACIÓN";
            if (m.Contains("HORDA, OLEADA")) return "HORDA";
            if (m.Contains(": INFILTRACIÓN POR ")) return "INFILTRACIÓN";
            if (m.Contains(": CONTACTO A CORTA DISTANCIA EN ")) return m.Contains(". BAJAS: ") ? "CORTA CON BAJAS" : "CORTA";
            if (m.Contains(": CONTACTO EN ")) return "DISTANCIA CON BAJAS";
            if (m.Contains(": POSICIÓN INUTILIZADA: ")) return "INUTILIZADA";
            if (m.Contains(", POR DEBAJO DE LA MITAD DE SU INTEGRIDAD (")) return "MITAD";
            if (m.Contains(": MATERIAL PARA ")) return "MATERIAL";
            if (m.Contains(": POSICIÓN CONSTRUIDA: ")) return "CONSTRUIDA";
            if (m.Contains(": POSICIÓN REPARADA: ")) return "REPARADA";
            if (m.Contains(", POR DEBAJO DEL MÍNIMO. EXPUESTOS")) return "SOLIDEZ PERDIDA";
            if (m.Contains(": SOLIDEZ RECUPERADA (")) return "SOLIDEZ RECUPERADA";
            if (System.Text.RegularExpressions.Regex.IsMatch(m, "^[A-Z]{2}: [A-Z]{3}-[0-9]+/[A-Z]{2}")) return "ALERTA";
            if (System.Text.RegularExpressions.Regex.IsMatch(m, "^[A-Z]{3}-[0-9]+/[A-Z]{2}")) return "ALERTA DE FUEGOS";
            return null;
        }

        // ---------------------------------------------------------------- Guardado

        [Test]
        public void SaveAndLoadKeepThePerimeterWithIdenticalEvolution()
        {
            Link();
            SetAmount(ItemKeys.Scrap, 200);
            SetAmount("cmp.pallet", 10);
            Run(new SetSectorPostureCommand(Hc, SectorPosture.Reinforced));
            Run(new SetAutoRepairCommand("sec.airfield", false));
            Run(new OrderFortificationCommand(ParkTrench));
            Minutes(900);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                TestGames.NoUpkeep(load.Game);
                PerimeterState p = load.Game.Context.Services.Get<PerimeterState>();
                Assert.IsTrue(p.Active);
                Assert.AreEqual(_perimeter.Minute, p.Minute);
                Assert.AreEqual(_perimeter.TotalContacts, p.TotalContacts);
                Assert.AreEqual(_perimeter.TotalWear, p.TotalWear, 1e-9);
                Assert.AreEqual(SectorPosture.Reinforced, p.Find(Hc).Posture);
                Assert.IsFalse(p.Find("sec.airfield").AutoRepair);
                Assert.AreEqual(1.25, load.Game.Context.Modifiers.Factor(StatKeys.SectorUpkeep(Hc)), 1e-12, "La postura se vuelve a publicar al cargar.");
                Assert.AreEqual(_perimeter.ActiveJobs, p.ActiveJobs);
                Assert.AreEqual(_perimeter.RecentContacts.Count, p.RecentContacts.Count);
                Assert.AreEqual(HcSector.Solidity, p.Find(Hc).Solidity, 1e-12);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(1500);
                load.Game.Step(1500L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                Assert.AreEqual(_perimeter.TotalContacts, p.TotalContacts);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        // ---------------------------------------------------------------- Presentación

        [Test]
        public void FrontTabShowsTheSectorsAndQueuesOrders()
        {
            var tabs = new TabsModel();
            tabs.Refresh(_game.Context.Services.Get<UnlockState>());
            Assert.IsFalse(tabs.Get(CommandTab.Front).Available);
            var model = new PerimeterModel();
            model.Refresh(_game);
            Assert.IsFalse(model.Visible);

            Link();
            tabs.Refresh(_game.Context.Services.Get<UnlockState>());
            Assert.IsTrue(tabs.Get(CommandTab.Front).Available);
            Minutes(240);
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            StringAssert.StartsWith("PERÍMETRO: 6 SECTORES", model.StatusText);
            Assert.AreEqual(6, model.Sectors.Count);
            Assert.AreEqual(1, model.Sectors.Count(s => s.Selected));
            int revision = model.StructureRevision;
            model.Select(Hc);
            model.Refresh(_game);
            Assert.AreNotEqual(revision, model.StructureRevision);
            Assert.AreEqual(Hc, model.Selected.Id);
            StringAssert.StartsWith("HC · ", model.Selected.Title);
            StringAssert.Contains("SOLIDEZ", model.Selected.SolidityText);
            StringAssert.Contains("CONTACTO PREVISTO CADA", model.Selected.ThreatText);
            Assert.AreEqual(HcSector.Approaches.Count, model.Approaches.Count);
            Assert.AreEqual(HcSector.Positions.Count, model.Positions.Count);
            PerimeterApproachRow park = model.Approaches.First(a => a.Id == "app.hc.park");
            Assert.IsTrue(park.Breached && park.Weakest);
            PerimeterPositionRow trench = model.Positions.First(p => p.Id == ParkTrench);
            Assert.IsFalse(trench.Built);
            Assert.AreEqual("CONSTRUIR", trench.OrderLabel);
            StringAssert.StartsWith("MATERIAL: ", trench.CostText);

            SetAmount(ItemKeys.Scrap, 0);
            model.Refresh(_game);
            trench = model.Positions.First(p => p.Id == ParkTrench);
            Assert.IsFalse(trench.CanOrder);
            StringAssert.StartsWith("FALTA EN BASE CENTRAL", trench.OrderBlock);
            Assert.IsNull(PerimeterModel.Order(_game, trench));

            SetAmount(ItemKeys.Scrap, 100);
            SetAmount("cmp.pallet", 10);
            model.Refresh(_game);
            trench = model.Positions.First(p => p.Id == ParkTrench);
            Assert.IsTrue(trench.CanOrder, trench.OrderBlock);
            OrderFortificationCommand order = PerimeterModel.Order(_game, trench);
            Assert.IsNotNull(order);
            _game.Step(1);
            Assert.AreEqual(PerimeterResult.Done, order.Result);
            model.Refresh(_game);
            trench = model.Positions.First(p => p.Id == ParkTrench);
            Assert.IsTrue(trench.HasJob && trench.InTransit && trench.CanCancel);
            StringAssert.StartsWith("CONSTRUCCIÓN: MATERIAL EN CAMINO", trench.JobText);

            SetSectorPostureCommand posture = PerimeterModel.SetPosture(_game, model.Selected, SectorPosture.Reinforced);
            Assert.IsNotNull(posture);
            SetAutoRepairCommand auto = PerimeterModel.ToggleAuto(_game, model.Selected);
            _game.Step(1);
            Assert.AreEqual(PerimeterResult.Done, posture.Result);
            Assert.AreEqual(PerimeterResult.Done, auto.Result);
            model.Refresh(_game);
            Assert.AreEqual("ALERTA REFORZADA", model.Selected.PostureText);
            Assert.IsFalse(model.Selected.AutoRepair);
            Assert.IsNull(PerimeterModel.SetPosture(_game, model.Selected, SectorPosture.Reinforced), "Sin cambio no se encola.");
            CancelFortificationCommand cancel = PerimeterModel.Cancel(_game, trench);
            _game.Step(1);
            Assert.IsTrue(cancel.Refunded);
            Assert.Greater(model.Contacts.Count, 0);
            StringAssert.StartsWith("DESDE EL ENLACE: ", model.SummaryText);
        }

        [Test]
        public void FrontRefreshKeepsWhatItComposedUntilSomethingItShowsChanges()
        {
            var model = new PerimeterModel();
            Link();
            Minutes(240);
            model.Select(Hc);
            model.Refresh(_game);
            string status = model.StatusText, summary = model.SummaryText, title = model.Selected.Title;
            string cost = model.Positions.First(p => p.Id == ParkTrench).CostText;
            int composed = model.Compositions;

            // Sin ciclo ni orden de por medio: se conserva lo compuesto (los mismos textos, sin recomponer).
            model.Refresh(_game);
            Assert.AreEqual(composed, model.Compositions, "Sin nada nuevo, no recompone.");
            Assert.AreSame(status, model.StatusText);
            Assert.AreSame(summary, model.SummaryText);
            Assert.AreSame(title, model.Selected.Title);
            Assert.AreSame(cost, model.Positions.First(p => p.Id == ParkTrench).CostText);

            // La selección recompone el detalle.
            string other = model.Sectors.First(r => r.Id != Hc).Id;
            model.Select(other);
            model.Refresh(_game);
            Assert.AreEqual(other, model.Selected.Id);
            model.Select(Hc);
            model.Refresh(_game);
            Assert.AreEqual(Hc, model.Selected.Id);

            // Las existencias de la base central cambian entre minutos: el material que falta para la obra.
            SetAmount(ItemKeys.Scrap, 0);
            model.Refresh(_game);
            StringAssert.StartsWith("FALTA EN BASE CENTRAL", model.Positions.First(p => p.Id == ParkTrench).OrderBlock);

            // Una orden ejecutada en un ciclo entre minutos: la postura del sector.
            Assert.AreNotEqual(0, (_game.CurrentTick + 1) % _tps, "El ciclo de la orden no es de minuto.");
            SetSectorPostureCommand posture = PerimeterModel.SetPosture(_game, model.Selected, SectorPosture.Reinforced);
            _game.Step(1);
            Assert.AreEqual(PerimeterResult.Done, posture.Result);
            model.Refresh(_game);
            Assert.AreEqual("ALERTA REFORZADA", model.Selected.PostureText);

            // El minuto recompone; desde la 0.0.96, lo que dice lo mismo conserva su cadena.
            status = model.StatusText;
            title = model.Selected.Title;
            composed = model.Compositions;
            Minutes(1);
            model.Refresh(_game);
            Assert.AreEqual(composed + 1, model.Compositions, "El minuto recompone.");
            StringAssert.StartsWith("PERÍMETRO: 6 SECTORES", model.StatusText);
            if (model.StatusText == status) Assert.AreSame(status, model.StatusText, "La línea de estado dice lo mismo: la misma cadena.");
            Assert.AreSame(title, model.Selected.Title, "El título del sector no cambia en un minuto.");
            var fresh = new PerimeterModel();
            fresh.Select(model.SelectedId);
            fresh.Refresh(_game);
            PanelTexts.AreEqual(PanelTexts.Of(fresh), PanelTexts.Of(model), "frente recompuesto en el minuto");
        }
    }
}
