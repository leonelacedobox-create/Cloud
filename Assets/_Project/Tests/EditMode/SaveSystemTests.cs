using System;
using System.IO;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;
using Retaguardia.Simulation.Calendar;

namespace Retaguardia.Tests
{
    public sealed class SaveSystemTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc);

        private DateTime _now;
        private MemorySaveStorage _storage;
        private SaveGameService _service;

        [SetUp]
        public void SetUp()
        {
            _now = T0;
            _storage = new MemorySaveStorage();
            _service = new SaveGameService(_storage, new SaveOptions(), () => _now);
        }

        private static GameManager Factory(GameConfig config) => GameComposition.CreateGame(config);

        private static GameManager PlayedGame(ulong seed = 77)
        {
            GameManager game = GameComposition.CreateGame(TestGames.Config(seed));
            game.Start();
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            game.Enqueue(new GrantItemsCommand(EconomyState.BaseLocationId,
                ItemBundle.Single(eco.Catalog.Require(ItemKeys.Scrap), 300), "PRUEBA"));
            game.Enqueue(new PurchaseUpgradeCommand("upg.yard.bulk"));
            game.Step(9000);
            game.Context.GetRandomStream("prueba.azar").NextULong();
            return game;
        }

        [Test]
        public void RoundTripRestoresIdenticalStateAndFuture()
        {
            GameManager a = PlayedGame();
            Assert.IsTrue(_service.Save(a, SaveReason.Manual));
            LoadOutcome outcome = _service.Load(Factory, TestGames.Config());
            Assert.AreEqual(LoadStatus.Loaded, outcome.Status, outcome.Error);
            GameManager b = outcome.Game;
            Assert.AreEqual(77UL, b.Config.Seed, "La semilla se toma de la partida, no de la plantilla.");
            Assert.AreEqual(a.Engine.CompletedTicks, b.Engine.CompletedTicks);
            Assert.AreEqual(a.ComputeStateHash(), b.ComputeStateHash());
            Assert.AreEqual(1, b.Context.Services.Get<UpgradeState>().GetLevel("upg.yard.bulk"));
            Assert.AreEqual(a.Context.GetSystem<CampaignCalendarSystem>().NightsEndured, b.Context.GetSystem<CampaignCalendarSystem>().NightsEndured);

            a.Step(25000);
            b.Step(25000);
            Assert.AreEqual(a.ComputeStateHash(), b.ComputeStateHash(), "El futuro tras cargar es idéntico al de la partida original.");
            Assert.IsTrue(b.Log.FindLatestContaining("REANUDACIÓN DE OPERACIONES").IsValid);
        }

        [Test]
        public void RadioHistorySurvivesAndSequenceContinues()
        {
            GameManager a = PlayedGame();
            LogEntry last = a.Log.FindLatestContaining("OBRA COMPLETADA");
            _service.Save(a, SaveReason.Autosave);
            GameManager b = _service.Load(Factory, TestGames.Config()).Game;
            LogEntry restored = b.Log.FindLatestContaining("OBRA COMPLETADA");
            Assert.IsTrue(restored.IsValid);
            Assert.AreEqual(last.Sequence, restored.Sequence);
            Assert.AreEqual(last.Time, restored.Time);
            Assert.Greater(b.Log.Latest.Sequence, last.Sequence);
        }

        [Test]
        public void OfflineProgressMatchesContinuousPlay()
        {
            GameManager a = PlayedGame();
            _service.Save(a, SaveReason.Shutdown);
            _now = T0.AddHours(2).AddMinutes(30);
            LoadOutcome outcome = _service.Load(Factory, TestGames.Config());
            OfflineReport offline = outcome.Offline;
            Assert.IsTrue(offline.Applied);
            Assert.IsFalse(offline.Capped);
            Assert.AreEqual(9000 * 10, offline.Ticks);
            a.Step(offline.Ticks);
            Assert.AreEqual(a.ComputeStateHash(), outcome.Game.ComputeStateHash(), "La ausencia equivale a jugar a x1.");
            StringAssert.Contains("PARTE DE AUSENCIA: 2H 30M FUERA DE LÍNEA", outcome.Game.Log.FindLatestContaining("PARTE DE AUSENCIA").Message);
        }

        [Test]
        public void OfflineProgressIsCappedAndShortAbsenceIgnored()
        {
            var options = new SaveOptions { OfflineCapHours = 1 };
            var service = new SaveGameService(_storage, options, () => _now);
            GameManager a = GameComposition.CreateGame(TestGames.Config());
            a.Start();
            service.Save(a, SaveReason.Shutdown);
            _now = T0.AddHours(5);
            LoadOutcome outcome = service.Load(Factory, TestGames.Config());
            Assert.IsTrue(outcome.Offline.Capped);
            Assert.AreEqual(36000, outcome.Offline.Ticks);
            StringAssert.Contains("4H 00M NO COMPUTADAS", outcome.Offline.Summary);

            _now = T0.AddSeconds(10);
            LoadOutcome brief = service.Load(Factory, TestGames.Config());
            Assert.IsFalse(brief.Offline.Applied);
        }

        [Test]
        public void TamperedFileFallsBackToBackupThenQuarantines()
        {
            GameManager a = PlayedGame();
            _service.Save(a, SaveReason.Manual);
            string goodTick = a.Engine.CompletedTicks.ToString();
            a.Step(100);
            _service.Save(a, SaveReason.Manual);
            _storage.TryRead("save", out string text);
            _storage.Overwrite("save", text.Substring(0, text.Length - 40));

            LoadOutcome fromBackup = _service.Load(Factory, TestGames.Config());
            Assert.AreEqual(LoadStatus.LoadedFromBackup, fromBackup.Status);
            Assert.AreEqual(long.Parse(goodTick), fromBackup.Game.Engine.CompletedTicks);
            Assert.IsTrue(fromBackup.Game.Log.FindLatestContaining("RESTAURADA DESDE RESPALDO").IsValid);

            _storage.Write("save", "{\"format\":\"RETAGUARDIA-SAVE\"}");
            _storage.Overwrite("save", "basura");
            LoadOutcome failed = _service.Load(Factory, TestGames.Config());
            Assert.AreEqual(LoadStatus.Failed, failed.Status);
            Assert.IsNull(failed.Game);
            Assert.AreEqual("save.corrupt", failed.QuarantinedAs);
            Assert.IsFalse(_storage.Exists("save"));
        }

        [Test]
        public void ChecksumDetectsEditedValues()
        {
            GameManager a = PlayedGame();
            string text = _service.Serialize(a, SaveReason.Manual);
            JsonObject doc = JsonReader.ParseObject(text);
            JsonObject eco = doc.GetObject("game").GetObject("participants").GetObject("eco.state");
            JsonArray scrap = ((JsonObject)eco.GetArray("locations")[0]).GetObject("items").GetArray(ItemKeys.Scrap);
            JsonObject items = ((JsonObject)eco.GetArray("locations")[0]).GetObject("items");
            items.Set(ItemKeys.Scrap, new JsonArray().Add(99999).Add(scrap[1]).Add(scrap[2]).Add(scrap[3]).Add(scrap[4]));
            var ex = Assert.Throws<SaveDataException>(() => SaveDocument.Parse(JsonWriter.Write(doc)));
            StringAssert.Contains("Suma de control", ex.Message);
        }

        [Test]
        public void MigrationChainUpgradesOldSchemasAndRejectsNewer()
        {
            var migrator = new SaveMigrator(3)
                .Register(new DelegateMigration(1, "RENOMBRA CAMPO", d => d.Set("v2", true)))
                .Register(new DelegateMigration(2, "AÑADE CAMPO", d => d.Set("v3", true)));
            var doc = new JsonObject().Set("schema", 1);
            var applied = migrator.Migrate(doc);
            Assert.AreEqual(2, applied.Count);
            Assert.AreEqual(3, doc.GetInt("schema"));
            Assert.IsTrue(doc.GetBool("v2") && doc.GetBool("v3"));

            Assert.Throws<SaveDataException>(() => migrator.Migrate(new JsonObject().Set("schema", 4)));
            Assert.Throws<SaveDataException>(() => new SaveMigrator(3).Migrate(new JsonObject().Set("schema", 1)));
        }

        [Test]
        public void SnapshotRejectsMismatchedSeed()
        {
            GameManager a = PlayedGame(5);
            JsonObject snapshot = GameSnapshot.Capture(a);
            GameManager b = GameComposition.CreateGame(TestGames.Config(6));
            Assert.Throws<SaveDataException>(() => b.StartFromSnapshot(snapshot));
            Assert.AreEqual(GameState.Shutdown, b.State);
        }

        [Test]
        public void UnknownDataProducesWarningsNotFailures()
        {
            GameManager a = PlayedGame();
            JsonObject doc = JsonReader.ParseObject(_service.Serialize(a, SaveReason.Manual));
            JsonObject game = doc.GetObject("game");
            game.GetObject("participants").Set("mod.retirado", new JsonObject().Set("x", 1));
            JsonObject items = ((JsonObject)game.GetObject("participants").GetObject("eco.state").GetArray("locations")[0]).GetObject("items");
            items.Set("res.unobtainium", new JsonArray().Add(1).Add(1).Add(0).Add(0).Add(0));
            doc.Set("checksum", SaveDocument.Checksum(game));
            _storage.Write("save", JsonWriter.Write(doc));
            LoadOutcome outcome = _service.Load(Factory, TestGames.Config());
            Assert.AreEqual(LoadStatus.Loaded, outcome.Status, outcome.Error);
            Assert.AreEqual(2, outcome.Warnings.Count);
            Assert.IsTrue(outcome.Game.Log.FindLatestContaining("RESTAURACIÓN: DATOS SIN DESTINATARIO DESCARTADOS: MOD.RETIRADO").IsValid);
        }

        [Test]
        public void AutosaveFollowsRealTimeInterval()
        {
            GameManager a = GameComposition.CreateGame(TestGames.Config());
            a.Start();
            int saves = 0;
            for (int i = 0; i < 60 * 150; i++)
            {
                if (_service.Update(a, 1.0 / 60.0)) saves++;
            }

            Assert.AreEqual(2, saves);
            Assert.AreEqual(2, _storage.Writes);
            Assert.IsFalse(a.Log.FindLatestContaining("CAMPAÑA ARCHIVADA").IsValid);
        }

        [Test]
        public void FileStorageWritesAtomicallyWithBackup()
        {
            string dir = Path.Combine(Path.GetTempPath(), "retaguardia-save-" + Guid.NewGuid().ToString("N"));
            try
            {
                var storage = new FileSaveStorage(dir);
                Assert.IsFalse(storage.TryRead("save", out _));
                storage.Write("save", "{\"v\":1}");
                storage.Write("save", "{\"v\":2}");
                Assert.IsTrue(storage.TryRead("save", out string current));
                Assert.IsTrue(storage.TryReadBackup("save", out string backup));
                Assert.AreEqual("{\"v\":2}", current);
                Assert.AreEqual("{\"v\":1}", backup);
                Assert.IsFalse(File.Exists(storage.PathOf("save") + ".tmp"));
                Assert.Throws<ArgumentException>(() => storage.PathOf("../fuera"));
                string moved = storage.Quarantine("save");
                Assert.IsTrue(File.Exists(moved));
                Assert.IsFalse(storage.Exists("save"));
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        [Test]
        public void FileRoundTripThroughRealDisk()
        {
            string dir = Path.Combine(Path.GetTempPath(), "retaguardia-save-" + Guid.NewGuid().ToString("N"));
            try
            {
                var service = new SaveGameService(new FileSaveStorage(dir), new SaveOptions(), () => _now);
                GameManager a = PlayedGame();
                Assert.IsTrue(service.Save(a, SaveReason.Manual));
                Assert.IsTrue(a.Log.FindLatestContaining("CAMPAÑA ARCHIVADA").IsValid);
                LoadOutcome outcome = service.Load(Factory, TestGames.Config());
                Assert.AreEqual(a.ComputeStateHash(), outcome.Game.ComputeStateHash());
                SaveHeader header = outcome.Header;
                Assert.AreEqual(SaveDocument.CurrentSchema, header.Schema);
                Assert.AreEqual(GameVersion.Current, header.GameVersion);
                Assert.AreEqual(T0, header.SavedAtUtc);
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}
