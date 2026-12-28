using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Validación de fatigue.json (0.0.50): los cinco niveles de fatiga, uno por clase, con suelos que
    /// suben de descansada a extenuada (la mejor desde 0), márgenes que no llevan la vuelta por debajo
    /// del suelo del nivel mejor, efectos que no mejoran al empeorar (fuego que no sube, consumo, riesgo
    /// y caídas por agotamiento que no bajan) y precedencias que no bajan.
    /// </summary>
    internal static class FatigueValidator
    {
        public static void Validate(CatalogReader r, List<FatigueLevelDefinition> levels)
        {
            if (levels.Count == 0) return;
            var byLevel = new FatigueLevelDefinition[5];
            foreach (FatigueLevelDefinition l in levels)
            {
                int i = (int)l.Level;
                if (i < 0 || i >= byLevel.Length) continue;
                if (byLevel[i] != null) r.Error("fatigue.json [" + l.Id + "]: nivel repetido " + l.Level + ".");
                byLevel[i] = l;
            }

            for (int i = 0; i < byLevel.Length; i++)
            {
                if (byLevel[i] == null)
                {
                    r.Error("fatigue.json: falta el nivel " + (FatigueLevel)i + ".");
                    return;
                }
            }

            FatigueLevelDefinition best = byLevel[0];
            if (best.Floor > 1e-9) r.Error("fatigue.json [" + best.Id + "]: el mejor nivel empieza en 0 puntos.");
            if (best.Fire < 1 - 1e-9 || best.Ammo > 1 + 1e-9 || best.Risk > 1 + 1e-9 || best.Collapse > 1e-9) r.Error("fatigue.json [" + best.Id + "]: el mejor nivel no tiene efectos.");
            for (int i = 1; i < byLevel.Length; i++)
            {
                FatigueLevelDefinition better = byLevel[i - 1], worse = byLevel[i];
                string where = "fatigue.json [" + worse.Id + "]: ";
                if (worse.Floor <= better.Floor) r.Error(where + "el suelo tiene que quedar por encima del de " + better.Name + ".");
                if (worse.Margin <= 1e-9) r.Error(where + "los niveles peores necesitan margen de histéresis para dejarlos.");
                if (worse.Floor - worse.Margin <= better.Floor) r.Error(where + "el margen lleva la vuelta por debajo del suelo de " + better.Name + ".");
                if (worse.Fire > better.Fire + 1e-9) r.Error(where + "un nivel peor no conserva más fuego que " + better.Name + ".");
                if (worse.Ammo < better.Ammo - 1e-9) r.Error(where + "un nivel peor no gasta menos munición que " + better.Name + ".");
                if (worse.Risk < better.Risk - 1e-9) r.Error(where + "un nivel peor no tiene menos riesgo que " + better.Name + ".");
                if (worse.Collapse < better.Collapse - 1e-9) r.Error(where + "un nivel peor no tiene menos caídas por agotamiento que " + better.Name + ".");
                if (worse.Precedence < better.Precedence) r.Error(where + "un nivel peor no se da con menos precedencia que " + better.Name + ".");
            }

            if (byLevel[byLevel.Length - 1].Floor >= 100) r.Error("fatigue.json [" + byLevel[byLevel.Length - 1].Id + "]: el peor nivel tiene que empezar por debajo de 100 puntos.");
        }
    }
}
