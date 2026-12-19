using Retaguardia.Data.Catalog;
using UnityEngine;

namespace Retaguardia.Bootstrap
{
    /// <summary>
    /// Lee los documentos JSON del catálogo como TextAsset desde Resources
    /// (Assets/_Project/Resources/Retaguardia/Catalog). Funciona en Editor y en compilaciones.
    /// </summary>
    public sealed class ResourcesCatalogSource : ICatalogSource
    {
        public string Description => "Resources/" + CatalogLocator.ResourcesPrefix;

        public bool TryRead(string documentName, out string json)
        {
            TextAsset asset = Resources.Load<TextAsset>(CatalogLocator.ResourcesPrefix + documentName);
            if (asset == null)
            {
                json = null;
                return false;
            }

            json = asset.text;
            Resources.UnloadAsset(asset);
            return true;
        }
    }
}
