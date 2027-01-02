using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de entrada de scenarios.json (0.0.95).</summary>
    public enum ScenarioKind
    {
        /// <summary>Regla admitida: una magnitud que un escenario puede endurecer, con su nombre y su sentido.</summary>
        Rule = 0,

        /// <summary>Escenario de campaña: grado de dificultad, existencias iniciales, ajustes y orden de operaciones.</summary>
        Scenario = 1,
    }

    /// <summary>Sentido en que una regla endurece la campaña.</summary>
    public enum ScenarioHarder
    {
        /// <summary>Más es más duro (presión enemiga, consumo, riesgo, desgaste).</summary>
        Up = 0,

        /// <summary>Menos es más duro (relevos, apoyo del Alto Mando, rendimiento del salvamento).</summary>
        Down = 1,

        /// <summary>Compensación del Alto Mando: crece con el grado y nunca es negativa (valoración de los méritos).</summary>
        Reward = 2,
    }

    /// <summary>Párrafo de la orden de operaciones en que se cita una regla.</summary>
    public enum ScenarioParagraph
    {
        /// <summary>3. EJECUCIÓN: amenaza, apoyo de la reserva y combate.</summary>
        Execution = 0,

        /// <summary>4. APOYO LOGÍSTICO: existencias, relevos, consumo, rutas, flota y líneas.</summary>
        Logistics = 1,

        /// <summary>5. MANDO Y TRANSMISIONES: valoración del Alto Mando.</summary>
        Command = 2,
    }

    /// <summary>
    /// Entrada de scenarios.json (0.0.95). Las reglas nombran las magnitudes que un escenario puede endurecer; los
    /// escenarios (ESTÁNDAR, DESGASTE SEVERO, CRISIS TOTAL) fijan para toda la campaña sus ajustes sobre esas magnitudes,
    /// la fracción de las existencias iniciales de la Base Central y el texto de su orden de operaciones.
    /// </summary>
    public sealed class ScenarioDefinition : IDefinition
    {
        public string Id { get; set; } = string.Empty;

        public ScenarioKind Kind { get; set; }

        public string Name { get; set; } = string.Empty;

        public int Order { get; set; }

        public string Description { get; set; } = string.Empty;

        // ── Regla ──

        /// <summary>Estadística del registro de modificadores que la regla nombra.</summary>
        public string Stat { get; set; } = string.Empty;

        public ScenarioHarder Harder { get; set; }

        public ScenarioParagraph Paragraph { get; set; }

        /// <summary>Unidad de un ajuste aditivo ("JORNADA"); vacía en los porcentuales.</summary>
        public string Unit { get; set; } = string.Empty;

        // ── Escenario ──

        /// <summary>Código del escenario ("EST", "DSV", "CRT").</summary>
        public string Abbreviation { get; set; } = string.Empty;

        /// <summary>Grado de dificultad (1 el de referencia); crece con el orden.</summary>
        public int Grade { get; set; }

        /// <summary>Escenario de referencia: el que se aplica si no se elige otro (sin ajustes).</summary>
        public bool Default { get; set; }

        /// <summary>Fracción de las existencias iniciales de la Base Central con que se abre la campaña (1 en el de referencia).</summary>
        public double Stock { get; set; } = 1;

        /// <summary>Ajustes para toda la campaña, sobre estadísticas con regla admitida.</summary>
        public IReadOnlyList<StatModifier> Effects { get; set; } = Array.Empty<StatModifier>();

        /// <summary>Resumen de una línea para la lista de escenarios.</summary>
        public string Legend { get; set; } = string.Empty;

        /// <summary>Párrafo 1 de la orden de operaciones: SITUACIÓN.</summary>
        public string Situation { get; set; } = string.Empty;

        /// <summary>Párrafo 2 de la orden de operaciones: MISIÓN.</summary>
        public string Mission { get; set; } = string.Empty;
    }

    /// <summary>Lectura de scenarios.json: reglas admitidas, escenarios por grado y el de referencia.</summary>
    public sealed class ScenarioCatalog
    {
        public static readonly ScenarioCatalog Empty = new ScenarioCatalog(Array.Empty<ScenarioDefinition>());

        private readonly Dictionary<string, ScenarioDefinition> _byId = new Dictionary<string, ScenarioDefinition>(StringComparer.Ordinal);
        private readonly Dictionary<string, ScenarioDefinition> _rules = new Dictionary<string, ScenarioDefinition>(StringComparer.Ordinal);

        public ScenarioCatalog(IEnumerable<ScenarioDefinition> definitions)
        {
            var rules = new List<ScenarioDefinition>();
            var scenarios = new List<ScenarioDefinition>();
            foreach (ScenarioDefinition d in definitions)
            {
                if (d.Kind == ScenarioKind.Rule)
                {
                    rules.Add(d);
                    if (!_rules.ContainsKey(d.Stat)) _rules.Add(d.Stat, d);
                }
                else
                {
                    scenarios.Add(d);
                    if (!_byId.ContainsKey(d.Id)) _byId.Add(d.Id, d);
                    if (d.Default && Default == null) Default = d;
                }
            }

            rules.Sort((a, b) => a.Paragraph != b.Paragraph ? a.Paragraph.CompareTo(b.Paragraph) : a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            scenarios.Sort((a, b) => a.Grade != b.Grade ? a.Grade.CompareTo(b.Grade) : a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            Rules = rules;
            Scenarios = scenarios;
            if (Default == null && scenarios.Count > 0) Default = scenarios[0];
        }

        /// <summary>Reglas admitidas, por párrafo de la orden y orden.</summary>
        public IReadOnlyList<ScenarioDefinition> Rules { get; }

        /// <summary>Escenarios por grado de dificultad.</summary>
        public IReadOnlyList<ScenarioDefinition> Scenarios { get; }

        /// <summary>Escenario de referencia (null con el catálogo vacío).</summary>
        public ScenarioDefinition Default { get; }

        public bool IsEmpty => Scenarios.Count == 0;

        /// <summary>Escenario por identificador (null si no existe).</summary>
        public ScenarioDefinition Find(string id)
        {
            ScenarioDefinition d;
            return id != null && _byId.TryGetValue(id, out d) ? d : null;
        }

        /// <summary>Escenario por identificador, o el de referencia si el identificador está vacío o no existe.</summary>
        public ScenarioDefinition Resolve(string id) => Find(id) ?? Default;

        /// <summary>Regla admitida de una estadística (null si no la tiene).</summary>
        public ScenarioDefinition RuleFor(string stat)
        {
            ScenarioDefinition d;
            return stat != null && _rules.TryGetValue(stat, out d) ? d : null;
        }

        /// <summary>Ajuste de un escenario sobre una estadística (0 si no la toca).</summary>
        public static double EffectOn(ScenarioDefinition scenario, string stat)
        {
            if (scenario == null) return 0;
            double v = 0;
            for (int i = 0; i < scenario.Effects.Count; i++)
            {
                if (scenario.Effects[i].Stat == stat) v += scenario.Effects[i].Value;
            }

            return v;
        }

        /// <summary>Ajuste en texto de parte: "+15 %", "−25 %", "+1 JORNADA", "+2 JORNADAS".</summary>
        /// <summary>
        /// Ajustes de un escenario que caen en un párrafo de la orden de operaciones, en el orden de las reglas
        /// ("PRESIÓN ENEMIGA +30 %"). Vacío si el escenario no ajusta nada en ese párrafo.
        /// </summary>
        public List<string> Adjustments(ScenarioDefinition scenario, ScenarioParagraph paragraph)
        {
            var lines = new List<string>();
            if (scenario == null) return lines;
            for (int i = 0; i < Rules.Count; i++)
            {
                ScenarioDefinition rule = Rules[i];
                if (rule.Paragraph != paragraph) continue;
                for (int k = 0; k < scenario.Effects.Count; k++)
                {
                    if (scenario.Effects[k].Stat == rule.Stat) lines.Add(rule.Name + " " + Signed(scenario.Effects[k], rule.Unit));
                }
            }

            return lines;
        }

        public static string Signed(StatModifier effect, string unit)
        {
            string sign = effect.Value < 0 ? "−" : "+";
            double magnitude = Math.Abs(effect.Value);
            if (effect.Kind == ModifierKind.Add)
            {
                string n = magnitude.ToString("0.##", CultureInfo.InvariantCulture);
                string u = string.IsNullOrEmpty(unit) ? string.Empty : " " + (Math.Abs(magnitude - 1) < 1e-9 ? unit : Plural(unit));
                return sign + n + u;
            }

            if (effect.Kind == ModifierKind.Multiply) return "×" + effect.Value.ToString("0.##", CultureInfo.InvariantCulture);
            return sign + Math.Round(magnitude * 100).ToString("0", CultureInfo.InvariantCulture) + " %";
        }

        private static string Plural(string unit)
        {
            if (unit.Length == 0) return unit;
            char last = unit[unit.Length - 1];
            return last == 'A' || last == 'E' || last == 'O' ? unit + "S" : unit + "ES";
        }
    }
}
