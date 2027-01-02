using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Combat.Endurance;
using Retaguardia.Combat.Evacuation;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Operations;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Recon;
using Retaguardia.Combat.Threat;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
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
    /// <summary>0.0.55: Jefatura de Operaciones del frente: tensión, valoración, medidas delegadas, propuestas y parte diario.</summary>
    public sealed class FrontOperationsTests
    {
        private const string Pn = "sec.north_bridge";
        private const string Ce = "sec.east_containment";

        private GameManager _game;
        private PerimeterState _perimeter;
        private SectorIntegrityState _integrity;
        private GarrisonState _garrison;
        private OutpostState _outposts;
        private FrontOperationsState _ops;
        private GameCatalog _catalog;
        private int _tps;

        private void Create()
        {
            _game?.Dispose();
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            Bind();
        }

        private void Bind()
        {
            _perimeter = _game.Context.Services.Get<PerimeterState>();
            _integrity = _game.Context.Services.Get<SectorIntegrityState>();
            _garrison = _game.Context.Services.Get<GarrisonState>();
            _outposts = _game.Context.Services.Get<OutpostState>();
            _ops = _game.Context.Services.Get<FrontOperationsState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown()
        {
            _game?.Dispose();
            _game = null;
        }

        // ---------------------------------------------------------------- Utilidades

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
            for (int i = 0; i < entries.Count; i++) if (((JsonObject)entries[i]).GetString("id") == id) return (JsonObject)entries[i];
            throw new AssertionException("Sin entrada " + id);
        }

        private void Link()
        {
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            unlocks.GrantSilently(RouteNetworkState.Unlock);
            unlocks.GrantSilently(PerimeterState.Unlock);
            Until(() => _integrity.Active && _outposts.Initialized && _outposts.CombatSeeded && _ops.Active, 5, "Enlace, puestos dotados y Jefatura en servicio.");
            // Gasóleo en Base Central para los planes de evacuación.
            EconomyState eco = _game.Context.Services.Get<EconomyState>();
            ItemId fuel = Item("res.fuel");
            eco.Base.SetAmount(fuel, Math.Min(eco.Base.Ceiling(fuel), 300));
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

        private FrontSector Sector(string id) => _perimeter.Find(id);

        private SectorOperations Ops(string id) => _ops.Find(id);

        private ItemId Item(string id) => _catalog.Items.Require(id);

        /// <summary>Lleva un sector a ÁMBAR: sin combustible ni repuestos en el puesto y sin sus fusileros.</summary>
        private void Weaken(string id)
        {
            FrontSector f = Sector(id);
            Stockpile depot = _outposts.DepotOf(f.Sector);
            foreach (string item in new[] { "res.fuel", "res.parts" }) _outposts.Evacuate(f.Sector, Item(item), depot.Get(Item(item)));
            foreach (Squad q in f.Squads.Where(q => q.Definition.Kind == SquadKind.Rifle).ToArray()) Assert.AreEqual(GarrisonResult.Done, Run(new WithdrawSquadCommand(q.Id)).Result);
            Until(() => _integrity.Of(f).Status >= SectorStatus.Amber, 5, "Sin combustible ni fusileros el sector pasa a ámbar.");
        }

        /// <summary>Lleva un sector a ROJO con riesgo de caída: sin nadie en posición.</summary>
        private void Strip(string id)
        {
            FrontSector f = Sector(id);
            Stockpile depot = _outposts.DepotOf(f.Sector);
            foreach (string item in new[] { "res.fuel", "res.parts" }) _outposts.Evacuate(f.Sector, Item(item), depot.Get(Item(item)));
            foreach (Squad q in f.Squads.ToArray()) Assert.AreEqual(GarrisonResult.Done, Run(new WithdrawSquadCommand(q.Id)).Result);
            Until(() => _integrity.Of(f).Status == SectorStatus.Red && _integrity.Of(f).RiskText.Length > 0, 30, "Sin nadie en posición el sector pasa a rojo con riesgo de caída.");
            Assert.IsFalse(f.Fallen);
        }

        /// <summary>Avanza hasta el minuto siguiente al próximo repaso de la Jefatura.</summary>
        private void Review()
        {
            Minutes(1);
            Until(() => _ops.Now % FrontOperationsState.ReviewMinutes == 1, FrontOperationsState.ReviewMinutes + 1, "Repaso de la Jefatura.");
        }

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void TheCatalogDefinesFourAssessmentsAndFiveTensionFactors()
        {
            Create();
            Assert.AreEqual(4, _catalog.FrontAssessments.Count);
            Assert.AreEqual(5, _catalog.TensionFactors.Count);
            Assert.AreEqual(FrontAssessment.Stable, _catalog.AssessmentFor(0));
            Assert.AreEqual(FrontAssessment.Tense, _catalog.AssessmentFor(_catalog.AssessmentOf(FrontAssessment.Tense).From));
            Assert.AreEqual(FrontAssessment.Tense, _catalog.AssessmentFor(_catalog.AssessmentOf(FrontAssessment.Critical).From - 1));
            Assert.AreEqual(FrontAssessment.Overrun, _catalog.AssessmentFor(100));
            Assert.AreEqual("DESBORDADO", _catalog.AssessmentOf(FrontAssessment.Overrun).Name);
            int worst = 0;
            foreach (TensionFactorDefinition f in _catalog.TensionFactors)
            {
                Assert.AreEqual(TensionFactorDefinition.StepsOf(f.Factor), f.Weights.Length, f.Id);
                Assert.AreEqual(0, f.WeightOf(0), "El paso más leve no suma: " + f.Id);
                worst += f.WeightOf(99);
            }

            Assert.LessOrEqual(worst, 100, "Todo en su peor paso no pasa de un sector caído.");
            Assert.Greater(_catalog.FactorOf(TensionFactor.Status).WeightOf(2), _catalog.FactorOf(TensionFactor.Status).WeightOf(1), "ROJO pesa más que ÁMBAR.");
        }

        [Test]
        public void TheValidatorRejectsIncoherentAssessmentsAndFactors()
        {
            StringAssert.Contains("por encima de", Rejects(CatalogDocuments.Assessment, e => Entry(e, "fas.critical").Set("from", 10)));
            StringAssert.Contains("falta el escalón", Rejects(CatalogDocuments.Assessment, e => Entry(e, "fas.overrun").Set("level", "Critical")));
            StringAssert.Contains("precedencia", Rejects(CatalogDocuments.Assessment, e => Entry(e, "fas.overrun").Set("precedence", "Routine")));
            StringAssert.Contains("pesos, uno por paso", Rejects(CatalogDocuments.Tension, e =>
            {
                var w = new JsonArray();
                w.Add(0L);
                w.Add(10L);
                Entry(e, "ten.threat").Set("weights", w);
            }));
            StringAssert.Contains("no pueden bajar", Rejects(CatalogDocuments.Tension, e =>
            {
                var w = new JsonArray();
                foreach (long v in new long[] { 0, 6, 3, 8 }) w.Add(v);
                Entry(e, "ten.manning").Set("weights", w);
            }));
            StringAssert.Contains("no puede pasar de 100", Rejects(CatalogDocuments.Tension, e =>
            {
                var w = new JsonArray();
                foreach (long v in new long[] { 0, 40, 80 }) w.Add(v);
                Entry(e, "ten.status").Set("weights", w);
            }));
        }

        // ---------------------------------------------------------------- Tensión y valoración

        [Test]
        public void TheStaffEntersServiceWithTheLinkAndMeasuresTheTensionOfEachSector()
        {
            Create();
            Minutes(5);
            Assert.IsFalse(_ops.Active, "Sin enlace con los sectores no hay Jefatura.");
            Link();
            Assert.AreEqual(_perimeter.Sectors.Count, _ops.Sectors.Count);
            Assert.IsNotNull(_game.Log.FindLatestContaining("JEFATURA DE OPERACIONES EN SERVICIO"));
            Assert.AreEqual(FrontAssessment.Stable, _ops.Assessment, "Con los sectores recién dotados el frente está ESTABLE.");
            int before = Ops(Pn).Tension;

            Weaken(Pn);
            Minutes(2);
            SectorOperations pn = Ops(Pn);
            Assert.GreaterOrEqual(pn.Tension, before + _catalog.FactorOf(TensionFactor.Status).WeightOf(1), "ÁMBAR suma su peso a la tensión.");
            StringAssert.Contains("ESTADO +" + _catalog.FactorOf(TensionFactor.Status).WeightOf(1), _ops.Breakdown(pn));
            Assert.AreSame(pn, _ops.Worst, "PN es el sector más comprometido.");
            int max = _ops.Sectors.Max(s => s.Tension);
            double mean = _ops.Sectors.Average(s => s.Tension);
            Assert.AreEqual((int)Math.Round(0.6 * max + 0.4 * mean), _ops.Index, "Índice: 60 % el peor sector y 40 % la media.");

            // Un sector caído vale 100 y arrastra la valoración tras su permanencia.
            FrontSector ce = Sector(Ce);
            for (int i = 0; i < 20 && _integrity.Of(ce).Control > 1e-9; i++) _integrity.Breach(ce, 200);
            Until(() => ce.Fallen, 3, "CE cae.");
            Minutes(1);
            Assert.AreEqual(100, Ops(Ce).Tension);
            Assert.AreEqual("SECTOR CAÍDO", _ops.Breakdown(Ops(Ce)));
            FrontAssessment pending = _ops.Pending;
            Assert.GreaterOrEqual(pending, FrontAssessment.Critical);
            Minutes(FrontOperationsState.AssessmentHold + 1);
            Assert.AreEqual(pending, _ops.Assessment, "La valoración cambia tras mantenerse 30 min.");
            Assert.AreEqual(1, _ops.TotalChanges);
            StringAssert.Contains("VALORACIÓN DEL FRENTE: " + _ops.AssessmentName(pending), _game.Log.FindLatestContaining("VALORACIÓN DEL FRENTE").Message);
            Assert.Greater(_ops.MinutesIn(FrontAssessment.Stable), 0);
            Assert.Greater(_ops.MinutesIn(pending), 0);
        }

        // ---------------------------------------------------------------- Propuestas y delegación

        [Test]
        public void WithoutDelegationTheStaffProposesAndTheCommanderApprovesOrDeclines()
        {
            Create();
            Link();
            Weaken(Pn);
            Review();
            OperationsProposal posture = _ops.OpenOf(Ops(Pn), OperationsMeasure.Posture);
            Assert.IsNotNull(posture, "Con PN en ÁMBAR la Jefatura propone subir su postura.");
            Assert.AreEqual(SectorPosture.Normal, Sector(Pn).Posture, "Sin delegación la Jefatura no la toca.");
            StringAssert.Contains("PROPUESTA " + posture.Number + " AL MANDO: POSTURA", _game.Log.FindLatestContaining("PROPUESTA " + posture.Number).Message);

            var approve = Run(new ApproveProposalCommand(posture.Number));
            Assert.AreEqual(OperationsResult.Done, approve.Result, approve.Outcome);
            Assert.AreEqual((SectorPosture)posture.Arg, Sector(Pn).Posture);
            Assert.AreEqual(ProposalStatus.Approved, posture.Status);
            Assert.AreEqual(OperationsResult.Closed, Run(new ApproveProposalCommand(posture.Number)).Result, "Una propuesta cerrada no se aprueba dos veces.");
            Assert.AreEqual(1, _ops.TotalApproved);

            // Otra medida: se desestima y no vuelve en 12 h.
            OperationsProposal other = _ops.Proposals.FirstOrDefault(p => p.IsOpen && p.Sector == Ops(Pn));
            Assert.IsNotNull(other, "PN sin fusileros pide más medidas (refuerzo o bajas).");
            OperationsMeasure measure = other.Measure;
            Assert.AreEqual(OperationsResult.Done, Run(new DeclineProposalCommand(other.Number)).Result);
            Assert.AreEqual(ProposalStatus.Declined, other.Status);
            Minutes(4 * 60);
            Assert.IsNull(_ops.OpenOf(Ops(Pn), measure), "La medida desestimada no se propone de nuevo antes de 12 h.");
            Assert.AreEqual(1, _ops.TotalDeclined);
        }

        [Test]
        public void TheDelegatedDeviceRaisesThePostureAndRespectsTheCommandersVeto()
        {
            Create();
            Link();
            Assert.AreEqual(OperationsResult.Done, Run(new SetFrontDelegationCommand(FrontDelegation.Device, true)).Result);
            Assert.AreEqual(OperationsResult.NoChange, Run(new SetFrontDelegationCommand(FrontDelegation.Device, true)).Result);
            Weaken(Pn);
            Review();
            Assert.Greater(Sector(Pn).Posture, SectorPosture.Normal, "La Jefatura sube sola la postura de PN.");
            Assert.IsNull(_ops.OpenOf(Ops(Pn), OperationsMeasure.Posture), "Con la competencia delegada no hay propuesta.");
            Assert.GreaterOrEqual(_ops.TotalMeasures, 1);
            StringAssert.Contains("MEDIDA DE LA JEFATURA (DISPOSITIVO): POSTURA", _game.Log.FindLatestContaining("MEDIDA DE LA JEFATURA (DISPOSITIVO)").Message);

            // El mando la devuelve a NORMAL: veto de 24 h.
            Run(new SetSectorPostureCommand(Pn, SectorPosture.Normal));
            Assert.AreEqual(SectorPosture.Normal, Sector(Pn).Posture);
            Review();
            Assert.AreEqual(1, _ops.TotalVetoes);
            Assert.Greater(Ops(Pn).VetoUntil, _ops.Now);
            Minutes(3 * 60);
            Assert.AreEqual(SectorPosture.Normal, Sector(Pn).Posture, "La Jefatura respeta la postura del mando durante el veto.");
            StringAssert.Contains("VETO DEL MANDO", _ops.Journal.First(e => e.Kind == OperationsEntryKind.Veto).Text);
        }

        [Test]
        public void WithoutAmmunitionToSustainItTheStaffLowersTheAlertAndSendsNoReinforcement()
        {
            Create();
            Link();
            // El mando pone PN en máxima alerta antes de delegar: la Jefatura la toma como propia.
            Run(new SetSectorPostureCommand(Pn, SectorPosture.Maximum));
            Run(new SetFrontDelegationCommand(FrontDelegation.Device, true));
            Run(new SetFrontDelegationCommand(FrontDelegation.Forces, true));
            Minutes(1);
            Assert.AreEqual(SectorPosture.Maximum, FrontOperationsActions.Ceiling(Ops(Pn)), "Con el depósito lleno el techo es MÁXIMA.");

            // Sin nada en el depósito el tiempo restante de combate baja.
            FrontSector f = Sector(Pn);
            Stockpile depot = _outposts.DepotOf(f.Sector);
            for (int i = 0; i < _catalog.Items.Count; i++) _outposts.Evacuate(f.Sector, new ItemId(i), depot.Get(new ItemId(i)));
            EnduranceState endurance = _game.Context.Services.Get<EnduranceState>();
            Until(() => endurance.EnduranceActive && endurance.Of(f) != null && endurance.Of(f).Tracked && endurance.Of(f).Level >= EnduranceLevel.Low, 24 * 60, "El TRC de PN baja sin depósito.");
            Minutes(1);
            Assert.AreEqual(SectorPosture.Normal, FrontOperationsActions.Ceiling(Ops(Pn)));
            Assert.LessOrEqual(FrontOperationsActions.Desired(_ops, Ops(Pn)), SectorPosture.Normal, "Sin munición para sostenerla no se pide más alerta.");
            Review();
            Assert.AreEqual(SectorPosture.Normal, f.Posture, "La Jefatura rebaja la alerta para ahorrar munición.");
            Assert.AreEqual(0, _ops.TotalVetoes, "No es un veto: la postura la tomó la Jefatura al delegarse el dispositivo.");
            StringAssert.Contains("SE REBAJA LA ALERTA PARA AHORRAR MUNICIÓN", _game.Log.FindLatestContaining("MEDIDA DE LA JEFATURA (DISPOSITIVO): POSTURA " + PerimeterState.Label(SectorPosture.Normal) + " EN PN").Message);
            Assert.AreEqual(1, _ops.MeasuresOf(OperationsMeasure.Posture));
            Assert.AreEqual(0, _ops.MeasuresOf(OperationsMeasure.Form), "Ningún refuerzo a un sector sin munición para sostenerlo.");
            Assert.IsNull(_ops.OpenOf(Ops(Pn), OperationsMeasure.DepotLift), "Con el depósito vacío no hay saca que proponer.");
        }

        [Test]
        public void TheStaffLiftsTheDepotWhenDelegatedButOnlyProposesTheTotalEvacuation()
        {
            Create();
            Link();
            Strip(Pn);
            Review();
            OperationsProposal lift = _ops.OpenOf(Ops(Pn), OperationsMeasure.DepotLift);
            OperationsProposal total = _ops.OpenOf(Ops(Pn), OperationsMeasure.Evacuate);
            Assert.IsNotNull(lift, "En ROJO con riesgo de caída la Jefatura propone sacar el depósito.");
            Assert.IsNotNull(total, "Y propone la evacuación total.");
            StringAssert.Contains("SECTOR EN ROJO", total.Reason);

            // Con el repliegue delegado, la saca la ordena ella; la evacuación total sigue en el mando.
            Run(new SetFrontDelegationCommand(FrontDelegation.Withdrawal, true));
            Review();
            EvacuationState evac = _game.Context.Services.Get<EvacuationState>();
            EvacuationOperation op = evac.OperationIn(Sector(Pn));
            Assert.IsNotNull(op, "La Jefatura ordena la saca del depósito.");
            Assert.AreEqual(_ops.DepotPlan.Id, op.Plan.Id);
            Assert.IsFalse(op.Plan.Cede, "La Jefatura nunca cede un sector.");
            Assert.AreEqual(ProposalStatus.Lapsed, lift.Status);
            Assert.AreEqual("CUMPLIDA POR LA JEFATURA", lift.Result);
            Assert.AreNotEqual(ProposalStatus.Approved, total.Status, "La evacuación total no se cursa sin el mando.");
        }

        [Test]
        public void ApprovingTheTotalEvacuationOrdersItAndAStaleProposalLapses()
        {
            Create();
            Link();
            Strip(Pn);
            Review();
            OperationsProposal total = _ops.OpenOf(Ops(Pn), OperationsMeasure.Evacuate);
            OperationsProposal lift = _ops.OpenOf(Ops(Pn), OperationsMeasure.DepotLift);
            Assert.IsNotNull(total);
            Assert.IsNotNull(lift);
            var approve = Run(new ApproveProposalCommand(total.Number));
            Assert.AreEqual(OperationsResult.Done, approve.Result, approve.Outcome);
            Assert.AreEqual(_ops.FullPlan.Id, _game.Context.Services.Get<EvacuationState>().OperationIn(Sector(Pn)).Plan.Id);
            // Con la evacuación en curso, la saca del depósito ya no procede.
            Assert.AreEqual(OperationsResult.Lapsed, Run(new ApproveProposalCommand(lift.Number)).Result);
            Assert.AreEqual(ProposalStatus.Lapsed, lift.Status);
        }

        // ---------------------------------------------------------------- Parte diario

        [Test]
        public void TheDailyReportBalancesTheLast24HoursSectorBySector()
        {
            Create();
            Link();
            Until(() => _ops.Reports.Count == 1, 1441, "Primer parte diario a las 0600.");
            Until(() => _ops.Reports.Count == 2, 1441, "Segundo parte diario.");
            OperationsReport r = _ops.Reports[0];
            Assert.IsFalse(r.Immediate);
            Assert.AreEqual(6 * 60, r.Minute % 1440);
            Assert.AreEqual(_perimeter.Sectors.Count, r.Rows.Count);
            foreach (OperationsReportRow row in r.Rows) Assert.AreEqual(1440, row.Minutes.Sum(), "Un día entero de libro por sector: " + row.Callsign);
            Assert.AreEqual(r.Rows.Sum(w => w.Fired), r.Fired);
            Assert.AreEqual(r.Rows.Sum(w => w.Contacts), r.Contacts);
            Assert.AreEqual(r.Rows.Sum(w => w.Killed), r.Killed);
            Assert.AreEqual(r.Rows.Sum(w => w.Wounded), r.Wounded);
            long from = (r.Minute - 1440) * 60, to = r.Minute * 60;
            int killed = _garrison.Register.Count(c => c.Kind == CasualtyKind.Killed && c.Time > from && c.Time <= to);
            int wounded = _garrison.Register.Count(c => c.Kind != CasualtyKind.Killed && c.Time > from && c.Time <= to);
            Assert.AreEqual(killed, r.Killed, "Las bajas del parte son las de la relación en esas 24 h.");
            Assert.AreEqual(wounded, r.Wounded);
            StringAssert.StartsWith("PARTE DIARIO DE OPERACIONES D+", r.Text);
            StringAssert.Contains("CONSUMO: ", r.Text);
            Assert.AreEqual(r.Index, _ops.Reports[0].Index);
            Assert.IsNotNull(_game.Log.FindLatestContaining("PARTE DIARIO DE OPERACIONES"));

            // Parte inmediato: no cierra el libro.
            Minutes(90);
            Assert.AreEqual(OperationsResult.Done, Run(new RequestOperationsReportCommand()).Result);
            Minutes(1);
            OperationsReport now = _ops.Reports[0];
            Assert.IsTrue(now.Immediate);
            StringAssert.StartsWith("PARTE INMEDIATO DE OPERACIONES", now.Text);
            Assert.AreEqual(3, _ops.Reports.Count);
            Until(() => _ops.Reports.Count == 4, 1440, "Tercer parte diario.");
            foreach (OperationsReportRow row in _ops.Reports[0].Rows) Assert.AreEqual(1440, row.Minutes.Sum(), "El parte inmediato no corta el libro.");
        }

        [Test]
        public void ThePanelAndTheSitrepShowTheStaff()
        {
            Create();
            Link();
            Weaken(Pn);
            Review();
            var model = new PerimeterModel();
            model.Refresh(_game);
            FrontOperationsPanel p = model.Operations;
            Assert.IsTrue(p.Visible);
            StringAssert.StartsWith("FRENTE ", p.AssessmentText);
            Assert.AreEqual(_perimeter.Sectors.Count, p.Sectors.Count);
            Assert.AreEqual("PN", p.Sectors[0].Callsign, "Los sectores, del más al menos tenso.");
            Assert.IsTrue(p.Sectors[0].Worst);
            for (int i = 1; i < p.Sectors.Count; i++) Assert.LessOrEqual(p.Sectors[i].Tension, p.Sectors[i - 1].Tension);
            Assert.AreEqual(FrontOperationsState.DelegationCount, p.Delegations.Count);
            Assert.IsTrue(p.Delegations.All(d => !d.On && d.ToggleLabel == "DELEGAR"));
            Assert.Greater(p.Proposals.Count, 0);
            StringAssert.Contains("PENDIENTE", p.ProposalText);
            StringAssert.StartsWith("SIN PARTE DIARIO", p.ReportTitle);
            StringAssert.Contains("TIEMPO DEL FRENTE DESDE EL ENLACE", p.TimeText);
            StringAssert.Contains("JEFATURA DE OPERACIONES: FRENTE", _ops.SitrepClause());
            StringAssert.Contains("PN EL MÁS COMPROMETIDO", _ops.SitrepClause());

            // Las órdenes del panel.
            ulong hash = _game.ComputeStateHash();
            model.Refresh(_game);
            Assert.AreEqual(hash, _game.ComputeStateHash(), "El panel solo lee.");
            OperationsProposalRow row = p.Proposals.First(r => r.Title.EndsWith("POSTURA", StringComparison.Ordinal));
            Assert.IsNotNull(FrontOperationsPanel.Approve(_game, p, row));
            Minutes(1);
            Assert.IsNotNull(FrontOperationsPanel.Toggle(_game, p, p.Delegations[(int)FrontDelegation.Works]));
            Minutes(1);
            Assert.IsTrue(_ops.IsDelegated(FrontDelegation.Works));
            model.Refresh(_game);
            Assert.AreEqual("RETIRAR", p.Delegations[(int)FrontDelegation.Works].ToggleLabel);
            Assert.IsNotNull(FrontOperationsPanel.RequestReport(_game, p));
            Minutes(2);
            model.Refresh(_game);
            StringAssert.StartsWith("PARTE INMEDIATO", p.ReportTitle);
            Assert.AreEqual(_perimeter.Sectors.Count, p.Balance.Count);
            Assert.IsTrue(p.Journal.Count > 0);
            StringAssert.Contains("1 APROBADA", p.TotalsText);
        }

        /// <summary>
        /// 0.0.96: la jefatura, la inteligencia y el reconocimiento tienen su propia puerta dentro del frente. Cuando el frente
        /// recompone en el minuto y ellos no muestran nada nuevo, conservan sus textos; en cada ciclo dicen lo mismo que un
        /// frente recién creado, también con propuestas abiertas, con un sector débil y con una patrulla en curso.
        /// </summary>
        [Test]
        public void TheStaffIntelligenceAndReconPartsKeepTheirTextsWhileTheFrontRecomposes()
        {
            Create();
            Link();
            var model = new PerimeterModel();
            var parts = new Func<PerimeterModel, object>[] { m => m.Operations, m => m.Threat, m => m.Recon };
            string[] names = { "JEFATURA", "INTELIGENCIA", "RECONOCIMIENTO" };
            var before = new Dictionary<string, string>[parts.Length];
            int[] kept = new int[parts.Length], recomposed = new int[parts.Length];
            int fronts = 0, composed = -1;
            void Watch(int minutes)
            {
                for (int c = 0; c < minutes * _tps; c++)
                {
                    _game.Step(1);
                    model.Refresh(_game);
                    var fresh = new PerimeterModel();
                    fresh.Select(model.SelectedId);
                    fresh.Refresh(_game);
                    // El frente recompuso (desde la 0.0.96 lo cuenta: sus textos conservan la cadena mientras dicen lo mismo).
                    bool front = composed >= 0 && model.Compositions != composed;
                    composed = model.Compositions;
                    if (front) fronts++;
                    for (int k = 0; k < parts.Length; k++)
                    {
                        Dictionary<string, string> now = PanelTexts.Of(parts[k](model));
                        PanelTexts.AreEqual(PanelTexts.Of(parts[k](fresh)), now, names[k] + ", minuto " + _ops.Now + ", ciclo " + c);
                        if (front && before[k] != null)
                        {
                            if (now.Count == before[k].Count && now.All(kv => before[k].TryGetValue(kv.Key, out string was) && ReferenceEquals(was, kv.Value))) kept[k]++;
                            else recomposed[k]++;
                        }

                        before[k] = now;
                    }
                }
            }

            Watch(20);
            Weaken(Pn);
            Review();
            Assert.IsTrue(_ops.Proposals.Any(p => p.IsOpen), "Con un sector débil, la Jefatura propone.");
            Watch(10);
            ReconState recon = _game.Context.Services.Get<ReconState>();
            Assert.IsTrue(recon.Active);
            _game.Enqueue(new ReconMissionCommand("rcn.foot", Ce));
            Watch(20);
            Assert.Greater(recon.TotalMissions, 0, "La patrulla sale.");
            TestContext.WriteLine("el frente recompuso " + fronts + " veces · " + string.Join(" · ", names.Select((n, k) => n + " conservó " + kept[k] + ", recompuso " + recomposed[k])));
            Assert.Greater(fronts, 40, "El frente recompone en el minuto.");

            // Lo que conserva cada parte con su puerta (21, 50 y 30 de 53); sin ella, la jefatura y el reconocimiento conservan 1 o ninguno.
            int[] least = { 15, 40, 20 };
            for (int k = 0; k < parts.Length; k++) Assert.GreaterOrEqual(kept[k], least[k], names[k] + ": conserva sus textos mientras no muestra nada nuevo.");

            // Con la campaña detenida, las partes lo cuentan: el reconocimiento ya no admite órdenes.
            _game.Shutdown();
            model.Refresh(_game);
            var stopped = new PerimeterModel();
            stopped.Select(model.SelectedId);
            stopped.Refresh(_game);
            for (int k = 0; k < parts.Length; k++) PanelTexts.AreEqual(PanelTexts.Of(parts[k](stopped)), PanelTexts.Of(parts[k](model)), names[k] + ", campaña detenida");
            Assert.IsTrue(model.Recon.Choices.Count > 0 && model.Recon.Choices.All(c => !c.CanOrder), "Sin campaña, ninguna misión se puede ordenar.");
        }

        /// <summary>
        /// 0.0.96: los diarios de la jefatura y del reconocimiento crecen por la cabeza. Cada entrada conserva la línea que se
        /// compuso para ella aunque entren otras por delante y la desplacen, también cuando el diario llega a su tope y suelta
        /// las más antiguas, y cada línea dice lo que dice en un frente recién creado.
        /// </summary>
        [Test]
        public void EachJournalEntryKeepsItsLineWhileOthersComeInFront()
        {
            Create();
            Link();
            ReconState recon = _game.Context.Services.Get<ReconState>();
            var model = new PerimeterModel();
            model.Refresh(_game);
            var staff = new Dictionary<OperationsEntry, KeyValuePair<int, string>>();
            var patrols = new Dictionary<ReconEntry, KeyValuePair<int, string>>();
            int moved = 0, reconKept = 0, reconMoved = 0;
            for (int n = 0; n < 100; n++)
            {
                FrontOperationsPanel p = model.Operations;
                Assert.IsNotNull(FrontOperationsPanel.Toggle(_game, p, p.Delegations[n % FrontOperationsState.DelegationCount]));
                if (n % 5 == 0 || n >= 60) _game.Enqueue(new ReconMissionCommand("rcn.foot", n % 2 == 0 ? Ce : Pn));
                Minutes(n < 60 ? 1 + n % 3 : 40);
                model.Refresh(_game);
                var fresh = new PerimeterModel();
                fresh.Select(model.SelectedId);
                fresh.Refresh(_game);
                CollectionAssert.AreEqual(fresh.Operations.Journal, p.Journal, "Diario de la jefatura, vuelta " + n);
                CollectionAssert.AreEqual(fresh.Recon.Journal, model.Recon.Journal, "Diario del reconocimiento, vuelta " + n);
                Assert.AreEqual(_ops.Journal.Count, p.Journal.Count);
                for (int i = 0; i < _ops.Journal.Count; i++)
                {
                    OperationsEntry e = _ops.Journal[i];
                    Assert.AreEqual(ThreatState.When(e.Minute) + " · " + e.Text, p.Journal[i]);
                    if (staff.TryGetValue(e, out KeyValuePair<int, string> was))
                    {
                        Assert.AreSame(was.Value, p.Journal[i], "La entrada " + e.Text + " conserva su línea.");
                        if (was.Key != i) moved++;
                    }

                    staff[e] = new KeyValuePair<int, string>(i, p.Journal[i]);
                }

                int lines = Math.Min(recon.Journal.Count, ReconPanel.JournalLines);
                Assert.AreEqual(lines, model.Recon.Journal.Count);
                for (int i = 0; i < lines; i++)
                {
                    ReconEntry e = recon.Journal[i];
                    Assert.AreEqual(ThreatState.Clock(e.Minute) + " " + e.Text, model.Recon.Journal[i]);
                    if (patrols.TryGetValue(e, out KeyValuePair<int, string> was))
                    {
                        Assert.AreSame(was.Value, model.Recon.Journal[i], "La entrada " + e.Text + " conserva su línea.");
                        reconKept++;
                        if (was.Key != i) reconMoved++;
                    }

                    patrols[e] = new KeyValuePair<int, string>(i, model.Recon.Journal[i]);
                }
            }

            // 118 entradas de la jefatura, 3.202 líneas conservadas y desplazadas; 14 del reconocimiento, 390 conservadas y 51 desplazadas.
            Assert.AreEqual(FrontOperationsState.JournalCap, _ops.Journal.Count, "El diario llega a su tope y suelta las más antiguas.");
            Assert.Greater(staff.Count, FrontOperationsState.JournalCap);
            Assert.Greater(moved, 2500);
            Assert.Greater(reconKept, 300);
            Assert.Greater(reconMoved, 30);
        }

        // ---------------------------------------------------------------- Guardado

        [Test]
        public void SaveAndLoadKeepTheStaffAndEvolveIdentically()
        {
            Create();
            Link();
            Run(new SetFrontDelegationCommand(FrontDelegation.Device, true));
            Weaken(Pn);
            Until(() => _ops.Reports.Count > 0, 1441, "Un parte en el libro.");
            Review();
            Assert.Greater(_ops.Proposals.Count, 0);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
            try
            {
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                FrontOperationsState copy = load.Game.Context.Services.Get<FrontOperationsState>();
                Assert.IsTrue(copy.IsDelegated(FrontDelegation.Device));
                Assert.AreEqual(_ops.MeasuresOf(OperationsMeasure.Posture), copy.MeasuresOf(OperationsMeasure.Posture));
                Assert.AreEqual(_ops.Proposals.Count, copy.Proposals.Count);
                Assert.AreEqual(_ops.Reports[0].Text, copy.Reports[0].Text);
                Assert.AreEqual(_ops.SitrepClause(), copy.SitrepClause());
                _game.Step(1440L * _tps);
                load.Game.Step(1440L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                Assert.AreEqual(_ops.Reports[0].Text, copy.Reports[0].Text);
            }
            finally
            {
                load.Game.Dispose();
            }
        }
    }
}
