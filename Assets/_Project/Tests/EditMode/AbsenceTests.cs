using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Combat.Alerts;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;
using Retaguardia.SaveSystem.Settings;

namespace Retaguardia.Tests.EditMode
{
    /// <summary>
    /// Progreso fuera de línea (0.0.92): absence.json, el libro de la ausencia, la recuperación por tramos, el régimen (alto
    /// en caída de sector, sin cómputo), la pausa del mando archivada, la velocidad en la cabecera y el parte a la vista.
    /// </summary>
    public sealed class AbsenceTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 6, 1, 8, 0, 0, DateTimeKind.Utc);
        private static GameCatalog _catalog;

        private static GameCatalog Catalog => _catalog ?? (_catalog = GameCatalog.Load(new DirectoryCatalogSource(CatalogLocator.FindDirectory())));

        private static InMemoryCatalogSource ProjectCopy() => new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));

        private DateTime _now;
        private MemorySaveStorage _storage;

        [SetUp]
        public void SetUp()
        {
            _now = T0;
            _storage = new MemorySaveStorage();
        }

        private static GameManager Factory(GameConfig config) => GameComposition.CreateGame(config, null, Catalog);

        private static GameManager Started(ulong seed = 41)
        {
            GameManager g = Factory(TestGames.Config(seed));
            g.Start();
            g.Step(600);
            return g;
        }

        /// <summary>Campaña con el frente enlazado: puestos dotados, integridad y oficial de guardia en servicio.</summary>
        private static GameManager Linked(ulong seed)
        {
            GameManager g = Factory(TestGames.Config(seed));
            g.Start();
            UnlockState unlocks = g.Context.Services.Get<UnlockState>();
            unlocks.GrantSilently(RouteNetworkState.Unlock);
            unlocks.GrantSilently(PerimeterState.Unlock);
            var integrity = g.Context.Services.Get<SectorIntegrityState>();
            var outposts = g.Context.Services.Get<OutpostState>();
            var alerts = g.Context.Services.Get<FrontAlertState>();
            for (int i = 0; i < 10 && !(integrity.Active && outposts.Initialized && outposts.CombatSeeded && alerts.Active); i++) g.Step(g.Config.TicksPerSecond);
            Assert.IsTrue(integrity.Active && alerts.Active, "Frente enlazado.");
            g.Step(600);
            return g;
        }

        private SaveGameService Service(SaveOptions options) => new SaveGameService(_storage, options, () => _now);

        [Test]
        public void TheCatalogDefinesTheAbsenceReport()
        {
            AbsenceCatalog a = Catalog.Absence;
            Assert.IsTrue(Catalog.HasAbsence);
            CollectionAssert.AreEqual(new[] { "PRODUCCIÓN", "CONSUMO", "LOGÍSTICA", "FRENTE", "ALERTAS" }, a.Sections.Select(s => s.Name).ToArray());
            Assert.AreEqual(2, a.Halts.Count);
            Assert.AreEqual("CAÍDA DE SECTOR", a.Halt("abs.halt.fall").Message);
            Assert.IsNull(a.Halt("abs.prod.rounds"), "Un renglón no es una regla de alto.");
            int summary = a.Lines.Count(l => l.Summary);
            Assert.That(summary, Is.InRange(1, 8));

            // Cada indicador del parte se lee en una campaña con el frente enlazado; las familias, por sector y por calibre.
            GameManager g = Linked(41);
            foreach (AbsenceDefinition l in a.Lines)
            {
                if (l.Expand == AbsenceExpand.Sectors)
                {
                    foreach (SectorDefinition s in Catalog.Sectors) Assert.IsFalse(double.IsNaN(g.Context.Gauges.Read(l.Gauge + s.Id)), l.Id + " " + s.Id);
                }
                else if (l.Expand == AbsenceExpand.Calibers)
                {
                    foreach (CaliberDefinition c in Catalog.Calibers) Assert.IsFalse(double.IsNaN(g.Context.Gauges.Read(l.Gauge + c.Id)), l.Id + " " + c.Id);
                }
                else
                {
                    Assert.IsFalse(double.IsNaN(g.Context.Gauges.Read(l.Gauge)), l.Id + " " + l.Gauge);
                }
            }

            SettingDefinition regime = Catalog.Settings.First(s => s.Id == SettingIds.AbsenceRegime);
            Assert.AreEqual("abs.halt.fall", regime.DefaultValue, "Por defecto el cómputo se detiene en la primera caída de sector.");
            Assert.AreEqual(24, new CommandSettings(Catalog.Settings).GetChoiceNumber(SettingIds.AbsenceCap, 0));
        }

        [Test]
        public void TheValidatorRejectsBrokenAbsenceData()
        {
            void Expect(string fragment, Action<List<JsonObject>> mutate)
            {
                InMemoryCatalogSource src = ProjectCopy();
                JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Absence));
                List<JsonObject> entries = doc.GetArray("entries").Items.Select(v => v.AsObject()).ToList();
                mutate(entries);
                var array = new JsonArray();
                foreach (JsonObject o in entries) array.Add(o);
                doc.Set("entries", array);
                src.Set(CatalogDocuments.Absence, JsonWriter.Write(doc));
                var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
                StringAssert.Contains(fragment, ex.Message);
            }

            JsonObject ById(List<JsonObject> e, string id) => e.First(o => o.GetString("id") == id);

            Expect("sección desconocida 'abs.sec.air'", e => ById(e, "abs.prod.boxes").Set("section", "abs.sec.air"));
            Expect("un renglón de diferencia lee un acumulado", e => ById(e, "abs.prod.boxes").Set("gauge", "cmb.men"));
            Expect("un acumulado se lee como diferencia", e => ById(e, "abs.front.men").Set("gauge", "counter:cmb.kia"));
            Expect("abreviatura de resumen repetida 'FAB.'", e => ById(e, "abs.log.delivered").Set("abbr", "FAB."));
            Expect("la regla de alto vigila un acumulado", e => ById(e, "abs.halt.flash").Set("gauge", "cmb.alerts.unacked"));
            Expect("un renglón por calibre cita la familia fired:", e => ById(e, "abs.cons.fired").Set("gauge", "integrity:"));
            Expect("nombre y abreviatura van en mayúsculas", e => ById(e, "abs.log.km").Set("abbr", "Km."));
            Expect("sección sin renglones", e => e.RemoveAll(o => o.GetString("section", string.Empty) == "abs.sec.alerts"));
            Expect("sin regla de alto en absence.json", e => e.RemoveAll(o => o.GetString("id") == "abs.halt.flash"));
        }

        [Test]
        public void StagedCatchUpEqualsOneShotAndContinuousPlay()
        {
            GameManager online = Started();
            var options = new SaveOptions { DeferOfflineProgress = true };
            SaveGameService service = Service(options);
            service.Save(online, SaveReason.Shutdown);
            _now = T0.AddMinutes(20);

            LoadOutcome staged = service.Load(Factory, TestGames.Config(41));
            Assert.IsNull(staged.Offline);
            OfflineCatchUp catchUp = staged.PendingOffline;
            Assert.IsNotNull(catchUp);
            Assert.AreEqual(1200 * 10, catchUp.TotalTicks);
            int advances = 0;
            while (!catchUp.Advance(37)) advances++;
            Assert.Greater(advances, 300, "Tramos de 37 ciclos: el cómputo no se hace de una vez.");
            Assert.AreEqual(1.0, catchUp.Progress, 1e-12);
            OfflineReport report = staged.FinishOffline();
            Assert.AreSame(report, staged.FinishOffline(), "Cerrar es idempotente.");
            Assert.IsNull(staged.PendingOffline);

            options.DeferOfflineProgress = false;
            LoadOutcome oneShot = service.Load(Factory, TestGames.Config(41));
            online.Step(report.Ticks);
            Assert.AreEqual(12000, report.Ticks);
            Assert.AreEqual(online.ComputeStateHash(), staged.Game.ComputeStateHash(), "Por tramos equivale a jugar a x1.");
            Assert.AreEqual(online.ComputeStateHash(), oneShot.Game.ComputeStateHash(), "De una vez equivale a jugar a x1.");
            Assert.AreEqual(report.Summary, oneShot.Offline.Summary);
            StringAssert.Contains("PARTE DE AUSENCIA: 20M 00S FUERA DE LÍNEA", report.Summary);
            Assert.AreEqual(OfflineProgress.FullName, report.RegimeName);
        }

        [Test]
        public void TheLedgerMatchesTheCountersAndThePosts()
        {
            GameManager online = Linked(43);
            SaveGameService service = Service(new SaveOptions());
            service.Save(online, SaveReason.Shutdown);
            var before = new Dictionary<string, double>();
            foreach (AbsenceDefinition l in Catalog.Absence.Lines.Where(l => l.Expand == AbsenceExpand.None)) before[l.Id] = online.Context.Gauges.Read(l.Gauge);
            long[] postedBefore = Enumerable.Range(0, LogLabels.PrecedenceCount).Select(p => online.Log.PostedWith((Precedence)p)).ToArray();
            _now = T0.AddHours(1);

            LoadOutcome outcome = service.Load(Factory, TestGames.Config(43));
            OfflineReport r = outcome.Offline;
            Assert.AreEqual(36000, r.Ticks, "Una hora real fuera de línea son 60 horas de campaña: 36 000 ciclos.");
            online.Step(r.Ticks);
            Assert.AreEqual(online.ComputeStateHash(), outcome.Game.ComputeStateHash());

            foreach (AbsenceDefinition l in Catalog.Absence.Lines.Where(l => l.Expand == AbsenceExpand.None))
            {
                AbsenceRow row = r.Row(l.Id);
                Assert.IsNotNull(row, l.Id);
                double after = online.Context.Gauges.Read(l.Gauge);
                Assert.AreEqual(before[l.Id], row.Before, 1e-9, l.Id);
                Assert.AreEqual(after, row.After, 1e-9, l.Id);
                if (l.Mode == AbsenceMode.Low) Assert.LessOrEqual(row.Low, Math.Min(row.Before, row.After) + 1e-9, l.Id);
            }

            double perCaliber = Catalog.Calibers.Sum(c => r.RowOf(GaugeKeys.Fired + c.Id).Delta);
            Assert.AreEqual(r.Row("abs.cons.fired.total").Delta, perCaliber, 1e-6, "El consumo por calibre suma el total disparado.");
            Assert.AreEqual(Catalog.Sectors.Count, r.Sections.First(s => s.Definition.Id == "abs.sec.front").Rows.Count(x => x.Definition.Id == "abs.front.sector"));

            // Partes de la ausencia: los contados por el diario; a los destinos solo INMEDIATO y FLASH, con el parte final.
            Assert.AreEqual(online.Log.PostedWith(Precedence.Flash) - postedBefore[(int)Precedence.Flash], r.FlashPosts);
            Assert.AreEqual(online.Log.PostedWith(Precedence.Immediate) - postedBefore[(int)Precedence.Immediate], r.ImmediatePosts);
            Assert.AreEqual(Math.Min(OfflineProgress.MaxDispatches, r.FlashPosts + r.ImmediatePosts), r.Dispatches.Count);
            Assert.AreEqual(r.FlashPosts + r.ImmediatePosts - r.Dispatches.Count, r.DispatchesDropped);
            Assert.IsTrue(r.Dispatches.All(d => d.Precedence >= Precedence.Immediate));
            Assert.AreEqual(Precedence.Routine, outcome.Game.Log.SinkThreshold, "El umbral de los destinos vuelve al de antes.");
            foreach (AbsenceRow row in r.SummaryRows) StringAssert.Contains(row.Brief, r.Summary);
        }

        [Test]
        public void TheHaltRuleStopsAtTheMinuteOfTheFirstFall()
        {
            GameManager online = Linked(47);
            SaveGameService service = Service(new SaveOptions { OfflineRegime = "abs.halt.fall" });
            service.Save(online, SaveReason.Shutdown);
            _now = T0.AddHours(24);

            LoadOutcome outcome = service.Load(Factory, TestGames.Config(47));
            OfflineReport r = outcome.Offline;
            Assert.IsTrue(r.Halted, "Sin mando, un sector cae antes de 60 días de campaña.");
            Assert.AreEqual("ALTO EN CAÍDA DE SECTOR", r.RegimeName);
            Assert.Less(r.Ticks, r.PlannedTicks);
            Assert.AreEqual(0, r.Ticks % 10, "El alto cae al cierre de un minuto de campaña.");
            Assert.AreEqual(SimSpeed.Paused, outcome.Game.Speed, "La campaña queda en pausa a la espera del mando.");
            StringAssert.Contains("ALTO EN CAÍDA DE SECTOR: CAÍDA DE SECTOR A LAS " + r.HaltedAt, r.Summary);
            StringAssert.Contains("CAMPAÑA EN PAUSA A LA ESPERA DEL MANDO", r.Summary);
            Assert.AreEqual(Precedence.Immediate, outcome.Game.Log.FindLatestContaining("PARTE DE AUSENCIA").Precedence);

            // Gemelo: minuto a minuto hasta la primera caída; el mismo ciclo y el mismo estado.
            double falls = online.Context.Gauges.Read("counter:cmb.sector.falls");
            long ticks = 0;
            while (online.Context.Gauges.Read("counter:cmb.sector.falls") <= falls)
            {
                online.Step(10);
                ticks += 10;
                Assert.Less(ticks, r.PlannedTicks);
            }

            Assert.AreEqual(ticks, r.Ticks);
            Assert.AreEqual(online.ComputeStateHash(), outcome.Game.ComputeStateHash());
            Assert.AreEqual(1, r.Row("abs.front.falls").Delta, 1e-9);
        }

        [Test]
        public void APausedArchiveAndTheNoneRegimeComputeNothing()
        {
            GameManager online = Started(53);
            online.SetSpeed(SimSpeed.Paused);
            var options = new SaveOptions();
            SaveGameService service = Service(options);
            service.Save(online, SaveReason.Shutdown);
            long tick = online.Engine.CompletedTicks;
            _now = T0.AddHours(5);

            LoadOutcome paused = service.Load(Factory, TestGames.Config(53));
            Assert.AreEqual(SimSpeed.Paused, paused.Header.Speed);
            Assert.IsTrue(paused.Offline.ArchivedPaused);
            Assert.IsFalse(paused.Offline.Applied);
            Assert.IsTrue(paused.Offline.Reported);
            Assert.AreEqual(tick, paused.Game.Engine.CompletedTicks);
            StringAssert.Contains("CAMPAÑA ARCHIVADA EN PAUSA POR EL MANDO: SIN CÓMPUTO DE AUSENCIA", paused.Offline.Summary);

            options.OfflineRespectPause = false;
            Assert.IsTrue(service.Load(Factory, TestGames.Config(53)).Offline.Applied, "Sin respetar la pausa, la ausencia se computa.");

            online.SetSpeed(SimSpeed.X2);
            options.OfflineRespectPause = true;
            options.OfflineRegime = OfflineProgress.None;
            _now = T0;
            service.Save(online, SaveReason.Shutdown);
            _now = T0.AddHours(3);
            LoadOutcome none = service.Load(Factory, TestGames.Config(53));
            Assert.AreEqual(SimSpeed.X2, none.Header.Speed);
            Assert.IsTrue(none.Offline.Disabled);
            Assert.AreEqual(tick, none.Game.Engine.CompletedTicks);
            StringAssert.Contains("RÉGIMEN SIN CÓMPUTO", none.Offline.Summary);
        }

        [Test]
        public void TheHeaderCarriesTheCommandersSpeed()
        {
            GameManager online = Started(59);
            SaveGameService service = Service(new SaveOptions());
            online.SetSpeed(SimSpeed.Paused);
            service.SpeedProbe = g => SimSpeed.X4;
            service.Save(online, SaveReason.Suspend);
            _storage.TryRead("save", out string text);
            JsonObject doc = JsonReader.ParseObject(text);
            Assert.AreEqual("X4", doc.GetString("speed"), "La pausa por foco no es una orden del mando: se archiva la velocidad anterior.");
            Assert.AreEqual(SimSpeed.X4, SaveDocument.ReadHeader(doc).Speed);

            // Archivo anterior a 0.0.92: sin velocidad; la ausencia se computa como antes.
            doc.Remove("speed");
            _storage.Overwrite("save", JsonWriter.Write(doc, false));
            _now = T0.AddMinutes(10);
            LoadOutcome old = service.Load(Factory, TestGames.Config(59));
            Assert.IsNull(old.Header.Speed);
            Assert.IsFalse(old.Header.ArchivedPaused);
            Assert.IsTrue(old.Offline.Applied);
            Assert.IsNull(SaveDocument.ParseSpeed("X8"));
        }

        [Test]
        public void TheAbsenceModelShowsProgressThenTheReportUntilAssumed()
        {
            GameManager online = Linked(61);
            SaveGameService service = Service(new SaveOptions { DeferOfflineProgress = true });
            service.Save(online, SaveReason.Shutdown);
            _now = T0.AddHours(1);
            LoadOutcome outcome = service.Load(Factory, TestGames.Config(61));
            var model = new AbsenceModel();

            model.Refresh(outcome.PendingOffline, outcome.Offline);
            Assert.IsTrue(model.Computing);
            Assert.IsTrue(model.Open);
            StringAssert.StartsWith("0 % · CAMPAÑA EN ", model.ProgressText);
            model.Acknowledge();
            Assert.IsTrue(model.Open, "No se asume el parte mientras se computa.");

            outcome.PendingOffline.Advance(18000);
            int revision = model.Revision;
            model.Refresh(outcome.PendingOffline, outcome.Offline);
            StringAssert.StartsWith("50 % · ", model.ProgressText);
            Assert.Greater(model.Revision, revision);
            revision = model.Revision;
            model.Refresh(outcome.PendingOffline, outcome.Offline);
            Assert.AreEqual(revision, model.Revision, "Sin punto porcentual nuevo no se recompone.");

            while (!outcome.PendingOffline.Advance(6000))
            {
            }

            OfflineCatchUp closed = outcome.PendingOffline;
            outcome.FinishOffline();
            model.Refresh(closed, outcome.Offline);
            Assert.IsFalse(model.Computing);
            Assert.IsTrue(model.Open);
            Assert.AreEqual("PARTE DE AUSENCIA", model.Title);
            Assert.AreEqual("1H 00M", model.Header.First(p => p.Key == "FUERA DE LÍNEA").Value);
            Assert.AreEqual(Catalog.Absence.Sections.Count, model.Blocks.Count(b => b.Title != "EXISTENCIAS EN BASE"));
            Assert.IsTrue(model.Blocks.All(b => b.Lines.Count > 0));
            Assert.AreEqual(outcome.Offline.Dispatches.Count, model.Notes.Count);

            model.Acknowledge();
            Assert.IsFalse(model.Open);
            model.Refresh(null, outcome.Offline);
            Assert.IsFalse(model.Open, "Asumido, no vuelve a abrirse solo.");
            model.Reopen();
            Assert.IsTrue(model.Open);
        }

        [Test]
        public void TheArchiveShowsTheRegimeAndTheReport()
        {
            GameManager online = Started(67);
            var options = new SaveOptions { OfflineRegime = "abs.halt.flash" };
            SaveGameService service = Service(options);
            service.Save(online, SaveReason.Shutdown);
            _now = T0.AddMinutes(45);
            LoadOutcome outcome = service.Load(Factory, TestGames.Config(67));
            var archive = new ArchiveModel();
            archive.Refresh(outcome.Game, service, outcome);
            Assert.AreEqual("ALTO EN ALERTA FLASH", archive.Rows.First(r => r.Key == "RÉGIMEN DE AUSENCIA").Value);
            Assert.IsTrue(archive.HasAbsenceReport);
            Assert.AreEqual(outcome.Offline.Summary, archive.OfflineText);
            Assert.AreEqual(OfflineProgress.NoneName, ArchiveModel.RegimeName(outcome.Game, OfflineProgress.None));
            Assert.AreEqual(OfflineProgress.FullName, ArchiveModel.RegimeName(outcome.Game, "abs.halt.unknown"));
        }
    }
}
