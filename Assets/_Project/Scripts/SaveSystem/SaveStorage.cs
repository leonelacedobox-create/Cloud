using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Retaguardia.Core.Diagnostics;

namespace Retaguardia.SaveSystem
{
    /// <summary>Almacén de partidas por ranura ("save" → save.json), con copia de respaldo de la escritura anterior.</summary>
    public interface ISaveStorage
    {
        /// <summary>Dónde está la ranura, para el jugador. Es fija para cada ranura: el panel ARCHIVO la pide de nuevo solo si cambian el almacén o la ranura (0.0.93).</summary>
        string Describe(string slot);

        bool Exists(string slot);

        bool TryRead(string slot, out string text);

        bool TryReadBackup(string slot, out string text);

        /// <summary>Escritura atómica: el contenido anterior pasa a ser la copia de respaldo.</summary>
        void Write(string slot, string text);

        /// <summary>Aparta un archivo ilegible para su examen sin sobrescribirlo; devuelve su nuevo nombre.</summary>
        string Quarantine(string slot);

        bool Delete(string slot);
    }

    /// <summary>
    /// Partidas en disco: &lt;dir&gt;/&lt;ranura&gt;.json, respaldo &lt;ranura&gt;.json.bak. Escribe en un
    /// temporal y lo sustituye en una sola operación para no dejar archivos a medias.
    /// </summary>
    public sealed class FileSaveStorage : ISaveStorage
    {
        private static readonly Encoding Utf8 = new UTF8Encoding(false);

        public FileSaveStorage(string directory)
        {
            Directory = Guard.NotNullOrWhiteSpace(directory, nameof(directory));
        }

        public string Directory { get; }

        public string PathOf(string slot) => Path.Combine(Directory, CheckSlot(slot) + ".json");

        public string Describe(string slot) => PathOf(slot);

        public bool Exists(string slot) => File.Exists(PathOf(slot));

        public bool TryRead(string slot, out string text) => TryReadFile(PathOf(slot), out text);

        public bool TryReadBackup(string slot, out string text) => TryReadFile(PathOf(slot) + ".bak", out text);

        public void Write(string slot, string text)
        {
            System.IO.Directory.CreateDirectory(Directory);
            string path = PathOf(slot);
            string temp = path + ".tmp";
            string backup = path + ".bak";
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, Utf8))
            {
                writer.Write(text);
                writer.Flush();
                stream.Flush(true);
            }

            if (File.Exists(path))
            {
                try
                {
                    File.Replace(temp, path, backup, true);
                    return;
                }
                catch (PlatformNotSupportedException)
                {
                    File.Copy(path, backup, true);
                    File.Delete(path);
                }
            }

            File.Move(temp, path);
        }

        public string Quarantine(string slot)
        {
            string path = PathOf(slot);
            if (!File.Exists(path)) return null;
            string target = Path.Combine(Directory, slot + ".corrupt." + DateTime.UtcNow.ToString("yyyyMMddHHmmss") + ".json");
            File.Move(path, target);
            return target;
        }

        public bool Delete(string slot)
        {
            string path = PathOf(slot);
            bool any = File.Exists(path);
            if (any) File.Delete(path);
            if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
            return any;
        }

        private static bool TryReadFile(string path, out string text)
        {
            if (!File.Exists(path))
            {
                text = null;
                return false;
            }

            text = File.ReadAllText(path, Utf8);
            return true;
        }

        private static string CheckSlot(string slot)
        {
            Guard.NotNullOrWhiteSpace(slot, nameof(slot));
            foreach (char c in slot)
            {
                if (!(char.IsLetterOrDigit(c) || c == '_' || c == '-')) throw new ArgumentException("Nombre de ranura no válido: '" + slot + "'.");
            }

            return slot;
        }
    }

    /// <summary>Partidas en memoria (pruebas, simulación sin cabeza).</summary>
    public sealed class MemorySaveStorage : ISaveStorage
    {
        private readonly Dictionary<string, string> _files = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _backups = new Dictionary<string, string>(StringComparer.Ordinal);

        public int Writes { get; private set; }

        public string Describe(string slot) => "memoria:" + slot;

        public bool Exists(string slot) => _files.ContainsKey(slot);

        public bool TryRead(string slot, out string text) => _files.TryGetValue(slot, out text);

        public bool TryReadBackup(string slot, out string text) => _backups.TryGetValue(slot, out text);

        public void Write(string slot, string text)
        {
            string previous;
            if (_files.TryGetValue(slot, out previous)) _backups[slot] = previous;
            _files[slot] = text;
            Writes++;
        }

        /// <summary>Sustituye el contenido sin rotar el respaldo (simula corrupción en pruebas).</summary>
        public void Overwrite(string slot, string text) => _files[slot] = text;

        public string Quarantine(string slot)
        {
            string text;
            if (!_files.TryGetValue(slot, out text)) return null;
            _files.Remove(slot);
            _files[slot + ".corrupt"] = text;
            return slot + ".corrupt";
        }

        public bool Delete(string slot)
        {
            _backups.Remove(slot);
            return _files.Remove(slot);
        }
    }
}
