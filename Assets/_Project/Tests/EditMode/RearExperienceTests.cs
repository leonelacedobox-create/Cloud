using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy.Personnel;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>
    /// Veteranía del personal de retaguardia (0.0.57): grados por días de oficio, experiencia por hora en el
    /// puesto, ascensos, pericia del oficio y sus efectos sobre desperdicio, consumo y desgaste; reemplazos
    /// bisoños, traslados de titulares, instrucción intensiva, accidentes de servicio y enfermería; selección
    /// del de menos experiencia en bajas y reconversiones; pestaña PERSONAL y guardado.
    /// </summary>
    public sealed class RearExperienceTests
    {
        private GameManager _game;
        private RearPersonnelState _rear;
        private GameCatalog _catalog;
        private ModifierRegistry _mods;
        private int _tps;

        private void Create(ulong seed = GameConfig.DefaultSeed)
        {
            _game?.Dispose();
            _game = GameComposition.CreateGame(TestGames.Config(seed));
            _game.Start();
            _rear = _game.Context.Services.Get<RearPersonnelState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _mods = _game.Context.Modifiers;
            _tps = _game.Config.TicksPerSecond;
            Minutes(1);
        }

        [TearDown]
        public void TearDown()
        {
            _game?.Dispose();
            _game = null;
        }

        // ---------------------------------------------------------------- Utilidades

        private void Minutes(long minutes) => _game.Step(minutes * _tps);

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private TradeRoster Roster(RearTrade t) => _rear.Of(t);

        private double Effect(RearTrade trade, string stat)
        {
            IReadOnlyList<StatModifier> list = _mods.GetSource(Roster(trade).Source);
            for (int i = 0; list != null && i < list.Count; i++) if (list[i].Stat == stat) return list[i].Value;
            return 1;
        }

        /// <summary>Fija por el guardado la experiencia (en días) de los efectivos de un oficio, o de todos.</summary>
        private void SetDays(RearTrade? trade, double days)
        {
            JsonObject state = _rear.CaptureState();
            JsonArray staff = state.GetArray("staff");
            for (int i = 0; i < staff.Count; i++)
            {
                var o = (JsonObject)staff[i];
                if (trade.HasValue && o.GetInt("t") != (int)trade.Value) continue;
                o.Set("x", days * 1440);
            }

            _rear.RestoreState(state, null);
        }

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

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void CatalogDefinesFourGradesInstructionAccidentsAndService()
        {
            GameCatalog c = GameCatalog.Load(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            Assert.IsTrue(c.HasExperience);
            Assert.AreEqual(7, c.Experience.Count);
            CollectionAssert.AreEqual(new[] { "BISOÑO", "TITULAR", "VETERANO", "DECANO" }, Enumerable.Range(0, 4).Select(i => c.GradeOf(i).Name).ToArray());
            CollectionAssert.AreEqual(new[] { 0.0, 7, 45, 120 }, Enumerable.Range(0, 4).Select(i => c.GradeOf(i).FromDays).ToArray());
            Assert.AreEqual(0, c.GradeFor(6.99));
            Assert.AreEqual(1, c.GradeFor(7));
            Assert.AreEqual(1, c.GradeFor(44.99));
            Assert.AreEqual(2, c.GradeFor(45));
            Assert.AreEqual(3, c.GradeFor(400));
            Assert.AreEqual(0.75, c.GradeEfficiency(0), 1e-12);
            Assert.AreEqual(1.0, c.GradeEfficiency(10), 1e-12);
            Assert.AreEqual(1.1, c.GradeEfficiency(60), 1e-12);
            Assert.AreEqual(1.2, c.GradeEfficiency(130), 1e-12);
            Assert.AreEqual(0.06, c.AccidentRate(0), 1e-12);
            Assert.AreEqual(0.03, c.AccidentRate(3.5), 1e-12, "El riesgo baja con los días hasta el del titular.");
            Assert.AreEqual(0, c.AccidentRate(7), 1e-12);
            Assert.AreEqual(0, c.AccidentRate(90), 1e-12);
            Assert.AreEqual(2.0, c.Instruction.LearnRate, 1e-12);
            Assert.AreEqual(0.2, c.Instruction.TutorCost, 1e-12);
            Assert.AreEqual(0.5, c.Instruction.AccidentFactor, 1e-12);
            Assert.AreEqual(24, c.Accidents.InjuryHoursMin);
            Assert.AreEqual(72, c.Accidents.InjuryHoursMax);
            Assert.AreEqual(0.1, c.Accidents.Severe, 1e-12);
            Assert.AreEqual(10, c.Service.InitialMinDays, 1e-12);
            Assert.AreEqual(30, c.Service.InitialMaxDays, 1e-12);
            Assert.AreEqual(10, c.Service.TransferDays, 1e-12);
            Assert.AreEqual(2, c.Service.TransferDelay);
            Assert.AreEqual(2, c.Service.TransferQuota);
            Assert.AreEqual(0.25, c.Service.RetainShare, 1e-12);
            foreach (TradeDefinition t in c.Trades)
            {
                Assert.IsNotEmpty(t.Proficiency, t.Id);
                var effects = new HashSet<string>(t.Effects.Select(e => e.Stat));
                foreach (TradeEffect p in t.Proficiency)
                {
                    Assert.AreEqual(TradeEffectKind.Factor, p.Kind);
                    Assert.IsFalse(effects.Contains(p.Stat), t.Id + ": " + p.Stat);
                    Assert.IsTrue(StatKeys.IsKnown(p.Stat), p.Stat);
                }
            }

            TradeDefinition arm = c.TradeOf(RearTrade.Armorers);
            Assert.AreEqual(0.9, arm.Proficiency.First(e => e.Stat == "manual.press.yield").AtZero, 1e-12);
            Assert.AreEqual(0.85, arm.Proficiency.First(e => e.Stat == "ind.wear").AtMax, 1e-12);
        }

        [Test]
        public void ValidatorRejectsBrokenExperience()
        {
            StringAssert.Contains("los días de los grados suben", Rejects("experience", e => Entry(e, "exp.veteran").Set("fromDays", 5)));
            StringAssert.Contains("el primer grado tiene que regir desde 0", Rejects("experience", e => Entry(e, "exp.green").Set("fromDays", 1)));
            StringAssert.Contains("el titular rinde 1", Rejects("experience", e => Entry(e, "exp.regular").Set("efficiency", 1.05)));
            StringAssert.Contains("el rendimiento de los grados sube", Rejects("experience", e => Entry(e, "exp.senior").Set("efficiency", 1.05)));
            StringAssert.Contains("falta la instrucción", Rejects("experience", e => Entry(e, "exp.instruction").Set("kind", "Service")));
            StringAssert.Contains("la dotación inicial tiene que quedar entera", Rejects("experience", e => Entry(e, "exp.service").Set("initialMaxDays", 60)));
            StringAssert.Contains("horas de enfermería no válidas", Rejects("experience", e => Entry(e, "exp.accidents").Set("injuryHoursMax", 12)));
            StringAssert.Contains("la pericia sobre", Rejects("trades", e => ((JsonObject)Entry(e, "trd.drivers").GetArray("proficiency")[0]).Set("atZero", 0.9)));
            StringAssert.Contains("estadística repetida", Rejects("trades", e => ((JsonObject)Entry(e, "trd.armorers").GetArray("proficiency")[0]).Set("stat", "manual.speed")));
        }

        // ---------------------------------------------------------------- Dotación inicial y experiencia

        [Test]
        public void TheInitialEstablishmentIsAllRegularsAndGainsAnHourPerHourOnDuty()
        {
            Create();
            Assert.IsTrue(_rear.HasExperience);
            Assert.AreEqual(30, _rear.HeadsOfGrade(1), "Todos titulares: la pericia de partida es neutra.");
            Assert.AreEqual(1, _rear.OverallProficiency, 1e-12);
            foreach (TradeRoster r in _rear.Rosters)
            {
                Assert.IsFalse(_mods.HasSource(r.Source), r.Definition.Id);
                Assert.AreEqual(1, r.Proficiency, 1e-12);
            }

            foreach (RearStaffMember m in _rear.Staff)
            {
                Assert.AreEqual(1, m.Grade);
                Assert.GreaterOrEqual(m.ExperienceDays, 10);
                Assert.Less(m.ExperienceDays, 30);
                Assert.AreEqual(-m.Since, m.Experience, 1e-9, "La antigüedad en el oficio es la experiencia de partida.");
            }

            double[] before = _rear.Staff.Select(m => m.Experience).ToArray();
            Minutes(120);
            double[] after = _rear.Staff.Select(m => m.Experience).ToArray();
            for (int i = 0; i < before.Length; i++) Assert.AreEqual(120, after[i] - before[i], 1e-9, "Dos horas en su puesto con ración completa.");

            Minutes(1440);
            StringAssert.Contains("VETERANÍA: 0 BIS, 30 TIT, 0 VET, 0 DEC; PERICIA 100 %.", _rear.Reports[0].Text);
            Assert.AreEqual(30, _rear.Reports[0].Grades[1]);
        }

        [Test]
        public void RegularsBecomeVeteransAndTheTradeWastesAndWearsLess()
        {
            Create();
            SetDays(RearTrade.Armorers, 45 - 90 / 1440.0);
            TradeRoster arm = Roster(RearTrade.Armorers);
            Assert.AreEqual(6, arm.Grades[1]);
            Minutes(130);
            Assert.AreEqual(6, arm.Grades[2], "Con 45 días en el oficio pasan a veteranos.");
            Assert.AreEqual(6, arm.TotalPromotions);
            Assert.AreEqual(6, _rear.TotalPromotions);
            Assert.IsNotNull(_game.Log.FindLatestContaining("PASA A VETERANO CON 45 DÍAS EN EL OFICIO"));
            Assert.AreEqual(1.1, arm.Proficiency, 1e-12);
            Assert.AreEqual(6.6, arm.Effective, 1e-9);
            Assert.AreEqual(1 + 0.15 * 0.6 / 6, Effect(RearTrade.Armorers, "manual.speed"), 1e-9, "El veterano rinde más: cadencia por encima de la plantilla.");
            Assert.AreEqual(1 + 0.05 * 0.5, Effect(RearTrade.Armorers, "manual.press.yield"), 1e-9);
            Assert.AreEqual(1 + 0.04 * 0.5, Effect(RearTrade.Armorers, "manual.scrap.yield"), 1e-9);
            Assert.AreEqual(1 - 0.15 * 0.5, Effect(RearTrade.Armorers, "ind.wear"), 1e-9, "Menos desgaste de maquinaria.");
            RearStaffMember m = _rear.Staff.First(s => s.Trade == RearTrade.Armorers);
            Assert.AreEqual(120 - m.ExperienceDays, _rear.DaysToNextGrade(m), 1e-9);

            SetDays(RearTrade.Armorers, 130);
            m = _rear.Staff.First(s => s.Trade == RearTrade.Armorers);
            Assert.AreEqual(6, arm.Grades[3]);
            Assert.AreEqual(1.05, Effect(RearTrade.Armorers, "manual.press.yield"), 1e-9, "Todos decanos: el extremo del catálogo.");
            Assert.AreEqual(0.85, Effect(RearTrade.Armorers, "ind.wear"), 1e-9);
            Assert.AreEqual(-1, _rear.DaysToNextGrade(m));
        }

        [Test]
        public void ReplacementsArriveGreenAndIntensiveInstructionDoublesTheirLearning()
        {
            Create();
            Assert.AreEqual(RearResult.Ok, Run(new RequestRearStaffCommand(RearTrade.Armorers, 2)).Result);
            StringAssert.Contains("REEMPLAZO SIN EXPERIENCIA", _game.Log.FindLatestContaining("PETICIÓN 1 AL ALTO MANDO").Message);
            Minutes(24 * 60 + 1);
            TradeRoster arm = Roster(RearTrade.Armorers);
            RearStaffMember[] greens = _rear.Staff.Where(m => m.Origin == RearOrigin.Request).ToArray();
            Assert.AreEqual(2, greens.Length);
            foreach (RearStaffMember g in greens) Assert.AreEqual(0, g.Grade);
            Assert.IsNotNull(_game.Log.FindLatestContaining("(PETICIÓN 1, REEMPLAZO SIN EXPERIENCIA)"));
            Assert.AreEqual(2, arm.Greens);
            Assert.AreEqual(6, arm.Tutors);
            Assert.AreEqual(7.5 / 8, arm.Proficiency, 1e-12);
            Assert.AreEqual(1 + 0.15 * 1.5 / 6, Effect(RearTrade.Armorers, "manual.speed"), 1e-9, "Dos bisoños rinden 1,5 armeros.");
            Assert.AreEqual(1 - 0.1 * 0.25, Effect(RearTrade.Armorers, "manual.press.yield"), 1e-9, "Más desperdicio en la prensa manual.");
            Assert.AreEqual(1 + 0.25 * 0.25, Effect(RearTrade.Armorers, "ind.wear"), 1e-9);

            Assert.AreEqual(RearResult.Ok, Run(new SetTradeInstructionCommand(RearTrade.Armorers, true)).Result);
            Assert.AreEqual(RearResult.Unchanged, Run(new SetTradeInstructionCommand(RearTrade.Armorers, true)).Result);
            Assert.IsTrue(arm.Instructing);
            Assert.AreEqual(1, arm.Coverage, 1e-12, "Un instructor basta para tres bisoños.");
            Assert.AreEqual(5.8 + 1.5, arm.Effective, 1e-9, "El instructor rinde un 20 % menos.");
            Assert.AreEqual(1 + 0.15 * 1.3 / 6, Effect(RearTrade.Armorers, "manual.speed"), 1e-9);
            Assert.IsNotNull(_game.Log.FindLatestContaining("INSTRUCCIÓN INTENSIVA EN ARMEROS: 2 BISOÑOS"));

            double[] before = greens.Select(g => g.Experience).ToArray();
            double tutor = _rear.Staff.First(m => m.Trade == RearTrade.Armorers && m.Origin == RearOrigin.Initial).Experience;
            Minutes(180);
            for (int i = 0; i < greens.Length; i++) Assert.AreEqual(360, greens[i].Experience - before[i], 1e-9, "Con instrucción, dos horas de oficio por hora.");
            Assert.AreEqual(180, _rear.Staff.First(m => m.Trade == RearTrade.Armorers && m.Origin == RearOrigin.Initial).Experience - tutor, 1e-9);

            Assert.AreEqual(RearResult.Ok, Run(new SetTradeInstructionCommand(RearTrade.Armorers, false)).Result);
            Assert.IsFalse(arm.Instructing);
            Assert.AreEqual(7.5, arm.Effective, 1e-9);
            before = greens.Select(g => g.Experience).ToArray();
            Minutes(60);
            for (int i = 0; i < greens.Length; i++) Assert.AreEqual(60, greens[i].Experience - before[i], 1e-9);

            Assert.AreEqual(RearResult.Ok, Run(new SetTradeInstructionCommand(RearTrade.Armorers, true)).Result);
            Minutes(84 * 60);
            foreach (RearStaffMember g in greens) Assert.AreEqual(1, g.Grade, "Siete días de oficio en menos de cuatro de calendario.");
            Assert.IsNotNull(_game.Log.FindLatestContaining("PASA A TITULAR"));
            Assert.IsFalse(arm.Instructing, "Sin bisoños no hay a quién instruir: los titulares vuelven a jornada completa.");
            Assert.AreEqual(8, arm.Effective, 1e-9);
            Assert.AreEqual(1 + 0.15 * 2 / 6, Effect(RearTrade.Armorers, "manual.speed"), 1e-9);
            Assert.AreEqual(1, Effect(RearTrade.Armorers, "manual.press.yield"), 1e-12);
        }

        [Test]
        public void GreensSufferServiceAccidentsAndTheInfirmaryReleasesThem()
        {
            Create();
            SetDays(null, 0);
            Assert.AreEqual(30, _rear.HeadsOfGrade(0));
            Assert.AreEqual(0.75, _rear.OverallProficiency, 1e-12);
            Assert.AreEqual(0.6 + 0.4 * 0.75, Effect(RearTrade.Armorers, "manual.speed"), 1e-9);
            Assert.AreEqual(0.9, Effect(RearTrade.Armorers, "manual.press.yield"), 1e-9, "Todos bisoños: el extremo bajo del catálogo.");
            Assert.AreEqual(1.25, Effect(RearTrade.Armorers, "ind.wear"), 1e-9);
            Assert.AreEqual(1.12, Effect(RearTrade.Drivers, "log.fuel.use"), 1e-9);
            Assert.AreEqual(0.8, Effect(RearTrade.RadioOperators, "log.radio.warning"), 1e-9);

            Minutes(3 * 1440);
            Assert.Greater(_rear.TotalAccidents, 0);
            Assert.AreEqual(_rear.TotalAccidents, _rear.Rosters.Sum(r => r.TotalAccidents));
            Assert.AreEqual(_rear.TotalEvacuated, _rear.Rosters.Sum(r => r.TotalEvacuated));
            Assert.AreEqual(30 - _rear.TotalEvacuated, _rear.Heads, "Solo los evacuados causan baja.");
            Assert.IsNotNull(_game.Log.FindLatestContaining("ACCIDENTE DE SERVICIO EN "));
            long now = _rear.Now;
            foreach (TradeRoster r in _rear.Rosters)
            {
                int injured = _rear.Staff.Count(m => m.Trade == r.Trade && m.Injured(now) && !m.InTraining(now));
                Assert.AreEqual(injured, r.Injured);
                Assert.AreEqual(r.Present - r.Training - r.Injured, r.OnDuty, "En enfermería no está en su puesto.");
            }

            Assert.IsTrue(_rear.Reports.Any(p => p.Text.Contains("ACCIDENTE")), "El parte diario cuenta los accidentes.");
            Assert.AreEqual(_rear.TotalAccidents, _rear.Reports.Sum(p => p.Accidents) + _rear.DayAccidents);

            // Los accidentes golpean la moral de la retaguardia (0.0.58) y con ella el aprendizaje: doce días en lugar de diez.
            Minutes(9 * 1440);
            Assert.AreEqual(0, _rear.InInfirmary, "Nadie pasa más de 72 h en enfermería y sin bisoños no hay accidentes nuevos.");
            Assert.IsNotNull(_game.Log.FindLatestContaining("ALTA DE ENFERMERÍA"));
            Assert.AreEqual(0, _rear.HeadsOfGrade(0), "Doce días después todos son titulares.");
            Assert.GreaterOrEqual(_rear.TotalPromotions, _rear.Heads);
            int accidents = _rear.TotalAccidents;
            Minutes(1440);
            Assert.AreEqual(accidents, _rear.TotalAccidents, "El titular no sufre accidentes de servicio.");
        }

        [Test]
        public void TransfersArriveAsRegularsLaterAndCountDoubleInTheQuota()
        {
            Create();
            RequestRearStaffCommand t = Run(new RequestRearStaffCommand(RearTrade.Drivers, 1, true));
            Assert.AreEqual(RearResult.Ok, t.Result);
            Assert.AreEqual(2, RearPersonnelActions.QuotaLeft(_rear));
            RearRequest q = _rear.Requests[0];
            Assert.IsTrue(q.Seasoned);
            Assert.AreEqual(24 * 60, q.ArrivesAt - q.RequestedAt, "Tardan el doble que un reemplazo.");
            StringAssert.Contains("TRASLADO DE TITULARES DE OTRA UNIDAD", _game.Log.FindLatestContaining("PETICIÓN 1 AL ALTO MANDO").Message);
            Assert.AreEqual(RearResult.NoQuota, Run(new RequestRearStaffCommand(RearTrade.Engineers, 2, true)).Result);
            Assert.AreEqual(RearResult.Ok, Run(new RequestRearStaffCommand(RearTrade.Engineers, 1, true)).Result);
            Assert.AreEqual(0, RearPersonnelActions.QuotaLeft(_rear));
            Assert.AreEqual(RearResult.NoQuota, Run(new RequestRearStaffCommand(RearTrade.Salvage, 1)).Result);

            Minutes(12 * 60 + 1);
            Assert.AreEqual(8, Roster(RearTrade.Drivers).Present, "A las 12 h un reemplazo ya estaría; el traslado no.");
            Minutes(12 * 60);
            Assert.AreEqual(9, Roster(RearTrade.Drivers).Present);
            RearStaffMember d = _rear.Staff.Single(m => m.Origin == RearOrigin.Transfer);
            Assert.AreEqual(1, d.Grade);
            Assert.AreEqual(10, d.ExperienceDays, 0.05);
            Assert.AreEqual("TRASLADADO DE OTRA UNIDAD", _rear.OriginName(d.Origin));
            Assert.IsNotNull(_game.Log.FindLatestContaining("TRASLADO DE OTRA UNIDAD CON 10 DÍAS DE OFICIO"));
            Assert.AreEqual(1 + 0.06 * 1 / 8, Effect(RearTrade.Drivers, "log.speed"), 1e-9, "Rinde como titular desde que llega.");
            Assert.AreEqual(1, Effect(RearTrade.Drivers, "log.fuel.use"), 1e-12);
        }

        [Test]
        public void DischargesAndRetrainingTakeTheLeastExperiencedAndRetrainingKeepsAQuarter()
        {
            Create();
            Run(new RequestRearStaffCommand(RearTrade.Armorers, 1));
            Minutes(24 * 60 + 1);
            RearStaffMember green = _rear.Staff.Single(m => m.Origin == RearOrigin.Request);
            Assert.AreEqual(RearResult.Ok, Run(new DischargeRearStaffCommand(RearTrade.Armorers)).Result);
            Assert.IsFalse(_rear.Staff.Contains(green), "Causa baja el bisoño, no un titular.");
            StringAssert.Contains(green.Name + ", ARMERO BISOÑO CON", _game.Log.FindLatestContaining("BAJA EN LA PLANTILLA").Message);

            RearStaffMember least = _rear.Staff.Where(m => m.Trade == RearTrade.Drivers).OrderBy(m => m.Experience).First();
            double experience = least.Experience;
            Assert.AreEqual(RearResult.Ok, Run(new RetrainRearStaffCommand(RearTrade.Drivers, RearTrade.Salvage)).Result);
            Assert.AreEqual(RearTrade.Salvage, least.Trade);
            Assert.AreEqual(experience * 0.25, least.Experience, 1e-9);
            Assert.AreEqual(_catalog.GradeFor(least.ExperienceDays), least.Grade);
            StringAssert.Contains("SE INCORPORA COMO " + _rear.GradeName(least.Grade), _game.Log.FindLatestContaining("RECONVERSIÓN: " + least.Name).Message);
            Minutes(180);
            Assert.AreEqual(experience * 0.25, least.Experience, 1e-9, "En instrucción de reconversión no gana experiencia.");
        }

        // ---------------------------------------------------------------- Pestaña PERSONAL

        [Test]
        public void ThePersonnelTabShowsVeterancyInstructionAndTransfers()
        {
            Create();
            var cc = new CommandCenterModel();
            cc.Tabs.Refresh(null);
            Assert.IsTrue(cc.Tabs.Select(CommandTab.Personnel));
            cc.RefreshSlow(_game, null, null);
            PersonnelModel p = cc.Personnel;
            Assert.IsTrue(p.HasExperience);
            Assert.AreEqual("VETERANÍA: 0 BISOÑOS · 30 TITULARES · 0 VETERANOS · 0 DECANOS · PERICIA MEDIA 100 %", p.VeteranSummary);
            StringAssert.StartsWith("ACCIDENTES DE SERVICIO: 0 · 0 EN ENFERMERÍA · 0 ASCENSOS", p.ServiceSummary);
            Assert.AreEqual(0, p.ServiceLevel);
            PersonnelTradeRow arm = p.Trades[0];
            Assert.AreEqual("0 BIS · 6 TIT · 0 VET · 0 DEC · PERICIA 100 %", arm.VeteranText);
            Assert.AreEqual("PERICIA NEUTRA: TODOS TITULARES", arm.ProficiencyText);
            StringAssert.Contains("TODOS BISOÑOS: RENDIMIENTO DE PRENSA MANUAL −10 %", arm.ProficiencyRange);
            StringAssert.Contains("TODOS DECANOS: RENDIMIENTO DE PRENSA MANUAL +5 %", arm.ProficiencyRange);
            StringAssert.StartsWith("PRÓXIMO ASCENSO: ", arm.NextPromotion);
            StringAssert.Contains(" A VETERANO EN ", arm.NextPromotion);
            Assert.AreEqual("INSTRUCCIÓN INTENSIVA", arm.InstructionLabel);
            Assert.IsTrue(arm.CanRequestSeasoned);
            Assert.AreEqual("PEDIR TITULAR (48 H, 2 DE CUPO)", arm.SeasonedText);
            StringAssert.StartsWith("TITULAR · ", p.Staff[0].GradeText);
            StringAssert.Contains(" DÍAS DE OFICIO · VETERANO EN ", p.Staff[0].GradeText);
            Assert.GreaterOrEqual(_rear.Staff.First(m => m.Serial == p.Staff[0].Serial).Experience, _rear.Staff.Where(m => m.Trade == RearTrade.Armorers).Max(m => m.Experience),
                "La filiación de cada oficio va de más a menos experiencia.");

            Assert.IsNotNull(PersonnelModel.ToggleInstruction(_game, arm));
            Assert.IsNotNull(PersonnelModel.RequestSeasoned(_game, p.Trades[2]));
            Assert.IsNotNull(PersonnelModel.Request(_game, arm));
            Minutes(1);
            cc.RefreshSlow(_game, null, null);
            arm = p.Trades[0];
            Assert.IsTrue(arm.Instruction);
            Assert.AreEqual("FIN DE LA INSTRUCCIÓN", arm.InstructionLabel);
            Assert.AreEqual("INSTRUCCIÓN ORDENADA: SIN BISOÑOS EN SU PUESTO", arm.InstructionText);
            Assert.AreEqual(2, p.Requests.Count);
            Assert.IsTrue(p.Requests.Any(r => r.Text.EndsWith(" · TRASLADO DE TITULARES", StringComparison.Ordinal)));
            Assert.IsTrue(p.Requests.Any(r => r.Text.EndsWith(" · REEMPLAZO SIN EXPERIENCIA", StringComparison.Ordinal)));
            Assert.IsFalse(p.Trades[2].CanRequestSeasoned, "Quedan 1 de 4 plazas: un traslado cuenta 2.");
            StringAssert.StartsWith("TITULAR: CUPO DE INCORPORACIONES", p.Trades[2].SeasonedText);

            Minutes(24 * 60);
            cc.RefreshSlow(_game, null, null);
            arm = p.Trades[0];
            Assert.AreEqual("1 BIS · 6 TIT · 0 VET · 0 DEC · PERICIA 96 %", arm.VeteranText);
            StringAssert.StartsWith("INSTRUCCIÓN EN CURSO: 1 BISOÑO, 1 INSTRUCTORES (COBERTURA 100 %)", arm.InstructionText);
            StringAssert.Contains("RENDIMIENTO DE PRENSA MANUAL", arm.ProficiencyText);
            Assert.AreEqual(1, p.ServiceLevel, "Hay bisoños en la base.");
            PersonnelStaffRow green = p.Staff.First(s => s.Grade == 0);
            StringAssert.StartsWith("BISOÑO · ", green.GradeText);
            StringAssert.Contains(" · TITULAR EN ", green.GradeText);
        }

        // ---------------------------------------------------------------- Guardado

        [Test]
        public void SaveAndLoadKeepExperienceInjuriesAndInstructionAndEvolveIdentically()
        {
            Create();
            SetDays(RearTrade.Salvage, 0);
            Run(new RequestRearStaffCommand(RearTrade.Armorers, 2));
            Run(new SetTradeInstructionCommand(RearTrade.Salvage, true));
            Minutes(2 * 1440);
            Run(new RequestRearStaffCommand(RearTrade.Drivers, 1, true));
            Assert.IsTrue(_rear.Requests.Any(r => r.Seasoned));

            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
            try
            {
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                RearPersonnelState copy = load.Game.Context.Services.Get<RearPersonnelState>();
                CollectionAssert.AreEqual(_rear.Staff.Select(m => m.Experience).ToArray(), copy.Staff.Select(m => m.Experience).ToArray());
                CollectionAssert.AreEqual(_rear.Staff.Select(m => m.Grade).ToArray(), copy.Staff.Select(m => m.Grade).ToArray());
                CollectionAssert.AreEqual(_rear.Staff.Select(m => m.InjuredUntil).ToArray(), copy.Staff.Select(m => m.InjuredUntil).ToArray());
                Assert.IsTrue(copy.Of(RearTrade.Salvage).Instruction);
                Assert.IsTrue(copy.Requests.Any(r => r.Seasoned));
                Assert.AreEqual(_rear.TotalAccidents, copy.TotalAccidents);
                Assert.AreEqual(_rear.TotalPromotions, copy.TotalPromotions);
                CollectionAssert.AreEqual(_rear.Reports[0].Grades, copy.Reports[0].Grades);
                for (int i = 0; i < _rear.Rosters.Count; i++)
                {
                    CollectionAssert.AreEqual(_mods.GetSource(_rear.Rosters[i].Source).Select(m => m.Value).ToArray(),
                        load.Game.Context.Modifiers.GetSource(copy.Rosters[i].Source).Select(m => m.Value).ToArray());
                }

                _game.Step(5L * 1440 * _tps);
                load.Game.Step(5L * 1440 * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Mismos ascensos y accidentes tras la carga.");
                Assert.AreEqual(_rear.TotalAccidents, copy.TotalAccidents);
                Assert.AreEqual(_rear.Reports[0].Text, copy.Reports[0].Text);
            }
            finally
            {
                load.Game.Dispose();
            }
        }

        [Test]
        public void ASaveFromBeforeVeterancyDerivesExperienceFromTimeInTheTrade()
        {
            Create();
            Minutes(300);
            JsonObject state = _rear.CaptureState();
            JsonArray staff = state.GetArray("staff");
            for (int i = 0; i < staff.Count; i++)
            {
                ((JsonObject)staff[i]).Remove("x");
                ((JsonObject)staff[i]).Remove("inj");
            }

            _rear.RestoreState(state, null);
            Assert.AreEqual(30, _rear.Heads);
            foreach (RearStaffMember m in _rear.Staff)
            {
                Assert.AreEqual(_rear.Now - m.Since, m.Experience, 1e-9);
                Assert.AreEqual(1, m.Grade);
                Assert.AreEqual(-1, m.InjuredUntil);
            }

            foreach (TradeRoster r in _rear.Rosters) Assert.IsFalse(_mods.HasSource(r.Source));
        }
    }
}
