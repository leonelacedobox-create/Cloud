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

            // El minuto recompone; desde la 0.0.86, lo que dice lo mismo conserva su cadena.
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
