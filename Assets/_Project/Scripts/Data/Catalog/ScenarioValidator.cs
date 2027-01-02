using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Coherencia de scenarios.json (0.0.95): reglas con estadística reconocida y única; escenarios con código y grado
    /// únicos, un solo escenario de referencia (el de menor grado, sin ajustes y con todas sus existencias), ajustes solo
    /// sobre reglas admitidas y en el sentido que endurece, y un grado mayor nunca más benigno que el anterior en ninguna
    /// regla ni en las existencias. Todo escenario más duro lleva la compensación del Alto Mando.
    /// </summary>
    internal static class ScenarioValidator
    {
        public const int MaxName = 40;

        public const int MaxDescription = 260;

        public const int MaxLegend = 140;

        public const int MaxOrderText = 420;

        public const int MaxUnit = 12;

        public const int MaxGrade = 9;

        /// <summary>Fracción mínima de las existencias iniciales: ningún escenario abre la campaña con menos del 30 %.</summary>
        public const double MinStock = 0.3;

        /// <summary>Ajuste porcentual máximo de una regla (±90 %).</summary>
        public const double MaxPercent = 0.9;

        /// <summary>Compensación máxima del Alto Mando (+100 %).</summary>
        public const double MaxReward = 1.0;

        /// <summary>Ajuste aditivo máximo (tres unidades: tres jornadas de adelanto).</summary>
        public const double MaxAdd = 3;

        private const double Epsilon = 1e-9;

        public static void Validate(CatalogReader r, List<ScenarioDefinition> list)
        {
            if (list.Count == 0) return;
            var rules = new Dictionary<string, ScenarioDefinition>(StringComparer.Ordinal);
            var scenarios = new List<ScenarioDefinition>();
            var codes = new HashSet<string>(StringComparer.Ordinal);
            var grades = new HashSet<int>();
            int defaults = 0;
            foreach (ScenarioDefinition d in list)
            {
                string at = "scenarios.json [" + d.Id + "]: ";
                if (d.Name.Length == 0 || d.Name.Length > MaxName) r.Error(at + "nombre vacío o de más de " + MaxName + " caracteres.");
                if (d.Description.Length == 0 || d.Description.Length > MaxDescription) r.Error(at + "descripción vacía o de más de " + MaxDescription + " caracteres.");
                if (d.Kind == ScenarioKind.Rule)
                {
                    if (!StatKeys.IsKnown(d.Stat)) r.Error(at + "estadística no reconocida '" + d.Stat + "'.");
                    else if (rules.ContainsKey(d.Stat)) r.Error(at + "la estadística '" + d.Stat + "' ya tiene regla.");
                    else rules.Add(d.Stat, d);
                    if (d.Unit.Length > MaxUnit) r.Error(at + "unidad de más de " + MaxUnit + " caracteres.");
                    continue;
                }

                scenarios.Add(d);
                if (d.Abbreviation.Length < 2 || d.Abbreviation.Length > 4 || !Letters(d.Abbreviation)) r.Error(at + "el código debe tener de dos a cuatro letras mayúsculas.");
                else if (!codes.Add(d.Abbreviation)) r.Error(at + "código repetido '" + d.Abbreviation + "'.");
                if (d.Grade < 1 || d.Grade > MaxGrade) r.Error(at + "grado fuera de 1-" + MaxGrade + ".");
                else if (!grades.Add(d.Grade)) r.Error(at + "grado " + d.Grade + " repetido.");
                if (d.Default) defaults++;
                if (double.IsNaN(d.Stock) || d.Stock < MinStock - Epsilon || d.Stock > 1 + Epsilon)
                {
                    r.Error(at + "existencias iniciales fuera de " + Pct(MinStock) + "-100 %.");
                }

                if (d.Legend.Length == 0 || d.Legend.Length > MaxLegend) r.Error(at + "leyenda vacía o de más de " + MaxLegend + " caracteres.");
                if (d.Situation.Length == 0 || d.Situation.Length > MaxOrderText) r.Error(at + "situación vacía o de más de " + MaxOrderText + " caracteres.");
                if (d.Mission.Length == 0 || d.Mission.Length > MaxOrderText) r.Error(at + "misión vacía o de más de " + MaxOrderText + " caracteres.");
            }

            if (scenarios.Count == 0)
            {
                r.Error("scenarios.json: sin escenarios de campaña.");
                return;
            }

            if (defaults != 1) r.Error("scenarios.json: debe haber un solo escenario de referencia (hay " + defaults + ").");
            scenarios.Sort((a, b) => a.Grade != b.Grade ? a.Grade.CompareTo(b.Grade) : string.CompareOrdinal(a.Id, b.Id));
            for (int i = 1; i < scenarios.Count; i++)
            {
                if (scenarios[i].Order <= scenarios[i - 1].Order)
                {
                    r.Error("scenarios.json [" + scenarios[i].Id + "]: el orden de la lista debe crecer con el grado.");
                }
            }

            foreach (ScenarioDefinition d in scenarios)
            {
                string at = "scenarios.json [" + d.Id + "]: ";
                if (d.Default)
                {
                    if (d.Grade != scenarios[0].Grade) r.Error(at + "el escenario de referencia debe ser el de menor grado.");
                    if (d.Effects.Count > 0) r.Error(at + "el escenario de referencia no lleva ajustes.");
                    if (Math.Abs(d.Stock - 1) > Epsilon) r.Error(at + "el escenario de referencia abre con todas las existencias.");
                }

                var seen = new HashSet<string>(StringComparer.Ordinal);
                bool reward = false;
                for (int k = 0; k < d.Effects.Count; k++)
                {
                    StatModifier e = d.Effects[k];
                    ScenarioDefinition rule;
                    if (!rules.TryGetValue(e.Stat, out rule))
                    {
                        r.Error(at + "ajuste sobre '" + e.Stat + "' sin regla admitida.");
                        continue;
                    }

                    if (!seen.Add(e.Stat)) r.Error(at + "ajuste repetido sobre '" + e.Stat + "'.");
                    if (e.Kind == ModifierKind.Multiply) r.Error(at + "'" + e.Stat + "': solo se admiten ajustes porcentuales o aditivos.");
                    if (e.Kind == ModifierKind.Add)
                    {
                        if (rule.Unit.Length == 0) r.Error(at + "'" + e.Stat + "': ajuste aditivo sobre una regla sin unidad.");
                        if (e.Value < 1 - Epsilon || e.Value > MaxAdd + Epsilon || Math.Abs(e.Value - Math.Round(e.Value)) > Epsilon)
                        {
                            r.Error(at + "'" + e.Stat + "': ajuste aditivo entero fuera de 1-" + MaxAdd + ".");
                        }

                        if (rule.Harder != ScenarioHarder.Up) r.Error(at + "'" + e.Stat + "': un ajuste aditivo solo endurece hacia arriba.");
                        continue;
                    }

                    if (e.Kind == ModifierKind.Percent && rule.Unit.Length > 0) r.Error(at + "'" + e.Stat + "': la regla se mide en " + rule.Unit + ", no en porcentaje.");
                    switch (rule.Harder)
                    {
                        case ScenarioHarder.Up:
                            if (e.Value <= 0 || e.Value > MaxPercent + Epsilon) r.Error(at + "'" + e.Stat + "': debe endurecer hacia arriba, hasta +" + Pct(MaxPercent) + ".");
                            break;
                        case ScenarioHarder.Down:
                            if (e.Value >= 0 || e.Value < -MaxPercent - Epsilon) r.Error(at + "'" + e.Stat + "': debe endurecer hacia abajo, hasta −" + Pct(MaxPercent) + ".");
                            break;
                        default:
                            reward = true;
                            if (e.Value <= 0 || e.Value > MaxReward + Epsilon) r.Error(at + "'" + e.Stat + "': la compensación debe ser positiva, hasta +" + Pct(MaxReward) + ".");
                            break;
                    }
                }

                if (!d.Default && !reward) r.Error(at + "un escenario más duro que el de referencia lleva la compensación del Alto Mando.");
            }

            for (int i = 1; i < scenarios.Count; i++)
            {
                ScenarioDefinition lower = scenarios[i - 1], higher = scenarios[i];
                string at = "scenarios.json [" + higher.Id + "]: ";
                if (higher.Stock > lower.Stock + Epsilon) r.Error(at + "abre con más existencias que '" + lower.Id + "', de menor grado.");
                bool harder = higher.Stock < lower.Stock - Epsilon;
                foreach (ScenarioDefinition rule in rules.Values)
                {
                    double a = Math.Abs(ScenarioCatalog.EffectOn(lower, rule.Stat)), b = Math.Abs(ScenarioCatalog.EffectOn(higher, rule.Stat));
                    if (b < a - Epsilon)
                    {
                        r.Error(at + (rule.Harder == ScenarioHarder.Reward ? "compensa menos" : "es más benigno") + " que '" + lower.Id + "' en " + rule.Name + ".");
                    }

                    if (rule.Harder != ScenarioHarder.Reward && b > a + Epsilon) harder = true;
                }

                if (!harder) r.Error(at + "no endurece nada respecto de '" + lower.Id + "'.");
            }
        }

        private static bool Letters(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] < 'A' || s[i] > 'Z') return false;
            }

            return true;
        }

        private static string Pct(double v) => Math.Round(v * 100).ToString("0", CultureInfo.InvariantCulture) + " %";
    }
}
