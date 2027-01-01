using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Personnel;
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

        /// <summary>
        /// 0.0.91: el panel del plan de apertura, que se recompone cada minuto, dice lo que decía la concatenación de antes y lo
        /// que dice uno recién creado: pendiente del enlace, en cada fase con su cuenta atrás en horas y minutos, con el traspaso
        /// vencido a la espera de sus convoyes, y concluido; hitos pendientes, en plazo, tarde y fuera de plazo, y el diario. Lo
        /// que dice lo mismo conserva su cadena, también recompuesto sin que pase nada.
        /// </summary>
        [Test]
        public void TheModelComposesWhatItShowedAndKeepsTheStringsThatSayTheSame()
        {
            var model = new OpeningModel();
            FieldInfo revision = typeof(OpeningModel).GetField("_revision", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(revision);
            Dictionary<string, string> last = null;
            var seen = new HashSet<string>();
            int kept = 0, changed = 0, checks = 0;
            void Look(string what, string fragment)
            {
                if (PanelTexts.Of(model).Values.Any(v => v.Contains(fragment))) seen.Add(what);
            }

            void Check(string where)
            {
                model.Refresh(_game);
                Dictionary<string, string> now = PanelTexts.Of(model);
                var fresh = new OpeningModel();
                fresh.Refresh(_game);
                PanelTexts.AreEqual(PanelTexts.Of(fresh), now, where + " (recién creado) ");
                PanelTexts.AreEqual(AsBefore(), now, where + " (como antes) ");
                Assert.AreEqual(fresh.NextProgress, model.NextProgress, where);
                Assert.AreEqual(fresh.Waiting + "|" + fresh.Concluded + "|" + string.Join(",", fresh.Milestones.Select(m => m.Mark)),
                    model.Waiting + "|" + model.Concluded + "|" + string.Join(",", model.Milestones.Select(m => m.Mark)), where);
                PanelTexts.Kept(last, now, where + " ", ref kept, ref changed);
                last = now;
                checks++;
                foreach (OpeningMark mark in model.Milestones.Select(m => m.Mark)) seen.Add(mark.ToString());
                Look("pendiente del enlace", "PENDIENTE DEL ENLACE");
                Look("cuenta atrás en horas y minutos", " H ");
                Look("cuenta atrás en horas justas", " H)");
                Look("cuenta atrás en minutos", "(EN 5");
                Look("vencida", "(VENCIDA)");
                Look("con su requisito", " %)");
                Look("la reserva se retira", "LA RESERVA SE RETIRA DEL PERÍMETRO");
                Look("concluido", "PLAN CONCLUIDO");
                Look("sin apoyo", "SIN APOYO DE LA RESERVA");
                Look("fases hechas", "✓ ");

                // Recompuesto sin que pase nada, devuelve las mismas cadenas.
                revision.SetValue(model, -1L);
                model.Refresh(_game);
                Dictionary<string, string> again = PanelTexts.Of(model);
                foreach (KeyValuePair<string, string> kv in now) Assert.AreSame(kv.Value, again[kv.Key], where + " " + kv.Key + ": recompuesto, la misma cadena.");
            }

            for (int i = 0; i < 5; i++)
            {
                Check("antes del enlace, minuto " + Now);
                Minutes(53);
            }

            _game.Context.Counters.Add(ProductionCounters.Boxes, 1);
            Minutes(1);
            Check("primera caja tarde");
            NaturalLink();
            OpeningState s = State;
            _game.Context.Counters.Set(LogisticsCounters.ConvoysCompleted, 0);
            for (int i = 0; !s.Concluded && i < 2000; i++)
            {
                Minutes(Now - s.LinkedAt < 1900 && Now - s.LinkedAt > 1790 ? 1 : 7);
                if (s.Waiting >= 2 && Now - s.LinkedAt > 1860) _game.Context.Counters.Set(LogisticsCounters.ConvoysCompleted, 3);
                Check("fase " + s.Stage + ", minuto " + Now);
            }

            Assert.IsTrue(s.Concluded);
            for (int i = 0; i < 5; i++)
            {
                Minutes(61);
                Check("concluido, minuto " + Now);
            }

            string[] required =
            {
                "pendiente del enlace", "cuenta atrás en horas y minutos", "cuenta atrás en horas justas", "cuenta atrás en minutos", "vencida", "con su requisito",
                "la reserva se retira", "concluido", "sin apoyo", "fases hechas", "Pending", "OnTime", "Late", "Overdue",
            };
            foreach (string r in required) Assert.IsTrue(seen.Contains(r), "Sin pasar por «" + r + "»");
            Assert.Greater(checks, 400);
            Assert.Greater(kept, 5000, "Lo que dice lo mismo conserva su cadena.");
            Assert.Greater(changed, 400);
        }

        /// <summary>
        /// 0.0.91: recompuesto cada minuto, el panel del plan de apertura solo asigna las cadenas de los textos que cambian (la
        /// cuenta atrás de la fase siguiente) y lo que asigna la comprobación del requisito de esa fase.
        /// </summary>
        [Test]
        public void TheModelRecomposesEachMinuteAllocatingOnlyTheTextsThatChange()
        {
            NaturalLink();
            OpeningState s = State;
            var model = new OpeningModel();
            model.Refresh(_game);
            _game.Context.Counters.Set(LogisticsCounters.ConvoysCompleted, 1);
            int measured = 0, conditioned = 0;
            void Hold(int minutes)
            {
                for (int i = 0; i < minutes; i++)
                {
                    Dictionary<string, string> before = PanelTexts.Of(model);
                    Minutes(1);
                    OpeningDefinition next = s.Next;
                    s.ConditionProgress(next, _game.Context);
                    long start = GC.GetAllocatedBytesForCurrentThread();
                    s.ConditionProgress(next, _game.Context);
                    long allowed = GC.GetAllocatedBytesForCurrentThread() - start;
                    start = GC.GetAllocatedBytesForCurrentThread();
                    model.Refresh(_game);
                    long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
                    Dictionary<string, string> now = PanelTexts.Of(model);
                    Assert.AreEqual(before.Count, now.Count);
                    foreach (KeyValuePair<string, string> kv in now)
                    {
                        string was = before[kv.Key];
                        if (was == kv.Value) Assert.AreSame(was, kv.Value, "Minuto " + Now + " " + kv.Key);
                        else allowed += SizeOf(kv.Value);
                    }

                    Assert.AreNotEqual(before[".NextText"], now[".NextText"], "La cuenta atrás cambia cada minuto.");
                    Assert.LessOrEqual(bytes, allowed, "Minuto " + Now + ": " + bytes + " B");
                    if (next != null && next.Conditions.Count > 0) conditioned++;
                    measured++;
                }
            }

            Hold(30);
            Minutes((int)(s.LinkedAt + 760 - Now));
            Assert.AreEqual(1, s.Stage);
            model.Refresh(_game);
            Hold(30);
            Assert.AreEqual(60, measured);
            Assert.AreEqual(30, conditioned, "En el relevo, la fase siguiente espera sus convoyes.");
        }

        private static long SizeOf(string s) => Math.Max(24, (22 + 2 * s.Length + 7) / 8 * 8);

        /// <summary>Los textos del panel como los componía antes de la 0.0.91, concatenando, con las rutas de <see cref="PanelTexts"/>.</summary>
        private Dictionary<string, string> AsBefore()
        {
            var x = new Dictionary<string, string>();
            OpeningState s = State;
            long now = Now;
            long origin = _game.Context.Calendar.Start.TotalSeconds / 60;
            OpeningCatalog plan = s.Plan;
            int total = plan.Stages.Count;
            if (!s.Linked)
            {
                x[".HeaderText"] = plan.Plan.Name + " · PENDIENTE DEL ENLACE CON LOS SECTORES";
                x[".SupportText"] = "AL ENLAZAR, LA RESERVA DEL ALTO MANDO CUBRE: " + plan.Stages[0].Legend + ".";
                x[".NextText"] = "EL PLAN ENTRA EN VIGOR CON EL CENTRO DE CONTROL DE RUTAS Y EL ENLACE CON LAS GUARNICIONES DEL PERÍMETRO.";
            }
            else
            {
                OpeningDefinition current = s.Current;
                x[".HeaderText"] = plan.Plan.Name + " · FASE " + (s.Stage + 1).ToString(CultureInfo.InvariantCulture) + "/" + total.ToString(CultureInfo.InvariantCulture)
                    + " " + (current != null ? current.Name : string.Empty);
                x[".SupportText"] = s.InForce && current != null && current.Effects.Count > 0
                    ? "APOYO DE LA RESERVA: " + current.Legend + "."
                    : "SIN APOYO DE LA RESERVA: CONSUMO DE LOS PUESTOS Y PRESIÓN SOBRE LOS ACCESOS DE PLENA CAMPAÑA.";
                OpeningDefinition next = s.Next;
                if (next == null)
                {
                    x[".NextText"] = "PLAN CONCLUIDO " + RearPersonnelState.When(s.StageSince) + ", " + OpeningModel.Elapsed(s.StageSince - s.LinkedAt) + " DESPUÉS DEL ENLACE.";
                }
                else
                {
                    long at = s.DueAt(next);
                    double requirement = s.ConditionProgress(next, _game.Context);
                    string text = "SIGUIENTE: " + next.Name + " DESDE " + RearPersonnelState.When(at);
                    text += now < at ? " (EN " + OpeningModel.Elapsed(at - now) + ")" : " (VENCIDA)";
                    if (next.Conditions.Count > 0) text += " CON " + next.Requirement + " (" + (Math.Max(0, Math.Min(1, requirement)) * 100).ToString("0", CultureInfo.InvariantCulture) + " %)";
                    text += ". " + (next.Effects.Count > 0 ? "EL APOYO QUEDA EN " + next.Legend : "LA RESERVA SE RETIRA DEL PERÍMETRO") + ".";
                    x[".NextText"] = text;
                }
            }

            for (int i = 0; i < total; i++)
            {
                OpeningDefinition d = plan.Stages[i];
                string mark = !s.Linked ? "·" : i < s.Stage ? "✓" : i == s.Stage ? "▶" : "·";
                string when = s.Linked ? "DESDE " + RearPersonnelState.When(s.DueAt(d)) : "ENLACE + " + OpeningModel.Elapsed(d.After);
                x[".Stages[" + i + "]"] = mark + " " + d.Name + " · " + when + " · " + (d.Effects.Count > 0 ? d.Legend : "SIN APOYO") + (d.Conditions.Count > 0 ? " · CON " + d.Requirement : string.Empty);
            }

            int reached = 0, onTime = 0;
            for (int i = 0; i < plan.Milestones.Count; i++)
            {
                OpeningDefinition d = plan.Milestones[i];
                long at = s.ReachedAt(i);
                long elapsed = at >= 0 ? at - origin : -1;
                string path = ".Milestones[" + i + "].";
                x[path + "Abbr"] = d.Abbreviation;
                x[path + "Name"] = d.Name;
                x[path + "Description"] = d.Description;
                x[path + "WhenText"] = at >= 0 ? "T+" + OpeningModel.Clock(elapsed) : "—";
                x[path + "WindowText"] = "REF. T+" + OpeningModel.Clock(d.From) + " A T+" + OpeningModel.Clock(d.To);
                if (at >= 0) reached++;
                if (at >= 0 && elapsed <= d.To) onTime++;
            }

            x[".MilestoneSummary"] = "HITOS DE APERTURA " + reached.ToString(CultureInfo.InvariantCulture) + "/" + plan.Milestones.Count.ToString(CultureInfo.InvariantCulture)
                + " · " + onTime.ToString(CultureInfo.InvariantCulture) + " EN PLAZO";
            for (int i = 0; i < s.Journal.Count && i < OpeningModel.MaxJournalRows; i++) x[".Journal[" + i + "]"] = RearPersonnelState.When(s.Journal[i].Key) + " · " + s.Journal[i].Value;
            return x;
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
