using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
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
using Retaguardia.Core.Systems;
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

        /// <summary>
        /// 0.0.96: la infiltración que la fuerza de recaptura contiene mientras consolida el interior lo dice en su parte
        /// palabra por palabra como su concatenación: PN recuperado por un asalto inmediato y la amenaza multiplicada por 12
        /// durante la consolidación.
        /// </summary>
        [Test]
        public void AnInfiltrationWhileTheForceConsolidatesSaysItIsContainedWordForWord()
        {
            FallFrozen(Pn);
            FrontSector pn = Sector(Pn);
            RecaptureOperation op = Order(Hasty, Rifle, Rifle, Rifle, Mg).Operation;
            Until(() => !pn.Fallen, 61 + (int)GarrisonState.TransitMinutes(pn) + (int)(op.Plan.AssaultHours * 60) + 4, "El asalto resuelve.");
            SectorIntegrity s = Of(Pn);
            Assert.IsTrue(s.Shielding(_perimeter.Minute));
            var sink = new ListLogSink();
            _game.Log.AddSink(sink);
            Threat(12);
            var said = new List<string>();
            for (int i = 0; i < (int)(op.Plan.ConsolidateHours * 60) && said.Count < 6; i++)
            {
                int before = sink.Entries.Count;
                Minutes(1);
                foreach (var e in sink.Entries.Skip(before))
                {
                    if (e.Origin != PerimeterState.Callsign || !e.Message.StartsWith("PN: INFILTRACIÓN POR ", StringComparison.Ordinal)) continue;
                    Assert.IsTrue(s.Shielding(_perimeter.Minute), e.Message);
                    said.Add(e.Precedence + " · " + e.Message);
                }
            }

            CollectionAssert.AreEqual(new[]
            {
                "Priority · PN: INFILTRACIÓN POR RIBERA ESTE, ACCESO SIN GUARNECER. GRUPO DE 9 CAMINANTES ABATIDO EN EL INTERIOR DEL SECTOR. DAÑOS: "
                    + "BÚNKER DEL ESTRIBO NORTE 28 %, TRINCHERA DE LA RIBERA OESTE 19 %. BAJAS: SDO. NAVARRO GALLEGO, M. (FUSILERO DE FUS-3/PN) HERIDO GRAVE, "
                    + "EVACUADO A RETAGUARDIA. CONTROL DEL INTERIOR 61 % (−9 %, CONTENIDA EN PARTE POR LA FUERZA DE RECAPTURA).",
            }, said);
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

        // ---------------------------------------------------------------- Textos compuestos (0.0.96)

        private void Bind(GameManager game)
        {
            _game = game;
            _perimeter = _game.Context.Services.Get<PerimeterState>();
            _integrity = _game.Context.Services.Get<SectorIntegrityState>();
            _recovery = _game.Context.Services.Get<RecoveryState>();
            _garrison = _game.Context.Services.Get<GarrisonState>();
            _outposts = _game.Context.Services.Get<OutpostState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
        }

        /// <summary>
        /// Un catálogo con lo que el de la partida no trae: el plan inmediato pide una autorización, no cuesta material, admite
        /// una sola escuadra, no consolida ni deja ruinas en servicio y bate medio infectado por punto (su guía pide potencias
        /// de tres cifras); el deliberado consolida sin contener infiltraciones; la
        /// ametralladora pesada pide autorización; el contracarro, menos potente que los fusileros, va el primero del catálogo
        /// (la propuesta los ordena por potencia); y el puente tiene ocho plazas.
        /// </summary>
        private static GameCatalog Retouched()
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Recovery));
            foreach (JsonValue v in doc.GetArray("entries").Items)
            {
                JsonObject o = v.AsObject();
                if (o.GetString("id", string.Empty) == Hasty)
                {
                    o.Set("unlock", "unl.lines.workshop").Set("cost", new JsonArray()).Set("minSquads", 1).Set("consolidateHours", 0).Set("consolidatePerHour", 0)
                        .Set("shield", 0).Set("restore", 0).Set("power", 0.5);
                }
                else if (o.GetString("id", string.Empty) == Deliberate)
                {
                    o.Set("shield", 0);
                }
            }

            src.Set(CatalogDocuments.Recovery, JsonWriter.Write(doc));
            doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Squads));
            foreach (JsonValue v in doc.GetArray("entries").Items)
            {
                JsonObject o = v.AsObject();
                if (o.GetString("id", string.Empty) == "sqd.hmg") o.Set("unlock", "unl.lines.workshop");
                if (o.GetString("id", string.Empty) == "sqd.at") o.Set("order", 5);
            }

            src.Set(CatalogDocuments.Squads, JsonWriter.Write(doc));
            doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Perimeter));
            foreach (JsonValue v in doc.GetArray("entries").Items)
            {
                if (v.AsObject().GetString("sector", string.Empty) == Pn) v.AsObject().Set("garrisonSlots", 8);
            }

            src.Set(CatalogDocuments.Perimeter, JsonWriter.Write(doc));
            return GameCatalog.Load(src);
        }

        [Test]
        public void TheRecoveryPanelComposesWhatItShowedAndKeepsTheStringsThatSayTheSame()
        {
            var seen = new HashSet<string>();
            var check = new RecoveryPanelCheck(seen);
            RecoveryPanel p = check.Panel;
            void Look(string where) => check.Check(_game, Sector(Pn), where);

            Look("sin enlace");
            Link();
            Look("en pie");
            FallFrozen(Pn);
            Look("caído con la fuerza propuesta");
            Minutes(3);
            Look("tres minutos después");
            foreach (RecoveryForceRow r in p.Force.ToArray()) for (int k = r.Count; k > 0; k--) p.Remove(r.Id);
            Look("sin fuerza");
            p.Add(Rifle);
            Look("una escuadra");
            p.Add(Rifle);
            p.SelectPlan(Deliberate);
            Look("plan deliberado con dos");
            p.SelectPlan(Hasty);
            Look("plan inmediato con las mismas dos");
            p.Add(Mg);
            Look("tres escuadras");
            for (int i = 0; i < 6; i++) p.Add(Rifle);
            Look("demasiadas escuadras");
            p.Suggest();
            Look("la propuesta otra vez");
            SetAmount("res.fuel", 0);
            Look("sin combustible");
            Stock();
            FieldInfo running = typeof(GameManager).GetField("_state", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(running);
            running.SetValue(_game, GameState.Faulted);
            Look("simulación detenida");
            running.SetValue(_game, GameState.Running);
            Look("en marcha otra vez");

            // Una recaptura entera: alistamiento, marcha, asalto y consolidación, con puntos contenidos.
            RecaptureOperation op = Order(Hasty, Rifle, Rifle, Rifle, Mg).Operation;
            Assert.IsNotNull(op);
            Look("alistamiento");
            Minutes(30);
            Look("alistamiento a medias");
            PropertyInfo remaining = typeof(RecaptureOperation).GetProperty("Remaining");
            Assert.IsNotNull(remaining);
            double whole = op.Remaining;
            remaining.SetValue(op, whole - 0.5);
            Look("alistamiento a mitad de minuto");
            remaining.SetValue(op, whole);
            Until(() => op.Phase == RecapturePhase.March, 61, "En marcha.");
            Look("marcha");
            Until(() => op.Phase == RecapturePhase.Assault, (int)GarrisonState.TransitMinutes(Sector(Pn)) + 1, "Asalto.");
            Look("asalto");
            Minutes(10);
            Look("asalto +10 MIN");
            Until(() => !Sector(Pn).Fallen, (int)(op.Plan.AssaultHours * 60) + 2, "Recuperado.");
            Look("consolidación");
            _integrity.Breach(Sector(Pn), 4);
            Look("consolidación con puntos contenidos");
            Minutes(60);
            Look("consolidación +1 H");
            Until(() => !Inf(Pn).Consolidating(_perimeter.Minute), (int)(op.Plan.ConsolidateHours * 60) + 2, "Consolidado.");
            Look("consolidado");

            // Otra caída: la infestación en su tope, un asalto rechazado y una operación suspendida.
            Overwhelm(Pn);
            Until(() => _garrison.Squads.All(q => q.Sector != Sector(Pn) || q.Status != SquadStatus.Withdrawing), 120, "Guarnición replegada en Base Central.");
            Look("caído otra vez");
            Threat(1);
            Minutes(1);
            Assert.Greater(Inf(Pn).Rate, 0);
            Look("caído otra vez, con la amenaza de siempre");
            Threat(1000);
            Until(() => Inf(Pn).Infected >= Inf(Pn).Cap - 1e-9, 60, "Infestación en su tope.");
            Threat(0);
            Look("en su tope");
            Stock();
            op = Order(Hasty, Rifle, Rifle).Operation;
            Assert.IsNotNull(op);
            Until(() => _recovery.OperationIn(Sector(Pn)) == null, 60 + (int)GarrisonState.TransitMinutes(Sector(Pn)) + (int)(op.Plan.AssaultHours * 60) + 3, "El asalto resuelve.");
            Assert.AreEqual(1, _recovery.TotalRepulsed);
            Look("rechazado");
            Until(() => _garrison.Squads.All(q => q.Status != SquadStatus.Withdrawing), 120, "La fuerza rechazada vuelve.");
            Stock();
            OrderRecaptureCommand again = Order(Hasty, Mg, Mg);
            Assert.IsNotNull(again.Operation, again.Result + " · reserva " + _garrison.ReserveCount);
            Minutes(5);
            Assert.AreEqual(RecoveryResult.Done, Run(new CancelRecaptureCommand(Pn)).Result);
            Look("suspendida");

            // Una partida guardada con cada total en singular, más de seis asientos y dos asaltos rechazados.
            JsonObject saved = _recovery.CaptureState();
            saved.Set("ordered", 1).Set("won", 1).Set("repulsed", 1).Set("cancelled", 1);
            JsonArray history = saved.GetArray("history", true);
            int entries = history.Count;
            for (int i = 0; history.Count < 8; i++) history.Add(history[i % entries]);
            foreach (JsonValue v in saved.GetArray("sectors", true).Items)
            {
                if (v.AsObject().GetString("sector", string.Empty) == Pn) v.AsObject().Set("repulses", 2);
            }

            _recovery.RestoreState(saved, null);
            Look("totales en singular y ocho asientos");
            saved.Set("history", new JsonArray().Add(history[0]).Add(history[1]));
            _recovery.RestoreState(saved, null);
            Look("dos asientos");
            Assert.AreEqual(2, p.History.Count);

            string[] required =
            {
                "oculto", "en pie", "planificación", "operación", "consolidación", "en su tope", "creciendo", "sin rechazos", "un rechazo", "varios rechazos",
                "con contención", "puntos contenidos", "sin puntos contenidos", "se puede añadir", "sin más plazas", "sin fuerza", "una escuadra", "varias escuadras",
                "con material", "la fuerza toma", "sin hombres", "consolida conteniendo", "ruinas en servicio", "detenida", "exige más escuadras", "demasiadas",
                "material insuficiente", "se puede ordenar", "propuesta", "alistamiento", "marcha", "asalto", "varias escuadras en operación", "recuperado", "rechazado",
                "suspendida", "más de seis asientos", "una operación", "varias operaciones", "un sector", "varios sectores", "un rechazo en total", "varios rechazos en total",
                "una suspendida", "varias suspendidas",
            };
            foreach (string r in required) Assert.IsTrue(seen.Contains(r), "Sin pasar por «" + r + "»: " + string.Join(", ", seen.OrderBy(x => x)));
            string counts = " (" + check.Checks + " comprobaciones, " + check.Kept + " conservadas, " + check.Changed + " cambiadas, " + check.Held + " iguales)";
            Assert.Greater(check.Checks, 25, counts);
            Assert.Greater(check.Kept, 300, "Lo que dice lo mismo conserva su cadena" + counts);
            Assert.Greater(check.Held, 600, counts);
        }

        [Test]
        public void TheRecoveryPanelSaysWhatItSaidWithPlansAndSquadsTheCatalogDoesNotHave()
        {
            _game.Dispose();
            Bind(GameComposition.CreateGame(TestGames.Config(), null, Retouched()));
            _game.Start();
            var seen = new HashSet<string>();
            var check = new RecoveryPanelCheck(seen);
            RecoveryPanel p = check.Panel;
            void Look(string where) => check.Check(_game, Sector(Pn), where);

            FallFrozen(Pn);
            Look("plan sin autorizar");
            foreach (RecoveryForceRow r in p.Force.ToArray()) for (int k = r.Count; k > 0; k--) p.Remove(r.Id);
            Look("sin fuerza ni material");
            p.SelectPlan(Deliberate);
            for (int i = 0; i < 6; i++) p.Add(Rifle);
            Look("el plan admite seis");
            foreach (RecoveryForceRow r in p.Force.ToArray()) for (int k = r.Count; k > 0; k--) p.Remove(r.Id);
            for (int i = 0; i < 4; i++) p.Add(Rifle);
            p.Add(Mg);
            Assert.Less(_garrison.ReserveCount, 44);
            Look("una fusilera más no cabe en la reserva");
            p.Add(Rifle);
            Look("reserva insuficiente");
            _game.Context.Services.Get<UnlockState>().GrantSilently("unl.lines.workshop");
            p.SelectPlan(Hasty);
            Look("plan autorizado");

            // Una sola escuadra, sin consolidación; y luego el deliberado, que consolida sin contener.
            RecaptureOperation op = Order(Hasty, Rifle).Operation;
            Assert.IsNotNull(op);
            Look("una escuadra en operación");
            Until(() => _recovery.OperationIn(Sector(Pn)) == null, 60 + (int)GarrisonState.TransitMinutes(Sector(Pn)) + (int)(op.Plan.AssaultHours * 60) + 3, "El asalto resuelve.");
            Look("resuelta con una escuadra");
            if (!Sector(Pn).Fallen) Overwhelm(Pn);
            Until(() => _garrison.Squads.All(q => q.Status != SquadStatus.Withdrawing), 180, "Nadie en repliegue.");
            Stock();
            OrderRecaptureCommand deliberate = Order(Deliberate, Rifle, Rifle, Mg);
            op = deliberate.Operation;
            Assert.IsNotNull(op, deliberate.Result + " · reserva " + _garrison.ReserveCount);
            Until(() => !Sector(Pn).Fallen, 60 * 6 + (int)GarrisonState.TransitMinutes(Sector(Pn)) + (int)(op.Plan.AssaultHours * 60) + 3, "Recuperado.");
            Look("consolida sin contener");
            Assert.IsTrue(Inf(Pn).Consolidating(_perimeter.Minute));
            Assert.AreNotEqual(string.Empty, p.ConsolidationText);
            Overwhelm(Pn);
            Look("caído en plena consolidación");

            foreach (string r in new[] { "plan bloqueado", "plan sin autorizar", "sin material", "sin hombres", "el plan admite", "reserva insuficiente en la fila",
                "reserva insuficiente", "sin consolidación", "sin ruinas", "consolida sin contener", "sin contención", "una escuadra en operación", "escuadra bloqueada" })
                Assert.IsTrue(seen.Contains(r), "Sin pasar por «" + r + "»: " + string.Join(", ", seen.OrderBy(x => x)));
        }

        [Test]
        public void TheRecoveryPanelRecomposesWithoutAllocatingWhenWhatItSaysHoldsStill()
        {
            var check = new RecoveryPanelCheck(new HashSet<string>());
            RecoveryPanel p = check.Panel;
            void Hold(string where)
            {
                check.Refresh(_game, Sector(Pn));
                Dictionary<string, string> before = PanelTexts.Of(p);
                long bytes = 0;
                for (int i = 0; i < 200; i++)
                {
                    long start = GC.GetAllocatedBytesForCurrentThread();
                    check.Refresh(_game, Sector(Pn));
                    bytes += GC.GetAllocatedBytesForCurrentThread() - start;
                }

                Dictionary<string, string> now = PanelTexts.Of(p);
                Assert.AreEqual(before.Count, now.Count, where);
                foreach (KeyValuePair<string, string> kv in before) Assert.AreSame(kv.Value, now[kv.Key], where + " " + kv.Key);
                Assert.Less(bytes, 64, where + ": sin reservas al recomponer lo que dice lo mismo: " + bytes + " B en 200 recomposiciones.");
            }

            Link();
            Hold("en pie");
            FallFrozen(Pn);
            Hold("caído, con la fuerza propuesta");
            RecaptureOperation op = Order(Hasty, Rifle, Rifle, Rifle, Mg).Operation;
            Assert.IsNotNull(op);
            Minutes(1);
            Hold("alistamiento");
            Until(() => op.Phase == RecapturePhase.Assault, 61 + (int)GarrisonState.TransitMinutes(Sector(Pn)), "Asalto.");
            Hold("asalto");
            Until(() => !Sector(Pn).Fallen, (int)(op.Plan.AssaultHours * 60) + 2, "Recuperado.");
            Hold("consolidación, con un asiento");
        }

        [Test]
        public void TheComposedRatioSaysWhatTheStringSaid()
        {
            var t = new Core.Text.TextComposer(4);
            foreach (double v in new[] { -2.5, -0.04, 0, 0.04, 0.05, 0.15, 0.25, 0.35, 1, 1.05, 2.849999, 9.95, 123.45, 1e6, double.PositiveInfinity, double.NaN })
            {
                string what = v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                Assert.AreEqual(RecoveryState.Ratio(v), RecoveryState.AddRatio(t.Begin(), v).ToString(), what);
                Assert.AreEqual("R " + RecoveryState.Ratio(v), RecoveryState.AddRatio(t.Begin().Add("R "), v).ToString(), what + " detrás de otro texto");
            }

            Assert.Throws<ArgumentNullException>(() => RecoveryState.AddRatio(null, 1));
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

    /// <summary>
    /// El panel de recaptura frente a uno recién creado con las mismas elecciones y a la concatenación de siempre (0.0.96): cada
    /// texto dice lo mismo, lo que no cambia es la misma cadena y la fuerza propuesta es la de siempre.
    /// </summary>
    internal sealed class RecoveryPanelCheck
    {
        private static readonly MethodInfo RefreshMethod = typeof(RecoveryPanel).GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic);
        private Dictionary<string, string> _last;
        public int Checks;
        public int Kept;
        public int Changed;
        public int Held;
        public readonly HashSet<string> Seen;
        public readonly RecoveryPanel Panel = new RecoveryPanel();
        public readonly Action<GameManager, FrontSector> Refresh;

        public RecoveryPanelCheck(HashSet<string> seen)
        {
            Seen = seen;
            Refresh = RefreshOf(Panel);
        }

        public static Action<GameManager, FrontSector> RefreshOf(RecoveryPanel panel)
        {
            Assert.IsNotNull(RefreshMethod);
            return (Action<GameManager, FrontSector>)Delegate.CreateDelegate(typeof(Action<GameManager, FrontSector>), panel, RefreshMethod);
        }

        private static T Get<T>(object o, string name)
        {
            FieldInfo f = o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(f, name);
            return (T)f.GetValue(o);
        }

        private static void Set(object o, string name, object value)
        {
            FieldInfo f = o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(f, name);
            f.SetValue(o, value);
        }

        public void Check(GameManager game, FrontSector front, string where)
        {
            RecoveryPanel p = Panel;
            Refresh(game, front);
            Dictionary<string, string> now = PanelTexts.Of(p);

            // Otro panel con las mismas elecciones, recién creado, y otro sin elecciones que propone su fuerza.
            var fresh = new RecoveryPanel();
            if (p.PlanId.Length > 0) fresh.SelectPlan(p.PlanId);
            Set(fresh, "_sectorId", Get<string>(p, "_sectorId"));
            Set(fresh, "_suggested", Get<bool>(p, "_suggested"));
            Dictionary<string, int> counts = Get<Dictionary<string, int>>(fresh, "_counts");
            foreach (KeyValuePair<string, int> kv in Get<Dictionary<string, int>>(p, "_counts")) counts[kv.Key] = kv.Value;
            RefreshOf(fresh)(game, front);
            PanelTexts.AreEqual(PanelTexts.Of(fresh), now, where + " (recién creado) ");
            var proposed = new RecoveryPanel();
            if (p.PlanId.Length > 0) proposed.SelectPlan(p.PlanId);
            RefreshOf(proposed)(game, front);
            AsBefore(game, front, proposed, where);
            PanelTexts.Kept(_last, now, where + " ", ref Kept, ref Changed);
            _last = now;
            Checks++;

            // Otro refresco sin que pase nada devuelve las mismas cadenas.
            Refresh(game, front);
            foreach (KeyValuePair<string, string> kv in PanelTexts.Of(p))
            {
                Assert.AreSame(now[kv.Key], kv.Value, where + " (otra vez) " + kv.Key);
                Held++;
            }
        }

        // ---------------------------------------------------------------- Los textos de antes (0.0.47–0.0.90), tal cual

        private static string Ago(long minutes)
        {
            minutes = Math.Max(0, minutes);
            if (minutes < 60) return minutes + " MIN";
            long h = minutes / 60, m = minutes % 60;
            if (h >= 48) return (h / 24) + " DÍAS " + (h % 24) + " H";
            return m == 0 ? h + " H" : h + " H " + m + " MIN";
        }

        private static string Rate(double v) => v.ToString(v >= 100 ? "0" : "0.#", System.Globalization.CultureInfo.InvariantCulture);

        private void AsBefore(GameManager game, FrontSector front, RecoveryPanel proposed, string where)
        {
            RecoveryPanel p = Panel;
            RecoveryState state;
            SectorInfestation inf;
            if (game == null || front == null || !game.Context.Services.TryGet(out state) || !state.Configured || !state.Integrity.Active || (inf = state.Of(front)) == null)
            {
                Assert.IsFalse(p.Visible, where);
                Assert.AreEqual(0, p.History.Count, where);
                Assert.AreEqual(string.Empty, p.RecoveryText + p.TotalsText + p.InfestationText + p.ForceText + p.OperationText + p.ConsolidationText, where);
                Seen.Add("oculto");
                return;
            }

            long minute = state.Perimeter.Minute;
            RecaptureOperation op = state.OperationIn(front);
            SectorIntegrity s = state.Integrity.Of(front);
            bool consolidating = !front.Fallen && inf.Consolidating(minute);
            bool visible = front.Fallen || op != null || consolidating;
            var history = new List<string>();
            for (int i = state.History.Count - 1; i >= 0 && history.Count < 6; i--)
            {
                RecaptureRecord r = state.History[i];
                var sb = new StringBuilder("HACE ").Append(Ago(minute - r.Resolved)).Append(" · ").Append(r.Sector).Append(" · ").Append(r.Plan).Append(" · ")
                    .Append(RecoveryState.OutcomeText(r.Outcome));
                if (r.Outcome != RecaptureOutcome.Cancelled)
                {
                    sb.Append(" · R ").Append(RecoveryState.Ratio(r.Ratio)).Append(" (").Append(SectorIntegrityState.Percent(r.Chance)).Append(") · ").Append(r.Squads).Append(" ESCUADRAS, ")
                        .Append(r.Men).Append(" HOMBRES · BAJAS ").Append(r.Killed).Append(" MUERTOS, ").Append(r.Evacuated + r.Wounded).Append(" HERIDOS · ")
                        .Append(RecoveryState.Count(r.Cleared)).Append(" INFECTADOS BATIDOS");
                    if (r.Outcome == RecaptureOutcome.Repulsed) sb.Append(", QUEDAN ").Append(RecoveryState.Count(r.Left));
                }

                history.Add(sb.ToString());
                Seen.Add(r.Outcome == RecaptureOutcome.Recaptured ? "recuperado" : r.Outcome == RecaptureOutcome.Repulsed ? "rechazado" : "suspendida");
            }

            if (state.History.Count > 6) Seen.Add("más de seis asientos");
            string totals = "DESDE EL ENLACE: " + state.TotalOrdered + (state.TotalOrdered == 1 ? " OPERACIÓN DE RECAPTURA · " : " OPERACIONES DE RECAPTURA · ") + state.TotalRecaptured
                + (state.TotalRecaptured == 1 ? " SECTOR RECUPERADO · " : " SECTORES RECUPERADOS · ") + state.TotalRepulsed + (state.TotalRepulsed == 1 ? " ASALTO RECHAZADO · " : " ASALTOS RECHAZADOS · ")
                + state.TotalCancelled + (state.TotalCancelled == 1 ? " SUSPENDIDA · " : " SUSPENDIDAS · ") + "BAJAS " + state.TotalKilled + " MUERTOS, " + (state.TotalEvacuated + state.TotalWounded)
                + " HERIDOS · " + RecoveryState.Count(state.TotalCleared) + " INFECTADOS BATIDOS";
            CollectionAssert.AreEqual(history, p.History.ToList(), where + " · asientos");
            Assert.AreEqual(totals, p.TotalsText, where + " · totales");
            Seen.Add(state.TotalOrdered == 1 ? "una operación" : "varias operaciones");
            Seen.Add(state.TotalRecaptured == 1 ? "un sector" : "varios sectores");
            Seen.Add(state.TotalRepulsed == 1 ? "un rechazo en total" : "varios rechazos en total");
            Seen.Add(state.TotalCancelled == 1 ? "una suspendida" : "varias suspendidas");
            Assert.AreEqual(s != null ? s.RecoveryText : string.Empty, p.RecoveryText, where + " · balance");
            Assert.AreEqual(visible, p.Visible, where + " · visible");
            if (!visible)
            {
                Assert.AreEqual(string.Empty, p.InfestationText + p.ConsolidationText + p.OperationText + p.OperationForce + p.ForceText + p.OddsText + p.CostText + p.OrderBlock, where);
                Assert.AreEqual(0, p.Plans.Count + p.Force.Count, where);
                Seen.Add("en pie");
                return;
            }

            Assert.AreEqual(front.Fallen, p.Alert, where + " · alerta");
            RecoveryMode mode = op != null ? RecoveryMode.Operation : front.Fallen ? RecoveryMode.Planning : RecoveryMode.Consolidating;
            Assert.AreEqual(mode, p.Mode, where + " · fase");
            Seen.Add(mode == RecoveryMode.Planning ? "planificación" : mode == RecoveryMode.Operation ? "operación" : "consolidación");
            string infestation = inf.Active
                ? RecoveryState.Count(inf.Infected) + " INFECTADOS EN EL INTERIOR · " + (inf.Infected >= inf.Cap - 1e-9 ? "EN SU TOPE" : "+" + Rate(inf.Rate) + " POR HORA · TOPE " + RecoveryState.Count(inf.Cap))
                  + " · OCUPADO DESDE HACE " + Ago(minute - Math.Max(0, inf.Since)) + (inf.Repulses > 0 ? " · " + inf.Repulses + (inf.Repulses == 1 ? " ASALTO RECHAZADO" : " ASALTOS RECHAZADOS") : string.Empty)
                : string.Empty;
            Assert.AreEqual(infestation, p.InfestationText, where + " · infestación");
            if (inf.Active)
            {
                Seen.Add(inf.Infected >= inf.Cap - 1e-9 ? "en su tope" : "creciendo");
                Seen.Add(inf.Repulses == 0 ? "sin rechazos" : inf.Repulses == 1 ? "un rechazo" : "varios rechazos");
            }

            Assert.AreEqual(inf.Active && inf.Cap > 0 ? Math.Min(1, inf.Infected / inf.Cap) : 0, p.Infestation, 1e-12, where);
            string consolidation = consolidating
                ? "CONSOLIDACIÓN DEL INTERIOR: +" + Rate(inf.ConsolidateRate) + " PUNTOS DE CONTROL/H · QUEDAN " + Ago(inf.ConsolidateUntil - minute) + " · GANADOS "
                  + RecoveryState.Count(inf.Consolidated) + " · CONTROL " + (s != null ? SectorIntegrityState.Points(s.Control) : "-")
                  + (s != null && s.Shielding(minute) ? " · INFILTRACIONES −" + SectorIntegrityState.Percent(s.Shield) + " DE CONTROL" + (s.Shielded > 0 ? " (" + RecoveryState.Count(s.Shielded) + " PUNTOS CONTENIDOS)" : string.Empty) : string.Empty)
                : string.Empty;
            Assert.AreEqual(consolidation, p.ConsolidationText, where + " · consolidación");
            if (consolidating && s != null)
            {
                Seen.Add(s.Shielding(minute) ? "con contención" : "sin contención");
                if (s.Shielding(minute)) Seen.Add(s.Shielded > 0 ? "puntos contenidos" : "sin puntos contenidos");
            }

            if (op != null) OperationBefore(op, where);
            else Assert.AreEqual(string.Empty, p.OperationText + p.OperationForce + p.CancelBlock, where + " · sin operación");
            if (mode == RecoveryMode.Planning) PlanningBefore(game, state, front, inf, proposed, where);
            else Assert.AreEqual(0, p.Plans.Count + p.Force.Count, where + " · sin planes");
        }

        private void PlanningBefore(GameManager game, RecoveryState state, FrontSector front, SectorInfestation inf, RecoveryPanel proposed, string where)
        {
            RecoveryPanel p = Panel;
            IUnlockQuery unlocks;
            bool hasUnlocks = game.Context.Services.TryGet(out unlocks);
            RecoveryPlanDefinition plan;
            Assert.IsTrue(state.Catalog.RecoveryPlans.TryGet(p.PlanId, out plan), where);
            Assert.AreEqual(state.Catalog.RecoveryPlans.Count, p.Plans.Count, where + " · planes");
            for (int i = 0; i < p.Plans.Count; i++)
            {
                RecoveryPlanDefinition d = state.Catalog.RecoveryPlans[i];
                RecoveryPlanRow row = p.Plans[i];
                Assert.AreEqual(d.Id, row.Id, where);
                Assert.AreEqual(d.Name, row.Name, where);
                Assert.AreEqual(d.Description, row.Description, where);
                Assert.AreEqual(d == plan, row.Selected, where);
                bool locked = d.Unlock.Length > 0 && (!hasUnlocks || !unlocks.IsUnlocked(d.Unlock));
                Assert.AreEqual(locked, row.Locked, where);
                if (locked) Seen.Add("plan bloqueado");
                string text = "ALISTAMIENTO " + Ago((long)Math.Round(d.PrepHours * 60)) + " · ASALTO " + Ago((long)Math.Round(d.AssaultHours * 60)) + " · "
                    + Rate(d.Power) + " INFECTADOS POR PUNTO · FORTUNA ±" + SectorIntegrityState.Percent(d.Spread) + " · " + d.MinSquads + "–" + d.MaxSquads + " ESCUADRAS · VUELVE CON EL "
                    + SectorIntegrityState.Percent(d.Control / 100) + " DE CONTROL";
                Assert.AreEqual(text, row.Text, where + " · plan " + d.Id);
            }

            GarrisonState garrison = state.Garrison;
            int slots = Math.Max(0, front.Definition.GarrisonSlots - front.Squads.Count);
            int limit = Math.Min(plan.MaxSquads, slots);
            double veteran = garrison.ReserveFactor;
            double lead = RecoveryState.LeadMinutes(plan, front);
            double expected = state.Projected(inf, lead);
            var types = new List<SquadDefinition>();
            foreach (SquadDefinition d in state.Catalog.Squads)
            {
                if (d.Indirect) continue;
                if (d.Unlock.Length > 0 && (!hasUnlocks || !unlocks.IsUnlocked(d.Unlock)))
                {
                    Seen.Add("escuadra bloqueada");
                    continue;
                }

                types.Add(d);
            }

            // La fuerza propuesta de siempre, frente a la de un panel sin elecciones.
            Dictionary<string, int> want = ProposeBefore(types, plan, expected, veteran, limit, garrison.ReserveCount);
            Dictionary<string, int> got = Get<Dictionary<string, int>>(proposed, "_counts");
            foreach (SquadDefinition d in types)
            {
                int a, b;
                want.TryGetValue(d.Id, out a);
                got.TryGetValue(d.Id, out b);
                Assert.AreEqual(a, b, where + " · propuesta de " + d.Id);
            }

            Seen.Add("propuesta");
            Dictionary<string, int> counts = Get<Dictionary<string, int>>(p, "_counts");
            int squads = 0, men = 0;
            double power = 0;
            for (int i = 0; i < types.Count; i++)
            {
                int n;
                counts.TryGetValue(types[i].Id, out n);
                squads += n;
                men += n * types[i].Men;
                power += n * RecoveryState.PowerOf(types[i], veteran);
            }

            Assert.AreEqual(types.Count, p.Force.Count, where + " · escuadras tipo");
            for (int i = 0; i < types.Count; i++)
            {
                SquadDefinition d = types[i];
                RecoveryForceRow row = p.Force[i];
                int n;
                counts.TryGetValue(d.Id, out n);
                Assert.AreEqual(d.Id, row.Id, where);
                Assert.AreEqual(n, row.Count, where);
                Assert.AreEqual(d.Name + " · " + d.Men + " HOMBRES · POTENCIA " + Rate(RecoveryState.PowerOf(d, veteran)), row.Title, where + " · " + d.Id);
                Assert.AreEqual(n > 0, row.CanRemove, where);
                string block = squads >= limit
                    ? (limit < plan.MaxSquads ? "SIN MÁS PLAZAS EN EL SECTOR (" + front.Definition.GarrisonSlots + ")" : "EL PLAN ADMITE " + plan.MaxSquads + " ESCUADRAS")
                    : men + d.Men > garrison.ReserveCount ? "RESERVA INSUFICIENTE (" + garrison.ReserveCount + " HOMBRES)" : string.Empty;
                Assert.AreEqual(block, row.AddBlock, where + " · " + d.Id);
                Assert.AreEqual(block.Length == 0, row.CanAdd, where);
                Seen.Add(squads >= limit ? (limit < plan.MaxSquads ? "sin más plazas" : "el plan admite") : men + d.Men > garrison.ReserveCount ? "reserva insuficiente en la fila" : "se puede añadir");
            }

            var ids = new List<SquadDefinition>();
            for (int i = 0; i < types.Count; i++)
            {
                int n;
                counts.TryGetValue(types[i].Id, out n);
                for (int k = 0; k < n; k++) ids.Add(types[i]);
            }

            double ratio = RecoveryState.RatioOf(power, plan, expected);
            double chance = squads > 0 ? RecoveryState.ChanceOf(ratio, plan) : 0;
            Assert.AreEqual(chance, p.Chance, where + " · probabilidad");
            Assert.AreEqual("FUERZA: " + squads + (squads == 1 ? " ESCUADRA, " : " ESCUADRAS, ") + men + " HOMBRES · POTENCIA " + Rate(power) + " · INFESTACIÓN PREVISTA AL ASALTO "
                + RecoveryState.Count(expected) + " (EN " + Ago((long)Math.Round(lead)) + ")", p.ForceText, where + " · fuerza");
            Seen.Add(squads == 0 ? "sin fuerza" : squads == 1 ? "una escuadra" : "varias escuadras");
            Assert.AreEqual(squads > 0
                ? "RELACIÓN DE FUERZAS " + RecoveryState.Ratio(ratio) + " · PROBABILIDAD DE ÉXITO " + SectorIntegrityState.Percent(chance)
                : "SIN FUERZA: AÑADA ESCUADRAS", p.OddsText, where + " · relación");
            Assert.AreEqual("PARA EL 50 %: POTENCIA " + Rate(RecoveryState.PowerFor(0.5, plan, expected)) + " · PARA EL 90 %: " + Rate(RecoveryState.PowerFor(0.9, plan, expected))
                + " · ÉXITO SEGURO DESDE " + Rate(RecoveryState.PowerFor(1, plan, expected)), p.GuideText, where + " · guía");
            ItemBundle cost = RecoveryResults.CostOf(plan, ids);
            EconomyState economy;
            bool material = game.Context.Services.TryGet(out economy) && economy.Base.CanAfford(cost);
            Assert.AreEqual("MATERIAL: " + (cost.IsEmpty ? "NINGUNO" : cost.Describe(state.Catalog.Items)) + " · RESERVA " + garrison.ReserveCount + " HOMBRES"
                + (men > 0 ? " (LA FUERZA TOMA " + men + ")" : string.Empty), p.CostText, where + " · material");
            Seen.Add(cost.IsEmpty ? "sin material" : "con material");
            Seen.Add(men > 0 ? "la fuerza toma" : "sin hombres");
            SectorStatusDefinition red = state.Integrity.Definition(SectorStatus.Red);
            Assert.AreEqual("SI TIENE ÉXITO: EL SECTOR VUELVE EN " + (red != null ? red.Name : "ROJO") + " CON EL " + SectorIntegrityState.Percent(plan.Control / 100) + " DE CONTROL, LA FUERZA QUEDA DE GUARNICIÓN, "
                + (plan.ConsolidateHours > 0 ? "CONSOLIDA " + Ago((long)Math.Round(plan.ConsolidateHours * 60)) + " A +" + Rate(plan.ConsolidatePerHour) + "/H"
                   + (plan.Shield > 0 ? " CONTENIENDO EL " + SectorIntegrityState.Percent(plan.Shield) + " DE CADA INFILTRACIÓN" : string.Empty) + ", " : string.Empty)
                + (plan.Restore > 0 ? "LAS RUINAS QUEDAN EN SERVICIO AL " + SectorIntegrityState.Percent(plan.Restore) + ", " : string.Empty)
                + "LOS ZAPADORES REHACEN LAS POSICIONES Y EL PUESTO SE REABRE VACÍO. SI SE RECHAZA: LA FUERZA SE REPLIEGA CON MÁS BAJAS (" + SectorIntegrityState.Percent(plan.FailLoss)
                + " POR HOMBRE CON R 1) Y LA INFESTACIÓN BAJA HASTA UN " + SectorIntegrityState.Percent(plan.MaxRepulse), p.OutcomeText, where + " · desenlace");
            Seen.Add(plan.ConsolidateHours > 0 ? (plan.Shield > 0 ? "consolida conteniendo" : "consolida sin contener") : "sin consolidación");
            Seen.Add(plan.Restore > 0 ? "ruinas en servicio" : "sin ruinas");
            RecoveryPlanRow selected = null;
            for (int i = 0; i < p.Plans.Count; i++) if (p.Plans[i].Selected) selected = p.Plans[i];
            string order = game.State != GameState.Running ? "SIMULACIÓN DETENIDA"
                : selected != null && selected.Locked ? "PLAN SIN AUTORIZAR"
                : squads < plan.MinSquads ? "EL PLAN EXIGE AL MENOS " + plan.MinSquads + " ESCUADRAS"
                : squads > limit ? "DEMASIADAS ESCUADRAS PARA EL PLAN O EL SECTOR"
                : men > garrison.ReserveCount ? "RESERVA INSUFICIENTE EN BASE CENTRAL"
                : !material ? "MATERIAL INSUFICIENTE EN BASE CENTRAL"
                : string.Empty;
            Assert.AreEqual(order, p.OrderBlock, where + " · orden");
            Assert.AreEqual(order.Length == 0, p.CanOrder, where);
            Seen.Add(game.State != GameState.Running ? "detenida" : selected != null && selected.Locked ? "plan sin autorizar" : squads < plan.MinSquads ? "exige más escuadras"
                : squads > limit ? "demasiadas" : men > garrison.ReserveCount ? "reserva insuficiente" : !material ? "material insuficiente" : "se puede ordenar");
        }

        private static Dictionary<string, int> ProposeBefore(List<SquadDefinition> types, RecoveryPlanDefinition plan, double expected, double veteran, int limit, int reserve)
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            var order = new List<SquadDefinition>(types);
            order.Sort((a, b) =>
            {
                double pa = RecoveryState.PowerOf(a, 1), pb = RecoveryState.PowerOf(b, 1);
                return pa != pb ? pb.CompareTo(pa) : string.CompareOrdinal(a.Id, b.Id);
            });
            double target = RecoveryState.PowerFor(RecoveryPanel.SuggestedChance, plan, expected), power = 0;
            int squads = 0, men = 0;
            while (squads < limit && (power < target || squads < plan.MinSquads))
            {
                SquadDefinition pick = null;
                for (int i = 0; i < order.Count && pick == null; i++) if (men + order[i].Men <= reserve) pick = order[i];
                if (pick == null) break;
                int n;
                counts.TryGetValue(pick.Id, out n);
                counts[pick.Id] = n + 1;
                squads++;
                men += pick.Men;
                power += RecoveryState.PowerOf(pick, veteran);
            }

            return counts;
        }

        private void OperationBefore(RecaptureOperation op, string where)
        {
            RecoveryPanel p = Panel;
            double total = op.Plan.PrepHours * 60 + GarrisonState.TransitMinutes(op.Sector) + op.Plan.AssaultHours * 60;
            double done;
            switch (op.Phase)
            {
                case RecapturePhase.Staging:
                    done = op.Plan.PrepHours * 60 - op.Remaining;
                    break;
                case RecapturePhase.March:
                    done = op.Plan.PrepHours * 60 + GarrisonState.TransitMinutes(op.Sector) - op.Remaining;
                    break;
                default:
                    done = total - op.Remaining;
                    break;
            }

            Assert.AreEqual(total > 0 ? Math.Max(0, Math.Min(1, done / total)) : 0, p.Progress, 1e-12, where + " · avance");
            string next = op.Phase == RecapturePhase.Staging ? "MARCHA EN " : op.Phase == RecapturePhase.March ? "ASALTO EN " : "RESOLUCIÓN EN ";
            Assert.AreEqual(op.Plan.Name + " · " + RecoveryState.PhaseText(op.Phase) + " · " + next + Ago((long)Math.Ceiling(op.Remaining)), p.OperationText, where + " · operación");
            Seen.Add(op.Phase == RecapturePhase.Staging ? "alistamiento" : op.Phase == RecapturePhase.March ? "marcha" : "asalto");
            int men = 0;
            var sb = new StringBuilder();
            for (int k = 0; k < op.Squads.Count; k++)
            {
                if (k > 0) sb.Append(", ");
                sb.Append(op.Squads[k].Callsign);
                men += op.Squads[k].Present;
            }

            Seen.Add(op.Squads.Count == 1 ? "una escuadra en operación" : "varias escuadras en operación");
            bool assault = op.Phase == RecapturePhase.Assault;
            Assert.AreEqual(sb + " · " + men + " HOMBRES · POTENCIA " + Rate(op.Power) + " · " + (assault ? "CONTRA " + RecoveryState.Count(op.Engaged) + " INFECTADOS · " : string.Empty)
                + "RELACIÓN DE FUERZAS " + RecoveryState.Ratio(op.Ratio) + " · ÉXITO " + SectorIntegrityState.Percent(op.Chance) + (assault ? " AL INICIO DEL ASALTO" : " ESTIMADO AL ORDENAR"), p.OperationForce, where + " · fuerza en operación");
            Assert.AreEqual(!assault, p.CanCancel, where);
            Assert.AreEqual(assault ? "ASALTO EN CURSO: NO SE PUEDE SUSPENDER" : string.Empty, p.CancelBlock, where);
        }
    }
}
