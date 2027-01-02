using System;
using System.IO;
using System.Text;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.83: código de campaña, carpeta de exportación, importación con campaña apartada y panel de la consola.</summary>
    public sealed class CampaignTransferTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc);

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

        private static GameManager Played(ulong seed, int ticks)
        {
            GameManager game = GameComposition.CreateGame(TestGames.Config(seed));
            game.Start();
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            game.Enqueue(new GrantItemsCommand(EconomyState.BaseLocationId, ItemBundle.Single(eco.Catalog.Require(ItemKeys.Scrap), 250), "PRUEBA"));
            game.Step(ticks);
            return game;
        }

        private static string Decode(string code)
        {
            string text, error;
            bool raw;
            Assert.IsTrue(CampaignCode.TryDecode(code, out text, out raw, out error), error);
            return text;
        }

        [Test]
        public void CodeRoundTripsTheSaveTextExactlyAndCompresses()
        {
            GameManager game = Played(41, 3000);
            string save = _service.Serialize(game, SaveReason.Manual);
            string code = CampaignCode.Encode(save);
            StringAssert.StartsWith(CampaignCode.Prefix, code);
            Assert.AreEqual(save, Decode(code));
            Assert.Less(code.Length, save.Length / 2, "El código comprimido ocupa menos de la mitad del archivo de partida.");
            foreach (char c in code.Substring(CampaignCode.Prefix.Length))
            {
                Assert.IsTrue(char.IsLetterOrDigit(c) || c == '-' || c == '_', "Alfabeto Base64 URL sin relleno: '" + c + "'.");
            }
        }

        [Test]
        public void ReaderToleratesWrappingStandardAlphabetSurroundingTextAndRawJson()
        {
            GameManager game = Played(42, 1200);
            string save = _service.Serialize(game, SaveReason.Manual);
            string code = CampaignCode.Encode(save);

            var wrapped = new StringBuilder("  \r\n");
            for (int i = 0; i < code.Length; i += 50) wrapped.Append(code, i, Math.Min(50, code.Length - i)).Append("\r\n    ");
            Assert.AreEqual(save, Decode(wrapped.ToString()), "Saltos de línea y sangría de correo.");

            string standard = code.Replace('-', '+').Replace('_', '/');
            int pad = (4 - (standard.Length - CampaignCode.Prefix.Length) % 4) % 4;
            Assert.AreEqual(save, Decode(standard + new string('=', pad)), "Alfabeto Base64 normal con relleno.");

            string sheet = CampaignCode.Sheet(code, SaveDocument.ReadHeader(SaveDocument.Parse(save)));
            StringAssert.Contains("RETAGUARDIA · CÓDIGO DE CAMPAÑA", sheet);
            StringAssert.Contains("HUELLA " + CampaignCode.Fingerprint(code), sheet);
            foreach (string line in sheet.Split('\n')) Assert.LessOrEqual(line.Length, Math.Max(CampaignCode.LineWidth, 120));
            Assert.AreEqual(save, Decode("Copia de seguridad del jueves:\n" + sheet + "Fin de la copia."), "La hoja entera, con texto alrededor.");
            var quoted = new StringBuilder("> ");
            for (int i = 0; i < code.Length; i += 60) quoted.Append(code, i, Math.Min(60, code.Length - i)).Append("\n> ");
            Assert.AreEqual(save, Decode(quoted + "Recibido."), "Código citado en una respuesta de correo.");
            string text0, code0, error0;
            bool raw0;
            Assert.IsTrue(CampaignCode.TryDecode(quoted.ToString(), out text0, out raw0, out code0, out error0), error0);
            Assert.AreEqual(code, code0, "El código canónico sale igual que el exportado: misma huella.");

            string text, error;
            bool raw;
            Assert.IsTrue(CampaignCode.TryDecode("\uFEFF" + save, out text, out raw, out error));
            Assert.IsTrue(raw);
            Assert.AreEqual(save, text, "El archivo de partida en JSON se acepta tal cual.");
        }

        [Test]
        public void DamagedTruncatedForeignAndOversizedCodesAreRefusedWithAReason()
        {
            GameManager game = Played(43, 1200);
            string code = CampaignCode.Encode(_service.Serialize(game, SaveReason.Manual));
            string text, error;
            bool raw;

            Assert.IsFalse(CampaignCode.TryDecode("   ", out text, out raw, out error));
            StringAssert.Contains("VACÍO", error);
            Assert.IsFalse(CampaignCode.TryDecode("Hola, mando. Sin novedad.", out text, out raw, out error));
            StringAssert.Contains("NO ES UN CÓDIGO", error);

            Assert.IsFalse(CampaignCode.TryDecode(code.Substring(0, code.Length * 2 / 3), out text, out raw, out error), "Código cortado.");
            Assert.IsNull(text);
            StringAssert.StartsWith("CÓDIGO", error);

            int refused = 0;
            for (int k = 0; k < 40; k++)
            {
                int at = CampaignCode.Prefix.Length + 9 + (k * 7919) % (code.Length - CampaignCode.Prefix.Length - 10);
                char swap = code[at] == 'A' ? 'B' : 'A';
                string bent = code.Substring(0, at) + swap + code.Substring(at + 1);
                if (!CampaignCode.TryDecode(bent, out text, out raw, out error)) refused++;
            }

            Assert.AreEqual(40, refused, "Un solo carácter alterado invalida el código (CRC o compresión).");

            byte[] bomb = { 0x7F, 0xFF, 0xFF, 0xFF, 0, 0, 0, 0, 0, 0, 0, 9, 1, 2, 3 };
            string huge = CampaignCode.Prefix + Convert.ToBase64String(bomb).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            Assert.IsFalse(CampaignCode.TryDecode(huge, out text, out raw, out error));
            StringAssert.Contains("FUERA DE LÍMITE", error, "Una longitud declarada desmesurada se rechaza sin reservar memoria.");
        }

        [Test]
        public void AnAlteredCodeIsRefusedOrGivesTheSameDocumentCharacterForCharacter()
        {
            // 0.0.93: DEFLATE admite a veces otro código para el mismo documento (una referencia hacia atrás que apunta a otra
            // copia de los mismos bytes). El CRC protege la partida, no el código: lo que se admite ha de ser la partida intacta.
            string save = _service.Serialize(Played(43, 1200), SaveReason.Manual);
            string code = CampaignCode.Encode(save);
            const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";
            var rng = new Random(0x5A17);
            int refused = 0, intact = 0;
            for (int k = 0; k < 3000; k++)
            {
                int at = CampaignCode.Prefix.Length + rng.Next(code.Length - CampaignCode.Prefix.Length - 2);
                char now = alphabet[(alphabet.IndexOf(code[at]) + 1 + rng.Next(alphabet.Length - 1)) % alphabet.Length];
                string bent = code.Substring(0, at) + now + code.Substring(at + 1);
                if (!CampaignCode.TryDecode(bent, out string text, out bool raw, out string error))
                {
                    StringAssert.StartsWith("CÓDIGO", error);
                    refused++;
                    continue;
                }

                Assert.IsFalse(raw);
                Assert.AreEqual(save, text, "Un código alterado que se admite da la partida intacta, carácter a carácter (posición " + at + ").");
                intact++;
            }

            Assert.AreEqual(3000, refused + intact);
            Assert.Greater(refused, 2970, "Casi todo carácter alterado se rechaza (" + intact + " dan la partida intacta).");

            // En un documento muy repetitivo el caso aparece a menudo: barrido completo de un código corto.
            var repeated = new StringBuilder();
            for (int i = 0; i < 400; i++) repeated.Append("{\"t\":").Append(i % 7).Append(",\"x\":\"AAAA\"},");
            string doc = repeated.ToString();
            string shortCode = CampaignCode.Encode(doc);
            int shortRefused = 0, shortIntact = 0;
            for (int at = CampaignCode.Prefix.Length + 16; at < shortCode.Length - 2; at++)
            {
                foreach (char now in alphabet)
                {
                    if (now == shortCode[at]) continue;
                    string bent = shortCode.Substring(0, at) + now + shortCode.Substring(at + 1);
                    if (!CampaignCode.TryDecode(bent, out string text, out bool _, out string _))
                    {
                        shortRefused++;
                        continue;
                    }

                    Assert.AreEqual(doc, text, "Admitido solo con el documento intacto (posición " + at + ", " + now + ").");
                    shortIntact++;
                }
            }

            Assert.Greater(shortIntact, 0, "Hay códigos distintos que dan el mismo documento.");
            Assert.Greater(shortRefused, 50 * shortIntact);
        }

        [Test]
        public void InspectionChecksTheCampaignAndRefusesLaterSchemas()
        {
            GameManager game = Played(44, 1500);
            string code = _service.ExportCode(game, out SaveHeader header);
            Assert.AreEqual(1, _service.ExportCount);
            StringAssert.Contains("CAMPAÑA EXPORTADA", game.Log.Latest.Message);
            Assert.AreEqual(game.CurrentTime.ToString(), header.CampaignTime);

            TransferPreview ok = CampaignTransfer.Inspect(code, null);
            Assert.IsTrue(ok.Valid, ok.Error);
            Assert.AreEqual(CampaignTransfer.Clipboard, ok.Source);
            Assert.AreEqual(44UL, ok.Header.Seed);
            Assert.AreEqual(game.Engine.CompletedTicks, ok.Header.Tick);
            Assert.AreEqual(CampaignCode.Fingerprint(code), ok.Fingerprint);
            Assert.AreEqual(0, ok.PendingMigrations);
            Assert.IsFalse(ok.OtherVersion);

            JsonObject doc = JsonReader.ParseObject(Decode(code));
            doc.Set("schema", SaveDocument.CurrentSchema + 1);
            TransferPreview later = CampaignTransfer.Inspect(CampaignCode.Encode(JsonWriter.Write(doc, false)), "PRUEBA.rtg");
            Assert.IsFalse(later.Valid);
            StringAssert.Contains("ESQUEMA POSTERIOR", later.Error);

            JsonObject edited = JsonReader.ParseObject(Decode(code));
            edited.GetObject("game").Set("editado", true);
            TransferPreview forged = CampaignTransfer.Inspect(CampaignCode.Encode(JsonWriter.Write(edited, false)), "PRUEBA.rtg");
            Assert.IsFalse(forged.Valid, "La suma de control de la partida detecta la edición aunque el código sea íntegro.");
            StringAssert.Contains("SUMA DE CONTROL", forged.Error);
        }

        [Test]
        public void ImportSetsAsideTheRunningCampaignAndContinuesTheImportedOneIdentically()
        {
            GameManager source = Played(45, 6000);
            string code = _service.ExportCode(source, out SaveHeader _);
            ulong exportedHash = source.ComputeStateHash();
            long exportedTicks = source.Engine.CompletedTicks;

            GameManager current = Played(46, 2400);
            ulong currentHash = current.ComputeStateHash();
            _service.Save(current, SaveReason.Manual);
            _now = T0.AddDays(3);

            ImportOutcome outcome = _service.Import(current, CampaignTransfer.Inspect(code, null), Factory, TestGames.Config());
            Assert.IsTrue(outcome.Executed, outcome.Detail);
            Assert.IsTrue(outcome.PreviousArchived);
            Assert.IsTrue(outcome.Saved);
            GameManager imported = outcome.Game;
            Assert.AreEqual(GameState.Running, imported.State);
            Assert.AreEqual(45UL, imported.Config.Seed);
            Assert.AreEqual(exportedTicks, imported.Engine.CompletedTicks, "Sin cómputo de ausencia: la campaña sigue desde el código.");
            Assert.AreEqual(exportedHash, imported.ComputeStateHash());
            Assert.IsNull(outcome.Load.Offline);
            Assert.AreEqual(CampaignTransfer.Clipboard, outcome.Load.ImportedFrom);
            StringAssert.StartsWith("CAMPAÑA IMPORTADA DESDE " + CampaignTransfer.Clipboard, imported.Log.Latest.Message);
            StringAssert.Contains("CAMPAÑA IMPORTADA DESDE", ArchiveModel.Describe(outcome.Load));

            source.Step(3000);
            imported.Step(3000);
            Assert.AreEqual(source.ComputeStateHash(), imported.ComputeStateHash(), "La campaña importada sigue igual que la original.");

            string main;
            Assert.IsTrue(_storage.TryRead(_service.Options.Slot, out main));
            Assert.AreEqual(45UL, SaveDocument.ReadHeader(SaveDocument.Parse(main)).Seed, "La ranura principal guarda la importada.");
            string previous;
            Assert.IsTrue(_service.TryReadPrevious(out previous));
            Assert.AreEqual(1, _service.PreviousRevision);
            TransferPreview back = CampaignTransfer.Inspect(previous, TransferModel.PreviousSource);
            Assert.IsTrue(back.Valid, back.Error);
            Assert.AreEqual(46UL, back.Header.Seed);

            ImportOutcome undo = _service.Import(imported, back, Factory, TestGames.Config());
            Assert.IsTrue(undo.Executed, undo.Detail);
            Assert.AreEqual(currentHash, undo.Game.ComputeStateHash(), "La campaña apartada se recupera intacta.");
            Assert.IsTrue(_service.TryReadPrevious(out previous));
            Assert.AreEqual(45UL, SaveDocument.ReadHeader(SaveDocument.Parse(previous)).Seed, "Recuperar intercambia: la importada pasa a apartada.");
        }

        [Test]
        public void RefusedImportLeavesTheRunningCampaignUntouched()
        {
            GameManager current = Played(47, 1800);
            ulong hash = current.ComputeStateHash();
            ImportOutcome outcome = _service.Import(current, CampaignTransfer.Inspect("RTG1.AAAA", null), Factory, TestGames.Config());
            Assert.IsFalse(outcome.Executed);
            StringAssert.StartsWith("IMPORTACIÓN RECHAZADA", outcome.Detail);
            Assert.AreEqual(GameState.Running, current.State);
            Assert.AreEqual(hash, current.ComputeStateHash());
            Assert.IsFalse(_service.TryReadPrevious(out string _), "Sin partida válida no se aparta nada.");
            Assert.AreEqual(0, _storage.Writes);
        }

        [Test]
        public void FileStoreWritesListsAndReadsOnlyPlainNamesInsideItsFolder()
        {
            string dir = Path.Combine(Path.GetTempPath(), "rtg-exports-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new CampaignFileStore(dir);
                Assert.AreEqual(0, store.List(6).Count, "Sin carpeta todavía: lista vacía.");
                GameManager game = Played(48, 1200);
                string code = _service.ExportCode(game, out SaveHeader header);
                string sheet = CampaignCode.Sheet(code, header);
                string first = store.Write(header, sheet, T0);
                string second = store.Write(header, sheet, T0);
                StringAssert.StartsWith("RTG_", first);
                StringAssert.EndsWith(CampaignFileStore.Extension, first);
                Assert.AreNotEqual(first, second, "Mismo instante: el segundo lleva sufijo y no sobrescribe.");
                File.WriteAllText(Path.Combine(dir, "notas.doc"), "no listado");
                Assert.AreEqual(2, store.List(6).Count);

                string text, error;
                Assert.IsTrue(store.TryRead(first, out text, out error), error);
                TransferPreview p = CampaignTransfer.Inspect(text, first);
                Assert.IsTrue(p.Valid, p.Error);
                Assert.AreEqual(first, p.Source);

                Assert.IsFalse(store.TryRead("../save.json", out text, out error));
                StringAssert.Contains("NO ADMITIDO", error);
                Assert.IsFalse(store.TryRead("notas.doc", out text, out error));
                Assert.IsFalse(store.TryRead("falta.rtg", out text, out error));
                StringAssert.Contains("NO ENCONTRADO", error);
                Assert.IsFalse(CampaignFileStore.IsPlainName("C:\\save.rtg"));
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        [Test]
        public void PanelModelExaminesArmsConfirmsWithinTheWindowAndExpires()
        {
            GameManager game = Played(49, 1200);
            var model = new TransferModel();
            model.Refresh(game, _service, 0);
            Assert.IsTrue(model.CanExport);
            Assert.IsFalse(model.HasPrevious);
            string code = model.Export(game, _service);
            Assert.NotNull(code);
            model.Copied();
            Assert.AreEqual(TransferTone.Done, model.StatusTone);
            StringAssert.Contains("HUELLA " + CampaignCode.Fingerprint(code), model.ExportText);

            model.Stage("texto cualquiera", CampaignTransfer.Clipboard, game);
            Assert.IsFalse(model.CanImport);
            Assert.AreEqual(TransferTone.Fault, model.StatusTone);
            Assert.IsFalse(model.Confirm(1), "Sin partida válida no hay orden.");

            model.Stage(code, CampaignTransfer.Clipboard, game);
            Assert.IsTrue(model.CanImport);
            Assert.Greater(model.PreviewRows.Count, 6);
            StringAssert.Contains("MISMA CAMPAÑA", model.ImpactText);
            StringAssert.Contains("SIN CÓMPUTO DE AUSENCIA", model.ImpactText);
            Assert.IsFalse(model.Confirm(10), "Primer paso: arma.");
            Assert.IsTrue(model.Armed);
            StringAssert.StartsWith("CONFIRMAR IMPORTACIÓN", model.ImportLabel);
            model.Refresh(game, _service, 10 + TransferModel.ArmSeconds + 0.5);
            Assert.IsFalse(model.Armed, "Vence el plazo.");
            Assert.AreEqual("IMPORTAR", model.ImportLabel);
            Assert.IsFalse(model.Confirm(30));
            Assert.IsTrue(model.Confirm(35), "Segundo paso dentro del plazo: se cursa.");
            Assert.IsFalse(model.Armed);

            model.Cancel();
            Assert.IsNull(model.Staged);
            Assert.AreEqual(0, model.PreviewRows.Count);

            _service.Import(game, CampaignTransfer.Inspect(code, null), Factory, TestGames.Config());
            int revision = model.Revision;
            model.Refresh(game, _service, 40);
            Assert.IsTrue(model.HasPrevious, "La campaña apartada aparece tras una importación.");
            Assert.Greater(model.Revision, revision);
            revision = model.Revision;
            model.Refresh(game, _service, 41);
            Assert.AreEqual(revision, model.Revision, "Sin cambios no se relee la apartada ni se repinta.");
        }
    }
}
