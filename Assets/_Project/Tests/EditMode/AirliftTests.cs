using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Air;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.34: puente aéreo, aterrizaje y lanzamiento en paracaídas.</summary>
    public sealed class AirliftTests
    {
        private const string Pn = "sec.north_bridge";
        private const string Zi = "sec.industrial_zone";
        private const string PnNode = "node.outpost_pn";

        private static GameCatalog _airCatalog;

        private GameManager _game;
        private AirliftState _air;
        private ConvoyState _convoys;
        private FleetState _fleet;
        private OutpostState _outposts;
        private EconomyState _eco;
        private DockState _dock;
        private RouteNetworkState _network;
        private GameCatalog _catalog;
        private int _tps;

        /// <summary>Catálogo del proyecto con dos helicópteros disponibles desde el inicio en la dotación del parque.</summary>
        private static GameCatalog AirCatalog()
        {
            if (_airCatalog != null) return _airCatalog;
            InMemoryCatalogSource src = ProjectCopy();
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Vehicles));
            JsonArray entries = doc.GetArray("entries");
            for (int i = 0; i < entries.Count; i++)
            {
                var o = (JsonObject)entries[i];
                if (o.GetString("id") != "veh.helo") continue;
                o.Set("issue", 2);
                o.Set("availableAtStart", true);
                o.Remove("unlock");
            }

            src.Set(CatalogDocuments.Vehicles, JsonWriter.Write(doc));
            _airCatalog = GameCatalog.Load(src);
            return _airCatalog;
        }

        private static InMemoryCatalogSource ProjectCopy() => new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config(), null, AirCatalog());
            _game.Start();
            _air = _game.Context.Services.Get<AirliftState>();
            _convoys = _game.Context.Services.Get<ConvoyState>();
            _fleet = _game.Context.Services.Get<FleetState>();
            _outposts = _game.Context.Services.Get<OutpostState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _dock = _game.Context.Services.Get<DockState>();
            _network = _game.Context.Services.Get<RouteNetworkState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private void Grant(string unlock) => _game.Context.Services.Get<UnlockState>().GrantSilently(unlock);

        private void Form()
        {
            Grant(RouteNetworkState.Unlock);
            Minutes(1);
            Assert.IsTrue(_fleet.Issued);
            Assert.AreEqual(2, _fleet.Units.Count(u => u.Definition.Airborne), "Dos helicópteros de dotación en el catálogo de prueba.");
        }

        private void Minutes(int minutes) => _game.Step((long)minutes * _tps);

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private ItemId Item(string key) => _eco.Catalog.Require(key);

        private SectorDefinition Sector(string id) => _catalog.Sectors.Require(id);

        private Stockpile Post(string sector) => _convoys.Depot(Sector(sector));

        private static void SetStock(Stockpile stock, ItemId item, double amount)
        {
            if (stock.Capacity(item) < amount) stock.SetCapacity(item, amount);
            stock.SetAmount(item, amount);
        }

        private void SetBase(ItemId item, double amount) => SetStock(_eco.Base, item, amount);

        private void Factor(string stat, double factor) =>
            _game.Context.Modifiers.SetSource("test." + stat, new[] { new StatModifier(stat, ModifierKind.Multiply, factor) });

        private LogEntry Latest(string text) => _game.Log.FindLatestContaining(text);

        private int Count(string fragment)
        {
            int n = 0;
            for (int i = 0; i < _game.Log.Count; i++)
            {
                if (_game.Log[i].Message.Contains(fragment)) n++;
            }

            return n;
        }

        private PalletRule Rule(string box) => _dock.Rules.First(r => r.Box == Item(box));

        private FleetUnit Helo(int n) => _fleet.Units.Where(u => u.Definition.Airborne).ElementAt(n);

        private void Until(Func<bool> condition, int maxMinutes, string what)
        {
            for (int i = 0; i < maxMinutes; i++)
            {
                if (condition()) return;
                Minutes(1);
            }

            Assert.IsTrue(condition(), what);
        }

        /// <summary>Llena el depósito del puesto salvo los artículos indicados, que quedan a cero.</summary>
        private void FillPostExcept(string sector, params string[] empty)
        {
            Stockpile post = Post(sector);
            SectorDefinition s = Sector(sector);
            for (int i = 0; i < s.Upkeep.Count; i++)
            {
                ItemId item = s.Upkeep[i].Item;
                bool zero = empty.Contains(_eco.Catalog[item].Id);
                post.SetAmount(item, zero ? 0 : post.Capacity(item));
            }
        }

        private void Isolate(params string[] routes)
        {
            foreach (string r in routes) Assert.AreEqual(RouteOrderResult.Done, Run(new SetRouteClosedCommand(r, true)).Result);
            Minutes(RouteNetworkState.EventMinutes + 1);
        }

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void CatalogDefinesLandingZonesAirThreatAndDropAuthorization()
        {
            SectorDefinition pn = Sector(Pn);
            Assert.AreEqual(LandingZone.Field, pn.Landing);
            Assert.AreEqual(0.04, pn.AirThreat, 1e-9);
            Assert.AreEqual(0.8, pn.DropAccuracy, 1e-9);
            Assert.AreEqual(LandingZone.Helipad, Sector("sec.central_hospital").Landing);
            Assert.AreEqual(LandingZone.Helipad, Sector("sec.airfield").Landing);
            Assert.AreEqual(LandingZone.None, Sector(Zi).Landing);
            Assert.AreEqual(LandingZone.None, Sector("sec.east_containment").Landing);
            Assert.AreEqual(0.12, Sector("sec.east_containment").AirThreat, 1e-9);
            UnlockDefinition drop = _catalog.Unlocks.Require(AirliftState.DropUnlock);
            Assert.IsTrue(drop.Conditions.Any(c => c.Key == AirliftState.Unlock));
            Assert.IsTrue(drop.Conditions.Any(c => c.Key == LogisticsCounters.AirSorties && Math.Abs(c.AtLeast - 3) < 1e-9));
            Assert.AreEqual("FUEGO ANTIAÉREO", StatLabels.NameOf(StatKeys.AirThreat));

            InMemoryCatalogSource src = ProjectCopy();
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Sectors));
            ((JsonObject)doc.GetArray("entries")[0]).Set("airThreat", 0.8);
            src.Set(CatalogDocuments.Sectors, JsonWriter.Write(doc));
            var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            StringAssert.Contains("airThreat", ex.Message);
        }

        [Test]
        public void ThreatAndAccuracyFollowModeLandingZoneAndDayPhase()
        {
            SectorDefinition pn = Sector(Pn);
            SectorDefinition hc = Sector("sec.central_hospital");
            Assert.AreEqual(0.04 * 1.5, AirPlanner.Threat(pn, AirMode.Land, DayPhase.Day, 1), 1e-12, "Zona improvisada: ×1.5.");
            Assert.AreEqual(0.07, AirPlanner.Threat(hc, AirMode.Land, DayPhase.Day, 1), 1e-12, "Helipuerto: amenaza de catálogo.");
            Assert.AreEqual(0.04 * 0.5, AirPlanner.Threat(pn, AirMode.Drop, DayPhase.Day, 1), 1e-12, "Lanzamiento: la mitad, sin factor de zona.");
            Assert.AreEqual(0.07 * 0.6, AirPlanner.Threat(hc, AirMode.Land, DayPhase.Night, 1), 1e-12);
            Assert.AreEqual(0.07 * 0.8, AirPlanner.Threat(hc, AirMode.Land, DayPhase.Dusk, 1), 1e-12);
            Assert.AreEqual(0.9, AirPlanner.Threat(hc, AirMode.Land, DayPhase.Day, 100), 1e-12, "Tope del 90 %.");
            Assert.AreEqual(0.8, AirPlanner.Accuracy(pn, DayPhase.Day, false), 1e-12);
            Assert.AreEqual(0.6, AirPlanner.Accuracy(pn, DayPhase.Night, false), 1e-12, "De noche, el doble de dispersión.");
            Assert.AreEqual(0.55, AirPlanner.Accuracy(pn, DayPhase.Day, true), 1e-12, "Bajo fuego, −25 %.");
            Assert.AreEqual(18, AirPlanner.OverTargetMinutes(pn, AirMode.Land, 12), 1e-12, "Descarga de 12 min ×1.5 en zona improvisada.");
            Assert.AreEqual(12, AirPlanner.OverTargetMinutes(hc, AirMode.Land, 12), 1e-12);
            Assert.AreEqual(AirliftState.LandMinutes, AirPlanner.OverTargetMinutes(hc, AirMode.Land, 1), 1e-12);
            Assert.AreEqual(AirliftState.DropMinutes, AirPlanner.OverTargetMinutes(pn, AirMode.Drop, 12), 1e-12);
            Assert.AreEqual("VUELO DE IDA", AirliftResults.PhaseLabel(AirPhase.Outbound));
            Assert.AreEqual("SOBRE EL PUESTO", AirliftResults.PhaseLabel(AirPhase.OverTarget));
        }

        // ---------------------------------------------------------------- Aterrizaje

        [Test]
        public void WeatherGroundsTheAirliftAndWidensTheDropScatter()
        {
            Form();
            Factor(StatKeys.AirThreat, 0);
            FillPostExcept(Pn, "box.762");
            _game.Context.Modifiers.SetSource("test.wx", new[] { new StatModifier(StatKeys.AirGrounded, ModifierKind.Add, 1) });
            Assert.IsTrue(AirPlanner.Grounded(_game.Context));
            LaunchAirliftCommand cmd = Run(new LaunchAirliftCommand(Pn, AirMode.Land));
            Assert.AreEqual(AirliftResult.Grounded, cmd.Result);
            Assert.AreEqual(AirPlanner.GroundedDetail, cmd.Detail);
            Assert.AreEqual("VUELOS SUSPENDIDOS POR EL TIEMPO", AirliftResults.Label(AirliftResult.Grounded));
            Assert.AreEqual(0, _air.Sorties.Count, "Nada despega con el temporal.");
            var model = new AirliftModel();
            model.Refresh(_game);
            AirTargetRow row = model.Targets.First(r => r.SectorId == Pn);
            Assert.AreEqual("VUELOS SUSPENDIDOS POR EL TIEMPO", row.LandBlock);
            Assert.AreEqual("VUELOS SUSPENDIDOS POR EL TIEMPO", row.DropBlock);

            _game.Context.Modifiers.ClearSource("test.wx");
            Assert.IsFalse(AirPlanner.Grounded(_game.Context));
            LaunchAirliftCommand after = Run(new LaunchAirliftCommand(Pn, AirMode.Land));
            Assert.AreEqual(AirliftResult.Done, after.Result, after.Detail);

            SectorDefinition pn = Sector(Pn);
            double clear = AirPlanner.Accuracy(pn, DayPhase.Day, false);
            Assert.AreEqual(clear, AirPlanner.Accuracy(pn, DayPhase.Day, false, 1), 1e-12, "Sin tiempo, la precisión de siempre.");
            Assert.AreEqual(Math.Max(0.05, 1 - (1 - pn.DropAccuracy) * 1.8), AirPlanner.Accuracy(pn, DayPhase.Day, false, 1.8), 1e-12, "Niebla: +80 % de dispersión.");
            Assert.Less(AirPlanner.Accuracy(pn, DayPhase.Night, false, 1.8), AirPlanner.Accuracy(pn, DayPhase.Day, false, 1.8));
            _game.Context.Modifiers.SetSource("test.wx", new[] { new StatModifier(StatKeys.AirScatter, ModifierKind.Percent, 0.8) });
            Assert.AreEqual(1.8, AirPlanner.ScatterFactor(_game.Context), 1e-12);
            model.Refresh(_game);
            StringAssert.Contains("PRECISIÓN DE LANZAMIENTO " + FleetSystem.Percent(AirPlanner.Accuracy(pn, _network.Phase, false, 1.8)),
                model.Targets.First(r => r.SectorId == Pn).ThreatText);
        }

        [Test]
        public void LandingSortieFliesStraightDeliversWhatThePostNeedsAndBringsBackEmptyPallets()
        {
            Form();
            Factor(StatKeys.AirThreat, 0);
            Factor(StatKeys.SectorUpkeep(Pn), 6);
            FillPostExcept(Pn, "box.762");
            PalletRule rule762 = Rule("box.762");
            SetBase(rule762.Pallet, 10);
            SetBase(Rule("box.9mm").Pallet, 10);
            double frames = _eco.Base.Get(_dock.EmptyPallet);
            FleetUnit helo = Helo(0);
            double fuel0 = helo.Fuel;

            LaunchAirliftCommand cmd = Run(new LaunchAirliftCommand(Pn, AirMode.Land));
            Assert.AreEqual(AirliftResult.Done, cmd.Result, cmd.Detail);
            AirSortie s = _air.Find(cmd.Number);
            Assert.AreEqual(helo.Serial, s.Serial);
            Assert.AreEqual(FleetUnitStatus.Assigned, helo.Status);
            Assert.AreEqual(s.Label, helo.Assignment);
            double want = AirliftState.TargetDays * 48; // PN a intensidad 6: 48 cajas 7.62MM por día.
            double pallets = Math.Ceiling(want / rule762.BoxesPerPallet - 1e-9);
            Assert.AreEqual(1, s.Cargo.Count, "Solo el calibre que falta: el resto del puesto está lleno.");
            Assert.AreEqual(rule762.Pallet, s.Cargo[0].Item);
            Assert.AreEqual(pallets, s.Cargo[0].Amount, 1e-9);
            Assert.AreEqual(10 - pallets, _eco.Base.Get(rule762.Pallet), 1e-9, "Palés retirados del almacén.");
            double km = _network.Base.StraightKm(_catalog.RouteNodes.Require(PnNode));
            Assert.AreEqual(km, s.DistanceKm, 1e-9, "Distancia en línea recta.");
            StringAssert.Contains(s.Label + " EN PREPARACIÓN PARA PUENTE NORTE (PN): " + helo.Callsign, Latest(s.Label + " EN PREPARACIÓN").Message);
            StringAssert.Contains("ATERRIZAJE EN ZONA DE TOMA IMPROVISADA", Latest(s.Label + " EN PREPARACIÓN").Message);
            Assert.AreEqual(1, _game.Context.Counters.Get(LogisticsCounters.AirSorties), 1e-9);
            Assert.AreEqual(AirPhase.Loading, s.Phase);

            Until(() => s.Phase == AirPhase.Outbound, 40, "Despegue tras la carga.");
            Until(() => s.Phase == AirPhase.OverTarget, 10, "Sobre el puesto en minutos.");
            Assert.AreEqual(18, s.PhaseMinutes, 1e-9, "Descarga en zona improvisada.");
            double boxes0 = Post(Pn).Get(Item("box.762"));
            Until(() => s.Phase == AirPhase.Return, 20, "Descarga y regreso.");
            Assert.AreEqual(boxes0 + pallets * rule762.BoxesPerPallet, Post(Pn).Get(Item("box.762")), 1.0, "Cajas despaletizadas en el puesto (menos el consumo de un minuto).");
            Assert.AreEqual(pallets * rule762.BoxesPerPallet, s.DeliveredBoxes, 1e-9);
            StringAssert.Contains(s.Label + " ATERRIZA EN PUENTE NORTE (PN) Y DESCARGA: " + (pallets * rule762.BoxesPerPallet) + " CAJAS (" + pallets + (pallets == 1 ? " PALÉ)" : " PALÉS)"), Latest(" ATERRIZA EN ").Message);
            Until(() => _air.Find(s.Number) == null, 15, "Regreso a Base Central.");
            Assert.AreEqual(FleetUnitStatus.InBase, helo.Status);
            Assert.AreEqual(1, helo.Trips);
            Assert.AreEqual(frames + pallets, _eco.Base.Get(_dock.EmptyPallet), 1e-9, "Palés vacíos de vuelta en el almacén.");
            Assert.Less(helo.Fuel, fuel0, "Consumo en vuelo.");
            Assert.AreEqual(2 * km, helo.Odometer, 1e-6);
            Assert.Greater(_air.TotalFuel, 0);
            Assert.Greater(_game.Context.Counters.Get(LogisticsCounters.AirDeliveredKg), 0);
            StringAssert.Contains(s.Label + " DE REGRESO EN BASE CENTRAL", Latest(" DE REGRESO EN BASE CENTRAL").Message);

            // 0.0.89: custodia del vuelo. Lo cargado se entrega en el puesto; los palés vacíos suben y vuelven.
            Assert.AreEqual(pallets, CargoCustody.Amount(_air.Custody.Loaded, rule762.Pallet), 1e-9);
            Assert.AreEqual(pallets, CargoCustody.Amount(_air.Custody.Delivered, rule762.Pallet), 1e-9);
            Assert.AreEqual(pallets, CargoCustody.Amount(_air.Custody.Picked, _dock.EmptyPallet), 1e-9);
            Assert.AreEqual(pallets, CargoCustody.Amount(_air.Custody.Returned, _dock.EmptyPallet), 1e-9);
            Core.Diagnostics.IntegrityInspection inspection = Core.Diagnostics.IntegrityInspection.Run(_game.Context.Services.All);
            Assert.IsTrue(inspection.Clean, string.Join(" | ", inspection.Findings));
        }

        [Test]
        public void ComposeSplitsPositionsAmongNeedsAndKeepsTheBaseFuelReserve()
        {
            Form();
            FillPostExcept(Pn, "box.762", "box.9mm", "res.fuel", "res.parts");
            SetBase(Rule("box.762").Pallet, 20);
            SetBase(Rule("box.9mm").Pallet, 20);
            SetBase(Item("res.fuel"), AirliftState.BaseFuelReserve + 250);
            SetBase(Item("res.parts"), 100);
            SetBase(Item("box.762"), 0);
            SetBase(Item("box.9mm"), 0);
            bool needed;
            var loads = AirPlanner.Compose(_catalog, _dock, _convoys, _air, _fleet, _eco.Base, _catalog.RouteNodes.Require(PnNode), 1, 6, 2500, out needed);
            Assert.IsTrue(needed);
            var names = loads.Select(l => _eco.Catalog[l.Item].Id).ToList();
            CollectionAssert.Contains(names, Rule("box.762").Pallet == loads[0].Item ? _eco.Catalog[loads[0].Item].Id : _eco.Catalog[Rule("box.762").Pallet].Id);
            CollectionAssert.Contains(names, _eco.Catalog[Rule("box.9mm").Pallet].Id);
            CollectionAssert.Contains(names, "res.parts");
            Assert.AreEqual(100, loads.First(l => l.Item == Item("res.fuel")).Amount, 1e-9, "Tres días de gasóleo (90 L) en bidones de 20 L sin bajar la reserva de 200 L.");
            Assert.AreEqual(4, (int)Math.Round(loads.Sum(l => l.Item == Item("res.fuel") ? 1 : l.Item == Item("res.parts") ? 1 : l.Amount)), "Cuatro posiciones cubren las necesidades: palé 7.62MM, palé 9MM, gasóleo y repuestos.");
            Assert.AreEqual(3, (int)Math.Round(AirPlanner.Compose(_catalog, _dock, _convoys, _air, _fleet, _eco.Base, _catalog.RouteNodes.Require(PnNode), 1, 3, 2500, out needed)
                .Sum(l => l.Item == Item("res.fuel") ? 1 : l.Item == Item("res.parts") ? 1 : l.Amount)), "Tres posiciones repartidas entre lo que antes se agota.");
            for (int i = 1; i < loads.Count; i++) Assert.Less(loads[i - 1].Item.Index, loads[i].Item.Index, "Orden de catálogo.");

            FillPostExcept(Pn);
            loads = AirPlanner.Compose(_catalog, _dock, _convoys, _air, _fleet, _eco.Base, _catalog.RouteNodes.Require(PnNode), 1, 6, 2500, out needed);
            Assert.IsFalse(needed, "Puesto lleno: nada que llevar.");
            Assert.AreEqual(0, loads.Count);
        }

        [Test]
        public void LaunchRefusesWithItsReason()
        {
            Assert.AreEqual(AirliftResult.Locked, Run(new LaunchAirliftCommand(Pn, AirMode.Land)).Result, "Sin centro de convoyes.");
            Form();
            Assert.AreEqual(AirliftResult.Invalid, Run(new LaunchAirliftCommand("sec.nowhere", AirMode.Land)).Result);
            Assert.AreEqual(AirliftResult.WrongNode, Run(new LaunchAirliftCommand("node.depot_north", AirMode.Land)).Result);
            LaunchAirliftCommand zi = Run(new LaunchAirliftCommand(Zi, AirMode.Land));
            Assert.AreEqual(AirliftResult.NoLanding, zi.Result);
            Assert.AreEqual("PUESTO ZI SIN ZONA DE TOMA: SOLO LANZAMIENTO", zi.Detail);
            Assert.AreEqual(AirliftResult.Locked, Run(new LaunchAirliftCommand(Zi, AirMode.Drop)).Result, "Lanzamiento sin autorizar.");
            StringAssert.Contains("VUELO A ZI NO DESPACHADO: PUENTE AÉREO SIN AUTORIZAR (LANZAMIENTO DE SUMINISTROS SIN AUTORIZAR)", Latest("VUELO A ZI NO DESPACHADO").Message);
            FillPostExcept(Pn);
            LaunchAirliftCommand full = Run(new LaunchAirliftCommand(Pn, AirMode.Land));
            Assert.AreEqual(AirliftResult.NoNeed, full.Result);
            Assert.AreEqual("PUESTO PN CUBIERTO PARA 3 DÍAS CON LO QUE VA EN CAMINO", full.Detail);
            FillPostExcept(Pn, "box.762");
            SetBase(Rule("box.762").Pallet, 0);
            SetBase(Item("box.762"), 0);
            Assert.AreEqual(AirliftResult.NoStock, Run(new LaunchAirliftCommand(Pn, AirMode.Land)).Result);
            SetBase(Rule("box.762").Pallet, 20);
            Assert.AreEqual(AirliftResult.Done, Run(new LaunchAirliftCommand(Pn, AirMode.Land)).Result);
            FillPostExcept("sec.central_hospital", "box.9mm");
            SetBase(Rule("box.9mm").Pallet, 20);
            LaunchAirliftCommand second = Run(new LaunchAirliftCommand("sec.central_hospital", AirMode.Land, Helo(0).Serial));
            Assert.AreEqual(AirliftResult.NotReady, second.Result, "El primero ya vuela.");
            StringAssert.Contains(Helo(0).Callsign + " EN VUELO", second.Detail);
            Assert.AreEqual(AirliftResult.Done, Run(new LaunchAirliftCommand("sec.central_hospital", AirMode.Land)).Result, "Sale el segundo.");
            FillPostExcept("sec.airfield", "box.762");
            LaunchAirliftCommand none = Run(new LaunchAirliftCommand("sec.airfield", AirMode.Land));
            Assert.AreEqual(AirliftResult.NoAircraft, none.Result);
            StringAssert.Contains("EN VUELO", none.Detail);
        }

        // ---------------------------------------------------------------- Lanzamiento

        [Test]
        public void DropUsesRigsAndScattersPartOfTheLoadWhileTheHighCommandReplacesRigs()
        {
            Form();
            Factor(StatKeys.AirThreat, 0);
            Grant(AirliftState.DropUnlock);
            Minutes(1);
            Assert.IsTrue(_air.RigsIssued);
            Assert.AreEqual(AirliftState.MaxRigs, _air.Rigs);
            StringAssert.Contains("EL ALTO MANDO ENTREGA 24 EQUIPOS DE LANZAMIENTO", Latest("EQUIPOS DE LANZAMIENTO").Message);
            // Enlace con las guarniciones antes del vuelo: la entrega de las líneas de combate no se confunde con el lanzamiento.
            Until(() => _outposts.CombatSeeded, 120, "Entrega de enlace de las líneas de combate.");
            FillPostExcept(Zi, "box.556", "box.127", "res.parts");
            SetBase(Rule("box.556").Pallet, 20);
            SetBase(Rule("box.127").Pallet, 20);
            SetBase(Item("res.parts"), 100);

            LaunchAirliftCommand cmd = Run(new LaunchAirliftCommand(Zi, AirMode.Drop));
            Assert.AreEqual(AirliftResult.Done, cmd.Result, cmd.Detail);
            AirSortie s = _air.Find(cmd.Number);
            Assert.AreEqual(AirMode.Drop, s.Mode);
            Assert.AreEqual(s.Positions, s.Rigs);
            Assert.AreEqual(AirliftState.MaxRigs - s.Positions, _air.Rigs, "Un equipo por posición.");
            Assert.AreEqual(AirliftState.DropMinutes, s.HandlingMinutes, 1e-9);
            StringAssert.Contains("LANZAMIENTO EN PARACAÍDAS (" + s.Positions + " EQUIPOS)", Latest(s.Label + " EN PREPARACIÓN").Message);
            var cargo = s.Cargo.ToList();
            // Cajas del puesto (las líneas de catálogo y las de combate, que el lanzamiento también completa) más lo consumido.
            Outpost zi = _outposts.Of(_catalog.Sectors.Require(Zi));
            Func<double> boxes = () => zi.Lines.Where(l => _catalog.Items[l.Item].Id.StartsWith("box.", StringComparison.Ordinal)).Sum(l => Post(Zi).Get(l.Item) + l.Consumed);
            double boxes0 = boxes();
            Until(() => s.Phase == AirPhase.Return, 60, "Pasada de lanzamiento.");
            Assert.AreEqual(s.Positions, s.Recovered + s.Scattered);
            Assert.AreEqual(s.Positions, _air.TotalDropped);
            Assert.AreEqual(s.Scattered, _air.TotalScattered);
            foreach (ConvoyLoad line in cargo)
            {
                double lost = s.Lost.Where(l => l.Item == line.Item).Sum(l => l.Amount);
                Assert.LessOrEqual(lost, line.Amount + 1e-9);
            }

            double recoveredBoxes = boxes() - boxes0;
            Assert.AreEqual(s.DeliveredBoxes, recoveredBoxes, 1.0, "Cajas recuperadas en el depósito del puesto (más lo consumido entretanto).");
            StringAssert.Contains(s.Label + " LANZA SOBRE ZONA INDUSTRIAL (ZI): LA GUARNICIÓN RECUPERA " + s.Recovered + " DE " + s.Positions, Latest(" LANZA SOBRE ").Message);
            Assert.AreEqual(0, s.BackKg, 1e-9, "No vuelve carga ni palés vacíos.");
            // 0.0.89: custodia del lanzamiento. Cada posición se recupera (entregada, o desechada si no cabe) o se dispersa (perdida).
            foreach (ConvoyLoad line in cargo)
            {
                double loaded = CargoCustody.Amount(_air.Custody.Loaded, line.Item);
                double settled = CargoCustody.Amount(_air.Custody.Delivered, line.Item) + CargoCustody.Amount(_air.Custody.Discarded, line.Item)
                    + CargoCustody.Amount(_air.Custody.Lost, line.Item);
                Assert.AreEqual(line.Amount, loaded, 1e-9);
                Assert.AreEqual(loaded, settled, 1e-6, _catalog.Items[line.Item].Id + ": lo lanzado cuadra.");
                Assert.AreEqual(s.Lost.Where(l => l.Item == line.Item).Sum(l => l.Amount), CargoCustody.Amount(_air.Custody.Lost, line.Item), 1e-9);
            }

            Core.Diagnostics.IntegrityInspection dropInspection = Core.Diagnostics.IntegrityInspection.Run(_game.Context.Services.All);
            Assert.IsTrue(dropInspection.Clean, string.Join(" | ", dropInspection.Findings));
            int rigs = _air.Rigs;
            Until(() => _air.Find(s.Number) == null, 30, "Regreso.");
            Assert.AreEqual(rigs, _air.Rigs, "Los equipos lanzados no vuelven.");
            Minutes(AirliftState.RigMinutes);
            Assert.AreEqual(rigs + 1, _air.Rigs, "Un equipo repuesto cada 3 h.");
        }

        [Test]
        public void DropLimitsPositionsToTheRigsAndRefusesWithoutThem()
        {
            Form();
            Grant(AirliftState.DropUnlock);
            Minutes(1);
            FillPostExcept(Zi, "box.556", "box.127", "res.parts");
            SetBase(Rule("box.556").Pallet, 20);
            SetBase(Rule("box.127").Pallet, 20);
            _air.GetType().GetProperty("Rigs").SetValue(_air, 2);
            LaunchAirliftCommand cmd = Run(new LaunchAirliftCommand(Zi, AirMode.Drop));
            Assert.AreEqual(AirliftResult.Done, cmd.Result, cmd.Detail);
            Assert.AreEqual(2, _air.Find(cmd.Number).Positions, "Solo dos posiciones con dos equipos.");
            Assert.AreEqual(0, _air.Rigs);
            Assert.AreEqual(AirliftResult.NoRigs, Run(new LaunchAirliftCommand(Zi, AirMode.Drop)).Result);
        }

        // ---------------------------------------------------------------- Fuego antiaéreo

        [Test]
        public void GroundFireAbortsALandingOrDownsTheAircraft()
        {
            Form();
            Factor(StatKeys.AirThreat, 100);
            SetBase(Rule("box.762").Pallet, 12);
            AirSortie hit = null;
            for (int attempt = 0; attempt < 6 && hit == null; attempt++)
            {
                FillPostExcept(Pn, "box.762");
                LaunchAirliftCommand cmd = Run(new LaunchAirliftCommand(Pn, AirMode.Land));
                Assert.AreEqual(AirliftResult.Done, cmd.Result, cmd.Detail);
                AirSortie s = _air.Find(cmd.Number);
                Assert.AreEqual(0.9, s.Threat, 1e-9, "Amenaza al tope.");
                var cargo = s.Cargo.ToList();
                int serial = s.Serial;
                double pallets = _eco.Base.Get(Rule("box.762").Pallet);
                Until(() => s.Phase != AirPhase.Loading && s.Phase != AirPhase.Outbound || _air.Find(s.Number) == null, 60, "Llegada sobre el puesto.");
                if (!s.Hit)
                {
                    Until(() => _air.Find(s.Number) == null, 60, "Regreso sin daños.");
                    continue;
                }
                hit = s;
                Assert.AreEqual(1, _air.TotalHits);
                if (_air.Find(s.Number) == null)
                {
                    Assert.IsNull(_fleet.Unit(serial), "Derribado: baja del parque.");
                    Assert.AreEqual(1, _air.TotalLost);
                    Assert.AreEqual(1, _game.Context.Counters.Get(LogisticsCounters.AirLost), 1e-9);
                    StringAssert.Contains(" DERRIBADO POR FUEGO ANTIAÉREO SOBRE PUENTE NORTE (PN)", Latest(" DERRIBADO ").Message);
                    Assert.AreEqual(Precedence.Flash, Latest(" DERRIBADO ").Precedence);
                }
                else
                {
                    Assert.IsTrue(s.Aborted);
                    Assert.AreEqual(AirPhase.Return, s.Phase, "Aborta y regresa sin descargar.");
                    Assert.Greater(s.Damage, 0);
                    Assert.AreEqual(1, _air.TotalAborted);
                    StringAssert.Contains("ABORTA EL ATERRIZAJE Y REGRESA CON LA CARGA", Latest(" BAJO FUEGO ANTIAÉREO").Message);
                    Until(() => _air.Find(s.Number) == null, 15, "Regreso.");
                    Assert.AreEqual(pallets + cargo[0].Amount, _eco.Base.Get(Rule("box.762").Pallet), 1e-9, "La carga vuelve al almacén.");
                    Assert.Less(_fleet.Unit(serial).Condition, 1);
                }
            }

            Assert.IsNotNull(hit, "Con amenaza del 90 % algún vuelo recibe fuego.");
        }

        [Test]
        public void WithoutThreatNoSortieIsHit()
        {
            Form();
            Factor(StatKeys.AirThreat, 0);
            SetBase(Rule("box.762").Pallet, 18);
            for (int i = 0; i < 3; i++)
            {
                FillPostExcept(Pn, "box.762");
                LaunchAirliftCommand cmd = Run(new LaunchAirliftCommand(Pn, AirMode.Land));
                Assert.AreEqual(AirliftResult.Done, cmd.Result, cmd.Detail);
                Until(() => _air.Find(cmd.Number) == null, 90, "Vuelo completo.");
            }

            Assert.AreEqual(0, _air.TotalHits);
            Assert.AreEqual(3, _air.TotalSorties);
        }

        // ---------------------------------------------------------------- Puente automático

        [Test]
        public void AutomaticAirBridgeFliesToIsolatedPostsAndHoldsWithoutLandingOrRigs()
        {
            Form();
            Factor(StatKeys.AirThreat, 0);
            Assert.AreEqual(AirliftResult.Done, Run(new SetAirPolicyCommand(AirPolicy.Isolated)).Result);
            Assert.AreEqual(AirliftResult.NoChange, Run(new SetAirPolicyCommand(AirPolicy.Isolated)).Result);
            StringAssert.Contains("PUENTE AÉREO AUTOMÁTICO: PUESTOS AISLADOS. VUELA A LOS PUESTOS AISLADOS POR TIERRA CON MENOS DE 1.5 DÍAS", Latest("PUENTE AÉREO AUTOMÁTICO: ").Message);
            FillPostExcept(Pn, "box.762");
            SetBase(Rule("box.762").Pallet, 20);
            Minutes(10);
            Assert.AreEqual(0, _air.Sorties.Count, "PN no está aislado: no vuela.");

            Isolate("rt.bridge", "rt.canal", "rt.riverside");
            Assert.IsTrue(_network.Outpost(_catalog.RouteNodes.Require(PnNode)).Isolated);
            Until(() => _air.Sorties.Count > 0, AirliftState.AutoEvaluateMinutes + 1, "Vuelo automático a PN.");
            AirSortie s = _air.Sorties[0];
            Assert.IsTrue(s.Auto);
            Assert.AreEqual(AirMode.Land, s.Mode);
            StringAssert.Contains("PUENTE AÉREO AUTOMÁTICO (PN AISLADO POR TIERRA, AUTONOMÍA 0 DÍAS): " + s.Label, Latest("PUENTE AÉREO AUTOMÁTICO (").Message);
            Assert.AreEqual(1, _air.AutoSorties);
            Minutes(AirliftState.AutoEvaluateMinutes * 2);
            Assert.AreEqual(1, _air.Sorties.Count, "Uno por puesto mientras va en camino.");

            Isolate("rt.industrial", "rt.ring", "rt.containment", "rt.south_ring");
            FillPostExcept(Zi, "box.556");
            Until(() => _air.AutoHold(_catalog.RouteNodes.Require("node.outpost_zi")).Length > 0, AirliftState.AutoEvaluateMinutes + 1, "ZI en espera.");
            Assert.AreEqual("SIN ZONA DE TOMA (SIN ZONA DE TOMA Y LANZAMIENTO SIN AUTORIZAR)", _air.AutoHold(_catalog.RouteNodes.Require("node.outpost_zi")));
            StringAssert.Contains("PUENTE AÉREO AUTOMÁTICO A ZI EN ESPERA: SIN ZONA DE TOMA", Latest("PUENTE AÉREO AUTOMÁTICO A ZI").Message);
            int holds = Count("PUENTE AÉREO AUTOMÁTICO A ZI EN ESPERA");
            string hold = _air.AutoHold(_catalog.RouteNodes.Require("node.outpost_zi"));
            Minutes(AirliftState.AutoEvaluateMinutes * 3);
            Assert.AreEqual(holds, Count("PUENTE AÉREO AUTOMÁTICO A ZI EN ESPERA"), "Una sola vez por motivo.");
            Assert.AreSame(hold, _air.AutoHold(_catalog.RouteNodes.Require("node.outpost_zi")), "El mismo motivo no se recompone en cada evaluación.");

            Grant(AirliftState.DropUnlock);
            SetBase(Rule("box.556").Pallet, 20);
            Until(() => _air.Sorties.Any(x => x.Target.Id == "node.outpost_zi"), AirliftState.AutoEvaluateMinutes * 2 + 2, "Lanzamiento automático a ZI.");
            Assert.AreEqual(AirMode.Drop, _air.Sorties.First(x => x.Target.Id == "node.outpost_zi").Mode);
            Assert.AreEqual(string.Empty, _air.AutoHold(_catalog.RouteNodes.Require("node.outpost_zi")));
        }

        [Test]
        public void CriticalPolicyCoversPostsBelowOneDayWithoutGroundConvoy()
        {
            Form();
            Factor(StatKeys.AirThreat, 0);
            FillPostExcept("sec.central_hospital", "box.9mm");
            SetBase(Rule("box.9mm").Pallet, 20);
            Run(new SetAirPolicyCommand(AirPolicy.Isolated));
            Minutes(AirliftState.AutoEvaluateMinutes + 1);
            Assert.AreEqual(0, _air.Sorties.Count, "HC tiene ruta: la política de aislados no vuela.");
            Run(new SetAirPolicyCommand(AirPolicy.Critical));
            Until(() => _air.Sorties.Count > 0, AirliftState.AutoEvaluateMinutes + 1, "Vuelo a HC en reserva crítica.");
            Assert.AreEqual("node.outpost_hc", _air.Sorties[0].Target.Id);
            StringAssert.Contains("PUENTE AÉREO AUTOMÁTICO (HC SIN CONVOY EN CAMINO", Latest("PUENTE AÉREO AUTOMÁTICO (").Message);
        }

        // ---------------------------------------------------------------- Autorización

        [Test]
        public void ThreeSortiesAuthorizeAirDrops()
        {
            Form();
            Factor(StatKeys.AirThreat, 0);
            Grant(AirliftState.Unlock);
            SetBase(Rule("box.762").Pallet, 18);
            var unlocks = _game.Context.Services.Get<UnlockState>();
            for (int i = 0; i < 3; i++)
            {
                Assert.IsFalse(unlocks.IsUnlocked(AirliftState.DropUnlock));
                FillPostExcept(Pn, "box.762");
                LaunchAirliftCommand cmd = Run(new LaunchAirliftCommand(Pn, AirMode.Land));
                Assert.AreEqual(AirliftResult.Done, cmd.Result, cmd.Detail);
                Until(() => _air.Find(cmd.Number) == null, 90, "Vuelo completo.");
            }

            Until(() => unlocks.IsUnlocked(AirliftState.DropUnlock), 5, "Lanzamiento autorizado tras 3 vuelos.");
            Until(() => _air.RigsIssued, 3, "Equipos entregados.");
        }

        // ---------------------------------------------------------------- Guardado

        [Test]
        public void SaveAndLoadMidFlightKeepTheSortieAndEvolveIdentically()
        {
            Form();
            Grant(AirliftState.DropUnlock);
            Minutes(1);
            Run(new SetAirPolicyCommand(AirPolicy.Critical));
            FillPostExcept(Pn, "box.762");
            FillPostExcept(Zi, "box.556");
            SetBase(Rule("box.762").Pallet, 20);
            SetBase(Rule("box.556").Pallet, 20);
            Assert.AreEqual(AirliftResult.Done, Run(new LaunchAirliftCommand(Pn, AirMode.Land)).Result);
            Assert.AreEqual(AirliftResult.Done, Run(new LaunchAirliftCommand(Zi, AirMode.Drop)).Result);
            Until(() => _air.Sorties.Any(x => x.Phase == AirPhase.Outbound), 40, "En vuelo.");

            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg, null, AirCatalog()), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                AirliftState air = load.Game.Context.Services.Get<AirliftState>();
                FleetState fleet = load.Game.Context.Services.Get<FleetState>();
                Assert.AreEqual(_air.Sorties.Count, air.Sorties.Count);
                Assert.AreEqual(_air.Policy, air.Policy);
                Assert.AreEqual(_air.Rigs, air.Rigs);
                for (int i = 0; i < air.Sorties.Count; i++)
                {
                    AirSortie a = _air.Sorties[i], b = air.Sorties[i];
                    Assert.AreEqual(a.Label, b.Label);
                    Assert.AreEqual(a.Phase, b.Phase);
                    Assert.AreEqual(a.LegKm, b.LegKm, 1e-9);
                    Assert.AreEqual(FleetUnitStatus.Assigned, fleet.Unit(b.Serial).Status);
                    Assert.AreEqual(b.Label, fleet.Unit(b.Serial).Assignment);
                }

                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(120);
                load.Game.Step(120L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                Assert.AreEqual(_air.TotalSorties, air.TotalSorties);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        // ---------------------------------------------------------------- Presentación

        [Test]
        public void ModelShowsAircraftTargetsAndSortiesAndLaunchesFromTheRow()
        {
            var model = new AirliftModel();
            model.Refresh(_game);
            Assert.IsFalse(model.Visible);
            Assert.AreEqual(string.Empty, AirliftModel.DashboardText(_game));
            Form();
            Factor(StatKeys.AirThreat, 0);
            model.Refresh(_game);
            Assert.IsTrue(model.Visible, "Visible con helicópteros en el parque.");
            Assert.AreEqual(2, model.Aircraft.Count);
            Assert.AreEqual("LISTO", model.Aircraft[0].StateText);
            StringAssert.StartsWith("PUENTE AÉREO: 2 HELICÓPTEROS LISTOS DE 2 · 0 VUELOS EN CURSO", model.StatusText);
            Assert.AreEqual("PUENTE AÉREO AUTOMÁTICO: SOLO POR ORDEN", model.PolicyText);
            StringAssert.StartsWith("LANZAMIENTO SIN AUTORIZAR: 0/3 VUELOS", model.RigsText);
            Assert.AreEqual(6, model.Targets.Count);
            AirTargetRow pn = model.Targets.First(t => t.SectorId == Pn);
            AirTargetRow zi = model.Targets.First(t => t.SectorId == Zi);
            StringAssert.StartsWith("ZONA DE TOMA IMPROVISADA · 16 KM EN LÍNEA RECTA · 5 MIN DE VUELO", pn.RouteText);
            StringAssert.StartsWith("POR TIERRA: ", pn.GroundText);
            Assert.IsFalse(zi.HasLanding);
            Assert.AreEqual("SIN ZONA DE TOMA: SOLO LANZAMIENTO", zi.LandBlock);
            Assert.AreEqual("LANZAMIENTO SIN AUTORIZAR", zi.DropBlock);
            Assert.AreEqual("PUESTO CUBIERTO PARA 3 DÍAS", pn.LoadText, "Dotación inicial de 3 días.");
            string ground = pn.GroundText;
            model.Refresh(_game);
            Assert.AreSame(ground, model.Targets.First(t => t.SectorId == Pn).GroundText, "Sin ciclo ni orden de por medio, el panel conserva lo que compuso.");
            Assert.IsFalse(pn.CanLand);

            FillPostExcept(Pn, "box.762");
            SetBase(Rule("box.762").Pallet, 20);
            model.Refresh(_game);
            pn = model.Targets.First(t => t.SectorId == Pn);
            Assert.IsTrue(pn.CanLand, pn.LandBlock);
            StringAssert.StartsWith("PRÓXIMO VUELO (ATERRIZAJE): ", pn.LoadText);
            StringAssert.Contains("PALÉ 7.62MM", pn.LoadText, "3 días de 8 cajas: un palé.");
            LaunchAirliftCommand cmd = AirliftModel.Launch(_game, pn, AirMode.Land);
            Assert.IsNotNull(cmd);
            _game.Step(1);
            Assert.AreEqual(AirliftResult.Done, cmd.Result, cmd.Detail);
            Assert.IsNull(AirliftModel.Launch(_game, zi, AirMode.Land), "Sin zona de toma no se ordena.");
            model.Refresh(_game);
            Assert.AreEqual(1, model.Sorties.Count);
            SortieRow row = model.Sorties[0];
            StringAssert.StartsWith(_air.Sorties[0].Label + " · " + Helo(0).Callsign + " · BC › PN · ATERRIZAJE", row.Title);
            StringAssert.StartsWith("CARGANDO EN BASE CENTRAL · DESPEGUE EN ", row.PhaseText);
            Assert.AreEqual("EN VUELO 1", model.Aircraft[0].StateText);
            StringAssert.Contains("1 VUELO EN CAMINO", model.Targets.First(t => t.SectorId == Pn).FlightsText);
            Assert.AreEqual("PUENTE AÉREO: 1 VUELO EN CURSO · 1/2 HELICÓPTEROS LISTOS", AirliftModel.DashboardText(_game), "Sin aislados ni política no se añade nada.");
            Until(() => _air.Sorties.Count > 0 && _air.Sorties[0].Phase == AirPhase.Outbound, 40, "En vuelo.");
            Minutes(2);
            model.Refresh(_game);
            StringAssert.StartsWith("EN VUELO A PN · LLEGADA EN ", model.Sorties[0].PhaseText);
            Assert.Greater(model.Sorties[0].Progress, 0);

            SetAirPolicyCommand policy = AirliftModel.CyclePolicy(_game, model);
            _game.Step(1);
            Assert.AreEqual(AirPolicy.Isolated, policy.Policy);
            model.Refresh(_game);
            Assert.AreEqual("PUENTE AÉREO AUTOMÁTICO: PUESTOS AISLADOS", model.PolicyText);
            StringAssert.EndsWith(" HELICÓPTEROS LISTOS · AUTOMÁTICO", AirliftModel.DashboardText(_game));

            Isolate("rt.industrial", "rt.ring", "rt.containment", "rt.south_ring");
            FillPostExcept(Zi, "box.556");
            Minutes(AirliftState.AutoEvaluateMinutes + 1);
            model.Refresh(_game);
            zi = model.Targets.First(t => t.SectorId == Zi);
            Assert.IsTrue(zi.Isolated);
            StringAssert.StartsWith("AISLADO POR TIERRA", zi.GroundText);
            Assert.IsTrue(zi.AutoHeld);
            Assert.IsTrue(model.Alert);
            Assert.IsTrue(AirliftModel.DashboardAlert(_game));
            StringAssert.Contains("AISLADOS: ZI", AirliftModel.DashboardText(_game));
        }

        [Test]
        public void PreviewDoesNotRecomposeForBaseFuelThatStillFillsTheSameCans()
        {
            Form();
            Factor(StatKeys.AirThreat, 0);
            FillPostExcept(Pn, "res.fuel");
            double reserve = AirliftState.BaseFuelReserve;
            ItemId fuel = Item("res.fuel");
            SetBase(fuel, reserve + 250.5);
            var model = new AirliftModel();
            model.Refresh(_game);
            string load = model.Targets.First(t => t.SectorId == Pn).LoadText;
            Assert.AreEqual("PRÓXIMO VUELO (ATERRIZAJE): " + ConvoyPlanner.AmountText(_catalog, fuel, 100), load, "Tres días de gasóleo en bidones.");

            // Mientras caben los mismos bidones sobre la reserva, la vista previa no recompone.
            SetBase(fuel, reserve + 100.25);
            model.Refresh(_game);
            Assert.AreSame(load, model.Targets.First(t => t.SectorId == Pn).LoadText, "Siguen cabiendo cinco bidones.");
            SetBase(fuel, reserve + 99.5);
            model.Refresh(_game);
            load = model.Targets.First(t => t.SectorId == Pn).LoadText;
            Assert.AreEqual("PRÓXIMO VUELO (ATERRIZAJE): " + ConvoyPlanner.AmountText(_catalog, fuel, 80), load, "Un bidón menos.");
            SetBase(fuel, reserve + 80.25);
            model.Refresh(_game);
            Assert.AreSame(load, model.Targets.First(t => t.SectorId == Pn).LoadText, "Los mismos cuatro bidones.");

            // En todo el barrido, lo mismo que compone el planificador, y lo que cargaba con lo disponible de siempre.
            int compared = 0;
            for (double have = reserve - 3; have < reserve + 130; have += 0.37)
            {
                SetBase(fuel, have);
                model.Refresh(_game);
                double exact = _eco.Base.Get(fuel);
                bool needed;
                var loads = AirPlanner.Compose(_catalog, _dock, _convoys, _air, _fleet, _eco.Base, _catalog.RouteNodes.Require(PnNode), 1, 6, 2500, out needed);
                double liters = Math.Min(100, Math.Floor(Math.Max(0, exact - reserve) / AirliftState.FuelStep + 1e-9) * AirliftState.FuelStep);
                Assert.AreEqual(liters, loads.Where(l => l.Item == fuel).Sum(l => l.Amount), 1e-9, "Con " + exact);
                string want = loads.Count > 0
                    ? "PRÓXIMO VUELO (ATERRIZAJE): " + AirPlanner.CargoText(_catalog, loads)
                    : "BASE CENTRAL SIN EXISTENCIAS DE LO QUE CONSUME EL PUESTO";
                Assert.AreEqual(want, model.Targets.First(t => t.SectorId == Pn).LoadText, "Con " + exact);
                compared++;
            }

            Assert.AreEqual(360, compared);
        }
    }
}
