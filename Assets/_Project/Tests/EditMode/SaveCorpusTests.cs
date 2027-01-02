using System;
using System.Collections.Generic;
using NUnit.Framework;
using Retaguardia.Combat.Cadre;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using Retaguardia.Progression.Doctrine;
using Retaguardia.Progression.Prestige;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>
    /// Auditoría de persistencia y migración (0.0.93): el corpus de partidas de versiones publicadas se carga sin pérdida,
    /// con el legado íntegro y con recarga estable; el catálogo de persistencia describe la partida; la carga conserva el
    /// original de otra versión, conserva los datos de una versión posterior y resiste archivos dañados.
    /// </summary>
    public sealed class SaveCorpusTests
    {
        private static readonly DateTime T0 = new DateTime(2027, 1, 2, 12, 0, 0, DateTimeKind.Utc);

        private static List<SaveCorpusFile> _corpus;

        private static List<SaveCorpusFile> Corpus => _corpus ?? (_corpus = SaveCorpus.Load());

        private static GameCatalog _catalog;

        private static GameCatalog Catalog => _catalog ?? (_catalog = GameCatalog.Load(new DirectoryCatalogSource(CatalogLocator.FindDirectory())));

        private static GameManager Factory(GameConfig config) => GameComposition.CreateGame(config);

        private static SaveGameService Service(MemorySaveStorage storage, SaveReloadCheck check = SaveReloadCheck.Always)
        {
            var options = new SaveOptions { ApplyOfflineProgress = false, ReloadCheck = check };
            return new SaveGameService(storage, options, () => T0) { AuditFactory = Factory };
        }

        private static LoadOutcome Load(string text, out SaveGameService service, out MemorySaveStorage storage)
        {
            storage = new MemorySaveStorage();
            service = Service(storage);
            storage.Write(service.Options.Slot, text);
            return service.Load(Factory, TestGames.Config());
        }

        private static SaveCorpusFile Pick(string version, char letter)
        {
            foreach (SaveCorpusFile f in Corpus)
            {
                if (f.Version == version && f.Name.EndsWith("_" + letter, StringComparison.Ordinal)) return f;
            }

            Assert.Fail("El corpus no tiene " + version + "_" + letter);
            return null;
        }

        private static int CountCodified(JsonObject participants)
        {
            JsonValue doctrine;
            if (!participants.TryGet("prog.doctrine", out doctrine)) return 0;
            JsonArray docs = ((JsonObject)doctrine).GetArray("documents", true);
            int n = 0;
            for (int i = 0; docs != null && i < docs.Count; i++)
            {
                if (((JsonObject)docs[i]).GetBool("c", false)) n++;
            }

            return n;
        }

        private static string Rewrite(string text, Action<JsonObject> mutate)
        {
            JsonObject doc = JsonReader.ParseObject(text);
            JsonObject game = doc.GetObject("game");
            mutate(doc);
            doc.Set("checksum", SaveDocument.Checksum(game));
            return JsonWriter.Write(doc, false);
        }

        [Test]
        public void CorpusSpansPublishedVersionsAndCampaignLegacy()
        {
            Assert.GreaterOrEqual(Corpus.Count, 30, "Corpus de al menos treinta partidas.");
            var versions = new HashSet<string>();
            int codified = 0, ranks = 0, veterans = 0, regrouped = 0;
            foreach (SaveCorpusFile f in Corpus)
            {
                versions.Add(f.Version);
                JsonObject doc = SaveDocument.Parse(f.Text);
                Assert.AreEqual(f.Version, doc.GetString("gameVersion"), f.Name + ": la versión del nombre es la del archivo.");
                JsonObject p = doc.GetObject("game").GetObject("participants");
                if (CountCodified(p) > 0) codified++;
                JsonValue v;
                if (p.TryGet("prog.tree", out v) && ((JsonObject)v).GetArray("nodes", true) != null && ((JsonObject)v).GetArray("nodes", true).Count > 0) ranks++;
                if (p.TryGet("cmb.cadre", out v) && ((JsonObject)v).GetArray("members", true) != null && ((JsonObject)v).GetArray("members", true).Count > 0) veterans++;
                if (p.TryGet("prog.prestige", out v) && ((JsonObject)v).GetInt("regroups", 0) > 0) regrouped++;
            }

            Assert.GreaterOrEqual(versions.Count, 17, "Diecisiete versiones publicadas.");
            Assert.IsTrue(versions.Contains("0.0.4") && versions.Contains("0.0.91"), "Del primer archivo versionado (0.0.4) a la versión anterior publicada.");
            Assert.Greater(codified, 5, "Partidas con doctrina codificada.");
            Assert.Greater(ranks, 5, "Partidas con rangos del árbol permanente.");
            Assert.Greater(veterans, 5, "Partidas con cuadro de veteranos.");
            Assert.Greater(regrouped, 5, "Partidas tras un repliegue estratégico.");
        }

        [Test]
        public void EveryCorpusSaveLoadsWithoutLossAndReloadsStable()
        {
            foreach (SaveCorpusFile f in Corpus)
            {
                SaveGameService service;
                MemorySaveStorage storage;
                LoadOutcome outcome = Load(f.Text, out service, out storage);
                Assert.AreEqual(LoadStatus.Loaded, outcome.Status, f.Name + ": " + outcome.Error);
                SaveAuditReport a = outcome.Audit;
                Assert.IsNotNull(a, f.Name);
                string why = f.Name + ": " + a.Summary + " | " + string.Join(" / ", a.Findings);
                Assert.AreEqual(f.Version, a.FileVersion, why);
                Assert.AreEqual(-1, a.Direction, why);
                Assert.AreEqual(0, a.Lost, why);
                Assert.AreEqual(0, a.Altered, why);
                Assert.AreEqual(0, a.Missing, why);
                Assert.AreEqual(0, a.Unlisted, why);
                Assert.AreEqual(0, a.Discarded, why);
                Assert.AreEqual(0, a.PrecisionRisks, why);
                Assert.Greater(a.Compared, 100, why);
                Assert.IsTrue(a.LegacyIntact, why);
                Assert.IsTrue(a.ReloadChecked && a.ReloadStable && a.LegacyReloadEqual, why);
                Assert.AreEqual(SaveAuditVerdict.Intact, a.Verdict, why);
                Assert.AreEqual(service.OriginSlot, a.PreservedAs, why);
                Assert.AreEqual(GameSnapshot.Capture(outcome.Game).GetObject("participants").Count, a.Restored + a.New, why + ": cada registro, restaurado o nuevo.");
                outcome.Game.Dispose();
            }
        }

        [Test]
        public void CorpusSavesCarryDoctrineLegacyIntoNewCampaign()
        {
            int checkedSaves = 0;
            foreach (SaveCorpusFile f in Corpus)
            {
                JsonObject participants = SaveDocument.Parse(f.Text).GetObject("game").GetObject("participants");
                int codified = CountCodified(participants);
                if (codified == 0) continue;
                checkedSaves++;
                SaveGameService service;
                MemorySaveStorage storage;
                LoadOutcome outcome = Load(f.Text, out service, out storage);
                GameManager loaded = outcome.Game;
                DoctrineState doctrine = loaded.Context.Services.Get<DoctrineState>();
                Assert.AreEqual(codified, doctrine.CodifiedCount(), f.Name + ": expedientes codificados tras la carga.");

                // El legado que pasaría a la campaña siguiente entra entero en una campaña nueva.
                GameManager next = GameComposition.CreateGame(TestGames.Config(loaded.Config.Seed ^ 0x5A5A));
                next.Start();
                var carry = new Dictionary<string, JsonObject>();
                foreach (object s in loaded.Context.Services.All)
                {
                    if (s is ILegacyParticipant p) carry[p.LegacyKey] = p.CaptureLegacy();
                }

                foreach (object s in next.Context.Services.All)
                {
                    JsonObject c;
                    if (s is ILegacyParticipant p && carry.TryGetValue(p.LegacyKey, out c) && c != null) p.ApplyLegacy(c);
                }

                Assert.AreEqual(codified, next.Context.Services.Get<DoctrineState>().CodifiedCount(), f.Name + ": la doctrina codificada pasa entera.");
                DoctrineTreeState treeBefore = loaded.Context.Services.Get<DoctrineTreeState>();
                Assert.AreEqual(treeBefore.RanksAdopted(), next.Context.Services.Get<DoctrineTreeState>().RanksAdopted(), f.Name + ": los rangos del árbol pasan enteros.");
                Assert.AreEqual(JsonWriter.Write(treeBefore.CaptureLegacy(), false), JsonWriter.Write(next.Context.Services.Get<DoctrineTreeState>().CaptureLegacy(), false), f.Name);
                JsonObject cadre = loaded.Context.Services.Get<CadreState>().CaptureLegacy();
                int carried = cadre.GetArray("front", true).Count + cadre.GetArray("rear", true).Count;
                Assert.AreEqual(carried, next.Context.Services.Get<CadreState>().Members.Count, f.Name + ": el cuadro de veteranos pasa entero.");
                next.Dispose();
                loaded.Dispose();
            }

            Assert.Greater(checkedSaves, 5);
        }

        [Test]
        public void CorpusSavesContinueLikeTheirReload()
        {
            foreach (SaveCorpusFile f in Corpus)
            {
                if (!f.Name.EndsWith("_a", StringComparison.Ordinal)) continue;
                SaveGameService service;
                MemorySaveStorage storage;
                GameManager a = Load(f.Text, out service, out storage).Game;
                Assert.IsTrue(service.Save(a, SaveReason.Manual), f.Name);
                GameManager b = service.Load(Factory, TestGames.Config()).Game;
                Assert.AreEqual(a.ComputeStateHash(), b.ComputeStateHash(), f.Name + ": la recarga es la misma partida.");
                long hours = 2 * 60 * a.Config.TicksPerSecond;
                a.Step(hours);
                b.Step(hours);
                Assert.AreEqual(a.ComputeStateHash(), b.ComputeStateHash(), f.Name + ": dos horas después siguen idénticas.");
                IntegrityInspection inspection = IntegrityInspection.Run(new List<object>(a.Context.Services.All) { a.Context.Modifiers });
                Assert.IsTrue(inspection.Clean, f.Name + ": " + string.Join(" / ", inspection.Findings));
                a.Dispose();
                b.Dispose();
            }
        }

        [Test]
        public void PersistenceCatalogMatchesCorpusVersions()
        {
            PersistenceCatalog catalog = Catalog.Persistence;
            foreach (SaveCorpusFile f in Corpus)
            {
                JsonObject p = SaveDocument.Parse(f.Text).GetObject("game").GetObject("participants");
                foreach (PersistenceDefinition d in catalog.Records)
                {
                    bool expected = GameVersion.Compare(d.Since, f.Version) <= 0;
                    Assert.AreEqual(expected, p.Has(d.Key), f.Name + ": " + d.Key + " (alta " + d.Since + ").");
                }

                foreach (string key in p.Keys)
                {
                    Assert.IsNotNull(catalog.Find(key), f.Name + ": clave sin catalogar " + key);
                }
            }
        }

        [Test]
        public void PersistenceCatalogDeclaresEveryRecordOfTheRunningGame()
        {
            PersistenceCatalog catalog = Catalog.Persistence;
            GameManager game = GameComposition.CreateGame(TestGames.Config());
            game.Start();
            JsonObject participants = GameSnapshot.Capture(game).GetObject("participants");
            var keys = new HashSet<string>(participants.Keys);
            foreach (PersistenceDefinition d in catalog.Records)
            {
                Assert.IsTrue(keys.Contains(d.Key), "Registro catalogado sin participante: " + d.Key);
                Assert.LessOrEqual(GameVersion.Compare(d.Since, GameVersion.Current), 0, d.Key);
                Assert.IsNotNull(catalog.SectionById(d.Section), d.Key);
            }

            foreach (string key in keys)
            {
                PersistenceDefinition d = catalog.Find(key);
                Assert.IsNotNull(d, "Participante sin catalogar: " + key);
                Assert.AreEqual(PersistenceKind.Record, d.Kind, key);
            }

            var legacy = new HashSet<string>();
            foreach (object s in game.Context.Services.All)
            {
                if (s is ILegacyParticipant p) legacy.Add(p.LegacyKey);
            }

            legacy.Add(game.Context.Services.Get<PrestigeState>().SaveKey);
            foreach (PersistenceDefinition d in catalog.Records)
            {
                Assert.AreEqual(legacy.Contains(d.Key), d.Legacy, d.Key + ": marca de legado.");
            }

            Assert.IsTrue(catalog.IsRetired("diag.probe"), "La sonda del banco de pruebas es ajena a la partida.");
            game.Dispose();
        }

        [Test]
        public void LongSentinelsSurviveTheFileAndInexactIntegersAreFlagged()
        {
            var o = new JsonObject().Set("max", long.MaxValue).Set("min", long.MinValue).Set("half", long.MinValue / 2).Set("big", 9007199254740993L);
            JsonObject back = JsonReader.ParseObject(JsonWriter.Write(o, false));
            Assert.AreEqual(long.MaxValue, back.GetLong("max"), "2^63 vuelve como long.MaxValue (antes, en .NET 8, long.MinValue).");
            Assert.AreEqual(long.MinValue, back.GetLong("min"));
            Assert.AreEqual(long.MinValue / 2, back.GetLong("half"));
            Assert.Throws<JsonException>(() => JsonReader.ParseObject("{\"x\":1.8446744073709552E19}").GetLong("x"));
            Assert.IsFalse(SaveAudit.PrecisionRisk(JsonValue.TwoTo63));
            Assert.IsFalse(SaveAudit.PrecisionRisk(-4611686018427387904.0), "Potencia de dos: centinela exacto.");
            Assert.IsFalse(SaveAudit.PrecisionRisk(1e300), "Tope de coma flotante, no un entero de 64 bits.");
            Assert.IsFalse(SaveAudit.PrecisionRisk(123456789.0));
            Assert.IsTrue(SaveAudit.PrecisionRisk(9007199254740994.0));
            Assert.IsTrue(SaveAudit.PrecisionRisk(-123456789012345678.0));
        }

        [Test]
        public void VersionsCompareInReleaseOrder()
        {
            Assert.Less(GameVersion.Compare("0.0.9", "0.0.10"), 0);
            Assert.Greater(GameVersion.Compare("0.1.0", "0.0.99"), 0);
            Assert.AreEqual(0, GameVersion.Compare("0.0.64", "0.0.64"));
            Assert.Less(GameVersion.Compare("", "0.0.4"), 0, "Sin versión: anterior a cualquiera.");
            Assert.IsTrue(GameVersion.IsOlder("0.0.4"));
            Assert.IsTrue(GameVersion.IsNewer("9.0.0"));
            Assert.IsFalse(GameVersion.IsNewer(GameVersion.Current));
            Assert.IsFalse(GameVersion.IsNewer("versión rara"));
            Assert.AreEqual("0.0.64", SaveCorpus.VersionOf("v0_0_64_b"));
        }

        [Test]
        public void OlderFileIsPreservedInOriginSlotBeforeTheFirstRewrite()
        {
            SaveCorpusFile f = Pick("0.0.64", 'b');
            SaveGameService service;
            MemorySaveStorage storage;
            LoadOutcome first = Load(f.Text, out service, out storage);
            string origin;
            Assert.IsTrue(service.TryReadOrigin(out origin));
            Assert.AreEqual(f.Text, origin, "El original, byte a byte.");
            Assert.IsTrue(first.Game.Log.FindLatestContaining("ARCHIVO ORIGINAL DE LA VERSIÓN 0.0.64 CONSERVADO").IsValid);

            Assert.IsTrue(service.Save(first.Game, SaveReason.Manual));
            LoadOutcome second = service.Load(Factory, TestGames.Config());
            Assert.AreEqual(0, second.Audit.Direction, "El archivo ya es de esta versión.");
            Assert.AreEqual(string.Empty, second.Audit.PreservedAs, "Misma versión: la copia de origen no se toca.");
            Assert.AreEqual(SaveAuditVerdict.Intact, second.Audit.Verdict, second.Audit.Summary);
            Assert.AreEqual(SaveReloadCheck.OtherVersions, new SaveOptions().ReloadCheck, "Por defecto, recarga de comprobación solo para archivos de otra versión.");
            Assert.IsTrue(service.TryReadOrigin(out origin));
            Assert.AreEqual(f.Text, origin, "La copia de origen sigue siendo la de 0.0.64.");
            Assert.AreEqual(second.Game.ComputeStateHash(), first.Game.ComputeStateHash());
        }

        [Test]
        public void NewerVersionFileKeepsRecordsThisVersionCannotRead()
        {
            GameManager game = GameComposition.CreateGame(TestGames.Config(9));
            game.Start();
            game.Step(3000);
            var storage = new MemorySaveStorage();
            SaveGameService service = Service(storage);
            string text = Rewrite(service.Serialize(game, SaveReason.Manual), doc =>
            {
                doc.Set("gameVersion", "0.9.0");
                doc.GetObject("game").GetObject("participants").Set("fut.convoys", new JsonObject().Set("lanes", new JsonArray().Add(new JsonObject().Set("id", "a").Set("v", 3))));
            });
            storage.Write(service.Options.Slot, text);
            LoadOutcome outcome = service.Load(Factory, TestGames.Config());
            Assert.AreEqual(LoadStatus.Loaded, outcome.Status, outcome.Error);
            SaveAuditReport a = outcome.Audit;
            Assert.AreEqual(1, a.Direction);
            Assert.AreEqual(1, a.Retained, a.Summary);
            Assert.AreEqual(SaveAuditStatus.Retained, a.Entry("fut.convoys").Status);
            Assert.AreEqual(SaveAuditVerdict.Intact, a.Verdict, a.Summary);
            Assert.IsTrue(a.ReloadStable, a.Summary);
            Assert.IsTrue(outcome.Game.Log.FindLatestContaining("DATOS SIN DESTINATARIO CONSERVADOS: fut.convoys").IsValid);

            Assert.IsTrue(service.Save(outcome.Game, SaveReason.Manual));
            string saved;
            Assert.IsTrue(storage.TryRead(service.Options.Slot, out saved));
            JsonObject kept = SaveDocument.Parse(saved).GetObject("game").GetObject("participants").GetObject("fut.convoys");
            Assert.AreEqual("{\"lanes\":[{\"id\":\"a\",\"v\":3}]}", JsonWriter.Write(kept, false), "Se reescribe tal cual.");
            game.Dispose();
        }

        [Test]
        public void OrphansFromThisVersionAreDiscardedWithReserveAndRetiredOnesSilently()
        {
            GameManager game = GameComposition.CreateGame(TestGames.Config(10));
            game.Start();
            game.Step(1200);
            var storage = new MemorySaveStorage();
            SaveGameService service = Service(storage);
            string text = service.Serialize(game, SaveReason.Manual);

            storage.Write(service.Options.Slot, Rewrite(text, doc => doc.GetObject("game").GetObject("participants").Set("diag.probe", new JsonObject().Set("n", 4))));
            SaveAuditReport retired = service.Load(Factory, TestGames.Config()).Audit;
            Assert.AreEqual(1, retired.Retired);
            Assert.AreEqual(SaveAuditVerdict.Intact, retired.Verdict, "Un registro retirado no es una reserva.");

            storage.Write(service.Options.Slot, Rewrite(text, doc => doc.GetObject("game").GetObject("participants").Set("mod.desconocido", new JsonObject().Set("n", 4))));
            SaveAuditReport orphan = service.Load(Factory, TestGames.Config()).Audit;
            Assert.AreEqual(1, orphan.Discarded);
            Assert.AreEqual(SaveAuditVerdict.Reserved, orphan.Verdict);
            Assert.That(orphan.Findings, Has.Some.Contains("DESCARTADO mod.desconocido"));
            game.Dispose();
        }

        [Test]
        public void RecordMissingFromItsVersionIsReportedAsDamage()
        {
            SaveCorpusFile f = Pick("0.0.91", 'b');
            string text = Rewrite(f.Text, doc => doc.GetObject("game").GetObject("participants").Remove("prog.doctrine"));
            SaveGameService service;
            MemorySaveStorage storage;
            LoadOutcome outcome = Load(text, out service, out storage);
            Assert.AreEqual(LoadStatus.Loaded, outcome.Status, "La partida arranca; el parte dice qué falta.");
            SaveAuditReport a = outcome.Audit;
            Assert.AreEqual(1, a.Missing, a.Summary);
            Assert.AreEqual(SaveAuditStatus.Missing, a.Entry("prog.doctrine").Status);
            Assert.IsFalse(a.LegacyIntact, "Los expedientes de doctrina son legado.");
            Assert.AreEqual(SaveAuditVerdict.Damaged, a.Verdict);
            Assert.That(a.Findings, Has.Some.Contains("AUSENTE EXPEDIENTES DE DOCTRINA"));
            Assert.IsTrue(outcome.Game.Log.FindLatestContaining("PARTIDA CON DAÑOS").IsValid);
        }

        [Test]
        public void FieldComparisonSeparatesLossAlterationAndTrimmedDefaults()
        {
            SaveCorpusFile f = Pick("0.0.91", 'b');
            JsonObject doc = SaveDocument.Parse(f.Text);
            GameManager game = Factory(TestGames.Config(SaveDocument.ReadHeader(doc).Seed));
            RestoreContext restore = game.StartFromSnapshot(doc.GetObject("game"));
            SaveAuditReport clean = SaveAudit.Inspect(doc.GetObject("game"), SaveDocument.ReadHeader(doc), game, restore);
            Assert.AreEqual(0, clean.Lost + clean.Altered, string.Join(" / ", clean.Findings));

            // Se coteja la partida viva con una copia del archivo manipulada: un campo con valor de más (pérdida), un valor
            // cambiado (alteración) y una línea en blanco (recorte, no pérdida).
            JsonObject tampered = JsonReader.ParseObject(JsonWriter.Write(doc.GetObject("game"), false));
            JsonObject docs = tampered.GetObject("participants").GetObject("prog.doctrine");
            docs.Set("reservaDelMando", 7);
            JsonObject firstCodified = null;
            JsonArray list = docs.GetArray("documents");
            for (int i = 0; i < list.Count && firstCodified == null; i++)
            {
                if (((JsonObject)list[i]).GetBool("c", false)) firstCodified = (JsonObject)list[i];
            }

            firstCodified.Set("ca", firstCodified.GetLong("ca") + 60);
            tampered.GetObject("participants").GetObject("prog.tree").Set("lineaVacia", new JsonObject().Set("n", 0).Set("x", false));
            SaveAuditReport a = SaveAudit.Inspect(tampered, SaveDocument.ReadHeader(doc), game, restore);
            Assert.AreEqual(1, a.Lost, string.Join(" / ", a.Findings));
            Assert.AreEqual(1, a.Altered, string.Join(" / ", a.Findings));
            Assert.AreEqual(2, a.Trimmed);
            Assert.AreEqual(SaveAuditVerdict.Damaged, a.Verdict);
            Assert.IsFalse(a.LegacyIntact);
            Assert.That(a.Findings, Has.Some.Contains("PERDIDO prog.doctrine.reservaDelMando"));
            Assert.That(a.Findings, Has.Some.Contains("ALTERADO prog.doctrine.documents[id=" + firstCodified.GetString("id") + "].ca"));
            game.Dispose();
        }

        [Test]
        public void DamagedFilesNeverEscapeAsExceptions()
        {
            SaveCorpusFile f = Pick("0.0.88", 'c');
            string good = f.Text;
            var drills = new Dictionary<string, string>
            {
                { "TRUNCADO", good.Substring(0, good.Length / 2) },
                { "BYTE CAMBIADO", good.Substring(0, good.Length / 3) + (good[good.Length / 3] == '1' ? '2' : '1') + good.Substring(good.Length / 3 + 1) },
                { "ESQUEMA FUTURO", Rewrite(good, d => d.Set("schema", SaveDocument.CurrentSchema + 1)) },
                { "TIPO CAMBIADO", Rewrite(good, d => d.GetObject("game").GetObject("participants").GetObject("prog.doctrine").Set("documents", "texto")) },
                { "SIN PARTICIPANTES", Rewrite(good, d => d.GetObject("game").Remove("participants")) },
                { "VACÍO", string.Empty },
            };
            foreach (KeyValuePair<string, string> drill in drills)
            {
                var storage = new MemorySaveStorage();
                SaveGameService service = Service(storage);
                storage.Write(service.Options.Slot, good);
                storage.Write(service.Options.Slot, drill.Value); // el bueno pasa a ser el respaldo
                LoadOutcome outcome = null;
                Assert.DoesNotThrow(() => outcome = service.Load(Factory, TestGames.Config()), drill.Key);
                Assert.AreEqual(LoadStatus.LoadedFromBackup, outcome.Status, drill.Key + ": " + outcome.Error);
                Assert.AreEqual(SaveAuditVerdict.Intact, outcome.Audit.Verdict, drill.Key + ": el respaldo es la partida buena.");
                outcome.Game.Dispose();

                var lone = new MemorySaveStorage();
                SaveGameService alone = Service(lone);
                lone.Write(alone.Options.Slot, drill.Value);
                LoadOutcome failed = null;
                Assert.DoesNotThrow(() => failed = alone.Load(Factory, TestGames.Config()), drill.Key);
                Assert.AreEqual(LoadStatus.Failed, failed.Status, drill.Key);
                Assert.IsNull(failed.Game, drill.Key);
                Assert.IsNotNull(failed.QuarantinedAs, drill.Key + ": el archivo dañado se aparta.");
            }
        }

        [Test]
        public void LoadReportsTheAuditOnRadioAndInTheArchiveTab()
        {
            SaveCorpusFile f = Pick("0.0.64", 'b');
            SaveGameService service;
            MemorySaveStorage storage;
            LoadOutcome outcome = Load(f.Text, out service, out storage);
            GameManager game = outcome.Game;
            Assert.IsTrue(game.Log.FindLatestContaining("AUDITORÍA DE CARGA: ARCHIVO 0.0.64 (ESQUEMA 1) EN " + GameVersion.Current).IsValid);
            Assert.IsTrue(game.Log.FindLatestContaining("SUBSISTEMA(S) SIN DATOS EN EL ARCHIVO: ARRANCAN CON SU ESTADO INICIAL").IsValid, "Un solo parte para los registros nuevos.");
            Assert.IsFalse(game.Log.FindLatestContaining("RESTAURACIÓN: SIN DATOS GUARDADOS PARA").IsValid, "Sin un parte prioritario por registro nuevo.");

            var model = new ArchiveModel();
            model.Refresh(game, service, outcome);
            var rows = new Dictionary<string, string>();
            foreach (KeyValuePair<string, string> r in model.AuditRows) rows[r.Key] = r.Value;
            StringAssert.Contains("VERSIÓN 0.0.64", rows["ORIGEN"]);
            StringAssert.Contains("VERSIÓN ANTERIOR", rows["ORIGEN"]);
            StringAssert.Contains("0 AUSENTES", rows["REGISTROS"]);
            StringAssert.Contains("0 PERDIDOS · 0 ALTERADOS", rows["CAMPOS COTEJADOS"]);
            StringAssert.Contains("HUELLA ESTABLE", rows["RECARGA"]);
            StringAssert.Contains("8 EXPEDIENTES CODIFICADOS", rows["LEGADO DE CAMPAÑA"]);
            StringAssert.Contains("11 VETERANOS", rows["LEGADO DE CAMPAÑA"]);
            Assert.AreEqual("RANURA DE ORIGEN", rows["COPIA DE ORIGEN"]);
            Assert.AreEqual("PARTIDA ÍNTEGRA", rows["VEREDICTO"]);
            StringAssert.Contains("REGISTROS NUEVOS DESDE 0.0.64", model.AuditText);
            StringAssert.Contains("JEFATURA DE ESTADO MAYOR (0.0.70)", model.AuditText);
            StringAssert.Contains("SIN HALLAZGOS", model.AuditText);
            Assert.IsFalse(model.AuditDamaged);

            var fresh = new ArchiveModel();
            fresh.Refresh(game, service, null);
            Assert.AreEqual(0, fresh.AuditRows.Count);
            StringAssert.Contains("NADA QUE AUDITAR", fresh.AuditText);
            game.Dispose();
        }

        [Test]
        public void ArchiveTabRereadsTheCampaignLegacyEachMinuteWithoutAllocating()
        {
            // 0.0.96: el renglón LEGADO DE CAMPAÑA se relee una vez por minuto de campaña compuesto en el búfer del panel.
            // Dice lo mismo que LegacyLine, con el legado íntegro o con daños, y conserva su cadena mientras no cambia. Lo
            // que asigna se mide contra otro panel sin carga en el mismo cuadro: las filas del ciclo y de la hora cambian
            // cada minuto en los dos por igual.
            foreach (bool damaged in new[] { false, true })
            {
                SaveCorpusFile f = Pick(damaged ? "0.0.91" : "0.0.64", 'b');
                string text = damaged ? Rewrite(f.Text, doc => doc.GetObject("game").GetObject("participants").Remove("prog.doctrine")) : f.Text;
                LoadOutcome outcome = Load(text, out SaveGameService _, out MemorySaveStorage _);
                GameManager game = outcome.Game;
                GameManager other = Factory(TestGames.Config());
                try
                {
                    SaveAuditReport audit = outcome.Audit;
                    Assert.AreEqual(!damaged, audit.LegacyIntact);
                    var model = new ArchiveModel();
                    var plain = new ArchiveModel();
                    for (int i = 0; i < 2; i++)
                    {
                        model.Refresh(game, null, outcome);
                        plain.Refresh(game, null, null);
                    }

                    string first = Legacy(model);
                    Assert.AreEqual(ArchiveModel.LegacyLine(game, audit), first);
                    StringAssert.StartsWith(damaged ? "CON DAÑOS · CAMPAÑA " : "ÍNTEGRO (", first);

                    long extra = long.MinValue;
                    int kept = 0;
                    for (int minute = 0; minute < 20; minute++)
                    {
                        string previous = Legacy(model);
                        game.Step(game.Config.TicksPerSecond);
                        long before = GC.GetAllocatedBytesForCurrentThread();
                        model.Refresh(game, null, outcome);
                        long mid = GC.GetAllocatedBytesForCurrentThread();
                        plain.Refresh(game, null, null);
                        long after = GC.GetAllocatedBytesForCurrentThread();
                        extra = Math.Max(extra, (mid - before) - (after - mid));
                        string now = Legacy(model);
                        Assert.AreEqual(ArchiveModel.LegacyLine(game, audit), now, "minuto " + minute);
                        if (now == previous)
                        {
                            Assert.AreSame(previous, now, "minuto " + minute + ": el mismo legado conserva su cadena.");
                            kept++;
                        }
                    }

                    Assert.Greater(kept, 0);
                    Assert.AreEqual(0, extra, "Releer el legado cada minuto no asigna.");

                    // Otra partida con la misma carga: el legado cambia y el renglón lo dice.
                    other.Start();
                    model.Refresh(other, null, outcome);
                    Assert.AreEqual(ArchiveModel.LegacyLine(other, audit), Legacy(model));
                    Assert.AreNotEqual(first, Legacy(model));
                }
                finally
                {
                    other.Dispose();
                    game.Dispose();
                }
            }

            static string Legacy(ArchiveModel m)
            {
                foreach (KeyValuePair<string, string> r in m.AuditRows)
                {
                    if (r.Key == "LEGADO DE CAMPAÑA") return r.Value;
                }

                Assert.Fail("Sin renglón LEGADO DE CAMPAÑA.");
                return null;
            }
        }
    }
}
