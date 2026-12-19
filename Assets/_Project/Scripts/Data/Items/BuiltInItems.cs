using System.Collections.Generic;

namespace Retaguardia.Data.Items
{
    /// <summary>
    /// Recursos estratégicos de la retaguardia (0.0.2). Claves estables usadas por el
    /// código; las definiciones completas se cargan del catálogo de datos.
    /// </summary>
    public static class ItemKeys
    {
        public const string Scrap = "res.scrap";
        public const string Chemicals = "res.chemicals";
        public const string Brass = "res.brass";
        public const string Powder = "res.powder";
        public const string Fuel = "res.fuel";
        public const string SpareParts = "res.parts";
        public const string Dossiers = "res.dossiers";
    }

    /// <summary>Definiciones mínimas en código (respaldo y pruebas aisladas).</summary>
    public static class BuiltInItems
    {
        public static IReadOnlyList<ItemDefinition> Resources()
        {
            return new[]
            {
                new ItemDefinition(ItemKeys.Scrap, "CHATARRA", "CHT", "kg", ItemCategory.Raw, StorageClass.Bulk, 1, 500, 40, false, true, 10,
                    "Metal recuperado de vehículos y estructuras. Base de latón, puntas y repuestos."),
                new ItemDefinition(ItemKeys.Chemicals, "QUÍMICOS", "QUI", "L", ItemCategory.Raw, StorageClass.Liquid, 1.1, 300, 20, false, true, 20,
                    "Reactivos industriales y agrícolas. Base de pólvora, explosivos y combustible."),
                new ItemDefinition(ItemKeys.Brass, "LATÓN", "LAT", "kg", ItemCategory.Refined, StorageClass.Bulk, 1, 200, 10, false, true, 30,
                    "Aleación para vainas de cartucho."),
                new ItemDefinition(ItemKeys.Powder, "PÓLVORA", "POL", "kg", ItemCategory.Refined, StorageClass.Munitions, 1, 150, 5, false, true, 40,
                    "Propulsor sin humo. Material sensible: almacenamiento en polvorín."),
                new ItemDefinition(ItemKeys.Fuel, "COMBUSTIBLE", "CMB", "L", ItemCategory.Fuel, StorageClass.Liquid, 0.85, 400, 60, false, true, 50,
                    "Diésel para generadores y flota."),
                new ItemDefinition(ItemKeys.SpareParts, "REPUESTOS", "REP", "u", ItemCategory.Parts, StorageClass.Crate, 4, 100, 10, false, true, 60,
                    "Componentes mecánicos para mantenimiento de maquinaria y vehículos."),
                new ItemDefinition(ItemKeys.Dossiers, "EXPEDIENTES DE DOCTRINA", "EXP", "u", ItemCategory.Strategic, StorageClass.Archive, 0, 1e300, 0, true, true, 90,
                    "Experiencia operativa consolidada. Se conserva en cada repliegue."),
            };
        }
    }
}
