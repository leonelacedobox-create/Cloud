using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Combat;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Recovery;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.47: infestación del sector caído, operaciones de recaptura, reguarnición, consolidación y reapertura del puesto.</summary>
    public sealed class RecoveryTests
    {
        private const string Pn = "sec.north_bridge";
        private const string Hasty = "rcv.hasty";
        private const string Deliberate = "rcv.deliberate";
        private const string Rifle = "sqd.rifle";
        private const string Mg = "sqd.mg";

        private GameManager _game;
        private PerimeterState _perimeter;
        private SectorIntegrityState _integrity;
        private RecoveryState _recovery;
        private GarrisonState _garrison;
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
            _integrity = _game.Context.Services.Get<SectorIntegrityState>();
            _recovery = _game.Context.Services.Get<RecoveryState>();
            _garrison = _game.Context.Services.Get<GarrisonState>();
            _outposts = _game.Context.Services.Get<OutpostState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private void Link()
        {
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            unlocks.GrantSilently(RouteNetworkState.Unlock);
            unlocks.GrantSilently(PerimeterState.Unlock);
            Until(() => _integrity.Active && _outposts.Initialized && _outposts.CombatSeeded, 5, "Enlace, puestos dotados e integridad en seguimiento.");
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

        private FrontSector Sector(string id) => _perimeter.Find(id);

        private SectorIntegrity Of(string id) => _integrity.Of(Sector(id));

        private SectorInfestation Inf(string id) => _recovery.Of(Sector(id));

        private double Amount(string key) => _eco.Base.Get(_eco.Catalog.Require(key));

        private void SetAmount(string key, double amount) => _eco.Base.SetAmount(_eco.Catalog.Require(key), amount);

        private void Stock()
        {
            SetAmount("res.fuel", 2000);
            SetAmount("res.explosive", 500);
            SetAmount("res.parts", 600);
            SetAmount("res.scrap", 2000);
        }

        /// <summary>Infiltraciones directas hasta dejar el interior sin control; el sector cae y se ocupa en el minuto siguiente.</summary>
        private void Overwhelm(string id)
        {
            FrontSector f = Sector(id);
            for (int i = 0; i < 20 && Of(id).Control > 1e-9; i++) _integrity.Breach(f, 200);
            Until(() => Of(id).Fallen && Inf(id).Active, 3, "El sector cae y queda ocupado.");
        }

        /// <summary>Sector caído con la guarnición replegada ya en la reserva y la infestación congelada.</summary>
        private void FallFrozen(string id)
        {
            Link();
            Threat(0);
            Stock();
            Overwhelm(id);
            Until(() => _garrison.Squads.All(q => q.Sector != Sector(id) || q.Status != SquadStatus.Withdrawing), 120, "Guarnición replegada en Base Central.");
        }

        private OrderRecaptureCommand Order(string plan, params string[] squads) => Run(new OrderRecaptureCommand(Pn, plan, squads));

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
                JsonObject o = entries[i].AsObject();
                if (o.GetString("id", string.Empty) == id) return o;
            }

            throw new AssertionException("Sin entrada " + id);
        }

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void CatalogCarriesTheRecapturePlansAndTheInfestationOfAFallenSector()
        {
            Assert.AreEqual(2, _catalog.RecoveryPlans.Count);
            RecoveryPlanDefinition hasty = _catalog.RecoveryPlans.Require(Hasty), deliberate = _catalog.RecoveryPlans.Require(Deliberate);
            Assert.AreEqual(Hasty, _catalog.RecoveryPlans[0].Id, "Ordenados: el inmediato primero.");
            Assert.Less(hasty.PrepHours, deliberate.PrepHours, "El inmediato se alista antes.");
            Assert.Greater(deliberate.Power, hasty.Power, "El deliberado rinde más por punto de potencia.");
            Assert.Less(deliberate.SuccessLoss, hasty.SuccessLoss);
            Assert.Greater(deliberate.Control, hasty.Control);
            Assert.Less(deliberate.Spread, hasty.Spread, "El reconocimiento reduce la incertidumbre.");
            Assert.Greater(deliberate.Shield, hasty.Shield, "El deliberado contiene mejor las infiltraciones al consolidar.");
            Assert.AreEqual(0.6, hasty.Shield, 1e-9);
            Assert.IsTrue(deliberate.Cost.AmountOf(_catalog.Items.Require("res.explosive")) > 0, "Cargas de demolición.");
            SectorStatusDefinition fallen = _catalog.StatusOf(SectorStatus.Fallen);
            Assert.AreEqual(40, fallen.InfestStart, 1e-9);
            Assert.AreEqual(2, fallen.InfestPerHour, 1e-9);
            Assert.AreEqual(240, fallen.InfestCap, 1e-9);

            StringAssert.Contains("mínimas superan", Rejects("recovery", e => Entry(e, Hasty).Set("minSquads", 8)));
            StringAssert.Contains("consolidación necesita", Rejects("recovery", e => Entry(e, Hasty).Set("consolidatePerHour", 0)));
            StringAssert.Contains("solo actúa durante la consolidación", Rejects("recovery", e => Entry(e, Hasty).Set("consolidateHours", 0).Set("consolidatePerHour", 0)));
            StringAssert.Contains("autorización desconocida", Rejects("recovery", e => Entry(e, Deliberate).Set("unlock", "unl.inexistente")));
            StringAssert.Contains("no cuesta menos bajas", Rejects("recovery", e => Entry(e, Hasty).Set("failLoss", 0.05)));
            StringAssert.Contains("tope de la infestación", Rejects("sectorstatus", e => Entry(e, "sts.fallen").Set("infestCap", 10)));
        }

        [Test]
        public void TheChanceFollowsTheBalanceOfForcesWithCertaintiesAtTheEnds()
        {
            RecoveryPlanDefinition hasty = _catalog.RecoveryPlans.Require(Hasty);
            Assert.AreEqual(0.5, RecoveryState.ChanceOf(1, hasty), 1e-9, "Con fuerzas iguales, a partes iguales.");
            Assert.AreEqual(1, RecoveryState.ChanceOf(1 / (1 - hasty.Spread), hasty), 1e-9);
            Assert.AreEqual(0, RecoveryState.ChanceOf(1 / (1 + hasty.Spread), hasty), 1e-9);
            Assert.AreEqual(0, RecoveryState.ChanceOf(0, hasty), 1e-9);
            Assert.Greater(RecoveryState.ChanceOf(1.4, hasty), RecoveryState.ChanceOf(1.2, hasty));
            Assert.AreEqual(0.8, RecoveryState.ChanceOf(RecoveryState.RatioFor(0.8, hasty), hasty), 1e-9, "Inversa de la probabilidad.");
            Assert.AreEqual(4.8, RecoveryState.PowerFor(0.5, hasty, 48), 1e-9, "R = 1 contra 48 infectados a 10 por punto.");
            SquadDefinition rifle = _catalog.Squads.Require(Rifle);
            Assert.AreEqual(rifle.Men * (rifle.Firepower + rifle.MassFire), RecoveryState.PowerOf(rifle, 1), 1e-9);
            Assert.Less(RecoveryState.LossFactor(3), RecoveryState.LossFactor(1));
            Assert.AreEqual(1, RecoveryState.LossFactor(1), 1e-9);
        }

        // ---------------------------------------------------------------- Infestación

        [Test]
        public void AFallenSectorIsOccupiedAndItsInfestationGrowsWithTheHoursUpToTheCap()
        {
            Link();
            Assert.IsFalse(Inf(Pn).Active);
            Overwhelm(Pn);
            SectorInfestation inf = Inf(Pn);
            double start = _recovery.StartOf(Sector(Pn));
            Assert.AreEqual(40 * Sector(Pn).Sector.ThreatLevel, start, 1e-9);
            Assert.AreEqual(start, inf.Infected, inf.Rate / 60 + 1e-9);
            Assert.AreEqual(_recovery.CapOf(Sector(Pn)), inf.Cap, 1e-9);
            StringAssert.Contains("SECTOR OCUPADO", _game.Log.FindLatestContaining("SECTOR OCUPADO").Message);
            Minutes(120);
            Assert.Greater(inf.Rate, 0);
            Assert.Greater(inf.Infected, start + 1, "Entran infectados cada hora.");
            Assert.AreEqual(inf.Infected, inf.Peak, 1e-9);
            Threat(0);
            Minutes(1);
            double frozen = inf.Infected;
            Minutes(60);
            Assert.AreEqual(frozen, inf.Infected, 1e-9, "Sin amenaza, no entra nadie.");
            Threat(1000);
            Until(() => inf.Infected >= inf.Cap - 1e-9, 60, "La infestación llega a su tope.");
            Minutes(30);
            Assert.AreEqual(inf.Cap, inf.Infected, 1e-9);
            Assert.IsNotNull(_game.Log.FindLatestContaining("INFESTACIÓN DEL SECTOR CAÍDO EN SU MÁXIMO"));
            Assert.IsFalse(Inf("sec.rail_depot").Active, "Un sector en pie no se infesta.");
            StringAssert.Contains("SECTORES CAÍDOS: PN", _recovery.SitrepClause());
            StringAssert.Contains("SIN OPERACIÓN DE RECAPTURA", _recovery.SitrepClause());
        }

        // ---------------------------------------------------------------- Órdenes

        [Test]
        public void OrdersAreCheckedAgainstTheSectorThePlanTheReserveAndTheMaterial()
        {
            Link();
            Threat(0);
            Stock();
            Assert.AreEqual(RecoveryResult.NotFallen, Order(Hasty, Rifle, Rifle).Result);
            Overwhelm(Pn);
            Assert.AreEqual(RecoveryResult.NoMen, Order(Hasty, Rifle, Rifle, Rifle, Mg).Result, "La guarnición replegada aún no ha vuelto a la reserva.");
            Until(() => _garrison.Squads.All(q => q.Sector != Sector(Pn) || q.Status != SquadStatus.Withdrawing), 120, "Guarnición replegada en Base Central.");
            Assert.AreEqual(RecoveryResult.TooFew, Order(Hasty, Rifle).Result);
            Assert.AreEqual(RecoveryResult.TooFew, Order(Deliberate, Rifle, Rifle).Result, "El deliberado exige tres escuadras.");
            Assert.AreEqual(RecoveryResult.TooMany, Order(Hasty, Rifle, Rifle, Rifle, Rifle, Rifle, Rifle, Rifle).Result);
            Assert.AreEqual(RecoveryResult.NoSlot, Order(Hasty, Rifle, Rifle, Rifle, Rifle, Rifle).Result, "PN tiene cuatro plazas de escuadra.");
            Assert.AreEqual(RecoveryResult.Invalid, Order(Hasty, Rifle, "sqd.mortar").Result, "El mortero no asalta.");
            Assert.AreEqual(RecoveryResult.Invalid, Order("rcv.inexistente", Rifle, Rifle).Result);
            SetAmount("res.fuel", 50);
            Assert.AreEqual(RecoveryResult.NoMaterial, Order(Hasty, Rifle, Rifle).Result);
            SetAmount("res.fuel", 2000);

            int reserve = _garrison.ReserveCount;
            double parts = Amount("res.parts"), fuel = Amount("res.fuel");
            OrderRecaptureCommand cmd = Order(Hasty, Rifle, Rifle);
            Assert.AreEqual(RecoveryResult.Done, cmd.Result);
            RecaptureOperation op = cmd.Operation;
            Assert.AreSame(op, _recovery.OperationIn(Sector(Pn)));
            Assert.AreEqual(RecapturePhase.Staging, op.Phase);
            Assert.AreEqual(2, op.Squads.Count);
            int men = 2 * _catalog.Squads.Require(Rifle).Men;
            Assert.AreEqual(men, op.Men);
            Assert.AreEqual(reserve - men, _garrison.ReserveCount);
            Assert.AreEqual(fuel - 120, Amount("res.fuel"), 1e-6);
            Assert.AreEqual(parts - 32, Amount("res.parts"), 1e-6);
            Assert.IsTrue(op.Squads.All(q => q.InOperation && q.Status == SquadStatus.Forming && q.Sector == Sector(Pn) && q.Post != null));
            Assert.Greater(op.Chance, 0.9, "Dos escuadras de fusileros contra cuarenta infectados.");
            StringAssert.Contains("ORDEN DE RECAPTURA DE PN: ASALTO INMEDIATO CON 2 ESCUADRAS", _game.Log.FindLatestContaining("ORDEN DE RECAPTURA").Message);
            Assert.AreEqual(RecoveryResult.Busy, Order(Hasty, Rifle, Rifle).Result);
            Assert.AreEqual(GarrisonResult.Operation, Run(new WithdrawSquadCommand(op.Squads[0].Id)).Result);
            string other = Sector(Pn).Approaches.First(a => a != op.Squads[0].Post).Definition.Id;
            Assert.AreEqual(GarrisonResult.Operation, Run(new RedeploySquadCommand(op.Squads[0].Id, other)).Result);
            Assert.AreEqual(GarrisonResult.Fallen, Run(new FormSquadCommand(Pn, Rifle)).Result, "Las escuadras corrientes siguen sin entrar en un sector caído.");
            StringAssert.Contains("RECAPTURA EN CURSO (ASALTO INMEDIATO, ALISTAMIENTO EN BASE CENTRAL)", _recovery.SitrepClause());
        }

        // ---------------------------------------------------------------- Recaptura

        [Test]
        public void AStrongForceRetakesTheSectorStaysAsItsGarrisonAndConsolidatesTheInterior()
        {
            FallFrozen(Pn);
            FrontSector pn = Sector(Pn);
            Assert.AreEqual(1 + _catalog.StatusOf(SectorStatus.Fallen).Pressure, pn.Left.Pressure, 1e-9);
            Assert.IsTrue(_outposts.IsAbandoned(pn.Sector));
            RecaptureOperation op = Order(Hasty, Rifle, Rifle, Rifle, Mg).Operation;
            Assert.IsNotNull(op);
            int rounds = op.Squads[0].Definition.AmmoLoad;
            Until(() => op.Phase == RecapturePhase.March, 61, "Alistada en una hora.");
            Assert.IsTrue(op.Squads.All(q => q.Status == SquadStatus.Moving));
            Until(() => op.Phase == RecapturePhase.Assault, (int)GarrisonState.TransitMinutes(pn) + 1, "En la base de partida tras la marcha.");
            Assert.IsTrue(op.Squads.All(q => q.Status == SquadStatus.Assaulting));
            Assert.Less(op.Squads[0].Rounds, rounds, "El asalto gasta munición.");
            Assert.AreEqual(Inf(Pn).Infected, op.Engaged, 1e-9);
            Assert.Greater(op.Ratio, 1 / (1 - op.Plan.Spread), "Fuerza aplastante.");
            Assert.AreEqual(1, op.Chance, 1e-9);
            Assert.IsNotNull(_game.Log.FindLatestContaining("ASALTO DE RECAPTURA EN CURSO"));
            Assert.AreEqual(RecoveryResult.Assaulting, Run(new CancelRecaptureCommand(Pn)).Result);
            var squads = op.Squads.ToArray();
            Until(() => !pn.Fallen, (int)(op.Plan.AssaultHours * 60) + 2, "El asalto resuelve.");

            SectorIntegrity s = Of(Pn);
            Assert.AreEqual(SectorStatus.Red, s.Status);
            Assert.AreEqual(1, s.Recoveries);
            Assert.AreEqual(1, _integrity.TotalRecoveries);
            Assert.GreaterOrEqual(s.Control, op.Plan.Control - 1e-9);
            Assert.Greater(s.Index, 0, "Medido con la nueva guarnición.");
            StringAssert.StartsWith("RECUPERADO EL DÍA", s.RecoveryText);
            Assert.IsNull(_recovery.OperationIn(pn));
            Assert.IsFalse(Inf(Pn).Active);
            Assert.AreEqual(0, Inf(Pn).Infected, 1e-9);
            Assert.AreEqual(1, _recovery.TotalRecaptured);
            Assert.AreEqual(RecaptureOutcome.Recaptured, _recovery.History.Last().Outcome);
            Assert.IsTrue(squads.All(q => q.Status == SquadStatus.Posted && q.Operation == 0 && !q.InOperation && pn.Squads.Contains(q)), "La fuerza queda de guarnición.");
            Assert.Greater(pn.Manned, 0);
            Assert.IsFalse(_outposts.IsAbandoned(pn.Sector), "Puesto reabierto.");
            Assert.AreEqual(1, _outposts.Reopened);
            Assert.AreEqual(1, pn.Left.Pressure, 1e-9, "La presión vuelve al sector.");
            Assert.IsTrue(pn.AutoRepair);
            Until(() => pn.Jobs.Count > 0, 31, "Los zapadores rehacen las posiciones arrasadas.");
            string report = _game.Log.FindLatestContaining("SECTOR RECUPERADO POR").Message;
            StringAssert.Contains("PN: SECTOR RECUPERADO POR ASALTO INMEDIATO", report);
            StringAssert.Contains("PUESTO REABIERTO CON EL DEPÓSITO VACÍO", report);
            StringAssert.Contains("4 ESCUADRAS QUEDAN DE GUARNICIÓN", report);
            StringAssert.Contains("RUINAS ACONDICIONADAS: ", report);
            Assert.IsTrue(pn.Positions.Where(x => x.Built).All(x => !x.Disabled && x.Integrity >= x.MaxIntegrity * op.Plan.Restore * 0.95), "Las ruinas quedan en servicio al 20 % (menos el desgaste de unos minutos).");
            Assert.AreEqual(1, _game.Context.Counters.Get(CombatCounters.SectorsRecaptured));
            Assert.AreEqual(PerimeterResult.Done, Run(new SetSectorPostureCommand(Pn, SectorPosture.Reinforced)).Result, "El sector vuelve a admitir órdenes.");

            SectorInfestation inf = Inf(Pn);
            Assert.IsTrue(inf.Consolidating(_perimeter.Minute));
            Assert.IsTrue(s.Shielding(_perimeter.Minute), "La fuerza contiene las infiltraciones mientras consolida.");
            Assert.AreEqual(inf.ConsolidateUntil, s.ShieldUntil);
            StringAssert.Contains("CADA INFILTRACIÓN CUESTA UN 60 % MENOS DE CONTROL", report);
            double control = s.Control;
            SectorStatusDefinition now = _catalog.StatusOf(s.Status);
            double lost = _integrity.Breach(pn, 4);
            Assert.AreEqual(4 * now.BreachLoss * (1 - op.Plan.Shield), lost, 1e-9, "Contenida en un 60 %.");
            Assert.AreEqual(4 * now.BreachLoss * op.Plan.Shield, s.Shielded, 1e-9);
            control -= lost;
            Minutes(60);
            Assert.GreaterOrEqual(s.Control, control + op.Plan.ConsolidatePerHour - 1, "La consolidación añade control cada hora.");
            StringAssert.Contains("RECUPERADO, EN CONSOLIDACIÓN", _recovery.SitrepClause());
            Until(() => !inf.Consolidating(_perimeter.Minute) && inf.ConsolidateUntil < 0, (int)(op.Plan.ConsolidateHours * 60) + 2, "La consolidación termina.");
            Assert.Greater(inf.Consolidated, op.Plan.ConsolidatePerHour * op.Plan.ConsolidateHours - 1);
            StringAssert.Contains("CONTENIDOS EN LAS INFILTRACIONES", _game.Log.FindLatestContaining("CONSOLIDACIÓN DEL INTERIOR TERMINADA").Message);
            Assert.IsFalse(s.Shielding(_perimeter.Minute), "Sin contención al terminar la consolidación.");
            Assert.AreEqual(string.Empty, _recovery.SitrepClause());
        }

        [Test]
        public void AWeakForceIsRepulsedWithLossesAndLeavesTheSectorFallenWithFewerInfected()
        {
            Link();
            Stock();
            Threat(0);
            Overwhelm(Pn);
            Until(() => _garrison.Squads.All(q => q.Sector != Sector(Pn) || q.Status != SquadStatus.Withdrawing), 120, "Guarnición replegada en Base Central.");
            Threat(1000);
            Until(() => Inf(Pn).Infected >= Inf(Pn).Cap - 1e-9, 60, "Infestación en su tope.");
            Threat(0);
            int killedBefore = _garrison.TotalKilled;
            RecaptureOperation op = Order(Hasty, Rifle, Rifle).Operation;
            Assert.IsNotNull(op);
            Assert.AreEqual(0, op.Chance, 1e-9, "Dos escuadras de fusileros contra la infestación máxima.");
            var squads = op.Squads.ToArray();
            int men = squads.Sum(q => q.Present);
            Until(() => _recovery.OperationIn(Sector(Pn)) == null, 60 + (int)GarrisonState.TransitMinutes(Sector(Pn)) + (int)(op.Plan.AssaultHours * 60) + 3, "El asalto resuelve.");

            Assert.IsTrue(Sector(Pn).Fallen, "El sector sigue caído.");
            Assert.AreEqual(1, _recovery.TotalRepulsed);
            RecaptureRecord r = _recovery.History.Last();
            Assert.AreEqual(RecaptureOutcome.Repulsed, r.Outcome);
            Assert.Greater(r.Killed + r.Evacuated + r.Wounded, 0, "Un asalto rechazado cuesta bajas.");
            Assert.AreEqual(killedBefore + r.Killed, _garrison.TotalKilled);
            Assert.Greater(r.Cleared, 0);
            Assert.AreEqual(Inf(Pn).Cap - r.Cleared, Inf(Pn).Infected, 1e-6, "La infestación baja en lo batido.");
            Assert.AreEqual(1, Inf(Pn).Repulses);
            Assert.IsTrue(squads.All(q => q.Status == SquadStatus.Withdrawing && !q.InOperation && !Sector(Pn).Squads.Contains(q)));
            Assert.Less(squads.Sum(q => q.Present), men);
            StringAssert.Contains("PN: ASALTO DE RECAPTURA RECHAZADO", _game.Log.FindLatestContaining("ASALTO DE RECAPTURA RECHAZADO").Message);
            Assert.IsTrue(_garrison.Register.Any(c => c.Place == GarrisonState.AssaultPlace), "Bajas en la relación con su lugar.");
            Until(() => squads.All(q => _garrison.Find(q.Id) == null), (int)GarrisonState.TransitMinutes(Sector(Pn)) + 2, "La fuerza llega a Base Central y se disuelve.");
            Assert.IsTrue(_outposts.IsAbandoned(_catalog.Sectors.Require(Pn)));
        }

        [Test]
        public void ASuspendedOperationDisbandsInStagingAndTurnsBackOnTheMarch()
        {
            FallFrozen(Pn);
            int reserve = _garrison.ReserveCount;
            double fuel = Amount("res.fuel"), parts = Amount("res.parts");
            RecaptureOperation op = Order(Hasty, Rifle, Rifle).Operation;
            var squads = op.Squads.ToArray();
            Minutes(20);
            Assert.AreEqual(RecoveryResult.Done, Run(new CancelRecaptureCommand(Pn)).Result);
            Assert.IsNull(_recovery.OperationIn(Sector(Pn)));
            Assert.AreEqual(reserve, _garrison.ReserveCount, "Los hombres vuelven a la reserva.");
            Assert.AreEqual(fuel, Amount("res.fuel"), 1e-6, "Todo el material de vuelta al parque.");
            Assert.AreEqual(parts, Amount("res.parts"), 1e-6);
            Assert.IsTrue(squads.All(q => _garrison.Find(q.Id) == null));
            Assert.AreEqual(1, _recovery.TotalCancelled);
            Assert.AreEqual(RecoveryResult.NoOperation, Run(new CancelRecaptureCommand(Pn)).Result);

            op = Order(Hasty, Rifle, Rifle).Operation;
            squads = op.Squads.ToArray();
            Until(() => op.Phase == RecapturePhase.March, 61, "En marcha.");
            Minutes(10);
            Assert.AreEqual(RecoveryResult.Done, Run(new CancelRecaptureCommand(Pn)).Result);
            Assert.IsTrue(squads.All(q => q.Status == SquadStatus.Withdrawing && q.Remaining <= 12 && !q.InOperation), "Da la vuelta desde donde iba.");
            Assert.AreEqual(fuel - 120, Amount("res.fuel"), 1e-6, "El combustible del plan se dio por consumido.");
            StringAssert.Contains("OPERACIÓN DE RECAPTURA SUSPENDIDA", _game.Log.FindLatestContaining("SUSPENDIDA").Message);
            Until(() => squads.All(q => _garrison.Find(q.Id) == null), 15, "Vuelve a Base Central.");
            Assert.AreEqual(parts, Amount("res.parts"), 1e-6, "Las armas vuelven al parque.");
            Assert.AreEqual(2, _recovery.TotalCancelled);
        }

        // ---------------------------------------------------------------- Presentación

        [Test]
        public void FrontTabPlansTheForceEstimatesTheOddsAndFollowsTheOperationToConsolidation()
        {
            var model = new PerimeterModel();
            model.Select(Pn);
            Link();
            model.Refresh(_game);
            Assert.IsFalse(model.Recovery.Visible, "Sin panel con el sector en pie.");

            FallFrozen(Pn);
            model.Refresh(_game);
            RecoveryPanel p = model.Recovery;
            Assert.IsTrue(p.Visible);
            Assert.IsTrue(p.Alert);
            Assert.AreEqual(RecoveryMode.Planning, p.Mode);
            StringAssert.StartsWith(RecoveryState.Count(Inf(Pn).Infected) + " INFECTADOS EN EL INTERIOR", p.InfestationText);
            StringAssert.Contains("OCUPADO DESDE HACE", p.InfestationText);
            Assert.AreEqual(Inf(Pn).Infected / Inf(Pn).Cap, p.Infestation, 1e-9);
            Assert.AreEqual(2, p.Plans.Count);
            Assert.IsTrue(p.Plans[0].Selected, "El primer plan por defecto.");
            Assert.AreEqual(Hasty, p.PlanId);
            StringAssert.StartsWith("ALISTAMIENTO 1 H · ASALTO 1 H 30 MIN · 10 INFECTADOS POR PUNTO", p.Plans[0].Text);
            Assert.IsTrue(p.Force.All(r => r.Id != "sqd.mortar"), "El mortero no asalta.");

            // Fuerza propuesta: la menor que alcanza el 85 % con la infestación prevista al asalto.
            Assert.GreaterOrEqual(p.Chance, RecoveryPanel.SuggestedChance - 1e-9);
            Assert.GreaterOrEqual(p.ForceIds().Count, 2);
            Assert.IsTrue(p.CanOrder, p.OrderBlock);
            StringAssert.StartsWith("FUERZA: " + p.ForceIds().Count + " ESCUADRAS", p.ForceText);
            StringAssert.Contains("INFESTACIÓN PREVISTA AL ASALTO", p.ForceText);
            StringAssert.StartsWith("RELACIÓN DE FUERZAS ", p.OddsText);
            StringAssert.StartsWith("PARA EL 50 %: POTENCIA ", p.GuideText);
            StringAssert.StartsWith("MATERIAL: ", p.CostText);
            StringAssert.Contains("SI SE RECHAZA", p.OutcomeText);
            StringAssert.Contains(" INFECTADOS OCUPAN EL INTERIOR", model.SectorStatus.StatusText);
            PerimeterSectorRow card = model.Sectors.First(r => r.Id == Pn);
            StringAssert.Contains("INFECTADOS EN EL INTERIOR · SIN OPERACIÓN DE RECAPTURA", card.StatusLine);

            // Composición a mano: una sola escuadra no basta para el plan; el deliberado exige tres.
            foreach (RecoveryForceRow r in p.Force.ToArray()) for (int k = r.Count; k > 0; k--) p.Remove(r.Id);
            p.Add(Rifle);
            model.Refresh(_game);
            Assert.AreEqual(1, p.ForceIds().Count);
            Assert.IsFalse(p.CanOrder);
            Assert.AreEqual("EL PLAN EXIGE AL MENOS 2 ESCUADRAS", p.OrderBlock);
            Assert.IsNull(RecoveryPanel.Order(_game, p), "Sin orden si no se puede.");
            p.Add(Rifle);
            p.SelectPlan(Deliberate);
            model.Refresh(_game);
            Assert.IsTrue(p.Plans[1].Selected);
            Assert.AreEqual("EL PLAN EXIGE AL MENOS 3 ESCUADRAS", p.OrderBlock);
            p.SelectPlan(Hasty);
            model.Refresh(_game);
            double two = p.Chance;
            p.Add(Mg);
            model.Refresh(_game);
            Assert.Greater(p.Chance, two - 1e-9, "Más fuerza, más probabilidad.");
            for (int i = 0; i < 6; i++) p.Add(Rifle);
            model.Refresh(_game);
            RecoveryForceRow rifle = p.Force.First(r => r.Id == Rifle);
            Assert.IsFalse(rifle.CanAdd, "Sin más plazas.");
            StringAssert.StartsWith("SIN MÁS PLAZAS EN EL SECTOR", rifle.AddBlock);
            Assert.IsFalse(p.CanOrder);
            p.Suggest();
            model.Refresh(_game);
            Assert.IsTrue(p.CanOrder, "La fuerza propuesta vuelve a ser válida.");
            int squads = p.ForceIds().Count;

            OrderRecaptureCommand cmd = RecoveryPanel.Order(_game, p);
            Assert.IsNotNull(cmd);
            _game.Step(1);
            Assert.AreEqual(RecoveryResult.Done, cmd.Result);
            model.Refresh(_game);
            Assert.AreEqual(RecoveryMode.Operation, p.Mode);
            StringAssert.StartsWith("ASALTO INMEDIATO · ALISTAMIENTO EN BASE CENTRAL · MARCHA EN ", p.OperationText);
            StringAssert.Contains(" HOMBRES · POTENCIA ", p.OperationForce);
            Assert.IsTrue(p.CanCancel);
            Assert.AreEqual(0, p.Plans.Count, "Sin planes con la operación en curso.");
            Assert.AreEqual(squads, cmd.Operation.Squads.Count);
            StringAssert.Contains("RECAPTURA: ALISTAMIENTO EN BASE CENTRAL", model.Sectors.First(r => r.Id == Pn).StatusLine);
            double progress = p.Progress;
            Until(() => cmd.Operation.Phase == RecapturePhase.Assault, 61 + (int)GarrisonState.TransitMinutes(Sector(Pn)), "Asalto.");
            model.Refresh(_game);
            Assert.Greater(p.Progress, progress);
            StringAssert.Contains("ASALTO EN CURSO · RESOLUCIÓN EN ", p.OperationText);
            Assert.IsFalse(p.CanCancel);
            Assert.AreEqual("ASALTO EN CURSO: NO SE PUEDE SUSPENDER", p.CancelBlock);
            Assert.IsNull(RecoveryPanel.Cancel(_game, p));
            Until(() => !Sector(Pn).Fallen, (int)(cmd.Operation.Plan.AssaultHours * 60) + 2, "Recuperado.");

            model.Refresh(_game);
            Assert.IsTrue(p.Visible);
            Assert.AreEqual(RecoveryMode.Consolidating, p.Mode);
            Assert.IsFalse(p.Alert);
            StringAssert.StartsWith("CONSOLIDACIÓN DEL INTERIOR: +4 PUNTOS DE CONTROL/H · QUEDAN ", p.ConsolidationText);
            StringAssert.Contains(" · INFILTRACIONES −60 % DE CONTROL", p.ConsolidationText);
            StringAssert.StartsWith("RECUPERADO EL DÍA", p.RecoveryText);
            Assert.AreEqual(1, p.History.Count);
            StringAssert.Contains("PN · ASALTO INMEDIATO · SECTOR RECUPERADO · R ", p.History[0]);
            StringAssert.Contains("1 SECTOR RECUPERADO", p.TotalsText);
            StringAssert.Contains("RECUPERADO UNA VEZ", model.SectorStatus.StatusText);
            StringAssert.EndsWith(" · EN CONSOLIDACIÓN", model.Sectors.First(r => r.Id == Pn).StatusLine);
            Assert.AreEqual(RecoveryMode.Consolidating, p.Mode);
        }

        // ---------------------------------------------------------------- Persistencia

        [Test]
        public void SaveAndLoadMidOperationKeepTheForceAndEvolveIdentically()
        {
            Link();
            Threat(3);
            Stock();
            Overwhelm(Pn);
            Until(() => _garrison.Squads.All(q => q.Sector != Sector(Pn) || q.Status != SquadStatus.Withdrawing), 120, "Guarnición replegada en Base Central.");
            RecaptureOperation op = Order(Hasty, Rifle, Rifle, Mg).Operation;
            Assert.IsNotNull(op);
            Until(() => op.Phase == RecapturePhase.March, 61, "En marcha.");
            Minutes(5);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                load.Game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, 3) });
                RecoveryState twin = load.Game.Context.Services.Get<RecoveryState>();
                RecaptureOperation top = twin.Operations.Single();
                Assert.AreEqual(op.Phase, top.Phase);
                Assert.AreEqual(op.Remaining, top.Remaining, 1e-9);
                CollectionAssert.AreEqual(op.Squads.Select(q => q.Id).ToArray(), top.Squads.Select(q => q.Id).ToArray());
                Assert.IsTrue(top.Squads.All(q => q.InOperation && q.Status == SquadStatus.Moving));
                Assert.AreEqual(Inf(Pn).Infected, twin.Of(load.Game.Context.Services.Get<PerimeterState>().Find(Pn)).Infected, 1e-9);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(600);
                load.Game.Step(600L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                Assert.AreEqual(_recovery.TotalRecaptured + _recovery.TotalRepulsed, 1, "La operación resolvió.");
                Assert.AreEqual(_recovery.TotalRecaptured, twin.TotalRecaptured);
                Assert.AreEqual(_recovery.History.Last().Killed, twin.History.Last().Killed);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }
    }
}
