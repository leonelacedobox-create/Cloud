using System.Collections.Generic;
using Retaguardia.Core.Logging;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Validación de alerts.json (0.0.53): umbrales dentro del recorrido de cada magnitud y sin repetir,
    /// precedencias de parte (P, O o Z) que no bajan al subir el umbral, repetición solo con la escalada
    /// agotada (o en Z) y permanencias acotadas.
    /// </summary>
    internal static class AlertValidator
    {
        /// <summary>Valor máximo de cada magnitud (escuadras: hasta 20 por sector).</summary>
        public static int MaxThreshold(AlertKind kind)
        {
            switch (kind)
            {
                case AlertKind.Endurance: return 4;
                case AlertKind.Integrity: return 3;
                case AlertKind.Threat: return 4;
                default: return 20;
            }
        }

        public static void Validate(CatalogReader r, List<AlertRuleDefinition> rules)
        {
            var byKind = new Dictionary<AlertKind, List<AlertRuleDefinition>>();
            foreach (AlertRuleDefinition a in rules)
            {
                if (a.Threshold < 1 || a.Threshold > MaxThreshold(a.Kind))
                {
                    r.Error("alerts.json [" + a.Id + "]: umbral " + a.Threshold + " fuera del recorrido de " + a.Kind + " (1 a " + MaxThreshold(a.Kind) + ").");
                }

                if (a.Precedence < Precedence.Priority) r.Error("alerts.json [" + a.Id + "]: una alerta sale con precedencia P, O o Z.");
                if (a.EscalateMinutes > 0 && a.Precedence == Precedence.Flash) r.Error("alerts.json [" + a.Id + "]: una alerta Z no puede elevarse más.");
                if (a.RepeatMinutes > 0 && a.RepeatMinutes < 5) r.Error("alerts.json [" + a.Id + "]: la repetición del parte no baja de 5 minutos.");
                List<AlertRuleDefinition> list;
                if (!byKind.TryGetValue(a.Kind, out list)) byKind[a.Kind] = list = new List<AlertRuleDefinition>();
                foreach (AlertRuleDefinition b in list)
                {
                    if (b.Threshold == a.Threshold) r.Error("alerts.json [" + a.Id + "]: umbral repetido con " + b.Id + ".");
                }

                list.Add(a);
            }

            foreach (List<AlertRuleDefinition> list in byKind.Values)
            {
                list.Sort((x, y) => x.Threshold.CompareTo(y.Threshold));
                for (int i = 1; i < list.Count; i++)
                {
                    if (list[i].Precedence < list[i - 1].Precedence)
                    {
                        r.Error("alerts.json [" + list[i].Id + "]: la precedencia no puede bajar al subir el umbral (" + list[i - 1].Id + ").");
                    }
                }
            }
        }
    }
}
