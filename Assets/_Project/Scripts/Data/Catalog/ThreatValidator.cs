using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Validación de infected.json y threat.json (0.0.44): una clase de cada tipo, con multiplicadores
    /// en margen; fases que empiezan el día 0, con días crecientes y contactos que no bajan, composición
    /// con clases conocidas y pesos positivos, picos con multiplicador de al menos 1 y hordas con tamaño
    /// y oleadas. Las hordas, una vez aparecidas, no desaparecen en fases posteriores.
    /// </summary>
    internal static class ThreatValidator
    {
        public static void Validate(CatalogReader r, List<InfectedDefinition> infected, List<ThreatStageDefinition> stages)
        {
            var kinds = new HashSet<InfectedKind>();
            foreach (InfectedDefinition i in infected)
            {
                if (!kinds.Add(i.Kind)) r.Error("infected.json [" + i.Id + "]: clase " + i.Kind + " repetida.");
            }

            if (!kinds.Contains(InfectedKind.Walker)) r.Error("infected.json: falta la clase Walker (caminantes), la composición de referencia.");
            if (stages.Count == 0)
            {
                r.Error("threat.json: no hay fases de la amenaza.");
                return;
            }

            bool hordes = false;
            for (int k = 0; k < stages.Count; k++)
            {
                ThreatStageDefinition s = stages[k];
                string where = "threat.json [" + s.Id + "]: ";
                if (k == 0 && s.FromDay != 0) r.Error(where + "la primera fase rige desde el día 0.");
                if (k > 0 && s.FromDay <= stages[k - 1].FromDay) r.Error(where + "rige desde el mismo día o antes que " + stages[k - 1].Id + ".");
                if (k > 0 && s.Contacts < stages[k - 1].Contacts) r.Error(where + "tiene menos contactos que una fase anterior.");
                if (s.Mix.Count == 0 || s.MixTotal <= 0) r.Error(where + "composición vacía.");
                var seen = new HashSet<InfectedDefinition>();
                foreach (ThreatMixEntry m in s.Mix)
                {
                    if (!seen.Add(m.Infected)) r.Error(where + "clase " + m.Infected.Id + " repetida en la composición.");
                }

                if (s.PeakEvery > 0 && s.PeakFactor < 1) r.Error(where + "un pico de actividad no puede reducir los contactos.");
                if (s.HordeEvery > 0 && (s.HordeSize <= 0 || s.HordeWaves < 1)) r.Error(where + "una horda necesita tamaño y oleadas.");
                if (hordes && s.HordeEvery == 0) r.Error(where + "las hordas no desaparecen en una fase posterior.");
                hordes |= s.HordeEvery > 0;
            }
        }
    }
}
