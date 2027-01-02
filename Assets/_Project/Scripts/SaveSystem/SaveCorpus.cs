using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Retaguardia.SaveSystem
{
    /// <summary>Partida del corpus de compatibilidad: archivo, versión que lo escribió y texto del archivo.</summary>
    public sealed class SaveCorpusFile
    {
        public string Path { get; internal set; } = string.Empty;

        public string Name { get; internal set; } = string.Empty;

        /// <summary>Versión que escribió la partida, leída del nombre (v0_0_64_b → 0.0.64).</summary>
        public string Version { get; internal set; } = string.Empty;

        public string Text { get; internal set; } = string.Empty;
    }

    /// <summary>
    /// Corpus de compatibilidad de partidas (0.0.93): partidas reales archivadas por versiones publicadas (de 0.0.4 en
    /// adelante) durante sus baterías sin cabeza, comprimidas en GZip, una a tres por versión. Las pruebas y el escenario
    /// de persistencia cargan cada una en la versión en curso y exigen cero campos perdidos, legado íntegro y recarga
    /// estable. Nombre: v&lt;M&gt;_&lt;m&gt;_&lt;p&gt;_&lt;letra&gt;.bytes.
    /// </summary>
    public static class SaveCorpus
    {
        public const string RelativeDirectory = "Assets/_Project/Tests/SaveCorpus";

        public const string Extension = ".bytes";

        /// <summary>Localiza el corpus subiendo desde el directorio actual y el de la aplicación.</summary>
        public static string FindDirectory(params string[] startDirectories)
        {
            var starts = new List<string>();
            if (startDirectories != null) starts.AddRange(startDirectories);
            starts.Add(Directory.GetCurrentDirectory());
            starts.Add(AppContext.BaseDirectory);
            foreach (string start in starts)
            {
                if (string.IsNullOrEmpty(start)) continue;
                var dir = new DirectoryInfo(start);
                while (dir != null)
                {
                    string candidate = System.IO.Path.Combine(dir.FullName, RelativeDirectory);
                    if (Directory.Exists(candidate)) return candidate;
                    dir = dir.Parent;
                }
            }

            throw new DirectoryNotFoundException("No se encontró el corpus de partidas (" + RelativeDirectory + ").");
        }

        /// <summary>Partidas del corpus, ordenadas por versión y letra.</summary>
        public static List<SaveCorpusFile> Load(string directory = null)
        {
            string dir = directory ?? FindDirectory();
            var files = new List<SaveCorpusFile>();
            foreach (string path in Directory.GetFiles(dir, "*" + Extension))
            {
                string name = System.IO.Path.GetFileNameWithoutExtension(path);
                files.Add(new SaveCorpusFile { Path = path, Name = name, Version = VersionOf(name), Text = Read(path) });
            }

            files.Sort((a, b) =>
            {
                int c = Core.GameVersion.Compare(a.Version, b.Version);
                return c != 0 ? c : string.CompareOrdinal(a.Name, b.Name);
            });
            return files;
        }

        /// <summary>Texto de una partida comprimida (GZip, UTF-8).</summary>
        public static string Read(string path)
        {
            using (FileStream file = File.OpenRead(path))
            using (var gzip = new GZipStream(file, CompressionMode.Decompress))
            using (var reader = new StreamReader(gzip, new UTF8Encoding(false)))
            {
                return reader.ReadToEnd();
            }
        }

        /// <summary>Versión escrita en el nombre: v0_0_64_b → 0.0.64; vacío si el nombre no la lleva.</summary>
        public static string VersionOf(string name)
        {
            if (string.IsNullOrEmpty(name) || name[0] != 'v') return string.Empty;
            string[] parts = name.Substring(1).Split('_');
            return parts.Length >= 3 ? parts[0] + "." + parts[1] + "." + parts[2] : string.Empty;
        }
    }
}
