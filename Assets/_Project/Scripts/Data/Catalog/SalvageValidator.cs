using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Validación de salvage.json (0.0.38): exactamente una clase de restos por origen; contenidos con
    /// mínimo no mayor que el máximo y sin artículos repetidos; carga recuperable solo en la carga
    /// dispersa de emboscada; restos con algo que recuperar.
    /// </summary>
    internal static class SalvageValidator
    {
        public static void Validate(CatalogReader r, List<SalvageKindDefinition> kinds)
        {
            var seen = new Dictionary<SalvageSource, string>();
            foreach (SalvageKindDefinition k in kinds)
            {
                string where = "salvage.json [" + k.Id + "]: ";
                string other;
                if (seen.TryGetValue(k.Source, out other)) r.Error(where + "el origen " + k.Source + " ya lo define '" + other + "'.");
                else seen[k.Source] = k.Id;
                var items = new HashSet<int>();
                foreach (SalvageLineDefinition line in k.Contents)
                {
                    if (line.Max < line.Min) r.Error(where + "contenido con máximo menor que el mínimo.");
                    if (!items.Add(line.Item.Index)) r.Error(where + "artículo repetido en el contenido.");
                }

                if (k.Source != SalvageSource.Ambush && k.CargoFraction > 0) r.Error(where + "solo la carga dispersa de emboscada recupera carga perdida.");
                if (k.Source == SalvageSource.Ambush && k.CargoFraction <= 0) r.Error(where + "la carga dispersa exige una fracción recuperable de la carga perdida.");
                if (k.Source != SalvageSource.Ambush && k.Contents.Count == 0) r.Error(where + "unos restos sin contenido no tienen nada que recuperar.");
            }

            foreach (SalvageSource source in (SalvageSource[])Enum.GetValues(typeof(SalvageSource)))
            {
                if (kinds.Count > 0 && !seen.ContainsKey(source)) r.Error("salvage.json: falta la clase de restos del origen " + source + ".");
            }
        }
    }
}
