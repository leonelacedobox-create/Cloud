using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Opening;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.86: plan de apertura del Alto Mando (catálogo, enlace, fases, hitos, guardado, panel) y convoy de cajas sueltas.</summary>
    public sealed class OpeningTests
    {
        private static readonly GameCatalog Catalog = GameCatalog.LoadDefault();

        private GameManager _game;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private OpeningState State => _game.Context.Services.Get<OpeningState>();

        private void Minutes(int minutes) => _game.Step((long)minutes * _tps);

        private void Grant(string unlock) => _game.Context.Services.Get<UnlockState>().GrantSilently(unlock);

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        /// <summary>Cumple las condiciones del centro de rutas para que el barrido de autorizaciones conceda el enlace en campaña.</summary>
        private void NaturalLink()
        {
            _game.Context.Counters.Add(ProductionCounters.Boxes, 8);
            _game.Context.Counters.Add(ProductionCounters.LinesBuilt, 1);
            for (int i = 0; i < 5 && !State.Linked; i++) Minutes(1);
            Assert.IsTrue(_game.Context.Services.Get<UnlockState>().IsUnlocked(RouteNetworkState.Unlock));
            Assert.IsTrue(State.Linked, "La concesión en campaña del enlace pone el plan en vigor.");
            Minutes(1);
        }

        private long Now => _game.Context.Clock.CurrentTime.TotalSeconds / 60;

        private bool Logged(string fragment)
        {
            MilitaryLogView log = new MilitaryLogView(_game);
            return log.Any(m => m.Contains(fragment));
        }

        [Test]
        public void CatalogDefinesTaperedPlanFromTheLink()
        {
            OpeningCatalog plan = Catalog.Opening;
            Assert.IsFalse(plan.IsEmpty);
            Assert.AreEqual("unl.routes", plan.Plan.Link);
            Assert.AreEqual(new[] { 0, 720, 1800, 3000 }, plan.Stages.Select(s => s.After).ToArray());
            Assert.AreEqual(-0.6, OpeningCatalog.EffectOn(plan.Stages[0], StatKeys.OutpostUpkeep), 1e-9);
            Assert.AreEqual(-0.35, OpeningCatalog.EffectOn(plan.Stages[0], StatKeys.CombatThreat), 1e-9);
            for (int i = 1; i < plan.Stages.Count; i++)
            {
                Assert.LessOrEqual(Math.Abs(OpeningCatalog.EffectOn(plan.Stages[i], StatKeys.OutpostUpkeep)), Math.Abs(OpeningCatalog.EffectOn(plan.Stages[i - 1], StatKeys.OutpostUpkeep)));
            }

            Assert.AreEqual(0, plan.Stages[plan.Stages.Count - 1].Effects.Count, "La última fase es la de responsabilidad plena.");
            Assert.AreEqual(1, plan.Stages.Count(s => s.Conditions.Count > 0));
            Assert.AreEqual(8, plan.Milestones.Count);
            Assert.IsTrue(plan.Milestones.All(m => m.Goal != null && m.From <= m.To && m.To <= 1500));
            Assert.AreEqual("opn.ms.manual", plan.Milestones[0].Id, "Los hitos van en el orden de la apertura.");
        }

        [Test]
        public void ValidatorRejectsGrowingSupportOpenEndingsAndBadWindows()
        {
            StringAssert.Contains("crece", Broken(e => Effect(Entry(e, "opn.stage.relief"), 0, -0.7)));
            StringAssert.Contains("responsabilidad plena", Broken(e => Entry(e, "opn.stage.full").Set("effects", Entry(e, "opn.stage.handover").GetArray("effects")).Set("legend", "X")));
            StringAssert.Contains("reducción porcentual", Broken(e => Effect(Entry(e, "opn.stage.reserve"), 0, 0.2)));
            StringAssert.Contains("ventana", Broken(e => Entry(e, "opn.ms.box").Set("from", 300).Set("to", 200)));
            StringAssert.Contains("no está catalogada", Broken(e => Entry(e, "opn.plan").Set("link", "unl.none")));
            StringAssert.Contains("requisito", Broken(e => Entry(e, "opn.stage.handover").Set("requirement", string.Empty)));
            StringAssert.Contains("mismo minuto", Broken(e => Entry(e, "opn.stage.relief").Set("after", 1800)));
            StringAssert.Contains("con el enlace", Broken(e => Entry(e, "opn.stage.reserve").Set("after", 10)));
        }

        [Test]
        public void SilentGrantDoesNotStartThePlan()
        {
            Grant(RouteNetworkState.Unlock);
            Minutes(30);
            Assert.IsTrue(_game.Context.Services.Get<UnlockState>().IsUnlocked("unl.tab.front"), "El frente sigue al centro de rutas en el barrido.");
            Assert.IsFalse(State.Linked, "La concesión directa del centro de rutas (pruebas, doctrina) no publica el enlace.");
            Assert.AreEqual(-1, State.Stage);
            Assert.IsFalse(_game.Context.Modifiers.HasSource(OpeningState.Source));
            Assert.AreEqual(0, State.SupportOn(StatKeys.OutpostUpkeep));
        }

        [Test]
        public void NaturalLinkStartsReserveWithSupportAndReport()
        {
            double before = _game.Context.Modifiers.Apply(StatKeys.OutpostUpkeep, 100);
            NaturalLink();
            OpeningState s = State;
            Assert.AreEqual(0, s.Stage);
            Assert.IsTrue(s.InForce);
            Assert.AreEqual(s.LinkedAt, s.StageSince);
            Assert.IsTrue(_game.Context.Modifiers.HasSource(OpeningState.Source));
            Assert.AreEqual(-0.6, s.SupportOn(StatKeys.OutpostUpkeep), 1e-9);
            Assert.AreEqual(-0.35, s.SupportOn(StatKeys.CombatThreat), 1e-9);
            Assert.Less(_game.Context.Modifiers.Apply(StatKeys.OutpostUpkeep, 100), before);
            Assert.IsTrue(s.Journal[0].Value.StartsWith("PLAN DE APERTURA EN VIGOR DESDE EL ENLACE CON LOS SECTORES. RESERVA DEL ALTO MANDO:", StringComparison.Ordinal), s.Journal[0].Value);
            StringAssert.Contains("SIGUIENTE FASE, RELEVO PARCIAL, DESDE", s.Journal[0].Value);
            Assert.AreEqual(1, _game.Context.Counters.Get(OpeningCounters.Stages));
            Assert.IsTrue(Logged("PLAN DE APERTURA EN VIGOR"));
        }

        [Test]
        public void StagesTaperOnScheduleAndHandoverWaitsForConvoys()
        {
            NaturalLink();
            OpeningState s = State;
            long link = s.LinkedAt;
            Minutes((int)(link + 720 - 60 - Now));
            Assert.AreEqual(0, s.Stage);
            Assert.IsTrue(s.Journal[0].Value.StartsWith("AVISO DEL PLAN DE APERTURA: RELEVO PARCIAL A LAS", StringComparison.Ordinal), s.Journal[0].Value);
            Minutes(61);
            Assert.AreEqual(1, s.Stage);
            Assert.AreEqual(link + 720, s.StageSince);
            Assert.AreEqual(-0.4, s.SupportOn(StatKeys.OutpostUpkeep), 1e-9);

            // A las 30 h del enlace, sin tres convoyes entregados, el traspaso espera y el relevo sigue en vigor.
            _game.Context.Counters.Set(LogisticsCounters.ConvoysCompleted, 0);
            Minutes((int)(link + 1800 + 5 - Now));
            Assert.AreEqual(1, s.Stage);
            Assert.IsTrue(s.Journal.Any(j => j.Value.StartsWith("TRASPASO DE RESPONSABILIDAD EN ESPERA: EL ALTO MANDO LO CONDICIONA A TRES CONVOYES ENTREGADOS", StringComparison.Ordinal)));
            int waits = s.Journal.Count(j => j.Value.Contains("EN ESPERA"));
            Minutes(30);
            Assert.AreEqual(waits, s.Journal.Count(j => j.Value.Contains("EN ESPERA")), "La espera se comunica una vez.");
            _game.Context.Counters.Set(LogisticsCounters.ConvoysCompleted, 3);
            Minutes(2);
            Assert.AreEqual(2, s.Stage);
            Assert.AreEqual(-0.2, s.SupportOn(StatKeys.OutpostUpkeep), 1e-9);

            Minutes((int)(link + 3000 - Now) + 1);
            Assert.IsTrue(s.Concluded);
            Assert.IsFalse(s.InForce);
            Assert.AreEqual(link + 3000, s.StageSince);
            Assert.IsFalse(_game.Context.Modifiers.HasSource(OpeningState.Source));
            Assert.AreEqual(0, s.SupportOn(StatKeys.CombatThreat));
            Assert.AreEqual(4, _game.Context.Counters.Get(OpeningCounters.Stages));
            StringAssert.StartsWith("RESPONSABILIDAD PLENA: PLAN DE APERTURA CONCLUIDO", s.Journal[0].Value);
            int parts = s.Journal.Count;
            Minutes(120);
            Assert.AreEqual(parts, s.Journal.Count, "Concluido, el plan ya no emite partes.");
        }

        [Test]
        public void FullResponsibilityDoesNotWaitForAPendingRequirement()
        {
            NaturalLink();
            OpeningState s = State;
            _game.Context.Counters.Set(LogisticsCounters.ConvoysCompleted, 0);
            Minutes((int)(s.LinkedAt + 3000 - Now) + 1);
            Assert.IsTrue(s.Concluded, "Vencida la responsabilidad plena, la reserva se retira aunque el traspaso esperase.");
            Assert.AreEqual(3, _game.Context.Counters.Get(OpeningCounters.Stages), "El traspaso no llegó a entrar en vigor.");
            Assert.IsFalse(_game.Context.Modifiers.HasSource(OpeningState.Source));
        }

        [Test]
        public void SaveAndLoadKeepStageSupportAndMilestones()
        {
            NaturalLink();
            Minutes((int)(State.LinkedAt + 730 - Now));
            OpeningState s = State;
            Assert.AreEqual(1, s.Stage);
            int reached = s.MilestonesReached;
            Assert.Greater(reached, 0);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            saves.Save(_game, SaveReason.Manual);
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), _game.Config);
            Assert.AreEqual(LoadStatus.Loaded, load.Status, string.Join(" | ", load.Warnings));
            using (GameManager g = load.Game)
            {
                OpeningState l = g.Context.Services.Get<OpeningState>();
                Assert.AreEqual(s.LinkedAt, l.LinkedAt);
                Assert.AreEqual(1, l.Stage);
                Assert.AreEqual(s.StageSince, l.StageSince);
                Assert.AreEqual(s.Noticed, l.Noticed);
                Assert.AreEqual(reached, l.MilestonesReached);
                Assert.AreEqual(s.Journal.Count, l.Journal.Count);
                Assert.IsTrue(g.Context.Modifiers.HasSource(OpeningState.Source), "El apoyo se reaplica al cargar.");
                Assert.AreEqual(-0.4, l.SupportOn(StatKeys.OutpostUpkeep), 1e-9);
                Assert.AreEqual(_game.ComputeStateHash(), g.ComputeStateHash());
            }
        }

        [Test]
        public void MilestonesRecordTheirFirstFulfilment()
        {
            OpeningState s = State;
            Minutes(1);
            Assert.AreEqual(-1, s.ReachedAt("opn.ms.box"));
            _game.Context.Counters.Add(ProductionCounters.Boxes, 1);
            Minutes(1);
            long at = s.ReachedAt("opn.ms.box");
            Assert.AreEqual(Now, at);
            _game.Context.Counters.Add(ProductionCounters.Boxes, 5);
            Minutes(3);
            Assert.AreEqual(at, s.ReachedAt("opn.ms.box"), "Se anota solo el primer cumplimiento.");
            Assert.AreEqual(-1, s.ReachedAt("opn.ms.link"));
            Assert.IsFalse(s.Linked, "Los hitos se anotan sin que el plan esté en vigor.");
        }

        [Test]
        public void ModelShowsPendingLinkThenStageAndMilestones()
        {
            var model = new OpeningModel();
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            Assert.AreEqual("PLAN DE APERTURA · PENDIENTE DEL ENLACE CON LOS SECTORES", model.HeaderText);
            StringAssert.Contains("CONSUMO DE LOS PUESTOS −60 %", model.SupportText);
            Assert.AreEqual(4, model.Stages.Count);
            Assert.AreEqual(8, model.Milestones.Count);
            Assert.AreEqual("REF. T+01:00 A T+04:00", model.Milestones.First(m => m.Abbr == "1.ª CAJA").WindowText);
            Assert.IsTrue(model.Milestones.All(m => m.Mark == OpeningMark.Pending && m.WhenText == "—"));

            NaturalLink();
            model.Refresh(_game);
            Assert.AreEqual("PLAN DE APERTURA · FASE 1/4 RESERVA DEL ALTO MANDO", model.HeaderText);
            Assert.AreEqual("APOYO DE LA RESERVA: CONSUMO DE LOS PUESTOS −60 %, PRESIÓN ENEMIGA −35 %.", model.SupportText);
            StringAssert.StartsWith("SIGUIENTE: RELEVO PARCIAL DESDE ", model.NextText);
            StringAssert.Contains("(EN 11 H", model.NextText);
            Assert.Greater(model.NextProgress, 0);
            Assert.Less(model.NextProgress, 0.01);
            StringAssert.StartsWith("▶ RESERVA DEL ALTO MANDO · DESDE ", model.Stages[0]);
            StringAssert.Contains("· CON TRES CONVOYES ENTREGADOS EN LOS PUESTOS", model.Stages[2]);
            OpeningMilestoneRow link = model.Milestones.First(m => m.Abbr == "ENLACE");
            Assert.AreEqual(OpeningMark.OnTime, link.Mark, "Enlace a los pocos minutos: dentro de plazo.");
            StringAssert.StartsWith("T+00:0", link.WhenText);
            StringAssert.StartsWith("HITOS DE APERTURA ", model.MilestoneSummary);
            Assert.GreaterOrEqual(model.Journal.Count, 1);

            Assert.AreEqual("15:22", OpeningModel.Clock(922));
            Assert.AreEqual("1 H 30 MIN", OpeningModel.Elapsed(90));
            Assert.AreEqual("12 H", OpeningModel.Elapsed(720));
            Assert.AreEqual("45 MIN", OpeningModel.Elapsed(45));
        }

        [Test]
        public void ModelMarksMilestonesOverdueAndLate()
        {
            var model = new OpeningModel();
            Minutes(250);
            model.Refresh(_game);
            Assert.AreEqual(OpeningMark.Overdue, model.Milestones.First(m => m.Abbr == "1.ª CAJA").Mark, "Sin caja a las 4 h 10 min: fuera de plazo.");
            _game.Context.Counters.Add(ProductionCounters.Boxes, 1);
            Minutes(1);
            model.Refresh(_game);
            OpeningMilestoneRow box = model.Milestones.First(m => m.Abbr == "1.ª CAJA");
            Assert.AreEqual(OpeningMark.Late, box.Mark);
            Assert.AreEqual("T+04:11", box.WhenText);
        }

        [Test]
        public void QuickConvoyWithoutDockLoadsLooseBoxesOfTheDestinationUpkeep()
        {
            Grant(RouteNetworkState.Unlock);
            Minutes(1);
            Assert.IsFalse(DockSystem.IsUnlocked(_game.Context));
            EconomyState eco = _game.Context.Services.Get<EconomyState>();
            eco.Base.SetAmount(eco.Catalog.Require(ItemKeys.Box762), 30);
            eco.Base.SetAmount(eco.Catalog.Require(ItemKeys.Box9), 30);
            var cmd = Run(new QuickConvoyCommand("sec.north_bridge", ConvoyKind.Pallets));
            Assert.AreEqual(ConvoyOrderResult.Done, cmd.Result, cmd.Detail);
            Assert.Greater(cmd.LooseBoxes, 0);
            Convoy c = _game.Context.Services.Get<ConvoyState>().Find(cmd.Number);
            Assert.AreEqual(0, c.Pallets, "Sin muelle no hay palés.");
            Assert.IsTrue(c.Cargo.All(l => eco.Catalog[l.Item].Category == ItemCategory.Supply), "Solo cajas de munición sueltas.");
            Assert.AreEqual(cmd.LooseBoxes, c.Cargo.Sum(l => l.Amount), 1e-9);
            Assert.AreEqual(60 - cmd.LooseBoxes, eco.Base.Get(eco.Catalog.Require(ItemKeys.Box762)) + eco.Base.Get(eco.Catalog.Require(ItemKeys.Box9)), 1e-9);

            // 0.0.87: con el muelle habilitado y sin palés formados, la orden rápida carga las cajas sueltas que quedan
            // (palé entero si lo hay; si no, cajas sueltas). Sin ninguna caja, no sale.
            Grant(DockState.Unlock);
            eco.Base.SetAmount(eco.Catalog.Require(ItemKeys.Box762), 10);
            eco.Base.SetAmount(eco.Catalog.Require(ItemKeys.Box556), 0);
            var second = Run(new QuickConvoyCommand("sec.rail_depot", ConvoyKind.Pallets));
            Assert.AreEqual(ConvoyOrderResult.Done, second.Result, second.Detail);
            Assert.AreEqual(10, second.LooseBoxes, "Las 10 cajas 7.62MM que no completan un palé salen sueltas.");
            Convoy c2 = _game.Context.Services.Get<ConvoyState>().Find(second.Number);
            Assert.AreEqual(0, c2.Pallets);
            Assert.AreEqual(0, eco.Base.Get(eco.Catalog.Require(ItemKeys.Box762)), 1e-9);
            foreach (string key in new[] { ItemKeys.Box9, ItemKeys.Box556, ItemKeys.Box762, ItemKeys.Box127 }) eco.Base.SetAmount(eco.Catalog.Require(key), 0);
            var third = Run(new QuickConvoyCommand("sec.central_hospital", ConvoyKind.Pallets));
            Assert.AreEqual(ConvoyOrderResult.NoStock, third.Result);
            Assert.AreEqual(0, third.LooseBoxes);
        }

        private static JsonObject Entry(JsonArray entries, string id) => entries.Items.Select(v => v.AsObject()).First(o => o.GetString("id") == id);

        private static void Effect(JsonObject entry, int index, double value) => entry.GetArray("effects")[index].AsObject().Set("value", value);

        private static string Broken(Action<JsonArray> change)
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Opening));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.Opening, JsonWriter.Write(doc));
            var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            return ex.Message;
        }

        /// <summary>Lectura de los partes de radio del registro militar, del más antiguo al más reciente.</summary>
        private sealed class MilitaryLogView : System.Collections.Generic.IEnumerable<string>
        {
            private readonly GameManager _g;

            public MilitaryLogView(GameManager g)
            {
                _g = g;
            }

            public System.Collections.Generic.IEnumerator<string> GetEnumerator()
            {
                for (int i = 0; i < _g.Context.Log.Count; i++) yield return _g.Context.Log[i].Message;
            }

            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }
    }
}
