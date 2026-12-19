using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Retaguardia.Core.Diagnostics;

namespace Retaguardia.Data.Catalog
{
    /// <summary>Origen de los documentos JSON del catálogo (disco, Resources de Unity, memoria).</summary>
    public interface ICatalogSource
    {
        string Description { get; }

        bool TryRead(string documentName, out string json);
    }

    /// <summary>Lee "&lt;directorio&gt;/&lt;documento&gt;.json" en UTF-8.</summary>
    public sealed class DirectoryCatalogSource : ICatalogSource
    {
        public DirectoryCatalogSource(string directory)
        {
            Directory = Guard.NotNullOrWhiteSpace(directory, nameof(directory));
        }

        public string Directory { get; }

        public string Description => Directory;

        public bool TryRead(string documentName, out string json)
        {
            string path = Path.Combine(Directory, documentName + ".json");
            if (!File.Exists(path))
            {
                json = null;
                return false;
            }

            json = File.ReadAllText(path, Encoding.UTF8);
            return true;
        }
    }

    /// <summary>Documentos en memoria; para pruebas y para catálogos modificados en caliente.</summary>
    public sealed class InMemoryCatalogSource : ICatalogSource
    {
        private readonly Dictionary<string, string> _documents = new Dictionary<string, string>(StringComparer.Ordinal);

        public InMemoryCatalogSource()
        {
        }

        /// <summary>Copia todos los documentos conocidos de otro origen.</summary>
        public InMemoryCatalogSource(ICatalogSource copyFrom)
        {
            Guard.NotNull(copyFrom, nameof(copyFrom));
            foreach (string name in CatalogDocuments.All)
            {
                string json;
                if (copyFrom.TryRead(name, out json)) _documents[name] = json;
            }
        }

        public string Description => "MEMORIA";

        public InMemoryCatalogSource Set(string documentName, string json)
        {
            _documents[documentName] = json;
            return this;
        }

        public string Get(string documentName)
        {
            string json;
            return _documents.TryGetValue(documentName, out json) ? json : null;
        }

        public bool TryRead(string documentName, out string json) => _documents.TryGetValue(documentName, out json);
    }

    /// <summary>Localiza el directorio de catálogo del proyecto subiendo desde un directorio de partida.</summary>
    public static class CatalogLocator
    {
        public const string RelativeDirectory = "Assets/_Project/Resources/Retaguardia/Catalog";

        /// <summary>Ruta de Resources (sin extensión) usada por Unity: Resources.Load&lt;TextAsset&gt;(ResourcesPrefix + documento).</summary>
        public const string ResourcesPrefix = "Retaguardia/Catalog/";

        public static string FindDirectory(params string[] startDirectories)
        {
            var starts = new List<string>();
            if (startDirectories != null) starts.AddRange(startDirectories);
            starts.Add(System.IO.Directory.GetCurrentDirectory());
            starts.Add(AppContext.BaseDirectory);
            foreach (string start in starts)
            {
                if (string.IsNullOrEmpty(start)) continue;
                DirectoryInfo dir = new DirectoryInfo(start);
                while (dir != null)
                {
                    string candidate = Path.Combine(dir.FullName, RelativeDirectory);
                    if (System.IO.Directory.Exists(candidate)) return candidate;
                    dir = dir.Parent;
                }
            }

            throw new DirectoryNotFoundException("No se encontró el catálogo (" + RelativeDirectory + ") desde: " + string.Join(", ", starts));
        }
    }
}
