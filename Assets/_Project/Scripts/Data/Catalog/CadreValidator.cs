using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>Validación cruzada de cadre.json (0.0.63).</summary>
    internal static class CadreValidator
    {
        public const int MaxCapacity = 24;

        public static void Validate(CatalogReader r, List<CadreDefinition> list)
        {
            bool front = false, rear = false;
            for (int i = 0; i < list.Count; i++)
            {
                CadreDefinition d = list[i];
                string at = "cadre.json [" + d.Id + "]: ";
                if (d.Kind == CadreKind.Front)
                {
                    if (front) r.Error(at + "cuadro del frente repetido.");
                    front = true;
                }
                else
                {
                    if (rear) r.Error(at + "cuadro de retaguardia repetido.");
                    rear = true;
                    if (d.PerTrade < 1 || d.PerTrade > d.Capacity) r.Error(at + "las plazas por oficio van de 1 a las del cuadro.");
                }

                if (d.Capacity < 1 || d.Capacity > MaxCapacity) r.Error(at + "las plazas van de 1 a " + MaxCapacity + ".");
                if (d.Retain <= 0 || d.Retain > 1) r.Error(at + "la experiencia que se conserva va de más de 0 a 1.");
                if (d.Cap < d.Minimum) r.Error(at + "el tope no puede quedar por debajo del mínimo.");
                if (d.Minimum < 0 || d.Bonus < 0) r.Error(at + "el mínimo y la instrucción no pueden ser negativos.");
            }
        }
    }
}
