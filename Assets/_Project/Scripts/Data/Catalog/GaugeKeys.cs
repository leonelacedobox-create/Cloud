using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Claves de indicador que puede citar el catálogo (tendencias en 0.0.74, glosario en 0.0.75). Las familias llevan un
    /// argumento que el catálogo comprueba; las claves fijas (módulo.magnitud) las registran los módulos y se verifican al
    /// componer la partida.
    /// </summary>
    public static class GaugeKeys
    {
        public const string Counter = "counter:";
        public const string Stock = "stock:";

        /// <summary>Integridad de un sector del perímetro, de 0 a 1 (0.0.75).</summary>
        public const string Integrity = "integrity:";

        /// <summary>Tiempo restante de combate de un sector, en horas (0.0.75).</summary>
        public const string Endurance = "endurance:";

        /// <summary>Cartuchos disparados de un calibre en la campaña (0.0.92): acumulado.</summary>
        public const string Fired = "fired:";

        public static readonly string[] Families = { Counter, Stock, Integrity, Endurance, Fired };

        public static void Check(CatalogReader r, string at, string gauge, ItemCatalog items, IReadOnlyList<SectorDefinition> sectors,
            IReadOnlyList<CaliberDefinition> calibers = null)
        {
            string g = gauge ?? string.Empty;
            if (g.Length == 0)
            {
                r.Error(at + "falta el indicador.");
                return;
            }

            int colon = g.IndexOf(':');
            if (colon >= 0)
            {
                string prefix = g.Substring(0, colon + 1), argument = g.Substring(colon + 1);
                if (Array.IndexOf(Families, prefix) < 0)
                {
                    r.Error(at + "familia de indicadores desconocida '" + prefix + "'.");
                    return;
                }

                if (argument.Length == 0) r.Error(at + "el indicador '" + g + "' no lleva argumento.");
                else if (prefix == Stock && (items == null || !items.Contains(argument))) r.Error(at + "artículo desconocido '" + argument + "'.");
                else if ((prefix == Integrity || prefix == Endurance) && !HasSector(sectors, argument)) r.Error(at + "sector desconocido '" + argument + "'.");
                else if (prefix == Fired && calibers != null && !HasCaliber(calibers, argument)) r.Error(at + "calibre desconocido '" + argument + "'.");
                return;
            }

            if (!FixedKey(g)) r.Error(at + "clave de indicador mal formada '" + g + "' (módulo.magnitud en minúsculas).");
        }

        private static bool HasSector(IReadOnlyList<SectorDefinition> sectors, string id)
        {
            for (int i = 0; sectors != null && i < sectors.Count; i++)
                if (sectors[i].Id == id) return true;
            return false;
        }

        private static bool HasCaliber(IReadOnlyList<CaliberDefinition> calibers, string id)
        {
            for (int i = 0; i < calibers.Count; i++)
                if (calibers[i].Id == id) return true;
            return false;
        }

        /// <summary>Clave fija: dos o más tramos en minúsculas, cifras o '_' separados por puntos.</summary>
        public static bool FixedKey(string key)
        {
            int parts = 1;
            bool empty = true;
            for (int i = 0; i < key.Length; i++)
            {
                char c = key[i];
                if (c == '.')
                {
                    if (empty) return false;
                    parts++;
                    empty = true;
                    continue;
                }

                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_')) return false;
                empty = false;
            }

            return !empty && parts >= 2;
        }
    }
}
