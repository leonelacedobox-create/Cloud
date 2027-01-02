using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Data.Definitions;
using Retaguardia.Data;

namespace Retaguardia.SaveSystem
{
    /// <summary>Destino de un bloque de datos del archivo (o de un registro de la partida) en la carga (0.0.93).</summary>
    public enum SaveAuditStatus
    {
        /// <summary>Restaurado desde el archivo.</summary>
        Restored = 0,

        /// <summary>Sin datos en el archivo porque el registro es posterior a su versión: arranca con su estado inicial.</summary>
        New = 1,

        /// <summary>Sin datos en el archivo aunque la versión del archivo ya lo guardaba: datos perdidos o archivo recortado.</summary>
        Missing = 2,

        /// <summary>Datos del archivo que esta versión no sabe leer, descartados.</summary>
        Discarded = 3,

        /// <summary>Datos de un archivo de una versión posterior que esta no sabe leer, conservados y reescritos tal cual.</summary>
        Retained = 4,

        /// <summary>Datos de un registro retirado o ajeno a la partida: descarte esperado.</summary>
        Retired = 5,

        /// <summary>Registro de la partida que el catálogo de persistencia no declara (fallo de catálogo).</summary>
        Unlisted = 6,
    }

    /// <summary>Veredicto de la auditoría de carga.</summary>
    public enum SaveAuditVerdict
    {
        Intact = 0,
        Reserved = 1,
        Damaged = 2,
    }

    /// <summary>Un registro en la auditoría de carga: su destino y el cotejo de sus campos.</summary>
    public sealed class SaveAuditEntry
    {
        public string Key { get; internal set; } = string.Empty;

        public string Name { get; internal set; } = string.Empty;

        /// <summary>Sección del catálogo de persistencia (vacía si el catálogo no declara el registro).</summary>
        public string Section { get; internal set; } = string.Empty;

        public string Since { get; internal set; } = string.Empty;

        public bool Legacy { get; internal set; }

        public SaveAuditStatus Status { get; internal set; }

        /// <summary>Campos simples del archivo cotejados con la relectura.</summary>
        public int Compared { get; internal set; }

        /// <summary>Campos del archivo con valor que la relectura ya no contiene.</summary>
        public int Lost { get; internal set; }

        /// <summary>Campos con un valor distinto en la relectura.</summary>
        public int Altered { get; internal set; }

        /// <summary>Campos del archivo con valor nulo o inicial que la relectura omite (no es pérdida).</summary>
        public int Trimmed { get; internal set; }

        /// <summary>Campos nuevos que la relectura añade con su valor inicial.</summary>
        public int Added { get; internal set; }

        /// <summary>Primer hallazgo: ruta del campo y valores.</summary>
        public string Detail { get; internal set; } = string.Empty;

        public bool Clean => Lost == 0 && Altered == 0 && Status != SaveAuditStatus.Missing;
    }

    /// <summary>
    /// Parte de la auditoría de carga (0.0.93): de qué versión viene el archivo, qué se restauró, qué es nuevo, qué falta,
    /// qué se descartó; el cotejo campo a campo de lo restaurado, el estado del legado de la campaña y, si se comprobó, la
    /// estabilidad de la recarga (la partida archivada de nuevo y releída da la misma huella de estado).
    /// </summary>
    public sealed class SaveAuditReport
    {
        private readonly List<SaveAuditEntry> _entries = new List<SaveAuditEntry>();
        private readonly List<string> _findings = new List<string>();
        private readonly List<string> _reloadParts = new List<string>();

        /// <summary>Hallazgos que se conservan con detalle en el parte.</summary>
        public const int MaxFindings = 12;

        public string FileVersion { get; internal set; } = string.Empty;

        public int FileSchema { get; internal set; }

        public string RunningVersion { get; internal set; } = GameVersion.Current;

        /// <summary>-1: archivo de una versión anterior; 0: la misma; 1: posterior.</summary>
        public int Direction { get; internal set; }

        public IReadOnlyList<SaveAuditEntry> Entries => _entries;

        public int Restored { get; internal set; }

        public int New { get; internal set; }

        public int Missing { get; internal set; }

        public int Discarded { get; internal set; }

        public int Retained { get; internal set; }

        public int Retired { get; internal set; }

        public int Unlisted { get; internal set; }

        public int Compared { get; internal set; }

        public int Lost { get; internal set; }

        public int Altered { get; internal set; }

        public int Trimmed { get; internal set; }

        public int Added { get; internal set; }

        /// <summary>Enteros de la relectura por encima de 2^53 (salvo los centinelas de 64 bits): perderían precisión en el archivo.</summary>
        public int PrecisionRisks { get; internal set; }

        public int LegacyRecords { get; internal set; }

        /// <summary>Todos los registros del legado restaurados (o nuevos) sin campos perdidos ni alterados.</summary>
        public bool LegacyIntact { get; internal set; } = true;

        public bool ReloadChecked { get; internal set; }

        public bool ReloadStable { get; internal set; }

        /// <summary>El legado que pasaría a la campaña siguiente es idéntico en la partida y en su recarga.</summary>
        public bool LegacyReloadEqual { get; internal set; }

        /// <summary>Componentes de la huella de estado que difieren entre la partida y su recarga.</summary>
        public IReadOnlyList<string> ReloadParts => _reloadParts;

        public string ReloadError { get; internal set; } = string.Empty;

        public double AuditMilliseconds { get; internal set; }

        public double ReloadMilliseconds { get; internal set; }

        /// <summary>Ranura donde se conservó el archivo original de una versión distinta antes de la primera reescritura.</summary>
        public string PreservedAs { get; internal set; } = string.Empty;

        public IReadOnlyList<string> Findings => _findings;

        public bool FromOtherVersion => Direction != 0;

        public SaveAuditVerdict Verdict
        {
            get
            {
                if (Missing > 0 || Lost > 0 || Altered > 0 || !LegacyIntact || (ReloadChecked && (!ReloadStable || !LegacyReloadEqual))) return SaveAuditVerdict.Damaged;
                if (Discarded > 0 || Unlisted > 0 || PrecisionRisks > 0) return SaveAuditVerdict.Reserved;
                return SaveAuditVerdict.Intact;
            }
        }

        public string VerdictName => NameOf(Verdict);

        public static string NameOf(SaveAuditVerdict verdict)
        {
            switch (verdict)
            {
                case SaveAuditVerdict.Damaged: return "PARTIDA CON DAÑOS";
                case SaveAuditVerdict.Reserved: return "ÍNTEGRA CON RESERVAS";
                default: return "PARTIDA ÍNTEGRA";
            }
        }

        public string DirectionName => Direction < 0 ? "VERSIÓN ANTERIOR" : Direction > 0 ? "VERSIÓN POSTERIOR" : "MISMA VERSIÓN";

        public string ReloadName => !ReloadChecked ? "NO COMPROBADA"
            : ReloadError.Length > 0 ? "FALLIDA: " + ReloadError
            : ReloadStable && LegacyReloadEqual ? "HUELLA ESTABLE"
            : !ReloadStable ? "HUELLA DISTINTA EN " + _reloadParts.Count + " COMPONENTE(S)"
            : "LEGADO DISTINTO EN LA RECARGA";

        public string LegacyName => LegacyIntact ? "ÍNTEGRO (" + LegacyRecords + " REGISTROS)" : "CON DAÑOS";

        /// <summary>Línea de parte por radio.</summary>
        public string Summary
        {
            get
            {
                var b = new StringBuilder(220);
                b.Append("AUDITORÍA DE CARGA: ARCHIVO ").Append(FileVersion.Length > 0 ? FileVersion : "SIN VERSIÓN")
                    .Append(" (ESQUEMA ").Append(FileSchema.ToString(CultureInfo.InvariantCulture)).Append(") EN ").Append(RunningVersion).Append(". ")
                    .Append(Restored).Append(" REGISTRO(S) RESTAURADO(S), ").Append(New).Append(" NUEVO(S), ").Append(Missing).Append(" AUSENTE(S)");
                if (Discarded > 0) b.Append(", ").Append(Discarded).Append(" DESCARTADO(S)");
                if (Retained > 0) b.Append(", ").Append(Retained).Append(" CONSERVADO(S) SIN LECTURA");
                b.Append(". ").Append(Thousands(Compared)).Append(" CAMPOS, ").Append(Lost).Append(" PERDIDO(S), ")
                    .Append(Altered).Append(" ALTERADO(S). LEGADO ").Append(LegacyName).Append(". RECARGA: ").Append(ReloadName).Append(". ").Append(VerdictName);
                return b.ToString();
            }
        }

        /// <summary>Cifra con separador de millares de la consola (espacio).</summary>
        public static string Thousands(int n) => n.ToString("#,0", CultureInfo.InvariantCulture).Replace(',', ' ');

        internal List<SaveAuditEntry> MutableEntries => _entries;

        internal void Find(string text)
        {
            if (_findings.Count < MaxFindings) _findings.Add(text);
        }

        internal void ReloadPart(string name) => _reloadParts.Add(name);

        public SaveAuditEntry Entry(string key)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Key == key) return _entries[i];
            }

            return null;
        }
    }

    /// <summary>
    /// Auditoría de carga (0.0.93). Justo después de restaurar una partida, antes de cualquier cómputo de ausencia, vuelve a
    /// leer el estado de todos los registros y lo coteja campo a campo con el archivo: nada del archivo debe perderse ni
    /// cambiar de valor. Clasifica cada bloque de datos con el catálogo de persistencia (restaurado, nuevo, ausente,
    /// descartado, conservado, retirado) y comprueba el legado de la campaña (doctrina, árbol, veteranos, méritos…). Con una
    /// fábrica de núcleos, además archiva la partida en memoria, la relee en un núcleo gemelo y compara sus huellas de estado:
    /// una partida recargada tiene que ser la misma partida.
    /// </summary>
    public static class SaveAudit
    {
        /// <summary>Tolerancia relativa al cotejar números (las cifras se escriben en formato de ida y vuelta).</summary>
        public const double Tolerance = 1e-9;

        private static readonly string[] KeyNames = { "id", "key", "n", "k", "sector", "item", "node", "name", "s" };

        /// <summary>
        /// Audita una partida recién restaurada. <paramref name="fileGame"/> es el objeto "game" del archivo ya migrado; el
        /// núcleo no debe haber avanzado ningún ciclo desde la restauración.
        /// </summary>
        public static SaveAuditReport Inspect(JsonObject fileGame, SaveHeader header, GameManager game, RestoreContext restore)
        {
            Guard.NotNull(fileGame, nameof(fileGame));
            Guard.NotNull(game, nameof(game));
            var watch = Stopwatch.StartNew();
            var report = new SaveAuditReport
            {
                FileVersion = header != null ? header.GameVersion ?? string.Empty : string.Empty,
                FileSchema = header != null ? header.Schema : 0,
            };
            report.Direction = GameVersion.TryParse(report.FileVersion, out _, out _, out _) ? Math.Sign(GameVersion.Compare(report.FileVersion, GameVersion.Current)) : -1;

            GameCatalog catalog;
            PersistenceCatalog persistence = game.Context.Services.TryGet(out catalog) && catalog.Persistence != null ? catalog.Persistence : new PersistenceCatalog(null);
            JsonObject fileParticipants = fileGame.GetObject("participants");
            JsonObject now = GameSnapshot.Capture(game).GetObject("participants");

            if (restore != null)
            {
                for (int i = 0; i < restore.Restored.Count; i++) Add(report, persistence, restore.Restored[i], SaveAuditStatus.Restored);
                for (int i = 0; i < restore.Fresh.Count; i++)
                {
                    string key = restore.Fresh[i];
                    PersistenceDefinition d = persistence.Find(key);
                    bool expected = d != null && report.Direction <= 0 && GameVersion.TryParse(report.FileVersion, out _, out _, out _)
                                    && GameVersion.Compare(d.Since, report.FileVersion) <= 0;
                    Add(report, persistence, key, expected ? SaveAuditStatus.Missing : SaveAuditStatus.New);
                }

                for (int i = 0; i < restore.Discarded.Count; i++)
                {
                    string key = restore.Discarded[i];
                    Add(report, persistence, key, persistence.IsRetired(key) ? SaveAuditStatus.Retired : SaveAuditStatus.Discarded);
                }

                for (int i = 0; i < restore.Retained.Count; i++) Add(report, persistence, restore.Retained[i], SaveAuditStatus.Retained);
            }

            for (int i = 0; i < report.MutableEntries.Count; i++)
            {
                SaveAuditEntry e = report.MutableEntries[i];
                if (e.Status == SaveAuditStatus.Restored || e.Status == SaveAuditStatus.Retained)
                {
                    JsonValue before, after;
                    if (fileParticipants.TryGet(e.Key, out before) && now.TryGet(e.Key, out after))
                    {
                        var c = new Comparison(report, e);
                        c.Diff(e.Key, before, after);
                    }
                }

                if (e.Status == SaveAuditStatus.Missing) report.Find("AUSENTE " + e.Name + " (" + e.Key + "): LA VERSIÓN " + report.FileVersion + " YA LO GUARDABA");
                if (e.Status == SaveAuditStatus.Discarded) report.Find("DESCARTADO " + e.Key + ": SIN LECTURA EN " + GameVersion.Current);
                if (e.Status == SaveAuditStatus.Unlisted) report.Find("REGISTRO SIN CATALOGAR: " + e.Key);
                Tally(report, e);
            }

            foreach (string key in now.Keys)
            {
                JsonValue v;
                if (now.TryGet(key, out v)) ScanPrecision(report, key, v);
            }

            report.AuditMilliseconds = watch.Elapsed.TotalMilliseconds;
            return report;
        }

        /// <summary>
        /// Recarga de comprobación: archiva la partida en memoria, la relee en un núcleo gemelo creado con
        /// <paramref name="factory"/> (sin registros de radio ni archivo propios) y compara la huella de estado y el legado.
        /// El gemelo se cierra al terminar; la partida no cambia.
        /// </summary>
        public static void VerifyReload(SaveAuditReport report, GameManager game, Func<GameConfig, GameManager> factory)
        {
            Guard.NotNull(report, nameof(report));
            Guard.NotNull(game, nameof(game));
            Guard.NotNull(factory, nameof(factory));
            var watch = Stopwatch.StartNew();
            report.ReloadChecked = true;
            GameManager twin = null;
            try
            {
                string text = JsonWriter.Write(GameSnapshot.Capture(game), false);
                twin = factory(game.Config.Clone());
                if (twin == null) throw new InvalidOperationException("la fábrica no devolvió un núcleo");
                twin.StartFromSnapshot(JsonReader.ParseObject(text), true);
                if (twin.State != GameState.Running) throw new InvalidOperationException("el gemelo no arrancó (" + twin.State + ")");
                report.ReloadStable = twin.ComputeStateHash() == game.ComputeStateHash();
                if (!report.ReloadStable)
                {
                    IReadOnlyList<KeyValuePair<string, ulong>> a = game.ComputeStateHashParts();
                    IReadOnlyList<KeyValuePair<string, ulong>> b = twin.ComputeStateHashParts();
                    var map = new Dictionary<string, ulong>(StringComparer.Ordinal);
                    for (int i = 0; i < b.Count; i++) map[b[i].Key] = b[i].Value;
                    for (int i = 0; i < a.Count; i++)
                    {
                        ulong h;
                        if (!map.TryGetValue(a[i].Key, out h) || h != a[i].Value)
                        {
                            report.ReloadPart(a[i].Key);
                            report.Find("RECARGA: HUELLA DISTINTA EN " + a[i].Key);
                        }
                    }
                }

                report.LegacyReloadEqual = LegacyFingerprint(game) == LegacyFingerprint(twin);
                if (!report.LegacyReloadEqual) report.Find("RECARGA: EL LEGADO DE LA CAMPAÑA NO COINCIDE");
            }
            catch (Exception ex) when (ex is SaveDataException || ex is JsonException || ex is InvalidOperationException || ex is ArgumentException)
            {
                report.ReloadStable = false;
                report.LegacyReloadEqual = false;
                report.ReloadError = ex.Message.ToUpperInvariant();
                report.Find("RECARGA FALLIDA: " + report.ReloadError);
            }
            finally
            {
                if (twin != null) twin.Dispose();
                report.ReloadMilliseconds = watch.Elapsed.TotalMilliseconds;
            }
        }

        /// <summary>Legado que pasaría a la campaña siguiente, en texto (los registros de legado en su orden de servicio).</summary>
        public static string LegacyFingerprint(GameManager game)
        {
            var b = new StringBuilder(1024);
            IReadOnlyList<object> services = game.Context.Services.All;
            for (int i = 0; i < services.Count; i++)
            {
                if (services[i] is ILegacyParticipant p)
                {
                    JsonObject carry = p.CaptureLegacy();
                    b.Append(p.LegacyKey).Append('=').Append(carry != null ? JsonWriter.Write(carry, false) : "-").Append(';');
                }
            }

            return b.ToString();
        }

        private static void Add(SaveAuditReport report, PersistenceCatalog persistence, string key, SaveAuditStatus status)
        {
            PersistenceDefinition d = persistence.Find(key);
            var e = new SaveAuditEntry
            {
                Key = key,
                Name = persistence.NameOf(key),
                Section = d != null ? d.Section : string.Empty,
                Since = d != null ? d.Since : string.Empty,
                Legacy = d != null && d.Legacy,
                Status = status,
            };
            if (d == null && !persistence.IsEmpty && (status == SaveAuditStatus.Restored || status == SaveAuditStatus.New || status == SaveAuditStatus.Missing))
            {
                e.Status = SaveAuditStatus.Unlisted;
            }

            report.MutableEntries.Add(e);
        }

        private static void Tally(SaveAuditReport r, SaveAuditEntry e)
        {
            switch (e.Status)
            {
                case SaveAuditStatus.Restored: r.Restored++; break;
                case SaveAuditStatus.New: r.New++; break;
                case SaveAuditStatus.Missing: r.Missing++; break;
                case SaveAuditStatus.Discarded: r.Discarded++; break;
                case SaveAuditStatus.Retained: r.Retained++; break;
                case SaveAuditStatus.Retired: r.Retired++; break;
                case SaveAuditStatus.Unlisted: r.Unlisted++; break;
            }

            r.Compared += e.Compared;
            r.Lost += e.Lost;
            r.Altered += e.Altered;
            r.Trimmed += e.Trimmed;
            r.Added += e.Added;
            if (e.Legacy)
            {
                r.LegacyRecords++;
                bool ok = (e.Status == SaveAuditStatus.Restored || e.Status == SaveAuditStatus.New) && e.Lost == 0 && e.Altered == 0;
                if (!ok) r.LegacyIntact = false;
            }
        }

        private static void ScanPrecision(SaveAuditReport report, string path, JsonValue v)
        {
            switch (v.Type)
            {
                case JsonType.Number:
                    double d = ((JsonNumber)v).Value;
                    if (PrecisionRisk(d))
                    {
                        report.PrecisionRisks++;
                        report.Find("PRECISIÓN: " + path + " = " + d.ToString("R", CultureInfo.InvariantCulture));
                    }

                    break;
                case JsonType.Array:
                    var a = (JsonArray)v;
                    for (int i = 0; i < a.Count; i++) ScanPrecision(report, path + "[]", a[i]);
                    break;
                case JsonType.Object:
                    var o = (JsonObject)v;
                    foreach (string k in o.Keys)
                    {
                        JsonValue c;
                        if (o.TryGet(k, out c)) ScanPrecision(report, path + "." + k, c);
                    }

                    break;
            }
        }

        /// <summary>
        /// Cifra con riesgo de precisión: entera, por encima de 2^53 en valor absoluto y dentro del rango de 64 bits, y que
        /// no es una potencia de dos. Las potencias de dos son los centinelas habituales (long.MinValue / 2) y se escriben
        /// exactas; por encima de 2^63 solo hay cifras de coma flotante (los topes de 1e300), no enteros.
        /// </summary>
        public static bool PrecisionRisk(double d)
        {
            double a = Math.Abs(d);
            if (a <= JsonValue.ExactIntegerLimit || a >= JsonValue.TwoTo63 || d != Math.Floor(d)) return false;
            int exponent;
            return Frexp(a, out exponent) != 0.5;
        }

        private static double Frexp(double a, out int exponent)
        {
            exponent = (int)Math.Floor(Math.Log(a, 2)) + 1;
            double m = a / Math.Pow(2, exponent);
            if (m >= 1) { m /= 2; exponent++; }
            if (m < 0.5) { m *= 2; exponent--; }
            return m;
        }

        /// <summary>Valor nulo o inicial: una relectura que lo omite no pierde nada.</summary>
        internal static bool IsDefault(JsonValue v)
        {
            switch (v.Type)
            {
                case JsonType.Null: return true;
                case JsonType.Bool: return !((JsonBool)v).Value;
                case JsonType.Number: return ((JsonNumber)v).Value == 0;
                case JsonType.String: return ((JsonString)v).Value.Length == 0;
                case JsonType.Array:
                    var a = (JsonArray)v;
                    for (int i = 0; i < a.Count; i++)
                    {
                        if (!IsDefault(a[i])) return false;
                    }

                    return true;
                case JsonType.Object:
                    var o = (JsonObject)v;
                    foreach (string k in o.Keys)
                    {
                        JsonValue c;
                        if (KeyLike(k)) continue;
                        if (o.TryGet(k, out c) && !IsDefault(c)) return false;
                    }

                    return true;
            }

            return false;
        }

        private static bool KeyLike(string k)
        {
            for (int i = 0; i < KeyNames.Length; i++)
            {
                if (KeyNames[i] == k) return true;
            }

            return false;
        }

        /// <summary>Igualdad estructural (números con tolerancia relativa).</summary>
        internal static bool Same(JsonValue a, JsonValue b)
        {
            if (a.Type != b.Type) return false;
            switch (a.Type)
            {
                case JsonType.Null: return true;
                case JsonType.Bool: return ((JsonBool)a).Value == ((JsonBool)b).Value;
                case JsonType.Number: return Close(((JsonNumber)a).Value, ((JsonNumber)b).Value);
                case JsonType.String: return string.Equals(((JsonString)a).Value, ((JsonString)b).Value, StringComparison.Ordinal);
                case JsonType.Array:
                    var x = (JsonArray)a;
                    var y = (JsonArray)b;
                    if (x.Count != y.Count) return false;
                    for (int i = 0; i < x.Count; i++)
                    {
                        if (!Same(x[i], y[i])) return false;
                    }

                    return true;
                default:
                    var p = (JsonObject)a;
                    var q = (JsonObject)b;
                    if (p.Count != q.Count) return false;
                    foreach (string k in p.Keys)
                    {
                        JsonValue m, n;
                        if (!p.TryGet(k, out m) || !q.TryGet(k, out n) || !Same(m, n)) return false;
                    }

                    return true;
            }
        }

        private static bool Close(double x, double y) => x == y || Math.Abs(x - y) <= Tolerance * Math.Max(1, Math.Abs(x));

        private static string Short(JsonValue v)
        {
            string t = JsonWriter.Write(v, false);
            return t.Length <= 48 ? t : t.Substring(0, 45) + "...";
        }

        private sealed class Comparison
        {
            private readonly SaveAuditReport _report;
            private readonly SaveAuditEntry _entry;

            public Comparison(SaveAuditReport report, SaveAuditEntry entry)
            {
                _report = report;
                _entry = entry;
            }

            public void Diff(string path, JsonValue a, JsonValue b)
            {
                if (Same(a, b))
                {
                    _entry.Compared += Math.Max(1, Leaves(a));
                    return;
                }

                if (a.Type == JsonType.Object && b.Type == JsonType.Object)
                {
                    var oa = (JsonObject)a;
                    var ob = (JsonObject)b;
                    foreach (string k in oa.Keys)
                    {
                        JsonValue x, y;
                        oa.TryGet(k, out x);
                        if (!ob.TryGet(k, out y))
                        {
                            Drop(path + "." + k, x);
                            continue;
                        }

                        Diff(path + "." + k, x, y);
                    }

                    foreach (string k in ob.Keys)
                    {
                        if (!oa.Has(k)) _entry.Added++;
                    }

                    return;
                }

                if (a.Type == JsonType.Array && b.Type == JsonType.Array)
                {
                    DiffArray(path, (JsonArray)a, (JsonArray)b);
                    return;
                }

                if (a.Type == JsonType.Object || a.Type == JsonType.Array)
                {
                    Alter(path, a, b, Leaves(a));
                    return;
                }

                _entry.Compared++;
                if (!Same(a, b)) Alter(path, a, b, 0);
            }

            private void DiffArray(string path, JsonArray a, JsonArray b)
            {
                string key = UniqueKey(a, b);
                if (key != null)
                {
                    var map = new Dictionary<string, JsonValue>(StringComparer.Ordinal);
                    for (int i = 0; i < b.Count; i++) map[KeyOf((JsonObject)b[i], key)] = b[i];
                    for (int i = 0; i < a.Count; i++)
                    {
                        string id = KeyOf((JsonObject)a[i], key);
                        JsonValue m;
                        if (!map.TryGetValue(id, out m))
                        {
                            Drop(path + "[" + key + "=" + id + "]", a[i]);
                            continue;
                        }

                        map.Remove(id);
                        Diff(path + "[" + key + "=" + id + "]", a[i], m);
                    }

                    _entry.Added += map.Count;
                    return;
                }

                // Sin clave única: primero como multiconjunto (el orden de una lista sin clave no es dato).
                var pool = new List<JsonValue>(b.Count);
                for (int i = 0; i < b.Count; i++) pool.Add(b[i]);
                var unmatched = new List<int>();
                for (int i = 0; i < a.Count; i++)
                {
                    int hit = -1;
                    for (int j = 0; j < pool.Count; j++)
                    {
                        if (Same(a[i], pool[j]))
                        {
                            hit = j;
                            break;
                        }
                    }

                    if (hit >= 0)
                    {
                        _entry.Compared += Math.Max(1, Leaves(a[i]));
                        pool.RemoveAt(hit);
                    }
                    else
                    {
                        unmatched.Add(i);
                    }
                }

                if (unmatched.Count == 0)
                {
                    _entry.Added += pool.Count;
                    return;
                }

                bool aligned = a.Count == b.Count;
                for (int i = 0; i < a.Count && aligned; i++) aligned = a[i].Type == b[i].Type;
                if (aligned)
                {
                    // Misma longitud y forma: el cotejo por posición localiza el campo que cambió (series, tablas).
                    for (int u = 0; u < unmatched.Count; u++)
                    {
                        int i = unmatched[u];
                        Diff(path + "[" + i.ToString(CultureInfo.InvariantCulture) + "]", a[i], b[i]);
                    }

                    return;
                }

                for (int u = 0; u < unmatched.Count; u++)
                {
                    int i = unmatched[u];
                    Drop(path + "[" + i.ToString(CultureInfo.InvariantCulture) + "]", a[i]);
                }

                _entry.Added += pool.Count;
            }

            private void Drop(string path, JsonValue v)
            {
                int n = Math.Max(1, Leaves(v));
                _entry.Compared += n;
                if (IsDefault(v))
                {
                    _entry.Trimmed += n;
                    return;
                }

                _entry.Lost += n;
                string text = "PERDIDO " + path + " = " + Short(v);
                if (_entry.Detail.Length == 0) _entry.Detail = text;
                _report.Find(text);
            }

            private void Alter(string path, JsonValue a, JsonValue b, int leaves)
            {
                int n = Math.Max(1, leaves);
                _entry.Compared += leaves;
                _entry.Altered += n;
                string text = "ALTERADO " + path + ": " + Short(a) + " -> " + Short(b);
                if (_entry.Detail.Length == 0) _entry.Detail = text;
                _report.Find(text);
            }

            private static int Leaves(JsonValue v)
            {
                switch (v.Type)
                {
                    case JsonType.Array:
                        var a = (JsonArray)v;
                        int n = 0;
                        for (int i = 0; i < a.Count; i++) n += Leaves(a[i]);
                        return n;
                    case JsonType.Object:
                        var o = (JsonObject)v;
                        int m = 0;
                        foreach (string k in o.Keys)
                        {
                            JsonValue c;
                            if (o.TryGet(k, out c)) m += Leaves(c);
                        }

                        return m;
                    default:
                        return 1;
                }
            }

            private static string UniqueKey(JsonArray a, JsonArray b)
            {
                if (a.Count == 0) return null;
                for (int i = 0; i < KeyNames.Length; i++)
                {
                    if (Unique(a, KeyNames[i]) && Unique(b, KeyNames[i])) return KeyNames[i];
                }

                return null;
            }

            private static bool Unique(JsonArray a, string key)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < a.Count; i++)
                {
                    if (a[i].Type != JsonType.Object) return false;
                    JsonValue v;
                    if (!((JsonObject)a[i]).TryGet(key, out v) || (v.Type != JsonType.String && v.Type != JsonType.Number)) return false;
                    if (!seen.Add(KeyText(v))) return false;
                }

                return true;
            }

            private static string KeyOf(JsonObject o, string key)
            {
                JsonValue v;
                return o.TryGet(key, out v) ? KeyText(v) : string.Empty;
            }

            private static string KeyText(JsonValue v) => v.Type == JsonType.String
                ? ((JsonString)v).Value
                : ((JsonNumber)v).Value.ToString("R", CultureInfo.InvariantCulture);
        }
    }
}
