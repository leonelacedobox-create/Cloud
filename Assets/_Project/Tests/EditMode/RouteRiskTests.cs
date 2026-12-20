using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.30: riesgo en ruta de los convoyes (emboscadas, escolta, pérdidas de carga y averías).</summary>
    public sealed class RouteRiskTests
    {
        private const string Plt = "plt.762";
        private const string Pn = "sec.north_bridge";
        private const string Box = "box.762";

        private GameManager _game;
        private ConvoyState _convoys;
        private FleetState _fleet;
        private RouteNetworkState _routes;
        private EconomyState _eco;
        private GameCatalog _catalog;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _convoys = _game.Context.Services.Get<ConvoyState>();
            _fleet = _game.Context.Services.Get<FleetState>();
            _routes = _game.Context.Services.Get<RouteNetworkState>();
            _eco = _game.Context.Services.Get<EconomyState>();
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
        }

        private void Minutes(int minutes) => _game.Step((long)minutes * _tps);

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        /// <summary>Multiplica una estadística por <paramref name="factor"/> (riesgo en ruta o averías).</summary>
        private void Factor(string stat, double factor) =>
            _game.Context.Modifiers.SetSource("test." + stat, new[] { new StatModifier(stat, ModifierKind.Multiply, factor) });

        private ItemId Item(string key) => _eco.Catalog.Require(key);

        private double Amount(string key) => _eco.Base.Get(Item(key));

        private void SetStock(string key, double amount)
        {
            ItemId item = Item(key);
            if (_eco.Base.Capacity(item) < amount) _eco.Base.SetCapacity(item, amount);
            _eco.Base.SetAmount(item, amount);
        }

        private FleetUnit Unit(string callsign) => _fleet.Find(callsign);

        private static double Load(System.Collections.Generic.List<ConvoyLoad> loads, ItemId item) => loads.Where(l => l.Item.Index == item.Index).Sum(l => l.Amount);

        private LogEntry Latest(string text) => _game.Log.FindLatestContaining(text);

        private void Until(Func<bool> condition, int maxMinutes, string what)
        {
            for (int i = 0; i < maxMinutes; i++)
            {
                if (condition()) return;
                Minutes(1);
            }

            Assert.IsTrue(condition(), what);
        }

        private Convoy Dispatch(int[] serials, params (string, double)[] cargo)
        {
            DispatchConvoyCommand cmd = Run(new DispatchConvoyCommand(Pn, serials, cargo));
            Assert.AreEqual(ConvoyOrderResult.Done, cmd.Result, cmd.Detail);
            return _convoys.Find(cmd.Number);
        }

        /// <summary>Da de alta un camión blindado (30 h de nave) y espera a que esté listo.</summary>
        private FleetUnit BuildArmored()
        {
            Grant("unl.fleet.armored");
            SetStock(ItemKeys.Scrap, 2400);
            SetStock(ItemKeys.Brass, 200);
            SetStock(ItemKeys.SpareParts, 120);
            Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.armored")).Result);
            Until(() => Unit("BLD-01") != null && Unit("BLD-01").Ready, 32 * 60, "Camión blindado de alta y repostado.");
            return Unit("BLD-01");
        }

        [Test]
        public void FormulasSplitRiskPerKilometreAndWeighRoadWearAndLoad()
        {
            const double risk = 0.2;
            double half = ConvoyHazards.ContactChance(risk, 10, 5);
            Assert.AreEqual(risk, 1 - (1 - half) * (1 - half), 1e-12, "Dos mitades del tramo suman el riesgo de un tránsito.");
            Assert.AreEqual(risk, ConvoyHazards.ContactChance(risk, 10, 10), 1e-12);
            Assert.AreEqual(0, ConvoyHazards.ContactChance(0, 10, 5));
            Assert.AreEqual(0, ConvoyHazards.ContactChance(risk, 10, 0));
            Assert.AreEqual(1, ConvoyHazards.ContactChance(1, 10, 1));

            double fresh = ConvoyHazards.BreakdownChance(1, RoadClass.Road, 10, 1, 1);
            Assert.AreEqual(1 - Math.Exp(-ConvoyHazards.BreakdownPerKm * 10), fresh, 1e-12);
            Assert.Greater(ConvoyHazards.BreakdownChance(0.5, RoadClass.Road, 10, 1, 1), fresh, "Chasis gastado: más averías.");
            Assert.Greater(ConvoyHazards.BreakdownChance(1, RoadClass.Track, 10, 1, 1), fresh, "Pista: más averías.");
            Assert.Less(ConvoyHazards.BreakdownChance(1, RoadClass.Highway, 10, 1, 1), fresh, "Autovía: menos averías.");
            Assert.Less(ConvoyHazards.BreakdownChance(1, RoadClass.Road, 10, 0, 1), fresh, "En vacío: menos averías.");
            Assert.AreEqual(0, ConvoyHazards.BreakdownChance(1, RoadClass.Road, 10, 1, 0));
            Assert.AreEqual(0.36, ConvoyHazards.RoundTrip(0.2), 1e-12);
            Assert.AreEqual(0.225, ConvoyHazards.ExpectedLoss(0), 1e-12);

            Assert.IsNotNull(_catalog.Vehicles.Require("veh.armored").Escort, "El blindado lleva armamento de escolta.");
            foreach (string id in new[] { "veh.pickup", "veh.truck6x6", "veh.tanker", "veh.helo" })
            {
                Assert.IsNull(_catalog.Vehicles.Require(id).Escort, id);
            }

            Form();
            int[] serials = { Unit("LIG-01").Serial, Unit("TTE-01").Serial };
            Assert.AreEqual(0.12, ConvoyHazards.Protection(_fleet, serials), 1e-12, "Protección: el blindaje máximo.");
            Assert.IsNull(ConvoyHazards.Escort(_fleet, serials));
            RoutePlan plan = RoutePlanner.Plan(_routes, _routes.Base, _catalog.OutpostOf(_catalog.Sectors.Require(Pn)), 50);
            Assert.IsTrue(plan.Reachable);
            double clear = plan.Legs.Aggregate(1.0, (p, e) => p * (1 - _routes.Risk(e)));
            Assert.AreEqual(1 - clear, ConvoyHazards.PathRisk(_routes, plan.Legs), 1e-12);
            Assert.AreEqual(plan.Risk, ConvoyHazards.PathRisk(_routes, plan.Legs), 1e-9, "Mismo riesgo que el plan del centro de rutas.");
        }

        [Test]
        public void AmbushWithoutEscortLosesPartOfEachLineDamagesVehiclesAndHalts()
        {
            TestGames.NoUpkeep(_game);
            Form();
            Factor(StatKeys.LogisticsBreakdown, 0);
            Factor(StatKeys.LogisticsRisk, 1000);
            SetStock(Plt, 10);
            SetStock(ItemKeys.SpareParts, 40);
            FleetUnit truck = Unit("TTE-01");
            double condition = truck.Condition;
            Convoy c = Dispatch(new[] { truck.Serial }, (Plt, 10), (ItemKeys.SpareParts, 40));
            double mass = c.MassKg;
            Until(() => c.Ambushes > 0, 180, "Riesgo al 95 % por tránsito: contacto en el primer tramo.");

            Assert.AreEqual(ConvoyHalt.Contact, c.Halt);
            Assert.That(c.HaltTotal, Is.InRange(ConvoyHazards.MinContactMinutes, ConvoyHazards.MaxContactMinutes), "Sin escolta, detención completa.");
            Assert.AreEqual(1, _convoys.TotalAmbushes);
            Assert.AreEqual(0, _convoys.TotalRepelled);
            ItemId plt = Item(Plt);
            ItemId parts = Item(ItemKeys.SpareParts);
            Assert.AreEqual(10, Load(c.Cargo, plt) + Load(c.Lost, plt), 1e-9, "Lo que viaja más lo perdido es lo cargado.");
            Assert.AreEqual(40, Load(c.Cargo, parts) + Load(c.Lost, parts), 1e-9);
            Assert.Greater(c.LostKg, 0, "Sin escolta se pierde carga.");
            Assert.Greater(Load(c.Lost, parts), 0, "Pérdida en cada línea: los repuestos también.");
            Assert.LessOrEqual(Load(c.Lost, parts), Math.Ceiling(40 * ConvoyHazards.MaxLoss * (1 - 0.12)), "Pérdida acotada por el blindaje del camión.");
            Assert.AreEqual(mass - c.LostKg, c.MassKg, 1e-6);
            Assert.AreEqual(ConvoySystem.MassOf(_eco.Catalog, c.Cargo) + c.TareKg, c.MassKg, 1e-6, "La masa de ida sigue a la carga.");
            Assert.AreEqual(c.MassKg, c.UnitLoadKg.Sum(), 1e-6);
            Assert.AreEqual(Load(c.Cargo, plt), c.Pallets, 1e-9);
            Assert.AreEqual(Load(c.Lost, plt), _convoys.LostAmount(plt), 1e-9);
            Assert.AreEqual(c.LostKg, _convoys.TotalLostKg, 1e-9);
            Assert.AreEqual(1, _game.Context.Counters.Get(LogisticsCounters.ConvoyAmbushes), 1e-9);
            Assert.AreEqual(c.LostKg, _game.Context.Counters.Get(LogisticsCounters.ConvoyLostKg), 1e-6);
            Assert.Less(truck.Condition, condition - ConvoyHazards.MinDamage * (1 - 0.12) + 1e-9, "Daño de chasis por el contacto.");
            RouteEdgeState leg = c.Leg ?? _routes.Edge("rt.n1");
            Assert.GreaterOrEqual(leg.Activity, ConvoyHazards.AmbushActivity - 1e-9, "La emboscada eleva la actividad hostil del tramo.");
            LogEntry report = Latest("EMBOSCADO EN");
            Assert.IsTrue(report.IsValid);
            Assert.AreEqual(Precedence.Immediate, report.Precedence);
            StringAssert.StartsWith("CONTACTO: CONVOY " + c.Number + " EMBOSCADO EN ", report.Message);
            StringAssert.Contains("SIN ESCOLTA. PERDIDOS: ", report.Message);
            StringAssert.Contains("DAÑOS DE CHASIS: TTE-01 −", report.Message);

            // Detenido hasta reagrupar; después reanuda.
            Factor(StatKeys.LogisticsRisk, 0);
            double km = c.Km;
            int wait = (int)Math.Round(c.HaltMinutes);
            Minutes(wait - 1);
            Assert.AreEqual(km, c.Km, 1e-9, "Detenido para reagrupar.");
            Assert.AreEqual(ConvoyHalt.Contact, c.Halt);
            Assert.Greater(ConvoySystem.EtaMinutes(_routes, c), c.HaltMinutes, "La llegada estimada incluye la detención.");
            Minutes(1);
            Assert.AreNotEqual(ConvoyHalt.Contact, c.Halt);
            Assert.IsTrue(Latest("CONVOY " + c.Number + " REAGRUPADO TRAS EL CONTACTO: REANUDA LA MARCHA").IsValid);

            // Conservación al cerrar el viaje: entregado + perdido + de vuelta en base = cargado.
            int number = c.Number;
            Until(() => _convoys.Find(number) == null, 3000, "Convoy de regreso.");
            Stockpile depot = _convoys.Depot(_catalog.Sectors.Require(Pn));
            Assert.AreEqual(10, _convoys.TotalPallets + _convoys.LostAmount(plt) + Amount(Plt), 1e-9);
            Assert.AreEqual(40, depot.Get(parts) + _convoys.LostAmount(parts) + Amount(ItemKeys.SpareParts), 1e-9);
            StringAssert.Contains("INCIDENCIAS EN RUTA: 1 EMBOSCADA", Latest("CONVOY " + number + " DE REGRESO EN BASE CENTRAL").Message);
        }

        [Test]
        public void ArmedArmoredEscortRepelsAmbushWithoutLossSpendingAmmunition()
        {
            Form();
            FleetUnit escort = BuildArmored();
            SetStock(Box, 20);
            Until(() => escort.Ammo >= escort.Loadout, 10, "El blindado completa su dotación en el parque.");
            Assert.AreEqual(4, escort.Loadout);
            Factor(StatKeys.LogisticsBreakdown, 0);
            Factor(StatKeys.LogisticsRisk, 1000);
            Factor(StatKeys.EscortFirepower, 10);
            SetStock(Plt, 8);
            FleetUnit truck = Unit("TTE-01");
            Convoy c = Dispatch(new[] { truck.Serial, escort.Serial }, (Plt, 8));
            Assert.AreSame(escort, ConvoyHazards.Escort(_fleet, c.Serials));
            double armored = escort.Condition;
            double mass = c.MassKg;
            Until(() => c.Ambushes > 0, 240, "Contacto en el primer tramo.");

            Assert.AreEqual(1, _convoys.TotalRepelled, "Potencia de fuego sobrada: la escolta rechaza la emboscada.");
            Assert.AreEqual(0, _convoys.TotalContained);
            Assert.AreEqual(0, c.LostKg);
            Assert.AreEqual(0, c.Lost.Count);
            Assert.AreEqual(8, Load(c.Cargo, Item(Plt)), 1e-9, "Sin pérdida de carga.");
            Assert.AreEqual(mass, c.MassKg, 1e-9);
            Assert.That(c.HaltTotal, Is.InRange(ConvoyHazards.MinContactMinutes * ConvoyHazards.RepelledFactor, ConvoyHazards.MaxContactMinutes * ConvoyHazards.RepelledFactor));
            Assert.LessOrEqual(armored - escort.Condition, ConvoyHazards.MaxDamage * (1 - 0.55) * ConvoyHazards.RepelledFactor + 0.01, "El blindaje absorbe el daño.");
            Assert.GreaterOrEqual(c.EscortBoxes, 1, "Cada combate gasta munición.");
            Assert.AreEqual(4 - c.EscortBoxes, escort.Ammo, 1e-9);
            Assert.AreEqual(c.EscortBoxes, _convoys.ExpendedAmount(Item(Box)), 1e-9);
            Assert.AreEqual(c.EscortBoxes, _game.Context.Counters.Get(LogisticsCounters.EscortBoxes), 1e-9);
            Assert.AreEqual(1, _game.Context.Counters.Get(LogisticsCounters.EscortRepelled), 1e-9);
            StringAssert.Contains("LA ESCOLTA (BLD-01) RECHAZA EL ATAQUE SIN PÉRDIDA DE CARGA: CONSUMO ", Latest("EMBOSCADO EN").Message);
            Assert.IsFalse(Latest("VEHÍCULOS CALCINADOS").IsValid, "Ataque rechazado: no quedan vehículos calcinados en la vía.");
        }

        [Test]
        public void UnarmedArmoredTruckGivesNoEscort()
        {
            Form();
            SetStock(Box, 0);
            FleetUnit armored = BuildArmored();
            int[] serials = { armored.Serial };
            Assert.AreEqual(0, armored.Ammo, 1e-12, "Sin cajas en la base no hay dotación.");
            Assert.IsFalse(armored.Armed);
            Assert.IsTrue(armored.Ready, "El blindado de carga sale sin munición, como camión.");
            Assert.IsNull(ConvoyHazards.Escort(_fleet, serials), "Sin munición no escolta.");
            Assert.AreEqual(0, ConvoyHazards.Firepower(_fleet, serials, 1), 1e-12);
        }

        [Test]
        public void BreakdownsAreRepairedOnTheRoadFasterWithSparePartsAboard()
        {
            TestGames.NoUpkeep(_game);
            Form();
            Factor(StatKeys.LogisticsRisk, 0);
            Factor(StatKeys.LogisticsBreakdown, 1000);
            SetStock(Plt, 2);
            SetStock(ItemKeys.SpareParts, 10);
            Convoy bare = Dispatch(new[] { Unit("LIG-01").Serial }, (Plt, 1));
            Convoy spares = Dispatch(new[] { Unit("LIG-02").Serial }, (Plt, 1), (ItemKeys.SpareParts, 10));
            Until(() => bare.Breakdowns > 0 && spares.Breakdowns > 0, 120, "Averías forzadas en el primer minuto de marcha.");

            Assert.AreEqual(ConvoyHalt.Repair, bare.Halt);
            Assert.That(bare.HaltTotal, Is.InRange(ConvoyHazards.MinRepairMinutes, ConvoyHazards.MaxRepairMinutes));
            Assert.AreEqual(0, bare.PartsUsed);
            Assert.AreEqual(ConvoyHalt.Repair, spares.Halt);
            Assert.That(spares.HaltTotal, Is.InRange(ConvoyHazards.MinRepairMinutes * ConvoyHazards.PartsRepairFactor,
                ConvoyHazards.MaxRepairMinutes * ConvoyHazards.PartsRepairFactor), "Con repuestos a bordo, la mitad del tiempo.");
            ItemId parts = Item(ItemKeys.SpareParts);
            Assert.AreEqual(ConvoyHazards.RepairParts, spares.PartsUsed, 1e-9);
            Assert.AreEqual(10 - ConvoyHazards.RepairParts, Load(spares.Cargo, parts), 1e-9, "Los repuestos se toman de la carga.");
            Assert.AreEqual(ConvoySystem.MassOf(_eco.Catalog, spares.Cargo) + spares.TareKg, spares.MassKg, 1e-6);
            Assert.AreEqual(2, _convoys.TotalBreakdowns);
            Assert.AreEqual(2, _game.Context.Counters.Get(LogisticsCounters.ConvoyBreakdowns), 1e-9);
            Assert.AreEqual(0, _convoys.TotalAmbushes);
            StringAssert.Contains("REPARACIÓN EN RUTA CON 2 LOTES DE REPUESTOS DE LA CARGA: ", Latest("CONVOY " + spares.Number + ": AVERÍA").Message);
            StringAssert.StartsWith("CONVOY " + bare.Number + ": AVERÍA EN LIG-01 (", Latest("CONVOY " + bare.Number + ": AVERÍA").Message);
            Assert.AreEqual(Precedence.Priority, Latest("CONVOY " + bare.Number + ": AVERÍA").Precedence);

            // Con averías continuas, alguna es grave: la unidad queda a remolque.
            double before = Unit("LIG-01").Condition;
            Until(() => bare.Towing, 1500, "Avería grave en una de cada diez.");
            Assert.IsTrue(Latest("AVERÍA GRAVE EN LIG-01").IsValid);
            Assert.Less(Unit("LIG-01").Condition, before - ConvoyHazards.SevereDamage + 1e-9);

            Factor(StatKeys.LogisticsBreakdown, 0);
            int a = bare.Number;
            int b = spares.Number;
            Until(() => _convoys.Find(a) == null && _convoys.Find(b) == null, 3000, "Convoyes de regreso.");
            Stockpile depot = _convoys.Depot(_catalog.Sectors.Require(Pn));
            Assert.AreEqual(10, depot.Get(parts) + _convoys.TotalPartsUsed + Amount(ItemKeys.SpareParts), 1e-9, "Repuestos: entregados + consumidos + de vuelta.");
            Assert.GreaterOrEqual(_convoys.TotalPartsUsed, ConvoyHazards.RepairParts);
        }

        [Test]
        public void HazardStateIsDeterministicAndSurvivesSaveLoadDuringContact()
        {
            Form();
            Factor(StatKeys.LogisticsBreakdown, 0);
            Factor(StatKeys.LogisticsRisk, 1000);
            SetStock(Plt, 12);
            Convoy c = Dispatch(new[] { Unit("TTE-01").Serial }, (Plt, 12));
            Until(() => c.Halt == ConvoyHalt.Contact && c.HaltMinutes > 3, 240, "Contacto.");
            Factor(StatKeys.LogisticsBreakdown, 1);
            Factor(StatKeys.LogisticsRisk, 3);

            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                foreach (string stat in new[] { StatKeys.LogisticsBreakdown, StatKeys.LogisticsRisk })
                {
                    load.Game.Context.Modifiers.SetSource("test." + stat, _game.Context.Modifiers.GetSource("test." + stat));
                }

                ConvoyState state = load.Game.Context.Services.Get<ConvoyState>();
                Convoy restored = state.Find(c.Number);
                Assert.AreEqual(ConvoyHalt.Contact, restored.Halt);
                Assert.AreEqual(c.HaltMinutes, restored.HaltMinutes, 1e-12);
                Assert.AreEqual(c.HaltTotal, restored.HaltTotal, 1e-12);
                Assert.AreEqual(c.Ambushes, restored.Ambushes);
                Assert.AreEqual(c.LostKg, restored.LostKg, 1e-12);
                Assert.AreEqual(c.Lost.Count, restored.Lost.Count);
                Assert.AreEqual(_convoys.TotalLostKg, state.TotalLostKg, 1e-12);
                Assert.AreEqual(_convoys.Lost.Count, state.Lost.Count);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                _game.Step(600L * _tps);
                load.Game.Step(600L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "El flujo de riesgo en ruta se guarda con la partida.");
                Assert.AreEqual(_convoys.TotalAmbushes, state.TotalAmbushes);
                Assert.AreEqual(_convoys.TotalBreakdowns, state.TotalBreakdowns);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void PanelShowsItineraryRiskEscortAndIncidents()
        {
            Form();
            var model = new ConvoyModel();
            model.Refresh(_game);
            ConvoySectorRow row = model.Sectors.Single(s => s.SectorId == Pn);
            StringAssert.StartsWith("RIESGO DE CONTACTO ", row.RiskText);
            StringAssert.Contains(" IDA Y VUELTA · ", row.RiskText);
            RoutePlan plan = RoutePlanner.Plan(_routes, _routes.Base, _catalog.OutpostOf(_catalog.Sectors.Require(Pn)), RouteNetworkSystem.ReferenceSpeed(_routes));
            Assert.AreEqual(ConvoyHazards.RoundTrip(ConvoyHazards.PathRisk(_routes, plan.Legs)), row.Risk, 1e-9);
            Assert.IsFalse(row.RiskHigh);
            Assert.IsFalse(model.EscortReady);
            StringAssert.StartsWith("SIN VEHÍCULOS DE ESCOLTA", model.EscortText);
            Assert.AreEqual("SIN INCIDENCIAS EN RUTA", model.IncidentText);

            Factor(StatKeys.LogisticsBreakdown, 0);
            Factor(StatKeys.LogisticsRisk, 1000);
            Minutes(1);
            model.Refresh(_game);
            Assert.IsTrue(row.RiskHigh);
            Assert.IsTrue(row.EscortAuto, "Política por defecto: escolta con riesgo alto.");
            Assert.IsFalse(row.EscortCovered);
            StringAssert.EndsWith("SIN ESCOLTA LISTA", row.RiskText);
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetEscortPolicyCommand(EscortPolicy.Never, 1)).Result);
            model.Refresh(_game);
            StringAssert.EndsWith("ESCOLTA RECOMENDADA", row.RiskText);

            SetStock(Plt, 12);
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetManifestLineCommand(Plt, 2)).Result);
            model.Refresh(_game);
            StringAssert.StartsWith("CABE EN ", model.ManifestFitText);
            StringAssert.Contains(" · SIN ESCOLTA", model.ManifestFitText);
            Convoy c = Dispatch(new[] { Unit("TTE-01").Serial }, (Plt, 12));
            model.Refresh(_game);
            ConvoyRow convoy = model.Convoys.Single();
            StringAssert.StartsWith("SIN ESCOLTA · RIESGO RESTANTE ", convoy.RiskText);
            Assert.IsFalse(convoy.Escorted);
            Assert.AreEqual(string.Empty, convoy.IncidentText);

            Until(() => c.Halt == ConvoyHalt.Contact, 240, "Contacto.");
            model.Refresh(_game);
            convoy = model.Convoys.Single();
            Assert.IsTrue(convoy.Contact);
            Assert.IsTrue(convoy.Halted);
            Assert.IsTrue(convoy.Hit);
            StringAssert.StartsWith("CONTACTO EN ", convoy.PhaseText);
            StringAssert.Contains(": REAGRUPANDO · REANUDA EN ", convoy.PhaseText);
            StringAssert.StartsWith("1 EMBOSCADA, ", convoy.IncidentText);
            StringAssert.Contains(" PERDIDOS", convoy.IncidentText);
            StringAssert.StartsWith("INCIDENCIAS EN RUTA: 1 EMBOSCADA · 0 AVERÍAS · ", model.IncidentText);
            Assert.IsTrue(model.Alert);
        }
    }
}
