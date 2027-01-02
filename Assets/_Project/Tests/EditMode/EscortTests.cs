using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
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
using Retaguardia.Logistics;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.31: escoltas armadas de convoyes (vehículo de escolta, dotación de munición, combate y política automática).</summary>
    public sealed class EscortTests
    {
        private const string Plt = "plt.762";
        private const string Box = "box.762";
        private const string Pn = "sec.north_bridge";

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

        /// <summary>Da de alta un vehículo de escolta (10 h de nave) con las cajas indicadas en la base y espera a que llegue al parque.</summary>
        private FleetUnit BuildEscort(string callsign, double boxes)
        {
            Grant("unl.fleet.escort");
            SetStock(ItemKeys.Scrap, 700);
            SetStock(ItemKeys.Brass, 60);
            SetStock(ItemKeys.SpareParts, 30);
            SetStock(Box, boxes);
            Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.escort")).Result);
            Until(() => Unit(callsign) != null, 11 * 60, "Vehículo de escolta de alta.");
            return Unit(callsign);
        }

        private FleetUnit ReadyEscort(string callsign)
        {
            FleetUnit escort = BuildEscort(callsign, 20);
            Until(() => escort.Ready && escort.Ammo >= escort.Loadout, 120, "Escolta repostada y con la dotación completa.");
            return escort;
        }

        /// <summary>Da de alta un camión blindado (30 h de nave) sin munición 7.62 en Base Central y espera a que esté listo.</summary>
        private FleetUnit BuildArmored()
        {
            Grant("unl.fleet.armored");
            SetStock(ItemKeys.Scrap, 2400);
            SetStock(ItemKeys.Brass, 200);
            SetStock(ItemKeys.SpareParts, 120);
            SetStock(Box, 0);
            Assert.AreEqual(FleetOrderResult.Done, Run(new OrderVehicleCommand("veh.armored")).Result);
            Until(() => Unit("BLD-01") != null && Unit("BLD-01").Ready, 32 * 60, "Camión blindado de alta y repostado.");
            return Unit("BLD-01");
        }

        private static InMemoryCatalogSource ProjectCopy() => new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));

        private static string Rejects(string id, Action<JsonObject> change)
        {
            InMemoryCatalogSource src = ProjectCopy();
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Vehicles));
            JsonArray entries = doc.GetArray("entries");
            for (int i = 0; i < entries.Count; i++)
            {
                var o = (JsonObject)entries[i];
                if (o.GetString("id") == id) change(o);
            }

            src.Set(CatalogDocuments.Vehicles, JsonWriter.Write(doc));
            var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            return ex.Message;
        }

        [Test]
        public void CatalogDefinesEscortVehicleWithFirepowerAndAmmunition()
        {
            VehicleDefinition esc = _catalog.Vehicles.Require("veh.escort");
            Assert.AreEqual("ESC", esc.Code);
            Assert.AreEqual(VehicleRole.Escort, esc.Role);
            Assert.AreEqual(CargoRestriction.None, esc.Cargo);
            Assert.IsTrue(esc.EscortOnly);
            Assert.AreEqual(0, esc.PayloadKg);
            Assert.AreEqual(0, esc.CargoSlots);
            Assert.AreEqual("unl.fleet.escort", esc.Unlock);
            Assert.AreEqual(1.0, esc.Escort.Firepower, 1e-12);
            Assert.AreEqual(Item(Box).Index, esc.Escort.Ammo.Index);
            Assert.AreEqual(8, esc.Escort.Loadout);
            Assert.AreEqual(2, esc.Escort.BoxesPerContact, 1e-12);

            VehicleDefinition armored = _catalog.Vehicles.Require("veh.armored");
            Assert.IsFalse(armored.EscortOnly, "El blindado lleva carga y armamento.");
            Assert.AreEqual(0.6, armored.Escort.Firepower, 1e-12);
            Assert.AreEqual(4, armored.Escort.Loadout);
            Assert.AreEqual(1, _catalog.Vehicles.Count(v => v.EscortOnly));

            UnlockDefinition unlock = _catalog.Unlocks.Require("unl.fleet.escort");
            Assert.AreEqual("SECCIONES DE ESCOLTA", unlock.Name);
            StringAssert.Contains("ESCOLTA", unlock.Message);
            Assert.AreEqual("log.escort.fire", StatKeys.EscortFirepower);
            Assert.AreEqual("POTENCIA DE FUEGO DE ESCOLTA", StatLabels.NameOf(StatKeys.EscortFirepower));
        }

        [Test]
        public void CatalogRejectsInconsistentEscortDefinitions()
        {
            StringAssert.Contains("vehículo sin carga", Rejects("veh.escort", o => o.Set("payloadKg", 500)));
            StringAssert.Contains("vehículo sin carga", Rejects("veh.escort", o => o.Remove("escort")));
            StringAssert.Contains("rol Escort", Rejects("veh.pickup", o => o.Set("role", "Escort")));
            StringAssert.Contains("artículo de suministro", Rejects("veh.escort", o => o.GetObject("escort").Set("ammo", ItemKeys.Scrap)));
            StringAssert.Contains("dotación completa", Rejects("veh.escort", o => o.GetObject("escort").Set("boxesPerContact", 9)));
            StringAssert.Contains("aeronaves", Rejects("veh.helo", o => o.Set("escort", JsonReader.ParseObject("{\"firepower\":1,\"ammo\":\"box.762\",\"loadout\":4,\"boxesPerContact\":1}"))));
            StringAssert.Contains("carga útil", Rejects("veh.truck6x6", o => o.Set("slots", 0)));
        }

        [Test]
        public void FirepowerDeterrenceAndOutcomeFormulas()
        {
            Assert.AreEqual(ConvoyHazards.MinIntensity, ConvoyHazards.Intensity(0, 1, 0), 1e-12);
            Assert.AreEqual(ConvoyHazards.MaxIntensity * 1.8 * 1.5, ConvoyHazards.Intensity(1, 1.8, 1), 1e-12, "Amenaza del sector y actividad del tramo.");
            EscortProfile esc = _catalog.Vehicles.Require("veh.escort").Escort;
            Assert.AreEqual(2, ConvoyHazards.BoxesFor(esc, 1), 1e-12);
            Assert.AreEqual(1, ConvoyHazards.BoxesFor(esc, 0.2), 1e-12, "Al menos una caja por contacto.");
            Assert.AreEqual(5, ConvoyHazards.BoxesFor(esc, 2.4), 1e-12);
            Assert.AreEqual(0.2, ConvoyHazards.Deterred(0.2, 0), 1e-12);
            Assert.AreEqual(0.2 * (1 - ConvoyHazards.Deterrence), ConvoyHazards.Deterred(0.2, 1), 1e-12);
            Assert.AreEqual(0.2 * (1 - ConvoyHazards.Deterrence), ConvoyHazards.Deterred(0.2, 3), 1e-12, "La disuasión no pasa del máximo.");
            Assert.AreEqual(EscortOutcome.Unescorted, ConvoyHazards.Outcome(0, 1));
            Assert.AreEqual(EscortOutcome.Repelled, ConvoyHazards.Outcome(1, 1));
            Assert.AreEqual(EscortOutcome.Contained, ConvoyHazards.Outcome(0.5, 1));
            Assert.AreEqual(1, ConvoyHazards.Shortfall(0, 1), 1e-12);
            Assert.AreEqual(0.5, ConvoyHazards.Shortfall(0.5, 1), 1e-12);
            Assert.AreEqual(0, ConvoyHazards.Shortfall(2, 1), 1e-12);
            Assert.AreEqual(ConvoyHazards.RepelledFactor, ConvoyHazards.HaltFactor(EscortOutcome.Repelled), 1e-12);
            Assert.AreEqual(ConvoyHazards.ContainedFactor, ConvoyHazards.HaltFactor(EscortOutcome.Contained), 1e-12);
            Assert.AreEqual(1, ConvoyHazards.HaltFactor(EscortOutcome.Unescorted), 1e-12);
            Assert.IsTrue(ConvoyHazards.HighRiskTrip(ConvoyHazards.HighRisk));
            Assert.IsFalse(ConvoyHazards.HighRiskTrip(ConvoyHazards.HighRisk - 0.01));
        }

        [Test]
        public void EscortRearmsFromBaseStockAndLeavesOnlyWithHalfItsLoadout()
        {
            Form();
            FleetUnit esc = BuildEscort("ESC-01", 3);
            Minutes(3);
            Assert.AreEqual(3, esc.Ammo, 1e-12, "Carga las 3 cajas de la base.");
            Assert.AreEqual(0, Amount(Box), 1e-12);
            Assert.IsTrue(esc.Rearming);
            Assert.IsFalse(esc.Ready, "Con 3 de 8 cajas la escolta no sale.");
            Assert.IsTrue(esc.Armed);
            LogEntry alert = Latest("SIN MUNICIÓN EN BASE CENTRAL PARA COMPLETAR LAS DOTACIONES DE ESCOLTA");
            Assert.IsTrue(alert.IsValid);
            Assert.AreEqual(Precedence.Priority, alert.Precedence);
            StringAssert.Contains("ESC-01 (3/8)", alert.Message);
            Assert.IsTrue(_fleet.AmmoAlerted);
            Assert.AreEqual(ConvoyOrderResult.UnitNotReady, Run(new DispatchConvoyCommand(Pn, new[] { Unit("TTE-01").Serial, esc.Serial }, new[] { (Plt, 1.0) })).Result);

            var fleet = new FleetModel();
            fleet.Refresh(_game);
            FleetUnitRow row = fleet.Units.Single(u => u.Callsign == "ESC-01");
            Assert.IsTrue(row.Escort);
            Assert.IsTrue(row.AmmoLow);
            StringAssert.Contains("REMUNICIONANDO 3/8 CAJAS", row.StatusText);
            StringAssert.StartsWith("DOTACIÓN 3/8 CAJAS ", row.AmmoText);
            StringAssert.EndsWith("POTENCIA DE FUEGO 1.0", row.AmmoText);
            StringAssert.StartsWith("SIN CARGA · 80 KM/H", fleet.Types.Single(t => t.Id == "veh.escort").SpecText);
            StringAssert.EndsWith("POTENCIA DE FUEGO 1.0 · DOTACIÓN 8 CAJAS", fleet.Types.Single(t => t.Id == "veh.escort").SpecText);
            Assert.AreEqual(string.Empty, fleet.Units.Single(u => u.Callsign == "TTE-01").AmmoText);

            SetStock(Box, 20);
            Until(() => esc.Ammo >= 8, 5, "Rearme a 2 cajas por minuto.");
            Assert.AreEqual(20 - 5, Amount(Box), 1e-9, "Las cajas salen de las existencias.");
            Assert.AreEqual(8, _fleet.AmmoLoaded, 1e-9);
            Assert.AreEqual(8, _game.Context.Counters.Get(LogisticsCounters.EscortRearmed), 1e-9);
            Minutes(1);
            Assert.IsFalse(_fleet.AmmoAlerted);
            Assert.IsTrue(Latest("SE REANUDA EL REARME DE LAS ESCOLTAS").IsValid);
            Until(() => esc.Ready, 60, "Escolta repostada.");
            Assert.IsFalse(esc.Rearming);
        }

        [Test]
        public void AutoEscortPolicyJoinsReadyEscortsToRiskyConvoys()
        {
            Form();
            Factor(StatKeys.LogisticsBreakdown, 0);
            Factor(StatKeys.LogisticsRisk, 0);
            Assert.AreEqual(EscortPolicy.HighRisk, _convoys.EscortPolicy, "Política por defecto.");
            Assert.AreEqual(1, _convoys.EscortsPerConvoy);
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetConvoyLoadCommand(4, 2000)).Result);
            SetStock(Plt, 12);

            // Riesgo alto sin escoltas en plantilla: sale sin escolta con aviso.
            Factor(StatKeys.LogisticsRisk, 1000);
            Minutes(1);
            QuickConvoyCommand first = Run(new QuickConvoyCommand(Pn, ConvoyKind.Pallets));
            Assert.AreEqual(ConvoyOrderResult.Done, first.Result);
            Assert.AreEqual(0, first.AddedEscorts);
            LogEntry bare = Latest("SALE SIN ESCOLTA: NINGUNA ESCOLTA LISTA");
            Assert.AreEqual("CONVOY " + first.Number + " A PN: SALE SIN ESCOLTA: NINGUNA ESCOLTA LISTA EN BC (RIESGO 100 %).", bare.Message);
            Assert.AreEqual(Precedence.Priority, bare.Precedence);
            Factor(StatKeys.LogisticsRisk, 0);

            FleetUnit esc = ReadyEscort("ESC-01");
            SetStock(Plt, 12);

            // Riesgo bajo con política de riesgo alto: sin escolta.
            QuickConvoyCommand low = Run(new QuickConvoyCommand(Pn, ConvoyKind.Pallets));
            Assert.AreEqual(ConvoyOrderResult.Done, low.Result);
            Assert.AreEqual(0, low.AddedEscorts);
            Assert.IsFalse(_convoys.Find(low.Number).Serials.Contains(esc.Serial));

            // Siempre: la escolta se agrega.
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetEscortPolicyCommand(EscortPolicy.Always, 2)).Result);
            Assert.AreEqual(ConvoyOrderResult.NoChange, Run(new SetEscortPolicyCommand(EscortPolicy.Always, 2)).Result);
            Assert.AreEqual(ConvoyOrderResult.Invalid, Run(new SetEscortPolicyCommand((EscortPolicy)7, 1)).Result);
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetEscortPolicyCommand(EscortPolicy.Always, 9)).Result);
            Assert.AreEqual(ConvoyState.MaxEscorts, _convoys.EscortsPerConvoy, "Escoltas por convoy acotadas.");
            StringAssert.Contains("POLÍTICA DE ESCOLTA: SIEMPRE, 3 ESCOLTAS POR CONVOY", Latest("POLÍTICA DE ESCOLTA").Message);
            QuickConvoyCommand always = Run(new QuickConvoyCommand(Pn, ConvoyKind.Pallets));
            Assert.AreEqual(ConvoyOrderResult.Done, always.Result);
            Assert.AreEqual(1, always.AddedEscorts, "Solo hay una escolta lista.");
            Convoy escorted = _convoys.Find(always.Number);
            Assert.AreEqual(esc.Serial, escorted.Serials.Last(), "La escolta va detrás de los vehículos de carga.");
            Assert.AreEqual(0, escorted.UnitLoadKg.Last(), 1e-12, "La escolta no lleva carga.");
            Assert.AreEqual(FleetUnitStatus.Assigned, esc.Status);
            Assert.AreSame(esc, ConvoyHazards.Escort(_fleet, escorted.Serials));
            Assert.AreEqual(1, ConvoyHazards.EscortCount(_fleet, escorted.Serials));
            LogEntry formed = Latest("CONVOY " + always.Number + " EN FORMACIÓN");
            Assert.AreEqual("CONVOY " + always.Number + " EN FORMACIÓN PARA PUENTE NORTE (PN): LIG-01, LIG-02, ESC-01 · 4 PALÉS (1.2 T) · SALIDA EN 15 MIN POR BC › DIN › PN, 18 KM · ESCOLTA: ESC-01.", formed.Message);
            Assert.AreEqual("CONVOY " + always.Number + " A PN: ESCOLTA INCOMPLETA: 1 DE 3 (RIESGO 0 %).", Latest("CONVOY " + always.Number + " A ").Message);
            Assert.AreEqual(ConvoySystem.MassOf(_eco.Catalog, escorted.Cargo) + escorted.TareKg, escorted.UnitLoadKg.Sum(), 1e-6);

            // Nunca: los despachos rápidos salen sin escolta automática.
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetEscortPolicyCommand(EscortPolicy.Never, 1)).Result);
            int lowNumber = low.Number;
            Until(() => _convoys.Find(lowNumber) == null && Unit("TTE-01").Ready, 3000, "Camión de regreso y listo.");
            Factor(StatKeys.LogisticsRisk, 1000);
            Minutes(1);
            QuickConvoyCommand never = Run(new QuickConvoyCommand(Pn, ConvoyKind.Pallets));
            Assert.AreEqual(ConvoyOrderResult.Done, never.Result);
            Assert.AreEqual(0, never.AddedEscorts);
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetEscortPolicyCommand(EscortPolicy.HighRisk, 1)).Result);

            // La escolta regresa con el convoy y vuelve a estar disponible.
            Factor(StatKeys.LogisticsRisk, 0);
            int number = always.Number;
            Until(() => _convoys.Find(number) == null, 3000, "Convoy escoltado de regreso.");
            Until(() => esc.Ready, 120, "Escolta repostada en el parque.");
            Assert.Greater(esc.Trips, 0);
        }

        [Test]
        public void ContainedAmbushLosesPartOfTheCargoAndSpendsTheEscortAmmunition()
        {
            Form();
            FleetUnit esc = ReadyEscort("ESC-01");
            Factor(StatKeys.LogisticsBreakdown, 0);
            Factor(StatKeys.LogisticsRisk, 1000);
            Factor(StatKeys.EscortFirepower, 0.01);
            Minutes(1);
            SetStock(Plt, 12);
            FleetUnit truck = Unit("TTE-01");
            DispatchConvoyCommand cmd = Run(new DispatchConvoyCommand(Pn, new[] { truck.Serial }, new[] { (Plt, 12.0) }, true));
            Assert.AreEqual(ConvoyOrderResult.Done, cmd.Result, cmd.Detail);
            Assert.AreEqual(1, cmd.AddedEscorts, "Riesgo alto: la política agrega la escolta.");
            Assert.GreaterOrEqual(cmd.Risk, ConvoyHazards.HighRisk);
            Convoy c = _convoys.Find(cmd.Number);
            Until(() => c.Ambushes > 0, 240, "Contacto.");

            Assert.AreEqual(1, _convoys.TotalContained, "Potencia de fuego mínima: la escolta contiene el ataque.");
            Assert.AreEqual(0, _convoys.TotalRepelled);
            Assert.AreEqual(1, _game.Context.Counters.Get(LogisticsCounters.EscortContained), 1e-9);
            Assert.That(c.HaltTotal, Is.InRange(Math.Round(ConvoyHazards.MinContactMinutes * ConvoyHazards.ContainedFactor), Math.Round(ConvoyHazards.MaxContactMinutes * ConvoyHazards.ContainedFactor)));
            ItemId plt = Item(Plt);
            Assert.AreEqual(12, c.Cargo.Where(l => l.Item.Index == plt.Index).Sum(l => l.Amount) + _convoys.LostAmount(plt), 1e-9);
            Assert.LessOrEqual(_convoys.LostAmount(plt), Math.Ceiling(12 * ConvoyHazards.MaxLoss * (1 - 0.25)), "Pérdida acotada por el blindaje de la escolta.");
            Assert.GreaterOrEqual(c.EscortBoxes, 1);
            Assert.AreEqual(8 - c.EscortBoxes, esc.Ammo, 1e-9);
            Assert.AreEqual(c.EscortBoxes, _convoys.TotalEscortBoxes, 1e-9);
            Assert.AreEqual(c.EscortBoxes, _convoys.ExpendedAmount(Item(Box)), 1e-9);
            string report = Latest("EMBOSCADO EN").Message;
            StringAssert.Contains(". LA ESCOLTA (ESC-01) CONTIENE EL ATAQUE, ", report);
            StringAssert.Contains(" DETENIDO: CONSUMO ", report);
            StringAssert.Contains("CAJA", report);

            // Ammunition conservation: stock + aboard + spent = loaded.
            Factor(StatKeys.LogisticsRisk, 0);
            int number = c.Number;
            Until(() => _convoys.Find(number) == null, 3000, "Convoy de regreso.");
            StringAssert.Contains("CAJA", ConvoySystem.IncidentsText(c));
            Until(() => esc.Ammo >= esc.Loadout, 10, "Rearme tras el viaje.");
            Assert.AreEqual(20, Amount(Box) + esc.Ammo + _convoys.TotalEscortBoxes, 1e-9, "Munición: existencias + a bordo + gastada.");
        }

        [Test]
        public void DeterrenceLowersContactsOfEscortedConvoys()
        {
            Form();
            FleetUnit esc = ReadyEscort("ESC-01");
            int[] bare = { Unit("TTE-01").Serial };
            int[] escorted = { Unit("TTE-01").Serial, esc.Serial };
            Assert.AreEqual(0, ConvoyHazards.Firepower(_fleet, bare, 1), 1e-12);
            Assert.AreEqual(1, ConvoyHazards.Firepower(_fleet, escorted, 1), 1e-12);
            Assert.AreEqual(0.5, ConvoyHazards.Firepower(_fleet, escorted, 0.5), 1e-12, "Modificador de potencia de fuego.");
            Assert.AreEqual(1, ConvoyHazards.Firepower(_fleet, escorted, 4, 1), 1e-12, "8 cajas cubren un ataque de intensidad 4 (8 cajas).");
            Assert.AreEqual(8.0 / 9, ConvoyHazards.Firepower(_fleet, escorted, 4.5, 1), 1e-12, "Dotación corta frente a un ataque más intenso.");
            Assert.AreEqual(1, ConvoyHazards.ReadyEscorts(_fleet, 0).Count);
            Assert.AreEqual(0, ConvoyHazards.ReadyEscorts(_fleet, esc.RangeKm + 1).Count, "Sin autonomía no escolta.");
        }

        [Test]
        public void EscortStateIsDeterministicAndSurvivesSaveLoad()
        {
            Form();
            FleetUnit esc = ReadyEscort("ESC-01");
            Factor(StatKeys.LogisticsBreakdown, 0);
            Factor(StatKeys.LogisticsRisk, 1000);
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetEscortPolicyCommand(EscortPolicy.Always, 2)).Result);
            SetStock(Plt, 12);
            QuickConvoyCommand cmd = Run(new QuickConvoyCommand(Pn, ConvoyKind.Pallets));
            Assert.AreEqual(1, cmd.AddedEscorts);
            Convoy c = _convoys.Find(cmd.Number);
            Until(() => c.Halt == ConvoyHalt.Contact && c.HaltMinutes > 2, 240, "Contacto.");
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
                FleetState fleet = load.Game.Context.Services.Get<FleetState>();
                Assert.AreEqual(EscortPolicy.Always, state.EscortPolicy);
                Assert.AreEqual(2, state.EscortsPerConvoy);
                Assert.AreEqual(_convoys.TotalRepelled, state.TotalRepelled);
                Assert.AreEqual(_convoys.TotalContained, state.TotalContained);
                Assert.AreEqual(_convoys.TotalEscortBoxes, state.TotalEscortBoxes, 1e-12);
                Assert.AreEqual(_convoys.Expended.Count, state.Expended.Count);
                Assert.AreEqual(c.EscortBoxes, state.Find(c.Number).EscortBoxes, 1e-12);
                Assert.AreEqual(esc.Ammo, fleet.Find("ESC-01").Ammo, 1e-12);
                Assert.AreEqual(_fleet.AmmoLoaded, fleet.AmmoLoaded, 1e-12);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                _game.Step(600L * _tps);
                load.Game.Step(600L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Escoltas y munición se guardan con la partida.");
                Assert.AreEqual(_convoys.TotalAmbushes, state.TotalAmbushes);
                Assert.AreEqual(_convoys.TotalEscortBoxes, state.TotalEscortBoxes, 1e-12);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void AnArmouredTruckWithoutAmmunitionIsNotListedAsEscortInTheFormationReport()
        {
            // 0.0.96: las escoltas del parte de formación se componen en un búfer; un blindado lleva carga y puede salir sin
            // munición, y entonces no figura como escolta, como cuando se concatenaban.
            Form();
            Factor(StatKeys.LogisticsBreakdown, 0);
            Factor(StatKeys.LogisticsRisk, 0);
            FleetUnit armored = BuildArmored();
            Assert.AreEqual(0, armored.Ammo, 1e-12);
            Assert.IsFalse(armored.Armed);
            SetStock(Plt, 4);
            DispatchConvoyCommand bare = Run(new DispatchConvoyCommand(Pn, new[] { armored.Serial }, new[] { (Plt, 2.0) }));
            Assert.AreEqual(ConvoyOrderResult.Done, bare.Result, bare.Detail);
            Assert.AreEqual("CONVOY " + bare.Number + " EN FORMACIÓN PARA PUENTE NORTE (PN): BLD-01 · 2 PALÉS (576 KG) · SALIDA EN 15 MIN POR BC › DIN › PN, 18 KM.", Latest("CONVOY " + bare.Number + " EN FORMACIÓN").Message);

            Until(() => armored.Ready, 24 * 60, "Blindado de vuelta y listo.");
            SetStock(Box, 20);
            Until(() => armored.Ready && armored.Ammo >= armored.Loadout, 120, "Blindado con la dotación completa.");
            DispatchConvoyCommand armed = Run(new DispatchConvoyCommand(Pn, new[] { armored.Serial }, new[] { (Plt, 2.0) }));
            Assert.AreEqual(ConvoyOrderResult.Done, armed.Result, armed.Detail);
            Assert.AreEqual("CONVOY " + armed.Number + " EN FORMACIÓN PARA PUENTE NORTE (PN): BLD-01 · 2 PALÉS (576 KG) · SALIDA EN 15 MIN POR BC › DIN › PN, 18 KM · ESCOLTA: BLD-01.", Latest("CONVOY " + armed.Number + " EN FORMACIÓN").Message);
        }

        [Test]
        public void AConvoyWithTwoEscortsIsFormedWordForWordAsBefore()
        {
            // 0.0.96: el parte de formación y el aviso de escolta se componen en un búfer y dicen lo mismo que cuando se
            // concatenaban: con la escolta elegida y ninguna más lista (el aviso es de escolta incompleta, no de salida sin
            // escolta) y con dos escoltas que se suman (la lista de indicativos).
            Form();
            Factor(StatKeys.LogisticsBreakdown, 0);
            Factor(StatKeys.LogisticsRisk, 0);
            FleetUnit lead = ReadyEscort("ESC-01");
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetEscortPolicyCommand(EscortPolicy.Always, 3)).Result);
            SetStock(Plt, 12);
            Factor(StatKeys.LogisticsRisk, 1000);
            Minutes(1);

            // Con su escolta elegida y ninguna más lista, el aviso es de escolta incompleta, no de salida sin escolta.
            DispatchConvoyCommand chosen = Run(new DispatchConvoyCommand(Pn, new[] { Unit("TTE-01").Serial, lead.Serial }, new[] { (Plt, 4.0) }, true));
            Assert.AreEqual(ConvoyOrderResult.Done, chosen.Result, chosen.Detail);
            Assert.AreEqual(0, chosen.AddedEscorts);
            Assert.AreEqual("CONVOY " + chosen.Number + " EN FORMACIÓN PARA PUENTE NORTE (PN): TTE-01, ESC-01 · 4 PALÉS (1.2 T) · SALIDA EN 18 MIN POR BC › PN, 21 KM · ESCOLTA: ESC-01.", Latest("CONVOY " + chosen.Number + " EN FORMACIÓN").Message);
            Assert.AreEqual("CONVOY " + chosen.Number + " A PN: ESCOLTA INCOMPLETA: 1 DE 3 (RIESGO 100 %).", Latest("CONVOY " + chosen.Number + " A ").Message);
            Factor(StatKeys.LogisticsRisk, 0);

            ReadyEscort("ESC-02");
            Until(() => lead.Ready && lead.Ammo >= lead.Loadout, 240, "ESC-01 de vuelta y lista.");
            SetStock(Plt, 12);
            Factor(StatKeys.LogisticsRisk, 1000);
            Minutes(1);
            QuickConvoyCommand cmd = Run(new QuickConvoyCommand(Pn, ConvoyKind.Pallets));
            Assert.AreEqual(ConvoyOrderResult.Done, cmd.Result);
            Assert.AreEqual(2, cmd.AddedEscorts);
            Assert.AreEqual("CONVOY " + cmd.Number + " EN FORMACIÓN PARA PUENTE NORTE (PN): TTE-01, ESC-01, ESC-02 · 12 PALÉS (3.5 T) · SALIDA EN 34 MIN POR BC › PN, 21 KM · ESCOLTA: ESC-01, ESC-02.", Latest("CONVOY " + cmd.Number + " EN FORMACIÓN").Message);
            Assert.AreEqual("CONVOY " + cmd.Number + " A PN: ESCOLTA INCOMPLETA: 2 DE 3 (RIESGO 100 %).", Latest("CONVOY " + cmd.Number + " A ").Message);
        }

        [Test]
        public void ReadyEscortsInAReusedListAreTheSameAndInTheSameOrder()
        {
            // 0.0.96: el panel lee las escoltas listas en una lista que reutiliza. Con ESC-01 de vuelta de un combate con menos
            // munición que ESC-02, el orden ya no es el de los números.
            Form();
            Factor(StatKeys.LogisticsBreakdown, 0);
            Factor(StatKeys.LogisticsRisk, 0);
            var into = new List<FleetUnit> { Unit("TTE-01") };
            int compared = 0;
            bool reordered = false;
            RouteNodeDefinition din = _catalog.RouteNodes.Require("node.depot_north");
            void Same(string what)
            {
                foreach (double factor in new[] { 0, 0.5, 1, 3 })
                {
                    foreach (double range in new[] { 0, 50, 1e6 })
                    {
                        foreach (RouteNodeDefinition home in new[] { null, din })
                        {
                            List<FleetUnit> expected = ConvoyHazards.ReadyEscorts(_fleet, range, factor, home);
                            Assert.AreSame(into, ConvoyHazards.ReadyEscorts(_fleet, range, factor, home, into), what);
                            CollectionAssert.AreEqual(expected, into, what + " ×" + factor + " " + range + " KM");
                            compared++;
                            for (int i = 1; i < into.Count; i++) reordered |= into[i - 1].Serial > into[i].Serial;
                        }
                    }
                }
            }

            var model = new ConvoyModel();
            void Panel(string what)
            {
                model.Refresh(_game);
                List<FleetUnit> ready = ConvoyHazards.ReadyEscorts(_fleet, 0, 1);
                Assert.AreEqual("ESCOLTAS LISTAS: " + string.Join(", ", ready.Select(u => u.Callsign + " (" + ConvoyModel.AmmoOf(u) + ")"))
                    + " · POTENCIA DE FUEGO " + ready.Sum(u => ConvoyHazards.UnitFirepower(u, 1, 1)).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture),
                    model.EscortText, what);
            }

            Same("sin escoltas");
            FleetUnit first = ReadyEscort("ESC-01");
            Same("una escolta");
            FleetUnit second = ReadyEscort("ESC-02");
            Same("dos escoltas llenas");
            Panel("dos escoltas llenas");
            StringAssert.StartsWith("ESCOLTAS LISTAS: ESC-01 (8/8 CAJAS), ESC-02 (8/8 CAJAS) · POTENCIA DE FUEGO 2.0", model.EscortText);
            Assert.AreEqual(ConvoyOrderResult.Done, Run(new SetEscortPolicyCommand(EscortPolicy.Always, 1)).Result);
            SetStock(Plt, 12);
            Factor(StatKeys.LogisticsRisk, 1000);
            QuickConvoyCommand cmd = Run(new QuickConvoyCommand(Pn, ConvoyKind.Pallets));
            Assert.AreEqual(ConvoyOrderResult.Done, cmd.Result);
            Convoy c = _convoys.Find(cmd.Number);
            Assert.IsTrue(c.Serials.Contains(first.Serial), "Sale la de menor número con la misma dotación.");
            SetStock(Box, 0);
            for (int i = 0; i < 240 && c.EscortBoxes <= 0; i++)
            {
                Minutes(1);
                Same("en marcha, minuto " + i);
            }

            Assert.Greater(c.EscortBoxes, 0, "La escolta combate.");
            Factor(StatKeys.LogisticsRisk, 0);
            int number = c.Number;
            for (int i = 0; i < 3000 && !(_convoys.Find(number) == null && first.Ready); i++)
            {
                Minutes(1);
                if (i % 10 == 0) Same("de vuelta, minuto " + i);
            }

            Assert.IsTrue(first.Ready, "ESC-01 de vuelta y lista.");
            Assert.Less(first.Ammo, second.Ammo);
            Same("de vuelta con menos munición");
            Panel("de vuelta con menos munición");
            StringAssert.StartsWith("ESCOLTAS LISTAS: ESC-02 (8/8 CAJAS), ESC-01 (", model.EscortText);
            Assert.IsTrue(reordered, "Alguna vez la de más munición va delante de la de menor número.");
            Assert.Greater(compared, 1000);
        }

        [Test]
        public void PanelShowsPolicyReadyEscortsAndEscortRecord()
        {
            Form();
            var model = new ConvoyModel();
            model.Refresh(_game);
            Assert.AreEqual("POLÍTICA DE ESCOLTA: CON RIESGO ALTO (≥ 25 %), 1 ESCOLTA POR CONVOY", model.PolicyText);
            Assert.AreEqual(EscortPolicy.HighRisk, model.Policy);
            Assert.AreEqual("RIESGO ALTO", ConvoyModel.PolicyLabel(model.Policy));
            Assert.AreEqual(EscortPolicy.Always, ConvoyModel.NextPolicy(model.Policy));
            Assert.AreEqual(EscortPolicy.Never, ConvoyModel.NextPolicy(EscortPolicy.Always));
            Assert.AreEqual(string.Empty, model.EscortRecordText);
            Assert.AreEqual(0, model.EscortsReady);

            FleetUnit esc = ReadyEscort("ESC-01");
            model.Refresh(_game);
            Assert.IsTrue(model.EscortReady);
            Assert.AreEqual("ESCOLTAS LISTAS: ESC-01 (8/8 CAJAS) · POTENCIA DE FUEGO 1.0", model.EscortText);
            Assert.IsNotNull(ConvoyModel.CyclePolicy(_game, model));
            Minutes(1);
            model.Refresh(_game);
            Assert.AreEqual(EscortPolicy.Always, model.Policy);
            Assert.IsNotNull(ConvoyModel.StepEscorts(_game, model, 1));
            Minutes(1);
            model.Refresh(_game);
            Assert.AreEqual(2, model.EscortsPerConvoy);
            ConvoySectorRow row = model.Sectors.Single(s => s.SectorId == Pn);
            Assert.IsTrue(row.EscortAuto);
            Assert.IsTrue(row.EscortCovered);
            StringAssert.EndsWith(" · SALE CON ESCOLTA", row.RiskText);

            Factor(StatKeys.LogisticsBreakdown, 0);
            Factor(StatKeys.LogisticsRisk, 1000);
            Factor(StatKeys.EscortFirepower, 10);
            SetStock(Plt, 12);
            Assert.AreEqual(ConvoyOrderResult.Done, ConvoyModel.DispatchPallets(_game, row) != null ? ConvoyOrderResult.Done : ConvoyOrderResult.Invalid);
            Minutes(1);
            Convoy c = _convoys.Convoys.Single();
            Until(() => c.Ambushes > 0, 240, "Contacto.");
            model.Refresh(_game);
            ConvoyRow convoy = model.Convoys.Single();
            Assert.IsTrue(convoy.Escorted);
            StringAssert.StartsWith("ESCOLTA: ESC-01 ", convoy.RiskText);
            StringAssert.Contains("/8 CAJAS · RIESGO RESTANTE ", convoy.RiskText);
            StringAssert.Contains("CAJA", convoy.IncidentText);
            StringAssert.StartsWith("COMBATES DE ESCOLTA: 1 EMBOSCADA · 1 RECHAZADA · 0 CONTENIDAS · ", model.EscortRecordText);
            StringAssert.Contains("(1 RECHAZADA POR LA ESCOLTA)", model.IncidentText);
            Assert.AreEqual(0, model.EscortsReady, "La escolta está en servicio.");
            StringAssert.StartsWith("SIN ESCOLTAS LISTAS (1 EN PLANTILLA", model.EscortText);
        }
    }
}
