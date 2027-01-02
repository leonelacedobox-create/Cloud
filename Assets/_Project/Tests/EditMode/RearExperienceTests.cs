using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Morale;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy.Personnel;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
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

        [Test]
        public void ThePersonnelTabWritesAsBeforeAndKeepsWhatItSays()
        {
            // 0.0.95: al recomponer, la pestaña reutiliza sus filas y compone sus textos. Dice lo mismo que una recién
            // creada y que la concatenación de antes, y lo que no cambia sigue siendo la misma cadena.
            Create();
            var model = new PersonnelModel();
            Dictionary<string, string> before = null;
            int kept = 0, changed = 0, checks = 0;
            void Check(string where)
            {
                model.Refresh(_game);
                var fresh = new PersonnelModel();
                fresh.Refresh(_game);
                Dictionary<string, string> now = PanelTexts.Of(model);
                PanelTexts.AreEqual(PanelTexts.Of(fresh), now, where);
                Assert.AreEqual(fresh.Shape(), model.Shape(), where);
                Assert.AreSame(model.Shape(), model.Shape(), where);
                PersonnelAsBefore(model, where);
                MoraleAsBefore(model.Morale, where);
                PanelTexts.Kept(before, now, where, ref kept, ref changed);
                before = now;
                checks++;
            }

            void Watch(int minutes, int every, string what)
            {
                for (int m = 1; m <= minutes; m++)
                {
                    Minutes(1);
                    if (m % every == 0) Check(what + ", minuto " + m);
                }
            }

            Check("inicio");
            Watch(30, 1, "en reposo");
            Assert.IsNotNull(PersonnelModel.ToggleInstruction(_game, model.Trades[0]));
            Assert.IsNotNull(PersonnelModel.RequestSeasoned(_game, model.Trades[2]));
            Assert.IsNotNull(PersonnelModel.Request(_game, model.Trades[0]));
            Assert.IsNotNull(PersonnelModel.TogglePriority(_game, model.Trades[1]));
            Watch(3 * 1440, 5, "instrucción y peticiones");
            Assert.IsTrue(model.Staff.Any(r => r.Grade == 0), "Llegan bisoños.");
            Assert.IsNotNull(PersonnelModel.SetOrder(_game, GameCatalog.ExtraRationOrder));
            Assert.IsNotNull(PersonnelModel.Discharge(_game, model.Trades[3]));
            Assert.IsNotNull(PersonnelModel.Retrain(_game, model.Trades[1].Trade, model.Trades[4].Trade));
            Assert.IsNotNull(PersonnelModel.Request(_game, model.Trades[4]));
            Minutes(1);
            Check("órdenes");
            if (model.Requests.Count > 0) Assert.IsNotNull(PersonnelModel.Cancel(_game, model.Requests[model.Requests.Count - 1]));
            Watch(60, 1, "cancelada");
            _rear.Economy.Base.SetAmount(_rear.Rations, 0);
            Watch(2 * 1440, 7, "sin raciones");
            StringAssert.Contains("COMIDAS INCOMPLETAS", model.Totals, "Faltan raciones.");

            // Un sector con la moral tocada se queda sin escuadras: su fila vuelve a la de un sector sin nadie, y las
            // escuadras que llegan a Base Central salen de la lista.
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            unlocks.GrantSilently(RouteNetworkState.Unlock);
            unlocks.GrantSilently(PerimeterState.Unlock);
            _mods.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, 0) });
            _mods.SetSource("test.morale", new[] { new StatModifier(StatKeys.Morale, ModifierKind.Add, -40) });
            Watch(10 * 60, 10, "moral castigada");
            Assert.IsTrue(_game.Context.Services.Get<PerimeterState>().Active, "Enlace del perímetro.");
            MoraleSectorRow shaken = model.Morale.Sectors.FirstOrDefault(r => !r.Fallen && r.Level != (int)MoraleLevel.Steady && r.Lowest.Length > 0);
            Assert.IsNotNull(shaken, "Sin raciones, algún sector tiene la moral tocada.");
            PerimeterState perimeter = _game.Context.Services.Get<PerimeterState>();
            FrontSector sector = perimeter.Sectors.First(f => f.Sector.Id == shaken.Id);
            foreach (Squad q in sector.Squads.ToArray()) Assert.AreEqual(GarrisonResult.Done, Run(new WithdrawSquadCommand(q.Id)).Result);
            Minutes(1);
            Check("repliegue");
            Assert.AreEqual((int)MoraleLevel.Steady, shaken.Level);
            Assert.AreEqual(string.Empty, shaken.Lowest);
            StringAssert.Contains("SIN ESCUADRAS", shaken.Text);
            int squads = model.Morale.Squads.Count;
            foreach (FrontSector f in perimeter.Sectors.Skip(1))
                foreach (Squad q in f.Squads.Where(MoraleState.Counts).ToArray()) Run(new WithdrawSquadCommand(q.Id));
            Minutes(1);
            Check("repliegue general");
            Assert.Less(model.Morale.Squads.Count, squads, "Las escuadras que se repliegan salen de la lista.");
            Watch(12 * 60, 10, "repliegue");
            _mods.SetSource("test.morale", Array.Empty<StatModifier>());

            // La misma pestaña con otras partidas: con otros efectos de los armeros, sin veteranía, y de vuelta
            // a la primera de ellas. Las filas que se reutilizan quedan como las de una pestaña nueva.
            GameManager other = Load(src =>
            {
                src.Set(CatalogDocuments.Trades, src.Get(CatalogDocuments.Trades).Replace("\"atMax\": 1.15", "\"atMax\": 1.25").Replace("\"atMax\": 1.05", "\"atMax\": 1.08"));
            });
            GameManager plain = Load(src =>
            {
                JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Experience));
                doc.Set("entries", new JsonArray());
                src.Set(CatalogDocuments.Experience, JsonWriter.Write(doc));
            });
            try
            {
                string range = model.Trades[0].RangeText;
                string proficiency = model.Trades[0].ProficiencyRange;
                _game.Dispose();
                Use(other);
                Minutes(1);
                before = null;
                Check("otro catálogo");
                Assert.AreNotEqual(range, model.Trades[0].RangeText, "Otro rango con otro efecto.");
                Assert.AreNotEqual(proficiency, model.Trades[0].ProficiencyRange, "Otra pericia con otro efecto.");
                Watch(30, 3, "otro catálogo");

                Use(plain);
                Minutes(1);
                Assert.IsFalse(_rear.HasExperience);
                before = null;
                Check("sin veteranía");
                Assert.AreEqual(string.Empty, model.Trades[0].VeteranText);
                Assert.AreEqual(string.Empty, model.Staff[0].GradeText);
                Watch(60, 3, "sin veteranía");

                Use(other);
                before = null;
                Check("de vuelta a la veteranía");
                Assert.AreNotEqual(string.Empty, model.Trades[0].ProficiencyRange);
                Watch(30, 3, "de vuelta a la veteranía");
            }
            finally
            {
                _game = null;
                other.Dispose();
                plain.Dispose();
            }

            TestContext.WriteLine(checks + " comprobaciones · conservó " + kept + ", cambió " + changed);
            Assert.Greater(kept, changed, "Lo que dice lo mismo sigue siendo la misma cadena.");
        }

        private static GameManager Load(Action<InMemoryCatalogSource> edit)
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            edit(src);
            GameManager game = GameComposition.CreateGame(TestGames.Config(), null, GameCatalog.Load(src));
            game.Start();
            return game;
        }

        private void Use(GameManager game)
        {
            _game = game;
            _rear = game.Context.Services.Get<RearPersonnelState>();
        }

        /// <summary>Los textos del panel MORAL OPERATIVA tal como se escribían antes de 0.0.95.</summary>
        private void MoraleAsBefore(MoraleModel p, string where)
        {
            MoraleState s = _game.Context.Services.Get<MoraleState>();
            string Percent(double v) => Math.Round(v * 100).ToString(CultureInfo.InvariantCulture) + " %";
            string Factor(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);
            long now = Math.Max(0, s.Now);
            var parts = new List<MoraleFactor>();
            double target = s.RearTargetNow(parts);
            double trend = target - s.RearMorale;
            Assert.AreEqual("MORAL DE LA RETAGUARDIA: " + s.LevelName(s.RearLevel) + " " + MoraleState.Points(s.RearMorale) + " · OBJETIVO " + MoraleState.Points(target)
                + (Math.Abs(trend) < 0.5 ? " · ESTABLE" : trend > 0 ? " · SUBE" : " · BAJA"), p.RearText, where);
            Assert.AreEqual(parts.Count > 0 ? "FACTORES: " + MoraleState.FactorsText(parts, 5) : "SIN FACTORES EN CONTRA NI A FAVOR.", p.RearFactors, where);
            MoraleDefinition e = s.Catalog.MoraleOf(s.RearLevel);
            Assert.AreEqual(e == null ? string.Empty : "OFICIOS: RENDIMIENTO " + Percent(e.Efficiency) + " · ACCIDENTES DE SERVICIO ×" + Factor(e.Accidents) + " · APRENDIZAJE ×" + Factor(e.Learning),
                p.RearEffects, where);
            var levels = new int[5];
            s.CountLevels(levels);
            int worst = (int)MoraleLevel.Steady;
            for (int i = 0; i < levels.Length; i++)
            {
                if (levels[i] <= 0) continue;
                worst = i;
                break;
            }

            double front = s.FrontMorale;
            var sb = new StringBuilder("MORAL DE LAS ESCUADRAS: ");
            sb.Append(front < 0 ? "SIN ESCUADRAS" : "MEDIA " + MoraleState.Points(front));
            for (int i = 0; i < levels.Length; i++) sb.Append(" · ").Append(levels[i]).Append(' ').Append(s.LevelAbbr((MoraleLevel)i));
            MoraleDefinition fe = s.Catalog.MoraleOf((MoraleLevel)worst);
            if (fe != null && worst != (int)MoraleLevel.Steady && front >= 0) sb.Append(". LA MÁS BAJA TIRA AL ").Append(Percent(fe.Fire)).Append(" Y ARRIESGA ×").Append(Factor(fe.Risk));
            Assert.AreEqual(sb.ToString(), p.FrontText, where);
            MoraleDefinition mess = s.Catalog.Mess;
            int ordered = s.MessOrdered;
            Assert.AreEqual(mess == null ? string.Empty
                : "RANCHO CALIENTE AL FRENTE: " + (ordered == 0 ? "SIN ORDENAR" : ordered + (ordered == 1 ? " SECTOR · " : " SECTORES · ") + RearPersonnelState.Amount(s.MessDaily) + " RACIONES DIARIAS")
                  + " A LAS " + Combat.Threat.ThreatState.Clock(mess.Minute) + " · " + MoraleState.Signed(mess.Bonus) + " DE MORAL DURANTE " + mess.Hours.ToString("0", CultureInfo.InvariantCulture) + " H"
                  + (s.Rear != null ? " · EXISTENCIAS " + RearPersonnelState.Amount(s.Rear.Stock) : string.Empty), p.MessText, where);
            MoraleDefinition rm = s.Catalog.RearMorale;
            RationingDefinition extra = s.Catalog.RationOrderOf(GameCatalog.ExtraRationOrder);
            Assert.AreEqual(rm == null || rm.Orders.Count <= GameCatalog.ExtraRationOrder || extra == null ? string.Empty
                : extra.Name + ": " + MoraleState.Signed(rm.Orders[GameCatalog.ExtraRationOrder]) + " DE MORAL A LA RETAGUARDIA A CAMBIO DEL " + Percent(extra.Share)
                  + " DE LA RACIÓN. RACIONADA: " + MoraleState.Signed(rm.Orders.Count > 1 ? rm.Orders[1] : 0) + "; ESTRICTA: " + MoraleState.Signed(rm.Orders.Count > 2 ? rm.Orders[2] : 0) + ".",
                p.ExtraText, where);

            Assert.AreEqual(s.Mess.Count, p.Sectors.Count, where);
            for (int i = 0; i < s.Mess.Count; i++)
            {
                SectorMess m = s.Mess[i];
                Combat.Perimeter.FrontSector f = m.Front;
                MoraleSectorRow row = p.Sectors[i];
                string at = where + " " + f.Callsign;
                Assert.AreEqual("RANCHO CALIENTE: " + (m.Ordered ? "SÍ" : "NO"), row.MessLabel, at);
                double avg = s.SectorMorale(f);
                Combat.Garrison.Squad low = s.Lowest(f);
                int n = f.Squads.Count(MoraleState.Counts);
                string lowest = string.Empty;
                int level = (int)MoraleLevel.Steady;
                if (f.Fallen || avg < 0)
                {
                    Assert.AreEqual(f.Callsign + " · " + (f.Fallen ? "SECTOR CAÍDO" : "SIN ESCUADRAS"), row.Text, at);
                }
                else
                {
                    Assert.AreEqual(f.Callsign + " · MEDIA " + MoraleState.Points(avg) + " " + s.LevelName(s.Catalog.MoraleLevelFor(avg, MoraleLevel.Steady)) + " · " + n + (n == 1 ? " ESCUADRA" : " ESCUADRAS"), row.Text, at);
                    if (low != null)
                    {
                        parts.Clear();
                        s.FrontTarget(low, now, parts);
                        level = (int)low.MoraleLevel;
                        lowest = "MÁS BAJA " + low.Callsign + ": " + s.LevelName(low.MoraleLevel) + " " + MoraleState.Points(low.Morale) + (parts.Count > 0 ? " (" + MoraleState.FactorsText(parts, 3) + ")" : string.Empty);
                    }
                }

                Assert.AreEqual(lowest, row.Lowest, at);
                Assert.AreEqual(level, row.Level, at);
                var t = new StringBuilder();
                t.Append(s.MessMen(f)).Append(" HOMBRES · ").Append(RearPersonnelState.Amount(s.MessCost(f))).Append(" RACIONES DIARIAS");
                if (m.LastServed >= 0) t.Append(" · ÚLTIMO D+").Append(m.LastServed / 1440).Append(' ').Append(Combat.Threat.ThreatState.Clock(m.LastServed)).Append(" (").Append(Percent(m.LastShare)).Append(')');
                Assert.AreEqual(t.ToString(), row.MessText, at);
            }

            List<Combat.Garrison.Squad> squads = s.Perimeter.Sectors.SelectMany(f => f.Squads).Where(MoraleState.Counts).OrderBy(q => q.Morale).ThenBy(q => q.Id).Take(MoraleModel.MaxSquadRows).ToList();
            Assert.AreEqual(squads.Count, p.Squads.Count, where);
            for (int i = 0; i < squads.Count; i++)
            {
                Combat.Garrison.Squad q = squads[i];
                parts.Clear();
                double to = s.FrontTarget(q, now, parts);
                Assert.AreEqual(q.Callsign + " · " + s.LevelName(q.MoraleLevel) + " " + MoraleState.Points(q.Morale) + " → " + MoraleState.Points(to), p.Squads[i].Text, where);
                Assert.AreEqual(parts.Count > 0 ? MoraleState.FactorsText(parts, 4) : "SIN FACTORES", p.Squads[i].Factors, where);
            }

            if (s.Reports.Count > 0) Assert.AreEqual("PARTE DE MORAL D+" + s.Reports[0].Day + " " + Combat.Threat.ThreatState.Clock(s.Reports[0].Minute), p.ReportTitle, where);
            Assert.AreEqual(s.Changes.Count, p.Changes.Count, where);
            for (int i = 0; i < s.Changes.Count; i++)
                Assert.AreEqual("D+" + (s.Changes[i].Minute / 1440) + " " + Combat.Threat.ThreatState.Clock(s.Changes[i].Minute) + " · " + s.Changes[i].Text, p.Changes[i], where);
            Assert.AreEqual("CAMBIOS DE NIVEL " + s.TotalChanges + " · CAÍDAS A BAJA O PEOR " + s.TotalDrops + " · RANCHOS SERVIDOS " + s.TotalMeals
                + " (" + RearPersonnelState.Amount(s.TotalRations) + " RACIONES) · HORAS-ESCUADRA EN MORAL BAJA " + s.LowHours, p.Totals, where);
        }

        /// <summary>Los textos de la pestaña PERSONAL tal como se escribían antes de 0.0.95.</summary>
        private void PersonnelAsBefore(PersonnelModel p, string where)
        {
            RearPersonnelState s = _rear;
            long now = Math.Max(0, s.Now);
            int inbound = s.Inbound, training = s.InTraining, injured = s.InInfirmary;
            bool exp = s.HasExperience;
            string Percent(double v) => Math.Round(v * 100).ToString(CultureInfo.InvariantCulture) + " %";
            string Days1(double d) => (Math.Floor(d * 10) / 10).ToString("0.#", CultureInfo.InvariantCulture);
            string Effects(IReadOnlyList<TradeEffect> effects, double[] values, string none)
            {
                var sb = new StringBuilder();
                for (int k = 0; k < effects.Count && k < values.Length; k++)
                {
                    if (RearPersonnelState.IsNeutral(effects[k], values[k])) continue;
                    if (sb.Length > 0) sb.Append(" · ");
                    sb.Append(StatLabels.DescribeEffect(RearPersonnelState.ModifierOf(effects[k], values[k])));
                }

                return sb.Length > 0 ? sb.ToString() : none;
            }

            string Hours(long minutes)
            {
                minutes = Math.Max(0, minutes);
                return minutes < 60 ? minutes.ToString(CultureInfo.InvariantCulture) + " MIN" : (minutes / 60).ToString(CultureInfo.InvariantCulture) + " H";
            }

            Assert.AreEqual(s.Heads + " EFECTIVOS EN LA BASE" + (training > 0 ? " · " + training + " EN INSTRUCCIÓN" : string.Empty)
                + (injured > 0 ? " · " + injured + " EN ENFERMERÍA" : string.Empty) + (inbound > 0 ? " · " + inbound + " EN CAMINO" : string.Empty), p.Summary, where);
            var vet = new StringBuilder();
            for (int i = 0; i < 4; i++)
            {
                int g = s.HeadsOfGrade(i);
                if (exp) vet.Append(i == 0 ? "VETERANÍA: " : " · ").Append(g).Append(' ').Append(g == 1 ? s.GradeName(i) : s.GradePlural(i));
            }

            Assert.AreEqual(exp ? vet.Append(" · PERICIA MEDIA ").Append(Percent(s.OverallProficiency)).ToString() : string.Empty, p.VeteranSummary, where);
            Assert.AreEqual(exp
                ? "ACCIDENTES DE SERVICIO: " + s.TotalAccidents + (s.TotalEvacuated > 0 ? " (" + s.TotalEvacuated + (s.TotalEvacuated == 1 ? " EVACUADO)" : " EVACUADOS)") : string.Empty)
                  + " · " + injured + " EN ENFERMERÍA · " + s.TotalPromotions + (s.TotalPromotions == 1 ? " ASCENSO" : " ASCENSOS") + " DE VETERANÍA"
                : string.Empty, p.ServiceSummary, where);
            Assert.AreEqual("RACIONES " + RearPersonnelState.Amount(s.Stock) + " · " + RearPersonnelState.Days(s.DaysLeft), p.StockText, where);
            double balance = s.DailyBalance;
            Assert.AreEqual("CONSUMO " + RearPersonnelState.Amount(s.DailyNeed) + " DIARIAS · CUPO " + s.Allotment + " A LAS " + RearPersonnelState.Clock(s.Commissary.AllotmentMinute)
                + " · BALANCE " + (balance >= 0 ? "+" : "−") + RearPersonnelState.Amount(Math.Abs(balance)) + " AL DÍA", p.BalanceText, where);
            Assert.AreEqual("ESTADO DE RACIÓN: " + s.StateName(s.OverallState) + " (MEDIA " + Math.Round(s.OverallFraction * 100).ToString(CultureInfo.InvariantCulture)
                + " % DE RACIÓN EN LAS TRES ÚLTIMAS COMIDAS)", p.StateText, where);
            Assert.AreEqual("INCORPORACIONES QUE ATIENDE HOY EL ALTO MANDO: " + RearPersonnelActions.QuotaLeft(s) + " DE " + s.Commissary.Quota, p.QuotaText, where);
            IReadOnlyList<int> meals = s.Commissary.Meals;
            int next = meals[0];
            for (int i = 0; i < meals.Count; i++)
            {
                if (meals[i] <= (int)(now % 1440)) continue;
                next = meals[i];
                break;
            }

            Assert.AreEqual("PRÓXIMA COMIDA " + RearPersonnelState.Clock(next) + " · " + RearPersonnelState.Amount(s.DailyNeed / meals.Count) + " RACIONES", p.NextMealText, where);

            Assert.AreEqual(s.Rosters.Count, p.Trades.Count, where);
            for (int t = 0; t < s.Rosters.Count; t++)
            {
                TradeRoster r = s.Rosters[t];
                TradeDefinition d = r.Definition;
                PersonnelTradeRow row = p.Trades[t];
                string at = where + " " + d.Name;
                Assert.AreEqual(r.Present + "/" + d.Establishment + " · TOPE " + d.Max, row.Strength, at);
                var mv = new StringBuilder();
                if (r.Training > 0) mv.Append(r.Training).Append(" EN INSTRUCCIÓN");
                if (r.Injured > 0) mv.Append(mv.Length > 0 ? " · " : string.Empty).Append(r.Injured).Append(" EN ENFERMERÍA");
                if (r.Inbound > 0) mv.Append(mv.Length > 0 ? " · " : string.Empty).Append(r.Inbound).Append(" EN CAMINO");
                Assert.AreEqual(mv.ToString(), row.Movement, at);
                RationingDefinition st = s.Catalog.RationStateOf(r.State);
                Assert.AreEqual(d.Rations.ToString("0.##", CultureInfo.InvariantCulture) + " RACIONES POR CABEZA · " + RearPersonnelState.Amount(s.NeedOf(r)) + " AL DÍA · "
                    + (st != null ? st.Name : "—") + ", RENDIMIENTO " + Math.Round(r.Efficiency * 100).ToString(CultureInfo.InvariantCulture) + " %", row.RationText, at);
                Assert.AreEqual(Effects(d.Effects, r.Values, "EFECTOS NEUTROS: PLANTILLA JUSTA Y RACIÓN COMPLETA"), row.EffectsText, at);
                double[] zero = d.Effects.Select(e => RearPersonnelState.EffectValue(e, d, 0)).ToArray();
                double[] max = d.Effects.Select(e => RearPersonnelState.EffectValue(e, d, d.Max)).ToArray();
                Assert.AreEqual("SIN NADIE: " + Effects(d.Effects, zero, "SIN EFECTO") + ". AL TOPE: " + Effects(d.Effects, max, "SIN EFECTO") + ".", row.RangeText, at);
                RearResult can = RearPersonnelActions.CanRequest(s, r.Trade, 1);
                Assert.AreEqual(can == RearResult.Ok ? "PEDIR 1 (LLEGA EN " + d.ArrivalHours + " H)" : "PEDIR: " + RearPersonnelActions.Describe(can), row.RequestText, at);
                if (!exp) continue;
                var grades = new StringBuilder();
                for (int i = 0; i < 4; i++) grades.Append(i == 0 ? string.Empty : " · ").Append(r.Grades[i]).Append(' ').Append(s.GradeAbbr(i));
                Assert.AreEqual(grades.Append(" · PERICIA ").Append(Percent(r.Proficiency)).ToString(), row.VeteranText, at);
                Assert.AreEqual(Effects(d.Proficiency, r.ProficiencyValues, "PERICIA NEUTRA: TODOS TITULARES"), row.ProficiencyText, at);
                double lo = s.MinGradeEfficiency, hi = s.MaxGradeEfficiency;
                double[] low = d.Proficiency.Select(e => RearPersonnelState.ProficiencyValue(e, lo, lo, hi)).ToArray();
                double[] high = d.Proficiency.Select(e => RearPersonnelState.ProficiencyValue(e, hi, lo, hi)).ToArray();
                Assert.AreEqual(d.Proficiency.Count > 0
                    ? "TODOS " + s.GradePlural(0) + ": " + Effects(d.Proficiency, low, "SIN EFECTO") + ". TODOS " + s.GradePlural(3) + ": " + Effects(d.Proficiency, high, "SIN EFECTO") + "."
                    : string.Empty, row.ProficiencyRange, at);
                RearStaffMember best = null;
                double left = double.MaxValue;
                foreach (RearStaffMember m in s.Staff)
                {
                    if (m.Trade != r.Trade || !m.OnDuty(now)) continue;
                    double l = s.DaysToNextGrade(m);
                    if (l < 0 || l >= left) continue;
                    left = l;
                    best = m;
                }

                Assert.AreEqual(best != null
                    ? "PRÓXIMO ASCENSO: " + best.Name + " A " + s.GradeName(best.Grade + 1) + " EN " + Days1(Math.Ceiling(left * 10) / 10) + " DÍAS DE SERVICIO"
                    : "SIN ASCENSOS PENDIENTES EN SU PUESTO", row.NextPromotion, at);
                string instruction = !r.Instruction ? string.Empty
                    : r.Instructing ? "INSTRUCCIÓN EN CURSO: " + r.Greens + (r.Greens == 1 ? " BISOÑO, " : " BISOÑOS, ") + Math.Min(r.Tutors, s.TutorsNeeded(r.Greens))
                        + " INSTRUCTORES (COBERTURA " + Percent(r.Coverage) + ")"
                    : r.Greens == 0 ? "INSTRUCCIÓN ORDENADA: SIN BISOÑOS EN SU PUESTO" : "INSTRUCCIÓN ORDENADA: SIN TITULARES QUE INSTRUYAN";
                Assert.AreEqual(instruction, row.InstructionText, at);
                can = RearPersonnelActions.CanRequest(s, r.Trade, 1, true);
                Assert.AreEqual(can == RearResult.Ok
                    ? "PEDIR TITULAR (" + RearPersonnelActions.ArrivalHours(s, r, true) + " H, " + RearPersonnelActions.QuotaCost(s, 1, true) + " DE CUPO)"
                    : "TITULAR: " + RearPersonnelActions.Describe(can), row.SeasonedText, at);
                Assert.AreEqual(r.TotalAccidents + (r.TotalAccidents == 1 ? " ACCIDENTE" : " ACCIDENTES") + (r.TotalEvacuated > 0 ? " (" + r.TotalEvacuated + " EVACUADOS)" : string.Empty)
                    + " · " + r.TotalPromotions + (r.TotalPromotions == 1 ? " ASCENSO" : " ASCENSOS"), row.ServiceText, at);
            }

            Assert.AreEqual(s.Requests.Count, p.Requests.Count, where);
            for (int i = 0; i < s.Requests.Count; i++)
            {
                RearRequest q = s.Requests[i];
                TradeRoster r = s.Of(q.Trade);
                Assert.AreEqual("PETICIÓN " + q.Number + " · " + (r != null ? RearPersonnelState.HeadsText(r.Definition, q.Count) : q.Count.ToString(CultureInfo.InvariantCulture))
                    + " · LLEGAN " + RearPersonnelState.When(q.ArrivesAt) + " (EN " + Hours(q.ArrivesAt - now) + ")"
                    + (exp ? q.Seasoned ? " · TRASLADO DE TITULARES" : " · REEMPLAZO SIN EXPERIENCIA" : string.Empty), p.Requests[i].Text, where);
            }

            int n = 0;
            foreach (TradeRoster r in s.Rosters)
            {
                foreach (RearStaffMember m in s.Staff.Where(x => x.Trade == r.Trade).OrderByDescending(x => x.Experience).ThenBy(x => x.Serial))
                {
                    if (n >= PersonnelModel.MaxStaffRows) break;
                    PersonnelStaffRow row = p.Staff[n++];
                    string at = where + " " + m.Serial;
                    bool tr = m.InTraining(now), inj = !tr && m.Injured(now);
                    Assert.AreEqual(m.Serial.ToString("0000", CultureInfo.InvariantCulture) + " " + m.Name, row.Name, at);
                    string grade = s.GradeName(m.Grade) + " · " + Days1(m.ExperienceDays) + " DÍAS DE OFICIO";
                    double l = s.DaysToNextGrade(m);
                    if (l >= 0) grade += " · " + s.GradeName(m.Grade + 1) + " EN " + Days1(Math.Ceiling(l * 10) / 10) + " DÍAS";
                    Assert.AreEqual(exp ? grade : string.Empty, row.GradeText, at);
                    Assert.AreEqual(tr ? "EN INSTRUCCIÓN HASTA " + RearPersonnelState.When(m.TrainingUntil)
                        : inj ? "EN ENFERMERÍA HASTA " + RearPersonnelState.When(m.InjuredUntil)
                        : "EN SERVICIO · " + s.DaysInTrade(m) + (s.DaysInTrade(m) == 1 ? " DÍA" : " DÍAS") + " EN EL OFICIO · " + s.OriginName(m.Origin), row.Situation, at);
                }
            }

            Assert.AreEqual(n, p.Staff.Count, where);
            Assert.AreEqual(Math.Min(s.Journal.Count, PersonnelModel.MaxJournalRows), p.Journal.Count, where);
            for (int i = 0; i < p.Journal.Count; i++) Assert.AreEqual(RearPersonnelState.When(s.Journal[i].Minute) + " · " + s.Journal[i].Text, p.Journal[i], where);
            if (s.Reports.Count > 0)
            {
                Assert.AreEqual("PARTE DE PERSONAL " + RearPersonnelState.When(s.Reports[0].Minute), p.ReportTitle, where);
                Assert.AreEqual(s.Reports.Count - 1, p.History.Count, where);
                for (int i = 1; i < s.Reports.Count; i++)
                {
                    RearReport r = s.Reports[i];
                    Assert.AreEqual(RearPersonnelState.When(r.Minute) + " · " + r.Heads + " EFECTIVOS · " + RearPersonnelState.Amount(r.Consumed) + " CONSUMIDAS · "
                        + RearPersonnelState.Amount(r.Received) + " RECIBIDAS" + (r.Short > 1e-6 ? " · FALTARON " + RearPersonnelState.Amount(r.Short) : string.Empty)
                        + " · " + s.StateName(r.State), p.History[i - 1], where);
                }
            }
            else
            {
                Assert.AreEqual("PRIMER PARTE A LAS " + RearPersonnelState.Clock(s.Commissary.AllotmentMinute) + ".", p.ReportText, where);
                Assert.AreEqual(0, p.History.Count, where);
            }

            Assert.AreEqual("TOTALES: " + RearPersonnelState.Amount(s.TotalConsumed) + " RACIONES CONSUMIDAS, " + RearPersonnelState.Amount(s.TotalReceived) + " RECIBIDAS"
                + (s.TotalLost > 1e-6 ? ", " + RearPersonnelState.Amount(s.TotalLost) + " PERDIDAS" : string.Empty)
                + (s.TotalShortMeals > 0 ? "; " + s.TotalShortMeals + " COMIDAS INCOMPLETAS (" + RearPersonnelState.Amount(s.TotalShort) + " RACIONES)" : string.Empty)
                + ". " + s.TotalArrivals + " INCORPORADOS, " + s.TotalDischarges + " BAJAS, " + s.TotalRetrained + " RECONVERSIONES, " + s.TotalWithdrawn + " RETIRADOS POR EL ALTO MANDO"
                + (exp ? ", " + s.TotalAccidents + " ACCIDENTES DE SERVICIO, " + s.TotalEvacuated + " EVACUADOS, " + s.TotalPromotions + " ASCENSOS" : string.Empty) + ".", p.Totals, where);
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
