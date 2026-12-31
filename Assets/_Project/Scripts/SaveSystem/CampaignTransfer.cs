using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;

namespace Retaguardia.SaveSystem
{
    /// <summary>
    /// Examen de un código o archivo de campaña antes de importarlo (0.0.83): se decodifica, se comprueban su CRC, la suma
    /// de control de la partida, su formato y su esquema, y se lee la cabecera. Nada de la campaña en curso se toca.
    /// </summary>
    public sealed class TransferPreview
    {
        /// <summary>Se puede importar.</summary>
        public bool Valid { get; internal set; }

        /// <summary>Motivo del rechazo, en texto de parte.</summary>
        public string Error { get; internal set; } = string.Empty;

        /// <summary>De dónde salió: PORTAPAPELES o el nombre del archivo.</summary>
        public string Source { get; internal set; } = string.Empty;

        /// <summary>El texto era un archivo de partida en JSON y no un código.</summary>
        public bool RawJson { get; internal set; }

        public int InputChars { get; internal set; }

        public int SaveBytes { get; internal set; }

        public string Fingerprint { get; internal set; } = string.Empty;

        public SaveHeader Header { get; internal set; }

        /// <summary>La partida se archivó con otra versión del juego (se carga igual; el esquema decide).</summary>
        public bool OtherVersion { get; internal set; }

        /// <summary>Migraciones de esquema que se aplicarán al cargarla.</summary>
        public int PendingMigrations { get; internal set; }

        internal string SaveText { get; set; }
    }

    /// <summary>Resultado de una importación de campaña.</summary>
    public sealed class ImportOutcome
    {
        public bool Executed { get; internal set; }

        public string Detail { get; internal set; } = string.Empty;

        /// <summary>Núcleo de la campaña importada, ya en marcha (null si no se ejecutó).</summary>
        public GameManager Game { get; internal set; }

        public LoadOutcome Load { get; internal set; }

        /// <summary>La campaña sustituida quedó apartada en la ranura previa.</summary>
        public bool PreviousArchived { get; internal set; }

        public string PreviousTime { get; internal set; } = string.Empty;

        /// <summary>La campaña importada quedó escrita en la ranura principal.</summary>
        public bool Saved { get; internal set; }
    }

    public static class CampaignTransfer
    {
        public const string Clipboard = "PORTAPAPELES";

        /// <summary>Decodifica y valida sin cargar ni arrancar nada.</summary>
        public static TransferPreview Inspect(string input, string source, SaveMigrator migrator = null)
        {
            var p = new TransferPreview { Source = string.IsNullOrEmpty(source) ? Clipboard : source, InputChars = input?.Length ?? 0 };
            string text, error, code;
            bool raw;
            if (!CampaignCode.TryDecode(input, out text, out raw, out code, out error))
            {
                p.Error = error;
                return p;
            }

            p.RawJson = raw;
            p.SaveBytes = Encoding.UTF8.GetByteCount(text);
            if (p.SaveBytes > CampaignCode.MaxDecodedBytes)
            {
                p.Error = "PARTIDA FUERA DE LÍMITE (" + CampaignCode.Kb(p.SaveBytes) + ")";
                return p;
            }

            p.Fingerprint = raw ? "JSON" : CampaignCode.Fingerprint(code);
            JsonObject doc;
            try
            {
                doc = SaveDocument.Parse(text);
                p.Header = SaveDocument.ReadHeader(doc);
            }
            catch (Exception ex) when (ex is SaveDataException || ex is JsonException || ex is FormatException || ex is ArgumentException)
            {
                p.Error = "PARTIDA NO VÁLIDA: " + ex.Message.ToUpperInvariant();
                return p;
            }

            int current = (migrator ?? new SaveMigrator()).CurrentSchema;
            if (p.Header.Schema > current)
            {
                p.Error = "PARTIDA DE UN ESQUEMA POSTERIOR (" + p.Header.Schema + " FRENTE A " + current + "), ARCHIVADA CON LA VERSIÓN "
                    + p.Header.GameVersion + ". ACTUALICE EL JUEGO PARA IMPORTARLA";
                return p;
            }

            p.PendingMigrations = current - p.Header.Schema;
            p.OtherVersion = !string.Equals(p.Header.GameVersion, GameVersion.Current, StringComparison.Ordinal);
            p.SaveText = text;
            p.Valid = true;
            return p;
        }
    }

    /// <summary>Un archivo de la carpeta de exportación.</summary>
    public sealed class CampaignFileEntry
    {
        public string Name { get; internal set; } = string.Empty;

        public long Bytes { get; internal set; }

        public DateTime ModifiedUtc { get; internal set; }
    }

    /// <summary>
    /// Carpeta de exportación (0.0.83): hojas de código de campaña (.rtg) escritas por la consola y, para importarlas,
    /// también archivos de partida (.json) o de texto (.txt) dejados por el jugador. Solo nombres de archivo sencillos dentro
    /// de la carpeta, y con tope de tamaño.
    /// </summary>
    public sealed class CampaignFileStore
    {
        public const string Extension = ".rtg";

        public const long MaxFileBytes = 64L * 1024 * 1024;

        private static readonly string[] Readable = { ".rtg", ".json", ".txt" };

        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        public CampaignFileStore(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("Carpeta vacía.", nameof(directory));
            Directory = directory;
        }

        public string Directory { get; }

        /// <summary>Nombre de la hoja: RTG_SEMILLA8_DÍA-HORA_FECHAUTC.rtg; con sufijo si ya existe.</summary>
        public static string NameOf(SaveHeader header, DateTime utc)
        {
            var time = new StringBuilder();
            foreach (char c in header?.CampaignTime ?? string.Empty)
            {
                if (char.IsLetterOrDigit(c) && c < 128) time.Append(c);
                else if (c == ' ') time.Append('-');
            }

            string seed = header != null ? GameSnapshot.Hex(header.Seed).Substring(8) : "00000000";
            return "RTG_" + seed + "_" + (time.Length > 0 ? time.ToString() : "SINHORA") + "_" + utc.ToUniversalTime().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + Extension;
        }

        /// <summary>Escribe la hoja (en un temporal y renombrado) y devuelve su nombre.</summary>
        public string Write(SaveHeader header, string sheet, DateTime utc)
        {
            System.IO.Directory.CreateDirectory(Directory);
            string name = NameOf(header, utc);
            string path = Path.Combine(Directory, name);
            for (int n = 2; File.Exists(path); n++)
            {
                name = Path.GetFileNameWithoutExtension(NameOf(header, utc)) + "_" + n + Extension;
                path = Path.Combine(Directory, name);
            }

            string temp = path + ".tmp";
            File.WriteAllText(temp, sheet, Utf8);
            File.Move(temp, path);
            return name;
        }

        /// <summary>Archivos legibles de la carpeta, del más reciente al más antiguo.</summary>
        public IReadOnlyList<CampaignFileEntry> List(int max)
        {
            var list = new List<CampaignFileEntry>();
            if (!System.IO.Directory.Exists(Directory)) return list;
            foreach (string path in System.IO.Directory.GetFiles(Directory))
            {
                string ext = Path.GetExtension(path).ToLowerInvariant();
                if (Array.IndexOf(Readable, ext) < 0) continue;
                var info = new FileInfo(path);
                list.Add(new CampaignFileEntry { Name = info.Name, Bytes = info.Length, ModifiedUtc = info.LastWriteTimeUtc });
            }

            list.Sort((a, b) =>
            {
                int c = b.ModifiedUtc.CompareTo(a.ModifiedUtc);
                return c != 0 ? c : string.CompareOrdinal(b.Name, a.Name);
            });
            if (max > 0 && list.Count > max) list.RemoveRange(max, list.Count - max);
            return list;
        }

        /// <summary>Lee un archivo de la carpeta por su nombre sencillo. El error va en texto de parte.</summary>
        public bool TryRead(string name, out string text, out string error)
        {
            text = null;
            if (!IsPlainName(name))
            {
                error = "NOMBRE DE ARCHIVO NO ADMITIDO";
                return false;
            }

            string path = Path.Combine(Directory, name);
            if (!File.Exists(path))
            {
                error = "ARCHIVO NO ENCONTRADO EN LA CARPETA DE EXPORTACIÓN";
                return false;
            }

            long length = new FileInfo(path).Length;
            if (length > MaxFileBytes)
            {
                error = "ARCHIVO FUERA DE LÍMITE (" + CampaignCode.Kb(length) + ")";
                return false;
            }

            text = File.ReadAllText(path, Utf8);
            error = null;
            return true;
        }

        public static bool IsPlainName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 128 || name == "." || name.Contains("..")) return false;
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.IndexOf('/') >= 0 || name.IndexOf('\\') >= 0 || name.IndexOf(':') >= 0) return false;
            return Array.IndexOf(Readable, Path.GetExtension(name).ToLowerInvariant()) >= 0;
        }
    }
}
