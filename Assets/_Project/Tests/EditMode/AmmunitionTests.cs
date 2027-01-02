using System;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Retaguardia.Combat.Ammunition;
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
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.45: munición por arma y ráfaga, reposición por cajas desde el depósito del puesto y fuego sin munición.</summary>
    public sealed class AmmunitionTests
    {
        private const string Pn = "sec.north_bridge";
        private const string Hc = "sec.central_hospital";
        private const string Zi = "sec.industrial_zone";

        private GameManager _game;
        private PerimeterState _perimeter;
        private AmmunitionState _ammo;
        private OutpostState _outposts;
        private EconomyState _eco;
        private GameCatalog _catalog;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _perimeter = _game.Context.Services.Get<PerimeterState>();
            _ammo = _game.Context.Services.Get<AmmunitionState>();
            _outposts = _game.Context.Services.Get<OutpostState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        /// <summary>Enlace con las guarniciones y puestos avanzados con su dotación (sostenimiento en marcha).</summary>
        private void Link()
        {
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            unlocks.GrantSilently(RouteNetworkState.Unlock);
            unlocks.GrantSilently(PerimeterState.Unlock);
            Until(() => _ammo.Active && _outposts.Initialized && _outposts.CombatSeeded, 5, "Enlace, dotación de los puestos y munición de las guarniciones.");
        }

        private void Minutes(int minutes) => _game.Step((long)minutes * _tps);

        private void Until(Func<bool> condition, int maxMinutes, string what)
        {
            for (int i = 0; i < maxMinutes; i++)
            {
                if (condition()) return;
                Minutes(1);
            }

            Assert.IsTrue(condition(), what);
        }

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private void Threat(double factor) => _game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, factor) });

        private ItemId Item(string key) => _eco.Catalog.Require(key);

        private FrontSector Sector(string id) => _perimeter.Find(id);

        private Outpost OutpostOf(string id) => _outposts.Of(_catalog.Sectors.Require(id));

        private Squad SquadOf(string sector, string def) => Sector(sector).Squads.First(q => q.Definition.Id == def);

        private AmmoCaliber Caliber(string id) => _ammo.Calibers.Single(c => c.Definition.Id == id);

        private LogEntry Latest(string text) => _game.Log.FindLatestContaining(text);

        /// <summary>Gasta munición de la escuadra con contactos directos sobre su acceso, sin pasar el tiempo.</summary>
        private string Drain(Squad q, InfectedDefinition kind, int size, bool close, Func<bool> until)
        {
            var alerts = new StringBuilder();
            for (int i = 0; i < 40 && !until(); i++) _ammo.Engage(q.Sector, q.Post, kind, size, close, alerts);
            Assert.IsTrue(until(), "Escuadra sin munición tras los contactos.");
            _perimeter.Evaluate();
            return alerts.ToString();
        }

        private static string Rejects(Action<JsonArray> change)
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Squads));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.Squads, JsonWriter.Write(doc));
            var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            return ex.Message;
        }

        private static JsonObject Ammo(JsonArray entries, string id)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                var o = (JsonObject)entries[i];
                if (o.GetString("id") == id) return o.GetObject("ammo");
            }

            throw new InvalidOperationException(id);
        }

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void EveryWeaponHasItsLoadBurstAndFireWithoutAmmunition()
        {
            SquadDefinition rifle = _catalog.Squads.Require("sqd.rifle"), mg = _catalog.Squads.Require("sqd.mg"), hmg = _catalog.Squads.Require("sqd.hmg");
            SquadDefinition at = _catalog.Squads.Require("sqd.at"), mortar = _catalog.Squads.Require("sqd.mortar");
            Assert.AreEqual(840, rifle.AmmoLoad, "Una caja de 5.56 por escuadra.");
            Assert.AreEqual(1200, mg.AmmoLoad, "Tres cajas de 7.62.");
            Assert.AreEqual(15, mg.Burst, "0.0.91: ráfagas cortas de 15: la 7.62, el arma económica contra grupos y corredores.");
            Assert.AreEqual(0.2, mg.DryFire, 1e-12, "Sin 7.62 la ametralladora sigue con las armas cortas al 20 %.");
            Assert.AreEqual("cal.9mm", mg.Sidearm.Id);
            Assert.IsNull(rifle.Sidearm, "Los fusileros no llevan arma personal aparte.");
            Assert.AreEqual(0, rifle.DryFire, 1e-12);
            Assert.IsTrue(at.HeavyOnly, "El contracarro reserva sus cohetes.");
            Assert.AreEqual(9, at.AmmoLoad, "0.0.91: tres cajas de cohetes; contra una masa tira uno por cada cinco infectados.");
            Assert.AreEqual(0, at.WatchRounds, 1e-12, "Sin fuego de posición con cohetes.");
            Assert.AreEqual(300, hmg.AmmoLoad);
            Assert.AreEqual(1, mortar.Burst, "0.0.91: granada a granada, una por cada doce infectados.");
            Assert.IsTrue(mortar.Indirect);

            Assert.AreEqual(AmmoStatus.Normal, Squad.AmmoOf(mg, 300));
            Assert.AreEqual(AmmoStatus.Scarce, Squad.AmmoOf(mg, 299), "Menos de la cuarta parte de la dotación.");
            Assert.AreEqual(AmmoStatus.Scarce, Squad.AmmoOf(mg, 15));
            Assert.AreEqual(AmmoStatus.Dry, Squad.AmmoOf(mg, 14), "Sin munición para una ráfaga.");
            Assert.AreEqual(AmmoStatus.Dry, Squad.AmmoOf(at, 0));
            Assert.AreEqual(AmmoStatus.Scarce, Squad.AmmoOf(at, 1));

            StringAssert.Contains("no alcanza para una ráfaga", Rejects(e => Ammo(e, "sqd.mg").Set("load", 10)));
            StringAssert.Contains("sin arma personal", Rejects(e => Ammo(e, "sqd.rifle").Set("dryFire", 0.3)));
            StringAssert.Contains("solo el equipo contracarro", Rejects(e => Ammo(e, "sqd.mg").Set("heavyOnly", true)));
            StringAssert.Contains("calibre del arma principal", Rejects(e => Ammo(e, "sqd.mg").Set("sidearm", "cal.762")));
        }

        // ---------------------------------------------------------------- Enlace

        [Test]
        public void SquadsLinkWithFullLoadsAndOutpostsCarryEveryGarrisonCaliber()
        {
            Assert.IsFalse(_ammo.Active);
            Link();
            Assert.IsTrue(_ammo.ExpenditureActive);
            StringAssert.Contains("DOTACIÓN A MANO", Latest("MUNICIONAMIENTO DE LAS GUARNICIONES EN MARCHA").Message);
            foreach (Squad q in _game.Context.Services.Get<GarrisonState>().Squads)
            {
                Assert.LessOrEqual(q.Definition.AmmoLoad - q.Rounds, q.Definition.Burst * 2, q.Callsign + ": dotación completa al enlazar.");
                Assert.AreEqual(q.Definition.SideLoad, q.SideRounds, q.Callsign);
                Assert.AreEqual(AmmoStatus.Normal, q.Ammo);
            }

            Outpost pn = OutpostOf(Pn);
            foreach (string box in new[] { "box.556", "box.127", "box.at", "box.mortar" })
            {
                OutpostUpkeepLine line = pn.LineOf(Item(box));
                Assert.IsNotNull(line, "PN guarda " + box + " para las armas de dotación.");
                Assert.IsTrue(line.CombatOnly);
                Assert.AreEqual(0, line.CatalogPerDay, 1e-12, "Sin asignación de catálogo.");
            }

            Assert.IsFalse(pn.LineOf(Item("box.762")).CombatOnly, "El 7.62 de PN tiene asignación diaria.");
            Assert.Greater(pn.Stock.Get(Item("box.556")), 0, "El Alto Mando entrega la munición de los fusileros de PN.");
            Assert.Greater(pn.Stock.Get(Item("box.127")), 0);
            StringAssert.Contains("SU REPOSICIÓN CORRE A CARGO DE BASE CENTRAL", Latest("ENLACE CON LAS GUARNICIONES: LAS ESCUADRAS RETIRAN").Message);
            Assert.AreEqual(4, _ammo.Calibers.Count(c => Sector(Pn).Squads.Any(q => q.Definition.Caliber == c.Definition || q.Definition.Sidearm == c.Definition)),
                "PN: 9 mm, 5.56, 7.62 y 12.7.");
        }

        // ---------------------------------------------------------------- Gasto

        [Test]
        public void PositionFireRisesAtNightAndWithThePosture()
        {
            Threat(0);
            Link();
            AmmoCaliber c556 = Caliber("cal.556");
            FrontSector pn = Sector(Pn);
            double perHour = pn.Squads.Where(q => q.Definition.Id == "sqd.rifle").Sum(q => q.Definition.WatchRounds * q.Manning);
            Minutes(60);
            long a = c556.FiredIn(pn);
            Minutes(180);
            double day = c556.FiredIn(pn) - a;
            Assert.AreEqual(perHour * 3, day, 4, "Fuego de posición de los fusileros de PN de día.");

            Until(() => _game.CurrentPhase == Core.Timing.DayPhase.Night, 1440, "Noche.");
            Minutes(30);
            long b = c556.FiredIn(pn);
            Minutes(180);
            double night = c556.FiredIn(pn) - b;
            Assert.AreEqual(AmmunitionState.NightWatch, night / day, 0.06, "De noche, barrido e iluminación.");

            Assert.AreEqual(PerimeterResult.Done, Run(new SetSectorPostureCommand(Pn, SectorPosture.Maximum)).Result);
            long m = c556.FiredIn(pn);
            Minutes(180);
            double maximum = c556.FiredIn(pn) - m;
            Assert.AreEqual(PerimeterState.UpkeepFactor(SectorPosture.Maximum), maximum / night, 0.08, "En máxima alerta, el gasto de la postura.");
            Assert.Greater(_ammo.PlannedPerDay(pn, c556), 0);
        }

        [Test]
        public void EachContactCostsABurstPerInfectedMoreAtCloseRangeAndAgainstArmor()
        {
            Threat(0);
            Link();
            Squad rifles = SquadOf(Hc, "sqd.rifle");
            FrontApproach a = rifles.Post;
            InfectedDefinition walker = _catalog.InfectedOf(InfectedKind.Walker), armored = _catalog.InfectedOf(InfectedKind.Armored);
            Func<int, double, int> cost = (size, f) => (int)Math.Ceiling(size * f * rifles.Manning - 1e-9) * rifles.Definition.Burst;

            int before = rifles.Rounds;
            _ammo.Engage(rifles.Sector, a, walker, 6, false, new StringBuilder());
            Assert.AreEqual(cost(6, 1), before - rifles.Rounds, "Una ráfaga por infectado a distancia.");

            before = rifles.Rounds;
            _ammo.Engage(rifles.Sector, a, walker, 6, true, new StringBuilder());
            Assert.AreEqual(cost(6, AmmunitionState.CloseBursts), before - rifles.Rounds, "A corta distancia, ×1.5.");

            before = rifles.Rounds;
            _ammo.Engage(rifles.Sector, a, armored, 2, false, new StringBuilder());
            Assert.AreEqual(cost(2, 1 + AmmunitionState.ArmorBursts * armored.Armor), before - rifles.Rounds, "Contra acorazados, ×(1 + 2·blindaje).");
            Assert.Greater(Caliber("cal.556").FiredIn(rifles.Sector), 0);
        }

        [Test]
        public void MachineGunWithout762FallsToTwentyPercentAndRecoversFromTheDepot()
        {
            Threat(0);
            Link();
            Outpost pn = OutpostOf(Pn);
            pn.Stock.SetAmount(Item("box.762"), 0);
            Squad mg = SquadOf(Pn, "sqd.mg");
            double baseFire = mg.Definition.Firepower * mg.Manning * mg.VeteranFactor;
            double baseMass = mg.Definition.MassFire * mg.Manning * mg.VeteranFactor;
            double approachFire = mg.Post.Fire;
            string alerts = Drain(mg, _catalog.InfectedOf(InfectedKind.Walker), 20, true, () => mg.Ammo == AmmoStatus.Dry);

            StringAssert.Contains(mg.Callsign + " SIN MUNICIÓN DE 7.62: A FUEGO DE ARMAS CORTAS (20 %)", alerts);
            Assert.IsTrue(mg.SidearmOnly, "Sigue con sus armas cortas de 9 mm.");
            Assert.AreEqual(0.2, mg.AmmoFactor, 1e-12);
            Assert.AreEqual(baseFire * 0.2, mg.Effective, 1e-9, "Sin 7.62 la ametralladora cae al 20 %.");
            Assert.AreEqual(baseMass * 0.2, mg.MassEffective, 1e-9);
            Assert.Less(mg.Post.Fire, approachFire, "Su acceso pierde fuego.");
            Assert.GreaterOrEqual(_ammo.TotalDry, 1);

            Until(() => Latest("EL DEPÓSITO DEL PUESTO NO TIENE CAJAS DE 7.62").IsValid, AmmunitionState.ResupplyMinutes + 1, "Parte de depósito sin cajas.");
            StringAssert.StartsWith("PN: EL DEPÓSITO DEL PUESTO NO TIENE CAJAS DE 7.62: " + mg.Callsign, Latest("EL DEPÓSITO DEL PUESTO NO TIENE CAJAS DE 7.62").Message);
            Assert.AreEqual(AmmoStatus.Dry, mg.Ammo, "Sin cajas no hay reposición.");
            Assert.Greater(pn.LineOf(Item("box.762")).Unmet, 0);
            Assert.Greater(Caliber("cal.762").Unserved, 0);

            long drawn = Caliber("cal.762").Drawn;
            pn.Stock.SetAmount(Item("box.762"), 10);
            Until(() => mg.Ammo == AmmoStatus.Normal, AmmunitionState.ResupplyMinutes + 1, "Repuesta desde el depósito.");
            StringAssert.Contains("RECUPERAN EL FUEGO: " + mg.Callsign, Latest("MUNICIÓN REPUESTA DESDE EL DEPÓSITO DEL PUESTO").Message);
            Assert.AreEqual(baseFire, mg.Effective, 1e-9);
            Assert.GreaterOrEqual(Caliber("cal.762").Drawn - drawn, 3, "Tres cajas de 400 para la dotación de 1.200.");
            Assert.AreEqual(_outposts.TotalBoxes, _game.Context.Counters.Get(LogisticsCounters.OutpostBoxes), 1e-6, "Las cajas de las escuadras cuentan como consumo del puesto.");
        }

        [Test]
        public void AntiTankTeamWithoutRocketsLeavesTheArmorUnchecked()
        {
            Threat(0);
            Link();
            Outpost zi = OutpostOf(Zi);
            zi.Stock.SetAmount(Item("box.at"), 0);
            Squad at = SquadOf(Zi, "sqd.at");
            InfectedDefinition walker = _catalog.InfectedOf(InfectedKind.Walker), armored = _catalog.InfectedOf(InfectedKind.Armored);
            int rockets = at.Rounds, side = at.SideRounds;
            _ammo.Engage(at.Sector, at.Post, walker, 6, false, new StringBuilder());
            Assert.AreEqual(rockets, at.Rounds, "Contra grupos corrientes no tira cohetes.");
            Assert.Less(at.SideRounds, side, "Tira con el arma personal.");

            double armorFire = at.Definition.ArmorFire * at.Manning * at.VeteranFactor;
            double light = at.Effective;
            double against = PerimeterSystem.FireAgainst(at.Post, armored, 3);
            string alerts = Drain(at, armored, 3, false, () => at.Ammo == AmmoStatus.Dry);
            StringAssert.Contains(at.Callsign + " SIN MUNICIÓN DE AT: SIN FUEGO CONTRA MASAS NI ACORAZADOS", alerts);
            Assert.AreEqual(armorFire * at.Definition.DryFire, at.ArmorEffective, 1e-9, "Sin cohetes, un 10 % contra acorazados.");
            Assert.AreEqual(light, at.Effective, 1e-9, "Contra grupos corrientes sigue igual.");
            Assert.Less(PerimeterSystem.FireAgainst(at.Post, armored, 3), against, "Las amenazas pesadas rompen la línea.");
        }

        // ---------------------------------------------------------------- Sostenimiento

        [Test]
        public void SquadDrawsCountAgainstTheDailyAllotmentAndUnallottedCalibersFollowTheMeasuredFire()
        {
            Threat(0);
            Link();
            Outpost pn = OutpostOf(Pn);
            OutpostUpkeepLine l762 = pn.LineOf(Item("box.762")), l127 = pn.LineOf(Item("box.127"));
            pn.Stock.SetAmount(Item("box.762"), 200);
            double consumed762 = l762.Consumed, consumed127 = l127.Consumed;
            long drawn762 = Caliber("cal.762").Drawn;
            Minutes(1440);
            Assert.Greater(Caliber("cal.762").Drawn - drawn762, 2, "La ametralladora de PN repone del depósito.");
            Assert.AreEqual(8, l762.Consumed - consumed762, 1.01, "PN gasta su asignación de 8 cajas: lo que retira la ametralladora va a cuenta.");
            Assert.Greater(l127.Consumed - consumed127, 0, "El 12.7 de PN sin asignación se gasta según el fuego.");
            Assert.AreEqual(_ammo.PerDayOf(pn.Sector, Item("box.127")), l127.CombatPerDay, 1e-12);
            Assert.AreEqual(l127.CombatPerDay, pn.RateOf(l127, 1), 1e-12, "Autonomía y demanda al gasto medido.");
            Assert.AreEqual(8, pn.RateOf(l762, 1), 1e-9, "La asignación manda mientras el fuego no la supere.");
            Assert.GreaterOrEqual(_ammo.MeasuredPerDay(Sector(Pn), Caliber("cal.127")), 0);
            Assert.AreEqual(_outposts.TotalBoxes, _game.Context.Counters.Get(LogisticsCounters.OutpostBoxes), 1e-6);
        }

        [Test]
        public void WithoutOutpostUpkeepTheHighCommandResuppliesTheSquads()
        {
            TestGames.NoUpkeep(_game);
            Threat(0);
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            unlocks.GrantSilently(RouteNetworkState.Unlock);
            unlocks.GrantSilently(PerimeterState.Unlock);
            Until(() => _ammo.Active, 5, "Enlace.");
            Assert.IsFalse(_outposts.SupplyActive);
            StringAssert.Contains("QUE ENTREGA EL ALTO MANDO", Latest("MUNICIONAMIENTO DE LAS GUARNICIONES EN MARCHA").Message);
            Squad mg = SquadOf(Pn, "sqd.mg");
            Drain(mg, _catalog.InfectedOf(InfectedKind.Walker), 20, true, () => mg.Ammo == AmmoStatus.Dry);
            double depot = OutpostOf(Pn).Stock.Get(Item("box.762"));
            Until(() => mg.Ammo == AmmoStatus.Normal, AmmunitionState.ResupplyMinutes + 1, "Repuesta por el Alto Mando.");
            Assert.Greater(Caliber("cal.762").HighCommand, 0);
            Assert.AreEqual(0, Caliber("cal.762").Drawn);
            Assert.AreEqual(depot, OutpostOf(Pn).Stock.Get(Item("box.762")), 1e-9, "El depósito del puesto no se toca.");
            StringAssert.Contains("POR EL ALTO MANDO", Latest("MUNICIÓN REPUESTA").Message);
        }

        [Test]
        public void AShortfallCountsOnceHoweverOftenTheSquadAsksAgain()
        {
            Threat(0);
            Link();
            Outpost pn = OutpostOf(Pn);
            pn.Stock.SetAmount(Item("box.762"), 0);
            Squad mg = SquadOf(Pn, "sqd.mg");
            Drain(mg, _catalog.InfectedOf(InfectedKind.Walker), 20, true, () => mg.Ammo == AmmoStatus.Dry);
            OutpostUpkeepLine line = pn.LineOf(Item("box.762"));
            pn.Stock.SetAmount(Item("box.762"), 0);
            double unmet = line.Unmet;
            long unserved = Caliber("cal.762").Unserved;
            int boxes = (mg.Definition.AmmoLoad - mg.Rounds + 399) / 400;
            Minutes(AmmunitionState.ResupplyMinutes * 4);
            Assert.AreEqual(boxes, mg.Owed, "Cajas pedidas y no servidas.");
            Assert.AreEqual(boxes, Caliber("cal.762").Unserved - unserved, "Cuatro peticiones de la misma falta cuentan una vez.");
            Assert.Less(line.Unmet - unmet, boxes + 48 + 1, "Desatendido: la falta de la escuadra y la asignación del día, no cuatro veces la falta.");
            pn.Stock.SetAmount(Item("box.762"), 10);
            Until(() => mg.Ammo == AmmoStatus.Normal, AmmunitionState.ResupplyMinutes + 1, "Repuesta.");
            Assert.AreEqual(0, mg.Owed);
        }

        [Test]
        public void StandingOrdersAndTheAirliftCarryTheCombatCalibersAtTheirFire()
        {
            Threat(0);
            Link();
            Outpost pn = OutpostOf(Pn);
            OutpostUpkeepLine l127 = pn.LineOf(Item("box.127")), lat = pn.LineOf(Item("box.at"));
            Assert.Greater(l127.CombatPerDay, 0, "La pesada de PN gasta 12.7.");
            Assert.AreEqual(0, lat.CombatPerDay, 1e-12, "PN no tiene contracarro.");
            pn.Stock.SetAmount(Item("box.127"), 0);
            var convoys = _game.Context.Services.Get<Logistics.Convoys.ConvoyState>();
            var dock = _game.Context.Services.Get<Logistics.Dock.DockState>();
            var fleet = _game.Context.Services.Get<Logistics.Fleet.FleetState>();
            var depots = _game.Context.Services.Get<Logistics.Depots.DepotState>();
            ItemId critical;
            double fill = Logistics.Orders.RouteOrderSystem.Gauge.Measure(convoys, depots, dock, fleet, pn.Node, Logistics.Convoys.ConvoyKind.Pallets, out critical, _outposts);
            Assert.AreEqual(0, fill, 1e-9, "Sin 12.7 en PN, la orden de palés vence.");
            Assert.AreEqual(Item("box.127"), critical);
            int[] quota = Logistics.Orders.RouteOrderSystem.Gauge.PalletQuota(convoys, dock, pn.Node, _outposts);
            Logistics.Dock.PalletRule r127 = dock.RuleForBox(Item("box.127")), rat = dock.RuleForBox(Item("box.at"));
            int want = (int)Math.Ceiling(l127.CombatPerDay * Logistics.Orders.RouteOrderSystem.Gauge.CombatDays / r127.BoxesPerPallet - 1e-9);
            Assert.AreEqual(want, quota[dock.Rules.ToList().IndexOf(r127)], "Palés de 12.7 para 7 días de fuego, no hasta llenar.");
            Assert.AreEqual(0, quota[dock.Rules.ToList().IndexOf(rat)], "Ningún cohete a un puesto sin contracarro.");
            Logistics.Orders.RouteOrderSystem.Gauge.Measure(convoys, depots, dock, fleet, pn.Node, Logistics.Convoys.ConvoyKind.Pallets, out critical);
            Assert.AreNotEqual(Item("box.127"), critical, "Sin el puesto, el medidor de antes: solo los calibres del catálogo de PN.");

            var air = _game.Context.Services.Get<Logistics.Air.AirliftState>();
            Stockpile origin = _eco.Base;
            origin.SetAmount(r127.Pallet, 4);
            bool needed;
            var loads = Logistics.Air.AirPlanner.Compose(_catalog, dock, convoys, air, fleet, origin, pn.Node, 1, 6, 6000, out needed, pn);
            Assert.IsTrue(needed);
            Assert.IsTrue(loads.Any(l => l.Item == r127.Pallet), "El puente aéreo lleva 12.7 a PN aunque falte menos de medio palé y no haya cajas sueltas.");
        }

        // ---------------------------------------------------------------- Persistencia

        [Test]
        public void SaveAndLoadKeepTheAmmunitionWithIdenticalEvolution()
        {
            Threat(3);
            Link();
            OutpostOf(Zi).Stock.SetAmount(Item("box.556"), 0);
            Minutes(900);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                load.Game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, 3) });
                AmmunitionState twin = load.Game.Context.Services.Get<AmmunitionState>();
                Assert.AreEqual(_ammo.Hours, twin.Hours);
                for (int i = 0; i < _ammo.Calibers.Count; i++)
                {
                    Assert.AreEqual(_ammo.Calibers[i].Fired, twin.Calibers[i].Fired);
                    Assert.AreEqual(_ammo.FiredLastDay(_ammo.Calibers[i]), twin.FiredLastDay(twin.Calibers[i]), 1e-9);
                }

                GarrisonState g = load.Game.Context.Services.Get<GarrisonState>();
                CollectionAssert.AreEqual(_game.Context.Services.Get<GarrisonState>().Squads.Select(q => q.Callsign + " " + q.Rounds + " " + q.SideRounds + " " + q.Ammo).ToArray(),
                    g.Squads.Select(q => q.Callsign + " " + q.Rounds + " " + q.SideRounds + " " + q.Ammo).ToArray());
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(900);
                load.Game.Step(900L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                Assert.AreEqual(_ammo.TotalResupplies, twin.TotalResupplies);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        // ---------------------------------------------------------------- Presentación

        [Test]
        public void FrontTabShowsTheAmmunitionOfEverySquadAndTheSectorDepot()
        {
            Threat(0);
            Link();
            var model = new PerimeterModel();
            model.Select(Pn);
            model.Refresh(_game);
            AmmunitionPanel panel = model.Ammunition;
            Assert.IsTrue(panel.Visible);
            Assert.IsFalse(panel.Alert);
            CollectionAssert.AreEqual(new[] { "9X19MM PARABELLUM", "5.56X45MM OTAN", "7.62X51MM OTAN", "12.7X99MM" }, panel.Rows.Select(r => r.Title).ToArray());
            StringAssert.StartsWith("A MANO ", panel.Rows[2].HandText);
            StringAssert.StartsWith("DEPÓSITO DEL PUESTO ", panel.Rows[2].DepotText);
            StringAssert.Contains("DEL DEPÓSITO DEL PUESTO DEL SECTOR", panel.SourceText);
            StringAssert.StartsWith("4 DE 4 ESCUADRAS CON MUNICIÓN NORMAL", panel.StatusText);
            GarrisonSquadRow mgRow = model.Garrison.Squads.First(r => r.Callsign.StartsWith("AMT-", StringComparison.Ordinal));
            StringAssert.StartsWith("MUNICIÓN: 7.62 ", mgRow.AmmoText);
            StringAssert.Contains("ARMA PERSONAL 9MM", mgRow.AmmoText);
            StringAssert.Contains("DOTACIÓN 1.200 DE 7.62, RÁFAGAS DE 15", model.Garrison.Forms.First(f => f.Id == "sqd.mg").FireText);
            Assert.AreEqual(string.Empty, model.Sectors.First(s => s.Id == Pn).AmmoText);

            OutpostOf(Pn).Stock.SetAmount(Item("box.762"), 0);
            Squad mg = SquadOf(Pn, "sqd.mg");
            Drain(mg, _catalog.InfectedOf(InfectedKind.Walker), 20, true, () => mg.Ammo == AmmoStatus.Dry);
            model.Refresh(_game);
            Assert.IsTrue(panel.Alert);
            Assert.IsTrue(panel.Rows[2].Alert, "Escuadra sin munición y depósito sin cajas.");
            PerimeterSectorRow pnRow = model.Sectors.First(s => s.Id == Pn);
            int dry = Sector(Pn).Squads.Count(q => q.Status == SquadStatus.Posted && q.Ammo == AmmoStatus.Dry);
            Assert.GreaterOrEqual(dry, 1, "Los contactos vacían también a los fusileros del mismo acceso.");
            StringAssert.StartsWith("MUNICIÓN: " + dry + " SIN MUNICIÓN", pnRow.AmmoText);
            StringAssert.Contains(dry + " SIN MUNICIÓN", panel.StatusText);
            Assert.IsTrue(pnRow.AmmoAlert);
            mgRow = model.Garrison.Squads.First(r => r.Id == mg.Id);
            StringAssert.Contains("A FUEGO DE ARMAS CORTAS (20 %)", mgRow.AmmoText);
            Assert.AreEqual(AmmoStatus.Dry, mgRow.Ammo);
            Assert.IsTrue(mgRow.Alert);
        }

        [Test]
        public void FrontRefreshFollowsTheSectorDepotWithoutWaitingForTheMinute()
        {
            Threat(0);
            Link();
            var model = new PerimeterModel();
            model.Select(Pn);
            model.Refresh(_game);
            string depot = model.Ammunition.Rows[2].DepotText;
            StringAssert.StartsWith("DEPÓSITO DEL PUESTO ", depot);
            model.Refresh(_game);
            Assert.AreSame(depot, model.Ammunition.Rows[2].DepotText, "Sin cambio se conserva lo compuesto.");

            // El depósito del puesto cambia fuera del minuto: el panel lo sigue en el siguiente refresco.
            Stockpile stock = OutpostOf(Pn).Stock;
            stock.SetAmount(Item("box.762"), stock.Get(Item("box.762")) + 7);
            model.Refresh(_game);
            Assert.AreNotEqual(depot, model.Ammunition.Rows[2].DepotText);
            StringAssert.StartsWith("DEPÓSITO DEL PUESTO ", model.Ammunition.Rows[2].DepotText);
        }

        [Test]
        public void SitrepCarriesTheAmmunitionStateAndTheLastDayExpenditure()
        {
            Link();
            Until(() => _perimeter.LastSitrep.Length > 0, 26 * 60, "Parte de situación.");
            StringAssert.Contains("MUNICIÓN: ", _perimeter.LastSitrep);
            StringAssert.Contains("GASTO 24 H: ", _perimeter.LastSitrep);
            StringAssert.Contains("7.62 ", _perimeter.LastSitrep);
        }
    }
}
