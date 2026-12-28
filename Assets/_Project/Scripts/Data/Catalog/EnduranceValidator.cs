using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Validación de endurance.json (0.0.48): los cinco niveles del tiempo restante de combate, uno por
    /// clase, con suelos que bajan de sostenido a agotándose (el peor desde 0), márgenes de vuelta que no
    /// alcanzan el suelo del nivel mejor y precedencias que no bajan al empeorar.
    /// </summary>
    internal static class EnduranceValidator
    {
        public static void Validate(CatalogReader r, List<EnduranceLevelDefinition> levels)
        {
            if (levels.Count == 0) return;
            var byLevel = new EnduranceLevelDefinition[5];
            foreach (EnduranceLevelDefinition l in levels)
            {
                int i = (int)l.Level;
                if (i < 0 || i >= byLevel.Length) continue;
                if (byLevel[i] != null) r.Error("endurance.json [" + l.Id + "]: nivel repetido " + l.Level + ".");
                byLevel[i] = l;
            }

            for (int i = 0; i < byLevel.Length; i++)
            {
                if (byLevel[i] == null)
                {
                    r.Error("endurance.json: falta el nivel " + (EnduranceLevel)i + ".");
                    return;
                }
            }

            EnduranceLevelDefinition worst = byLevel[byLevel.Length - 1];
            if (worst.FloorHours > 1e-9) r.Error("endurance.json [" + worst.Id + "]: el peor nivel empieza en 0 horas.");
            for (int i = 0; i < byLevel.Length - 1; i++)
            {
                EnduranceLevelDefinition better = byLevel[i], worse = byLevel[i + 1];
                string where = "endurance.json [" + worse.Id + "]: ";
                if (worse.FloorHours >= better.FloorHours) r.Error(where + "el suelo tiene que quedar por debajo del de " + better.Name + ".");
                if (worse.FloorHours + worse.MarginHours >= better.FloorHours) r.Error(where + "el margen lleva la vuelta al nivel por encima del suelo de " + better.Name + ".");
                if (worse.Precedence < better.Precedence) r.Error(where + "un nivel peor no se da con menos precedencia que " + better.Name + ".");
                if (better.MarginHours <= 1e-9 && i < byLevel.Length - 1) r.Error("endurance.json [" + better.Id + "]: los niveles mejores necesitan margen de histéresis para volver a ellos.");
            }
        }
    }
}
