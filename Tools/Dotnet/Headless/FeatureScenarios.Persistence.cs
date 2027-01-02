using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Combat.Cadre;
using Retaguardia.Core;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Presentation;
using Retaguardia.Progression.Doctrine;
using Retaguardia.Progression.Prestige;
using Retaguardia.SaveSystem;
using Retaguardia.Simulation.Weather;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int PerContinueHours = 6;

        /// <summary>
        /// 0.0.93: auditoría completa de persistencia y migración. El corpus de partidas escritas por diecisiete versiones
        /// publicadas (de 0.0.4 a 0.0.91) se carga por el servicio de archivo con la auditoría de carga y la recarga de
        /// comprobación: cero campos perdidos o alterados, cero registros ausentes, legado íntegro y la misma huella en la
        /// recarga, también en los archivos sin parte meteorológico (el plazo sin cambio, 2^63, volvía como long.MinValue
        /// antes de esta versión). Cada partida más avanzada sigue seis horas junto a su recarga con la misma huella y la
        /// inspección de integridad limpia; el legado de cada una entra entero en una campaña nueva. Después: la copia de
        /// origen, los registros de una versión posterior, seis archivos dañados, el parte por radio y en ARCHIVO, una
        /// campaña de esta versión y el coste de la auditoría.
        /// </summary>
        private static void Persistence(Report report, ulong seed)
        {
            Func<GameConfig, GameManager> factory = cfg => Program.CreateGameUnstarted(cfg);
            DateTime now = new DateTime(2027, 1, 2, 12, 0, 0, DateTimeKind.Utc);
            List<SaveCorpusFile> corpus = SaveCorpus.Load();
            var versions = new SortedSet<string>(Comparer<string>.Create(GameVersion.Compare));
            int lost = 0, altered = 0, missing = 0, discarded = 0, unlisted = 0, precision = 0, compared = 0, damaged = 0, loadFailures = 0;
            int legacyBroken = 0, reloadBroken = 0, originMissing = 0, countMismatch = 0;
            int codifiedSaves = 0, legacyCarried = 0, legacyCarryFailed = 0;
            int continued = 0, continueDiverged = 0, inspectionFaults = 0;
            int weatherSaves = 0, weatherSentinelOk = 0;
            var audits = new List<double>();
            var reloads = new List<double>();
            var versionLine = new Dictionary<string, string>();

            foreach (SaveCorpusFile f in corpus)
            {
                versions.Add(f.Version);
                var storage = new MemorySaveStorage();
                var options = new SaveOptions { ApplyOfflineProgress = false, ReloadCheck = SaveReloadCheck.Always };
                var service = new SaveGameService(storage, options, () => now) { AuditFactory = factory };
                storage.Write(options.Slot, f.Text);
                LoadOutcome outcome = service.Load(factory, new GameConfig());
                if (outcome.Game == null || outcome.Audit == null)
                {
                    loadFailures++;
                    Line("FALLO DE CARGA " + f.Name + ": " + outcome.Error);
                    continue;
                }

                GameManager g = outcome.Game;
                SaveAuditReport a = outcome.Audit;
                audits.Add(a.AuditMilliseconds);
                reloads.Add(a.ReloadMilliseconds);
                lost += a.Lost;
                altered += a.Altered;
                missing += a.Missing;
                discarded += a.Discarded;
                unlisted += a.Unlisted;
                precision += a.PrecisionRisks;
                compared += a.Compared;
                if (a.Verdict == SaveAuditVerdict.Damaged) damaged++;
                if (!a.LegacyIntact || !a.LegacyReloadEqual) legacyBroken++;
                if (!a.ReloadChecked || !a.ReloadStable) reloadBroken++;
                if (a.PreservedAs != service.OriginSlot) originMissing++;
                if (GameSnapshot.Capture(g).GetObject("participants").Count != a.Restored + a.New) countMismatch++;
                if (a.Verdict != SaveAuditVerdict.Intact)
                {
                    Line(f.Name + ": " + a.Summary);
                    foreach (string x in a.Findings) Line("   " + x);
                }

                versionLine[f.Version] = f.Version + " · " + a.Restored + " RESTAURADO(S) · " + a.New + " NUEVO(S) · " + SaveAuditReport.Thousands(a.Compared)
                    + " CAMPOS · " + a.VerdictName;

                // Centinela de 64 bits: los archivos sin parte meteorológico recargan el plazo «sin cambio» intacto.
                if (GameVersion.Compare(f.Version, "0.0.81") < 0)
                {
                    weatherSaves++;
                    string again = service.Serialize(g, SaveReason.Manual);
                    var twinStorage = new MemorySaveStorage();
                    twinStorage.Write(options.Slot, again);
                    GameManager twin = new SaveGameService(twinStorage, new SaveOptions { ApplyOfflineProgress = false }, () => now).Load(factory, new GameConfig()).Game;
                    if (twin != null && g.Context.Services.Get<WeatherState>().Until == long.MaxValue
                        && twin.Context.Services.Get<WeatherState>().Until == long.MaxValue && twin.ComputeStateHash() == g.ComputeStateHash())
                    {
                        weatherSentinelOk++;
                    }

                    twin?.Dispose();
                }

                // El legado que pasaría a la campaña siguiente entra entero en una campaña nueva.
                DoctrineState doctrine = g.Context.Services.Get<DoctrineState>();
                if (doctrine.CodifiedCount() > 0)
                {
                    codifiedSaves++;
                    GameManager next = factory(new GameConfig { Seed = g.Config.Seed ^ 0x5A5A });
                    next.Start();
                    var carry = new Dictionary<string, JsonObject>();
                    foreach (object s in g.Context.Services.All)
                    {
                        if (s is ILegacyParticipant p) carry[p.LegacyKey] = p.CaptureLegacy();
                    }

                    foreach (object s in next.Context.Services.All)
                    {
                        JsonObject c;
                        if (s is ILegacyParticipant p && carry.TryGetValue(p.LegacyKey, out c) && c != null) p.ApplyLegacy(c);
                    }

                    JsonObject cadre = g.Context.Services.Get<CadreState>().CaptureLegacy();
                    bool ok = next.Context.Services.Get<DoctrineState>().CodifiedCount() == doctrine.CodifiedCount()
                              && JsonWriter.Write(next.Context.Services.Get<DoctrineTreeState>().CaptureLegacy(), false)
                              == JsonWriter.Write(g.Context.Services.Get<DoctrineTreeState>().CaptureLegacy(), false)
                              && next.Context.Services.Get<CadreState>().Members.Count == cadre.GetArray("front", true).Count + cadre.GetArray("rear", true).Count;
                    if (ok) legacyCarried++;
                    else legacyCarryFailed++;
                    next.Dispose();
                }

                // Las partidas más avanzadas de cada versión siguen seis horas junto a su recarga.
                if (f.Name.EndsWith("_a", StringComparison.Ordinal))
                {
                    continued++;
                    service.Save(g, SaveReason.Manual);
                    options.ReloadCheck = SaveReloadCheck.Never;
                    GameManager b = service.Load(factory, new GameConfig()).Game;
                    long ticks = PerContinueHours * 60L * g.Config.TicksPerSecond;
                    g.Step(ticks);
                    b.Step(ticks);
                    if (g.ComputeStateHash() != b.ComputeStateHash()) continueDiverged++;
                    if (!IntegrityInspection.Run(new List<object>(g.Context.Services.All) { g.Context.Modifiers }).Clean) inspectionFaults++;
                    b.Dispose();
                }

                g.Dispose();
            }

            foreach (string v in versions) Line(versionLine.TryGetValue(v, out string l) ? l : v);
            int n = corpus.Count;
            report.Check(string.Format(CultureInfo.InvariantCulture,
                    "PERSISTENCIA · CORPUS: {0} PARTIDAS DE {1} VERSIONES ({2} A {3}) CARGAN CON {4} CAMPOS COTEJADOS, 0 PERDIDOS, 0 ALTERADOS Y 0 REGISTROS AUSENTES",
                    n, versions.Count, versions.Min, versions.Max, SaveAuditReport.Thousands(compared)),
                n >= 30 && versions.Count >= 17 && loadFailures == 0 && lost == 0 && altered == 0 && missing == 0 && discarded == 0 && unlisted == 0
                && precision == 0 && damaged == 0 && countMismatch == 0);
            report.Check(string.Format(CultureInfo.InvariantCulture,
                    "PERSISTENCIA · LEGADO: legado íntegro en las {0} partidas y el mismo en su recarga; en las {1} con doctrina codificada, doctrina, árbol y cuadro de veteranos entran enteros en una campaña nueva",
                    n, codifiedSaves),
                legacyBroken == 0 && codifiedSaves > 5 && legacyCarried == codifiedSaves && legacyCarryFailed == 0);
            report.Check(string.Format(CultureInfo.InvariantCulture,
                    "PERSISTENCIA · RECARGA: cada partida y su recarga dan la misma huella; las {0} más avanzadas siguen {1} h junto a su recarga idénticas y con la inspección de integridad limpia",
                    continued, PerContinueHours),
                reloadBroken == 0 && continued >= 17 && continueDiverged == 0 && inspectionFaults == 0);
            report.Check(string.Format(CultureInfo.InvariantCulture,
                    "PERSISTENCIA · CENTINELAS: las {0} partidas anteriores a 0.0.81 (sin parte meteorológico) recargan el plazo sin cambio como long.MaxValue y con la misma huella",
                    weatherSaves),
                weatherSaves > 10 && weatherSentinelOk == weatherSaves);

            PerOrigin(report, factory, now, corpus);
            PerNewer(report, factory, now, seed);
            PerDamage(report, factory, now, corpus);
            PerCurrent(report, factory, now, seed);

            audits.Sort();
            reloads.Sort();
            double auditMean = audits.Count > 0 ? audits.Average() : 0;
            double reloadMean = reloads.Count > 0 ? reloads.Average() : 0;
            double reloadMedian = reloads.Count > 0 ? reloads[reloads.Count / 2] : 0;
            Line(string.Format(CultureInfo.InvariantCulture, "COSTE: AUDITORÍA MEDIA {0:0.0} MS (MÁX. {1:0.0}) · RECARGA MEDIA {2:0.0} MS (MEDIANA {3:0.0}, MÁX. {4:0.0})",
                auditMean, audits.Count > 0 ? audits[audits.Count - 1] : 0, reloadMean, reloadMedian, reloads.Count > 0 ? reloads[reloads.Count - 1] : 0));
            report.Check(string.Format(CultureInfo.InvariantCulture,
                    "PERSISTENCIA · COSTE: auditoría de carga {0:0.0} ms de media y recarga de comprobación {1:0.0} ms de mediana por partida (límites 60 y 150 ms)",
                    auditMean, reloadMedian),
                auditMean < 60 && reloadMedian < 150);
        }

        /// <summary>Copia de origen antes de la primera reescritura; una carga de la misma versión no la toca.</summary>
        private static void PerOrigin(Report report, Func<GameConfig, GameManager> factory, DateTime now, List<SaveCorpusFile> corpus)
        {
            SaveCorpusFile f = corpus.First(c => c.Version == "0.0.64" && c.Name.EndsWith("_b", StringComparison.Ordinal));
            var storage = new MemorySaveStorage();
            var service = new SaveGameService(storage, new SaveOptions { ApplyOfflineProgress = false }, () => now) { AuditFactory = factory };
            storage.Write(service.Options.Slot, f.Text);
            LoadOutcome first = service.Load(factory, new GameConfig());
            string origin;
            bool kept = service.TryReadOrigin(out origin) && origin == f.Text;
            bool reloadChecked = first.Audit.ReloadChecked && first.Audit.ReloadStable;
            service.Save(first.Game, SaveReason.Manual);
            LoadOutcome second = service.Load(factory, new GameConfig());
            string after;
            bool untouched = service.TryReadOrigin(out after) && after == f.Text && second.Audit.PreservedAs.Length == 0 && second.Audit.Direction == 0;
            bool sameGame = second.Game.ComputeStateHash() == first.Game.ComputeStateHash();

            var model = new ArchiveModel();
            model.Refresh(first.Game, service, first);
            var rows = model.AuditRows.ToDictionary(r => r.Key, r => r.Value);
            Line("PARTE DE MIGRACIÓN (" + f.Name + "):");
            foreach (KeyValuePair<string, string> r in model.AuditRows) Line("   " + r.Key + ": " + r.Value);
            Line("   " + model.AuditText);
            LogEntry radio = first.Game.Log.FindLatestContaining("AUDITORÍA DE CARGA: ARCHIVO 0.0.64");
            bool onePart = first.Game.Log.FindLatestContaining("SUBSISTEMA(S) SIN DATOS EN EL ARCHIVO").IsValid
                           && !first.Game.Log.FindLatestContaining("RESTAURACIÓN: SIN DATOS GUARDADOS PARA").IsValid;
            bool panel = rows.Count == 7 && rows["ORIGEN"].Contains("VERSIÓN 0.0.64") && rows["VEREDICTO"] == "PARTIDA ÍNTEGRA"
                         && rows["LEGADO DE CAMPAÑA"].Contains("EXPEDIENTES CODIFICADOS") && rows["COPIA DE ORIGEN"].Contains(service.OriginSlot.ToUpperInvariant())
                         && model.AuditText.Contains("REGISTROS NUEVOS DESDE 0.0.64") && model.AuditText.Contains("SIN HALLAZGOS");

            report.Check("PERSISTENCIA · ORIGEN: el archivo de 0.0.64 queda byte a byte en la ranura de origen antes de la primera reescritura, con recarga de comprobación por defecto; la carga siguiente (ya de esta versión) no la toca y es la misma partida",
                kept && reloadChecked && untouched && sameGame);
            report.Check("PERSISTENCIA · PARTE: parte PRIORITARIO de la auditoría por radio, un solo parte de rutina para los registros nuevos y PARTE DE MIGRACIÓN en ARCHIVO con origen, veredicto, legado y copia de origen",
                radio.IsValid && radio.Precedence == Precedence.Priority && onePart && panel);
            first.Game.Dispose();
            second.Game.Dispose();
        }

        /// <summary>Un archivo de una versión posterior conserva los registros que esta no sabe leer y los reescribe tal cual.</summary>
        private static void PerNewer(Report report, Func<GameConfig, GameManager> factory, DateTime now, ulong seed)
        {
            GameManager g = factory(new GameConfig { Seed = seed ^ 0x93 });
            g.Start();
            g.Step(6000);
            var storage = new MemorySaveStorage();
            var service = new SaveGameService(storage, new SaveOptions { ApplyOfflineProgress = false }, () => now) { AuditFactory = factory };
            JsonObject doc = JsonReader.ParseObject(service.Serialize(g, SaveReason.Manual));
            JsonObject futureRecord = new JsonObject().Set("lanes", new JsonArray().Add(new JsonObject().Set("id", "ruta.norte").Set("cap", 12)));
            doc.Set("gameVersion", "0.2.0");
            doc.GetObject("game").GetObject("participants").Set("fut.rail", futureRecord);
            doc.Set("checksum", SaveDocument.Checksum(doc.GetObject("game")));
            storage.Write(service.Options.Slot, JsonWriter.Write(doc, false));
            LoadOutcome outcome = service.Load(factory, new GameConfig());
            SaveAuditReport a = outcome.Audit;
            service.Save(outcome.Game, SaveReason.Manual);
            string saved;
            storage.TryRead(service.Options.Slot, out saved);
            JsonValue kept;
            bool rewritten = SaveDocument.Parse(saved).GetObject("game").GetObject("participants").TryGet("fut.rail", out kept)
                             && JsonWriter.Write(kept, false) == JsonWriter.Write(futureRecord, false);
            Line("VERSIÓN POSTERIOR: " + a.Summary);
            report.Check("PERSISTENCIA · VERSIÓN POSTERIOR: un archivo de 0.2.0 carga con su registro desconocido conservado sin lectura, recarga estable, y el archivo siguiente lo reescribe tal cual",
                a.Direction == 1 && a.Retained == 1 && a.Entry("fut.rail").Status == SaveAuditStatus.Retained && a.Verdict == SaveAuditVerdict.Intact
                && a.ReloadStable && rewritten);
            outcome.Game.Dispose();
            g.Dispose();
        }

        /// <summary>Seis archivos dañados: con respaldo se carga el respaldo; sin él, cuarentena. Nunca una excepción.</summary>
        private static void PerDamage(Report report, Func<GameConfig, GameManager> factory, DateTime now, List<SaveCorpusFile> corpus)
        {
            string good = corpus.First(c => c.Version == "0.0.88" && c.Name.EndsWith("_c", StringComparison.Ordinal)).Text;
            Func<Action<JsonObject>, string> rewrite = mutate =>
            {
                JsonObject d = JsonReader.ParseObject(good);
                mutate(d);
                if (d.Has("game")) d.Set("checksum", SaveDocument.Checksum(d.GetObject("game")));
                return JsonWriter.Write(d, false);
            };
            int third = good.Length / 3;
            var drills = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("TRUNCADO", good.Substring(0, good.Length / 2)),
                new KeyValuePair<string, string>("BYTE CAMBIADO", good.Substring(0, third) + (good[third] == '1' ? '2' : '1') + good.Substring(third + 1)),
                new KeyValuePair<string, string>("ESQUEMA FUTURO", rewrite(d => d.Set("schema", SaveDocument.CurrentSchema + 1))),
                new KeyValuePair<string, string>("TIPO CAMBIADO", rewrite(d => d.GetObject("game").GetObject("participants").GetObject("prog.doctrine").Set("documents", "texto"))),
                new KeyValuePair<string, string>("SIN PARTICIPANTES", rewrite(d => d.GetObject("game").Remove("participants"))),
                new KeyValuePair<string, string>("VACÍO", string.Empty),
            };
            int recovered = 0, quarantined = 0, escaped = 0;
            foreach (KeyValuePair<string, string> drill in drills)
            {
                try
                {
                    var storage = new MemorySaveStorage();
                    var service = new SaveGameService(storage, new SaveOptions { ApplyOfflineProgress = false }, () => now) { AuditFactory = factory };
                    storage.Write(service.Options.Slot, good);
                    storage.Write(service.Options.Slot, drill.Value);
                    LoadOutcome withBackup = service.Load(factory, new GameConfig());
                    if (withBackup.Status == LoadStatus.LoadedFromBackup && withBackup.Audit.Verdict == SaveAuditVerdict.Intact) recovered++;
                    withBackup.Game?.Dispose();

                    var lone = new MemorySaveStorage();
                    var alone = new SaveGameService(lone, new SaveOptions { ApplyOfflineProgress = false }, () => now);
                    lone.Write(alone.Options.Slot, drill.Value);
                    LoadOutcome failed = alone.Load(factory, new GameConfig());
                    if (failed.Status == LoadStatus.Failed && failed.Game == null && failed.QuarantinedAs != null) quarantined++;
                    Line("DAÑO " + drill.Key + ": " + (failed.Error ?? "?").ToUpperInvariant());
                }
                catch (Exception ex)
                {
                    escaped++;
                    Line("DAÑO " + drill.Key + ": EXCEPCIÓN " + ex.GetType().Name + " " + ex.Message);
                }
            }

            report.Check("PERSISTENCIA · DAÑOS: truncado, byte cambiado, esquema futuro, tipo cambiado, sin participantes y vacío: con respaldo se carga la partida buena; sin él, el archivo se aparta; ninguna excepción escapa",
                recovered == drills.Count && quarantined == drills.Count && escaped == 0);
        }

        /// <summary>Una campaña de esta versión: carga íntegra, sin recarga por defecto y estable si se fuerza.</summary>
        private static void PerCurrent(Report report, Func<GameConfig, GameManager> factory, DateTime now, ulong seed)
        {
            GameManager g = factory(new GameConfig { Seed = seed ^ 0x930 });
            g.Start();
            g.Step(3L * 24 * 60 * g.Config.TicksPerSecond);
            var storage = new MemorySaveStorage();
            var options = new SaveOptions { ApplyOfflineProgress = false };
            var service = new SaveGameService(storage, options, () => now) { AuditFactory = factory };
            service.Save(g, SaveReason.Manual);
            LoadOutcome plain = service.Load(factory, new GameConfig());
            options.ReloadCheck = SaveReloadCheck.Always;
            LoadOutcome forced = service.Load(factory, new GameConfig());
            Line("CAMPAÑA DE " + GameVersion.Current + " (3 DÍAS): " + forced.Audit.Summary);
            report.Check("PERSISTENCIA · PARTIDA EN CURSO: una campaña de tres días de esta versión carga íntegra (misma versión, sin copia de origen ni recarga por defecto) y con la recarga forzada da la misma huella",
                plain.Audit.Verdict == SaveAuditVerdict.Intact && plain.Audit.Direction == 0 && !plain.Audit.ReloadChecked && plain.Audit.PreservedAs.Length == 0
                && plain.Audit.Restored == plain.Audit.Entries.Count(e => e.Status == SaveAuditStatus.Restored) && plain.Audit.New == 0
                && forced.Audit.ReloadChecked && forced.Audit.ReloadStable && forced.Audit.LegacyReloadEqual && forced.Audit.Verdict == SaveAuditVerdict.Intact
                && plain.Game.ComputeStateHash() == g.ComputeStateHash());
            plain.Game.Dispose();
            forced.Game.Dispose();
            g.Dispose();
        }
    }
}
