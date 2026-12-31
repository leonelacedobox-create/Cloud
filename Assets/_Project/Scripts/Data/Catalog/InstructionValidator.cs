using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Catalog
{
    /// <summary>Coherencia de instruction.json (0.0.76): pasos con su orden, pestaña, términos y objetivos comprobables.</summary>
    internal static class InstructionValidator
    {
        public const int MaxName = 40;

        public const int MaxText = 420;

        public const int MaxPurpose = 300;

        public const int MaxLabel = 48;

        public const int MaxGoals = 4;

        public const int MaxTerms = 4;

        /// <summary>Cadencias que admite el hecho <see cref="InstructionFact.Cadence"/>.</summary>
        public static readonly string[] Cadences = { "X1", "X2", "X4" };

        public static void Validate(CatalogReader r, List<InstructionDefinition> list, IReadOnlyList<SettingDefinition> settings,
            IReadOnlyList<UnlockDefinition> unlocks, IReadOnlyList<GlossaryDefinition> glossary, ItemCatalog items,
            IReadOnlyList<SectorDefinition> sectors)
        {
            if (list.Count == 0) return;
            var tabs = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; settings != null && i < settings.Count; i++)
            {
                SettingDefinition s = settings[i];
                if (s.Kind == SettingKind.Key && s.Id.StartsWith(GlossaryValidator.TabKeyPrefix, StringComparison.Ordinal))
                {
                    tabs.Add(s.Id.Substring(GlossaryValidator.TabKeyPrefix.Length));
                }
            }

            var unlockIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; unlocks != null && i < unlocks.Count; i++) unlockIds.Add(unlocks[i].Id);
            var terms = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; glossary != null && i < glossary.Count; i++)
            {
                if (glossary[i].Kind == GlossaryKind.Term) terms.Add(glossary[i].Id);
            }

            var orders = new Dictionary<int, string>();
            foreach (InstructionDefinition d in list)
            {
                string at = "instruction.json: " + d.Id + ": ";
                if (orders.TryGetValue(d.Order, out string other)) r.Error(at + "el orden " + d.Order + " ya es de " + other + ".");
                else orders[d.Order] = d.Id;
                if (d.Name.Length > MaxName) r.Error(at + "el rótulo pasa de " + MaxName + " caracteres.");
                if (d.Description.Length == 0) r.Error(at + "falta la orden.");
                else if (d.Description.Length > MaxText) r.Error(at + "la orden pasa de " + MaxText + " caracteres.");
                if (d.Purpose.Length > MaxPurpose) r.Error(at + "el motivo pasa de " + MaxPurpose + " caracteres.");
                if (d.Tab.Length > 0 && !tabs.Contains(d.Tab)) r.Error(at + "pestaña desconocida '" + d.Tab + "'.");
                if (d.Terms.Length > MaxTerms) r.Error(at + "más de " + MaxTerms + " términos.");
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (string t in d.Terms)
                {
                    if (glossary != null && glossary.Count > 0 && !terms.Contains(t)) r.Error(at + "término del glosario desconocido '" + t + "'.");
                    else if (!seen.Add(t)) r.Error(at + "término repetido '" + t + "'.");
                }

                if (d.Goals.Length == 0) r.Error(at + "el paso no tiene objetivos comprobables.");
                else if (d.Goals.Length > MaxGoals) r.Error(at + "más de " + MaxGoals + " objetivos.");
                for (int g = 0; g < d.Goals.Length; g++)
                {
                    CheckGoal(r, at + "objetivo " + (g + 1) + ": ", d.Goals[g], tabs, unlockIds, items, sectors);
                }
            }
        }

        private static void CheckGoal(CatalogReader r, string at, InstructionGoal goal, HashSet<string> tabs, HashSet<string> unlocks,
            ItemCatalog items, IReadOnlyList<SectorDefinition> sectors)
        {
            if (goal.Label.Length == 0) r.Error(at + "falta el rótulo.");
            else if (goal.Label.Length > MaxLabel) r.Error(at + "el rótulo pasa de " + MaxLabel + " caracteres.");
            switch (goal.Kind)
            {
                case InstructionGoalKind.Gauge:
                    if (goal.Gauge.Length == 0) r.Error(at + "falta el indicador.");
                    else GaugeKeys.Check(r, at, goal.Gauge, items, sectors);
                    if (!(goal.Target > 0)) r.Error(at + "la cifra ha de ser positiva.");
                    if (goal.Unlock.Length > 0 || goal.Argument.Length > 0) r.Error(at + "un objetivo de indicador no lleva autorización ni argumento.");
                    break;
                case InstructionGoalKind.Unlock:
                    if (!unlocks.Contains(goal.Unlock)) r.Error(at + "autorización desconocida '" + goal.Unlock + "'.");
                    if (goal.Gauge.Length > 0 || goal.Argument.Length > 0) r.Error(at + "un objetivo de autorización no lleva indicador ni argumento.");
                    break;
                default:
                    if (goal.Gauge.Length > 0 || goal.Unlock.Length > 0) r.Error(at + "un objetivo de consola no lleva indicador ni autorización.");
                    if (goal.Fact == InstructionFact.Tab)
                    {
                        if (goal.Argument.Length == 0) r.Error(at + "el hecho Tab pide la pestaña.");
                        foreach (string a in Alternatives(goal.Argument))
                        {
                            if (!tabs.Contains(a)) r.Error(at + "pestaña desconocida '" + a + "'.");
                        }
                    }
                    else if (goal.Fact == InstructionFact.Cadence)
                    {
                        foreach (string a in Alternatives(goal.Argument))
                        {
                            if (Array.IndexOf(Cadences, a) < 0) r.Error(at + "cadencia desconocida '" + a + "'.");
                        }
                    }
                    else if (goal.Argument.Length > 0)
                    {
                        r.Error(at + "el hecho " + goal.Fact + " no lleva argumento.");
                    }

                    break;
            }
        }

        /// <summary>Alternativas de un argumento ("X2|X4"); vacío, ninguna (vale cualquiera).</summary>
        public static string[] Alternatives(string argument)
        {
            if (string.IsNullOrEmpty(argument)) return Array.Empty<string>();
            string[] parts = argument.Split('|');
            for (int i = 0; i < parts.Length; i++) parts[i] = parts[i].Trim();
            return parts;
        }
    }
}
