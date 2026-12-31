using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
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

namespace Retaguardia.Tests
{
    /// <summary>0.0.52: monitor del frente, escalones de amenaza y reabastecimiento urgente.</summary>
    public sealed class FrontMonitorTests
    {
        private const string Pn = "sec.north_bridge";
        private const string Hc = "sec.central_hospital";
        private const string Ce = "sec.east_containment";

        private static GameCatalog _airCatalog;

        private GameManager _game;
        private ConvoyState _convoys;
        private FleetState _fleet;
        private AirliftState _air;
        private OutpostState _outposts;
        private EconomyState _eco;
        private DockState _dock;
        private GameCatalog _catalog;
        private int _tps;

        /// <summary>Catálogo del proyecto con dos helicópteros disponibles desde el inicio.</summary>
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
            _convoys = _game.Context.Services.Get<ConvoyState>();
            _fleet = _game.Context.Services.Get<FleetState>();
            _air = _game.Context.Services.Get<AirliftState>();
            _outposts = _game.Context.Services.Get<OutpostState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _dock = _game.Context.Services.Get<DockState>();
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
            Assert.IsTrue(_fleet.Issued, "Flota de dotación entregada con la red de rutas.");
        }

        /// <summary>Red de rutas y enlace del perímetro; deja pasar el asentamiento del tiempo de combate.</summary>
        private PerimeterState Link()
        {
            Form();
            Grant(PerimeterState.Unlock);
            PerimeterState perimeter = _game.Context.Services.Get<PerimeterState>();
            Until(() => perimeter.Active, 5, "Perímetro enlazado.");
            Minutes(90);
            return perimeter;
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

        private ItemId Item(string key) => _eco.Catalog.Require(key);

        private SectorDefinition Sector(string id) => _catalog.Sectors.Require(id);

        private Stockpile Post(string sector) => _convoys.Depot(Sector(sector));

        private PalletRule Rule(string box) => _dock.Rules.First(r => r.Box == Item(box));

        private static void SetStock(Stockpile stock, ItemId item, double amount)
        {
            if (stock.Capacity(item) < amount) stock.SetCapacity(item, amount);
            stock.SetAmount(item, amount);
        }

        private void SetBase(ItemId item, double amount) => SetStock(_eco.Base, item, amount);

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

        /// <summary>Palés de cada caja en el muelle de Base Central.</summary>
        private void StockPallets(double each)
        {
            foreach (PalletRule r in _dock.Rules) SetBase(r.Pallet, each);
        }

        private static string Rejects(Action<JsonArray> change)
        {
            InMemoryCatalogSource src = ProjectCopy();
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.ThreatBands));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.ThreatBands, JsonWriter.Write(doc));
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

            throw new InvalidOperationException(id);
        }

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void CatalogHasFiveThreatBandsWithRisingThresholds()
        {
            Assert.AreEqual(5, _catalog.ThreatBands.Count);
            string[] names = { "BAJA", "MODERADA", "ALTA", "MUY ALTA", "HORDA" };
            for (int i = 0; i < names.Length; i++) Assert.AreEqual(names[i], _catalog.BandOf((ThreatBand)i).Name);
            Assert.AreEqual(0, _catalog.BandOf(ThreatBand.Low).PerHour);
            for (int i = 1; i < (int)ThreatBand.Horde; i++)
            {
                Assert.Greater(_catalog.BandOf((ThreatBand)i).PerHour, _catalog.BandOf((ThreatBand)(i - 1)).PerHour, "Umbral que sube en " + (ThreatBand)i + ".");
            }
        }

        [Test]
        public void ValidatorRejectsMissingOrUnorderedThreatBands()
        {
            string twice = Rejects(e => Entry(e, "thb.horde").Set("band", "Severe"));
            StringAssert.Contains("escalón repetido Severe", twice);
            StringAssert.Contains("falta el escalón Horde", twice);
            StringAssert.Contains("por encima de los de MODERADA", Rejects(e => Entry(e, "thb.moderate").Set("perHour", 0.5)));
            StringAssert.Contains("desde 0 contactos por hora", Rejects(e => Entry(e, "thb.low").Set("perHour", 0.05)));
        }

        // ---------------------------------------------------------------- Escalón de amenaza

        [Test]
        public void ThreatBandFollowsExpectedContactsAndDayPhase()
        {
            PerimeterState perimeter = Link();
            ThreatState threat = _game.Context.Services.Get<ThreatState>();
            FrontSector ce = perimeter.Find(Ce);
            Threat(1);
            double day = threat.ContactsPerHour(ce, DayPhase.Day);
            Assert.AreEqual(PerimeterSystem.ContactChance(ce, DayPhase.Day, threat.ThreatFactor) * threat.SectorFactor(ce) * 60, day, 1e-12);
            Assert.AreEqual(day * PerimeterSystem.PhaseFactor(DayPhase.Night), threat.ContactsPerHour(ce, DayPhase.Night), 1e-12, "De noche, ×1.8.");
            Assert.AreEqual(day * 0.6, threat.ContactsPerHour(ce, DayPhase.Day, 0.6), 1e-12, "Factor ajeno a la amenaza (hostigamiento).");
            Assert.AreEqual(0, threat.ContactsPerHour(null, DayPhase.Day));
            Assert.Greater(day, 0);

            // Los contactos por hora escalan con la presión enemiga global: se fija para caer en cada escalón.
            var expected = new[] { (0.05, ThreatBand.Low), (0.2, ThreatBand.Moderate), (0.45, ThreatBand.High), (0.9, ThreatBand.Severe) };
            foreach ((double perHour, ThreatBand band) in expected)
            {
                Threat(perHour / day);
                Assert.AreEqual(perHour, threat.ContactsPerHour(ce, DayPhase.Day), 1e-9);
                if (threat.PeakOn(ce) || threat.HordeOn(ce)) Assert.Inconclusive("Pico u horda sobre CE en la prueba.");
                Assert.AreEqual(band, threat.BandOf(ce, DayPhase.Day), perHour + " contactos por hora.");
            }

            // La noche sube el escalón con la misma presión.
            Threat(0.2 / day);
            Assert.AreEqual(ThreatBand.High, threat.BandOf(ce, DayPhase.Night), "0.36 contactos por hora de noche.");
            Assert.AreEqual(ThreatBand.Low, threat.BandOf(ce, 0.1));
            Assert.AreEqual(ThreatBand.Severe, threat.BandOf(ce, 5.0));
        }

        // ---------------------------------------------------------------- Plan y orden urgente

        [Test]
        public void UrgentPlanAsksWholePalletsOfMissingAmmunitionOnly()
        {
            Form();
            FillPostExcept(Pn, "box.762");
            StockPallets(2);
            List<ResupplyLine> plan = UrgentResupply.Plan(_game.Context, Sector(Pn));
            Assert.IsTrue(plan.All(l => UrgentResupply.IsAmmo(_catalog, l.Box)), "Solo cajas de munición.");
            ResupplyLine l762 = plan.Single(l => l.Box == Item("box.762"));
            Outpost post = _outposts.Of(Sector(Pn));
            double perDay = post.RateOf(post.LineOf(Item("box.762")), OutpostSystem.Factor(_game.Context));
            Assert.AreEqual(perDay * UrgentResupply.TargetHours / 24, l762.Missing, 1e-9, "Faltan 72 h de gasto.");
            double room = Post(Pn).Capacity(Item("box.762"));
            int pallets = Math.Min((int)Math.Ceiling(l762.Missing / Rule("box.762").BoxesPerPallet - 1e-9), (int)Math.Floor(room / Rule("box.762").BoxesPerPallet + 1e-9));
            Assert.AreEqual(pallets, l762.Pallets);
            Assert.Greater(l762.Pallets, 0);
            Assert.AreEqual(2, l762.OnDock);
            Assert.AreEqual(l762.Pallets, UrgentResupply.Pallets(plan), "El resto del puesto está lleno: solo palés de 7.62.");
            Assert.AreEqual(Math.Min(2, l762.Pallets), UrgentResupply.Available(plan));
            StringAssert.StartsWith(UrgentResupply.PalletsText(l762.Pallets) + ": " + l762.Pallets + " DE ", UrgentResupply.PlanText(_catalog, plan));

            // Con el puesto lleno no pide nada.
            FillPostExcept(Pn);
            Assert.AreEqual(0, UrgentResupply.Pallets(UrgentResupply.Plan(_game.Context, Sector(Pn))));
        }

        [Test]
        public void UrgentConvoyCarriesThePlanAndCountsWhatIsOnTheWay()
        {
            Form();
            FillPostExcept(Pn, "box.762");
            StockPallets(20);
            int want = UrgentResupply.Pallets(UrgentResupply.Plan(_game.Context, Sector(Pn)));
            UrgentResupplyCommand cmd = Run(new UrgentResupplyCommand(Pn, ResupplyMeans.Road));
            Assert.AreEqual(ResupplyResult.Done, cmd.Result, cmd.Detail);
            Assert.AreEqual(want, cmd.Pallets);
            Convoy c = _convoys.Find(cmd.Number);
            Assert.IsNotNull(c);
            Assert.AreEqual(Sector(Pn), c.Target.Sector);
            Assert.IsTrue(c.Cargo.All(l => l.Item == Rule("box.762").Pallet), "Solo palés de 7.62.");
            Assert.AreEqual(want, c.Cargo.Sum(l => l.Amount), 1e-9);
            LogEntry entry = _game.Log.FindLatestContaining("REABASTECIMIENTO URGENTE A PN: ");
            Assert.IsTrue(entry.IsValid);
            Assert.AreEqual(Precedence.Priority, entry.Precedence);
            StringAssert.Contains(c.Label, entry.Message);
            Assert.AreEqual(1, _game.Context.Counters.Get(LogisticsCounters.UrgentConvoys));

            // Lo que va en camino cuenta: una segunda orden no pide nada.
            UrgentResupplyCommand again = Run(new UrgentResupplyCommand(Pn, ResupplyMeans.Road));
            Assert.AreEqual(ResupplyResult.NoNeed, again.Result);
            StringAssert.Contains("CON LO QUE VA EN CAMINO", again.Detail);
            Assert.AreEqual(1, _game.Context.Counters.Get(LogisticsCounters.UrgentConvoys));
        }

        [Test]
        public void UrgentConvoyWithTheDockAndNoPalletsCarriesLooseBoxesOrIsRejectedWithoutThem()
        {
            Form();
            _game.Context.Services.Get<UnlockState>().GrantSilently(DockState.Unlock);
            FillPostExcept(Pn, "box.762");
            StockPallets(0);
            ItemId b762 = Item("box.762");
            SetBase(b762, 0);
            UrgentResupplyCommand none = Run(new UrgentResupplyCommand(Pn, ResupplyMeans.Road));
            Assert.AreEqual(ResupplyResult.Rejected, none.Result);
            StringAssert.StartsWith("SIN PALÉS NI CAJAS DE ", none.Detail);
            Assert.AreEqual(0, _convoys.Convoys.Count);
            Assert.AreEqual(0, _game.Context.Counters.Get(LogisticsCounters.UrgentConvoys));

            // 0.0.87: palé entero si lo hay; si no, cajas sueltas del calibre del plan.
            SetBase(b762, 10);
            UrgentResupplyCommand cmd = Run(new UrgentResupplyCommand(Pn, ResupplyMeans.Road));
            Assert.AreEqual(ResupplyResult.Done, cmd.Result, cmd.Detail);
            StringAssert.EndsWith("(CAJAS SUELTAS: SIN PALÉS FORMADOS EN EL MUELLE)", cmd.Detail);
            Assert.AreEqual(0, cmd.Pallets);
            Assert.AreEqual(1, _game.Context.Counters.Get(LogisticsCounters.UrgentConvoys));
        }

        [Test]
        public void UrgentConvoyWithoutDockCarriesLooseBoxesOfThePlanOnly()
        {
            Form();
            Assert.IsFalse(DockSystem.IsUnlocked(_game.Context));
            FillPostExcept(Pn, "box.762");
            StockPallets(0);
            ItemId b762 = Item("box.762"), b9 = Item("box.9mm");
            SetBase(b762, 0);
            SetBase(b9, 60);
            UrgentResupplyCommand none = Run(new UrgentResupplyCommand(Pn, ResupplyMeans.Road));
            Assert.AreEqual(ResupplyResult.Rejected, none.Result, "Sin muelle ni cajas del calibre del plan en el polvorín.");
            StringAssert.StartsWith("SIN CAJAS EN EL POLVORÍN DE BASE CENTRAL PARA ", none.Detail);
            StringAssert.EndsWith("(MUELLE DE EXPEDICIÓN SIN HABILITAR)", none.Detail);
            Assert.AreEqual(0, _convoys.Convoys.Count);

            SetBase(b762, 60);
            UrgentResupplyCommand cmd = Run(new UrgentResupplyCommand(Pn, ResupplyMeans.Road));
            Assert.AreEqual(ResupplyResult.Done, cmd.Result, cmd.Detail);
            StringAssert.EndsWith("(CAJAS SUELTAS: MUELLE DE EXPEDICIÓN SIN HABILITAR)", cmd.Detail);
            Convoy c = _convoys.Find(cmd.Number);
            Assert.IsTrue(c.Cargo.All(l => l.Item == b762), "Solo el calibre del plan: el resto del puesto está lleno.");
            Assert.Greater(c.Cargo.Sum(l => l.Amount), 0);
            Assert.AreEqual(60, _eco.Base.Get(b9), 1e-9, "Las cajas de 9 mm no salen.");
            Assert.AreEqual(60 - c.Cargo.Sum(l => l.Amount), _eco.Base.Get(b762), 1e-9);
            Assert.AreEqual(1, _game.Context.Counters.Get(LogisticsCounters.UrgentConvoys));
        }

        [Test]
        public void UrgentOrdersRefuseLockedServicesLostPostsAndUnknownSectors()
        {
            UrgentResupplyCommand locked = Run(new UrgentResupplyCommand(Pn, ResupplyMeans.Road));
            Assert.AreEqual(ResupplyResult.Locked, locked.Result, "Centro de convoyes sin constituir.");
            Form();
            Assert.AreEqual(ResupplyResult.Invalid, Run(new UrgentResupplyCommand("sec.nowhere", ResupplyMeans.Road)).Result);
            Assert.AreEqual(ResupplyResult.Invalid, Run(new UrgentResupplyCommand("node.base", ResupplyMeans.Road)).Result, "Solo puestos de sector.");
            _outposts.Abandon(Sector(Pn));
            UrgentResupplyCommand lost = Run(new UrgentResupplyCommand(Pn, ResupplyMeans.Air));
            Assert.AreEqual(ResupplyResult.SectorLost, lost.Result);
            StringAssert.Contains("PERDIDO", lost.Detail);
        }

        [Test]
        public void UrgentFlightLandsOnAHelipadPost()
        {
            Form();
            FillPostExcept(Hc, "box.9mm");
            SetBase(Item("box.9mm"), 500);
            UrgentResupplyCommand cmd = Run(new UrgentResupplyCommand(Hc, ResupplyMeans.Air));
            Assert.AreEqual(ResupplyResult.Done, cmd.Result, cmd.Detail);
            StringAssert.EndsWith("CON TOMA EN EL PUESTO", cmd.Detail);
            Assert.AreEqual(1, _air.Sorties.Count);
            Assert.AreEqual(AirMode.Land, _air.Sorties[0].Mode);
            Assert.AreEqual(cmd.Number, _air.Sorties[0].Number);
            Assert.AreEqual(1, _game.Context.Counters.Get(LogisticsCounters.UrgentFlights));
            StringAssert.Contains("REABASTECIMIENTO URGENTE A HC: ", _game.Log.FindLatestContaining("REABASTECIMIENTO URGENTE A HC").Message);
        }

        [Test]
        public void QuickConvoyPalletCapOverridesTheConvoyLoad()
        {
            Form();
            FillPostExcept(Pn, "box.762");
            StockPallets(20);
            var quota = new int[_dock.Rules.Count];
            quota[_dock.Rules.ToList().IndexOf(Rule("box.762"))] = 6;
            QuickConvoyCommand cmd = Run(new QuickConvoyCommand(Pn, ConvoyKind.Pallets) { PalletQuota = quota, Pallets = 2 });
            Assert.AreEqual(ConvoyOrderResult.Done, cmd.Result, cmd.Detail);
            Assert.AreEqual(2, _convoys.Find(cmd.Number).Cargo.Where(l => l.Item == Rule("box.762").Pallet).Sum(l => l.Amount), 1e-9);
        }

        // ---------------------------------------------------------------- Monitor

        [Test]
        public void MonitorShowsACardPerSectorWithBarsSquadsAndThreat()
        {
            PerimeterState perimeter = Link();
            var model = new PerimeterModel();
            ulong before = _game.ComputeStateHash();
            model.Refresh(_game);
            Assert.AreEqual(before, _game.ComputeStateHash(), "El monitor solo lee.");
            FrontMonitorPanel m = model.Monitor;
            Assert.IsTrue(m.Visible);
            Assert.AreEqual(perimeter.Sectors.Count, m.Cards.Count);
            StringAssert.StartsWith(perimeter.Sectors.Count + " SECTORES · ", m.HeaderText);
            Assert.AreEqual(4, m.Marks.Count, "Marcas de SOSTENIDO, AJUSTADO, BAJO y CRÍTICO.");
            for (int i = 1; i < m.Marks.Count; i++) Assert.AreNotEqual(m.Marks[i - 1], m.Marks[i]);
            Assert.IsTrue(m.Marks.All(x => x > 0 && x < 1));
            for (int i = 0; i < m.Cards.Count; i++)
            {
                MonitorCard card = m.Cards[i];
                FrontSector s = perimeter.Sectors[i];
                Assert.AreEqual(s.Sector.Id, card.Id, "Orden del anillo.");
                StringAssert.StartsWith(s.Callsign + " · ", card.Title);
                StringAssert.StartsWith("AMENAZA ", card.ThreatLabel);
                StringAssert.Contains("CONTACTOS/H", card.ThreatText);
                Assert.AreEqual(s.Squads.Count(q => q.Status != SquadStatus.Withdrawing), card.Squads.Count, s.Callsign);
                Assert.IsTrue(card.Squads.All(q => q.Text.StartsWith(q.Callsign + " · ", StringComparison.Ordinal)));
                Assert.IsTrue(card.Calibers.Count > 0, s.Callsign + " con escuadras en posición y munición.");
                foreach (MonitorCaliberBar b in card.Calibers)
                {
                    Assert.That(b.Fill, Is.InRange(0.0, 1.0));
                    Assert.GreaterOrEqual(b.InboundFill, b.Fill);
                    Assert.That(b.InboundFill, Is.InRange(0.0, 1.0));
                    Assert.IsTrue(b.HoursText.Length > 0 && b.StockText.Length > 0);
                }

                StringAssert.StartsWith("TRC ", card.EnduranceText);
                StringAssert.StartsWith("CONVOY URGENTE · ", card.RoadText);
                StringAssert.StartsWith("PUENTE AÉREO · ", card.AirText);
                Assert.IsTrue(card.CanRoad && card.CanAir);
            }
        }

        [Test]
        public void MonitorSortsByUrgencyAndBackToTheRing()
        {
            PerimeterState perimeter = Link();
            var model = new PerimeterModel();
            model.Refresh(_game);
            FrontMonitorPanel m = model.Monitor;
            Assert.AreEqual(MonitorSort.Ring, m.Sort);
            Assert.AreEqual("ORDEN: ANILLO", m.SortText);
            string ring = m.Shape();
            Assert.AreEqual(ShapeOf(m), ring);
            Assert.AreSame(ring, m.Shape(), "La forma se guarda hasta el siguiente refresco u ordenación.");
            m.ToggleSort();
            Assert.AreEqual(MonitorSort.Urgency, m.Sort);
            for (int i = 1; i < m.Cards.Count; i++) Assert.GreaterOrEqual(m.Cards[i - 1].Urgency, m.Cards[i].Urgency);
            Assert.AreEqual(ShapeOf(m), m.Shape(), "La forma sigue al orden de las tarjetas.");
            Assert.AreNotEqual(ring, m.Shape(), "Por urgencia las tarjetas no van en el orden del anillo.");
            model.Refresh(_game);
            for (int i = 1; i < m.Cards.Count; i++) Assert.GreaterOrEqual(m.Cards[i - 1].Urgency, m.Cards[i].Urgency, "El orden se mantiene al refrescar.");
            m.ToggleSort();
            for (int i = 0; i < m.Cards.Count; i++) Assert.AreEqual(perimeter.Sectors[i].Sector.Id, m.Cards[i].Id);
            Assert.AreEqual(ring, m.Shape());
        }

        private static string ShapeOf(FrontMonitorPanel m) => string.Concat(m.Cards.Select(c => c.Id + ":" + c.Calibers.Count + "/" + c.Squads.Count + ";"));

        [Test]
        public void MonitorResupplyButtonDispatchesAndReportsTheOrder()
        {
            PerimeterState perimeter = Link();
            FillPostExcept(Pn, "box.762");
            StockPallets(20);
            var model = new PerimeterModel();
            model.Refresh(_game);
            MonitorCard card = model.Monitor.Cards.Single(c => c.Id == Pn);
            Assert.Greater(card.RoadPallets, 0);
            Assert.AreEqual("CONVOY URGENTE · " + UrgentResupply.PalletsText(card.RoadPallets), card.RoadText);
            StringAssert.EndsWith(" EN EL MUELLE", card.RoadPlan);
            Assert.AreEqual("PUENTE AÉREO · TOMA", card.AirText, "PN tiene zona de toma.");
            MonitorCaliberBar bar = card.Calibers.First(b => b.Id == "cal.762");
            Assert.AreEqual(string.Empty, bar.InboundText, "Nada en camino antes de la orden.");
            double fill = bar.InboundFill;

            Assert.IsNotNull(FrontMonitorPanel.Resupply(_game, model.Monitor, card, ResupplyMeans.Road));
            model.Refresh(_game);
            card = model.Monitor.Cards.Single(c => c.Id == Pn);
            Assert.AreEqual("ORDEN CURSADA: CONVOY", card.OrderText);
            Minutes(2);
            model.Refresh(_game);
            card = model.Monitor.Cards.Single(c => c.Id == Pn);
            StringAssert.StartsWith("ÚLTIMA ORDEN: " + ConvoyState.ConvoyPrefix, card.OrderText);
            StringAssert.StartsWith("EN CAMINO: EL CONVOY ", card.InboundText);
            Assert.AreEqual("CONVOY URGENTE · CUBIERTO", card.RoadText, "Lo que va en camino cubre el plan.");
            bar = card.Calibers.First(b => b.Id == "cal.762");
            StringAssert.StartsWith("+", bar.InboundText, "La barra cuenta lo que va en camino.");
            StringAssert.Contains(" EN ", bar.InboundText);
            Assert.GreaterOrEqual(bar.InboundFill, fill);

            // Sector caído: sin órdenes.
            _outposts.Abandon(Sector(Pn));
            Assert.IsNull(FrontMonitorPanel.Resupply(_game, null, card, ResupplyMeans.Road));
        }
    }
}
