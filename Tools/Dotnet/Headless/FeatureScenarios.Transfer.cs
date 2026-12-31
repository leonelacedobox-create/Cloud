using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        /// <summary>Jornadas de campaña del escenario de exportación e importación.</summary>
        private const int XfDays = 4;

        /// <summary>Cada cuántos minutos se exporta un código de campaña.</summary>
        private const int XfExportEvery = 360;

        /// <summary>Minutos que la gemela importada y la original siguen a la par tras cada importación.</summary>
        private const int XfFollowMinutes = 240;

        /// <summary>Caracteres alterados de uno en uno sobre el último código.</summary>
        private const int XfMutations = 240;

        private static void Transfer(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            game.Start();
            game.Step(1);
            int tps = game.Config.TicksPerSecond;
            DateTime clock = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
            var storage = new MemorySaveStorage();
            var saves = new SaveGameService(storage, new SaveOptions { ApplyOfflineProgress = true }, () => clock);
            string dir = Path.Combine(Path.GetTempPath(), "rtg-transfer-" + seed.ToString("X", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            var files = new CampaignFileStore(dir);
            var model = new TransferModel();

            int exports = 0, exact = 0, twins = 0, twinsSame = 0, followSame = 0, sheetsOk = 0, wrappedOk = 0;
            long saveBytes = 0, codeChars = 0, maxSave = 0, maxCode = 0;
            double encodeMs = 0, decodeMs = 0, inspectMs = 0, worstRoundMs = 0;
            string lastCode = null, firstSheetName = string.Empty, lastSave = null;
            var sizes = new List<string>();

            try
            {
                for (int minute = 1; minute <= XfDays * 1440; minute++)
                {
                    EnduranceActionsOf(game, minute, false);
                    if (minute % EnRefillMinutes == 0) BaseAmmo(game);
                    game.Step(tps);
                    clock = clock.AddMinutes(1);
                    if (minute % XfExportEvery != 0) continue;

                    // Exportación: el código devuelve exactamente el archivo de partida.
                    string save = saves.Serialize(game, SaveReason.Export);
                    var watch = Stopwatch.StartNew();
                    string code = saves.ExportCode(game, out SaveHeader header);
                    encodeMs += watch.Elapsed.TotalMilliseconds;
                    watch.Restart();
                    string text, error;
                    bool raw;
                    bool decoded = CampaignCode.TryDecode(code, out text, out raw, out error);
                    double dec = watch.Elapsed.TotalMilliseconds;
                    decodeMs += dec;
                    exports++;
                    if (decoded && SameGame(text, save)) exact++;
                    worstRoundMs = Math.Max(worstRoundMs, dec);
                    int bytes = Encoding.UTF8.GetByteCount(save);
                    saveBytes += bytes;
                    codeChars += code.Length;
                    maxSave = Math.Max(maxSave, bytes);
                    maxCode = Math.Max(maxCode, code.Length);
                    if (minute % 1440 == 0) sizes.Add(header.CampaignTime + " " + CampaignCode.Kb(bytes) + " → " + CampaignCode.Kb(code.Length));
                    lastCode = code;
                    lastSave = save;

                    // Hoja en la carpeta de exportación: se lista, se lee y se examina como cualquier archivo.
                    string name = files.Write(header, CampaignCode.Sheet(code, header), clock);
                    if (firstSheetName.Length == 0) firstSheetName = name;
                    string read;
                    if (files.TryRead(name, out read, out error) && CampaignTransfer.Inspect(read, name).Valid) sheetsOk++;

                    // Texto envuelto por un correo: líneas de 64 con sangría y saltos de Windows.
                    var wrapped = new StringBuilder("> ");
                    for (int i = 0; i < code.Length; i += 64) wrapped.Append(code, i, Math.Min(64, code.Length - i)).Append("\r\n> ");
                    if (CampaignCode.TryDecode(wrapped.ToString(), out text, out raw, out error) && SameGame(text, save)) wrappedOk++;

                    // Gemela importada cada día: mismo estado y mismo porvenir que la original.
                    if (minute % 1440 != 0) continue;
                    watch.Restart();
                    TransferPreview preview = CampaignTransfer.Inspect(code, CampaignTransfer.Clipboard);
                    inspectMs += watch.Elapsed.TotalMilliseconds;
                    var twinSaves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = true }, () => clock.AddHours(20));
                    ImportOutcome imported = twinSaves.Import(null, preview, cfg => Program.CreateGameUnstarted(cfg), game.Config);
                    if (!imported.Executed) continue;
                    twins++;
                    GameManager twin = imported.Game;
                    if (twin.ComputeStateHash() == game.ComputeStateHash() && twin.Engine.CompletedTicks == game.Engine.CompletedTicks) twinsSame++;
                    GameManager probe = game;
                    for (int m = 1; m <= XfFollowMinutes; m++)
                    {
                        int at = minute + m;
                        EnduranceActionsOf(probe, at, false);
                        EnduranceActionsOf(twin, at, false);
                        if (at % EnRefillMinutes == 0)
                        {
                            BaseAmmo(probe);
                            BaseAmmo(twin);
                        }

                        probe.Step(tps);
                        twin.Step(tps);
                    }

                    clock = clock.AddMinutes(XfFollowMinutes);
                    minute += XfFollowMinutes;
                    if (probe.ComputeStateHash() == twin.ComputeStateHash()) followSame++;
                    twin.Dispose();
                }

                // Barrido de alteraciones sobre el último código: cada carácter cambiado, rechazado. DEFLATE admite a veces
                // otro código para el mismo documento (una referencia hacia atrás que apunta a otra copia de los mismos bytes):
                // ese código no altera la partida, y solo cuenta si devuelve el documento original carácter a carácter.
                int mutated = 0, refused = 0, intact = 0;
                CampaignCode.TryDecode(lastCode, out string lastText, out bool _, out string _);
                var rng = new Random(unchecked((int)seed) ^ 0x5A17);
                for (int k = 0; k < XfMutations; k++)
                {
                    int at = CampaignCode.Prefix.Length + rng.Next(lastCode.Length - CampaignCode.Prefix.Length - 2);
                    char was = lastCode[at];
                    const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";
                    char now = alphabet[(alphabet.IndexOf(was) + 1 + rng.Next(alphabet.Length - 1)) % alphabet.Length];
                    string bent = lastCode.Substring(0, at) + now + lastCode.Substring(at + 1);
                    mutated++;
                    if (!CampaignTransfer.Inspect(bent, CampaignTransfer.Clipboard).Valid) refused++;
                    else if (CampaignCode.TryDecode(bent, out string bentText, out bool _, out string _) && string.Equals(bentText, lastText, StringComparison.Ordinal)) intact++;
                }

                int cuts = 0, cutRefused = 0;
                for (int k = 1; k <= 12; k++)
                {
                    cuts++;
                    string cut = lastCode.Substring(0, CampaignCode.Prefix.Length + (lastCode.Length - CampaignCode.Prefix.Length) * k / 13);
                    if (!CampaignTransfer.Inspect(cut, CampaignTransfer.Clipboard).Valid) cutRefused++;
                }

                // Partida de un esquema posterior y partida editada con el código íntegro.
                JsonObject later = JsonReader.ParseObject(lastSave);
                later.Set("schema", SaveDocument.CurrentSchema + 1);
                TransferPreview laterPreview = CampaignTransfer.Inspect(CampaignCode.Encode(JsonWriter.Write(later, false)), "POSTERIOR.rtg");
                JsonObject forged = JsonReader.ParseObject(lastSave);
                forged.GetObject("game").Set("ciclosExtra", 99999);
                TransferPreview forgedPreview = CampaignTransfer.Inspect(CampaignCode.Encode(JsonWriter.Write(forged, false)), "EDITADA.rtg");

                // Importación sobre la campaña en curso: queda apartada; la importada no computa ausencia; recuperar intercambia.
                saves.Save(game, SaveReason.Manual);
                ulong runningHash = game.ComputeStateHash();
                long runningTicks = game.Engine.CompletedTicks;
                string old;
                if (!files.TryRead(firstSheetName, out old, out string readError)) old = string.Empty;
                TransferPreview oldPreview = CampaignTransfer.Inspect(old, firstSheetName);
                clock = clock.AddDays(9);
                ImportOutcome swap = saves.Import(game, oldPreview, cfg => Program.CreateGameUnstarted(cfg), game.Config);
                bool noAbsence = swap.Executed && swap.Load.Offline == null && swap.Game.Engine.CompletedTicks == oldPreview.Header.Tick;
                string mainText;
                bool mainIsImported = storage.TryRead(saves.Options.Slot, out mainText) && SaveDocument.ReadHeader(SaveDocument.Parse(mainText)).Tick == oldPreview.Header.Tick;
                string asideText;
                bool aside = saves.TryReadPrevious(out asideText) && SaveDocument.ReadHeader(SaveDocument.Parse(asideText)).Tick == runningTicks;
                model.Refresh(swap.Game, saves, 0);
                bool panelAside = model.HasPrevious && model.PreviousText.StartsWith(game.CurrentTime.ToString(), StringComparison.Ordinal);
                game.Shutdown();
                ImportOutcome undo = saves.Import(swap.Game, CampaignTransfer.Inspect(asideText, TransferModel.PreviousSource), cfg => Program.CreateGameUnstarted(cfg), swap.Game.Config);
                bool recovered = undo.Executed && undo.Game.ComputeStateHash() == runningHash && undo.Game.Engine.CompletedTicks == runningTicks;
                swap.Game.Shutdown();
                string importLine = undo.Executed ? undo.Game.Log.Latest.Message : string.Empty;

                // Una importación rechazada no toca nada: ni la campaña en curso ni las ranuras.
                int writes = storage.Writes;
                ulong beforeRefused = undo.Game.ComputeStateHash();
                ImportOutcome refusedImport = saves.Import(undo.Game, laterPreview, cfg => Program.CreateGameUnstarted(cfg), undo.Game.Config);
                bool untouched = !refusedImport.Executed && storage.Writes == writes && undo.Game.ComputeStateHash() == beforeRefused && undo.Game.State == GameState.Running;
                IReadOnlyList<CampaignFileEntry> listed = files.List(0);

                Line(string.Format(CultureInfo.InvariantCulture,
                    "EXPORTACIÓN: {0} CÓDIGOS EN {1} JORNADAS ({2} IDÉNTICOS AL ARCHIVO) · PARTIDA MEDIA {3} → CÓDIGO {4} ({5:0.0} %) · MÁXIMOS {6} Y {7}",
                    exports, XfDays, exact, CampaignCode.Kb(saveBytes / Math.Max(1, exports)), CampaignCode.Kb(codeChars / Math.Max(1, exports)),
                    100.0 * codeChars / Math.Max(1, saveBytes), CampaignCode.Kb(maxSave), CampaignCode.Kb(maxCode)));
                Line("  POR JORNADA: " + string.Join(" · ", sizes));
                Line(string.Format(CultureInfo.InvariantCulture,
                    "TIEMPOS: CODIFICAR {0:0.0} MS · DECODIFICAR {1:0.0} MS (PEOR {2:0.0}) · EXAMINAR {3:0.0} MS DE MEDIA",
                    encodeMs / Math.Max(1, exports), decodeMs / Math.Max(1, exports), worstRoundMs, inspectMs / Math.Max(1, twins)));
                Line(string.Format(CultureInfo.InvariantCulture,
                    "HOJAS: {0} ESCRITAS ({1} LEÍDAS Y CONFORMES, {2} EN LA CARPETA) · {3} CÓDIGOS ENVUELTOS COMO CORREO, {4} LEGIBLES · PRIMERA {5}",
                    exports, sheetsOk, listed.Count, exports, wrappedOk, firstSheetName));
                Line(string.Format(CultureInfo.InvariantCulture,
                    "GEMELAS IMPORTADAS: {0} · {1} CON LA MISMA HUELLA · {2} IGUALES TRAS {3} MIN A LA PAR",
                    twins, twinsSame, followSame, XfFollowMinutes));
                Line(string.Format(CultureInfo.InvariantCulture,
                    "ALTERACIONES: {0}/{1} CARACTERES CAMBIADOS RECHAZADOS{6} · {2}/{3} CORTES RECHAZADOS · ESQUEMA POSTERIOR: {4} · PARTIDA EDITADA: {5}",
                    refused, mutated, cutRefused, cuts, laterPreview.Valid ? "ADMITIDA" : laterPreview.Error, forgedPreview.Valid ? "ADMITIDA" : forgedPreview.Error,
                    intact > 0 ? " (" + intact.ToString(CultureInfo.InvariantCulture) + (intact == 1 ? " MÁS DA" : " MÁS DAN") + " LA MISMA PARTIDA, CARÁCTER A CARÁCTER)" : string.Empty));
                Line(string.Format(CultureInfo.InvariantCulture,
                    "IMPORTACIÓN SOBRE LA CAMPAÑA EN CURSO: {0} · AUSENCIA DE 9 DÍAS {1} · RANURA PRINCIPAL {2} · APARTADA {3} · PANEL: {4}",
                    swap.Detail, noAbsence ? "SIN COMPUTAR" : "COMPUTADA", mainIsImported ? "CON LA IMPORTADA" : "SIN CAMBIO", aside ? "CON LA ANTERIOR" : "AUSENTE", model.PreviousText));
                Line("  RECUPERACIÓN DE LA APARTADA: " + undo.Detail + (recovered ? " · HUELLA IDÉNTICA" : " · HUELLA DISTINTA"));
                Line("  PARTE: " + importLine);
                Line("  RECHAZADA SIN EFECTOS: " + refusedImport.Detail);

                report.Check("EXPORTACIÓN: cada código de campaña devuelve exactamente el archivo de partida y ocupa menos de la mitad",
                    exports > 0 && exact == exports && codeChars * 2 < saveBytes);
                report.Check("ARCHIVO EXTERNO: cada hoja escrita en la carpeta se lista, se lee y se examina conforme",
                    sheetsOk == exports && listed.Count == exports && firstSheetName.EndsWith(CampaignFileStore.Extension, StringComparison.Ordinal));
                report.Check("PEGADO TOLERANTE: el código envuelto en líneas, sangría y saltos de correo se lee igual",
                    wrappedOk == exports);
                report.Check("GEMELA: la partida importada tiene la misma huella y el mismo porvenir que la original",
                    twins == XfDays && twinsSame == twins && followSame == twins);
                report.Check("INTEGRIDAD: cualquier carácter alterado, un código cortado, un esquema posterior o una partida editada se rechazan",
                    refused + intact == mutated && refused > 0 && lastText != null && cutRefused == cuts && !laterPreview.Valid && !forgedPreview.Valid);
                report.Check("COPIA SEGURA: la campaña en curso queda apartada, la importada no computa ausencia y la apartada se recupera intacta",
                    swap.Executed && noAbsence && mainIsImported && aside && panelAside && recovered);
                report.Check("RECHAZO SIN EFECTOS: una importación rechazada no toca la campaña en curso ni las ranuras",
                    untouched);
                report.Check("COSTE: codificar y decodificar la partida de cuatro jornadas cuesta menos de un cuarto de segundo",
                    encodeMs / Math.Max(1, exports) < 250 && worstRoundMs < 250);
                undo.Game.Dispose();
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                game.Dispose();
            }
        }

        /// <summary>Dos archivos de partida con la misma campaña (la fecha de archivo y el motivo pueden variar).</summary>
        private static bool SameGame(string a, string b)
        {
            JsonObject x = JsonReader.ParseObject(a), y = JsonReader.ParseObject(b);
            return x.GetString("checksum") == y.GetString("checksum") && JsonWriter.Write(x.GetObject("game"), false) == JsonWriter.Write(y.GetObject("game"), false);
        }
    }
}
