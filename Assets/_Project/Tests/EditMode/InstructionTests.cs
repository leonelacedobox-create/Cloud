using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;
using Retaguardia.Core.Trends;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Industry.Manual;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;
using Retaguardia.SaveSystem.Instruction;
using Retaguardia.SaveSystem.Settings;

namespace Retaguardia.Tests.EditMode
{
    /// <summary>Instrucción inicial (0.0.76): instruction.json, seguimiento de objetivos, avance archivado y panel.</summary>
    public sealed class InstructionTests
    {
        private static GameCatalog _catalog;

        private static GameCatalog Catalog => _catalog ?? (_catalog = GameCatalog.Load(new DirectoryCatalogSource(CatalogLocator.FindDirectory())));

        private static InstructionCatalog Steps => Catalog.InitialInstruction;

        private static InMemoryCatalogSource ProjectCopy() => new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));

        private sealed class Grants : IUnlockQuery
        {
            private readonly HashSet<string> _granted = new HashSet<string>(StringComparer.Ordinal);

            public void Grant(string id) => _granted.Add(id);

            public bool IsUnlocked(string unlockId) => string.IsNullOrEmpty(unlockId) || _granted.Contains(unlockId);
        }

        /// <summary>Indicadores sintéticos con las cinco claves que usa la instrucción.</summary>
        private sealed class Bench
        {
            public double Cycles;
            public double Scrap;
            public double Bought;
            public double Plans;
            public double Boxes;
            public readonly GaugeRegistry Gauges = new GaugeRegistry();
            public readonly Grants Unlocks = new Grants();

            public Bench()
            {
                Gauges.RegisterFamily("counter:", key =>
                {
                    switch (key)
                    {
                        case "prod.cycles.manual": return () => Cycles;
                        case "prog.upgrades.bought": return () => Bought;
                        case "prod.plans": return () => Plans;
                        case "prod.boxes": return () => Boxes;
                        default: return null;
                    }
                });
                Gauges.RegisterFamily("stock:", key => key == "res.scrap" ? () => Scrap : (Func<double>)null);
            }

            public InstructionModel Model(InstructionRecord record = null)
            {
                var m = new InstructionModel();
                if (record != null) m.UseRecord(record);
                m.Bind(Steps, Gauges, Unlocks, Catalog.Glossary);
                m.Update(0);
                return m;
            }
        }

        [Test]
        public void TheCatalogHoldsThirteenStepsWithEighteenCheckableGoals()
        {
            Assert.IsTrue(Catalog.HasInitialInstruction);
            Assert.AreEqual(13, Steps.Count);
            Assert.AreEqual(18, Steps.GoalCount);
            List<InstructionGoal> goals = Steps.Steps.SelectMany(s => s.Goals).ToList();
            Assert.AreEqual(6, goals.Count(g => g.Kind == InstructionGoalKind.Gauge));
            Assert.AreEqual(2, goals.Count(g => g.Kind == InstructionGoalKind.Unlock));
            Assert.AreEqual(10, goals.Count(g => g.Kind == InstructionGoalKind.Console));
            Assert.AreEqual("ins.radio", Steps.Steps[0].Id);
            Assert.AreEqual("ins.rifle", Steps.Steps[12].Id);
            for (int i = 0; i < Steps.Count; i++)
            {
                InstructionDefinition s = Steps.Steps[i];
                Assert.AreEqual(i, s.Index);
                Assert.IsTrue(s.Tab.Length == 0 || InstructionModel.TabOf(s.Tab).HasValue, s.Id);
                foreach (string t in s.Terms) Assert.IsNotNull(Catalog.Glossary.Get(t), s.Id + " " + t);
                foreach (InstructionGoal g in s.Goals.Where(g => g.Kind == InstructionGoalKind.Gauge))
                {
                    StringAssert.StartsWith(g.Gauge.StartsWith("stock:", StringComparison.Ordinal) ? "stock:" : "counter:", g.Gauge);
                }
            }

            Assert.IsTrue(Steps.TryGet("ins.yard", out InstructionDefinition yard));
            Assert.AreEqual(InstructionGoalMode.AtLeast, yard.Goals[0].Mode);
            Assert.AreEqual(60, yard.Goals[0].Target);
            Assert.AreEqual("KG", yard.Goals[0].Unit);
            Assert.AreEqual("unl.storage.works", yard.Goals[1].Unlock);
        }

        [Test]
        public void TheValidatorRejectsBrokenInstructionData()
        {
            void Expect(string fragment, Action<List<JsonObject>> mutate)
            {
                InMemoryCatalogSource src = ProjectCopy();
                JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Instruction));
                List<JsonObject> entries = doc.GetArray("entries").Items.Select(v => v.AsObject()).ToList();
                mutate(entries);
                var array = new JsonArray();
                foreach (JsonObject o in entries) array.Add(o);
                doc.Set("entries", array);
                src.Set(CatalogDocuments.Instruction, JsonWriter.Write(doc));
                var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
                StringAssert.Contains(fragment, ex.Message);
            }

            JsonObject ById(List<JsonObject> e, string id) => e.First(o => o.GetString("id") == id);
            JsonObject Goal(List<JsonObject> e, string id, int n) => ById(e, id).GetArray("goals")[n].AsObject();

            Expect("el orden 10 ya es de ins.", e => ById(e, "ins.cadence").Set("order", 10));
            Expect("pestaña desconocida 'armory'", e => ById(e, "ins.scrap").Set("tab", "armory"));
            Expect("término del glosario desconocido 'glo.nothing'", e => ById(e, "ins.radio").GetArray("terms").Add("glo.nothing"));
            Expect("término repetido 'glo.flash'", e => ById(e, "ins.radio").GetArray("terms").Add("glo.flash"));
            Expect("el paso no tiene objetivos comprobables", e => ById(e, "ins.book").Set("goals", new JsonArray()));
            Expect("la cifra ha de ser positiva", e => Goal(e, "ins.yard", 0).Set("target", 0));
            Expect("autorización desconocida 'unl.nothing'", e => Goal(e, "ins.yard", 1).Set("unlock", "unl.nothing"));
            Expect("cadencia desconocida 'X8'", e => Goal(e, "ins.cadence", 1).Set("argument", "X2|X8"));
            Expect("el hecho Save no lleva argumento", e => Goal(e, "ins.save", 0).Set("argument", "now"));
            Expect("un objetivo de consola no lleva indicador ni autorización", e => Goal(e, "ins.radio", 0).Set("unlock", "unl.storage.works"));
            Expect("falta la orden", e => ById(e, "ins.help").Set("description", string.Empty));
            Expect("ins.", e => Goal(e, "ins.scrap", 0).Set("gauge", "stock:res.unobtainium"));
        }

        [Test]
        public void ConsoleArgumentsMatchAnyAlternativeAndGaugeFiguresCarryTheirUnit()
        {
            Assert.IsTrue(InstructionModel.Matches("X2|X4", "X4"));
            Assert.IsTrue(InstructionModel.Matches("X2|X4", "X2"));
            Assert.IsFalse(InstructionModel.Matches("X2|X4", "X1"));
            Assert.IsFalse(InstructionModel.Matches("X2|X4", "X"));
            Assert.IsFalse(InstructionModel.Matches("X2|X4", null));
            Assert.IsTrue(InstructionModel.Matches(string.Empty, "industry"));
            Assert.IsTrue(InstructionModel.Matches(null, null));

            InstructionGoal yard = Steps.Get("ins.yard").Goals[0];
            Assert.AreEqual("34/60 KG", InstructionModel.FormatGauge(yard, 34));
            Assert.AreEqual(TrendFormat.NoData + "/60 KG", InstructionModel.FormatGauge(yard, double.NaN));
            InstructionGoal box = Steps.Get("ins.box").Goals[0];
            Assert.AreEqual("0/1", InstructionModel.FormatGauge(box, 0));
            Assert.AreEqual(CommandTab.Logistics, InstructionModel.TabOf("logistics"));
            Assert.IsNull(InstructionModel.TabOf("armory"));
            Assert.IsNull(InstructionModel.TabOf(string.Empty));
        }

        [Test]
        public void TheModelWalksTheFirstStepsInOrderAndCountsRisesFromTheStartOfEachStep()
        {
            var b = new Bench { Cycles = 10 };
            InstructionModel m = b.Model();
            Assert.IsTrue(m.Visible);
            Assert.AreEqual("ins.radio", m.Current.Id);
            Assert.AreEqual("PASO 1 DE 13 · 0 CUMPLIDOS", m.Header);
            Assert.AreEqual("EN LA CONSOLA DE RADIO Y LA BARRA SUPERIOR", m.TabLine);
            Assert.AreEqual(3, m.Terms.Count);
            Assert.AreEqual("PENDIENTE", m.Goals[0].Progress);

            Assert.IsFalse(m.Note(InstructionFact.Pause), "La pausa es del paso 2: no cuenta en el paso 1.");
            Assert.IsTrue(m.Note(InstructionFact.RadioSelect));
            Assert.AreEqual("ins.cadence", m.Current.Id);
            StringAssert.StartsWith("PASO 1 CUMPLIDO: LA RED DE RADIO · D+0", m.LastLine);

            m.Observe(SimSpeed.X1);
            Assert.IsFalse(m.Goals[0].Met || m.Goals[1].Met, "La primera cadencia observada es la de partida, no una orden.");
            m.Observe(SimSpeed.X4);
            Assert.IsTrue(m.Goals[1].Met);
            Assert.AreEqual("HECHO", m.Goals[1].Progress);
            Assert.AreEqual("ins.cadence", m.Current.Id);
            m.Observe(SimSpeed.Paused);
            Assert.AreEqual("ins.scrap", m.Current.Id);
            Assert.AreEqual(CommandTab.Industry, m.TabTarget);
            StringAssert.StartsWith("EN LA PESTAÑA INDUSTRIA [", m.TabLine);

            m.Update(120);
            Assert.AreEqual("0/3", m.Goals[0].Progress, "Los 10 ciclos previos no cuentan: la subida se mide desde el inicio del paso.");
            b.Cycles = 12;
            m.Update(180);
            Assert.AreEqual("2/3", m.Goals[0].Progress);
            Assert.AreEqual(2.0 / 3.0, m.Goals[0].Fraction, 1e-9);
            Assert.AreEqual("ins.scrap", m.Current.Id);
            b.Cycles = 13;
            m.Update(240);
            Assert.AreEqual("ins.yard", m.Current.Id);
            Assert.AreEqual(240, m.Record.At("ins.scrap"));

            b.Scrap = 59;
            m.Update(300);
            Assert.AreEqual("59/60 KG", m.Goals[0].Progress);
            b.Scrap = 61;
            m.Update(360);
            Assert.IsTrue(m.Goals[0].Met);
            Assert.AreEqual("PENDIENTE", m.Goals[1].Progress, "Falta la autorización: el paso sigue en curso.");
            b.Scrap = 10;
            m.Update(420);
            Assert.IsTrue(m.Goals[0].Met, "Un objetivo cumplido no se pierde si el indicador baja.");
            Assert.AreEqual("60/60 KG", m.Goals[0].Progress);
            b.Unlocks.Grant("unl.storage.works");
            m.Update(480);
            Assert.AreEqual("ins.works", m.Current.Id);
            Assert.AreEqual(CommandTab.Command, m.TabTarget);

            b.Bought = 1;
            m.Update(540);
            Assert.AreEqual("ins.depots", m.Current.Id);
            Assert.IsFalse(m.Note(InstructionFact.Tab, "industry"));
            b.Plans = 4;
            Assert.IsTrue(m.Note(InstructionFact.Tab, "logistics"));
            Assert.AreEqual("ins.chain", m.Current.Id);
            Assert.AreEqual(6, m.DoneCount);
            Assert.AreEqual(6, m.Completions);
            Assert.AreEqual("PASO 7 DE 13 · 6 CUMPLIDOS", m.Header);
            Assert.AreEqual(6.0 / 13.0, m.Fraction, 1e-9);

            m.Update(600);
            Assert.AreEqual("0/1", m.Goals[0].Progress, "Las órdenes planificadas antes del paso no cuentan.");
            b.Plans = 5;
            m.Update(660);
            Assert.AreEqual("ins.help", m.Current.Id);
        }

        [Test]
        public void StepsAlreadyMetCascadeAndTheLastOneFinishesTheInstruction()
        {
            var b = new Bench();
            InstructionModel m = b.Model();
            for (int i = 0; i < 11; i++) Assert.IsTrue(m.Skip());
            Assert.AreEqual("ins.box", m.Current.Id);
            Assert.AreEqual("PASO 12 DE 13 · 0 CUMPLIDOS · 11 OMITIDOS", m.Header);
            StringAssert.StartsWith("PASO 11 OMITIDO: ARCHIVO DE CAMPAÑA", m.LastLine);

            b.Boxes = 2;
            b.Unlocks.Grant("unl.press.rifle");
            m.Update(900);
            Assert.IsNull(m.Current);
            Assert.IsTrue(m.Finished);
            Assert.AreEqual(2, m.DoneCount, "Caja cerrada y prensa de fusil, en cascada en la misma evaluación.");
            Assert.AreEqual(1.0, m.Fraction, 1e-9);
            Assert.AreEqual("INSTRUCCIÓN CUMPLIDA · 2 CUMPLIDOS · 11 OMITIDOS", m.Header);
            StringAssert.StartsWith("INSTRUCCIÓN INICIAL CUMPLIDA: 13 PASOS", m.Summary);
            StringAssert.StartsWith("PASO 13 CUMPLIDO: PRENSA DE FUSIL", m.LastLine);
            Assert.IsNull(m.TabTarget);
            Assert.IsFalse(m.Skip());
            Assert.IsFalse(m.RequestClose(), "Cumplida no se termina: se repite.");
            Assert.IsFalse(m.Note(InstructionFact.Save));
        }

        [Test]
        public void TheCommandCanSkipCloseWithConfirmationAndRestart()
        {
            var b = new Bench();
            InstructionModel m = b.Model();
            int rev = m.Revision;
            Assert.IsFalse(m.RequestClose());
            Assert.IsTrue(m.ConfirmingClose);
            Assert.Greater(m.Revision, rev);
            m.CancelClose();
            Assert.IsFalse(m.ConfirmingClose);
            Assert.IsFalse(m.RequestClose());
            Assert.IsTrue(m.RequestClose());
            Assert.IsTrue(m.Closed);
            Assert.IsFalse(m.Visible);
            Assert.IsNull(m.Current);
            Assert.AreEqual("INSTRUCCIÓN TERMINADA POR EL MANDO EN EL PASO 1.", m.LastLine);
            StringAssert.StartsWith("INSTRUCCIÓN INICIAL TERMINADA POR EL MANDO: 0 CUMPLIDOS DE 13 PASOS", m.Summary);
            Assert.IsFalse(m.Note(InstructionFact.RadioSelect), "Terminada, los hechos ya no cuentan.");

            m.Toggle();
            Assert.IsTrue(m.Visible, "La tecla vuelve a mostrar el panel para repetirla.");
            m.Restart();
            Assert.IsFalse(m.Closed);
            Assert.AreEqual("ins.radio", m.Current.Id);
            Assert.AreEqual(0, m.DoneCount + m.SkippedCount);
            Assert.AreEqual(string.Empty, m.LastLine);
            Assert.IsTrue(m.Record.Dirty);

            m.SetEnabled(false);
            Assert.IsFalse(m.Visible);
            m.SetEnabled(true);
            Assert.IsTrue(m.Visible);
            m.Hide();
            Assert.IsFalse(m.Visible);
            m.Show();
            Assert.IsTrue(m.Visible);
        }

        [Test]
        public void AFinishedRecordStartsHiddenAndAPendingOneShowsWhereItStopped()
        {
            var b = new Bench();
            var done = new InstructionRecord();
            foreach (InstructionDefinition s in Steps.Steps) done.Mark(s.Id, InstructionStepState.Done, 60);
            InstructionModel finished = b.Model(done);
            Assert.IsTrue(finished.Finished);
            Assert.IsFalse(finished.Visible, "Con la instrucción cumplida en otra sesión el panel no se abre solo.");

            var half = new InstructionRecord();
            half.Mark("ins.radio", InstructionStepState.Done, 30);
            half.Mark("ins.cadence", InstructionStepState.Skipped, 40);
            InstructionModel resumed = b.Model(half);
            Assert.IsTrue(resumed.Visible);
            Assert.AreEqual("ins.scrap", resumed.Current.Id);
            Assert.AreEqual("PASO 3 DE 13 · 1 CUMPLIDO · 1 OMITIDO", resumed.Header);

            var off = new InstructionModel();
            off.SetEnabled(false);
            off.Bind(Steps, b.Gauges, b.Unlocks, Catalog.Glossary);
            off.Update(0);
            Assert.IsFalse(off.Visible, "Con el ajuste apagado no se muestra.");
            Assert.AreEqual("ins.radio", off.Current.Id, "El seguimiento sigue aunque el panel no se vea.");
        }

        [Test]
        public void TheRecordRoundTripsAndWarnsAboutEntriesItCannotKeep()
        {
            var r = new InstructionRecord();
            Assert.IsTrue(r.Mark("ins.radio", InstructionStepState.Done, 65));
            Assert.IsTrue(r.Mark("ins.cadence", InstructionStepState.Skipped, 90));
            Assert.IsTrue(r.Dirty);
            JsonObject doc = r.Capture();

            var back = new InstructionRecord();
            List<string> warnings = back.Restore(JsonReader.ParseObject(JsonWriter.Write(doc)), Steps);
            Assert.IsEmpty(warnings);
            Assert.AreEqual(InstructionStepState.Done, back.StateOf("ins.radio"));
            Assert.AreEqual(InstructionStepState.Skipped, back.StateOf("ins.cadence"));
            Assert.AreEqual(InstructionStepState.Pending, back.StateOf("ins.scrap"));
            Assert.AreEqual(65, back.At("ins.radio"));
            Assert.IsFalse(back.Dirty);
            CollectionAssert.AreEqual(new[] { "ins.radio", "ins.cadence" }, back.Marked);

            JsonArray steps = doc.GetArray("steps");
            steps.Add(new JsonObject().Set("id", "ins.retired").Set("state", "Done").Set("at", 1));
            steps.Add(new JsonObject().Set("id", "ins.scrap").Set("state", "Halfway").Set("at", 1));
            steps.Add(new JsonObject().Set("id", "ins.radio").Set("state", "Skipped").Set("at", 1));
            steps.Add("basura");
            doc.Set("closed", true);
            warnings = back.Restore(doc, Steps);
            Assert.AreEqual(4, warnings.Count, string.Join(" | ", warnings));
            Assert.IsTrue(warnings.Any(w => w == "PASO RETIRADO ins.retired DESCARTADO."));
            Assert.IsTrue(warnings.Any(w => w.Contains("ESTADO 'Halfway' DESCONOCIDO")));
            Assert.IsTrue(warnings.Any(w => w.Contains("REPETIDO")));
            Assert.IsTrue(warnings.Any(w => w.Contains("ILEGIBLE")));
            Assert.IsTrue(back.Closed);
            Assert.AreEqual(InstructionStepState.Done, back.StateOf("ins.radio"), "Se queda la primera anotación.");
            Assert.AreEqual(2, back.Count(InstructionStepState.Done) + back.Count(InstructionStepState.Skipped));
        }

        [Test]
        public void TheServiceReadsTheBackupWhenTheFileIsDamagedAndQuarantinesWhenBothAre()
        {
            var storage = new MemorySaveStorage();
            var record = new InstructionRecord();
            var service = new InstructionService(storage, record, Steps);
            Assert.AreEqual(SettingsLoadStatus.Defaults, service.Load());
            Assert.IsFalse(service.Save(), "Sin cambios no escribe.");
            record.Mark("ins.radio", InstructionStepState.Done, 30);
            Assert.IsTrue(service.Save());
            record.Mark("ins.cadence", InstructionStepState.Done, 60);
            Assert.IsTrue(service.Save());
            Assert.IsFalse(record.Dirty);

            var again = new InstructionRecord();
            var reader = new InstructionService(storage, again, Steps);
            Assert.AreEqual(SettingsLoadStatus.Loaded, reader.Load());
            Assert.AreEqual(2, again.Count(InstructionStepState.Done));

            storage.Overwrite(InstructionService.Slot, "{ roto");
            var fromBackup = new InstructionRecord();
            var third = new InstructionService(storage, fromBackup, Steps);
            Assert.AreEqual(SettingsLoadStatus.FromBackup, third.Load());
            Assert.AreEqual(1, fromBackup.Count(InstructionStepState.Done), "El respaldo es la escritura anterior.");
            StringAssert.StartsWith("ARCHIVO DE INSTRUCCIÓN ILEGIBLE", third.Warnings[0]);

            var lone = new MemorySaveStorage();
            lone.Write(InstructionService.Slot, "[1,2]");
            var broken = new InstructionRecord();
            var fourth = new InstructionService(lone, broken, Steps);
            Assert.AreEqual(SettingsLoadStatus.Quarantined, fourth.Load());
            Assert.IsNotNull(fourth.QuarantinedAs);
            StringAssert.Contains("LA INSTRUCCIÓN EMPIEZA DE NUEVO", fourth.Warnings[0]);
            Assert.AreEqual(0, broken.Marked.Count);
        }

        [Test]
        public void TheConsoleReportsItsFactsOnlyWhenTheyHappen()
        {
            var b = new Bench();
            var cc = new CommandCenterModel();
            cc.Instruction.Bind(Steps, b.Gauges, b.Unlocks, Catalog.Glossary);
            cc.Instruction.Update(0);
            for (int i = 0; i < 7; i++) cc.Instruction.Skip();
            Assert.AreEqual("ins.help", cc.Instruction.Current.Id);
            cc.Help.Bind(Catalog.Glossary, null, null, null);
            cc.Help.Toggle();
            cc.ObserveConsole(SimSpeed.X1);
            Assert.IsFalse(cc.Instruction.Goals[0].Met, "La primera observación toma el estado de partida.");
            cc.Help.Toggle();
            cc.ObserveConsole(SimSpeed.X1);
            cc.Help.Toggle();
            cc.ObserveConsole(SimSpeed.X1);
            Assert.IsTrue(cc.Instruction.Goals[0].Met);
            Assert.IsFalse(cc.Instruction.Goals[1].Met);
            cc.Help.Follow(Catalog.Glossary.Get("glo.trc"));
            cc.ObserveConsole(SimSpeed.X1);
            Assert.AreEqual("ins.trends", cc.Instruction.Current.Id);
            Assert.AreEqual(CommandTab.Trends, cc.Instruction.TabTarget);

            Assert.IsTrue(cc.Tabs.Mark(cc.Instruction.TabTarget));
            Assert.AreEqual(CommandTab.Trends, cc.Tabs.Marked);
            Assert.IsFalse(cc.Tabs.Mark(CommandTab.Trends));
        }

        [Test]
        public void TheInstructionKeyAndSettingReachTheConsole()
        {
            var s = new CommandSettings(Catalog.Settings);
            Assert.IsTrue(s.GetBool(SettingIds.Instruction));
            var map = new ShortcutMap();
            map.Refresh(s);
            Assert.IsTrue(map.TryGet("I", out Shortcut key));
            Assert.AreEqual(ShortcutAction.Instruction, key.Action);

            var cc = new CommandCenterModel();
            var b = new Bench();
            cc.Instruction.Bind(Steps, b.Gauges, b.Unlocks, Catalog.Glossary);
            cc.Instruction.Update(0);
            Assert.IsTrue(cc.Instruction.Visible);
            Assert.AreEqual(SettingResult.Ok, s.SetBool(SettingIds.Instruction, false));
            SettingsBridge.Apply(s, cc);
            Assert.IsFalse(cc.Instruction.Enabled);
            Assert.IsFalse(cc.Instruction.Visible);
        }

        [Test]
        public void ARealCampaignCompletesTheScrapStepFromManualOrders()
        {
            GameManager g = GameComposition.CreateGame(TestGames.Config(), null, Catalog);
            try
            {
                g.Start();
                var m = new InstructionModel();
                m.Refresh(g);
                Assert.AreSame(Steps, m.Catalog);
                Assert.IsTrue(m.Note(InstructionFact.RadioSelect));
                g.SetSpeed(SimSpeed.X2);
                m.Refresh(g);
                g.TogglePause();
                m.Refresh(g);
                Assert.AreEqual("ins.scrap", m.Current.Id);
                g.TogglePause();

                g.Enqueue(new ManualOrderCommand("rec.manual.scrap", 3));
                long tps = g.Config.TicksPerSecond;
                for (int minute = 0; minute < 30 && m.Current.Id == "ins.scrap"; minute++)
                {
                    g.Step(tps * 60);
                    m.Refresh(g);
                }

                Assert.AreNotEqual("ins.scrap", m.Current.Id);
                Assert.AreEqual(InstructionStepState.Done, m.Record.StateOf("ins.scrap"));
                Assert.Greater(m.Record.At("ins.scrap"), 0);
                Assert.GreaterOrEqual(m.DoneCount, 3);
            }
            finally
            {
                g.Dispose();
            }
        }
    }
}
