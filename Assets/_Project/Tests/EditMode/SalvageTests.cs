using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Map;
using Retaguardia.Logistics.Routes;
using Retaguardia.Logistics.Salvage;
using Retaguardia.Logistics.Works;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.38: salvamento en ruta (restos, equipos de recuperación, trampas, saqueo y política de salida).</summary>
    public sealed class SalvageTests
    {
        private GameManager _game;
        private RouteNetworkState _network;
        private SalvageState _salvage;
        private EconomyState _eco;
        private GameCatalog _catalog;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _network = _game.Context.Services.Get<RouteNetworkState>();
            _salvage = _game.Context.Services.Get<SalvageState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private void Grant(string unlock) => _game.Context.Services.Get<UnlockState>().GrantSilently(unlock);

        private void Minutes(int minutes) => _game.Step((long)minutes * _tps);

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private void Modifier(string stat, ModifierKind kind, double value) =>
            _game.Context.Modifiers.SetSource("test." + stat, new[] { new StatModifier(stat, kind, value) });

        private void Ready()
        {
            Grant(RouteNetworkState.Unlock);
            Grant(SalvageState.Unlock);
            Minutes(1);
        }

        private bool Logged(string text) => _game.Log.FindLatestContaining(text).IsValid;

        private double Stock(string key) => _eco.Base.Get(_catalog.Items.Require(key));

        private void Empty(string key) => _eco.Base.SetAmount(_catalog.Items.Require(key), 0);

        private void Until(Func<bool> condition, int maxMinutes, string what)
        {
            for (int i = 0; i < maxMinutes; i++)
            {
                if (condition()) return;
                Minutes(1);
            }

            Assert.IsTrue(condition(), what);
        }

        /// <summary>Restos registrados con o sin trampa (repite el registro hasta obtenerlo).</summary>
        private SalvageSite Site(SalvageSource source, string edge, double at, bool trapped, List<ConvoyLoad> cargo = null)
        {
            for (int i = 0; i < 200; i++)
            {
                SalvageSite s = SalvageSites.Record(_game.Context, source, _network.Edge(edge), at, "PRUEBA", cargo);
                Assert.IsNotNull(s, "Restos registrados.");
                if (s.Trapped == trapped) return s;
                Assert.IsTrue(Run(new DiscardSalvageCommand(s.Number)).Succeeded);
            }

            Assert.Fail("No se obtuvieron restos con trampa = " + trapped);
            return null;
        }

        private static InMemoryCatalogSource ProjectCopy() => new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));

        private static string Rejects(Action<JsonArray> change)
        {
            InMemoryCatalogSource src = ProjectCopy();
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Salvage));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.Salvage, JsonWriter.Write(doc));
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

            throw new ArgumentException(id);
        }

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void CatalogDefinesOneKindPerSourceAndTheValidatorRejectsInconsistencies()
        {
            Assert.AreEqual(4, _catalog.SalvageKinds.Count);
            foreach (SalvageSource source in Enum.GetValues(typeof(SalvageSource)))
            {
                SalvageKindDefinition kind = _catalog.SalvageKindOf(source);
                Assert.IsNotNull(kind, source.ToString());
                Assert.AreEqual(source, kind.Source);
                Assert.Greater(kind.LifetimeHours, 0);
            }

            Assert.AreEqual(0.5, _catalog.SalvageKindOf(SalvageSource.Ambush).CargoFraction, 1e-9);
            Assert.AreEqual(0, _catalog.SalvageKindOf(SalvageSource.Finding).TrapChance, 1e-9, "La traza de obra ya está batida por los zapadores.");
            StringAssert.Contains("4 CLASES DE RESTOS EN RUTA", _catalog.Summary());
            Assert.IsTrue(_catalog.Unlocks.Contains(SalvageState.Unlock));
            foreach (string id in new[] { "upg.salvage.team", "upg.salvage.crane", "upg.salvage.eod" }) Assert.IsTrue(_catalog.Upgrades.Contains(id), id);

            StringAssert.Contains("ya lo define", Rejects(e => Entry(e, "slv.finding").Set("source", "Wreck")));
            StringAssert.Contains("solo la carga dispersa", Rejects(e => Entry(e, "slv.wreck").Set("cargoFraction", 0.3)));
            StringAssert.Contains("máximo menor que el mínimo", Rejects(e => ((JsonObject)Entry(e, "slv.abandoned").GetArray("contents")[0]).Set("min", 999)));
            StringAssert.Contains("artículo repetido", Rejects(e => ((JsonObject)Entry(e, "slv.wreck").GetArray("contents")[1]).Set("item", "res.scrap")));
            StringAssert.Contains("fracción recuperable", Rejects(e => Entry(e, "slv.cargo").Set("cargoFraction", 0)));
        }

        // ---------------------------------------------------------------- Autorización y ganchos

        [Test]
        public void AuthorizedAfterTwoAmbushesAndHooksAreInertBefore()
        {
            Grant(RouteNetworkState.Unlock);
            Minutes(1);
            Assert.IsNull(SalvageSites.Record(_game.Context, SalvageSource.Wreck, _network.Edge("rt.bridge"), 0.5, "PRUEBA"), "Sin autorización no se registran restos.");
            Assert.IsFalse(SalvageSystem.IsUnlocked(_game.Context));
            _game.Context.Counters.Add(LogisticsCounters.ConvoyAmbushes, 2);
            Until(() => SalvageSystem.IsUnlocked(_game.Context), 30, "Dos emboscadas autorizan el salvamento.");
            Minutes(2);
            Assert.IsTrue(_salvage.Announced);
            Assert.IsTrue(Logged("SALVAMENTO EN RUTA EN SERVICIO: 1 EQUIPO DE RECUPERACIÓN"));
            Assert.AreEqual(1, _salvage.Teams.Count);
            Assert.AreEqual(SalvageTeamPhase.Idle, _salvage.Teams[0].Phase);
        }

        [Test]
        public void ClearingAWreckBlockLeavesTheWreckWhereTheBlockWas()
        {
            Ready();
            Assert.IsTrue(RouteIncidents.Block(_game.Context, _network, _network.Edge("rt.a3"), 30, RouteNetworkState.WreckCause, 0.3));
            Assert.AreEqual(0.3, _network.Edge("rt.a3").BlockAt, 1e-9);
            Until(() => _network.Edge("rt.a3").Status != RouteStatus.Blocked, 600, "Los zapadores despejan el corte.");
            SalvageSite site = _salvage.Sites.Single();
            Assert.AreEqual(SalvageSource.Wreck, site.Kind.Source);
            Assert.AreEqual(0.3, site.At, 1e-9);
            Assert.AreEqual("APARTADOS AL DESPEJAR EL CORTE", site.Origin);
            Assert.GreaterOrEqual(site.InitialKg, 180);
            Assert.IsTrue(Logged("RESTOS EN RUTA N.º " + site.Number + ": RESTOS CALCINADOS DE CONVOY EN AUTOVÍA A-3") || Logged("RESTOS EN RUTA N.º " + site.Number));
            MapIncident mark = _game.Context.Services.Get<MapIncidentLog>().Incidents.Last(i => i.Kind == MapIncidentKind.Salvage);
            Assert.AreEqual("rt.a3", mark.EdgeId);
            Assert.AreEqual("RESTOS EN RUTA", MapIncidents.Label(MapIncidentKind.Salvage));
            Assert.AreEqual("TRAMPA EXPLOSIVA", MapIncidents.Label(MapIncidentKind.Trap));
            Assert.AreEqual("ATAQUE A RECUPERACIÓN", MapIncidents.Label(MapIncidentKind.SalvageAttack));
            Assert.AreEqual("ATAQUE A OBRA", MapIncidents.Label(MapIncidentKind.WorksAttack));

            // Un corte por derrumbe no deja nada que recuperar.
            Assert.IsTrue(RouteIncidents.Block(_game.Context, _network, _network.Edge("rt.n2"), 30, 1, 0.5));
            Until(() => _network.Edge("rt.n2").Status != RouteStatus.Blocked, 600, "Segundo corte despejado.");
            Assert.AreEqual(1, _salvage.Sites.Count);
        }

        [Test]
        public void AmbushCargoKeepsItsRecoverableFractionInWholeUnits()
        {
            Ready();
            var lost = new List<ConvoyLoad>
            {
                new ConvoyLoad(_catalog.Items.Require("plt.762"), 3),
                new ConvoyLoad(_catalog.Items.Require(ItemKeys.Fuel), 41),
            };
            SalvageSite site = Site(SalvageSource.Ambush, "rt.bridge", 0.5, false, lost);
            Assert.AreEqual(1, site.Contents.First(l => l.Item == _catalog.Items.Require("plt.762")).Amount, 1e-9, "La mitad de 3 palés: 1 entero.");
            Assert.AreEqual(20.5, site.Contents.First(l => l.Item == _catalog.Items.Require(ItemKeys.Fuel)).Amount, 1e-9, "El combustible a granel por décimas.");
            Assert.IsTrue(_salvage.HasCargo(site));
            StringAssert.Contains("CARGA DISPERSA", site.Title);
        }

        // ---------------------------------------------------------------- Salida, carga y entrega

        [Test]
        public void TeamTravelsLoadsReturnsAndDeliversToBaseCentral()
        {
            Ready();
            Empty(ItemKeys.Scrap);
            Empty(ItemKeys.SpareParts);
            SalvageSite site = Site(SalvageSource.Wreck, "rt.bridge", 0.5, false);
            double scrap = site.Contents.Where(l => l.Item == _catalog.Items.Require(ItemKeys.Scrap)).Sum(l => l.Amount);
            double parts = site.Contents.Where(l => l.Item == _catalog.Items.Require(ItemKeys.SpareParts)).Sum(l => l.Amount);
            SalvageItinerary route = SalvageSites.Plan(_network, site);
            Assert.IsNotNull(route);
            Assert.AreEqual("DIN", route.Approach.Callsign, "Se entra por el depósito norte.");
            Assert.AreEqual(14, route.Km, 1e-9, "10 km de la N-1 y 4 km de la ruta del puente.");

            DispatchSalvageCommand cmd = Run(new DispatchSalvageCommand(site.Number));
            Assert.AreEqual(SalvageOrderResult.Done, cmd.Result, cmd.Detail);
            StringAssert.Contains("RECUPERACIÓN-1 SALE HACIA", cmd.Detail);
            SalvageTeam team = _salvage.Teams[0];
            Assert.AreEqual(SalvageTeamPhase.Outbound, team.Phase);
            Assert.AreEqual(team.Index, site.Team);
            Assert.AreEqual(SalvageOrderResult.NoChange, Run(new DispatchSalvageCommand(site.Number)).Result, "Ya va un equipo.");

            Until(() => team.Phase == SalvageTeamPhase.Working, 120, "Llega a los restos.");
            Assert.IsTrue(Logged("ASEGURA LA ZONA Y CARGA"));
            Until(() => team.Phase == SalvageTeamPhase.Return, 240, "Termina de cargar.");
            Assert.IsTrue(Logged("RESTOS RECUPERADOS POR COMPLETO"));
            Assert.AreEqual(0, _salvage.Sites.Count, "Restos cargados por completo.");
            Until(() => team.Phase == SalvageTeamPhase.Idle, 240, "Vuelve a Base Central.");
            // Más la chatarra que la Zona Industrial sostenida entrega cada hora a Base Central (0.0.51).
            Assert.AreEqual(scrap + _game.Context.Services.Get<Retaguardia.Combat.Strategic.StrategicState>().DeliveredOf(_catalog.Items.Require(ItemKeys.Scrap)), Stock(ItemKeys.Scrap), 1e-9);
            Assert.AreEqual(parts, Stock(ItemKeys.SpareParts), 1e-9);
            Assert.AreEqual(1, _salvage.TotalMissions);
            Assert.AreEqual(scrap * 1 + parts * 4, _salvage.TotalRecoveredKg, 1e-6);
            Assert.AreEqual(_salvage.TotalRecoveredKg, _game.Context.Counters.Get(LogisticsCounters.SalvageKg), 1e-6);
            Assert.IsTrue(Logged("RECUPERACIÓN-1 EN BASE CENTRAL TRAS"));
        }

        [Test]
        public void CapacityLimitsTheLoadAndCargoGoesFirst()
        {
            Ready();
            var lost = new List<ConvoyLoad> { new ConvoyLoad(_catalog.Items.Require("plt.762"), 12) };
            SalvageSite site = Site(SalvageSource.Ambush, "rt.n1", 0.5, false, lost);
            Assert.AreEqual(6, site.Contents.First(l => l.Item == _catalog.Items.Require("plt.762")).Amount, 1e-9);
            Assert.AreEqual(1200, SalvageSites.CapacityKg(_game.Context), 1e-9);
            Assert.AreEqual(SalvageOrderResult.Done, Run(new DispatchSalvageCommand(site.Number)).Result);
            SalvageTeam team = _salvage.Teams[0];
            Until(() => team.Phase == SalvageTeamPhase.Return, 400, "Carga lo que cabe.");
            Assert.AreEqual(4, team.Load.First(l => l.Item == _catalog.Items.Require("plt.762")).Amount, 1e-9, "Cuatro palés de 288 kg caben en 1200 kg.");
            Assert.IsFalse(team.Load.Any(l => l.Item == _catalog.Items.Require(ItemKeys.Scrap)) && _salvage.Kg(team.Load) > 1200, "Nunca más de la capacidad.");
            Assert.LessOrEqual(_salvage.Kg(team.Load), 1200 + 1e-9);
            Assert.AreEqual(1, _salvage.Sites.Count, "Queda carga para otra salida.");
            Assert.AreEqual(2, site.Contents.First(l => l.Item == _catalog.Items.Require("plt.762")).Amount, 1e-9);
            Assert.AreEqual(0, site.Team, "Los restos quedan libres para otra salida.");
            Assert.IsTrue(Logged("PARA OTRA SALIDA"));
        }

        [Test]
        public void RecallBringsTheTeamBackWithoutLoadAndFreesTheSite()
        {
            Ready();
            SalvageSite site = Site(SalvageSource.Abandoned, "rt.station", 0.6, false);
            Assert.AreEqual(SalvageOrderResult.Done, Run(new DispatchSalvageCommand(site.Number)).Result);
            SalvageTeam team = _salvage.Teams[0];
            Minutes(8);
            Assert.AreEqual(SalvageTeamPhase.Outbound, team.Phase);
            RecallSalvageCommand recall = Run(new RecallSalvageCommand(1));
            Assert.AreEqual(SalvageOrderResult.Done, recall.Result);
            StringAssert.Contains("RECIBE ORDEN DE REPLIEGUE", recall.Detail);
            Assert.AreEqual(SalvageTeamPhase.Return, team.Phase);
            Assert.AreEqual(0, site.Team);
            Assert.AreEqual(SalvageOrderResult.NoChange, Run(new RecallSalvageCommand(1)).Result, "Ya regresa.");
            Until(() => team.Phase == SalvageTeamPhase.Idle, 60, "De vuelta en Base Central.");
            Assert.AreEqual(0, _salvage.TotalRecoveredKg);
            Assert.IsTrue(Logged("EN BASE CENTRAL TRAS") && Logged("SIN CARGA"));
            Assert.AreEqual(SalvageOrderResult.Invalid, Run(new RecallSalvageCommand(9)).Result);
        }

        [Test]
        public void TeamWaitsOnACutRouteAndCarriesOnWhenCleared()
        {
            Ready();
            SalvageSite site = Site(SalvageSource.Wreck, "rt.bridge", 0.5, false);
            Assert.AreEqual(SalvageOrderResult.Done, Run(new DispatchSalvageCommand(site.Number)).Result);
            SalvageTeam team = _salvage.Teams[0];
            Assert.IsTrue(RouteIncidents.Block(_game.Context, _network, _network.Edge("rt.n1"), 90, 1, 0.8));
            Minutes(3);
            Assert.IsTrue(team.RouteCut, "La N-1 cortada detiene al equipo.");
            Assert.IsTrue(Logged("RECUPERACIÓN-1 DETENIDO"));
            double km = team.LegKm;
            Minutes(5);
            Assert.AreEqual(km, team.LegKm, 1e-12, "No avanza con la ruta cortada.");
            Until(() => !team.RouteCut, 600, "Corte despejado.");
            Until(() => team.Phase == SalvageTeamPhase.Working, 120, "Sigue hasta los restos.");

            // Sin itinerario: la ruta de los restos cortada.
            SalvageSite other = Site(SalvageSource.Abandoned, "rt.hospital", 0.5, false);
            Assert.IsTrue(RouteIncidents.Block(_game.Context, _network, _network.Edge("rt.hospital"), 600, 1, 0.2));
            Assert.IsNull(SalvageSites.Plan(_network, other));
        }

        // ---------------------------------------------------------------- Trampas

        [Test]
        public void UndetectedTrapDestroysHalfTheSiteAndSidelinesTheTeam()
        {
            Ready();
            Modifier(StatKeys.SalvageEod, ModifierKind.Add, -1);
            Minutes(1);
            Assert.AreEqual(0, SalvageSites.Detection(_game.Context), 1e-9);
            SalvageSite site = Site(SalvageSource.Ambush, "rt.n1", 0.4, true, new List<ConvoyLoad> { new ConvoyLoad(_catalog.Items.Require("plt.556"), 4) });
            double before = _salvage.Kg(site.Contents);
            Assert.AreEqual(SalvageOrderResult.Done, Run(new DispatchSalvageCommand(site.Number)).Result);
            SalvageTeam team = _salvage.Teams[0];
            Until(() => team.Phase == SalvageTeamPhase.Return, 120, "La trampa estalla al llegar.");
            Assert.AreEqual(1, _salvage.TotalTraps);
            Assert.IsTrue(team.Casualties);
            Assert.AreEqual(0, team.Load.Count, "Se repliega sin carga.");
            Assert.IsFalse(site.Trapped);
            Assert.Less(_salvage.Kg(site.Contents), before * 0.55);
            Assert.IsTrue(Logged("TRAMPA EXPLOSIVA EN"));
            Assert.AreEqual(MapIncidentKind.Trap, _game.Context.Services.Get<MapIncidentLog>().Incidents.Last().Kind);
            Until(() => team.Phase == SalvageTeamPhase.Recovering, 120, "Regresa con bajas.");
            Assert.AreEqual(SalvageOrderResult.NoTeam, Run(new DispatchSalvageCommand(site.Number)).Result, "Sin equipo disponible mientras repone bajas.");
            Minutes(SalvageState.TrapRecoverMinutes);
            Assert.AreEqual(SalvageTeamPhase.Idle, team.Phase);
            Assert.IsTrue(Logged("REPONE SUS BAJAS"));
            Assert.AreEqual(SalvageOrderResult.Done, Run(new DispatchSalvageCommand(site.Number)).Result, "La trampa ya estalló: los restos son seguros.");
        }

        [Test]
        public void DetectedTrapIsDefusedAndOnlyDelaysTheLoad()
        {
            Ready();
            Modifier(StatKeys.SalvageEod, ModifierKind.Add, 0.6);
            Minutes(1);
            Assert.AreEqual(1, SalvageSites.Detection(_game.Context), 1e-9);
            SalvageSite site = Site(SalvageSource.Ambush, "rt.n1", 0.4, true);
            Assert.AreEqual(SalvageOrderResult.Done, Run(new DispatchSalvageCommand(site.Number)).Result);
            SalvageTeam team = _salvage.Teams[0];
            Until(() => team.Phase == SalvageTeamPhase.Working, 120, "Llega a los restos.");
            Assert.IsTrue(site.Defused);
            Assert.AreEqual(1, _salvage.TotalDefused);
            Assert.AreEqual(SalvageSites.WorkMinutes(_game.Context, _salvage, site) + SalvageState.DefuseMinutes, team.WorkTotal, 1e-9);
            Assert.IsTrue(Logged("LA DESACTIVA"));
            Until(() => team.Phase == SalvageTeamPhase.Idle, 400, "Vuelve con la carga.");
            Assert.Greater(_salvage.TotalRecoveredKg, 0);
            Assert.AreEqual(0, _salvage.TotalTraps);
        }

        // ---------------------------------------------------------------- Saqueo y hallazgos

        [Test]
        public void SitesAreLootedFasterUnderHostileActivityAndExpire()
        {
            Ready();
            SalvageSite quiet = Site(SalvageSource.Wreck, "rt.n2", 0.5, false);
            SalvageSite hot = Site(SalvageSource.Wreck, "rt.airfield", 0.5, false);
            _network.RaiseActivity(_network.Edge("rt.airfield"), 0.9);
            double q0 = _salvage.Kg(quiet.Contents);
            double h0 = _salvage.Kg(hot.Contents);
            Until(() => quiet.LootedKg > 0, 61, "Saqueo horario.");
            Minutes(240);
            double quietLoss = quiet.LootedKg / q0;
            double hotLoss = hot.LootedKg / h0;
            Assert.Greater(hotLoss, quietLoss * 1.5, "La actividad hostil acelera el saqueo.");
            Assert.AreEqual(quiet.LootedKg, q0 - _salvage.Kg(quiet.Contents), 1e-6);
            Until(() => !_salvage.Sites.Contains(quiet), (int)(quiet.Kind.LifetimeHours * 60) + 61, "Caducan.");
            Assert.IsTrue(Logged("SAQUEADOS: PERDIDAS"));
            Assert.GreaterOrEqual(_salvage.TotalExpired, 1);
            Assert.Greater(_game.Context.Counters.Get(LogisticsCounters.SalvageLootedKg), 0);
        }

        [Test]
        public void PatrolsFindAbandonedVehiclesOnQuietRoutes()
        {
            Ready();
            Minutes(60 * 24 * 6);
            Assert.Greater(_salvage.TotalSites, 0, "En seis días las patrullas localizan vehículos abandonados.");
            Assert.IsTrue(Logged("LOCALIZADOS POR LAS PATRULLAS DE RUTA"));
            Assert.IsTrue(Logged("PARTE DE SALVAMENTO EN RUTA"));
        }

        [Test]
        public void ReconFindingOfBurntVehiclesLeavesSalvage()
        {
            // Con varias semillas, hasta que un reconocimiento de obra encuentre vehículos calcinados.
            for (ulong seed = 1; seed <= 12; seed++)
            {
                GameManager game = GameComposition.CreateGame(TestGames.Config(seed));
                try
                {
                    game.Start();
                    UnlockState unlocks = game.Context.Services.Get<UnlockState>();
                    unlocks.GrantSilently(RouteNetworkState.Unlock);
                    unlocks.GrantSilently(SalvageState.Unlock);
                    unlocks.GrantSilently(RoadWorksState.Unlock);
                    game.Context.Modifiers.SetSource("test.works", new[]
                    {
                        new StatModifier(StatKeys.RoadWorksSpeed, ModifierKind.Percent, 20),
                        new StatModifier(StatKeys.LogisticsEngineers, ModifierKind.Add, 3),
                    });
                    game.Step(2L * _tps);
                    EconomyState eco = game.Context.Services.Get<EconomyState>();
                    RoadWorksState works = game.Context.Services.Get<RoadWorksState>();
                    SalvageState salvage = game.Context.Services.Get<SalvageState>();
                    foreach (RoadWork w in works.Works.Where(x => x.Definition.ReconHours > 0 && x.Definition.Requires == null))
                    {
                        for (int k = 0; k < w.Definition.Cost.Count; k++)
                        {
                            ItemAmount a = w.Definition.Cost[k];
                            if (eco.Base.Capacity(a.Item) < a.Amount) eco.Base.SetCapacity(a.Item, a.Amount);
                            eco.Base.SetAmount(a.Item, a.Amount);
                        }

                        game.Enqueue(new OrderRoadWorkCommand(w.Definition.Id));
                        game.Step(1);
                    }

                    for (int i = 0; i < 48 && !works.Works.Any(w => w.ReconDone && w.Finding == RoadWorksState.WreckFinding && w.Extra > 0); i++) game.Step(60L * _tps);
                    RoadWork found = works.Works.FirstOrDefault(w => w.ReconDone && w.Finding == RoadWorksState.WreckFinding && w.Extra > 0);
                    if (found == null) continue;
                    SalvageSite site = salvage.Sites.FirstOrDefault(s => s.Kind.Source == SalvageSource.Finding)
                        ?? throw new AssertionException("El hallazgo de vehículos calcinados deja restos de obra (semilla " + seed + ").");
                    Assert.AreEqual(found.Definition.Route.Id, site.Edge.Definition.Id);
                    Assert.AreEqual("APARTADOS POR " + found.Name, site.Origin);
                    Assert.IsFalse(site.Trapped, "La traza de obra no tiene trampas.");
                    Assert.Greater(site.Contents.First(l => l.Item == game.Context.Services.Get<GameCatalog>().Items.Require(ItemKeys.Scrap)).Amount, 0);
                    return;
                }
                finally
                {
                    game.Dispose();
                }
            }

            Assert.Fail("Ningún reconocimiento encontró vehículos calcinados en 12 semillas.");
        }

        // ---------------------------------------------------------------- Ataques

        [Test]
        public void HighRiskRoutesBringAttacksOnTheTeams()
        {
            Ready();
            Modifier(StatKeys.LogisticsRisk, ModifierKind.Percent, 20);
            Minutes(1);
            SalvageSite site = Site(SalvageSource.Wreck, "rt.salt_flats", 0.5, false);
            Assert.IsTrue(Run(new DispatchSalvageCommand(site.Number)).Succeeded);
            Until(() => _salvage.TotalAttacks > 0, 600, "Un ataque contra el equipo.");
            Assert.IsTrue(Logged("ATAQUE CONTRA RECUPERACIÓN-1"));
            Assert.Greater(_network.Edge("rt.salt_flats").Activity, 0);
            Assert.AreEqual(MapIncidentKind.SalvageAttack, _game.Context.Services.Get<MapIncidentLog>().Incidents.Last(i => i.Kind == MapIncidentKind.SalvageAttack).Kind);
            Assert.Greater(_salvage.Teams[0].HaltUntil, 0);
            Assert.AreEqual(_salvage.TotalAttacks, _game.Context.Counters.Get(LogisticsCounters.SalvageAttacks), 1e-9);
        }

        // ---------------------------------------------------------------- Política y mejoras

        [Test]
        public void EstimateGivesThePlannedHoursAndRiskForEverySiteAndNetworkState()
        {
            // 0.0.96: la salida automática puntúa con Estimate, sin componer el itinerario, y el panel lo escribe con
            // ella. Las horas, el riesgo, los km y el acceso deben ser exactamente los del itinerario que compone Plan.
            Ready();
            Action check = () =>
            {
                int planned = 0;
                foreach (RouteEdgeState edge in _network.Edges)
                {
                    foreach (double at in new[] { 0.1, 0.5, 0.9 })
                    {
                        SalvageSite site = SalvageSites.Record(_game.Context, SalvageSource.Abandoned, edge, at, "PRUEBA");
                        if (site == null) continue;
                        SalvageItinerary route = SalvageSites.Plan(_network, site);
                        double hours, risk;
                        string what = edge.Definition.Id + " " + at;
                        Assert.AreEqual(route != null, SalvageSites.Estimate(_network, site, out hours, out risk), what);
                        Assert.AreEqual(route != null, SalvageSites.Estimate(_network, site, out double h2, out double r2, out double km, out RouteNodeDefinition approach), what);
                        if (route != null)
                        {
                            planned++;
                            Assert.AreEqual(route.Hours, hours, 0, what);
                            Assert.AreEqual(route.MaxRisk, risk, 0, what);
                            // El panel escribe con la estimación: los km y el acceso, también exactos (0.0.96).
                            Assert.AreEqual(route.Hours, h2, 0, what);
                            Assert.AreEqual(route.MaxRisk, r2, 0, what);
                            Assert.AreEqual(route.Km, km, 0, what);
                            Assert.AreSame(route.Approach, approach, what);
                        }
                        else
                        {
                            Assert.IsNull(approach, what);
                        }

                        Assert.IsTrue(Run(new DiscardSalvageCommand(site.Number)).Succeeded, what);
                    }
                }

                Assert.Greater(planned, 20);
            };

            check();
            // Desvíos, firme dañado, actividad hostil y otra marcha: cambian caminos, horas y riesgo.
            Assert.IsTrue(RouteIncidents.Block(_game.Context, _network, _network.Edge("rt.n1"), 600, 1));
            Assert.IsTrue(RouteIncidents.Degrade(_game.Context, _network, _network.Edge("rt.bridge"), 600, 0));
            _network.RaiseActivity(_network.Edge("rt.a3"), 0.6);
            Modifier(StatKeys.LogisticsSpeed, ModifierKind.Percent, -0.3);
            Minutes(1);
            check();

            // Actividad máxima en el camino más rápido a cada puesto: el más seguro se desvía, y la
            // estimación sigue el criterio del itinerario (el más rápido).
            Func<OutpostLink, RouteCriterion, string> path = (link, criterion) =>
                RoutePlanner.Plan(_network, _network.Base, link.Node, SalvageState.TeamKmh, criterion).Path;
            foreach (OutpostLink link in _network.Outposts)
            {
                RoutePlan fast = RoutePlanner.Plan(_network, _network.Base, link.Node, SalvageState.TeamKmh, RouteCriterion.Fastest);
                foreach (RouteEdgeState e in fast.Legs) _network.RaiseActivity(e, 1);
            }

            Assert.IsTrue(_network.Outposts.Any(l => path(l, RouteCriterion.Fastest) != path(l, RouteCriterion.Safest)), "Algún puesto con desvío por riesgo.");
            check();
        }

        [Test]
        public void PolicyDispatchesIdleTeamsToTheBestSites()
        {
            Ready();
            SalvageSite small = Site(SalvageSource.Ambush, "rt.n1", 0.5, false);
            Assert.Less(_salvage.Kg(small.Contents), SalvageState.ValuableKg);
            Assert.IsFalse(_salvage.HasCargo(small));
            Minutes(20);
            Assert.AreEqual(SalvageTeamPhase.Idle, _salvage.Teams[0].Phase, "Política manual: no sale nadie.");
            Assert.AreEqual(SalvageOrderResult.Done, Run(new SetSalvagePolicyCommand(SalvagePolicy.Valuable)).Result);
            Assert.AreEqual(SalvageOrderResult.NoChange, Run(new SetSalvagePolicyCommand(SalvagePolicy.Valuable)).Result);
            Minutes(20);
            Assert.AreEqual(SalvageTeamPhase.Idle, _salvage.Teams[0].Phase, "Restos menores sin carga: no los recoge CARGA Y RESTOS MAYORES.");
            SalvageSite cargo = Site(SalvageSource.Ambush, "rt.a3", 0.5, false, new List<ConvoyLoad> { new ConvoyLoad(_catalog.Items.Require("box.762"), 10) });
            Minutes(11);
            Assert.AreEqual(cargo.Number, _salvage.Teams[0].Site, "Sale a por la carga dispersa.");
            Assert.IsTrue(Logged("SALIDA AUTOMÁTICA (CARGA Y RESTOS MAYORES)"));
            Run(new SetSalvagePolicyCommand(SalvagePolicy.All));
            Until(() => small.Team != 0 || !_salvage.Sites.Contains(small), 600, "Con TODO RESTO ACCESIBLE también salen a por los menores.");
        }

        [Test]
        public void UpgradesAddTeamsCapacityAndBombDisposal()
        {
            Ready();
            _eco.Base.SetCapacity(_catalog.Items.Require(ItemKeys.Scrap), 50000);
            _eco.Base.SetAmount(_catalog.Items.Require(ItemKeys.Scrap), 50000);
            foreach (string key in new[] { ItemKeys.SpareParts, ItemKeys.Fuel, ItemKeys.Explosive })
            {
                _eco.Base.SetCapacity(_catalog.Items.Require(key), 5000);
                _eco.Base.SetAmount(_catalog.Items.Require(key), 5000);
            }

            foreach (string id in new[] { "upg.salvage.team", "upg.salvage.crane", "upg.salvage.eod" })
            {
                // Cada compra cambia los modificadores y recorta existencias al tick siguiente: se repone antes de cada una.
                _game.Step(1);
                foreach (string key in new[] { ItemKeys.Scrap, ItemKeys.SpareParts, ItemKeys.Fuel, ItemKeys.Explosive })
                {
                    _eco.Base.SetCapacity(_catalog.Items.Require(key), 5000);
                    _eco.Base.SetAmount(_catalog.Items.Require(key), 5000);
                }

                var buy = Run(new Progression.Upgrades.PurchaseUpgradeCommand(id));
                Assert.IsTrue(buy.Succeeded, id + ": " + buy.Status);
            }

            Minutes(2);
            Assert.AreEqual(2, _salvage.Teams.Count);
            Assert.AreEqual(1800, SalvageSites.CapacityKg(_game.Context), 1e-9);
            Assert.AreEqual(0.8, SalvageSites.Detection(_game.Context), 1e-9);
        }

        // ---------------------------------------------------------------- Presentación

        [Test]
        public void ModelShowsTeamsSitesTripsAndDrivesTheOrders()
        {
            var model = new SalvageModel();
            model.Refresh(_game);
            Assert.IsFalse(model.Visible, "Sin autorización no hay panel.");
            Ready();
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            Assert.AreEqual(0, model.Sites.Count);
            Assert.AreEqual(1, model.Teams.Count);
            StringAssert.StartsWith("EQUIPOS DE RECUPERACIÓN 1 · FUERA 0 · EN BASE 1", model.TeamsText);
            StringAssert.Contains("CARGA 1.2 T POR EQUIPO · LOCALIZACIÓN DE TRAMPAS 40 %", model.TeamsText);
            Assert.AreEqual("POLÍTICA DE SALIDA: MANUAL", model.PolicyText);

            SalvageSite site = Site(SalvageSource.Wreck, "rt.bridge", 0.5, false);
            int revision = model.StructureRevision;
            model.Refresh(_game);
            Assert.AreNotEqual(revision, model.StructureRevision, "Restos nuevos: se reconstruye el panel.");
            SalvageSiteRow row = model.Sites.Single();
            Assert.AreEqual(site.Number, row.Number);
            StringAssert.StartsWith("RESTOS CALCINADOS N.º " + site.Number, row.Title);
            StringAssert.Contains("(DIN–PN) A 4 KM DE DIN · PRUEBA", row.WhereText);
            StringAssert.StartsWith("14 KM POR DIN · ", row.TripText);
            StringAssert.Contains("DE CARGA", row.TripText);
            StringAssert.Contains("TRAMPA POSIBLE", row.RiskText);
            Assert.IsTrue(row.CanDispatch);
            Assert.IsTrue(row.CanDiscard);

            Assert.IsNotNull(SalvageModel.Dispatch(_game, row));
            _game.Step(1);
            model.Refresh(_game);
            Assert.IsFalse(model.Sites.Single().CanDispatch);
            StringAssert.StartsWith("EN CAMINO RECUPERACIÓN-1", model.Sites.Single().DispatchBlock);
            Assert.IsFalse(model.Sites.Single().CanDiscard);
            SalvageTeamRow team = model.Teams.Single();
            Assert.AreEqual(SalvageTeamPhase.Outbound, team.Phase);
            StringAssert.StartsWith("HACIA RESTOS CALCINADOS N.º", team.DetailText);
            Assert.IsTrue(team.CanRecall);
            Minutes(10);
            model.Refresh(_game);
            Assert.Greater(model.Teams.Single().Progress, 0);

            Assert.IsNotNull(SalvageModel.CyclePolicy(_game, model));
            _game.Step(1);
            model.Refresh(_game);
            Assert.AreEqual(SalvagePolicy.Valuable, model.Policy);
            StringAssert.Contains("SALEN SOLOS A POR LA CARGA DISPERSA", model.PolicyHint);
            Assert.IsNotNull(SalvageModel.Recall(_game, model.Teams.Single()));
            _game.Step(1);
            model.Refresh(_game);
            Assert.AreEqual(SalvageTeamPhase.Return, model.Teams.Single().Phase);
            Assert.IsTrue(model.Sites.Single().CanDiscard);
            Assert.IsNotNull(SalvageModel.Discard(_game, model.Sites.Single()));
            _game.Step(1);
            model.Refresh(_game);
            Assert.AreEqual(0, model.Sites.Count);
            StringAssert.Contains("1 RESTOS REGISTRADOS · 0 SALIDAS", model.SummaryText);
        }

        [Test]
        public void ModelKeepsWhatItComposedBetweenMinutesAndFollowsTheMinute()
        {
            Ready();
            Site(SalvageSource.Wreck, "rt.bridge", 0.5, false);
            while (_game.CurrentTick % _tps != 1) _game.Step(1);
            var model = new SalvageModel();
            model.Refresh(_game);
            SalvageSiteRow row = model.Sites.Single();
            string teams = model.TeamsText, state = row.StateText, summary = model.SummaryText;
            double elapsed = row.Elapsed;
            model.Refresh(_game);
            Assert.AreSame(teams, model.TeamsText, "Sin ciclo ni orden de por medio, el panel conserva lo que compuso.");
            Assert.AreSame(state, row.StateText);

            // Entre minutos no cambia nada de lo que muestra el salvamento.
            _game.Step(1);
            model.Refresh(_game);
            Assert.AreSame(state, row.StateText);
            Assert.AreSame(summary, model.SummaryText);

            // Con el minuto, los restos envejecen.
            Minutes(1);
            model.Refresh(_game);
            Assert.Greater(model.Sites.Single().Elapsed, elapsed);
        }

        [Test]
        public void ThePanelWritesAsBeforeAndKeepsWhatItSays()
        {
            // 0.0.96: al recomponer, el panel compone sus textos y escribe el itinerario con la estimación, sin componerlo.
            // Dice lo mismo que uno recién creado y que la concatenación de antes, y lo que no cambia es la misma cadena.
            Ready();
            var model = new SalvageModel();
            Dictionary<string, string> before = null;
            int kept = 0, changed = 0, checks = 0, rebuilt = 0;
            var seen = new HashSet<string>();
            string shape = null;
            int revision = 0;
            void Check(string where)
            {
                model.Refresh(_game);
                var fresh = new SalvageModel();
                fresh.Refresh(_game);
                Dictionary<string, string> now = PanelTexts.Of(model);
                PanelTexts.AreEqual(PanelTexts.Of(fresh), now, where);
                // La estructura se reconstruye exactamente cuando cambian los restos o los equipos.
                string key = string.Join(",", _salvage.Sites.Select(x => x.Number)) + "|" + _salvage.Teams.Count;
                if (shape != null) Assert.AreEqual(key != shape, model.StructureRevision != revision, where + ": restos y equipos " + shape + " → " + key);
                if (shape != null && key != shape) rebuilt++;
                shape = key;
                revision = model.StructureRevision;
                AsBefore(model, where);
                PanelTexts.Kept(before, now, where, ref kept, ref changed);
                before = now;
                checks++;
                foreach (SalvageTeamRow t in model.Teams) seen.Add(t.PhaseText);
                foreach (SalvageSiteRow r in model.Sites)
                {
                    if (!char.IsDigit(r.TripText[0])) seen.Add(r.TripText);
                    else if (r.TripText.Contains("RIESGO MÁXIMO")) seen.Add("RIESGO MÁXIMO");
                    if (r.DispatchBlock.Length > 0) seen.Add(r.DispatchBlock.StartsWith("EN CAMINO") ? "EN CAMINO" : r.DispatchBlock);
                    if (r.StateText.Contains("TRAMPA DESACTIVADA")) seen.Add("TRAMPA DESACTIVADA");
                }
            }

            void Watch(int minutes, int every, string what)
            {
                for (int m = 1; m <= minutes; m++)
                {
                    Minutes(1);
                    if (m % every == 0) Check(what + ", minuto " + m);
                }
            }

            Check("sin restos");
            Modifier(StatKeys.SalvageTeams, ModifierKind.Add, 2);
            Minutes(1);
            Check("tres equipos");
            Assert.AreEqual(3, model.Teams.Count);
            Modifier(StatKeys.SalvageEod, ModifierKind.Add, 0.6);
            Site(SalvageSource.Wreck, "rt.bridge", 0.5, false);
            SalvageSite cargo = Site(SalvageSource.Ambush, "rt.n1", 0.4, true, new List<ConvoyLoad> { new ConvoyLoad(_catalog.Items.Require("plt.762"), 12) });
            Site(SalvageSource.Ambush, "rt.a3", 0.5, false, new List<ConvoyLoad> { new ConvoyLoad(_catalog.Items.Require("box.762"), 1) });
            Site(SalvageSource.Abandoned, "rt.station", 0.6, false);
            SalvageSite hospital = Site(SalvageSource.Abandoned, "rt.hospital", 0.5, false);
            Site(SalvageSource.Wreck, "rt.salt_flats", 0.5, false);
            Check("restos registrados");

            // Restos sin origen, y contenido saqueado por debajo de una pieza entera: la primera línea no se escribe, y si no
            // queda ninguna, NADA APROVECHABLE.
            SalvageSite bare = SalvageSites.Record(_game.Context, SalvageSource.Abandoned, _network.Edge("rt.n2"), 0.3, null);
            Assert.IsNotNull(bare);
            bare.Contents.Insert(0, new ConvoyLoad(_catalog.Items.Require(ItemKeys.SpareParts), 0.6));
            SalvageSite looted = SalvageSites.Record(_game.Context, SalvageSource.Wreck, _network.Edge("rt.n2"), 0.7, "PRUEBA");
            Assert.IsNotNull(looted);
            for (int i = 0; i < looted.Contents.Count; i++) looted.Contents[i] = new ConvoyLoad(looted.Contents[i].Item, 0.4);
            Check("sin origen y saqueados");
            SalvageSiteRow bareRow = model.Sites.First(r => r.Number == bare.Number);
            StringAssert.DoesNotContain(" · ", bareRow.WhereText.Substring(bareRow.WhereText.LastIndexOf(" DE ", StringComparison.Ordinal)));
            Assert.IsFalse(bareRow.ContentsText.StartsWith(","), bareRow.ContentsText);
            Assert.AreEqual("NADA APROVECHABLE", model.Sites.First(r => r.Number == looted.Number).ContentsText);
            Watch(5, 1, "restos quietos");

            // Una salida a la carga dispersa con la trampa localizada, otra a los restos del puente; la ruta del hospital
            // cortada y la N-1 cortada con el equipo en camino.
            Assert.IsNotNull(SalvageModel.Dispatch(_game, model.Sites.First(r => r.Number == cargo.Number)));
            _game.Step(1);
            Check("primera salida");
            Assert.IsNotNull(SalvageModel.Dispatch(_game, model.Sites.First(r => r.RouteId == "rt.bridge")));
            _game.Step(1);
            Check("segunda salida");
            Assert.IsTrue(RouteIncidents.Block(_game.Context, _network, _network.Edge("rt.hospital"), 120, 1, 0.2));
            Assert.IsTrue(RouteIncidents.Block(_game.Context, _network, _network.Edge("rt.n1"), 60, 1, 0.8));
            Watch(3, 1, "cortes");
            Assert.IsTrue(model.Sites.Any(r => r.Number == hospital.Number && r.TripText == "RUTA DE LOS RESTOS CORTADA O CERRADA"));
            Watch(6 * 60, 5, "salidas en curso");
            Assert.IsTrue(cargo.Defused || !_salvage.Sites.Contains(cargo), "La trampa se localiza.");

            // Política automática, actividad hostil y riesgo alto: ataques, saqueo y más salidas.
            Assert.IsNotNull(SalvageModel.CyclePolicy(_game, model));
            _game.Step(1);
            Check("carga y restos mayores");
            Modifier(StatKeys.LogisticsRisk, ModifierKind.Percent, 20);
            _network.RaiseActivity(_network.Edge("rt.salt_flats"), 0.9);
            _network.RaiseActivity(_network.Edge("rt.a3"), 0.6);
            Assert.IsNotNull(SalvageModel.CyclePolicy(_game, model));
            _game.Step(1);
            Check("todo resto");
            Watch(8 * 60, 7, "riesgo alto");

            // Sin localización de trampas: una estalla y el equipo repone bajas.
            Modifier(StatKeys.SalvageEod, ModifierKind.Add, -1);
            Assert.IsNotNull(SalvageModel.CyclePolicy(_game, model));
            _game.Step(1);
            Check("manual");
            SalvageSite trap = Site(SalvageSource.Ambush, "rt.n2", 0.4, true, new List<ConvoyLoad> { new ConvoyLoad(_catalog.Items.Require("plt.556"), 4) });
            Check("con trampa");
            SalvageSiteRow trapRow = model.Sites.First(r => r.Number == trap.Number);
            if (trapRow.CanDispatch) Assert.IsNotNull(SalvageModel.Dispatch(_game, trapRow));
            Watch(4 * 60, 3, "trampa");
            Watch(SalvageState.TrapRecoverMinutes, 11, "bajas");
            SalvageTeamRow away = model.Teams.FirstOrDefault(r => r.CanRecall);
            if (away != null)
            {
                Assert.IsNotNull(SalvageModel.Recall(_game, away));
                _game.Step(1);
                Check("repliegue");
            }

            foreach (SalvageSiteRow row in model.Sites.Where(r => r.CanDiscard).ToList())
            {
                Assert.IsNotNull(SalvageModel.Discard(_game, row));
                _game.Step(1);
            }

            Check("bajas de restos");
            Modifier(StatKeys.SalvageTeams, ModifierKind.Add, 0);
            Watch(3 * 60, 10, "de vuelta");
            Assert.Greater(_salvage.TotalTraps, 0, "Estalla una trampa.");
            Assert.Greater(_salvage.TotalAttacks + _salvage.TotalMissions, 1);
            foreach (string label in new[] { "EN CAMINO", "EN CAMINO · DETENIDO POR CORTE", "CARGANDO", "DE REGRESO", "REPONIENDO BAJAS", "EN BASE CENTRAL",
                         "RUTA DE LOS RESTOS CORTADA O CERRADA", "TRAMPA DESACTIVADA" })
                Assert.IsTrue(seen.Contains(label), label + " en " + string.Join(" / ", seen));
            Assert.Greater(kept, 4 * changed, "Lo que dice lo mismo sigue siendo la misma cadena.");
            Assert.Greater(rebuilt, 5);
            TestContext.WriteLine(checks + " comprobaciones · conservadas " + kept + " · cambiadas " + changed + " · " + rebuilt + " reconstrucciones · " + string.Join(" / ", seen.OrderBy(x => x)));
        }

        /// <summary>Los textos del panel tal como los concatenaba antes de la 0.0.96, con el itinerario compuesto.</summary>
        private void AsBefore(SalvageModel model, string where)
        {
            SalvageState state = _salvage;
            Core.Systems.SimulationContext context = _game.Context;
            int away = state.Teams.Count(t => t.Away), recovering = state.Teams.Count(t => t.Phase == SalvageTeamPhase.Recovering);
            string Percent(double f) => (f * 100).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " %";
            Assert.AreEqual("EQUIPOS DE RECUPERACIÓN " + Math.Max(state.Teams.Count, SalvageSites.TeamCount(context)) + " · FUERA " + away + " · EN BASE " + state.IdleTeams
                + (recovering > 0 ? " · REPONIENDO BAJAS " + recovering : string.Empty) + " · CARGA " + Logistics.Fleet.FleetSystem.Tonnes(SalvageSites.CapacityKg(context))
                + " POR EQUIPO · LOCALIZACIÓN DE TRAMPAS " + Percent(SalvageSites.Detection(context)), model.TeamsText, where);
            Assert.AreEqual("POLÍTICA DE SALIDA: " + SalvagePolicies.Label(state.Policy), model.PolicyText, where);
            int cargo = model.Sites.Count(r => r.Cargo);
            Assert.AreEqual("SALVAMENTO EN RUTA: " + state.Sites.Count + (state.Sites.Count == 1 ? " PUNTO CON RESTOS" : " PUNTOS CON RESTOS") + " ("
                + Logistics.Fleet.FleetSystem.Tonnes(state.SitesKg) + ")" + (cargo > 0 ? " · " + cargo + " CON CARGA DE CONVOY" : string.Empty)
                + (recovering > 0 ? " · EQUIPO CON BAJAS" : string.Empty), model.StatusText, where);
            Assert.AreEqual("EN CAMPAÑA: " + state.TotalSites + " RESTOS REGISTRADOS · " + state.TotalMissions + " SALIDAS · RECUPERADAS "
                + Logistics.Fleet.FleetSystem.Tonnes(state.TotalRecoveredKg) + " · SAQUEADAS " + Logistics.Fleet.FleetSystem.Tonnes(state.TotalLootedKg) + " · " + state.TotalTraps
                + (state.TotalTraps == 1 ? " TRAMPA ESTALLADA · " : " TRAMPAS ESTALLADAS · ") + state.TotalDefused + " DESACTIVADAS · " + state.TotalAttacks
                + (state.TotalAttacks == 1 ? " ATAQUE" : " ATAQUES"), model.SummaryText, where);
            Assert.AreEqual("POR ORIGEN: " + string.Join(" · ", ((SalvageSource[])Enum.GetValues(typeof(SalvageSource))).Select(x => SalvageSources.Label(x) + " " + state.SitesFrom(x))),
                model.OriginsText, where);
            Assert.AreEqual(state.Sites.Count, model.Sites.Count, where);
            bool idle = state.IdleTeams > 0 || state.Teams.Count < SalvageSites.TeamCount(context);
            for (int i = 0; i < state.Sites.Count; i++)
            {
                SalvageSite s = state.Sites[i];
                SalvageSiteRow row = model.Sites[i];
                string at = where + " · " + s.Title;
                Assert.AreEqual(s.Title, row.Title, at);
                Assert.AreEqual(SalvageSites.Where(s) + (s.Origin.Length > 0 ? " · " + s.Origin : string.Empty), row.WhereText, at);
                Assert.AreEqual(state.Describe(s.Contents), row.ContentsText, at);
                double looted = s.InitialKg > 0 ? s.LootedKg / s.InitialKg : 0;
                Assert.AreEqual(Logistics.Fleet.FleetSystem.Tonnes(state.Kg(s.Contents)) + " · SAQUEADO " + Percent(looted) + " · SAQUEO TOTAL EN "
                    + RouteNetworkSystem.Hours(Math.Max(0, s.Expires - state.Minute)) + (s.Defused ? " · TRAMPA DESACTIVADA" : string.Empty), row.StateText, at);
                SalvageItinerary route = SalvageSites.Plan(_network, s);
                double risk = _network.Risk(s.Edge);
                Assert.AreEqual(risk > SalvageState.ValuableMaxRisk || (route != null && route.MaxRisk > SalvageState.ValuableMaxRisk), row.HighRisk, at);
                string trap = s.Defused ? "DESACTIVADA" : s.Kind.TrapChance <= 0 ? "ZONA BATIDA" : s.Kind.TrapChance >= 0.2 ? "PROBABLE" : "POSIBLE";
                Assert.AreEqual("RIESGO DE LA RUTA " + RouteNetworkSystem.Percent(risk) + " POR TRÁNSITO · TRAMPA " + trap, row.RiskText, at);
                string trip = route != null
                    ? RouteNetworkSystem.Km(route.Km) + " POR " + route.Approach.Callsign + " · " + RouteNetworkSystem.Hours(route.Hours * 60) + " DE IDA · "
                        + RouteNetworkSystem.Hours(SalvageSites.WorkMinutes(context, state, s)) + " DE CARGA"
                        + (route.MaxRisk > risk + 1e-9 ? " · RIESGO MÁXIMO EN EL ITINERARIO " + RouteNetworkSystem.Percent(route.MaxRisk) : string.Empty)
                    : s.Edge.Passable ? "SIN ITINERARIO DESDE BASE CENTRAL" : "RUTA DE LOS RESTOS CORTADA O CERRADA";
                Assert.AreEqual(trip, row.TripText, at);
                string block = s.Team != 0 ? "EN CAMINO " + state.Team(s.Team)?.Callsign : route == null ? "SIN ITINERARIO" : !idle ? "SIN EQUIPO EN BASE" : string.Empty;
                Assert.AreEqual(block, row.DispatchBlock, at);
                Assert.AreEqual(block.Length == 0, row.CanDispatch, at);
            }

            Assert.AreEqual(state.Teams.Count, model.Teams.Count, where);
            for (int i = 0; i < state.Teams.Count; i++)
            {
                SalvageTeam t = state.Teams[i];
                SalvageTeamRow row = model.Teams[i];
                SalvageSite site = state.Site(t.Site);
                string at = where + " · " + t.Callsign;
                Assert.AreEqual(SalvageTeamPhases.Label(t.Phase) + (t.RouteCut ? " · DETENIDO POR CORTE" : t.HaltUntil > state.Minute ? " · DETENIDO TRAS ATAQUE" : string.Empty), row.PhaseText, at);
                string detail;
                switch (t.Phase)
                {
                    case SalvageTeamPhase.Outbound:
                        detail = "HACIA " + (site != null ? site.Title : "LOS RESTOS") + " · " + RouteNetworkSystem.Km(t.RemainingKm) + " RESTANTES";
                        break;
                    case SalvageTeamPhase.Working:
                        detail = "CARGANDO " + (site != null ? site.Title : "RESTOS") + " · RESTAN " + RouteNetworkSystem.Hours(Math.Max(0, t.WorkLeft));
                        break;
                    case SalvageTeamPhase.Return:
                        detail = (t.Load.Count > 0 ? "TRAE " + state.Describe(t.Load) + " (" + Logistics.Fleet.FleetSystem.Tonnes(state.Kg(t.Load)) + ")" : "SIN CARGA")
                            + " · " + RouteNetworkSystem.Km(t.RemainingKm) + " HASTA BASE CENTRAL";
                        break;
                    case SalvageTeamPhase.Recovering:
                        detail = "DE NUEVO EN SERVICIO EN " + RouteNetworkSystem.Hours(Math.Max(0, t.ReadyAt - state.Minute));
                        break;
                    default:
                        detail = t.Missions > 0 ? t.Missions + (t.Missions == 1 ? " SALIDA COMPLETADA" : " SALIDAS COMPLETADAS") : "SIN SALIDAS";
                        break;
                }

                Assert.AreEqual(detail, row.DetailText, at);
            }
        }

        [Test]
        public void MapShowsSitesAndTeamsAndRecoversFromTheCard()
        {
            Ready();
            SalvageSite site = Site(SalvageSource.Abandoned, "rt.a3", 0.5, false);
            var map = new LogisticsMapModel();
            map.Refresh(_game);
            Assert.IsTrue(map.IsOn(MapLayer.Salvage));
            Assert.AreEqual("SALVAMENTO", LogisticsMapModel.LayerLabel(MapLayer.Salvage));
            MapSalvageMark mark = map.Salvage.Single();
            Assert.AreEqual("R" + site.Number, mark.Label);
            Assert.IsFalse(mark.Assigned);
            Assert.AreEqual(0, map.Teams.Count, "Sin equipos fuera no hay marcas de equipo.");
            StringAssert.Contains("1 PUNTO CON RESTOS", map.StatusText);

            map.Select(MapSelectionKind.Site, LogisticsMapModel.Id(site.Number));
            map.Refresh(_game);
            Assert.IsTrue(map.Salvage.Single().Selected);
            Assert.AreEqual(site.Title, map.SelectionTitle);
            Assert.IsTrue(map.SelectionLines.Any(l => l.StartsWith("APROVECHABLE: ", StringComparison.Ordinal)));
            Assert.IsTrue(map.SelectionLines.Any(l => l.StartsWith("ITINERARIO: ", StringComparison.Ordinal)));
            Assert.IsTrue(map.HasSalvageAction);
            Assert.AreEqual("RECUPERAR RESTOS", map.SalvageActionText);
            Assert.IsTrue(map.CanSalvage);
            Assert.IsNotNull(LogisticsMapModel.Recover(_game, map));
            _game.Step(1);
            Minutes(2);
            map.Refresh(_game);
            Assert.IsTrue(map.Salvage.Single().Assigned);
            MapTeamMark team = map.Teams.Single();
            Assert.AreEqual("RC1", team.Label);
            Assert.AreEqual(SalvageTeamPhase.Outbound, team.Phase);

            map.Select(MapSelectionKind.Team, LogisticsMapModel.Id(1));
            map.Refresh(_game);
            Assert.AreEqual("EQUIPO RECUPERACIÓN-1", map.SelectionTitle);
            Assert.AreEqual("REPLEGAR EQUIPO", map.SalvageActionText);
            Assert.IsTrue(map.CanSalvage);
            Assert.IsNotNull(LogisticsMapModel.Recover(_game, map));
            _game.Step(1);
            Assert.AreEqual(SalvageTeamPhase.Return, _salvage.Teams[0].Phase);

            map.Select(MapSelectionKind.Edge, "rt.a3");
            map.Refresh(_game);
            Assert.IsTrue(map.SelectionLines.Contains("1 PUNTO CON RESTOS EN LA RUTA"));
            map.Toggle(MapLayer.Salvage);
            map.Refresh(_game);
            Assert.AreEqual(0, map.Salvage.Count);
            Assert.AreEqual(0, map.Teams.Count);
        }

        // ---------------------------------------------------------------- Guardado

        [Test]
        public void SaveAndLoadMidMissionKeepTheSameEvolution()
        {
            Ready();
            SalvageSite a = Site(SalvageSource.Wreck, "rt.station", 0.7, false);
            Site(SalvageSource.Abandoned, "rt.hospital", 0.3, false);
            Run(new SetSalvagePolicyCommand(SalvagePolicy.All));
            Assert.IsTrue(Run(new DispatchSalvageCommand(a.Number)).Succeeded);
            Minutes(13);
            Assert.AreEqual(SalvageTeamPhase.Outbound, _salvage.Teams[0].Phase);
            Assert.Greater(_salvage.Teams[0].Leg + _salvage.Teams[0].LegKm, 0);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                SalvageState copy = load.Game.Context.Services.Get<SalvageState>();
                Assert.AreEqual(_salvage.Sites.Count, copy.Sites.Count);
                Assert.AreEqual(_salvage.Teams[0].LegKm, copy.Teams[0].LegKm, 1e-12);
                Assert.AreEqual(_salvage.Teams[0].Legs.Count, copy.Teams[0].Legs.Count);
                Assert.AreEqual(SalvagePolicy.All, copy.Policy);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(900);
                load.Game.Step(900L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                Assert.Greater(copy.TotalMissions, 0);
                Assert.AreEqual(_salvage.TotalRecoveredKg, copy.TotalRecoveredKg, 1e-9);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }
    }
}
